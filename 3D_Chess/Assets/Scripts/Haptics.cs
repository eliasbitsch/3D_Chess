using System.Collections;
using UnityEngine;

/// <summary>
/// Short controller pulses for the wand. A handful of named feels instead of raw numbers at
/// every call site, so the whole game ticks, thumps and buzzes the same way.
///
/// OVRInput vibration runs until it is told to stop, so each pulse schedules its own stop;
/// a newer pulse replaces an older one instead of stacking.
/// </summary>
public class Haptics : MonoBehaviour
{
    private static Haptics _instance;
    private Coroutine _running;

    private static Haptics Instance
    {
        get
        {
            if (_instance == null)
            {
                var go = new GameObject("Haptics");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<Haptics>();
            }
            return _instance;
        }
    }

    /// <summary>Barely there - the wand passing over something it could act on.</summary>
    public static void Tick(OVRInput.Controller c = OVRInput.Controller.RTouch) => Pulse(c, 0.30f, 0.025f, 1f);

    /// <summary>A firm click - a button pressed, a piece taken up.</summary>
    public static void Click(OVRInput.Controller c = OVRInput.Controller.RTouch) => Pulse(c, 0.65f, 0.05f, 1f);

    /// <summary>A soft, low landing - a piece set down on its square.</summary>
    public static void Thump(OVRInput.Controller c = OVRInput.Controller.RTouch) => Pulse(c, 0.9f, 0.09f, 0.35f);

    /// <summary>Two quick buzzes - that was not allowed.</summary>
    public static void Deny(OVRInput.Controller c = OVRInput.Controller.RTouch)
    {
        Instance.Play(DoubleBuzz(c));
    }

    public static void Pulse(OVRInput.Controller c, float amplitude, float seconds, float frequency)
    {
        Instance.Play(Run(c, amplitude, seconds, frequency));
    }

    private void Play(IEnumerator routine)
    {
        if (_running != null) StopCoroutine(_running);
        _running = StartCoroutine(routine);
    }

    private static IEnumerator Run(OVRInput.Controller c, float amplitude, float seconds, float frequency)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, c);
        yield return new WaitForSecondsRealtime(seconds);
        OVRInput.SetControllerVibration(0f, 0f, c);
    }

    private static IEnumerator DoubleBuzz(OVRInput.Controller c)
    {
        for (int i = 0; i < 2; i++)
        {
            OVRInput.SetControllerVibration(1f, 0.5f, c);
            yield return new WaitForSecondsRealtime(0.04f);
            OVRInput.SetControllerVibration(0f, 0f, c);
            yield return new WaitForSecondsRealtime(0.06f);
        }
    }
}
