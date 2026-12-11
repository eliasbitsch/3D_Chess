using System;
using System.Collections;
using System.Text;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Networking;
using Whisper;
using Whisper.Native;
using Whisper.Utils;
using WizardChess.Voice;

// The "ears": records one utterance (push-to-talk on A), transcribes it and hands the
// text to VoiceInputController.
//
// WHICH EARS (since 2026-12-11): backend = Auto uses the laptop's Whisper (large-v3 on the
// GPU) whenever it can be found, and the headset's own whisper.cpp otherwise. The laptop
// is found without a configured IP by VoiceServerFinder: adb tunnel first, then the UDP
// beacon of voice-proxy.py, then the last address that worked. A failed request looks
// again and, if the laptop is gone, transcribes the same clip on the headset.
//
// ON DEVICE. whisper.cpp runs on the headset itself. Measured on
// a Quest 3 inside the running game: base.en-q8_0 with audio_ctx scaled to the clip and
// 3 threads transcribes a chess command in ~0.5 s, frame rate untouched. The settings that
// make it fast are not optional - the full 30 s window takes 5-9 s, fp16 is 2.7x slower,
// tiny.en with a short window loops into nonsense, and 4 threads take 9-12 s because the
// app only gets 3 cores. See tools/whisper-bench/ for the raw numbers.
//
// LAPTOP:
// Wire protocol (OpenAI-compatible, as served by the ai-stack's "stt" service):
//   POST http://<host>:8001/v1/audio/transcriptions
//   multipart/form-data: file = 16 kHz mono 16-bit WAV, model, language, prompt
//   response: JSON {"text": "..."}  (a plain-text body is also accepted)
//
// Use EITHER this component OR WhisperVoiceSource, not both. When using this one,
// disable the WhisperManager as well so the 148 MB model is not loaded on the headset.
[RequireComponent(typeof(MicrophoneRecord))]
public class RemoteWhisperVoiceSource : MonoBehaviour
{
    public enum Backend { Auto, LaptopOnly, OnDeviceOnly }

    [Tooltip("Auto: laptop Whisper when it can be found, headset Whisper otherwise.")]
    [SerializeField] private Backend backend = Backend.Auto;
    [Tooltip("At startup, how long to wait for the laptop's beacon before settling for the headset.")]
    [SerializeField] private float beaconWaitSec = 3f;
    [Tooltip("While on the headset's Whisper, how often to look for the laptop again.")]
    [SerializeField] private float recheckSec = 10f;

    [Header("On device")]
    [Tooltip("Model under StreamingAssets. q8_0 is 2.7x faster than fp16 on the Quest.")]
    [SerializeField] private string modelFile = "Whisper/ggml-base.en-q8_0.bin";
    [Tooltip("The Quest 3 gives apps 3 cores. 4 threads measured 20x slower, not faster.")]
    [SerializeField] private int threads = 3;
    [Tooltip("Leading and trailing audio quieter than the loudest 20 ms minus this many dB is cut " +
             "off before decoding: a shorter clip is faster, and silence is what Whisper invents words for.")]
    [SerializeField] private float trimBelowPeakDb = 30f;

    [Header("Server")]
    [Tooltip("Port of the adb tunnel on the headset ('adb reverse tcp:8001 tcp:8011'). " +
             "The WLAN address and port come from the laptop's beacon.")]
    [SerializeField] private int serverPort = 8001;
    [TextArea]
    [Tooltip("Erkennungshilfe. Schiebt Whisper in Richtung Schachvokabular - " +
             "uebernommen aus der frueheren lokalen Quelle.")]
    [SerializeField] private string biasPrompt =
        "This is a chess game. Moves use files a to h and ranks 1 to 8, " +
        "and pieces king queen rook bishop knight pawn.";

    [Tooltip("Feste Erkennungssprache (ISO-639-1). Leer = automatisch. Bei kurzen " +
             "Kommandos zuverlaessiger, weil die Sprachraterei entfaellt.")]
    [SerializeField] private string sttLanguage = "en";

