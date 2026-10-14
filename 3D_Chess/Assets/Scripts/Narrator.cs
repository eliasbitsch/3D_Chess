using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The old wizard who walks the player through the game. He speaks along the existing menu
/// cards instead of over them, and his words appear as subtitles inside those cards:
///
///   Start card          -> welcome
///   Place-board card    -> how to grab and stretch the board
///   House card          -> choosing a house
///   a house tapped      -> a remark on that house
///   game begins         -> the controls, on the start card brought back without its button
///   B-button reset      -> a one-line quip
///
/// Each step plays once, when its card appears; closing the card cuts the line short. Voice
/// clips and their texts live in Resources/Narrator - narrator_lines.json is the single
/// source for the subtitles, so the card always says what the voice says.
///
/// Cards are placed in front of the player when they open and then hold still (they are
/// tapped with the wand, so they must not follow the head).
/// Music is kept well under the voice and ducked further while he speaks.
/// Self-installing on MainScene load. X on the left controller skips a line.
/// </summary>
public class Narrator : MonoBehaviour
{
    private const string Folder = "Narrator";
    private const string SceneName = "MainScene";

    // Card GameObjects in MainScene, by name (see the menu flow in UI/Moving UI*).
    private const string StartCard = "UI Explenation Dialog";
    private const string BoardCard = "Place Chessboard Dialog";
    private const string HouseCard = "Theme Popup Jan";

    private static readonly string[] StartLines = { "01_welcome" };
    private static readonly string[] BoardLines = { "06_place_board" };
    private static readonly string[] HouseLines = { "07_choose_house" };
    private static readonly string[] GameLines = { "02_talk", "03_wand", "04_reset", "05_goodbye" };
    private const string QuipKey = "10_reset_quip";
    // Indexed like ColorPicker's houses: 0 Gryffindor, 1 Slytherin, 2 Ravenclaw, 3 Hufflepuff.
    private static readonly string[] HouseComments = { "20_gryffindor", "21_slytherin", "22_ravenclaw", "23_hufflepuff" };

    [Header("Card placement")]
    [Tooltip("Cards appear this far in front of the eyes - within reach of the wand tip.")]
    public float cardDistance = 0.55f;
    public float cardBelowEyes = 0.2f;
    [Tooltip("Clearance between the card's lower edge and the tallest piece when the card would " +
             "otherwise end up inside the board.")]
    public float clearAboveBoard = 0.12f;
    [Tooltip("How quickly an open card turns to keep facing the player.")]
    public float turnSpeed = 4f;

    [Header("Timing")]
    public float delayAfterCardAppears = 0.8f;
    public float pauseBetweenLines = 0.5f;

    [Header("Mix")]
    [Range(0f, 1f)] public float voiceVolume = 1f;
    [Tooltip("Background music level while nobody speaks.")]
    [Range(0f, 1f)] public float musicVolume = 0.18f;
    [Tooltip("Background music level under the voice.")]
    [Range(0f, 1f)] public float musicUnderVoice = 0.06f;

    public OVRInput.Button skipButton = OVRInput.Button.One;
    public OVRInput.Controller skipController = OVRInput.Controller.LTouch;

