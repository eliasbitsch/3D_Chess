using System.Collections.Generic;
using UnityEngine;
using UnityChess;
using WizardChess.Voice;

// The seam between "some source of text" and "a chess move".
// Whatever produces a transcript (Wit today, Whisper later) calls SubmitTranscript().
// Everything below the transcript is source-agnostic: match against the current
// legal moves, and if confident enough, execute. Non-move chatter is dropped.
public class VoiceInputController : MonoBehaviour
{
    [SerializeField] private GameManager gameManager;
    [SerializeField] private FloatingTranscriptPopup popup;

    [Header("Matching")]
    [Tooltip("Below this confidence the utterance is ignored (hands-free gate).")]
    [SerializeField, Range(0f, 2f)] private float acceptThreshold = 0.55f;
    [SerializeField] private bool debugLog = true;

    void Awake()
    {
        if (gameManager == null) gameManager = FindObjectOfType<GameManager>();
        if (popup == null) popup = FindObjectOfType<FloatingTranscriptPopup>();
    }

    /// <summary>Entry point for any speech source. Returns true if a move was played.</summary>
    public bool SubmitTranscript(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript) || gameManager == null)
            return false;

        // Immer zeigen, was verstanden wurde - auch wenn daraus kein Zug wird.
        if (popup != null) popup.SetText($"“{transcript}”");

        List<MoveOption> legal = LegalMoveCollector.Collect(gameManager.chessGame);
        if (legal.Count == 0)
        {
            Log($"[Voice] No legal moves to match against.");
            return false;
        }

        bool matched = VoiceMoveMatcher.TryMatch(transcript, legal, out MoveOption best,
                                                 out float confidence, acceptThreshold);

        if (!matched)
        {
            Log($"[Voice] Ignored \"{transcript}\" (best conf {confidence:0.00} < {acceptThreshold:0.00})");
            // Deliberately silent in the UI: non-move speech should feel like it was never meant as input.
            return false;
        }

        var from = new Square(best.FromFile, best.FromRank);
        var to = new Square(best.ToFile, best.ToRank);

        bool ok = gameManager.TryMoveByVoice(from, to, out string error);
        if (!ok)
        {
            Log($"[Voice] Matched {best.San()} but move rejected: {error}");
            if (popup != null) popup.SetText($"{best.Describe()}?\n<size=55%>{error}");
            return false;
        }

        // GameManager.TryMoveByVoice only executes and places the move. Every other move
        // path (hand drop, wand, engine, network) then flips the turn display and announces
        // check/mate; without this a voice move left the turn marker on the wrong side and
        // a checkmate by voice went unannounced.
        gameManager.HideLegalMoves();
        gameManager.SwitchSide();
        gameManager.ShowGameState();

        Log($"[Voice] \"{transcript}\" -> {best.San()} (conf {confidence:0.00})");
        if (popup != null) popup.SetText($"{best.Describe()}\n<size=55%>{best.San()}");
        return true;
    }

    void Log(string msg)
    {
        if (debugLog) Debug.Log(msg);
    }
}