    [Tooltip("Modell im ai-stack. Pflichtfeld der Schnittstelle.")]
    [SerializeField] private string sttModel = "Systran/faster-whisper-large-v3";

    [Tooltip("Path of the transcription endpoint.")]
    [SerializeField] private string endpointPath = "/v1/audio/transcriptions";
    [Tooltip("Cold start measured at 7.4s (the ai-stack unloads the model after " +
             "5 min idle), warm requests ~0.4s. Do not set this below ~15.")]
    [SerializeField] private float requestTimeoutSec = 30f;

    [Header("References")]
    [SerializeField] private MicrophoneRecord microphoneRecord;
    [SerializeField] private VoiceInputController inputController;

    [Header("Capture")]
    [Tooltip("Explicit mic device name. Leave EMPTY for the build (system default = headset mic).")]
    [SerializeField] private string micDeviceName = "";
    [Tooltip("Utterances shorter than this (seconds) are ignored.")]
    [SerializeField] private float minUtteranceSec = 0.3f;
    [Tooltip("Utterances quieter than this (dBFS) are not sent at all. Whisper invents " +
             "speech for silence - the famous \"Thanks for watching\" - so the cure is to " +
             "never ask it about silence in the first place.")]
    [SerializeField] private float silenceGateDb = -45f;
    [Tooltip("Ask the server to strip silence before transcribing (Silero VAD). This is " +
             "what actually stops the invented phrases; measured, not assumed.")]
    [SerializeField] private bool useServerVad = true;
    [Tooltip("Send a silent clip on startup so the server loads the model before your first " +
             "move. Measured: 7.7s cold, 0.4s warm - without this the first sentence of a " +
             "session always pays that.")]
    [SerializeField] private bool warmUpOnStart = true;
    [SerializeField] private bool debugLog = true;

    [Header("Push to talk")]
    [Tooltip("ON: hold the button, speak, release. OFF: hands-free, VAD cuts on silence.")]
    [SerializeField] private bool pushToTalk = true;
    [SerializeField] private OVRInput.Button talkButton = OVRInput.Button.One; // A on the right controller
    [SerializeField] private OVRInput.Controller talkController = OVRInput.Controller.RTouch;
    [Tooltip("Safety net: force-close an utterance held longer than this.")]
    [SerializeField] private float maxUtteranceSec = 15f;

    [Header("Hands-free only")]
    [Tooltip("Silence (seconds) after speech before the utterance is closed. Ignored in push-to-talk.")]
    [SerializeField] private float vadStopTime = 0.8f;
    [Tooltip("Start listening on Start(). Ignored in push-to-talk.")]
    [SerializeField] private bool autoStart = true;

    [Header("Feedback (wire the wand glow / SFX here)")]
    public UnityEvent onListenStart;
    public UnityEvent onListenStop;

    [Header("Live mic level (drives WandTipGlow)")]
    [Tooltip("How often the level is sampled, in seconds. MicrophoneRecord defaults to 0.5s, " +
             "which is far too coarse for a glow that follows your voice.")]
    [SerializeField, Range(0.02f, 0.2f)] private float levelUpdateSec = 0.05f;
    [Tooltip("Level (dBFS) treated as silence.")]
    [SerializeField] private float quietDb = -50f;
    [Tooltip("Level (dBFS) treated as full brightness.")]
    [SerializeField] private float loudDb = -12f;
    [Tooltip("Seconds to rise to a louder level. Small = snappy.")]
    [SerializeField] private float attackTime = 0.04f;
    [Tooltip("Seconds to fall back to quiet. Larger than attack = smooth, magical decay.")]
    [SerializeField] private float releaseTime = 0.25f;

    // Whisper works at 16 kHz; resampling here rather than server-side also cuts the
    // payload roughly threefold versus a 48 kHz mic.
    private const int TargetSampleRate = 16000;

    private bool _transcribing;
    private float _utteranceStartedAt;
    private float _levelTarget;
    private float _level;

    /// <summary>
    /// Loudness of what the mic is picking up right now, 0..1. Only meaningful while
    /// listening; falls back to 0 otherwise. WandTipGlow reads this.
    /// </summary>
    public float MicLevel => _level;

