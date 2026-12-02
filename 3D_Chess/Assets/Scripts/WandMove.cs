using System.Collections.Generic;
using Oculus.Interaction.HandGrab;
using UnityChess;
using UnityEngine;

/// <summary>
/// Move pieces with the wand: point at a piece (or touch it with the tip), hold the right
/// index trigger, carry it across the board, let go over the target square.
///
/// The wand is on the right controller, so this is a controller feature; hand grabbing
/// stays as it was. Distance pointing matters as much as touching - the board can be
/// scaled to life size, and nobody wants to walk to h8 to tap a rook.
///
/// Moves go through GameManager.TryMoveCarried, the same engine path as voice and hand,
/// so legality, captures, castling and multiplayer all behave identically. An illegal
/// target lets the piece glide home.
/// </summary>
public class WandMove : MonoBehaviour
{
    [Header("Wiring - found by name when left empty")]
    public GameManager gameManager;
    public Transform wand;
    public Transform tip;
    public WandTipGlow wandGlow;

    [Header("Input")]
    public OVRInput.Button selectButton = OVRInput.Button.PrimaryIndexTrigger;
    public OVRInput.Controller controller = OVRInput.Controller.RTouch;

    [Header("Feel")]
    [Tooltip("A piece within this distance of the tip counts as touched, in metres.")]
    public float touchRadius = 0.03f;
    [Tooltip("How far the wand reaches when pointing, in metres.")]
    public float maxPointDistance = 15f;
    [Tooltip("Carry height above the board, in squares - scales with the board.")]
    public float liftInSquares = 0.8f;
    public float followSmoothTime = 0.06f;
    public Color carryColor = new Color(1f, 0.78f, 0.35f);

    private ChessPiece _carried;
    private Square _from;
    private Rigidbody _body;
    private bool _wasKinematic;
    private bool _wasGlowing;
    private Vector3 _velocity;
    private Vector3 _lastBoardPoint;
    private bool _hasBoardPoint;
    private float _reach;   // tip-to-piece distance at pick-up, kept for the whole carry
    private ChessAIController _ai;
    private ChessPiece _hovered;
    private Square _lastCarrySquare;
    private bool _hasCarrySquare;

