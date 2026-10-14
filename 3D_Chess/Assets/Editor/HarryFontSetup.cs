using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Builds a DYNAMIC TextMeshPro font asset from HARRYP__.TTF.
///
/// The font asset shipped with the project is a static atlas with 48 glyphs - enough for
/// the few words it was made for, but missing nine of ten digits and K, N, O, U, X, Y, Z.
/// Recognised speech ("Knight to f3") would render mostly blank. A dynamic asset renders
/// whatever glyph it is asked for, straight from the TTF, so any text works.
/// </summary>
public static class HarryFontSetup
{
    public const string AssetPath = "Assets/TextMesh Pro/Fonts/HARRYP Dynamic SDF.asset";
    private const string TtfPath = "Assets/TextMesh Pro/Fonts/HARRYP__.TTF";

    [MenuItem("Wizard Chess/Build dynamic Harry font")]
    public static TMP_FontAsset Run()
    {
        TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath);
        if (existing != null) { Debug.Log("[HarryFont] Already built."); return existing; }

        Font ttf = AssetDatabase.LoadAssetAtPath<Font>(TtfPath);
        if (ttf == null) { Debug.LogError($"[HarryFont] TTF not found: {TtfPath}"); return null; }

        TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(
            ttf,
            samplingPointSize: 90,
            atlasPadding: 9,
            renderMode: GlyphRenderMode.SDFAA,
            atlasWidth: 1024,
            atlasHeight: 1024,
            atlasPopulationMode: AtlasPopulationMode.Dynamic,
            enableMultiAtlasSupport: true);

        if (fa == null) { Debug.LogError("[HarryFont] CreateFontAsset returned null."); return null; }

        fa.name = "HARRYP Dynamic SDF";
        AssetDatabase.CreateAsset(fa, AssetPath);

        // The atlas texture and material live inside the asset file.
        if (fa.atlasTextures != null && fa.atlasTextures.Length > 0)
        {
            fa.atlasTextures[0].name = "HARRYP Dynamic Atlas";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
        }
        if (fa.material != null)
        {
            fa.material.name = "HARRYP Dynamic SDF Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"HARRYFONT_OK {AssetPath}");
        return fa;
    }
}