    private readonly Dictionary<string, (AudioClip clip, string text)> _lines =
        new Dictionary<string, (AudioClip, string)>();
    private readonly HashSet<string> _played = new HashSet<string>();
    private readonly List<AudioSource> _music = new List<AudioSource>();
    private AudioSource _voice;
    private GameObject _start, _board, _house;
    private TMP_Text _template;
    private Coroutine _speaking;
    private GameObject _speakingCard;
    private bool _skip;
    private bool _gameBegan;
    private readonly Dictionary<GameObject, bool> _wasActive = new Dictionary<GameObject, bool>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded += (scene, mode) =>
        {
            if (scene.name != SceneName || FindObjectOfType<Narrator>() != null) return;
            new GameObject("Narrator").AddComponent<Narrator>();
        };
    }

    private void Awake()
    {
        LoadLines();
        _voice = gameObject.AddComponent<AudioSource>();
        _voice.playOnAwake = false;
        _voice.spatialBlend = 0f;
        _voice.volume = voiceVolume;
    }

    private void OnEnable()
    {
        ChessBoard.GameBegan += OnGameBegan;
        ColorPicker.HouseChosen += OnHouseChosen;
        PiecesReturnHome.GameReset += OnGameReset;
    }

    private void OnDisable()
    {
        ChessBoard.GameBegan -= OnGameBegan;
        ColorPicker.HouseChosen -= OnHouseChosen;
        PiecesReturnHome.GameReset -= OnGameReset;
    }

    private void Start()
    {
        _start = FindByName(StartCard);
        _board = FindByName(BoardCard);
        _house = FindByName(HouseCard);
        if (_start != null) _template = FindText(_start, "BodyText");
        if (_start == null || _template == null)
            Debug.LogWarning("[Narrator] Start card or its BodyText not found - subtitles will be missing.");
    }

    private void Update()
    {
        if (_speaking != null && OVRInput.GetDown(skipButton, skipController)) _skip = true;

        // Each card is put in front of the player the moment it opens, then left alone:
        // it has to hold still to be tapped, so it does not follow the head.
        PlaceWhenOpened(_start);
        PlaceWhenOpened(_board);
        PlaceWhenOpened(_house);
        FaceHead(_start);
        FaceHead(_board);
        FaceHead(_house);

        // A card that closes takes its line with it.
        if (_speaking != null && _speakingCard != null && !_speakingCard.activeInHierarchy)
            StopSpeaking();

        if (_speaking == null && !_gameBegan)
        {
            if (TryStep(_start, "start", StartLines)) return;
            if (TryStep(_board, "board", BoardLines)) return;
            TryStep(_house, "house", HouseLines);
        }

        MixMusic();
    }

    private void PlaceWhenOpened(GameObject card)
    {
        if (card == null) return;
        bool active = card.activeInHierarchy;
        _wasActive.TryGetValue(card, out bool was);
        _wasActive[card] = active;
        if (active && !was) PlaceInFront(card);
    }

    /// <summary>
    /// Moves the card's holder ("Moving UI ...") so the card stands in front of the eyes,
    /// upright and facing the player. The cards are authored facing +Z from the origin,
    /// so "facing the player" is simply the holder looking along the flat gaze.
    /// </summary>
    private void PlaceInFront(GameObject card)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform head = cam.transform;
        Transform holder = card.transform.parent != null ? card.transform.parent : card.transform;

        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        forward.Normalize();

        holder.rotation = Quaternion.LookRotation(forward, Vector3.up);
        Vector3 target = head.position + forward * cardDistance + Vector3.down * cardBelowEyes;
        target = AboveBoard(card, target);
        holder.position += target - card.transform.position;
    }

    /// <summary>
    /// If the spot would put the card inside the board and its pieces, lift it until its
    /// lower edge clears the tallest of them.
    /// </summary>
    private Vector3 AboveBoard(GameObject card, Vector3 target)
    {
        ChessBoard board = FindObjectOfType<ChessBoard>();
        if (board == null) return target;

        bool any = false;
        Bounds b = default;
        foreach (Renderer r in board.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
        }
        if (!any) return target;

        float halfHeight = 0f;
        var rect = card.GetComponentInChildren<RectTransform>();
        if (rect != null)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            halfHeight = (corners[1].y - corners[0].y) * 0.5f;
        }

        Bounds footprint = b;
        footprint.Expand(new Vector3(0.15f, 0f, 0.15f));
        bool overBoard = target.x > footprint.min.x && target.x < footprint.max.x &&
                         target.z > footprint.min.z && target.z < footprint.max.z;
        if (overBoard)
            target.y = Mathf.Max(target.y, b.max.y + clearAboveBoard + halfHeight);
        return target;
    }

    /// <summary>Keeps an open card turned towards the player - it stays put, it only turns.</summary>
    private void FaceHead(GameObject card)
    {
        if (card == null || !card.activeInHierarchy || Camera.main == null) return;
        Transform holder = card.transform.parent != null ? card.transform.parent : card.transform;
        Vector3 away = Vector3.ProjectOnPlane(card.transform.position - Camera.main.transform.position, Vector3.up);
        if (away.sqrMagnitude < 1e-4f) return;
        Quaternion want = Quaternion.LookRotation(away, Vector3.up);
        holder.rotation = Quaternion.Slerp(holder.rotation, want, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
    }

    private void OnHouseChosen(int index, bool side)
    {
        if (_gameBegan || _house == null || index < 0 || index >= HouseComments.Length) return;
        if (!_lines.ContainsKey(HouseComments[index])) return;
        _played.Add("house");   // the choice is made - no need for the invitation any more
        StopSpeaking();
        _speaking = StartCoroutine(Speak(_house, new[] { HouseComments[index] }, 0.1f, false));
    }

    private bool TryStep(GameObject card, string step, string[] keys)
    {
        if (card == null || !card.activeInHierarchy || _played.Contains(step)) return false;
        _played.Add(step);
        _speaking = StartCoroutine(Speak(card, keys, delayAfterCardAppears, false));
        return true;
    }

    private void OnGameBegan()
    {
        _gameBegan = true;
        StopSpeaking();
        if (_start == null) return;

        // The start card comes back as the wizard's card, without its Start button, where
        // the last menu card stood.
        SetTitle(_start, "How to play");
        SetButtonsVisible(_start, false);
        _start.SetActive(true);
        PlaceInFront(_start);
        _wasActive[_start] = true;
        _speaking = StartCoroutine(Speak(_start, GameLines, delayAfterCardAppears, true));
    }

    private void OnGameReset()
    {
        if (_speaking != null || _start == null || !_lines.ContainsKey(QuipKey)) return;
        SetTitle(_start, "Wizard's Chess");
        SetButtonsVisible(_start, false);
        _start.SetActive(true);
        PlaceInFront(_start);
        _wasActive[_start] = true;
        _speaking = StartCoroutine(Speak(_start, new[] { QuipKey }, 0.3f, true));
    }

    private IEnumerator Speak(GameObject card, string[] keys, float delay, bool closeCardAfter)
    {
        _speakingCard = card;
        yield return new WaitForSeconds(delay);

        if (card == _start && !_gameBegan) SetTitle(_start, "Welcome to Wizard's Chess");
        TMP_Text subtitle = SubtitleFor(card);

        foreach (string key in keys)
        {
            if (!_lines.TryGetValue(key, out var line)) continue;
            _skip = false;
            if (subtitle != null)
            {
                subtitle.text = line.text;
                subtitle.maxVisibleCharacters = 0;
            }
            _voice.clip = line.clip;
            _voice.Play();

            // Subtitles run a little ahead of the voice, so reading never waits for it.
            float length = Mathf.Max(0.1f, line.clip.length);
            for (float t = 0f; t < length && !_skip; t += Time.deltaTime)
            {
                if (subtitle != null)
                    subtitle.maxVisibleCharacters = Mathf.CeilToInt(line.text.Length * Mathf.Clamp01(t / (length * 0.85f)));
                yield return null;
            }
            _voice.Stop();
            if (subtitle != null) subtitle.maxVisibleCharacters = line.text.Length;
            if (!_skip) yield return new WaitForSeconds(pauseBetweenLines);
        }

        if (closeCardAfter)
        {
            card.SetActive(false);
            SetButtonsVisible(card, true);
        }
        _speaking = null;
        _speakingCard = null;
    }

    private void StopSpeaking()
    {
        if (_speaking != null) StopCoroutine(_speaking);
        _speaking = null;
        _speakingCard = null;
        if (_voice != null) _voice.Stop();
    }

    // ---- subtitles inside the cards -----------------------------------------------------

    private readonly Dictionary<GameObject, TMP_Text> _subtitles = new Dictionary<GameObject, TMP_Text>();

    /// <summary>
    /// The card's own body text if it has one; otherwise a copy of the start card's body
    /// text, slotted in right under the card's title. The cards lay their content out with
    /// a layout group, so the copy takes its place without any manual positioning.
    /// </summary>
    private TMP_Text SubtitleFor(GameObject card)
    {
        if (_subtitles.TryGetValue(card, out TMP_Text known) && known != null) return known;

        TMP_Text body = FindText(card, "BodyText");
        if (body == null && _template != null)
        {
            TMP_Text title = FindText(card, "Text (TMP)") ?? FindText(card, "TitleTextLabel");
            if (title != null)
            {
                body = Instantiate(_template, title.transform.parent, false);
                body.name = "NarratorSubtitle";
                body.transform.SetSiblingIndex(title.transform.GetSiblingIndex() + 1);
                body.gameObject.SetActive(true);
            }
        }
        if (body != null)
        {
            body.enableWordWrapping = true;
            body.enableAutoSizing = true;
            body.fontSizeMax = Mathf.Max(body.fontSizeMax, body.fontSize);
            body.fontSizeMin = Mathf.Min(body.fontSizeMax * 0.6f, body.fontSize);
        }
        _subtitles[card] = body;
        return body;
    }

    private static void SetTitle(GameObject card, string title)
    {
        foreach (TMP_Text t in card.GetComponentsInChildren<TMP_Text>(true))
            if (t.name == "TitleTextLabel" || (t.name == "Text (TMP)" && t.GetComponentInParent<Button>() == null))
                t.text = title;
    }

    private static void SetButtonsVisible(GameObject card, bool visible)
    {
        foreach (Button b in card.GetComponentsInChildren<Button>(true))
            if (b.gameObject.name.Contains("Button")) b.gameObject.SetActive(visible);
    }

    private static TMP_Text FindText(GameObject root, string name)
    {
        foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
            if (t.name == name && t.GetComponentInParent<Button>() == null) return t;
        return null;
    }

    private static GameObject FindByName(string name)
    {
        foreach (Transform t in FindObjectsOfType<Transform>(true))
            if (t.name == name && t.gameObject.scene.IsValid()) return t.gameObject;
        return null;
    }

    // ---- music ---------------------------------------------------------------------------

    private float _nextMusicScan;

    // Long looping clips are music; everything short is a sound effect and left alone.
    private void MixMusic()
    {
        if (Time.unscaledTime >= _nextMusicScan)
        {
            _nextMusicScan = Time.unscaledTime + 2f;
            _music.Clear();
            foreach (AudioSource s in FindObjectsOfType<AudioSource>(true))
                if (s != _voice && s.loop && s.clip != null && s.clip.length > 20f) _music.Add(s);
        }
        float target = _voice.isPlaying ? musicUnderVoice : musicVolume;
        float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f);
        foreach (AudioSource s in _music)
            if (s != null) s.volume = Mathf.Lerp(s.volume, target, k);
    }

    private void LoadLines()
    {
        var json = Resources.Load<TextAsset>(Folder + "/narrator_lines");
        if (json == null) { Debug.LogWarning("[Narrator] narrator_lines.json missing."); return; }

        foreach (Match m in Regex.Matches(json.text, "\"([^\"]+)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
        {
            string key = m.Groups[1].Value;
            var clip = Resources.Load<AudioClip>(Folder + "/" + key);
            if (clip == null) { Debug.LogWarning($"[Narrator] No clip for {key}."); continue; }
            _lines[key] = (clip, Regex.Unescape(m.Groups[2].Value));
        }
    }
}
