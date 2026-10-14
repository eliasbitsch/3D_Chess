using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Oculus.Voice;
using Meta.WitAi;
using Meta.WitAi.Events;

public class FloatingTranscriptPopup : MonoBehaviour
{
    [Header("Voice SDK")]
    [SerializeField] private AppVoiceExperience voiceService;

    [Header("Camera")]
    [SerializeField] private Camera cameraOverride;

    [Header("Font")]
    [Tooltip("Leer = TMP-Standard. Fuer den Harry-Potter-Look das DYNAMISCHE Asset " +
             "zuweisen; das statische hat zu wenige Glyphen fuer freien Text.")]
    [SerializeField] private TMP_FontAsset font;

    [Header("Magic")]
    [Tooltip("Letters hover and the text gets stacked depth layers.")]
    [SerializeField] private bool magicEffect = true;

    [Header("Placement")]
    [Tooltip("ON: the popup hovers over the chess board and moves with it. " +
             "OFF: it is placed once in front of you and stays there.")]
    [SerializeField] private bool anchorToBoard = true;
    [Tooltip("Height above the board, in metres.")]
    [SerializeField] private float heightAboveBoard = 0.45f;
    [Tooltip("Shift along the board's own forward axis, in metres. Positive pushes it to the far side.")]
    [SerializeField] private float depthOffset = 0.18f;
    [Tooltip("ON: the popup is placed once and then stays put. Only used when not anchored to the board.")]
    [SerializeField] private bool anchorInWorld = true;
    [Tooltip("Keep facing the viewer. Costs nothing and keeps the text readable from any side.")]
    [SerializeField] private bool faceViewer = true;

    [Header("Readability")]
    [Tooltip("Dark panel behind the text. Gold on a bright wall has almost no contrast, " +
             "and raising the text alpha does not help - it is already opaque. A backdrop " +
             "makes it legible no matter how bright the room is.")]
    [SerializeField] private bool useBackdrop = true;
    [SerializeField] private Color backdropColor = new Color(0.03f, 0.02f, 0.05f, 0.72f);
    [Tooltip("How far BEHIND the text the backdrop sits, in local units. It has to clear the " +
             "depth layers of MagicTextEffect, otherwise it covers them and the text goes flat.")]
    [SerializeField] private float backdropDepth = 10f;
    [Tooltip("Dark rim around each glyph, as a fraction of the glyph. 0 disables it.")]
    [SerializeField, Range(0f, 0.5f)] private float outlineWidth = 0.18f;

    [Header("Popup layout")]
    [SerializeField] private float distanceFromCamera = 1.5f;
    [SerializeField] private Vector3 localOffset = new Vector3(0f, -0.2f, 0f);
    [SerializeField] private Vector2 panelSize = new Vector2(450f, 180f);

    private Camera mainCam;
    private Canvas popupCanvas;
    private RectTransform popupRect;
    private TextMeshProUGUI transcriptText;
    private bool popupCreated;
    private Transform boardTransform;

    void Awake()
    {
        if (cameraOverride != null)
            mainCam = cameraOverride;
        else
            mainCam = Camera.main;

        if (mainCam == null)
        {
            Debug.LogError("[FloatingTranscriptPopup] Main Camera not found.");
        }

        if (voiceService == null)
            voiceService = FindObjectOfType<AppVoiceExperience>();

        if (voiceService == null)
            Debug.Log("[FloatingTranscriptPopup] No AppVoiceExperience; text comes from " +
                      "VoiceInputController instead.");
    }

    void OnEnable()
    {
        ChessBoard.BoardPlaced += OnBoardPlaced;
        RegisterVoiceEvents(true);
    }

    void OnDisable()
    {
        ChessBoard.BoardPlaced -= OnBoardPlaced;
        RegisterVoiceEvents(false);
    }

    void LateUpdate()
    {
        UpdatePopupTransform();
    }

    Transform Board()
    {
        if (boardTransform == null)
        {
            ChessBoard board = FindObjectOfType<ChessBoard>();
            if (board != null) boardTransform = board.transform;
        }
        return boardTransform;
    }

    void OnBoardPlaced()
    {
        SetText("Say your move, e.g. \"e2 to e4\".");
    }

    /// <summary>
    /// Builds the popup the first time anything wants to show text. It used to be created
    /// only from the board-placement event; if that flow never ran, SetText() wrote into a
    /// null label and nothing appeared, with no error to explain why.
    /// </summary>
    void EnsurePopup()
    {
        if (popupCreated) return;

        if (mainCam == null) mainCam = cameraOverride != null ? cameraOverride : Camera.main;
        if (mainCam == null) mainCam = FindObjectOfType<Camera>();
        if (mainCam == null)
        {
            Debug.LogWarning("[FloatingTranscriptPopup] No camera yet, deferring.");
            return;
        }

        CreatePopupUI();
        popupCreated = true;
    }

