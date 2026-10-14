using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Stops the chess pieces from casting shadows.
///
/// On Quest the pieces sit right on the board, so their shadows are tiny and land almost
/// entirely under the piece that casts them - they add nothing readable. What they do add
/// is flicker: the shadow map resolution over a board this small puts the cascade edge
/// straight through the pieces, so the shadows crawl as the head moves.
///
/// Only the pieces are touched. The board keeps its own shadow settings and the lighting
/// is untouched, so this cannot darken the scene.
///
/// Idempotent - a second run reports alreadyOk and changes nothing.
/// </summary>
public static class PieceShadowsOff
{
    [MenuItem("Wizard Chess/Turn off piece shadows")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity",
                                                   OpenSceneMode.Single);

        int changed = 0;
        int alreadyOk = 0;

        foreach (ChessPiece piece in Object.FindObjectsOfType<ChessPiece>(true))
        {
            // Renderers live inside the imported FBX, so this has to reach the children.
            foreach (Renderer r in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (r.shadowCastingMode == ShadowCastingMode.Off)
                {
                    alreadyOk++;
                    continue;
                }

                r.shadowCastingMode = ShadowCastingMode.Off;
                EditorUtility.SetDirty(r);
                changed++;
            }
        }

        Debug.Log($"[PieceShadows] {changed} renderer(s) set to ShadowCastingMode.Off, " +
                  $"{alreadyOk} already off.");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        Debug.Log("PIECE_SHADOWS_OK");
        EditorApplication.Exit(0);
    }
}
