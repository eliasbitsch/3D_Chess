using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes the intro backdrop actually hide the room.
///
/// On Quest the compositor decides what shows through by the alpha in our framebuffer.
/// A transparent-blended material never writes full alpha, so passthrough keeps bleeding
/// through the picture however opaque the sprite and CanvasGroups are - which is exactly
/// what the headset screenshot showed: doorway and desk visible straight through Hogwarts.
/// </summary>
public static class IntroBackdropOpaque
{
    [MenuItem("Wizard Chess/Make intro backdrop opaque")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/IntroScene with icon.unity",
                                                   OpenSceneMode.Single);

        foreach (Renderer r in Object.FindObjectsOfType<Renderer>(true))
        {
            if (!r.name.Contains("Backgound") && !r.name.Contains("Background")) continue;

            Material mat = r.sharedMaterial;
            Debug.Log($"[Backdrop] '{r.name}' uses material '{(mat ? mat.name : "<none>")}' " +
                      $"shader '{(mat && mat.shader ? mat.shader.name : "<none>")}' " +
                      $"queue={(mat ? mat.renderQueue : -1)}");
            if (mat == null) continue;

            MakeOpaque(mat);
            EditorUtility.SetDirty(mat);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("BACKDROP_OK");
        EditorApplication.Exit(0);
    }

    private static void MakeOpaque(Material m)
    {
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);   // URP: opaque
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.One);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.Zero);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 1f);
        if (m.HasProperty("_Mode")) m.SetFloat("_Mode", 0f);          // built-in standard

        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Geometry;

        foreach (string prop in new[] { "_BaseColor", "_Color", "_TintColor" })
        {
            if (!m.HasProperty(prop)) continue;
            Color c = m.GetColor(prop);
            c.a = 1f;
            m.SetColor(prop, c);
        }

        Debug.Log($"[Backdrop] '{m.name}' set to opaque, queue={m.renderQueue}.");
    }
}