    public string ServerUrl => $"{_serverBase}{endpointPath}";

    /// <summary>Base URL of the laptop's Whisper, or null while the headset's own is used.</summary>
    public string ServerBase => _serverBase;

    private VoiceServerFinder _finder;
    private string _serverBase;
    private bool _resolving;
    private bool _loadingModel;
    private float _nextCheckAt;

    /// <summary>True while the mic is capturing an utterance.</summary>
    public bool IsListening => microphoneRecord != null && microphoneRecord.IsRecording;

    private void Start()
    {
        if (microphoneRecord == null) microphoneRecord = GetComponent<MicrophoneRecord>();
        if (inputController == null) inputController = FindObjectOfType<VoiceInputController>();

        if (microphoneRecord == null || inputController == null)
        {
            Debug.LogError("[RemoteWhisper] Missing references (mic/inputController).");
            return;
        }

        microphoneRecord.loop = false;
        microphoneRecord.echo = false;

        if (pushToTalk)
        {
            // The button decides where the utterance starts and ends, so silence
            // detection must not cut it short mid-sentence.
            microphoneRecord.useVad = false;
            microphoneRecord.vadStop = false;
            microphoneRecord.dropVadPart = false;
        }
        else
        {
            // Hands-free: VAD closes the utterance on trailing silence.
            microphoneRecord.useVad = true;
            microphoneRecord.vadStop = true;
            microphoneRecord.dropVadPart = true;
            microphoneRecord.vadStopTime = vadStopTime;
        }

        if (!string.IsNullOrWhiteSpace(micDeviceName))
            microphoneRecord.SelectedMicDevice = micDeviceName;
        microphoneRecord.OnRecordStop += OnRecordStop;

        // Live level for the wand glow. MicrophoneRecord only emits chunks at all if
        // something is subscribed to OnChunkReady, and its default cadence (0.5s) would
        // make the glow step twice a second instead of following the voice.
        microphoneRecord.chunksLengthSec = levelUpdateSec;
        microphoneRecord.OnChunkReady += OnChunkReady;

        if (debugLog)
            Debug.Log($"[RemoteWhisper] {(pushToTalk ? $"Push-to-talk ({talkButton})" : "Hands-free")}, backend {backend}");

        if (!pushToTalk && autoStart) StartListening();

        if (backend == Backend.OnDeviceOnly) _ = LoadModel();
        else
        {
            _finder = new VoiceServerFinder(serverPort);
            _finder.Start();
            StartCoroutine(ResolveServer(beaconWaitSec));
        }
    }

    /// <summary>
    /// Looks for the laptop. Found: use it (and warm it up if it is new). Not found: in Auto
    /// mode the headset's own model is loaded, and the search repeats every recheckSec.
    /// </summary>
    private IEnumerator ResolveServer(float waitForBeaconSec)
    {
        _resolving = true;
        string found = null, how = null;
        yield return _finder.Resolve(waitForBeaconSec, (url, via) => { found = url; how = via; });
        _resolving = false;
        _nextCheckAt = Time.realtimeSinceStartup + recheckSec;

        if (found != null)
        {
            bool changed = found != _serverBase;
            _serverBase = found;
            if (changed)
            {
                Debug.Log($"[Voice] Laptop Whisper via {how}: {found}");
                if (warmUpOnStart) StartCoroutine(WarmUp());
            }
            yield break;
        }

        if (_serverBase != null || !_loggedNoLaptop)
        {
            Debug.Log(backend == Backend.Auto
                ? "[Voice] No laptop Whisper found - using the headset's own."
                : "[Voice] No laptop Whisper found - voice moves wait for it.");
            _loggedNoLaptop = true;
        }
        _serverBase = null;
        if (backend == Backend.Auto && _whisper == null && !_loadingModel) _ = LoadModel();
    }

    private bool _loggedNoLaptop;

    private WhisperWrapper _whisper;

    private async Task LoadModel()
    {
        _loadingModel = true;
        try { await LoadModelCore(); }
        finally { _loadingModel = false; }
    }

