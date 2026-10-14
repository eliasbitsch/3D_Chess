using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WandMeasure
{
    [MenuItem("Wizard Chess/Measure wand")]
    public static void Run()
    {
        const string path = "Assets/Models/ElderWand/ElderWand.fbx";
        ModelImporter mi = (ModelImporter)AssetImporter.GetAtPath(path);
        Debug.Log($"MEASURE importer globalScale={mi.globalScale} useFileScale={mi.useFileScale} " +
                  $"fileScale={mi.fileScale}");

        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        MeshFilter mf = asset.GetComponentInChildren<MeshFilter>();
        Debug.Log($"MEASURE mesh bounds (asset local) = {mf.sharedMesh.bounds.size}");

        EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity", OpenSceneMode.Single);
        Transform wand = null;
        foreach (Transform t in Object.FindObjectsOfType<Transform>(true))
            if (t.name == "ElderWand") { wand = t; break; }

        if (wand == null) { Debug.Log("MEASURE wand not found in scene"); return; }

        Renderer r = wand.GetComponentInChildren<Renderer>();
        Debug.Log($"MEASURE scene: lossyScale={wand.lossyScale} localScale={wand.localScale}");
        Debug.Log($"MEASURE scene: renderer world bounds size={r.bounds.size} " +
                  $"(longest {Mathf.Max(r.bounds.size.x, Mathf.Max(r.bounds.size.y, r.bounds.size.z)):0.000} m)");
        Debug.Log($"MEASURE parent '{wand.parent.name}' lossyScale={wand.parent.lossyScale}");
        EditorApplication.Exit(0);
    }
}
