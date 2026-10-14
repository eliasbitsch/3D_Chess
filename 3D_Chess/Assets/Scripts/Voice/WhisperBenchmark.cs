using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Whisper;
using Whisper.Native;
using Debug = UnityEngine.Debug;

// On-device Whisper timing, measured while the game renders.
//
// Dormant unless <persistentDataPath>/whisper-bench/ exists. Push models (*.bin) and
// 16 kHz mono 16-bit clips (*.wav) there with adb; results go to results.txt in the
// same folder and to logcat with the prefix [BENCH]. The last line is BENCH_DONE.
//
// Per model: load time, then every clip with the full 30 s window (audioCtx 0) and
// with audioCtx scaled to the clip (len/30*1500+128, whisper.cpp #1855), then a
// thread sweep on one clip. Frame time is tracked during each run to show the hitch.
public class WhisperBenchmark : MonoBehaviour
{
    private const string BiasPrompt =
        "This is a chess game. Moves use files a to h and ranks 1 to 8, " +
        "and pieces king queen rook bishop knight pawn.";
    private const int Runs = 3;
    private const int DefaultThreads = 3;   // the Quest 3 exposes 3 cores to apps
    private static readonly int[] SweepThreads = { 1, 2, 4 };

    private string _dir;
    private StreamWriter _out;
    private volatile bool _measuring;
    private float _maxFrame;
    private float _sumFrame;
    private int _frames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        string dir = Path.Combine(Application.persistentDataPath, "whisper-bench");
        if (!Directory.Exists(dir) || FindObjectOfType<WhisperBenchmark>() != null) return;
        var go = new GameObject("WhisperBenchmark");
        DontDestroyOnLoad(go);
        go.AddComponent<WhisperBenchmark>()._dir = dir;
    }

    private void Update()
    {
        if (!_measuring) return;
        float dt = Time.unscaledDeltaTime;
        _sumFrame += dt;
        _frames++;
        if (dt > _maxFrame) _maxFrame = dt;
    }

    private async void Start()
    {
        _out = new StreamWriter(Path.Combine(_dir, "results.txt"), false, Encoding.UTF8) { AutoFlush = true };
        try
        {
            await Task.Delay(8000);   // let the scene settle before measuring
            await Run();
        }
        catch (Exception e)
        {
            Log("BENCH_ERROR " + e);
        }
        Log("BENCH_DONE");
        _out.Dispose();
    }

    private async Task Run()
    {
        Log($"device={SystemInfo.deviceModel} cores={SystemInfo.processorCount} " +
            $"cpu={SystemInfo.processorType} mem={SystemInfo.systemMemorySize}MB " +
            $"refresh={Screen.currentResolution.refreshRateRatio.value:F0}Hz");
        Log("whisper " + WhisperWrapper.GetSystemInfo());

        var clips = Directory.GetFiles(_dir, "*.wav").OrderBy(p => p)
            .Select(p => (name: Path.GetFileNameWithoutExtension(p), samples: ReadWav(p)))
            .ToList();
        foreach (var c in clips)
            Log($"clip {c.name} {c.samples.Length / 16000f:F2}s");

        foreach (string modelPath in Directory.GetFiles(_dir, "*.bin").OrderBy(p => p))
        {
            string model = Path.GetFileNameWithoutExtension(modelPath);
            var cp = WhisperContextParams.GetDefaultParams();
            cp.UseGpu = false;
            var sw = Stopwatch.StartNew();
            // whisper.unity reads files through UnityWebRequest on Android, which needs a file://
            // URL; plain paths fail silently. Reading the bytes ourselves sidesteps that.
            byte[] weights = File.ReadAllBytes(modelPath);
            WhisperWrapper w = await WhisperWrapper.InitFromBufferAsync(weights, cp);
            weights = null;
            if (w == null) { Log($"model={model} LOAD_FAILED"); continue; }
            Log($"model={model} load_ms={sw.ElapsedMilliseconds}");

            // First inference pays one-off allocations; keep it out of the numbers.
            await Measure(w, model, clips[0].name, clips[0].samples, DefaultThreads, 0, 1, "warmup");

            foreach (var c in clips)
            {
                await Measure(w, model, c.name, c.samples, DefaultThreads, 0, Runs, "full");
                await Measure(w, model, c.name, c.samples, DefaultThreads, AdaptiveCtx(c.samples.Length), Runs, "adaptive");
            }

            var sweep = clips.FirstOrDefault(c => c.name.Contains("knight"));
            if (sweep.samples == null) sweep = clips[0];
            foreach (int t in SweepThreads)
                await Measure(w, model, sweep.name, sweep.samples, t, AdaptiveCtx(sweep.samples.Length), Runs, "threads");

            w = null;
            GC.Collect();
            GC.WaitForPendingFinalizers();   // ~WhisperWrapper calls whisper_free
        }
    }

    private static int AdaptiveCtx(int sampleCount)
    {
        float sec = sampleCount / 16000f;
        return Mathf.Min(1500, Mathf.CeilToInt(sec / 30f * 1500f) + 128);
    }

    private async Task Measure(WhisperWrapper w, string model, string clip, float[] samples,
                               int threads, int audioCtx, int runs, string tag)
    {
        var p = WhisperParams.GetDefaultParams(WhisperSamplingStrategy.WHISPER_SAMPLING_GREEDY);
        p.Language = "en";
        p.Translate = false;
        p.NoContext = true;
        p.SingleSegment = true;
        p.InitialPrompt = BiasPrompt;
        p.ThreadsCount = threads;
        p.AudioCtx = audioCtx;

        var times = new List<long>();
        string text = "";
        for (int i = 0; i < runs; i++)
        {
            _maxFrame = 0; _sumFrame = 0; _frames = 0;
            _measuring = true;
            var sw = Stopwatch.StartNew();
            WhisperResult r = await w.GetTextAsync(samples, 16000, 1, p);
            sw.Stop();
            _measuring = false;
            times.Add(sw.ElapsedMilliseconds);
            text = r?.Result?.Trim() ?? "<null>";
            float avg = _frames > 0 ? _sumFrame / _frames * 1000f : 0f;
            Log($"{tag} model={model} clip={clip} threads={threads} ctx={audioCtx} run={i} " +
                $"ms={sw.ElapsedMilliseconds} frame_avg={avg:F1}ms frame_max={_maxFrame * 1000f:F1}ms text=\"{text}\"");
        }
        times.Sort();
        if (runs > 1)
            Log($"SUMMARY {tag} model={model} clip={clip} threads={threads} ctx={audioCtx} " +
                $"median_ms={times[times.Count / 2]} min_ms={times[0]} text=\"{text}\"");
    }

    private void Log(string line)
    {
        Debug.Log("[BENCH] " + line);
        _out?.WriteLine(line);
    }

    // Minimal PCM16 mono WAV reader: walks the chunks, returns the data chunk as floats.
    private static float[] ReadWav(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        int pos = 12;
        while (pos + 8 <= b.Length)
        {
            string id = Encoding.ASCII.GetString(b, pos, 4);
            int size = BitConverter.ToInt32(b, pos + 4);
            if (id == "data")
            {
                int n = Math.Min(size, b.Length - pos - 8) / 2;
                var s = new float[n];
                for (int i = 0; i < n; i++)
                    s[i] = BitConverter.ToInt16(b, pos + 8 + i * 2) / 32768f;
                return s;
            }
            pos += 8 + size + (size & 1);
        }
        throw new InvalidDataException("no data chunk in " + path);
    }
}
