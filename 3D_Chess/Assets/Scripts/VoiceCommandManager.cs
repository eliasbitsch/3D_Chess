 using UnityEngine;
using Meta.WitAi;
using Oculus.Voice;
using TMPro;
using System.Collections;

public class VoiceCommandManager : MonoBehaviour
{
    private TextMeshProUGUI feedbackText;
    private GameObject popupCanvas;
    private AppVoiceExperience voiceService;

    [Header("Settings")]
    public bool restartAutomatically = true;

    private void Awake()
    {
        voiceService = FindObjectOfType<AppVoiceExperience>();
        popupCanvas = GameObject.Find("VoicePopupCanvas");
        if (popupCanvas != null) feedbackText = popupCanvas.GetComponentInChildren<TextMeshProUGUI>();

        if (voiceService == null) Debug.LogError("CRITICAL: No AppVoiceExperience found.");
    }

    private void OnEnable()
    {
        if (voiceService != null)
        {
            // 1. Listen for Text
            voiceService.VoiceEvents.OnPartialTranscription.AddListener(OnPartialSpeech);
            voiceService.VoiceEvents.OnFullTranscription.AddListener(OnFullSpeech);
            
            // 2. Listen for ERRORS (Crucial for debugging)
            voiceService.VoiceEvents.OnError.AddListener(OnError);

            // 3. Listen for Mic Activity (To prove hardware works)
            voiceService.VoiceEvents.OnMicAudioLevelChanged.AddListener(OnMicLevel);
        }
    }

    private void OnDisable()
    {
        if (voiceService != null)
        {
            voiceService.VoiceEvents.OnPartialTranscription.RemoveListener(OnPartialSpeech);
            voiceService.VoiceEvents.OnFullTranscription.RemoveListener(OnFullSpeech);
            voiceService.VoiceEvents.OnError.RemoveListener(OnError);
            voiceService.VoiceEvents.OnMicAudioLevelChanged.RemoveListener(OnMicLevel);
        }
    }

    private void Start()
    {
        if (popupCanvas) popupCanvas.SetActive(true);
        UpdateUI("Initializing...");
        StartCoroutine(StartListeningRoutine(1.0f));
    }

    // --- EVENTS ---

    private void OnMicLevel(float volume)
    {
        // If volume > 0.1, the mic is definitely hearing you.
        // If this NEVER triggers with high numbers, your Permissions are blocked.
        if (volume > 0.1f) 
        {
            // Uncomment this if you want to spam the console to prove it works
            // Debug.Log("Mic Hearing Audio: " + volume); 
        }
    }

    private void OnError(string error, string message)
    {
        UpdateUI("Error: " + error);
        Debug.LogError("WIT ERROR: " + error + " - " + message);
        
        // Restart even if error happens
        if (restartAutomatically) StartCoroutine(StartListeningRoutine(2.0f));
    }

    private void OnPartialSpeech(string text)
    {
        // If this runs, everything is working!
        UpdateUI(text + "...");
    }

    private void OnFullSpeech(string text)
    {
        UpdateUI("Heard: " + text);
        if (restartAutomatically) StartCoroutine(StartListeningRoutine(2.0f));
    }

    // --- HELPERS ---

    IEnumerator StartListeningRoutine(float delay)
    {
        yield return new WaitForSeconds(delay);

        if (voiceService != null)
        {
            UpdateUI("Listening...");
            if (voiceService.Active) voiceService.Deactivate();
            voiceService.Activate();
        }
    }

    void UpdateUI(string message)
    {
        if (feedbackText != null) feedbackText.text = message;
    }
}