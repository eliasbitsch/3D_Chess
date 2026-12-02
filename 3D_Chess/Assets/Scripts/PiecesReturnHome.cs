using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityChess;
using UnityEngine;

/// <summary>
/// Hold B: the wand tip burns violet, every piece lifts off the board and swarms around the
/// wand, following it wherever it points. Let go and the swarm drifts down onto the opening
/// position. Captured pieces come back with the rest - they were only deactivated when they
/// were taken, never destroyed.
///
/// NO ABRUPT JUMPS
/// Every phase only ever sets a TARGET; the piece is moved there with SmoothDamp and keeps
/// its velocity across phase changes. An earlier version wrote transform.position directly
/// from a different formula per phase, so each boundary was a teleport of a few centimetres
/// - small on paper, very visible in a headset. Nothing here writes a position outright
/// except the final landing, which happens at zero speed anyway.
///
/// KEEPING PIECES OUT OF EACH OTHER
/// Swarm points come from a Fibonacci sphere, which spaces neighbours evenly instead of
/// clumping the way random points do - clumps are exactly where pieces end up inside one
/// another. With 32 pieces the spacing is about 0.63 x radius, so a 35 cm swarm keeps them
/// some 20 cm apart. The cloud rotates as one body, so nobody overtakes anybody.
///
/// SCALING WITH THE BOARD
/// All distances are fractions of the board's own width, measured in world space. The board
/// can be dragged to any size and the swarm grows with it; fixed metres left the pieces
/// crowded as soon as the board got bigger, because the pieces get bigger too.
/// </summary>
public class PiecesReturnHome : MonoBehaviour
{
    /// <summary>Raised once every piece is home and the engine is back at the opening.</summary>
    public static event System.Action GameReset;

    [Header("Trigger")]
    [Tooltip("Held to summon the swarm. Two = B on the right controller.")]
    public OVRInput.Button triggerButton = OVRInput.Button.Two;
    [Tooltip("How long the button must be held before the swarm rises.")]
    public float holdToTrigger = 0.5f;

    [Header("Wand")]
    [Tooltip("Left empty, the WandTipGlow in the scene is found automatically.")]
    public WandTipGlow wandGlow;
    [Tooltip("Colour the tip burns while the swarm is up.")]
    public Color lumosColor = new Color(0.62f, 0.30f, 1f);

    [Header("Timing")]
    [Tooltip("Lift from the board into the swarm.")]
    public float riseSmoothTime = 0.65f;
    [Tooltip("How lazily a piece chases the wand. Higher trails further behind, which is " +
             "what makes the swarm look alive instead of welded to the tip.")]
    public float followSmoothTime = 0.45f;
    [Tooltip("Random spread on the follow time, so pieces trail by different amounts.")]
    public float followSmoothJitter = 0.22f;
    public float flyDuration = 3.0f;
    [Tooltip("Delay between neighbouring pieces. Makes the lift a wave, not a block.")]
    public float perPieceStagger = 0.06f;

    [Header("Swarm shape - fractions of the board's width")]
    [Tooltip("Radius of the cloud around the wand tip.")]
    public float swarmRadiusFraction = 0.70f;
    [Tooltip("Random radius variation per piece, as a fraction of the swarm radius.")]
    [Range(0f, 0.5f)] public float radiusJitter = 0.22f;
    [Tooltip("How far a piece wanders around its swarm point. Kept well under the spacing " +
             "between points, or they start to touch.")]
    public float wobbleFraction = 0.07f;
    public float wobbleSpeed = 1.5f;
    [Tooltip("Rotation of the whole cloud about the wand, in degrees per second.")]
    public float cloudSpin = 38f;
    [Tooltip("Tumble of each piece about its own axis, in degrees per second.")]
    public float tumbleSpeed = 240f;

