using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;
using Meta.XR.MRUtilityKit;
using System; // for Action

public class ChessBoard : MonoBehaviour
{
    public GameObject handleA;
    public GameObject handleB;

    public bool do_snap_down = true;

    OVRSpatialAnchor anchorA;
    OVRSpatialAnchor anchorB;

    HandGrabInteractable grabbableA;
    HandGrabInteractable grabbableB;
    bool was_grabbedA = false;
    bool was_grabbedB = false;

    float original_distance;
    Vector3 original_scale;
    Vector3 anchor_original_scale;

    bool update_chessboard_pos = true;

    // Raised once when board placement is finished
    public static event Action BoardPlaced;

    // Raised when the house is confirmed and pieces become movable - the game proper begins.
    public static event Action GameBegan;

    void set_handle_active(bool active)
    {
        handleA.SetActive(active);
        handleB.SetActive(active);
    }

    void set_pieces_grabbable(bool grab_enabled)
    {
        foreach (HandGrabInteractable grab in gameObject.GetComponentsInChildren<HandGrabInteractable>())
        {
            grab.enabled = grab_enabled;
        }
    }

    // Start is called before the first frame update
    void Start()
    {
        anchorA = handleA.GetComponent<OVRSpatialAnchor>();
        anchorB = handleB.GetComponent<OVRSpatialAnchor>();

        grabbableA = handleA.GetComponent<HandGrabInteractable>();
        grabbableB = handleB.GetComponent<HandGrabInteractable>();

        original_scale = transform.localScale;
        anchor_original_scale = handleA.transform.localScale;
        original_distance = (handleA.transform.position - handleB.transform.position).magnitude;

        set_handle_active(true);
        set_pieces_grabbable(false);
        PlaceChessBoard();

        if (OVRManager.display != null)
            OVRManager.display.RecenteredPose += OnRecentered;
    }

    void OnDestroy()
    {
        if (OVRManager.display != null)
            OVRManager.display.RecenteredPose -= OnRecentered;
    }

    // ---- recenter -------------------------------------------------------------------
    // Holding the Meta button means "put things in front of me". The handles carry spatial
    // anchors, and an anchor that has lost its localisation (Guardian paused, new space,
    // tracking loss) can report a pose metres away - the board ended up 10 m under the
    // floor once. So a recenter drops the anchors and lays the board out afresh.

    [Header("Recenter")]
    [Tooltip("Gap between your feet and the near edge of the board, in metres.")]
    public float recenterGap = 0.35f;
    [Tooltip("Boards up to this width sit at table height; wider ones go on the floor.")]
    public float tableBoardMaxWidth = 1.2f;
    [Tooltip("How far below the eyes a table-sized board sits.")]
    public float tableDropBelowEyes = 0.55f;

    void OnRecentered()
    {
        StartCoroutine(BringIntoViewNextFrame());
    }

    System.Collections.IEnumerator BringIntoViewNextFrame()
    {
        yield return null;   // the head pose is only re-expressed one frame after the event
        BringIntoView();
    }

    /// <summary>Lays the board out straight in front of the player, keeping its size.</summary>
    public void BringIntoView()
    {
        Camera cam = Camera.main;
        if (cam == null || handleA == null || handleB == null) return;
        Transform head = cam.transform;

        // An anchor rewrites its transform every frame; it has to go before we can move.
        if (anchorA != null) Destroy(anchorA);
        if (anchorB != null) Destroy(anchorB);
        anchorA = null;
        anchorB = null;

        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        float width = (handleA.transform.position - handleB.transform.position).magnitude;
        if (width < 0.05f) width = original_distance;

        // Keep whichever side faced the player before: turn A->B as little as possible.
        Vector3 ab = Vector3.ProjectOnPlane(handleB.transform.position - handleA.transform.position, Vector3.up);
        if (Vector3.Dot(ab, right) < 0f) right = -right;

        Vector3 center = head.position + forward * (recenterGap + width * 0.5f);
        center.y = width <= tableBoardMaxWidth
            ? head.position.y - tableDropBelowEyes
            : FloorBelow(center, head.position.y - 1.6f);

        handleA.transform.position = center - right * (width * 0.5f);
        handleB.transform.position = center + right * (width * 0.5f);
        PlaceChessBoard();
        Debug.Log($"[ChessBoard] Recentered: board {width:F2} m wide at {center}.");
    }

