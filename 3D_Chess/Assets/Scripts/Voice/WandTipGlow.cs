using UnityEngine;

/// <summary>
/// Magic at the tip of the wand, driven by how loudly you speak.
///
/// Three layers, all fed from the same 0..1 level:
///   core      - a small additive sphere that swells and brightens
///   sparkles  - particles that spray harder the louder you get
///   light     - point light so the glow spills onto hand and board
///
/// Wire GlowOn / GlowOff to RemoteWhisperVoiceSource's onListenStart / onListenStop.
/// </summary>
public class WandTipGlow : MonoBehaviour
{
    [Header("Tip pieces (built by Wizard Chess > Wire up scene)")]
    [SerializeField] private Transform core;
    [SerializeField] private Renderer coreRenderer;
    [SerializeField] private ParticleSystem sparkles;
    [SerializeField] private Light tipLight;

    [Header("Whole-wand tint")]
    [Tooltip("Off by default: tinting the entire mesh turns the wand into a coloured stick " +
             "instead of a wand with a glowing tip.")]
    [SerializeField] private bool tintWholeWand = false;
    [SerializeField] private Renderer wandRenderer;
    [SerializeField, Range(0f, 1f)] private float wandTintStrength = 0.15f;

    [Header("Voice")]
    [SerializeField] private RemoteWhisperVoiceSource voiceSource;
    [Tooltip("Brightness while the mic is open but you are silent.")]
    [SerializeField, Range(0f, 1f)] private float idleGlow = 0.18f;

    [Header("Look")]
    [SerializeField] private Color glowColor = new Color(1f, 0.92f, 0.70f);
    [SerializeField, Range(0f, 20f)] private float coreIntensity = 8f;
    [SerializeField] private float coreScaleQuiet = 0.010f;
    [SerializeField] private float coreScaleLoud = 0.028f;
    [SerializeField, Range(0f, 12f)] private float lightIntensity = 4f;
    [SerializeField] private float lightRange = 0.7f;
    [Tooltip("How much the light's reach grows with your voice.")]
    [SerializeField, Range(0f, 1f)] private float rangeReaction = 0.5f;

    [Header("Sparkles")]
    [SerializeField] private float sparkleRateQuiet = 6f;
    [SerializeField] private float sparkleRateLoud = 140f;
    [Tooltip("Extra puff of sparks when the voice jumps, e.g. on a hard consonant.")]
    [SerializeField, Range(0f, 40f)] private int burstOnAttack = 12;
    [SerializeField, Range(0f, 1f)] private float attackThreshold = 0.22f;

    [Header("Timing")]
    [SerializeField] private float fadeTime = 0.12f;

    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    private MaterialPropertyBlock _block;
    private ParticleSystem.EmissionModule _emission;
    private bool _glowing;
    private float _fade;      // 0..1, follows GlowOn/GlowOff
    private float _lastLevel;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();

        if (core != null && coreRenderer == null) coreRenderer = core.GetComponent<Renderer>();
        if (sparkles != null) _emission = sparkles.emission;
        if (tipLight != null) { tipLight.color = glowColor; tipLight.range = lightRange; }

        Apply(0f);
    }

    private Color? _colorOverride;

    /// <summary>The colour actually drawn: an override if one is pushed, else the configured one.</summary>
    private Color ActiveColor => _colorOverride ?? glowColor;

    /// <summary>
    /// Temporarily tints the whole tip - core, light and wand tint - without touching the
    /// configured colour. Used for spell effects that are not the voice glow, so releasing
    /// them restores whatever the wand was doing before.
    /// </summary>
    public void PushColorOverride(Color color) => _colorOverride = color;

    /// <summary>Drops the override and goes back to the configured glow colour.</summary>
    public void ClearColorOverride() => _colorOverride = null;

    /// <summary>Whether the tip is currently lit, so a caller can restore the previous state.</summary>
    public bool IsGlowing => _glowing;

    /// <summary>Hook to onListenStart.</summary>
    public void GlowOn() => _glowing = true;

    /// <summary>Hook to onListenStop.</summary>
    public void GlowOff() => _glowing = false;

    public void SetGlowing(bool value) => _glowing = value;

    private void Update()
    {
        float target = _glowing ? 1f : 0f;
        _fade = fadeTime <= 0f ? target : Mathf.MoveTowards(_fade, target, Time.deltaTime / fadeTime);

        float voice = voiceSource != null ? voiceSource.MicLevel : 0f;

        // Never go fully dark while the mic is open - a dead wand reads as "not listening".
        float level = _fade * Mathf.Lerp(idleGlow, 1f, voice);

        if (burstOnAttack > 0 && sparkles != null && _glowing
            && voice - _lastLevel > attackThreshold)
        {
            sparkles.Emit(burstOnAttack);
        }
        _lastLevel = voice;

        Apply(level);
    }

    private void Apply(float level)
    {
        Color tint = ActiveColor;
        Color emissive = tint * (coreIntensity * level);

        if (coreRenderer != null)
        {
            coreRenderer.GetPropertyBlock(_block);
            _block.SetColor(EmissionColor, emissive);
            _block.SetColor(BaseColor, tint * Mathf.Clamp01(level));
            coreRenderer.SetPropertyBlock(_block);
            coreRenderer.enabled = level > 0.002f;
        }

        if (core != null)
            core.localScale = Vector3.one * Mathf.Lerp(coreScaleQuiet, coreScaleLoud, level);

        if (tipLight != null)
        {
            tipLight.color = tint;
            tipLight.intensity = lightIntensity * level;
            tipLight.range = lightRange * (1f + rangeReaction * level);
            bool on = level > 0.002f;
            if (tipLight.enabled != on) tipLight.enabled = on;
        }

        if (sparkles != null)
        {
            _emission.rateOverTime = level <= 0.002f
                ? 0f
                : Mathf.Lerp(sparkleRateQuiet, sparkleRateLoud, level);
        }

        // Optional, subtle: a faint wash along the wood rather than a coloured stick.
        if (tintWholeWand && wandRenderer != null)
        {
            wandRenderer.GetPropertyBlock(_block);
            _block.SetColor(EmissionColor, emissive * wandTintStrength);
            wandRenderer.SetPropertyBlock(_block);
        }
    }
}
