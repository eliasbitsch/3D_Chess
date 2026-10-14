using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class IntroSequence : MonoBehaviour
{
    public CanvasGroup backgroundArt;
    public CanvasGroup logoGroup;
    public CanvasGroup icon;
    public RectTransform logoRect;

    public float logoStartScale = 0.95f;
    public float logoEndScale = 1.0f;

    public AudioSource bgmSource;

    public float logoFadeInDelay = 1.0f;
    public float logoFadeDuration = 2.0f;
    public float fadeToRealityDuration = 3.0f;

    [Tooltip("The background art used to fade out across the old fixed 20s hold. Since the " +
             "title now waits for input instead, it clears on its own schedule.")]
    public float backgroundFadeDuration = 8.0f;
    [Tooltip("How opaque the backdrop stays while the title waits for the A button. " +
             "It used to fade all the way to 0, which left the title floating on bare " +
             "passthrough. It only clears completely once you press.")]
    [Range(0f, 1f)] public float backgroundHoldAlpha = 1.0f;

    public string nextSceneName = "MainScene";

    [Header("Start prompt")]
    [Tooltip("Das TMP des Logos selbst. Ist es gesetzt, wird der Prompt als ZWEITE ZEILE " +
             "in diesen Text geschrieben - dann kann er gar nicht anders als mittig unter " +
             "dem Titel stehen, unabhaengig von Raendern und Rechtecken.")]
    public TMP_Text logoText;
    [Tooltip("Groesse des Prompts, relativ zur Logo-Schriftgroesse.")]
    public float promptSizePercent = 45f;
    [Tooltip("Optional. Leave empty and a text object is created at runtime under the logo.")]
    public TMP_Text pressPromptText;
    public string promptMessage = "Press A Button to start";
    public OVRInput.Button startButton = OVRInput.Button.One;
    [Tooltip("Pause after the logo settles before the prompt appears.")]
    public float promptDelay = 0.4f;
    public float promptFontSize = 64f;
    [Tooltip("Vertical offset from the logo, in canvas units. Negative = below.")]
    public float promptOffsetY = -170f;
    [Tooltip("Horizontal nudge, in canvas units. The prompt copies the logo's rect exactly, " +
             "so any visible offset comes from the logo artwork inside its own rect.")]
    public float promptOffsetX = 0f;
    [Tooltip("Gentle pulse so the prompt reads as 'waiting for you'. 0 = steady.")]
    public float promptPulseSpeed = 2.0f;

    private string _baseTitle;

    void Start()
    {
        if (backgroundArt != null) backgroundArt.alpha = 1f;
        if (logoGroup != null) logoGroup.alpha = 0f;
        if (icon != null) icon.alpha = 0f;
        if (logoRect != null) logoRect.localScale = Vector3.one * logoStartScale;

        if (bgmSource != null && !bgmSource.isPlaying)
            bgmSource.Play();

        StartCoroutine(RunIntro());
    }

    IEnumerator RunIntro()
    {
        if (backgroundArt == null)
        {
            Debug.LogError("backgroundArt is NULL! Make sure it's assigned in the Inspector.");
        }
        else
        {
            StartCoroutine(FadeCanvasGroup(backgroundArt, 1f, backgroundHoldAlpha, backgroundFadeDuration));
        }

        if (logoFadeInDelay > 0f)
            yield return new WaitForSeconds(logoFadeInDelay);

        yield return StartCoroutine(FadeInLogo());

        if (promptDelay > 0f)
            yield return new WaitForSeconds(promptDelay);

        // Hold the title for as long as it takes.
        if (logoText != null)
        {
            _baseTitle = logoText.text;
            yield return StartCoroutine(WaitForStartInline());
            logoText.text = _baseTitle;
        }
        else
        {
            TMP_Text prompt = EnsurePrompt();
            if (prompt != null) prompt.gameObject.SetActive(true);
            yield return StartCoroutine(WaitForStart(prompt));
            if (prompt != null) prompt.gameObject.SetActive(false);
        }

        if (logoGroup != null) {
            StartCoroutine(FadeCanvasGroup(logoGroup, logoGroup.alpha, 0f, fadeToRealityDuration));
            if (icon != null) {
                StartCoroutine(FadeCanvasGroup(icon, icon.alpha, 0f, fadeToRealityDuration));
                }
        }

        // If the player started before the art finished clearing, take it out with the logo.
        if (backgroundArt != null && backgroundArt.alpha > 0f)
            StartCoroutine(FadeCanvasGroup(backgroundArt, backgroundArt.alpha, 0f, fadeToRealityDuration));

        yield return new WaitForSeconds(fadeToRealityDuration);

        SceneManager.LoadScene(nextSceneName);
    }

    /// <summary>
    /// Same wait, but the prompt is a second line inside the title's own text object.
    /// Rewriting the string is a little wasteful, so it only happens ~20x a second.
    /// </summary>
    IEnumerator WaitForStartInline()
    {
        float nextWrite = 0f;

        while (!StartPressed())
        {
            if (Time.unscaledTime >= nextWrite)
            {
                nextWrite = Time.unscaledTime + 0.05f;
                float wave = promptPulseSpeed > 0f
                    ? (Mathf.Sin(Time.time * promptPulseSpeed) + 1f) * 0.5f
                    : 1f;
                int alpha = Mathf.RoundToInt(Mathf.Lerp(90f, 255f, wave));
                logoText.text = $"{_baseTitle}\n<size={promptSizePercent}%><color=#F0D27A><alpha=#{alpha:X2}>{promptMessage}";
            }

            yield return null;
        }
    }

    IEnumerator WaitForStart(TMP_Text prompt)
    {
        Color baseColor = prompt != null ? prompt.color : Color.white;

        while (!StartPressed())
        {
            if (prompt != null && promptPulseSpeed > 0f)
            {
                float wave = (Mathf.Sin(Time.time * promptPulseSpeed) + 1f) * 0.5f;
                baseColor.a = Mathf.Lerp(0.45f, 1f, wave);
                prompt.color = baseColor;
            }

            yield return null;
        }
    }

    bool StartPressed()
    {
        if (OVRInput.GetDown(startButton)) return true;

#if ENABLE_INPUT_SYSTEM
        // Editor fallback. Note this project runs Active Input Handling = Input System only,
        // so the legacy UnityEngine.Input class would throw here rather than return false.
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
            return true;
#endif

        return false;
    }

    /// <summary>
    /// Returns the prompt label, building one under the logo if none was assigned.
    /// Anchoring is copied from the logo rather than set in absolute pixels, so this works
    /// whatever render mode and scale the canvas happens to use.
    /// </summary>
    TMP_Text EnsurePrompt()
    {
        if (pressPromptText != null)
        {
            pressPromptText.text = promptMessage;
            return pressPromptText;
        }

        if (logoRect == null || logoRect.parent == null)
        {
            Debug.LogWarning("[Intro] No logoRect to anchor the start prompt to; " +
                             "assign pressPromptText in the Inspector instead.");
            return null;
        }

        GameObject go = new GameObject("PressAPrompt", typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(logoRect.parent, false);
        rect.anchorMin = logoRect.anchorMin;
        rect.anchorMax = logoRect.anchorMax;
        rect.pivot = logoRect.pivot;
        rect.localScale = Vector3.one;
        rect.sizeDelta = new Vector2(logoRect.sizeDelta.x, promptFontSize * 2f);
        rect.anchoredPosition = logoRect.anchoredPosition + new Vector2(promptOffsetX, promptOffsetY);

        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        text.text = promptMessage;
        text.fontSize = promptFontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.enableWordWrapping = false;
        text.raycastTarget = false;

        pressPromptText = text;
        return text;
    }

    IEnumerator FadeCanvasGroup(CanvasGroup group, float from, float to, float duration)
    {
        if (group == null || duration <= 0f)
            yield break;

        float time = 0f;
        group.alpha = from;

        while (time < duration)
        {
            time += Time.deltaTime;
            float t = Mathf.Clamp01(time / duration);
            group.alpha = Mathf.Lerp(from, to, t);
            yield return null;
        }

        group.alpha = to;
    }

    IEnumerator FadeInLogo()
    {
        if (logoGroup == null || logoRect == null || logoFadeDuration <= 0f)
            yield break;

        float time = 0f;
        logoGroup.alpha = 0f;
        if (icon != null) {
            icon.alpha = 0f;
        }
        logoRect.localScale = Vector3.one * logoStartScale;

        while (time < logoFadeDuration)
        {
            time += Time.deltaTime;
            float t = Mathf.Clamp01(time / logoFadeDuration);

            logoGroup.alpha = Mathf.Lerp(0f, 1f, t);
            if (icon != null) {
                icon.alpha = Mathf.Lerp(0f, 1f, t);
                }
            float scale = Mathf.Lerp(logoStartScale, logoEndScale, t);
            logoRect.localScale = Vector3.one * scale;

            yield return null;
        }

        logoGroup.alpha = 1f;
        if (icon != null)
            icon.alpha = 1f;
        logoRect.localScale = Vector3.one * logoEndScale;
    }
}
