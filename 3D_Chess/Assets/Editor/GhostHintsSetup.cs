using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Puts HandleGhostHints on the ChessBoard in MainScene and points it at the Interaction
/// SDK's OpenXR ghost hand prefabs. Those live in a package, so a runtime script cannot
/// load them by itself - the reference has to be serialized here.
///
/// Idempotent - a second run reports alreadyOk.
/// </summary>
public static class GhostHintsSetup
{
    private const string Root = "Packages/com.meta.xr.sdk.interaction/Runtime/Prefabs/HandGrab/";

    [MenuItem("Wizard Chess/Set up handle ghost hands")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity", OpenSceneMode.Single);

        var left = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "OpenXRGhost-LeftHand.prefab");
        var right = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "OpenXRGhost-RightHand.prefab");
        ChessBoard board = Object.FindObjectOfType<ChessBoard>(true);
        if (left == null || right == null || board == null)
        {
            Debug.LogError($"[GhostHints] left={left} right={right} board={board} - cannot wire.");
            EditorApplication.Exit(1);
            return;
        }

        HandleGhostHints hints = board.GetComponent<HandleGhostHints>();
        bool added = hints == null;
        if (added) hints = board.gameObject.AddComponent<HandleGhostHints>();

        bool changed = added || hints.ghostLeftPrefab != left || hints.ghostRightPrefab != right;
        hints.ghostLeftPrefab = left;
        hints.ghostRightPrefab = right;

        if (changed)
        {
            EditorUtility.SetDirty(hints);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[GhostHints] Wired on '{board.name}'.");
        }
        else
        {
            Debug.Log($"[GhostHints] alreadyOk on '{board.name}'.");
        }

        Debug.Log("GHOST_HINTS_OK");
        EditorApplication.Exit(0);
    }
}