    private async Task LoadModelCore()
    {
        // StreamingAssets sits inside the APK on Android; FileUtils reads it via UnityWebRequest.
        string path = Path.Combine(Application.streamingAssetsPath, modelFile);
        float started = Time.realtimeSinceStartup;
        var context = WhisperContextParams.GetDefaultParams();
        context.UseGpu = false;
        _whisper = await WhisperWrapper.InitFromFileAsync(path, context);
        if (_whisper == null)
        {
            Debug.LogError($"[Whisper] Could not load {path} - voice moves are off.");
            return;
        }
        if (debugLog) Debug.Log($"[Whisper] {modelFile} loaded in {Time.realtimeSinceStartup - started:0.00}s, on device.");

        // The first inference pays one-off allocations; spend them now, not on the first move.
        if (warmUpOnStart)
            await _whisper.GetTextAsync(new float[TargetSampleRate / 2], TargetSampleRate, 1, MakeParams(TargetSampleRate / 2));
    }

    private WhisperParams MakeParams(int sampleCount)
    {
        var p = WhisperParams.GetDefaultParams(WhisperSamplingStrategy.WHISPER_SAMPLING_GREEDY);
        p.Language = string.IsNullOrWhiteSpace(sttLanguage) ? "en" : sttLanguage;
        p.Translate = false;
        p.NoContext = true;
        p.SingleSegment = true;
        p.ThreadsCount = Mathf.Max(1, threads);
        // No temperature fallback: when unsure, whisper.cpp re-decodes the clip up to five
        // times at rising temperature - two commands took 15 s instead of 0.6 s that way.
        // One greedy pass is enough; the legal-move matcher sorts out a shaky transcript.
        p.TemperatureInc = 0f;
        // A chess command is a dozen tokens; anything longer is a loop being born.
        p.MaxTokens = 24;
        if (!string.IsNullOrWhiteSpace(biasPrompt)) p.InitialPrompt = biasPrompt;
        // Only encode as much of the 30 s window as the clip fills (whisper.cpp #1855):
        // 9 s -> 0.5 s on the Quest with no loss in accuracy. A FIXED small value is what
        // breaks recognition, so it is always derived from the clip.
        float seconds = sampleCount / (float)TargetSampleRate;
        p.AudioCtx = Mathf.Min(1500, Mathf.CeilToInt(seconds / 30f * 1500f) + 128);
        return p;
    }

    private IEnumerator TranscribeOnDevice(AudioChunk chunk)
    {
        _transcribing = true;
        float[] samples = TrimSilence(Resample(ToMono(chunk.Data, chunk.Channels), chunk.Frequency, TargetSampleRate));
        float startedAt = Time.realtimeSinceStartup;

        Task<WhisperResult> task = _whisper.GetTextAsync(samples, TargetSampleRate, 1, MakeParams(samples.Length));
        while (!task.IsCompleted) yield return null;
        float elapsed = Time.realtimeSinceStartup - startedAt;

        string text = task.IsFaulted ? null : CleanTranscript(task.Result?.Result);
        if (debugLog) Debug.Log($"[Whisper] ({elapsed:0.00}s, {samples.Length / (float)TargetSampleRate:0.0}s audio) \"{text}\"");
        _transcribing = false;

        if (string.IsNullOrWhiteSpace(text)) yield break;
        if (IsHallucination(text))
        {
            if (debugLog) Debug.Log($"[Whisper] Discarded hallucination: \"{text}\"");
            yield break;
        }
        inputController.SubmitTranscript(text);
    }

