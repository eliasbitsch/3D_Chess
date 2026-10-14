using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.IO;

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
}
