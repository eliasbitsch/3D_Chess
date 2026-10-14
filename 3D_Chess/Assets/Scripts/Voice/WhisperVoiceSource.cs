using System.Threading.Tasks;
using UnityEngine;
using Whisper;
using Whisper.Utils;

// The "ears": on-device Whisper (whisper.unity), hands-free.
// VAD records a COMPLETE utterance (auto-stops on silence), then the whole clip is
// transcribed at once with GetTextAsync — full-sentence transcription, which is far
// more accurate than streaming overlapping chunks. Each result goes to
// VoiceInputController, which matches it against the current legal moves.
[RequireComponent(typeof(MicrophoneRecord))]
public class WhisperVoiceSource : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WhisperManager whisper;
    [SerializeField] private MicrophoneRecord microphoneRecord;
    [SerializeField] private VoiceInputController inputController;

    [Header("Bias (leave empty to keep WhisperManager's prompt)")]
    [TextArea]
    [SerializeField] private string chessBiasPrompt =
        "This is a chess game. Moves use files a to h and ranks 1 to 8, " +
        "and pieces king queen rook bishop knight pawn.";

    [Header("Capture")]
    [Tooltip("Explicit mic device name. Leave EMPTY for the build (uses the system " +
             "default = Quest headset mic). Only set for Editor testing.")]
    [SerializeField] private string micDeviceName = "";
    [Tooltip("Silence (seconds) after speech before the utterance is closed.")]
    [SerializeField] private float vadStopTime = 0.8f;
    [Tooltip("Utterances shorter than this (seconds) are ignored.")]
    [SerializeField] private float minUtteranceSec = 0.3f;
    [SerializeField] private bool autoStart = true;
    [SerializeField] private bool debugLog = true;

    private bool _transcribing;

    private async void Start()
    {
        if (whisper == null) whisper = FindObjectOfType<WhisperManager>();
        if (microphoneRecord == null) microphoneRecord = GetComponent<MicrophoneRecord>();
        if (inputController == null) inputController = FindObjectOfType<VoiceInputController>();

        if (whisper == null || microphoneRecord == null || inputController == null)
        {
            Debug.LogError("[Whisper] Missing references (whisper/mic/inputController).");
            return;
        }

        whisper.language = "en";
        whisper.translateToEnglish = false;
        whisper.useVad = false;          // clip is already VAD-segmented by the mic
        whisper.singleSegment = true;    // one short command per utterance
        if (!string.IsNullOrWhiteSpace(chessBiasPrompt))
            whisper.initialPrompt = chessBiasPrompt;

        // Record one complete utterance at a time; VAD closes it on trailing silence.
        microphoneRecord.useVad = true;
        microphoneRecord.vadStop = true;
        microphoneRecord.dropVadPart = true;
        microphoneRecord.vadStopTime = vadStopTime;
        microphoneRecord.loop = false;
        microphoneRecord.echo = false;
        if (!string.IsNullOrWhiteSpace(micDeviceName))
            microphoneRecord.SelectedMicDevice = micDeviceName;
        microphoneRecord.OnRecordStop += OnRecordStop;

        if (!whisper.IsLoaded && !whisper.IsLoading)
            await whisper.InitModel();
        while (!whisper.IsLoaded)
            await Task.Yield();

        if (autoStart)
            StartListening();
    }

    public void StartListening()
    {
        if (microphoneRecord == null || microphoneRecord.IsRecording) return;
        microphoneRecord.StartRecord();
        if (debugLog) Debug.Log("[Whisper] Listening (full-utterance, hands-free)...");
    }

    public void StopListening()
    {
        if (microphoneRecord != null && microphoneRecord.IsRecording)
            microphoneRecord.StopRecord();
    }

    private void OnRecordStop(AudioChunk chunk)
    {
        // Resume listening immediately so the next move is never missed while we transcribe.
        microphoneRecord.StartRecord();

        if (chunk.Length < minUtteranceSec)
            return;

        _ = Transcribe(chunk);
    }

    private async Task Transcribe(AudioChunk chunk)
    {
        if (_transcribing) return;   // one inference at a time; drop overlaps
        _transcribing = true;
        try
        {
            WhisperResult res = await whisper.GetTextAsync(chunk.Data, chunk.Frequency, chunk.Channels);
            string text = res?.Result;
            if (debugLog) Debug.Log($"[Whisper] Utterance: \"{text}\"");
            if (!string.IsNullOrWhiteSpace(text))
                inputController.SubmitTranscript(text);
        }
        finally
        {
            _transcribing = false;
        }
    }

    private void OnDestroy()
    {
        if (microphoneRecord != null)
        {
            microphoneRecord.OnRecordStop -= OnRecordStop;
            if (microphoneRecord.IsRecording)
                microphoneRecord.StopRecord();
        }
    }
}