    /// <summary>Cuts leading and trailing frames far below the loudest one.</summary>
    private float[] TrimSilence(float[] s)
    {
        const int frame = TargetSampleRate / 50;   // 20 ms
        int frames = s.Length / frame;
        if (frames < 3) return s;
        var db = new float[frames];
        float peak = -120f;
        for (int f = 0; f < frames; f++)
        {
            float sum = 0f;
            for (int i = f * frame; i < (f + 1) * frame; i++) sum += s[i] * s[i];
            float rms = Mathf.Sqrt(sum / frame);
            db[f] = rms > 1e-7f ? 20f * Mathf.Log10(rms) : -120f;
            peak = Mathf.Max(peak, db[f]);
        }
        float gate = peak - trimBelowPeakDb;
        int first = 0, last = frames - 1;
        while (first < last && db[first] < gate) first++;
        while (last > first && db[last] < gate) last--;
        // Keep a little air around the words; Whisper clips the first phoneme otherwise.
        first = Mathf.Max(0, first - 10);
        last = Mathf.Min(frames - 1, last + 10);
        int start = first * frame, length = (last - first + 1) * frame;
        var trimmed = new float[length];
        Array.Copy(s, start, trimmed, 0, length);
        return trimmed;
    }

    // Longest real command is about eight words ("move the knight from g1 to f3").
    private const int MaxWords = 12;

