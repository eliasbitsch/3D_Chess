using System.Collections.Generic;
using UnityChess;
using WizardChess.Voice;

// Adapter: turns the current position's legal moves (UnityChessLib) into the
// plain MoveOption list the (Unity-independent) VoiceMoveMatcher consumes.
public static class LegalMoveCollector
{
    public static List<MoveOption> Collect(Game game)
    {
        var list = new List<MoveOption>();
        if (game == null) return list;

        if (!game.BoardTimeline.TryGetCurrent(out Board board)) return list;
        if (!game.LegalMovesTimeline.TryGetCurrent(
                out Dictionary<Piece, Dictionary<(Square, Square), Movement>> legalByPiece)
            || legalByPiece == null) return list;

        game.ConditionsTimeline.TryGetCurrent(out GameConditions conditions);
        Side sideToMove = conditions.SideToMove;

        foreach (KeyValuePair<Piece, Dictionary<(Square, Square), Movement>> pieceEntry in legalByPiece)
        {
            Piece piece = pieceEntry.Key;
            if (piece.Owner != sideToMove) continue;

            string pieceType = piece.GetType().Name.ToLowerInvariant(); // pawn/knight/bishop/rook/queen/king

            foreach (Movement mv in pieceEntry.Value.Values)
            {
                Square from = mv.Start;
                Square to = mv.End;

                var opt = new MoveOption
                {
                    PieceType = pieceType,
                    FromFile = from.File, FromRank = from.Rank,
                    ToFile = to.File, ToRank = to.Rank,
                };

                if (mv is CastlingMove)
                {
                    // King lands on g-file (kingside) or c-file (queenside).
                    if (to.File == 7) opt.IsCastleKingside = true;
                    else if (to.File == 3) opt.IsCastleQueenside = true;
                }
                else
                {
                    bool capture = board[to] != null && board[to].Owner != piece.Owner;
                    if (mv is EnPassantMove) capture = true;
                    opt.IsCapture = capture;
                }

                list.Add(opt);
            }
        }

        return list;
    }
}
