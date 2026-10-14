using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Turns on just enough post-processing for the wand tip to bloom.
///
/// Three things have to line up, and all three were missing:
///   1. the URP renderer needs a PostProcessData asset (it was null - without it URP
///      silently does no post-processing at all, however many boxes you tick)
///   2. a Volume with a Bloom override has to exist in the scene
///   3. the cameras need renderPostProcessing = true
///
/// Tuned to be cheap on a Quest: half-res, few iterations, no high-quality filtering,
/// and a high threshold so only the glowing tip blooms, not the whole picture.
/// </summary>
public static class BloomSetup
{
    private const string ProfilePath = "Assets/Settings/WandBloomProfile.asset";
    private const string RendererPath = "Assets/New Universal Render Pipeline Asset_Renderer.asset";
    private const string PostProcessDataPath =
        "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

    private static readonly string[] Scenes =
    {
        "Assets/Scenes/MainScene.unity",
        "Assets/Scenes/IntroScene with icon.unity",
    };

    /// <summary>
    /// Turns post-processing back off. On Quest, URP post-processing renders through an
    /// intermediate target and writes opaque alpha - the compositor then has nothing to
    /// blend passthrough into, so the world goes black. Bloom is not worth that trade.
    /// </summary>
    [MenuItem("Wizard Chess/Disable post-processing (restore passthrough)")]
    public static void Disable()
    {
        foreach (string scenePath in Scenes)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            int n = 0;
            foreach (Camera cam in Object.FindObjectsOfType<Camera>(true))
            {
                UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
                if (data == null) continue;
                data.renderPostProcessing = false;
                EditorUtility.SetDirty(data);
                n++;
            }

            GameObject holder = GameObject.Find("PostProcessVolume");
            if (holder != null) holder.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Bloom] {scene.name}: post-processing OFF on {n} camera(s), volume disabled.");
        }
        Debug.Log("BLOOM_OFF");
        EditorApplication.Exit(0);
    }

    [MenuItem("Wizard Chess/Set up bloom")]
    public static void Run()
    {
        if (!EnsurePostProcessData()) return;
        VolumeProfile profile = EnsureProfile();
        if (profile == null) return;

        foreach (string scenePath in Scenes)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            GameObject holder = GameObject.Find("PostProcessVolume");
            if (holder == null)
            {
                holder = new GameObject("PostProcessVolume");
                Debug.Log($"[Bloom] Volume created in {scene.name}.");
            }

            Volume volume = holder.GetComponent<Volume>() ?? holder.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.weight = 1f;
            volume.sharedProfile = profile;
            EditorUtility.SetDirty(volume);

            int cameras = 0;
            foreach (Camera cam in Object.FindObjectsOfType<Camera>(true))
            {
                UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
                if (data == null) continue;
                data.renderPostProcessing = true;
                EditorUtility.SetDirty(data);
                cameras++;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Bloom] {scene.name}: post-processing enabled on {cameras} camera(s).");
        }

        Debug.Log("BLOOM_OK");
        EditorApplication.Exit(0);
    }

    private static bool EnsurePostProcessData()
    {
        ScriptableRendererData renderer =
            AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
        if (renderer == null)
        {
            Debug.LogError($"[Bloom] Renderer asset not found: {RendererPath}");
            return false;
        }

        SerializedObject so = new SerializedObject(renderer);
        SerializedProperty prop = so.FindProperty("postProcessData");
        if (prop == null)
        {
            Debug.LogError("[Bloom] No postProcessData property on the renderer.");
            return false;
        }

        if (prop.objectReferenceValue != null)
        {
            Debug.Log("[Bloom] PostProcessData already assigned.");
            return true;
        }

        Object data = AssetDatabase.LoadAssetAtPath<Object>(PostProcessDataPath);
        if (data == null)
        {
            Debug.LogError($"[Bloom] Could not load {PostProcessDataPath}");
            return false;
        }

        prop.objectReferenceValue = data;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(renderer);
        AssetDatabase.SaveAssets();
        Debug.Log("[Bloom] PostProcessData assigned to the renderer (was null).");
        return true;
    }

    private static VolumeProfile EnsureProfile()
    {
        Directory.CreateDirectory("Assets/Settings");

        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }

        Bloom bloom = profile.Has<Bloom>() ? profile.components.Find(c => c is Bloom) as Bloom
                                           : profile.Add<Bloom>(true);

        bloom.active = true;
        // HDR is off in the URP asset, so colours clamp at 1.0 - a threshold above that
        // would never trigger. 0.85 catches the additive tip and little else.
        bloom.threshold.overrideState = true; bloom.threshold.value = 0.85f;
        bloom.intensity.overrideState = true; bloom.intensity.value = 1.1f;
        bloom.scatter.overrideState = true;   bloom.scatter.value = 0.75f;
        bloom.clamp.overrideState = true;     bloom.clamp.value = 8f;
        bloom.tint.overrideState = true;      bloom.tint.value = new Color(1f, 0.93f, 0.78f);
        bloom.highQualityFiltering.overrideState = true;
        bloom.highQualityFiltering.value = false;      // costly on mobile GPUs
        bloom.downscale.overrideState = true;
        bloom.downscale.value = BloomDownscaleMode.Half;
        bloom.maxIterations.overrideState = true;
        bloom.maxIterations.value = 3;                 // fewer, cheaper blur steps

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Bloom] Profile ready: threshold={bloom.threshold.value} " +
                  $"intensity={bloom.intensity.value} downscale=Half iterations=3");
        return profile;
    }
}