    /// <summary>
    /// Same filter the PC proxy (voice-proxy.py) applied: collapse immediate repeats
    /// ("queen takes g8 queen takes g8"), and drop output that still reads like a loop.
    /// </summary>
    internal static string CleanTranscript(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var words = new List<string>(text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        string Norm(string w) => new string(Array.FindAll(w.ToLowerInvariant().ToCharArray(), char.IsLetterOrDigit));
        for (int n = 4; n >= 1; n--)
        {
            for (int i = 0; i + 2 * n <= words.Count;)
            {
                bool same = true;
                for (int k = 0; k < n && same; k++) same = Norm(words[i + k]) == Norm(words[i + n + k]);
                if (same) words.RemoveRange(i + n, n);
                else i++;
            }
        }
        if (words.Count == 0 || words.Count > MaxWords) return null;
        return string.Join(" ", words);
    }

    /// <summary>
    /// Nudges the server into loading the model. The clip is 0.2s of silence: enough to be
    /// a valid request, too little to be worth transcribing. The answer is discarded.
    /// </summary>
    private IEnumerator WarmUp()
    {
        AudioChunk silence = new AudioChunk
        {
            Data = new float[TargetSampleRate / 5],
            Frequency = TargetSampleRate,
            Channels = 1,
            Length = 0.2f,
        };

        List<IMultipartFormSection> form = new List<IMultipartFormSection>
        {
            new MultipartFormFileSection("file", EncodeWav(silence), "warmup.wav", "audio/wav"),
            new MultipartFormDataSection("model", sttModel),
            new MultipartFormDataSection("response_format", "json"),
        };

        using (UnityWebRequest request = UnityWebRequest.Post(ServerUrl, form))
        {
            request.timeout = Mathf.CeilToInt(requestTimeoutSec);
            float started = Time.realtimeSinceStartup;
            yield return request.SendWebRequest();

            if (debugLog)
            {
                float took = Time.realtimeSinceStartup - started;
                Debug.Log(request.result == UnityWebRequest.Result.Success
                    ? $"[RemoteWhisper] Warm-up done in {took:0.00}s - the first move will be fast."
                    : $"[RemoteWhisper] Warm-up failed: {request.error}");
            }
        }
    }

    private void Update()
    {
        UpdateMicLevel();

        if (!pushToTalk) return;

        // Off the laptop: look for it again now and then (tunnel set up, laptop woke up,
        // new WLAN). On the laptop over WLAN: follow its beacon if its address changes.
        if (_finder != null && !_resolving && !_transcribing && !IsListening)
        {
            if (_serverBase == null && Time.realtimeSinceStartup >= _nextCheckAt)
                StartCoroutine(ResolveServer(0f));
            else if (_serverBase != null && _serverBase != _finder.TunnelBase &&
                     _finder.TryGetBeacon(3f, out string beacon) && beacon != _serverBase)
                StartCoroutine(ResolveServer(0f));
        }

        if (OVRInput.GetDown(talkButton, talkController)) StartListening();
        else if (OVRInput.GetUp(talkButton, talkController)) StopListening();

        // Safety net: a stuck button must not record forever.
        if (IsListening && Time.time - _utteranceStartedAt > maxUtteranceSec)
        {
            if (debugLog) Debug.LogWarning("[RemoteWhisper] Max utterance length hit, closing.");
            StopListening();
        }
    }

    /// <summary>
    /// Turns each incoming audio chunk into a 0..1 loudness figure.
    /// Uses dBFS rather than raw amplitude: speech sits around -30 dBFS, which as a linear
    /// value is a barely visible 0.03, so a raw-amplitude glow would hardly move at all.
    /// </summary>
    private void OnChunkReady(AudioChunk chunk)
    {
        if (chunk.Data == null || chunk.Data.Length == 0) return;

        float sum = 0f;
        foreach (float sample in chunk.Data) sum += sample * sample;
        float rms = Mathf.Sqrt(sum / chunk.Data.Length);

        float db = rms > 1e-7f ? 20f * Mathf.Log10(rms) : -120f;
        _levelTarget = Mathf.Clamp01(Mathf.InverseLerp(quietDb, loudDb, db));
    }

    /// <summary>Loudness of a whole buffer in dBFS. -120 means digital silence.</summary>
    private static float LevelDb(float[] samples)
    {
        if (samples == null || samples.Length == 0) return -120f;

        float sum = 0f;
        foreach (float sample in samples) sum += sample * sample;
        float rms = Mathf.Sqrt(sum / samples.Length);
        return rms > 1e-7f ? 20f * Mathf.Log10(rms) : -120f;
    }

    // Whisper falls back on stock phrases from its training data when it hears nothing
    // useful. None of these are ever a chess move, so they are dropped before display.
    private static readonly string[] Hallucinations =
    {
        "thanks for watching", "thank you for watching", "subscribe",
        "moves use files a to h",           // our own bias prompt echoed back
        "you", "bye", "thank you",
    };

    private static bool IsHallucination(string text)
    {
        string t = text.Trim().Trim('.', '!', '?', ',').ToLowerInvariant();
        if (t.Length == 0) return true;

        foreach (string phrase in Hallucinations)
            if (t == phrase || t.StartsWith(phrase)) return true;

        return false;
    }

    private void UpdateMicLevel()
    {
        if (!IsListening)
        {
            _levelTarget = 0f;
            if (_level <= 0.0001f) { _level = 0f; return; }
        }

        // Fast attack, slow release: the glow leaps on a syllable and eases back down,
        // instead of flickering out in every gap between words.
        float time = _levelTarget > _level ? attackTime : releaseTime;
        _level = time <= 0f
            ? _levelTarget
            : Mathf.Lerp(_level, _levelTarget, 1f - Mathf.Exp(-Time.deltaTime / time));
    }

    /// <summary>Begin capturing. Also callable from a UI button or another input system.</summary>
    public void StartListening()
    {
        if (microphoneRecord == null || microphoneRecord.IsRecording) return;

        _utteranceStartedAt = Time.time;
        microphoneRecord.StartRecord();
        onListenStart?.Invoke();
        if (debugLog) Debug.Log($"[RemoteWhisper] Listening... (A={OVRInput.Get(OVRInput.RawButton.A)} " +
                                $"trigger={OVRInput.Get(OVRInput.RawButton.RIndexTrigger)} talk={talkButton}/{talkController})");
    }

    /// <summary>End capturing; the recorded clip is sent for transcription.</summary>
    public void StopListening()
    {
        if (microphoneRecord == null || !microphoneRecord.IsRecording) return;

        microphoneRecord.StopRecord();
        onListenStop?.Invoke();
    }

    private void OnRecordStop(AudioChunk chunk)
    {
        // Hands-free mode must resume immediately so the next move is never missed.
        // Push-to-talk must NOT: the button owns the next utterance.
        if (!pushToTalk) microphoneRecord.StartRecord();

        if (chunk.Length < minUtteranceSec)
        {
            if (debugLog) Debug.Log($"[RemoteWhisper] Utterance too short ({chunk.Length:0.00}s), ignored.");
            return;
        }

        if (_transcribing) return; // one request at a time; drop overlaps

        float db = LevelDb(chunk.Data);
        if (db < silenceGateDb)
        {
            if (debugLog) Debug.Log($"[RemoteWhisper] Silence ({db:0.0} dBFS), not sent.");
            return;
        }

        if (_serverBase != null) StartCoroutine(Transcribe(chunk));
        else if (_whisper != null) StartCoroutine(TranscribeOnDevice(chunk));
        else if (debugLog) Debug.Log("[Voice] No recogniser ready yet (laptop not found, headset model loading) - utterance dropped.");
    }

    private IEnumerator Transcribe(AudioChunk chunk, bool isRetry = false)
    {
        _transcribing = true;

        byte[] wav = EncodeWav(chunk);

        List<IMultipartFormSection> form = new List<IMultipartFormSection>
        {
            new MultipartFormFileSection("file", wav, "utterance.wav", "audio/wav"),
            new MultipartFormDataSection("response_format", "json"),
            new MultipartFormDataSection("temperature", "0.0"),
            // Pflichtfeld des ai-stack.
            new MultipartFormDataSection("model", sttModel)
        };

        if (!string.IsNullOrWhiteSpace(sttLanguage))
            form.Add(new MultipartFormDataSection("language", sttLanguage));

        // Silero VAD on the server strips silence BEFORE Whisper decodes it. Verified
        // against the running stt service: silence went from "Thank you for watching."
        // to an empty result. This is the cure; the word list below is only a backstop.
        if (useServerVad)
            form.Add(new MultipartFormDataSection("vad_filter", "true"));

        if (!string.IsNullOrWhiteSpace(biasPrompt))
            form.Add(new MultipartFormDataSection("prompt", biasPrompt));

        using (UnityWebRequest request = UnityWebRequest.Post(ServerUrl, form))
        {
            request.timeout = Mathf.CeilToInt(requestTimeoutSec);

            float startedAt = Time.realtimeSinceStartup;
            yield return request.SendWebRequest();
            float elapsed = Time.realtimeSinceStartup - startedAt;

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[RemoteWhisper] {ServerUrl} failed: {request.error}");
                // The laptop moved, slept or lost its tunnel. Look again and do not lose
                // the move: retry once on the new address, else hear it on the headset.
                _serverBase = null;
                yield return ResolveServer(1.5f);
                _transcribing = false;
                if (_serverBase != null && !isRetry)
                {
                    yield return Transcribe(chunk, true);
                    yield break;
                }
                if (_serverBase != null) _serverBase = null; // answers /v1/models but not transcriptions
                if (backend == Backend.Auto)
                {
                    if (_whisper == null && !_loadingModel) _ = LoadModel();
                    float until = Time.realtimeSinceStartup + 20f;
                    while (_whisper == null && Time.realtimeSinceStartup < until) yield return null;
                    if (_whisper != null) yield return TranscribeOnDevice(chunk);
                }
                yield break;
            }

            string text = ExtractText(request.downloadHandler.text);
            if (debugLog) Debug.Log($"[RemoteWhisper] ({elapsed:0.00}s) \"{text}\"");

            if (string.IsNullOrWhiteSpace(text)) { _transcribing = false; yield break; }

            if (IsHallucination(text))
            {
                if (debugLog) Debug.Log($"[RemoteWhisper] Discarded hallucination: \"{text}\"");
                _transcribing = false;
                yield break;
            }

            inputController.SubmitTranscript(text);
        }

        _transcribing = false;
    }