    void CreatePopupUI()
    {
        GameObject canvasGO = new GameObject("FloatingTranscriptCanvas");
        popupCanvas = canvasGO.AddComponent<Canvas>();
        popupCanvas.renderMode = RenderMode.WorldSpace;
        popupCanvas.worldCamera = mainCam;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        canvasGO.AddComponent<GraphicRaycaster>();

        popupRect = canvasGO.GetComponent<RectTransform>();
        popupRect.SetParent(transform, false);
        popupRect.sizeDelta = panelSize;
        popupRect.localScale = Vector3.one * 0.0025f;

        if (useBackdrop)
        {
            // First child = drawn first = behind everything else on this canvas.
            GameObject backdropGO = new GameObject("Backdrop");
            backdropGO.transform.SetParent(canvasGO.transform, false);

            Image backdrop = backdropGO.AddComponent<Image>();
            backdrop.color = backdropColor;
            backdrop.raycastTarget = false;

            RectTransform backdropRect = backdrop.rectTransform;
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            // Push it behind the extrusion, or it occludes exactly the layers that make
            // the text look three-dimensional.
            backdropRect.localPosition = new Vector3(0f, 0f, backdropDepth);
        }

        GameObject textGO = new GameObject("TranscriptText");
        textGO.transform.SetParent(canvasGO.transform, false);

        transcriptText = textGO.AddComponent<TextMeshProUGUI>();
        if (font != null) transcriptText.font = font;
        transcriptText.text = "";
        transcriptText.fontSize = 44f;
        transcriptText.enableWordWrapping = true;
        transcriptText.alignment = TextAlignmentOptions.Center;
        transcriptText.color = new Color32(0xF0, 0xD2, 0x7A, 0xFF);  // Harry-Potter-Gold

        if (outlineWidth > 0f)
        {
            // Gives the glyphs a dark rim, so they hold their shape even where the
            // backdrop is thin or the room behind is very bright.
            transcriptText.outlineWidth = outlineWidth;
            transcriptText.outlineColor = new Color32(20, 12, 4, 255);
        }

        // The rect MUST be final before MagicTextEffect is added. AddComponent runs Awake
        // synchronously, and BuildLayers() copies the front face's anchors, size and margin
        // to every depth layer. Adding the effect first meant the layers were built from the
        // default centred rect while the front face then became a stretched, inset one - so
        // the stack wrapped at a different width and drifted off as a visible second copy of
        // the sentence, while the front face was left with no extrusion behind it.
        RectTransform textRect = transcriptText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(20f, 20f);
        textRect.offsetMax = new Vector2(-20f, -20f);

        if (magicEffect) textGO.AddComponent<MagicTextEffect>();
    }

    private bool placed;

    void UpdatePopupTransform()
    {
        if (mainCam == null || popupRect == null) return;

        Transform board = anchorToBoard ? Board() : null;

        if (board != null)
        {
            // Follow the board every frame - it can still be moved and rescaled by its
            // placement handles. Deliberately NOT parented: a child would inherit the
            // board's rotation, and the text has to keep facing the viewer instead.
            popupRect.position = board.position
                                 + board.up * heightAboveBoard
                                 + board.forward * depthOffset;
        }
        else if (!anchorInWorld || !placed)
        {
            Vector3 basePos = mainCam.transform.position + mainCam.transform.forward * distanceFromCamera;
            popupRect.position = basePos + mainCam.transform.TransformVector(localOffset);
            placed = true;
        }

        if (faceViewer || (!anchorToBoard && !anchorInWorld))
        {
            Vector3 lookDir = popupRect.position - mainCam.transform.position;
            if (lookDir.sqrMagnitude > 0.0001f)
                popupRect.rotation = Quaternion.LookRotation(lookDir, Vector3.up);
        }
    }

    /// <summary>Drops the anchor so the next line of text is placed in front of you again.</summary>
    public void Reposition() => placed = false;

    void RegisterVoiceEvents(bool subscribe)
    {
        if (voiceService == null || voiceService.VoiceEvents == null)
        {
            return;   // Kein Wit-SDK im Einsatz - Text kommt ueber SetText().
        }

        VoiceEvents events = voiceService.VoiceEvents;

        if (subscribe)
        {
            events.OnPartialTranscription.AddListener(OnPartialTranscription);
            events.OnFullTranscription.AddListener(OnFullTranscription);
        }
        else
        {
            events.OnPartialTranscription.RemoveListener(OnPartialTranscription);
            events.OnFullTranscription.RemoveListener(OnFullTranscription);
        }
    }

    void OnPartialTranscription(string text)
    {
        Debug.Log("[FloatingTranscriptPopup] Partial: " + text);
        if (transcriptText != null)
            transcriptText.text = text;
    }

    void OnFullTranscription(string text)
    {
        Debug.Log("[FloatingTranscriptPopup] Full: " + text);
        // Final user-facing message is handled by VoiceMoveInterpreter.
    }

    public void ClearText()
    {
        EnsurePopup();
        if (transcriptText != null)
            transcriptText.text = string.Empty;
    }

    public void SetText(string text)
    {
        EnsurePopup();
        if (transcriptText != null)
            transcriptText.text = text;
        else
            Debug.LogWarning($"[FloatingTranscriptPopup] Could not show: {text}");
    }
}
