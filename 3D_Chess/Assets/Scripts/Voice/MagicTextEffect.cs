using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Makes a TextMeshPro label look enchanted: every letter hovers up and down on its own,
/// and the text is given real depth by stacking copies of it behind the front face.
///
/// The depth is genuine geometry rather than a drawn shadow, which matters in VR - a fake
/// shadow stays flat when you move your head, stacked layers give real parallax.
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class MagicTextEffect : MonoBehaviour
{
    [Header("Hover")]
    [Tooltip("How far each letter travels, in text units.")]
    [SerializeField] private float waveAmplitude = 6f;
    [SerializeField] private float waveSpeed = 2.2f;
    [Tooltip("Phase shift per character. This is what makes it ripple instead of bounce.")]
    [SerializeField] private float wavePhasePerChar = 0.55f;
    [Tooltip("Slight per-letter tilt, in degrees.")]
    [SerializeField] private float waveTilt = 4f;

    [Header("Depth")]
    [Tooltip("Copies stacked behind the front face. 0 disables the effect.")]
    [SerializeField, Range(0, 20)] private int depthLayers = 16;
    [Tooltip("Spacing between layers, in local units. Must stay SMALL: the canvas is " +
             "scaled to 0.0025, so 2.4 units was already 7 cm and the stack read as a " +
             "second text floating behind the first.")]
    [SerializeField] private float layerSpacing = 0.9f;
    [Tooltip("Colour of the deepest layer; nearer layers fade towards the front colour.")]
    [SerializeField] private Color backColor = new Color(0.35f, 0.22f, 0.03f, 1f);

    private TMP_Text _front;
    private readonly List<TMP_Text> _layers = new List<TMP_Text>();
    private string _syncedText;

    private void Awake()
    {
        _front = GetComponent<TMP_Text>();
        BuildLayers();
    }

    private void BuildLayers()
    {
        // Back to front, so the front face is drawn last and wins the depth test.
        for (int i = depthLayers; i >= 1; i--)
        {
            GameObject go = new GameObject($"DepthLayer{i}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, i * layerSpacing);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            TMP_Text copy = go.AddComponent<TextMeshProUGUI>();
            copy.font = _front.font;
            copy.fontSize = _front.fontSize;
            copy.alignment = _front.alignment;
            copy.enableWordWrapping = _front.enableWordWrapping;
            copy.raycastTarget = false;
            copy.margin = _front.margin;

            // Darker the further back, so the stack reads as a solid extruded body.
            float t = i / (float)Mathf.Max(1, depthLayers);
            copy.color = Color.Lerp(_front.color, backColor, t);

            RectTransform rt = copy.rectTransform;
            RectTransform src = _front.rectTransform;
            rt.anchorMin = src.anchorMin;
            rt.anchorMax = src.anchorMax;
            rt.pivot = src.pivot;
            rt.sizeDelta = src.sizeDelta;
            rt.anchoredPosition = src.anchoredPosition;
            rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, i * layerSpacing);

            _layers.Add(copy);
        }
    }

    private void LateUpdate()
    {
        if (_front == null) return;

        if (_front.text != _syncedText)
        {
            _syncedText = _front.text;
            foreach (TMP_Text layer in _layers) layer.text = _syncedText;
        }

        Animate(_front);
        foreach (TMP_Text layer in _layers) Animate(layer);
    }

    private void Animate(TMP_Text text)
    {
        // ForceMeshUpdate resets the vertices to their laid-out positions, so the offsets
        // below are applied fresh each frame instead of accumulating.
        text.ForceMeshUpdate();
        TMP_TextInfo info = text.textInfo;
        if (info == null || info.characterCount == 0) return;

        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo ch = info.characterInfo[i];
            if (!ch.isVisible) continue;

            Vector3[] verts = info.meshInfo[ch.materialReferenceIndex].vertices;
            int v = ch.vertexIndex;

            float phase = Time.time * waveSpeed + i * wavePhasePerChar;
            Vector3 lift = new Vector3(0f, Mathf.Sin(phase) * waveAmplitude, 0f);

            // Rotate each glyph about its own centre, otherwise the tilt shears the letter.
            Vector3 centre = (verts[v] + verts[v + 2]) * 0.5f;
            Quaternion tilt = Quaternion.Euler(0f, 0f, Mathf.Cos(phase) * waveTilt);

            for (int k = 0; k < 4; k++)
                verts[v + k] = tilt * (verts[v + k] - centre) + centre + lift;
        }

        for (int m = 0; m < info.meshInfo.Length; m++)
        {
            if (info.meshInfo[m].mesh == null) continue;
            info.meshInfo[m].mesh.vertices = info.meshInfo[m].vertices;
            text.UpdateGeometry(info.meshInfo[m].mesh, m);
        }
    }
}
