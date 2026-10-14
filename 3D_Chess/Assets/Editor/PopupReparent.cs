using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Moves the floating transcript popup out of the disabled Wit "App Voice Experience"
/// branch. An inactive ancestor disables the whole subtree, so the component never ran
/// its Awake and FindObjectOfType could not see it - the text had nowhere to go.
/// </summary>
public static class PopupReparent
{
    [MenuItem("Wizard Chess/Fix transcript popup parent")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity", OpenSceneMode.Single);

        FloatingTranscriptPopup popup =
            Object.FindObjectsOfType<FloatingTranscriptPopup>(true).Length > 0
                ? Object.FindObjectsOfType<FloatingTranscriptPopup>(true)[0]
                : null;

        if (popup == null) { Debug.LogError("[Popup] Not found in the scene."); return; }

        Transform t = popup.transform;
        Debug.Log($"[Popup] '{t.name}' parent was '{(t.parent ? t.parent.name : "<root>")}', " +
                  $"activeInHierarchy={popup.gameObject.activeInHierarchy}");

        t.SetParent(null, true);          // keep world position
        popup.gameObject.SetActive(true);

        Debug.Log($"[Popup] now at scene root, activeInHierarchy={popup.gameObject.activeInHierarchy}");

        EditorUtility.SetDirty(popup);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("POPUP_OK");
        EditorApplication.Exit(0);
    }
}
