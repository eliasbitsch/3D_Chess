using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Puts PiecesReturnHome on the GameManager object in MainScene - which in this scene is
/// the 'Chess board' object itself, since GameManager sits on the board.
///
/// That placement matters: the flourish reads pieces through GetComponentInParent, and it
/// must not sit on a piece, because pieces are deactivated when captured and a coroutine
/// on a deactivated object stops dead.
///
/// Idempotent - a second run reports alreadyOk.
/// </summary>
public static class ReturnHomeSetup
{
    [MenuItem("Wizard Chess/Set up return-home flourish")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity",
                                                   OpenSceneMode.Single);

        GameManager manager = Object.FindObjectOfType<GameManager>();
        if (manager == null)
        {
            Debug.LogError("[ReturnHome] No GameManager in MainScene; nothing to attach to.");
            EditorApplication.Exit(1);
            return;
        }

        PiecesReturnHome existing = manager.GetComponent<PiecesReturnHome>();
        if (existing != null)
        {
            Debug.Log($"[ReturnHome] alreadyOk - already on '{manager.name}'.");
        }
        else
        {
            manager.gameObject.AddComponent<PiecesReturnHome>();
            EditorUtility.SetDirty(manager.gameObject);
            Debug.Log($"[ReturnHome] Added PiecesReturnHome to '{manager.name}'.");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        Debug.Log("RETURN_HOME_OK");
        EditorApplication.Exit(0);
    }
}