    [Header("Tornado - after B is released")]
    [Tooltip("How long the funnel turns before the pieces peel off for their squares.")]
    public float tornadoDuration = 3.6f;
    [Tooltip("Radius at the top of the funnel, as a fraction of the board width.")]
    public float funnelTopRadiusFraction = 0.85f;
    [Tooltip("Radius at the bottom. The taper is what makes it read as a tornado " +
             "rather than a cylinder.")]
    public float funnelBottomRadiusFraction = 0.14f;
    [Tooltip("Height of the funnel, as a fraction of the board width.")]
    public float funnelHeightFraction = 1.5f;
    [Tooltip("Height of the funnel base above the board.")]
    public float funnelBaseHeightFraction = 0.16f;
    [Tooltip("Degrees per second at the wide top of the funnel.")]
    public float tornadoSpin = 95f;
    [Tooltip("How much faster the narrow bottom turns. A real vortex spins up as it " +
             "narrows, and that is most of what sells the shape.")]
    public float tornadoInnerBoost = 2.4f;
    [Tooltip("How far the funnel sinks towards the board while it turns, 0..1.")]
    [Range(0f, 1f)] public float tornadoDescend = 0.45f;

    [Header("Personal space")]
    [Tooltip("Pieces are kept this far from your head and torso, in metres. Nothing is " +
             "drawn - it is an invisible capsule the swarm cannot enter.")]
    public float personalSpaceRadius = 0.45f;
    [Tooltip("How far the protected capsule reaches below the head, in metres, so pieces " +
             "keep off the chest and shoulders too rather than only the face.")]
    public float personalSpaceBodyHeight = 0.7f;

    [Header("Landing")]
    [Tooltip("How high the arc home bulges, as a fraction of the board's width.")]
    public float arcHeightFraction = 0.35f;
    public bool playLandingSounds = true;

    private GameManager gameManager;
    private AudioManager audioManager;
    private bool running;
    private float heldFor;
    private Transform head;

    /// <summary>Everything needed to fly one piece and to put it back as it was.</summary>
    private class Flyer
    {
        public ChessPiece piece;
        public SnapToBoardOnRelease snap;
        public Rigidbody body;
        public Grabbable grabbable;
        public HandGrabInteractable handGrab;

        public bool wasKinematic;
        public bool wasCaptured;
        public Quaternion homeRotation;
        public Vector3 homePosition;

        public Vector3 swarmDirection;   // unit vector on the Fibonacci sphere
        public float swarmRadius;
        public Vector3 wobbleSeed;
        public Vector3 tumbleAxis;
        public float tumbleScale;
        public float followTime;
        public float delay;

        public float funnelT;            // 0 = bottom of the tornado, 1 = top
        public float funnelRadius;
        public float funnelSpin;         // deg/s, faster where the funnel is narrow
        public float funnelPhase;

        public Vector3 velocity;         // carried across phases, which is what kills the jumps
        public Vector3 releasePoint;     // where it was when B was let go
    }

    private void Awake()
    {
        gameManager = GetComponentInParent<GameManager>() ?? FindObjectOfType<GameManager>();
        audioManager = FindObjectOfType<AudioManager>();
        if (wandGlow == null) wandGlow = FindObjectOfType<WandTipGlow>();
        Camera cam = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();
        if (cam != null) head = cam.transform;
    }

    private void Update()
    {
        if (running) return;

        if (OVRInput.Get(triggerButton))
        {
            heldFor += Time.deltaTime;
            if (heldFor >= holdToTrigger)
            {
                heldFor = 0f;
                StartCoroutine(RunFlourish());
            }
        }
        else
        {
            heldFor = 0f;
        }
    }

    /// <summary>Lets other things (a menu button, a voice command) summon the swarm too.</summary>
    public void Trigger()
    {
        if (!running) StartCoroutine(RunFlourish());
    }

