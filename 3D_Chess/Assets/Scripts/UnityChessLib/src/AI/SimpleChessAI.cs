using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace UnityChess.AI {
	/// <summary>
	/// A small negamax engine built on top of UnityChessLib's move generator.
	/// Pure C# (this assembly has noEngineReferences), so it can run on a background thread.
	/// </summary>
	public static class SimpleChessAI {
		public const int DefaultMaxDepth = 4;

		// Desktop reference for a midgame position: depth 3 ~1.3s, depth 4 ~10s. A Quest CPU
		// is several times slower, so on device this budget usually buys depth 3. Iterative
		// deepening means running out of time just returns the last fully searched depth.
		public const int DefaultTimeBudgetMs = 2500;

		private const int MateScore = 1000000;
		private const int Infinity = MateScore * 2;
		private const int MaxQuiescenceDepth = 3;

		private static readonly Random random = new Random();

		/// <summary>Searches the position and returns the move to play, or null if there is none.</summary>
		/// <remarks>
		/// The returned Movement belongs to the board that was passed in, not to the live Game.
		/// Only its Start/End squares are meaningful to the caller.
		/// </remarks>
		public static Movement FindBestMove(
			Board board,
			GameConditions conditions,
			int maxDepth = DefaultMaxDepth,
			int timeBudgetMs = DefaultTimeBudgetMs
		) {
			List<Movement> rootMoves = GenerateMoves(board, conditions);
			if (rootMoves.Count == 0) {
				return null;
			}

			// Shuffle before ordering so that moves the search rates identically are not
			// always tried in board order; that is what keeps the engine from replaying the
			// exact same game every time. Ties cannot be broken after the search, because
			// fail-hard alpha-beta returns the bound `alpha` for every refuted move.
			Shuffle(rootMoves);
			OrderMoves(board, rootMoves);

			Stopwatch clock = Stopwatch.StartNew();
			Movement bestMove = rootMoves[0];

			// Iterative deepening: every completed depth replaces the previous answer, so
			// running out of time just means we keep the best move from the last full pass.
			for (int depth = 1; depth <= maxDepth; depth++) {
				int alpha = -Infinity;
				Movement bestThisDepth = null;
				bool aborted = false;

				foreach (Movement move in rootMoves) {
					MakeMove(board, conditions, move, out Board child, out GameConditions childConditions);
					int score = -Negamax(child, childConditions, depth - 1, -Infinity, -alpha, 1, clock, timeBudgetMs);

					if (clock.ElapsedMilliseconds > timeBudgetMs) {
						aborted = true;
						break;
					}

					if (score > alpha) {
						alpha = score;
						bestThisDepth = move;
					}
				}

				if (aborted) {
					break;
				}

				if (bestThisDepth != null) {
					bestMove = bestThisDepth;

					// Search the current best first next iteration; that is what makes
					// alpha-beta actually cut anything.
					rootMoves.Remove(bestMove);
					rootMoves.Insert(0, bestMove);
				}
			}

			return bestMove;
		}

		private static int Negamax(
			Board board,
			GameConditions conditions,
			int depth,
			int alpha,
			int beta,
			int ply,
			Stopwatch clock,
			int timeBudgetMs
		) {
			List<Movement> moves = GenerateMoves(board, conditions);

			if (moves.Count == 0) {
				// Mate scores shrink with distance, so a mate in 1 beats a mate in 3.
				return Rules.IsPlayerInCheck(board, conditions.SideToMove)
					? -(MateScore - ply)
					: 0;
			}

			if (depth <= 0) {
				return Quiescence(board, conditions, moves, alpha, beta, ply, MaxQuiescenceDepth);
			}

			if (clock.ElapsedMilliseconds > timeBudgetMs) {
				return Evaluate(board, conditions.SideToMove);
			}

			OrderMoves(board, moves);

			foreach (Movement move in moves) {
				MakeMove(board, conditions, move, out Board child, out GameConditions childConditions);
				int score = -Negamax(child, childConditions, depth - 1, -beta, -alpha, ply + 1, clock, timeBudgetMs);

				if (score >= beta) {
					return beta;
				}

				if (score > alpha) {
					alpha = score;
				}
			}

			return alpha;
		}

		/// <summary>
		/// Keeps searching captures past the nominal depth. Without this the engine happily
		/// trades a queen for a pawn because the recapture sits one ply beyond the horizon.
		/// </summary>
		private static int Quiescence(
			Board board,
			GameConditions conditions,
			List<Movement> moves,
			int alpha,
			int beta,
			int ply,
			int remainingDepth
		) {
			int standPat = Evaluate(board, conditions.SideToMove);

			if (remainingDepth <= 0) {
				return standPat;
			}

			if (standPat >= beta) {
				return beta;
			}

			if (standPat > alpha) {
				alpha = standPat;
			}

			List<Movement> captures = new List<Movement>();
			foreach (Movement move in moves) {
				if (board[move.End] != null || move is EnPassantMove || move is PromotionMove) {
					captures.Add(move);
				}
			}

			if (captures.Count == 0) {
				return alpha;
			}

			OrderMoves(board, captures);

			foreach (Movement move in captures) {
				MakeMove(board, conditions, move, out Board child, out GameConditions childConditions);
				List<Movement> replies = GenerateMoves(child, childConditions);

				int score;
				if (replies.Count == 0) {
					score = Rules.IsPlayerInCheck(child, childConditions.SideToMove)
						? MateScore - (ply + 1)
						: 0;
				} else {
					score = -Quiescence(child, childConditions, replies, -beta, -alpha, ply + 1, remainingDepth - 1);
				}

				if (score >= beta) {
					return beta;
				}

				if (score > alpha) {
					alpha = score;
				}
			}

			return alpha;
		}

		private static List<Movement> GenerateMoves(Board board, GameConditions conditions) {
			List<Movement> result = new List<Movement>();

			for (int file = 1; file <= 8; file++) {
				for (int rank = 1; rank <= 8; rank++) {
					if (board[file, rank] is not { } piece || piece.Owner != conditions.SideToMove) {
						continue;
					}

					Dictionary<(Square, Square), Movement> moves
						= piece.CalculateLegalMoves(board, conditions, new Square(file, rank));

					if (moves != null) {
						result.AddRange(moves.Values);
					}
				}
			}

			return result;
		}

		private static void MakeMove(
			Board board,
			GameConditions conditions,
			Movement move,
			out Board child,
			out GameConditions childConditions
		) {
			// The engine always promotes to a queen; PromotionMove throws when executed unset.
			if (move is PromotionMove promotion && promotion.PromotionPiece == null) {
				promotion.SetPromotionPiece(new Queen(conditions.SideToMove));
			}

			Piece movingPiece = board[move.Start];
			bool capturedPiece = board[move.End] != null || move is EnPassantMove;

			child = new Board(board);
			child.MovePiece(move);

			bool causedCheck = Rules.IsPlayerInCheck(child, conditions.SideToMove.Complement());
			childConditions = conditions.CalculateEndingConditions(
				child,
				new HalfMove(movingPiece, move, capturedPiece, causedCheck)
			);
		}

		private static void Shuffle(List<Movement> moves) {
			for (int i = moves.Count - 1; i > 0; i--) {
				int j = random.Next(i + 1);
				(moves[i], moves[j]) = (moves[j], moves[i]);
			}
		}

		/// <summary>Most valuable victim first, cheapest attacker first. Cheap, and it does most of the work.</summary>
		private static void OrderMoves(Board board, List<Movement> moves) {
			moves.Sort((left, right) => MoveScore(board, right).CompareTo(MoveScore(board, left)));
		}

		private static int MoveScore(Board board, Movement move) {
			int score = 0;

			if (board[move.End] is { } victim) {
				score += 10 * PieceValue(victim) - PieceValue(board[move.Start]);
			}

			if (move is PromotionMove) score += 800;
			if (move is EnPassantMove) score += 900;

			return score;
		}

		/// <summary>Material plus piece-square bonuses, from the perspective of the side to move.</summary>
		private static int Evaluate(Board board, Side sideToMove) {
			int score = 0;

			for (int file = 1; file <= 8; file++) {
				for (int rank = 1; rank <= 8; rank++) {
					if (board[file, rank] is not { } piece) {
						continue;
					}

					int value = PieceValue(piece) + PositionBonus(piece, file, rank);
					score += piece.Owner == sideToMove ? value : -value;
				}
			}

			return score;
		}

		private static int PieceValue(Piece piece) => piece switch {
			Pawn => 100,
			Knight => 320,
			Bishop => 330,
			Rook => 500,
			Queen => 900,
			_ => 0 // The king can never be captured, so its value would only cancel out.
		};

		private static int PositionBonus(Piece piece, int file, int rank) {
			int[] table = piece switch {
				Pawn => PawnTable,
				Knight => CenterTable,
				Bishop => CenterTable,
				King => KingTable,
				_ => null // Rooks and queens want open lines, which a static table cannot express.
			};

			if (table == null) {
				return 0;
			}

			// Tables are written from White's point of view; mirror the rank for Black.
			int tableRank = piece.Owner == Side.White ? rank : 9 - rank;
			return table[(8 - tableRank) * 8 + (file - 1)];
		}

		// All tables read top-to-bottom as rank 8 down to rank 1, files a to h.
		private static readonly int[] PawnTable = {
			  0,   0,   0,   0,   0,   0,   0,   0,
			 50,  50,  50,  50,  50,  50,  50,  50,
			 10,  10,  20,  30,  30,  20,  10,  10,
			  5,   5,  10,  25,  25,  10,   5,   5,
			  0,   0,   0,  20,  20,   0,   0,   0,
			  5,  -5, -10,   0,   0, -10,  -5,   5,
			  5,  10,  10, -20, -20,  10,  10,   5,
			  0,   0,   0,   0,   0,   0,   0,   0
		};

		private static readonly int[] CenterTable = {
			-50, -40, -30, -30, -30, -30, -40, -50,
			-40, -20,   0,   0,   0,   0, -20, -40,
			-30,   0,  10,  15,  15,  10,   0, -30,
			-30,   5,  15,  20,  20,  15,   5, -30,
			-30,   0,  15,  20,  20,  15,   0, -30,
			-30,   5,  10,  15,  15,  10,   5, -30,
			-40, -20,   0,   5,   5,   0, -20, -40,
			-50, -40, -30, -30, -30, -30, -40, -50
		};

		private static readonly int[] KingTable = {
			-30, -40, -40, -50, -50, -40, -40, -30,
			-30, -40, -40, -50, -50, -40, -40, -30,
			-30, -40, -40, -50, -50, -40, -40, -30,
			-30, -40, -40, -50, -50, -40, -40, -30,
			-20, -30, -30, -40, -40, -30, -30, -20,
			-10, -20, -20, -20, -20, -20, -20, -10,
			 20,  20,   0,   0,   0,   0,  20,  20,
			 20,  30,  10,   0,   0,  10,  30,  20
		};
	}
}
