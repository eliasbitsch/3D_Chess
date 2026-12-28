using Meta.WitAi.Data.Configuration;
using Oculus.Voice;
using UnityEngine;
using UnityEngine.SceneManagement;

// The Wit.ai client token is not in the repository. It is read from the untracked file
// Assets/Resources/WitClientToken.txt, see docs/local-secrets.md. Only the old Wit voice input
// needs it; the Whisper voice input works without.
public static class WitTokenLoader
{
    public const string ResourceName = "WitClientToken";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        var file = Resources.Load<TextAsset>(ResourceName);
        string token = file != null ? file.text.Trim() : "";
        foreach (var voice in Object.FindObjectsByType<AppVoiceExperience>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
            Apply(voice, token);
    }

    /// <summary>Gives the voice service the token. Returns false if it still has none.</summary>
    public static bool Apply(AppVoiceExperience voice, string token)
    {
        WitConfiguration shared = voice.RuntimeConfiguration?.witConfiguration;
        if (shared == null) return false;

        if (string.IsNullOrEmpty(token))
        {
            if (!string.IsNullOrEmpty(shared.GetClientAccessToken())) return true;
            if (voice.isActiveAndEnabled)
                Debug.LogWarning("[Voice] No Wit.ai token, so the Wit voice input stays off. Put the client " +
                                 $"token into Assets/Resources/{ResourceName}.txt, see docs/local-secrets.md");
            return false;
        }

        // Work on a copy: in the Editor SetClientAccessToken() saves the asset it is called on,
        // which would write the token back into the tracked ChessVoice.asset.
        WitConfiguration copy = Object.Instantiate(shared);
        copy.name = shared.name;
        copy.SetClientAccessToken(token);
        voice.RuntimeConfiguration.witConfiguration = copy;
        return true;
    }
}