    private IEnumerator RunFlourish()
    {
        running = true;

        List<Flyer> flyers = Gather(out float boardSpan, out Transform board);
        if (flyers.Count == 0)
        {
            Debug.LogWarning("[ReturnHome] No pieces found, nothing to do.");
            running = false;
            yield break;
        }

        Transform tip = wandGlow != null ? wandGlow.transform : null;
        Vector3 up = board != null ? board.up : Vector3.up;

        BuildSwarmDirections(flyers, boardSpan);
        BuildFunnel(flyers, boardSpan);
        Freeze(flyers);

        bool glowWasOn = false;
        if (wandGlow != null)
        {
            glowWasOn = wandGlow.IsGlowing;
            wandGlow.PushColorOverride(lumosColor);
            wandGlow.SetGlowing(true);
        }

        // Captured pieces are invisible until now; they grow back during the lift instead of
        // popping into existence mid-air.
        foreach (Flyer f in flyers)
        {
            if (!f.wasCaptured) continue;
            f.piece.gameObject.SetActive(true);
            f.piece.transform.localScale = Vector3.zero;
        }

        // ---- swarm: runs for as long as B is held ----
        float clock = 0f;
        float sinceStart = 0f;
        float wobbleAmp = wobbleFraction * boardSpan;

        while (OVRInput.Get(triggerButton) || sinceStart < riseSmoothTime)
        {
            float dt = Time.deltaTime;
            clock += dt;
            sinceStart += dt;

            Vector3 centre = tip != null ? tip.position : DefaultCentre(board, flyers, boardSpan);
            Quaternion spin = Quaternion.AngleAxis(cloudSpin * clock, up);

            for (int i = 0; i < flyers.Count; i++)
            {
                Flyer f = flyers[i];
                if (f.piece == null) continue;

                // The stagger only gates the START of the lift, so pieces leave the board in
                // a wave. Once moving, every piece is driven the same way.
                if (sinceStart < f.delay) continue;

                Vector3 target = KeepClear(centre
                               + spin * (f.swarmDirection * f.swarmRadius)
                               + Wobble(f, clock, wobbleAmp));

                // Ease from the lift-off smoothing into the looser follow, so there is no
                // step in responsiveness when the rise ends.
                float blend = Mathf.Clamp01((sinceStart - f.delay) / Mathf.Max(0.01f, riseSmoothTime));
                float smooth = Mathf.Lerp(riseSmoothTime, f.followTime, blend);

                f.piece.transform.position = Vector3.SmoothDamp(
                    f.piece.transform.position, target, ref f.velocity, smooth, Mathf.Infinity, dt);

                Tumble(f, dt);

                if (f.wasCaptured)
                    f.piece.transform.localScale = Vector3.one * Mathf.Clamp01(blend);
            }

            yield return null;
        }

        // ---- released: the swarm collapses into a tornado over the board ----
        foreach (Flyer f in flyers)
            if (f.piece != null) f.piece.transform.localScale = Vector3.one;

        if (wandGlow != null)
        {
            wandGlow.ClearColorOverride();
            wandGlow.SetGlowing(glowWasOn);
        }

        Vector3 boardCentre = board != null ? board.position : DefaultCentre(board, flyers, boardSpan);
        Vector3 boardForward = board != null ? board.forward : Vector3.forward;

        float tornadoClock = 0f;
        while (tornadoClock < tornadoDuration)
        {
            float dt = Time.deltaTime;
            tornadoClock += dt;

            // Eases in from wherever the swarm was and sinks towards the board as it turns,
            // so the funnel is already low by the time the pieces peel off for their squares.
            float form = EaseInOutCubic(Mathf.Clamp01(tornadoClock / (tornadoDuration * 0.45f)));
            float descend = EaseInOutCubic(Mathf.Clamp01(tornadoClock / tornadoDuration));

            for (int i = 0; i < flyers.Count; i++)
            {
                Flyer f = flyers[i];
                if (f.piece == null) continue;

                Vector3 target = KeepClear(FunnelPoint(f, boardCentre, up, boardForward,
                                                       tornadoClock, descend, boardSpan));

                // Tighten the chase as the funnel forms; a lazy follow never resolves into a
                // recognisable shape, it just smears.
                float smooth = Mathf.Lerp(f.followTime, 0.18f, form);
                f.piece.transform.position = Vector3.SmoothDamp(
                    f.piece.transform.position, target, ref f.velocity, smooth, Mathf.Infinity, dt);

                Tumble(f, dt, 0.6f);
            }

            yield return null;
        }

        foreach (Flyer f in flyers)
            if (f.piece != null) f.releasePoint = f.piece.transform.position;

        float arc = arcHeightFraction * boardSpan;
        float elapsed = 0f;
        float total = flyDuration + (flyers.Count - 1) * perPieceStagger;
        bool[] landed = new bool[flyers.Count];

        while (elapsed < total)
        {
            float dt = Time.deltaTime;
            elapsed += dt;

            for (int i = 0; i < flyers.Count; i++)
            {
                Flyer f = flyers[i];
                if (f.piece == null || landed[i]) continue;

                float t = Mathf.Clamp01((elapsed - f.delay) / Mathf.Max(0.01f, flyDuration));
                if (t <= 0f) continue;

                float e = EaseInOutCubic(t);
                Vector3 control = Vector3.Lerp(f.releasePoint, f.homePosition, 0.5f) + up * arc;
                // The capsule is faded out over the descent: if you lean over the board your
                // own square may sit inside it, and a piece that is never allowed to arrive
                // would hover next to the board forever.
                Vector3 target = Bezier(f.releasePoint, control, f.homePosition, e);
                target = Vector3.Lerp(KeepClear(target), target, e * e);

                // Tighten the smoothing as the piece arrives, so it converges exactly on the
                // square instead of drifting in short and hovering there.
                float smooth = Mathf.Lerp(f.followTime, 0.02f, e);
                f.piece.transform.position = Vector3.SmoothDamp(
                    f.piece.transform.position, target, ref f.velocity, smooth, Mathf.Infinity, dt);

                // Settle the tumble only at the end - spinning right up to the landing looks
                // like the piece is still undecided.
                float settle = Mathf.InverseLerp(0.45f, 1f, t);
                if (settle <= 0f) Tumble(f, dt, 0.5f);
                else f.piece.transform.rotation = Quaternion.Slerp(
                    f.piece.transform.rotation, f.homeRotation, EaseOutCubic(settle));

                if (t >= 1f)
                {
                    landed[i] = true;
                    f.piece.transform.position = f.homePosition;
                    f.piece.transform.rotation = f.homeRotation;
                    f.piece.transform.localScale = Vector3.one;
                    f.velocity = Vector3.zero;
                    if (playLandingSounds && audioManager != null) audioManager.play_piece_drop();
                }
            }

            yield return null;
        }

        for (int i = 0; i < flyers.Count; i++)
        {
            if (landed[i] || flyers[i].piece == null) continue;
            flyers[i].piece.transform.position = flyers[i].homePosition;
            flyers[i].piece.transform.rotation = flyers[i].homeRotation;
            flyers[i].piece.transform.localScale = Vector3.one;
        }

        Thaw(flyers);

        // Only now, with everything standing on its square, does the engine get reset.
        if (gameManager != null) gameManager.ResetToStartPosition();

        Debug.Log($"[ReturnHome] {flyers.Count} pieces home, game reset.");
        running = false;
        GameReset?.Invoke();
    }

