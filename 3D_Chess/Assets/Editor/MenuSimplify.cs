using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// One way into the game instead of two: the quick-start shortcut is removed and the
/// remaining button says what it does. Choosing a house is now always part of starting.
/// </summary>
public static class MenuSimplify
{
    [MenuItem("Wizard Chess/Simplify start menu")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity", OpenSceneMode.Single);

        foreach (TMP_Text label in Object.FindObjectsOfType<TMP_Text>(true))
        {
            string text = label.text.Trim();

            if (text == "Quickstart Game")
            {
                // The label sits several levels below the button, so walk up to it.
                Button button = label.GetComponentInParent<Button>(true);
                GameObject target = button != null ? button.gameObject : label.gameObject;
                target.SetActive(false);
                EditorUtility.SetDirty(target);
                Debug.Log($"[Menu] Disabled '{target.name}' (was the Quickstart button).");
            }
            else if (text == "Advanced Setup")
            {
                label.text = "Start Game";
                EditorUtility.SetDirty(label);
                Debug.Log("[Menu] 'Advanced Setup' renamed to 'Start Game'.");
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("MENU_OK");
        EditorApplication.Exit(0);
    }
}
