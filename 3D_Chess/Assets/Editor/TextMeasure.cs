using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TextMeasure
{
    [MenuItem("Wizard Chess/Measure intro text")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/IntroScene with icon.unity", OpenSceneMode.Single);

        foreach (TMP_Text t in Object.FindObjectsOfType<TMP_Text>(true))
        {
            if (t.name != "LogoText New" && t.name != "PressAPrompt") continue;

            t.ForceMeshUpdate();
            RectTransform rt = t.rectTransform;
            Bounds b = t.textBounds;               // bounds of the glyphs, in local space

            Debug.Log($"TXT {t.name,-14} font={t.font.name,-22} align={t.horizontalAlignment} " +
                      $"size={t.fontSize}");
            Debug.Log($"TXT {t.name,-14} rect anchoredPos={rt.anchoredPosition} sizeDelta={rt.sizeDelta} " +
                      $"pivot={rt.pivot}");
            Debug.Log($"TXT {t.name,-14} glyphs centre={b.center} extents={b.extents} " +
                      $"margin={t.margin}");
            Debug.Log($"TXT {t.name,-14} worldPos={rt.position}");
        }
        EditorApplication.Exit(0);
    }
}