    // ---------------------------------------------------------------- setup

    private List<Flyer> Gather(out float boardSpan, out Transform board)
    {
        List<Flyer> flyers = new List<Flyer>();
        board = null;

        foreach (ChessPiece piece in FindObjectsOfType<ChessPiece>(true))
        {
            SnapToBoardOnRelease snap = piece.GetComponent<SnapToBoardOnRelease>();
            if (snap == null || snap.BoardTransform == null) continue;

            board = snap.BoardTransform;
            Square home = new Square(piece.startFile, piece.startRank);

            flyers.Add(new Flyer
            {
                piece = piece,
                snap = snap,
                body = piece.GetComponent<Rigidbody>(),
                grabbable = piece.GetComponent<Grabbable>(),
                handGrab = piece.GetComponent<HandGrabInteractable>(),
                wasCaptured = !piece.gameObject.activeSelf,
                homePosition = snap.WorldPositionForSquare(home),
                homeRotation = Quaternion.LookRotation(
                    snap.BoardTransform.forward * (piece.startRank <= 2 ? 1f : -1f),
                    snap.BoardTransform.up),
            });
        }

        boardSpan = MeasureBoard(board);

        flyers.Sort((a, b) =>
        {
            int byRank = a.piece.startRank.CompareTo(b.piece.startRank);
            return byRank != 0 ? byRank : a.piece.startFile.CompareTo(b.piece.startFile);
        });

        for (int i = 0; i < flyers.Count; i++)
        {
            Flyer f = flyers[i];
            f.delay = i * perPieceStagger;
            f.wobbleSeed = new Vector3(Random.Range(0f, 100f),
                                       Random.Range(0f, 100f),
                                       Random.Range(0f, 100f));
            f.tumbleAxis = Random.onUnitSphere;
            f.tumbleScale = Random.Range(0.55f, 1.45f);
            f.followTime = Mathf.Max(0.08f,
                followSmoothTime + Random.Range(-followSmoothJitter, followSmoothJitter));
        }

        return flyers;
    }

