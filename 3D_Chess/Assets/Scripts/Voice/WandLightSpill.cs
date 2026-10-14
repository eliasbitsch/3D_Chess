using Meta.XR.MRUtilityKit;
using UnityEngine;

/// <summary>
/// Fakes the wand lighting up the real room.
///
/// It cannot be done for real: passthrough is composited by the system, not rendered by
/// our camera, so no Unity light can ever touch it. What DOES work is drawing an additive
/// pool of light onto the spot where real geometry is - the app layer is blended over the
/// passthrough, so bright additive pixels brighten whatever the camera sees underneath.
///
/// MRUK gives us the room mesh, so the pool lands on the actual table instead of floating.
/// </summary>
public class WandLightSpill : MonoBehaviour
{
    [Header("Source")]
    [Tooltip("The wand tip. Defaults to this transform.")]
    [SerializeField] private Transform tip;
    [SerializeField] private WandTipGlow glow;
    [SerializeField] private RemoteWhisperVoiceSource voiceSource;

    [Header("Pool")]
    [SerializeField] private Color lightColor = new Color(1f, 0.86f, 0.55f);
    [Tooltip("Radius of the pool at 1 m distance, in metres.")]
    [SerializeField] private float sizeAtOneMetre = 0.55f;
    [Tooltip("Brightness at the brightest. Additive, so this is a real brightening.")]
    [SerializeField, Range(0f, 2f)] private float maxAlpha = 0.55f;
    [Tooltip("How far the wand can throw light, in metres.")]
    [SerializeField] private float maxDistance = 2.5f;
    [Tooltip("Lift off the surface so the quad does not z-fight with the room mesh.")]
    [SerializeField] private float surfaceOffset = 0.02f;

    [Header("Fallback")]
    [Tooltip("If the room mesh is not hit, project onto the chess board's plane instead. " +
             "Without a fallback the pool simply vanishes - a lesson from the ADA project.")]
    [SerializeField] private bool fallbackToBoard = true;

    [Header("Cost")]
    [Tooltip("Raycasts per second against the room mesh. The pool is smoothed between them.")]
    [SerializeField] private float raysPerSecond = 15f;

    private Transform _pool;
    private Renderer _poolRenderer;
    private MaterialPropertyBlock _block;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    private float _nextRay;
    private Vector3 _targetPos;
    private Quaternion _targetRot;
    private float _targetScale;
    private bool _hasTarget;

    private void Awake()
    {
        if (tip == null) tip = transform;
        if (glow == null) glow = GetComponentInParent<WandTipGlow>();
        if (voiceSource == null) voiceSource = FindObjectOfType<RemoteWhisperVoiceSource>();

        _pool = transform.Find("LightPool");
        if (_pool != null)
        {
            _poolRenderer = _pool.GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
        }
    }

    private void LateUpdate()
    {
        if (_pool == null || _poolRenderer == null) return;

        float level = voiceSource != null ? voiceSource.MicLevel : 0f;
        bool listening = voiceSource != null && voiceSource.IsListening;
        if (!listening) level = 0f;

        if (level <= 0.01f)
        {
            if (_poolRenderer.enabled) _poolRenderer.enabled = false;
            return;
        }

        // Raycasting every frame against the room mesh would be wasteful; the surface is
        // not moving, so a slower rate plus smoothing looks identical.
        if (Time.time >= _nextRay)
        {
            _nextRay = Time.time + 1f / Mathf.Max(1f, raysPerSecond);
            CastForSurface();
        }

        if (!_hasTarget)
        {
            _poolRenderer.enabled = false;
            return;
        }

        _poolRenderer.enabled = true;
        _pool.position = Vector3.Lerp(_pool.position, _targetPos, Time.deltaTime * 12f);
        _pool.rotation = Quaternion.Slerp(_pool.rotation, _targetRot, Time.deltaTime * 12f);
        _pool.localScale = Vector3.one * Mathf.Lerp(_pool.localScale.x, _targetScale, Time.deltaTime * 12f);

        float distance = Vector3.Distance(tip.position, _targetPos);
        // Inverse-square-ish falloff, clamped so it does not blow out up close.
        float falloff = Mathf.Clamp01(1f - (distance / maxDistance));
        falloff *= falloff;

        Color c = lightColor * (maxAlpha * level * falloff);
        c.a = 1f;
        _poolRenderer.GetPropertyBlock(_block);
        _block.SetColor(BaseColor, c);
        _poolRenderer.SetPropertyBlock(_block);
    }

    private void CastForSurface()
    {
        // Straight down from the tip: that is where a held light actually spills.
        Ray ray = new Ray(tip.position, Vector3.down);

        if (MRUK.Instance != null)
        {
            MRUKRoom room = MRUK.Instance.GetCurrentRoom();
            if (room != null && room.Raycast(ray, maxDistance, out RaycastHit hit, out MRUKAnchor _))
            {
                Place(hit.point, hit.normal, hit.distance);
                return;
            }
        }

        // No room geometry (MRUK not ready, or the wand is over an edge). Falling back to
        // the board's own plane keeps the pool alive - and for a table-top game the board
        // is the surface the light should land on anyway.
        if (fallbackToBoard)
        {
            Transform board = BoardPlane();
            if (board != null)
            {
                Plane plane = new Plane(board.up, board.position);
                if (plane.Raycast(ray, out float enter) && enter <= maxDistance)
                {
                    Place(ray.GetPoint(enter), board.up, enter);
                    return;
                }
            }
        }

        _hasTarget = false;
    }

    private void Place(Vector3 point, Vector3 normal, float distance)
    {
        _targetPos = point + normal * surfaceOffset;
        _targetRot = Quaternion.LookRotation(-normal, Vector3.forward);
        _targetScale = sizeAtOneMetre * Mathf.Max(0.25f, distance);
        _hasTarget = true;
    }

    private Transform _board;
    private Transform BoardPlane()
    {
        if (_board == null)
        {
            ChessBoard b = FindObjectOfType<ChessBoard>();
            if (b != null) _board = b.transform;
        }
        return _board;
    }
}