    // Self-installing, like the Narrator: nothing to wire in the scene, it finds the wand.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) =>
        {
            if (scene.name != "MainScene" || FindObjectOfType<WandMove>() != null) return;
            new GameObject("WandMove").AddComponent<WandMove>();
        };
    }

    private void Start()
    {
        if (gameManager == null) gameManager = FindObjectOfType<GameManager>();
        if (wand == null)
        {
            var go = GameObject.Find("ElderWand");
            if (go != null) wand = go.transform;
        }
        if (wand != null && tip == null) tip = wand.Find("Tip");
        if (tip == null) tip = wand;
        if (wandGlow == null && wand != null) wandGlow = wand.GetComponent<WandTipGlow>();
        _ai = FindObjectOfType<ChessAIController>();

        if (gameManager == null || wand == null)
            Debug.LogWarning("[WandMove] No GameManager or ElderWand in the scene - wand moves are off.");
    }

    private void Update()
    {
        if (gameManager == null || wand == null) return;

        if (_carried == null)
        {
            if (OVRInput.GetDown(selectButton, controller)) TryPickUp();
            else UpdateHover();
            return;
        }

        if (!_carried.gameObject.activeInHierarchy) { Abort(); return; }
        if (OVRInput.Get(selectButton, controller)) Carry();
        else Drop();
    }

    // A light tick each time the wand comes to rest on a different piece it could move -
    // pointing feels like the wand noticing something, before anything is pressed.
    private void UpdateHover()
    {
        ChessPiece piece = PieceUnderWand();
        if (piece != null && !CanMove(piece)) piece = null;
        if (piece != null && piece != _hovered) Haptics.Tick(controller);
        _hovered = piece;
    }

    // The wand points along the controller's forward; its mesh is only turned to match.
    private Ray WandRay => new Ray(tip.position, wand.parent != null ? wand.parent.forward : wand.forward);

    private void TryPickUp()
    {
        // The B-button swarm owns every piece while it is up.
        if (OVRInput.Get(OVRInput.Button.Two)) return;

        ChessPiece piece = PieceUnderWand();
        if (piece == null)
        {
            Debug.Log("[WandMove] Trigger, but no piece under the wand.");
            return;
        }
        if (!CanMove(piece))
        {
            Debug.Log($"[WandMove] {piece.name} on {piece.logicalSquare} may not move now " +
                      $"(side to move {gameManager.SideToMove()}).");
            return;
        }
        Debug.Log($"[WandMove] Picked up {piece.name} from {piece.logicalSquare}.");
        Haptics.Click(controller);
        _hasCarrySquare = false;

        var snap = piece.GetComponent<SnapToBoardOnRelease>();
        if (snap == null) return;

        _carried = piece;
        _from = piece.logicalSquare;
        _body = piece.GetComponent<Rigidbody>();
        if (_body != null)
        {
            _wasKinematic = _body.isKinematic;
            _body.isKinematic = true;
        }
        snap.BeginExternalMove();
        _reach = Vector3.Distance(tip.position, piece.transform.position);
        _velocity = Vector3.zero;
        _hasBoardPoint = false;

        List<Square> legal = piece.getLegalMoves(_from);
        gameManager.ShowLegalMoves(legal);

        if (wandGlow != null)
        {
            _wasGlowing = wandGlow.IsGlowing;
            wandGlow.PushColorOverride(carryColor);
            wandGlow.SetGlowing(true);
        }
    }

    private ChessPiece PieceUnderWand()
    {
        // Touch first: a ray that starts inside a collider never reports it.
        foreach (Collider c in Physics.OverlapSphere(tip.position, touchRadius))
        {
            var p = c.GetComponentInParent<ChessPiece>();
            if (p != null) return p;
        }

        Ray ray = WandRay;
        RaycastHit[] hits = Physics.RaycastAll(ray, maxPointDistance);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            var p = h.collider.GetComponentInParent<ChessPiece>();
            if (p != null) return p;
        }

        // No collider in line: take whatever stands on the square the wand points at.
        SnapToBoardOnRelease anySnap = gameManager.GetComponentInChildren<SnapToBoardOnRelease>();
        if (anySnap != null && TryBoardPoint(ray, anySnap.BoardTransform, out Vector3 point)
            && anySnap.TryGetSquareAtWorld(point, out Square sq)
            && gameManager.TryGetPiece(sq, out ChessPiece onSquare))
            return onSquare;

        return null;
    }

    private bool CanMove(ChessPiece piece)
    {
        // Pieces become grabbable when the game begins; before that nothing moves.
        var grab = piece.GetComponent<HandGrabInteractable>();
        if (grab != null && !grab.enabled) return false;

        Side toMove = gameManager.SideToMove();
        if (_ai != null && _ai.engineEnabled && _ai.engineSide == toMove) return false;

        Piece logical = gameManager.getPiecefromSquare(piece.logicalSquare);
        return logical != null && logical.Owner == toMove;
    }

    private void Carry()
    {
        var snap = _carried.GetComponent<SnapToBoardOnRelease>();
        Transform board = snap.BoardTransform;

        // Where the wand's line meets the board is useless for a wand held flat: a few
        // degrees of tilt move that point by metres - pieces shot across the room. Instead
        // the piece stays at the distance it had from the tip when it was taken, like the
        // end of a stick of fixed length, dropped straight down onto the board. Touched
        // pieces (reach ~0) hang right under the tip; pointed-at ones keep their distance.
        Ray ray = WandRay;
        Vector3 held = ray.origin + ray.direction * _reach;
        _lastBoardPoint = ClampToBoard(snap, held - board.up * Vector3.Dot(held - board.position, board.up));
        _hasBoardPoint = true;

        float square = Vector3.Distance(snap.WorldPositionForSquare(new Square(1, 1)),
                                        snap.WorldPositionForSquare(new Square(2, 1)));
        Vector3 target = _lastBoardPoint + board.up * (square * liftInSquares);
        Transform t = _carried.transform;
        t.position = Vector3.SmoothDamp(t.position, target, ref _velocity, followSmoothTime);

        // One tick per square crossed, like a piece bumping over the board's seams.
        if (snap.TryGetSquareAtWorld(_lastBoardPoint, out Square over))
        {
            if (_hasCarrySquare && over != _lastCarrySquare) Haptics.Tick(controller);
            _lastCarrySquare = over;
            _hasCarrySquare = true;
        }
    }

    private void Drop()
    {
        var snap = _carried.GetComponent<SnapToBoardOnRelease>();
        Square to = _from;
        if (_hasBoardPoint && snap.TryGetSquareAtWorld(_lastBoardPoint, out Square under))
            to = under;

        ChessPiece piece = _carried;
        Release();
        bool moved = gameManager.TryMoveCarried(piece, _from, to);
        Debug.Log($"[WandMove] Drop {piece.name}: {_from} -> {to} (board point {(_hasBoardPoint ? _lastBoardPoint.ToString("F2") : "none")}) " +
                  (moved ? "moved" : to == _from ? "back home" : "rejected"));
        if (moved || to == _from) Haptics.Thump(controller);
        else Haptics.Deny(controller);
    }

    private void Abort()
    {
        // Captured or reset underneath us - nothing left to land.
        Release();
        gameManager.HideLegalMoves();
    }

    private void Release()
    {
        if (_body != null)
        {
            _body.isKinematic = _wasKinematic;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
        }
        if (wandGlow != null)
        {
            wandGlow.ClearColorOverride();
            wandGlow.SetGlowing(_wasGlowing);
        }
        _carried = null;
        _body = null;
    }

    /// <summary>Keeps a point on the board: within the outer squares' centres plus half a square.</summary>
    private static Vector3 ClampToBoard(SnapToBoardOnRelease snap, Vector3 point)
    {
        Transform board = snap.BoardTransform;
        Vector3 a1 = board.InverseTransformPoint(snap.WorldPositionForSquare(new Square(1, 1)));
        Vector3 h8 = board.InverseTransformPoint(snap.WorldPositionForSquare(new Square(8, 8)));
        Vector3 b1 = board.InverseTransformPoint(snap.WorldPositionForSquare(new Square(2, 1)));
        float half = Vector3.Distance(a1, b1) * 0.45f;
        Vector3 local = board.InverseTransformPoint(point);
        local.x = Mathf.Clamp(local.x, Mathf.Min(a1.x, h8.x) - half, Mathf.Max(a1.x, h8.x) + half);
        local.z = Mathf.Clamp(local.z, Mathf.Min(a1.z, h8.z) - half, Mathf.Max(a1.z, h8.z) + half);
        local.y = a1.y;
        return board.TransformPoint(local);
    }

    private static bool TryBoardPoint(Ray ray, Transform board, out Vector3 point)
    {
        point = default;
        if (board == null) return false;
        var plane = new Plane(board.up, board.position);
        if (!plane.Raycast(ray, out float enter)) return false;
        point = ray.GetPoint(enter);
        return true;
    }
}