    /// <summary>
    /// Width of the board in world units. Everything else is a fraction of this, so dragging
    /// the board bigger spreads the swarm out with it.
    /// </summary>
    private float MeasureBoard(Transform board)
    {
        if (board == null) return 0.5f;

        Renderer r = board.GetComponentInChildren<Renderer>();
        if (r != null) return Mathf.Max(r.bounds.size.x, r.bounds.size.z);

        Collider c = board.GetComponentInChildren<Collider>();
        if (c != null) return Mathf.Max(c.bounds.size.x, c.bounds.size.z);

        // Last resort: the board's own scale against a nominal half-metre board.
        return 0.5f * Mathf.Max(board.lossyScale.x, board.lossyScale.z);
    }

    /// <summary>
    /// Fibonacci sphere: neighbours end up roughly equidistant, which is what keeps pieces
    /// out of each other. Random directions clump, and clumps are collisions.
    /// </summary>
    private void BuildSwarmDirections(List<Flyer> flyers, float boardSpan)
    {
        int n = flyers.Count;
        float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
        float baseRadius = swarmRadiusFraction * boardSpan;

        for (int i = 0; i < n; i++)
        {
            float y = 1f - 2f * i / Mathf.Max(1f, n - 1f);
            float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
            float theta = golden * i;

            flyers[i].swarmDirection = new Vector3(Mathf.Cos(theta) * ring, y, Mathf.Sin(theta) * ring);
            flyers[i].swarmRadius = baseRadius * (1f + Random.Range(-radiusJitter, radiusJitter));
        }
    }

    private Vector3 DefaultCentre(Transform board, List<Flyer> flyers, float boardSpan)
    {
        if (board != null) return board.position + board.up * boardSpan * 0.8f;

        Vector3 sum = Vector3.zero;
        foreach (Flyer f in flyers) sum += f.homePosition;
        return sum / flyers.Count;
    }

    // ---------------------------------------------------------------- motion

    private Vector3 Wobble(Flyer f, float clock, float amplitude)
    {
        // Three different frequencies, so the path is a lissajous curve that never settles
        // into an obvious loop.
        return new Vector3(
            Mathf.Sin(clock * wobbleSpeed * 1.00f + f.wobbleSeed.x),
            Mathf.Sin(clock * wobbleSpeed * 1.37f + f.wobbleSeed.y),
            Mathf.Sin(clock * wobbleSpeed * 0.78f + f.wobbleSeed.z)) * amplitude;
    }

    private void Tumble(Flyer f, float dt, float scale = 1f)
    {
        f.piece.transform.Rotate(f.tumbleAxis, tumbleSpeed * f.tumbleScale * scale * dt, Space.World);
    }

    // ---------------------------------------------------------------- plumbing

    /// <summary>
    /// Takes the pieces out of physics and out of reach. Without this a piece still held by a
    /// hand fights the animation, and gravity pulls the rest down mid-flight.
    /// </summary>
    private void Freeze(List<Flyer> flyers)
    {
        foreach (Flyer f in flyers)
        {
            if (f.body != null)
            {
                f.wasKinematic = f.body.isKinematic;
                f.body.linearVelocity = Vector3.zero;
                f.body.angularVelocity = Vector3.zero;
                f.body.isKinematic = true;
            }

            if (f.grabbable != null) f.grabbable.enabled = false;
            if (f.handGrab != null) f.handGrab.enabled = false;
        }
    }

