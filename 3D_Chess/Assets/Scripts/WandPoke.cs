using Oculus.Interaction;
using UnityEngine;

/// <summary>
/// Lets the wand tip press menu buttons: touch the button with the tip, like tapping it with
/// a finger. A Poke interactor from the Interaction SDK rides on the tip, so every menu card
/// that already reacts to finger pokes (PokeInteractable + PointableCanvas) works unchanged -
/// same hover, same press depth, same Button.onClick.
///
/// Self-installing on MainScene load, like WandMove and the Narrator.
/// </summary>
public class WandPoke : MonoBehaviour
{
    [Tooltip("Radius of the poking point, in metres. Slightly fatter than a fingertip, " +
             "because a wand tip is harder to aim than a finger.")]
    public float radius = 0.008f;

    private PokeInteractor _poke;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) =>
        {
            if (scene.name != "MainScene" || FindObjectOfType<WandPoke>() != null) return;
            new GameObject("WandPoke").AddComponent<WandPoke>();
        };
    }

    private void Start()
    {
        GameObject wand = GameObject.Find("ElderWand");
        Transform tip = wand != null ? wand.transform.Find("Tip") : null;
        if (tip == null)
        {
            Debug.LogWarning("[WandPoke] No ElderWand/Tip - menu buttons stay finger-only.");
            enabled = false;
            return;
        }

        // Built inactive so the interactor's Awake/Start see a complete setup.
        var point = new GameObject("WandPokePoint");
        point.SetActive(false);
        point.transform.SetParent(tip, false);
        _poke = point.AddComponent<PokeInteractor>();
        _poke.InjectAllPokeInteractor(point.transform, radius);
        point.SetActive(true);

        _poke.WhenStateChanged += OnStateChanged;
        Debug.Log("[WandPoke] Wand tip can press buttons.");
    }

    private void OnDestroy()
    {
        if (_poke != null) _poke.WhenStateChanged -= OnStateChanged;
    }

    private static void OnStateChanged(InteractorStateChangeArgs args)
    {
        if (args.NewState == InteractorState.Select) Haptics.Click();
        else if (args.NewState == InteractorState.Hover && args.PreviousState == InteractorState.Normal) Haptics.Tick();
    }
}
