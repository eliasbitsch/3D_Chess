using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click import setup for the Elder Wand asset.
///
/// The source textures are 4096x4096 - fine on a desktop, wasteful on a Quest for an
/// object the size of a stick. Unity downsamples at import, so this only has to be set
/// once; the oversized files on disk never reach the APK.
/// </summary>
public static class ElderWandSetup
{
    private const string Folder = "Assets/Models/ElderWand";
    private const string ModelPath = Folder + "/ElderWand.fbx";
    private const string MaterialPath = Folder + "/ElderWand.mat";

    private const string Albedo = Folder + "/textures/DefaultMaterial_albedo.jpg";
    private const string Normal = Folder + "/textures/DefaultMaterial_normal.png";
    private const string Occlusion = Folder + "/textures/DefaultMaterial_AO.jpg";

    // The FBX is 9.79 units long with UnitScaleFactor 1.0, i.e. it imports as ~9.8 cm.
    // A wand is about 35 cm, so scale it up accordingly.
    private const float TargetLengthMeters = 0.35f;
    private const float NativeLengthMeters = 0.0979f;

    // Plenty for an object held at arm's length; drop to 512 if you need the memory back.
    private const int MaxTextureSize = 1024;

    [MenuItem("Wizard Chess/Set up Elder Wand")]
    public static void Run()
    {
        if (AssetImporter.GetAtPath(ModelPath) is not ModelImporter model)
        {
            Debug.LogError($"[ElderWand] No model at {ModelPath}. Did the import finish?");
            return;
        }

        ConfigureModel(model);
        ConfigureTexture(Albedo, sRgb: true, normalMap: false);
        ConfigureTexture(Normal, sRgb: false, normalMap: true);
        ConfigureTexture(Occlusion, sRgb: false, normalMap: false);

        CreateMaterial();

        AssetDatabase.Refresh();
        Debug.Log($"[ElderWand] Done. Material at {MaterialPath}. " +
                  "Drop the FBX under RightControllerInHandAnchor and rotate 90 deg on Y " +
                  "so the wand points along the controller's forward axis.");
    }

    private static void ConfigureModel(ModelImporter model)
    {
        model.globalScale = TargetLengthMeters / NativeLengthMeters;
        model.importCameras = false;
        model.importLights = false;
        model.importAnimation = false;
        model.importBlendShapes = false;
        // A static prop needs neither rig nor per-instance material extraction.
        model.animationType = ModelImporterAnimationType.None;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.SaveAndReimport();
    }

    private static void ConfigureTexture(string path, bool sRgb, bool normalMap)
    {
        if (AssetImporter.GetAtPath(path) is not TextureImporter texture)
        {
            Debug.LogWarning($"[ElderWand] Texture missing: {path}");
            return;
        }

        texture.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        texture.sRGBTexture = sRgb;
        texture.maxTextureSize = MaxTextureSize;
        texture.mipmapEnabled = true;

        // ASTC is the format Quest hardware actually wants.
        TextureImporterPlatformSettings android = texture.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = MaxTextureSize;
        android.format = TextureImporterFormat.ASTC_6x6;
        texture.SetPlatformTextureSettings(android);

        texture.SaveAndReimport();
    }

    private static void CreateMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            Debug.LogError("[ElderWand] URP/Lit shader not found.");
            return;
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        material.shader = shader;

        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Albedo));
        material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Normal));
        material.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Occlusion));
        material.EnableKeyword("_NORMALMAP");
        material.EnableKeyword("_OCCLUSIONMAP");

        // The asset ships a ROUGHNESS map, but URP/Lit expects SMOOTHNESS (the inverse) and
        // reads it from a metallic/specular map's alpha - a raw roughness texture cannot be
        // plugged in as-is. A constant is close enough for varnished wood; invert the map in
        // an image editor and pack it into _MetallicGlossMap if you want the detail back.
        material.SetFloat("_Smoothness", 0.35f);
        material.SetFloat("_Metallic", 0f);

        // WandTipGlow drives _EmissionColor through a MaterialPropertyBlock, which only has
        // an effect if the keyword is enabled on the material itself. Start black = no glow.
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        material.SetColor("_EmissionColor", Color.black);

        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
    }
}