    private void Thaw(List<Flyer> flyers)
    {
        foreach (Flyer f in flyers)
        {
            if (f.body != null)
            {
                f.body.linearVelocity = Vector3.zero;
                f.body.angularVelocity = Vector3.zero;
                f.body.isKinematic = f.wasKinematic;
            }

            if (f.grabbable != null) f.grabbable.enabled = true;
            if (f.handGrab != null) f.handGrab.enabled = true;
        }
    }

    /// <summary>
    /// Pushes a point out of the capsule around the player's head and torso. Pieces drifting
    /// through your face is the single most unpleasant thing a swarm like this can do, and it
    /// is not a collision problem - it is a targeting problem, so it is solved on the target
    /// rather than by bouncing anything.
    /// </summary>
    private Vector3 KeepClear(Vector3 point)
    {
        if (head == null || personalSpaceRadius <= 0f) return point;

        // Segment from the head straight down, so the chest is protected as well as the face.
        Vector3 top = head.position;
        Vector3 bottom = top - Vector3.up * Mathf.Max(0f, personalSpaceBodyHeight);

        Vector3 axis = bottom - top;
        float lengthSq = axis.sqrMagnitude;
        float along = lengthSq < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(point - top, axis) / lengthSq);
        Vector3 nearest = top + axis * along;

        Vector3 offset = point - nearest;
        float dist = offset.magnitude;
        if (dist >= personalSpaceRadius) return point;

        // Straight above is the least surprising escape when a piece is exactly on the axis.
        Vector3 dir = dist < 1e-4f ? Vector3.up : offset / dist;
        return nearest + dir * personalSpaceRadius;
    }

    /// <summary>
    /// Point on the funnel for one piece. Radius tapers with height and the narrow end turns
    /// faster, which is what reads as a vortex rather than a spinning cylinder.
    /// </summary>
    private Vector3 FunnelPoint(Flyer f, Vector3 centre, Vector3 up, Vector3 forward,
                                float clock, float descend, float boardSpan)
    {
        float height = (funnelBaseHeightFraction + f.funnelT * funnelHeightFraction)
                       * boardSpan * (1f - descend * tornadoDescend);

        Quaternion rot = Quaternion.AngleAxis(f.funnelPhase + f.funnelSpin * clock, up);
        return centre + up * height + rot * (forward * f.funnelRadius);
    }

    /// <summary>
    /// Gives every piece its own height in the funnel, so no two share a radius. Shuffled, or
    /// the tornado would be neatly sorted by rank - pawns at the bottom, kings on top.
    /// </summary>
    private void BuildFunnel(List<Flyer> flyers, float boardSpan)
    {
        int n = flyers.Count;
        List<int> order = new List<int>(n);
        for (int i = 0; i < n; i++) order.Add(i);
        for (int i = n - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        float top = funnelTopRadiusFraction * boardSpan;
        float bottom = funnelBottomRadiusFraction * boardSpan;

        for (int i = 0; i < n; i++)
        {
            Flyer f = flyers[i];
            f.funnelT = n <= 1 ? 1f : order[i] / (float)(n - 1);
            f.funnelRadius = Mathf.Lerp(bottom, top, f.funnelT);
            f.funnelSpin = tornadoSpin * Mathf.Lerp(tornadoInnerBoost, 1f, f.funnelT);

            // Golden angle, so successive heights do not line up into a visible seam.
            f.funnelPhase = i * 137.508f;
        }
    }

    private static Vector3 Bezier(Vector3 a, Vector3 control, Vector3 b, float t)
    {
        float inv = 1f - t;
        return inv * inv * a + 2f * inv * t * control + t * t * b;
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);

    private static float EaseInOutCubic(float t) =>
        t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
}
