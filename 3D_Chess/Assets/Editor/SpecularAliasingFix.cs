using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Reduces the white speckle shimmer on the pieces, worst at distance.
///
/// That symptom is specular aliasing, not edge aliasing: MSAA (already 4x here) only
/// smooths geometry edges, never the shading inside a triangle. When a glossy, normal
/// mapped piece shrinks on screen, one pixel covers many normal directions and the
/// highlight flickers on and off between frames.
///
/// Two levers, both cheap:
///   - less smoothness, so highlights are broader and less prone to popping
///   - trilinear + anisotropic filtering, so mip transitions stop shimmering
/// </summary>
public static class SpecularAliasingFix
{
    private static readonly string[] Materials =
    {
        "Assets/Material/Pieces_White.mat",
        "Assets/Material/Pieces_Black.mat",
        "Assets/Material/BlackPiece.mat",
        "Assets/Material/Pieces_Black 1.mat",
        "Assets/Material/Pieces_Black 2.mat",
        "Assets/Material/GryffindorScarf.mat",
        "Assets/Material/HufflepuffScarf.mat",
    };

    // 0.35 keeps a wooden/varnished sheen but stops the highlight from being a pinpoint.
    private const float TargetSmoothness = 0.35f;

    [MenuItem("Wizard Chess/Fix specular shimmer")]
    public static void Run()
    {
        HashSet<string> texturePaths = new HashSet<string>();
        int touched = 0;

        foreach (string path in Materials)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { Debug.Log($"[Shimmer] skipped (missing): {path}"); continue; }

            if (mat.HasProperty("_Smoothness"))
            {
                float before = mat.GetFloat("_Smoothness");
                mat.SetFloat("_Smoothness", Mathf.Min(before, TargetSmoothness));
                Debug.Log($"[Shimmer] {mat.name}: _Smoothness {before:0.00} -> {mat.GetFloat("_Smoothness"):0.00}");
            }

            // When a metallic/gloss map is assigned, URP takes smoothness from its alpha and
            // this scale is what actually limits it. Setting only _Smoothness would do nothing.
            if (mat.HasProperty("_GlossMapScale"))
            {
                float before = mat.GetFloat("_GlossMapScale");
                mat.SetFloat("_GlossMapScale", Mathf.Min(before, TargetSmoothness));
                Debug.Log($"[Shimmer] {mat.name}: _GlossMapScale {before:0.00} -> {mat.GetFloat("_GlossMapScale"):0.00}");
            }

            foreach (string prop in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
            {
                if (!mat.HasProperty(prop)) continue;
                Texture tex = mat.GetTexture(prop);
                if (tex == null) continue;
                string texPath = AssetDatabase.GetAssetPath(tex);
                if (!string.IsNullOrEmpty(texPath)) texturePaths.Add(texPath);
            }

            EditorUtility.SetDirty(mat);
            touched++;
        }

        int textures = 0;
        foreach (string texPath in texturePaths)
        {
            if (AssetImporter.GetAtPath(texPath) is not TextureImporter ti) continue;

            bool changed = false;
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
            if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; changed = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; changed = true; }

            if (changed)
            {
                ti.SaveAndReimport();
                textures++;
                Debug.Log($"[Shimmer] texture: {System.IO.Path.GetFileName(texPath)} -> trilinear, aniso 4, mips on");
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"SHIMMER_OK materials={touched} textures={textures}");
        EditorApplication.Exit(0);
    }
}
