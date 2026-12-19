using System.Collections.Generic;
using NUnit.Framework;
using UnityChess;
using WizardChess.Voice;

// EditMode tests for the logic behind the 2026-12-11 fixes, so the Quest check only has to cover
// what needs the headset (voice through the laptop, the look of a landed piece).
public class WizardChessEditModeTests
{
    static MoveOption Move(string piece, string from, string to, bool capture = false) => new MoveOption
    {
        PieceType = piece,
        FromFile = from[0] - 'a' + 1, FromRank = from[1] - '0',
        ToFile = to[0] - 'a' + 1, ToRank = to[1] - '0',
        IsCapture = capture,
    };

    static readonly List<MoveOption> Opening = new List<MoveOption>
    {
        Move("knight", "g1", "f3"), Move("knight", "g1", "h3"), Move("knight", "b1", "c3"), Move("knight", "b1", "a3"),
        Move("pawn", "e2", "e4"), Move("pawn", "e2", "e3"), Move("pawn", "d2", "d4"), Move("pawn", "c2", "c4"),
    };

    [Test]
    public void TranscriptDecodesUnicodeEscapes()
    {
        // voice-proxy.py (json.dumps) escapes non-ASCII as \uXXXX; "knight’s" came through as "knightu2019s".
        Assert.AreEqual("knight’s to f3", RemoteWhisperVoiceSource.ExtractText("{\"text\": \"knight\\u2019s to f3\"}"));
        Assert.AreEqual("café e4", RemoteWhisperVoiceSource.ExtractText("{\"text\":\"caf\\u00e9 e4\"}"));
    }

    [Test]
    public void TranscriptKeepsPlainEscapes()
    {
        Assert.AreEqual("say \"e4\"", RemoteWhisperVoiceSource.ExtractText("{\"text\":\"say \\\"e4\\\"\"}"));
    }

    [Test]
    public void DecodedApostropheStillMatchesTheKnightMove()
    {
        string text = RemoteWhisperVoiceSource.ExtractText("{\"text\":\"knight\\u2019s to f3\"}");
        Assert.IsTrue(VoiceMoveMatcher.TryMatch(text, Opening, out var best, out _));
        Assert.AreEqual("g1", best.FromSquare);
        Assert.AreEqual("f3", best.ToSquare);
    }

    [TestCase("knight to f3", "g1", "f3")]
    [TestCase("night to eff three", "g1", "f3")]
    [TestCase("e four", "e2", "e4")]
    [TestCase("pawn to d4", "d2", "d4")]
    [TestCase("knight c3", "b1", "c3")]
    public void SpokenMovesMatchTheLegalMove(string spoken, string from, string to)
    {
        Assert.IsTrue(VoiceMoveMatcher.TryMatch(spoken, Opening, out var best, out float confidence), $"no match for '{spoken}' ({confidence:0.00})");
        Assert.AreEqual(from, best.FromSquare, spoken);
        Assert.AreEqual(to, best.ToSquare, spoken);
    }

    [Test]
    public void NoiseDoesNotMatch()
    {
        Assert.IsFalse(VoiceMoveMatcher.TryMatch("thank you for watching", Opening, out _, out _));
        Assert.IsFalse(VoiceMoveMatcher.TryMatch("", Opening, out _, out _));
    }

    [Test]
    public void EngineResultOnlyForTheSamePosition()
    {
        var game = new Game();
        var afterReset = new Game();
        Assert.IsTrue(ChessAIController.ResultStillValid(game, 3, game, 3, true), "same game, same ply, engine to move");
        Assert.IsFalse(ChessAIController.ResultStillValid(game, 3, afterReset, 3, true), "reset swapped the game");
        Assert.IsFalse(ChessAIController.ResultStillValid(game, 3, game, 4, true), "a hand move changed the ply");
        Assert.IsFalse(ChessAIController.ResultStillValid(game, 3, game, 3, false), "not the engine's turn");
        Assert.IsFalse(ChessAIController.ResultStillValid(null, 0, game, 0, true), "no search yet");
    }
}
