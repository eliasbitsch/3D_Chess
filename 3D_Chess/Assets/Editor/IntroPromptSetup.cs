using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Creates the "Press A Button to start" label in the intro scene using the project's
/// Harry Potter font, and hands it to IntroSequence.
///
/// IntroSequence can build this label at runtime, but only with TMP's default font
/// (LiberationSans), which clashes with the logo. A real scene object lets the themed
/// font be assigned - and lets you nudge it by hand afterwards.
/// </summary>
public static class IntroPromptSetup
{
    private const string ScenePath = "Assets/Scenes/IntroScene with icon.unity";
    private const string FontPath = "Assets/TextMesh Pro/Fonts/HARRYP__ SDF.asset";
    private const string ObjectName = "PressAPrompt";

    [MenuItem("Wizard Chess/Set up intro start prompt")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        IntroSequence intro = Object.FindObjectOfType<IntroSequence>();
        if (intro == null) { Debug.LogError("[IntroPrompt] No IntroSequence in the scene."); return; }
        if (intro.logoRect == null || intro.logoRect.parent == null)
        {
            Debug.LogError("[IntroPrompt] IntroSequence.logoRect is not assigned.");
            return;
        }

        // Der Prompt wird jetzt als zweite Zeile im Logo gerendert.
        TMP_Text logoTmp = intro.logoRect.GetComponent<TMP_Text>();
        if (logoTmp != null)
        {
            intro.logoText = logoTmp;
            // Harry-Potter-Gold statt Weiss.
            logoTmp.color = new Color32(0xD3, 0xA6, 0x25, 0xFF);
            EditorUtility.SetDirty(logoTmp);
            Transform stale = intro.logoRect.parent.Find(ObjectName);
            if (stale != null) { Object.DestroyImmediate(stale.gameObject); }
            intro.pressPromptText = null;
            EditorUtility.SetDirty(intro);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"INTRO_PROMPT_OK inline in '{logoTmp.name}' size={intro.promptSizePercent}% " +
                      $"font={logoTmp.font.name}");
            EditorApplication.Exit(0);
            return;
        }

        TMP_FontAsset font = HarryFontSetup.Run()
                             ?? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { Debug.LogError($"[IntroPrompt] Font not found at {FontPath}"); return; }

        RectTransform parent = (RectTransform)intro.logoRect.parent;

        // Reuse the object if this has already run, so repeat runs stay idempotent.
        Transform existing = parent.Find(ObjectName);
        TextMeshProUGUI text = existing != null
            ? existing.GetComponent<TextMeshProUGUI>()
            : null;

        if (text == null)
        {
            GameObject go = new GameObject(ObjectName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            text = go.AddComponent<TextMeshProUGUI>();
        }

        RectTransform rect = text.rectTransform;
        rect.anchorMin = intro.logoRect.anchorMin;
        rect.anchorMax = intro.logoRect.anchorMax;
        rect.pivot = intro.logoRect.pivot;
        rect.localScale = Vector3.one;
        rect.sizeDelta = new Vector2(intro.logoRect.sizeDelta.x, intro.promptFontSize * 2f);
        rect.anchoredPosition = intro.logoRect.anchoredPosition
                                + new Vector2(intro.promptOffsetX, intro.promptOffsetY);

        text.font = font;
        text.text = intro.promptMessage;
        text.fontSize = intro.promptFontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        text.color = new Color(0.87f, 0.78f, 0.51f); // warm gold, matching the logo

        // The logo's TMP has hand-dragged margins (right = -3213), which shift its glyphs
        // ~1452 units right of its rect centre. Copying the horizontal margins makes both
        // texts centre over the same area, so the prompt lands under the title by
        // construction instead of by a guessed offset.
        TMP_Text logoText = intro.logoRect.GetComponent<TMP_Text>();
        if (logoText != null)
        {
            Vector4 m = logoText.margin;
            text.margin = new Vector4(m.x, 0f, m.z, 0f);
            Debug.Log($"[IntroPrompt] Copied horizontal margins from the logo: left={m.x}, right={m.z}");
        }

        intro.pressPromptText = text;

        EditorUtility.SetDirty(text);
        EditorUtility.SetDirty(intro);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log($"INTRO_PROMPT_OK name={text.name} font={font.name} " +
                  $"size={text.fontSize} pos={rect.anchoredPosition} text=\"{text.text}\"");
        EditorApplication.Exit(0);
    }
}