    /// <summary>
    /// Pulls the transcript out of a JSON {"text": "..."} body, falling back to the raw
    /// body so a plain-text server works too. Avoids pulling in a JSON dependency for one field.
    /// </summary>
    internal static string ExtractText(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;

        const string key = "\"text\"";
        int keyIndex = body.IndexOf(key, StringComparison.Ordinal);
        if (keyIndex < 0) return body.Trim();

        int colon = body.IndexOf(':', keyIndex + key.Length);
        if (colon < 0) return body.Trim();

        int open = body.IndexOf('"', colon + 1);
        if (open < 0) return body.Trim();

        StringBuilder result = new StringBuilder();
        for (int i = open + 1; i < body.Length; i++)
        {
            char c = body[i];

            if (c == '\\' && i + 1 < body.Length)
            {
                char escaped = body[++i];
                // voice-proxy.py (Python json.dumps) escapes every non-ASCII character as
                // \uXXXX - "knight’s" arrived as "knightu2019s" before this was decoded.
                if (escaped == 'u' && i + 4 < body.Length &&
                    int.TryParse(body.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber,
                                 System.Globalization.CultureInfo.InvariantCulture, out int code))
                {
                    result.Append((char)code);
                    i += 4;
                    continue;
                }
                result.Append(escaped switch
                {
                    'n' => '\n',
                    't' => '\t',
                    'r' => '\r',
                    _ => escaped
                });
                continue;
            }

            if (c == '"') break;
            result.Append(c);
        }

        return result.ToString().Trim();
    }

