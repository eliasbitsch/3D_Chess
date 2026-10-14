using Oculus.Interaction;
using UnityEngine;
using WizardChess.Hints;

/// <summary>
/// Ghost hands at the two golden board handles: each closes around its handle and pulls
/// outwards, so a first-time player sees where to grab and that pulling makes the board
/// bigger. Same idea as the MetaMove demo hints - the Interaction SDK's ghost hand prefab,
/// posed by GhostHandPose.
///
/// Shown from the start, gone for good once either handle is really grabbed or placement
/// is finished. The ghost hands are real-hand sized whatever the board scale, because they
/// stand for the player's own hands.
///
/// The prefab references are set by Editor/GhostHintsSetup.cs (the prefabs live in a package).
/// </summary>
public class HandleGhostHints : MonoBehaviour
{
    public GameObject ghostLeftPrefab;
    public GameObject ghostRightPrefab;

    [Header("Loop, seconds")]
    public float loop = 3.6f;
    [Tooltip("How far the hands pull outwards, in metres.")]
    public float pullDistance = 0.14f;
    [Tooltip("How high above the handle the hand starts.")]
    public float approachHeight = 0.07f;
    public float maxOpacity = 0.3f;

    [Header("Fit on the handle")]
    [Tooltip("Wrist offset back from the handle, along the fingers.")]
    public float wristBack = 0.075f;
    [Tooltip("Wrist offset above the handle when gripping.")]
    public float wristUp = 0.035f;

    private ChessBoard _board;
    private HandGrabInteractableState _a, _b;
    private Hand _left, _right;
    private float _t;
    private bool _done;

    private struct Hand
    {
        public Transform root;
        public GhostHandPose pose;
        public Renderer[] renderers;
        public MaterialPropertyBlock block;
    }

    private struct HandGrabInteractableState
    {
        public Transform handle;
        public Oculus.Interaction.HandGrab.HandGrabInteractable grab;
        public bool Held => grab != null && grab.State == InteractableState.Select;
    }

    private void Start()
    {
        _board = GetComponent<ChessBoard>();
        if (_board == null || _board.handleA == null || _board.handleB == null
            || ghostLeftPrefab == null || ghostRightPrefab == null)
        {
            Debug.LogWarning("[GhostHints] Missing board, handles or ghost prefabs - hints off.");
            enabled = false;
            return;
        }

        _a = Wrap(_board.handleA);
        _b = Wrap(_board.handleB);
        _left = Spawn(ghostLeftPrefab, "GhostHintLeft");
        _right = Spawn(ghostRightPrefab, "GhostHintRight");
        ChessBoard.BoardPlaced += Finish;
    }

    private void OnDestroy() => ChessBoard.BoardPlaced -= Finish;

    private static HandGrabInteractableState Wrap(GameObject handle) => new HandGrabInteractableState
    {
        handle = handle.transform,
        grab = handle.GetComponentInChildren<Oculus.Interaction.HandGrab.HandGrabInteractable>(true)
    };

    // The prefab carries the SDK's own ghost behaviours (HandGhost, puppet, colliders) that
    // expect to be driven by a grab pose. Instantiate it under an inactive parent so none of
    // them ever runs, strip them, and keep only the skinned mesh for GhostHandPose to bend.
    private Hand Spawn(GameObject prefab, string name)
    {
        var holder = new GameObject(name);
        holder.SetActive(false);
        GameObject g = Instantiate(prefab, holder.transform);
        foreach (MonoBehaviour mb in g.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb);
        foreach (Collider c in g.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (Rigidbody rb in g.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);

        g.transform.SetParent(null, false);
        g.name = name;
        Destroy(holder);

        var hand = new Hand
        {
            root = g.transform,
            pose = g.AddComponent<GhostHandPose>(),
            renderers = g.GetComponentsInChildren<Renderer>(true),
            block = new MaterialPropertyBlock()
        };
        SetOpacity(hand, 0f);
        g.SetActive(true);
        return hand;
    }

    private void Finish()
    {
        if (_done) return;
        _done = true;
        if (_left.root != null) Destroy(_left.root.gameObject);
        if (_right.root != null) Destroy(_right.root.gameObject);
        enabled = false;
    }

    private void Update()
    {
        if (_done) return;
        if (_a.Held || _b.Held) { Finish(); return; }
        if (!_a.handle.gameObject.activeInHierarchy || !_b.handle.gameObject.activeInHierarchy)
        {
            SetOpacity(_left, 0f);
            SetOpacity(_right, 0f);
            return;
        }

        _t = (_t + Time.deltaTime) % loop;

        // Which handle is on the player's left decides which hand goes where.
        Camera cam = Camera.main;
        Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;
        bool aIsLeft = Vector3.Dot(_a.handle.position - _b.handle.position, camRight) < 0f;
        Transform leftHandle = aIsLeft ? _a.handle : _b.handle;
        Transform rightHandle = aIsLeft ? _b.handle : _a.handle;
        Vector3 center = (leftHandle.position + rightHandle.position) * 0.5f;

        Animate(_left, leftHandle.position, center);
        Animate(_right, rightHandle.position, center);
    }

    // 0-0.6 s fade in while descending, 0.6-1.0 grip, 1.0-2.2 pull outwards,
    // 2.2-2.6 let go, 2.6-loop fade out. Times scale with 'loop'.
    private void Animate(Hand hand, Vector3 handle, Vector3 center)
    {
        float k = loop / 3.6f;
        float t = _t / k;

        Vector3 outward = Vector3.ProjectOnPlane(handle - center, Vector3.up);
        if (outward.sqrMagnitude < 1e-6f) outward = Vector3.right;
        outward.Normalize();

        float descend = 1f - Mathf.SmoothStep(0f, 1f, t / 0.6f);
        float grip = Mathf.SmoothStep(0f, 1f, (t - 0.6f) / 0.4f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 2.2f) / 0.4f));
        float pull = Mathf.SmoothStep(0f, 1f, (t - 1.0f) / 1.2f);
        float alpha = Mathf.SmoothStep(0f, 1f, t / 0.5f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 2.7f) / 0.7f));

        // Palm down, fingers pointing back over the handle towards the board.
        Vector3 fingers = -outward;
        hand.root.rotation = Quaternion.LookRotation(fingers, Vector3.up);
        Vector3 grab = handle + outward * (pullDistance * pull) + Vector3.up * (approachHeight * descend);
        hand.root.position = grab - fingers * wristBack + Vector3.up * wristUp;

        hand.pose.grip = grip;
        hand.pose.pinch = 0f;
        SetOpacity(hand, alpha * maxOpacity);
    }

    private static void SetOpacity(Hand hand, float opacity)
    {
        if (hand.renderers == null) return;
        foreach (Renderer r in hand.renderers)
        {
            r.GetPropertyBlock(hand.block);
            hand.block.SetFloat("_Opacity", opacity);
            r.SetPropertyBlock(hand.block);
            r.enabled = opacity > 0.001f;
        }
    }
}
