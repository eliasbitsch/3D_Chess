using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.IO;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR;

// Headless build entry point for Wizard's Chess -> Meta Quest 3 (ARM64 / IL2CPP).
public static class QuestBuild
{
    public static void BuildAPK()
    {
        string[] scenes =
        {
            "Assets/Scenes/IntroScene with icon.unity",
            "Assets/Scenes/MainScene.unity",
        };

        Directory.CreateDirectory("Builds");
        string outPath = "Builds/WizardsChess.apk";

        // Make sure we are actually on the Android target.
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        }

        // The bundled SDK only ships android-33/34/35 and lives under read-only
        // Program Files, so Gradle cannot download+license android-32 (the project
        // default). Target an already-installed platform to avoid that entirely.
        // Irrelevant for a sideloaded dev build.
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;

        ApplyUnity6Requirements();

        // No symbols.zip next to a sideloaded dev build; it also costs GBs on a full C:.
#pragma warning disable 618
        EditorUserBuildSettings.androidCreateSymbols = AndroidCreateSymbols.Disabled;
#pragma warning restore 618

        var opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        BuildSummary s = report.summary;

        if (s.result == BuildResult.Succeeded)
        {
            Debug.Log($"BUILD_SUCCESS path={s.outputPath} sizeBytes={s.totalSize}");
            EditorApplication.Exit(0);
        }
        else
        {
            Debug.LogError($"BUILD_FAILED result={s.result} errors={s.totalErrors}");
            EditorApplication.Exit(1);
        }
    }

    // Two settings the OpenXR build validation refuses to build without since Unity 6:
    // GameActivity as the Android entry point (the custom AndroidManifest.xml names
    // UnityPlayerGameActivity to match), and the Composition Layers feature, because the
    // Meta SDK pulls in the com.unity.xr.compositionlayers package. Idempotent.
    public static void ApplyUnity6Requirements()
    {
        if (PlayerSettings.Android.applicationEntry != AndroidApplicationEntry.GameActivity)
        {
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
            Debug.Log("[QuestBuild] Android entry point -> GameActivity");
        }

        OpenXRSettings android = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (android == null) return;
        foreach (var feature in android.GetFeatures())
        {
            // com.unity.xr.meta-openxr switches its hidden life-cycle feature on through
            // EditorApplication.delayCall, which never runs in batchmode. Left off, the build
            // drops libUnityARFoundationMeta.so and the app crashes in OVRPlugin on start.
            if (feature != null && feature.GetType().Name == "OpenXRLifeCycleFeature" && !feature.enabled)
            {
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
                Debug.Log("[QuestBuild] Meta OpenXR life-cycle feature -> on");
            }
            if (feature != null && feature.GetType().Name == "OpenXRCompositionLayersFeature" && !feature.enabled)
            {
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
                Debug.Log("[QuestBuild] OpenXR Composition Layers Support -> on");
            }
        }
        AssetDatabase.SaveAssets();
    }
}
