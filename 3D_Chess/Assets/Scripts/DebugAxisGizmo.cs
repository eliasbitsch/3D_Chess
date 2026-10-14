using UnityEngine;

/// <summary>
/// Draws the local axes of whatever it sits on, so you can say "rotate around the red one"
/// instead of guessing. Red = X, Green = Y, Blue = Z, each with a letter at its end.
/// Turn off (or remove) once the orientation is settled.
/// </summary>
public class DebugAxisGizmo : MonoBehaviour
{
    [SerializeField] private bool show = true;
    [Tooltip("Length of each axis bar, in metres.")]
    [SerializeField] private float length = 0.12f;
    [SerializeField] private float thickness = 0.004f;

    private Transform _root;

    private void Start()
    {
        if (!show) return;
        Build();
    }

    private void Build()
    {
        if (_root != null) return;

        _root = new GameObject("DebugAxes").transform;
        _root.SetParent(transform, false);

        Bar(Vector3.right,   Color.red,   "X");
        Bar(Vector3.up,      Color.green, "Y");
        Bar(Vector3.forward, Color.blue,  "Z");
    }

    private void Bar(Vector3 dir, Color color, string label)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = "Axis" + label;
        Destroy(bar.GetComponent<Collider>());
        bar.transform.SetParent(_root, false);

        // Cube runs -0.5..0.5, so offset by half the length to start at the origin.
        bar.transform.localPosition = dir * (length * 0.5f);
        bar.transform.localRotation = Quaternion.identity;
        bar.transform.localScale =
            new Vector3(Mathf.Abs(dir.x) > 0 ? length : thickness,
                        Mathf.Abs(dir.y) > 0 ? length : thickness,
                        Mathf.Abs(dir.z) > 0 ? length : thickness);

        Renderer r = bar.GetComponent<Renderer>();
        // URP/Unlit so the bars read as flat colour regardless of scene lighting.
        Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        Material m = new Material(s);
        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        // A small tip cube marks the positive direction.
        GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tip.name = "Tip" + label;
        Destroy(tip.GetComponent<Collider>());
        tip.transform.SetParent(_root, false);
        tip.transform.localPosition = dir * (length * 1.08f);
        tip.transform.localScale = Vector3.one * (thickness * 3f);
        Renderer tr = tip.GetComponent<Renderer>();
        tr.sharedMaterial = m;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.receiveShadows = false;
    }
}