    float FloorBelow(Vector3 point, float fallback)
    {
        MRUKRoom room = MRUK.Instance != null ? MRUK.Instance.GetCurrentRoom() : null;
        if (room != null && room.Raycast(new Ray(point + Vector3.up * 2f, Vector3.down), 10f,
                                         out RaycastHit hit, out MRUKAnchor _)
            && Vector3.Dot(hit.normal, Vector3.up) > 0.7f)
            return hit.point.y;
        return fallback;
    }

    // Update is called once per frame
    void LateUpdate()
    {
        if (handleA != null && handleB != null && update_chessboard_pos)
        {
            if (grabbableA.State == InteractableState.Select || grabbableB.State == InteractableState.Select)
            {
                PlaceChessBoard();

                if (grabbableA.State == InteractableState.Select)
                    was_grabbedA = true;
                else
                    was_grabbedB = true;
            }
            else if (was_grabbedA || was_grabbedB)
            {
                if (do_snap_down)
                {
                    // snap released to floor, (if other is also not currently grabbed snap it to the other's new position)

                    if (was_grabbedA && grabbableA.State != InteractableState.Select)
                    {
                        handleA.transform.position = snap_down(handleA.transform.position);
                    }

                    if (was_grabbedB && grabbableB.State != InteractableState.Select)
                    {
                        handleB.transform.position = snap_down(handleB.transform.position);
                    }

                    if (!was_grabbedA)
                    {
                        Vector3 new_pos = handleA.transform.position;
                        new_pos.y = handleB.transform.position.y;

                        handleA.transform.position = new_pos;
                    }

                    if (!was_grabbedB)
                    {
                        Vector3 new_pos = handleB.transform.position;
                        new_pos.y = handleA.transform.position.y;

                        handleB.transform.position = new_pos;
                    }
                }
                PlaceChessBoard();

                Debug.Log("Release");
                if (was_grabbedA && grabbableA.State != InteractableState.Select)
                {
                    Debug.LogWarning("Release A");
                    was_grabbedA = false;
                }
                if (was_grabbedB && grabbableB.State != InteractableState.Select)
                {
                    Debug.LogWarning("Release B");
                    was_grabbedB = false;
                }
            }
        }
    }

    Vector3 snap_down(Vector3 pos)
    {
        Ray down = new Ray(pos, Vector3.down);

        var hit = new RaycastHit();
        MRUKAnchor anchorHit = null;
        if (!(MRUK.Instance.GetCurrentRoom().Raycast(down, Mathf.Infinity, out hit, out anchorHit)))
        {
            Debug.LogError("Missed room");
            return pos;
        }

        bool isCeiling = Vector3.Dot(hit.normal, Vector3.down) > 0.7f;
        if (isCeiling)
        {
            Debug.LogError("Hit ceiling");
            return pos;
        }

        return hit.point;
    }

    void PlaceChessBoard()
    {
        Vector3 a = handleA.transform.position;
        Vector3 b = handleB.transform.position;

        // Midpoint between anchors
        Vector3 center = (a + b) / 2f;

        // Direction from A to B
        Vector3 direction = (b - a).normalized;

        // Rotation aligning X-axis of the board with the anchor line
        Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);

        //try rotate 90 degrees on Y to match chessboard orientation
        Quaternion rotation2 = rotation * Quaternion.Euler(0, 90, 0);
        transform.SetPositionAndRotation(center, rotation2);
        // The anchors live on the handles, so the handle transforms are the ones to turn -
        // going through the handle keeps this working once the anchor component is gone.
        handleA.transform.rotation = rotation;
        handleB.transform.rotation = Quaternion.LookRotation((a - b).normalized, Vector3.up);

        transform.localScale = original_scale / original_distance * (handleA.transform.position - handleB.transform.position).magnitude;
        handleA.transform.localScale = anchor_original_scale / original_distance * (handleA.transform.position - handleB.transform.position).magnitude;
        handleB.transform.localScale = anchor_original_scale / original_distance * (handleA.transform.position - handleB.transform.position).magnitude;
    }

    [Tooltip("Keep the grab handles usable after placing, so the board can be moved " +
             "and resized during the game instead of only once at the start.")]
    public bool keepHandlesAfterPlacing = true;

    public void finish_placement()
    {
        if (!keepHandlesAfterPlacing)
        {
            handleA.SetActive(false);
            handleB.SetActive(false);
            update_chessboard_pos = false;
        }
        Debug.Log("[ChessBoard] Board placement finished.");
        BoardPlaced?.Invoke();

    }

    public void begin_game()
    {
        set_pieces_grabbable(true);
        GameBegan?.Invoke();
    }
}