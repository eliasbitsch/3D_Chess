using System.Collections;
using System.Reflection;
using UnityEngine;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityChess;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class SnapToBoardOnRelease : MonoBehaviour
{
    [Header("Board Setup")]
    public Transform board;
    public int rows = 8;
    public int cols = 8;

    [Header("Snap Options")]
    public float heightOffset = 0;
    public bool smoothSnap = true;
    public float snapSpeed = 10f;

    private Rigidbody rb;
    private Grabbable grabbable;
    private HandGrabInteractable handGrabInteractable;
    private bool wasGrabbed;

    private float boardWidth;
    private float boardHeight;
    private float cellSize;

    private ChessPiece chessPiece;
    private AudioManager audioManager;

    private Square currSquare;
    private Quaternion oldRotation;
    // True while oldRotation holds the upright pose captured at a grab or wand pick-up.
    // Moves without one (engine, voice) capture the current pose instead, which stays
    // right even after the board was turned or recentered.
    private bool rotationCaptured;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grabbable = GetComponent<Grabbable>();
        handGrabInteractable = GetComponent<HandGrabInteractable>();
        chessPiece = GetComponent<ChessPiece>();
        audioManager = FindObjectOfType<AudioManager>();

        // SlideToSquare/SmoothMove restore oldRotation on landing. It was only set on a hand
        // grab, so a piece the engine or a voice command moved before anyone touched it
        // landed on default(Quaternion) = (0,0,0,0), an invalid rotation.
        oldRotation = transform.rotation;

        int file = chessPiece.startFile;
        int rank = chessPiece.startRank;
        currSquare = new Square(file, rank);
        if (board == null)
        {
            Debug.LogError("set board in Inspector");
        }
        else
        {
            ComputeBoardSize();
        }
    }

    void ComputeBoardSize()
    {
        MeshRenderer mr = board.GetComponent<MeshRenderer>();
        Collider col = board.GetComponent<Collider>();
        Bounds bounds;

        if (mr != null)
            bounds = mr.bounds;
        else if (col != null)
            bounds = col.bounds;
        else
        {
            bounds = new Bounds(Vector3.zero, new Vector3(1, 0, 1));
        }

        Vector3 localSize = board.InverseTransformVector(bounds.size);
        boardWidth = Mathf.Abs(localSize.x);
        boardHeight = Mathf.Abs(localSize.z);

        cellSize = boardWidth / cols;
    }

    void Update()
    {
        int file = chessPiece.logicalSquare.File;
        int rank = chessPiece.logicalSquare.Rank;
        currSquare = new Square(file, rank);

        bool grabbedNow = IsGrabbedOculus();
        if (!wasGrabbed && grabbedNow)
        {
            List<Square> legalMoves = chessPiece.getLegalMoves(currSquare);
            Debug.Log($"Legal moves for piece at {currSquare}: {string.Join(", ", legalMoves)}");
            this.GetComponentInParent<GameManager>().ShowLegalMoves(legalMoves);
            oldRotation = gameObject.transform.rotation;
            rotationCaptured = true;
            wasGrabbed = true;
        }
        else if (wasGrabbed && !grabbedNow)
            SnapToNearestCell();

        wasGrabbed = grabbedNow;
    }

    bool IsGrabbedOculus()
    {
        if (handGrabInteractable != null)
        {
            if (TryGetInt(handGrabInteractable, "SelectingPointsCount", out int nHG))
                return nHG > 0;
        }

        if (grabbable != null)
        {
            if (TryGetInt(grabbable, "SelectingPointsCount", out int nG))
                return nG > 0;
        }

        if (handGrabInteractable != null && TryGetInt(handGrabInteractable, "SelectingInteractorsCount", out int nHG2))
            return nHG2 > 0;
        if (grabbable != null && TryGetInt(grabbable, "SelectingInteractorsCount", out int nG2))
            return nG2 > 0;

        return false;
    }

    static bool TryGetInt(object obj, string name, out int value)
    {
        value = 0;
        if (obj == null) return false;
        var t = obj.GetType();
        var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null && p.PropertyType == typeof(int)) { value = (int)p.GetValue(obj); return true; }
        var f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null && f.FieldType == typeof(int)) { value = (int)f.GetValue(obj); return true; }
        return false;
    }

    void SnapToNearestCell()
    {
        Vector3 up = board.up;
        Plane plane = new Plane(up, board.position);

        if (!plane.Raycast(new Ray(transform.position + up * 5f, -up), out float enter)) return;
        Vector3 projected = (new Ray(transform.position + up * 5f, -up)).GetPoint(enter);

        Vector3 local = board.InverseTransformPoint(projected);

        float originX = -boardWidth * 0.5f;
        float originZ = -boardHeight * 0.5f;

        int c = Mathf.Clamp(Mathf.FloorToInt((local.x - originX) / cellSize), 0, cols - 1);
        int r = Mathf.Clamp(Mathf.FloorToInt((local.z - originZ) / cellSize), 0, rows - 1);

        if (chessPiece != null)
        {
            if (currSquare == new Square(c + 1, r + 1))
            {
                c = currSquare.File - 1;
                r = currSquare.Rank - 1;
                Debug.Log($"Piece already on square. file: {c + 1}, rank: {r + 1}");
                
                if (audioManager != null)
                    audioManager.play_piece_drop();
            }
            else
            {
                Debug.Log($"Piece to move to square with file: {c + 1}, rank: {r + 1}");
                bool tryLogicalMove = chessPiece.SetSquare(new Square(c + 1, r + 1), true);
                if (!tryLogicalMove)
                {
                    Debug.Log($"Invalid move, not snapping piece. file: {c + 1}, rank: {r + 1}");
                    c = currSquare.File - 1;
                    r = currSquare.Rank - 1;
                }
                else
                {
                    this.GetComponentInParent<GameManager>().MoveBroom();
                }
                
                if (audioManager != null)
                    audioManager.play_piece_drop();
            }
        }
        else
        {
            Debug.Log("chessPiece is null");
        }

        float cx = originX + (c + 0.5f) * cellSize;
        float cz = originZ + (r + 0.5f) * cellSize;

        Vector3 worldTarget = board.TransformPoint(new Vector3(cx, 0f, cz)) + up * heightOffset;

        if (!rotationCaptured) oldRotation = transform.rotation;
        rotationCaptured = false;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (!smoothSnap)
        {
            transform.position = worldTarget;
            transform.rotation = oldRotation;
        }
        else
        {
            StopAllCoroutines();
            StartCoroutine(SmoothMove(worldTarget));
        }
        currSquare = new Square(c + 1, r + 1);
        this.GetComponentInParent<GameManager>().HideLegalMoves();
        this.GetComponentInParent<GameManager>().SwitchSide();
        this.GetComponentInParent<GameManager>().ShowGameState();
    }

    /// <summary>
    /// Board transform this piece snaps to. Read-only on purpose - effects need to know
    /// where the board is, but must not be able to re-parent a piece behind the snap's back.
    /// </summary>
    public Transform BoardTransform => board;

    /// <summary>
    /// World centre of a square, using the same origin and cell maths as the snap itself.
    /// Exposed so anything that moves pieces on its own - the return-home flourish - lands
    /// on exactly the spot the snap would pick, instead of copying the formula and drifting
    /// away from it the first time the board is rescaled.
    /// </summary>
    public Vector3 WorldPositionForSquare(Square targetSquare)
    {
        if (board == null) return transform.position;

        float originX = -boardWidth * 0.5f;
        float originZ = -boardHeight * 0.5f;

        int c = Mathf.Clamp(targetSquare.File - 1, 0, cols - 1);
        int r = Mathf.Clamp(targetSquare.Rank - 1, 0, rows - 1);

        float cx = originX + (c + 0.5f) * cellSize;
        float cz = originZ + (r + 0.5f) * cellSize;

        return board.TransformPoint(new Vector3(cx, 0f, cz)) + board.up * heightOffset;
    }

    /// <summary>
    /// The square under a world point, using the snap's own cell maths. Unlike the drop
    /// logic this does not clamp: a point beside the board is no square at all.
    /// </summary>
    public bool TryGetSquareAtWorld(Vector3 world, out Square square)
    {
        square = default;
        if (board == null || cellSize <= 0f) return false;

        Vector3 local = board.InverseTransformPoint(world);
        int c = Mathf.FloorToInt((local.x + boardWidth * 0.5f) / cellSize);
        int r = Mathf.FloorToInt((local.z + boardHeight * 0.5f) / cellSize);
        if (c < 0 || c >= cols || r < 0 || r >= rows) return false;

        square = new Square(c + 1, r + 1);
        return true;
    }

    /// <summary>
    /// Called by anything that carries the piece itself (the wand). Remembers the upright
    /// rotation the landing restores - without it SmoothMove would end on a zero quaternion.
    /// </summary>
    public void BeginExternalMove()
    {
        oldRotation = transform.rotation;
        rotationCaptured = true;
    }

    public void MoveToSquareInstant(Square targetSquare)
    {
        this.GetComponentInParent<GameManager>().MoveBroom();
        SlideToSquare(targetSquare);
    }

    /// <summary>Glides to a square without touching the broom - for moves that did not happen.</summary>
    public void SlideToSquare(Square targetSquare)
    {
        if (board == null)
        {
            Debug.LogError("Board reference missing on SnapToBoardOnRelease.");
            return;
        }

        Vector3 up = board.up;

        float originX = -boardWidth * 0.5f;
        float originZ = -boardHeight * 0.5f;

        int c = Mathf.Clamp(targetSquare.File - 1, 0, cols - 1);
        int r = Mathf.Clamp(targetSquare.Rank - 1, 0, rows - 1);

        float cx = originX + (c + 0.5f) * cellSize;
        float cz = originZ + (r + 0.5f) * cellSize;

        Vector3 worldTarget = board.TransformPoint(new Vector3(cx, 0f, cz)) + up * heightOffset;

        if (!rotationCaptured) oldRotation = transform.rotation;
        rotationCaptured = false;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (!smoothSnap)
        {
            transform.position = worldTarget;
            transform.rotation = oldRotation;
        }
        else
        {
            StopAllCoroutines();
            StartCoroutine(SmoothMove(worldTarget));
        }

        currSquare = targetSquare;
    }

    IEnumerator SmoothMove(Vector3 target)
    {
        while ((transform.position - target).sqrMagnitude > 0.0001f)
        {
            transform.position = Vector3.Lerp(transform.position, target, Time.deltaTime * snapSpeed);
            yield return null;
        }

        transform.position = target;
        transform.rotation = oldRotation;
    }
}