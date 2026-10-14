using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Two leftovers from earlier versions of the project.
///
/// VoiceMoveInterpreter is the old Wit-based pipeline. It still writes to the same
/// transcript popup as the new VoiceInputController, so both fight over one label -
/// which is why "Say your move" appeared twice and overlapping.
///
/// The intro has TWO backdrop CanvasGroups; IntroSequence only drives one, so the other
/// stayed at 0.8 and kept the title looking washed out however the driven one was set.
/// </summary>
public static class CleanupLegacy
{
    [MenuItem("Wizard Chess/Clean up legacy bits")]
    public static void Run()
    {
        Scene main = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity", OpenSceneMode.Single);
        foreach (VoiceMoveInterpreter old in Object.FindObjectsOfType<VoiceMoveInterpreter>(true))
        {
            old.enabled = false;
            EditorUtility.SetDirty(old);
            Debug.Log($"[Cleanup] Disabled legacy VoiceMoveInterpreter on '{old.name}'.");
        }
        EditorSceneManager.MarkSceneDirty(main);
        EditorSceneManager.SaveScene(main);

        Scene intro = EditorSceneManager.OpenScene("Assets/Scenes/IntroScene with icon.unity",
                                                   OpenSceneMode.Single);
        foreach (CanvasGroup group in Object.FindObjectsOfType<CanvasGroup>(true))
        {
            if (!group.name.StartsWith("BackgroundArt")) continue;
            group.alpha = 1f;
            EditorUtility.SetDirty(group);
            Debug.Log($"[Cleanup] '{group.name}' alpha -> 1.");
        }
        EditorSceneManager.MarkSceneDirty(intro);
        EditorSceneManager.SaveScene(intro);

        Debug.Log("CLEANUP_OK");
        EditorApplication.Exit(0);
    }
}