    /// <summary>Downmixes to mono, resamples to 16 kHz and writes a 16-bit PCM WAV.</summary>
    private static byte[] EncodeWav(AudioChunk chunk)
    {
        float[] mono = ToMono(chunk.Data, chunk.Channels);
        float[] resampled = Resample(mono, chunk.Frequency, TargetSampleRate);

        int dataBytes = resampled.Length * 2;
        byte[] wav = new byte[44 + dataBytes];

        WriteAscii(wav, 0, "RIFF");
        WriteInt32(wav, 4, 36 + dataBytes);
        WriteAscii(wav, 8, "WAVE");
        WriteAscii(wav, 12, "fmt ");
        WriteInt32(wav, 16, 16);                        // PCM header size
        WriteInt16(wav, 20, 1);                         // format: PCM
        WriteInt16(wav, 22, 1);                         // channels: mono
        WriteInt32(wav, 24, TargetSampleRate);
        WriteInt32(wav, 28, TargetSampleRate * 2);      // byte rate
        WriteInt16(wav, 32, 2);                         // block align
        WriteInt16(wav, 34, 16);                        // bits per sample
        WriteAscii(wav, 36, "data");
        WriteInt32(wav, 40, dataBytes);

        int offset = 44;
        foreach (float sample in resampled)
        {
            short pcm = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
            wav[offset++] = (byte)(pcm & 0xFF);
            wav[offset++] = (byte)((pcm >> 8) & 0xFF);
        }

        return wav;
    }

    private static float[] ToMono(float[] samples, int channels)
    {
        if (channels <= 1) return samples;

        int frames = samples.Length / channels;
        float[] mono = new float[frames];

        for (int frame = 0; frame < frames; frame++)
        {
            float sum = 0f;
            for (int channel = 0; channel < channels; channel++)
                sum += samples[frame * channels + channel];

            mono[frame] = sum / channels;
        }

        return mono;
    }

    private static float[] Resample(float[] samples, int sourceRate, int targetRate)
    {
        if (sourceRate == targetRate || samples.Length == 0) return samples;

        int targetLength = Mathf.Max(1, (int)((long)samples.Length * targetRate / sourceRate));
        float[] result = new float[targetLength];
        float ratio = (float)(samples.Length - 1) / Mathf.Max(1, targetLength - 1);

        for (int i = 0; i < targetLength; i++)
        {
            float position = i * ratio;
            int left = (int)position;
            int right = Mathf.Min(left + 1, samples.Length - 1);
            result[i] = Mathf.Lerp(samples[left], samples[right], position - left);
        }

        return result;
    }

    private static void WriteAscii(byte[] buffer, int offset, string value)
    {
        for (int i = 0; i < value.Length; i++) buffer[offset + i] = (byte)value[i];
    }

    private static void WriteInt32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
        buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    private static void WriteInt16(byte[] buffer, int offset, short value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    private void OnDestroy()
    {
        _finder?.Dispose();
        if (microphoneRecord != null)
        {
            microphoneRecord.OnRecordStop -= OnRecordStop;
            microphoneRecord.OnChunkReady -= OnChunkReady;
            if (microphoneRecord.IsRecording) microphoneRecord.StopRecord();
        }
    }
}
