using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WizardChess.Voice
{
    // Pure-C#, no UnityEngine dependency -> unit-testable outside Unity.
    public struct MoveOption
    {
        public int FromFile, FromRank, ToFile, ToRank;  // 1..8
        public string PieceType;                        // pawn/knight/bishop/rook/queen/king
        public bool IsCapture;
        public bool IsCastleKingside;
        public bool IsCastleQueenside;

        public string ToSquare => $"{(char)('a' + ToFile - 1)}{ToRank}";
        public string FromSquare => $"{(char)('a' + FromFile - 1)}{FromRank}";

        /// <summary>
        /// Plain language for people who do not read algebraic notation: "Knight to f3"
        /// instead of "Nf3". The square stays, because that is what is written on the board.
        /// </summary>
        public string Describe()
        {
            if (IsCastleKingside) return "Castles kingside";
            if (IsCastleQueenside) return "Castles queenside";

            string piece = string.IsNullOrEmpty(PieceType)
                ? "Piece"
                : char.ToUpper(PieceType[0]) + PieceType.Substring(1);

            return $"{piece} {(IsCapture ? "takes" : "to")} {ToSquare}";
        }

        public string San()
        {
            if (IsCastleKingside) return "O-O";
            if (IsCastleQueenside) return "O-O-O";
            string p = PieceType == "pawn" ? "" : char.ToUpper(PieceType[0]).ToString();
            if (PieceType == "knight") p = "N";
            return $"{p}{(IsCapture ? "x" : "")}{ToSquare}";
        }
    }

    // Destination-anchored matcher: the target square is the most reliable part of a
    // spoken move ("knight to f3", "A2 to f3", "night f3" all contain f3). We score
    // legal moves primarily by whether their destination matches a square heard in the
    // transcript (with the LAST square treated as the intended destination), then use
    // the piece word and string similarity only to disambiguate. This makes matching
    // robust to Whisper garbling the piece word or the origin square.
    public static class VoiceMoveMatcher
    {
        const float DestLastWeight = 0.60f;  // move's dest == last square heard
        const float DestAnyWeight = 0.40f;   // move's dest appears somewhere in transcript
        const float PieceWeight = 0.15f;     // piece word present
        const float LcsWeight = 0.40f;       // string-similarity refinement
        const float CastleWeight = 0.60f;    // castle keyword present

        public static bool TryMatch(string transcript, IReadOnlyList<MoveOption> legal,
                                    out MoveOption best, out float confidence, float threshold = 0.55f)
        {
            best = default; confidence = 0f;
            if (legal == null || legal.Count == 0 || string.IsNullOrWhiteSpace(transcript))
                return false;

            string norm = Normalize(transcript);

            var coords = new List<string>();
            foreach (Match m in Regex.Matches(norm, @"[a-h][1-8]"))
                coords.Add(m.Value);
            string lastCoord = coords.Count > 0 ? coords[coords.Count - 1] : null;
            var coordSet = new HashSet<string>(coords);

            bool mentionsCastle = norm.Contains("cast") || norm.Contains("king side")
                                  || norm.Contains("queen side") || norm.Contains("kingside")
                                  || norm.Contains("queenside");

            float bestScore = -1f;
            MoveOption bestMove = default;

            foreach (var mv in legal)
            {
                float score = 0f;

                if (mv.IsCastleKingside || mv.IsCastleQueenside)
                {
                    if (mentionsCastle) score += CastleWeight;
                    bool side = mv.IsCastleKingside
                        ? (norm.Contains("king") || norm.Contains("short"))
                        : (norm.Contains("queen") || norm.Contains("long"));
                    if (side) score += 0.25f;
                }
                else
                {
                    // Destination anchor — the dominant signal.
                    if (lastCoord != null && mv.ToSquare == lastCoord) score += DestLastWeight;
                    else if (coordSet.Contains(mv.ToSquare)) score += DestAnyWeight;

                    if (mv.PieceType != "pawn" && norm.Contains(mv.PieceType)) score += PieceWeight;
                }

                // String-similarity refinement (disambiguates same-destination moves).
                float lcs = 0f;
                foreach (var form in SpokenForms(mv))
                {
                    float r = Ratio(norm, form);
                    if (r > lcs) lcs = r;
                }
                score += LcsWeight * lcs;

                if (score > bestScore) { bestScore = score; bestMove = mv; }
            }

            best = bestMove;
            confidence = bestScore;
            return bestScore >= threshold;
        }

        static IEnumerable<string> SpokenForms(MoveOption m)
        {
            if (m.IsCastleKingside)
            {
                yield return "castle kingside"; yield return "castle king side";
                yield return "king side castle"; yield return "short castle";
                yield break;
            }
            if (m.IsCastleQueenside)
            {
                yield return "castle queenside"; yield return "castle queen side";
                yield return "long castle";
                yield break;
            }

            string pc = m.PieceType;
            string dest = m.ToSquare;
            string destSpaced = $"{dest[0]} {dest[1]}";
            string take = m.IsCapture ? "takes" : "to";

            yield return $"{pc} {take} {dest}";
            yield return $"{pc} {take} {destSpaced}";
            yield return $"{pc} {dest}";
            yield return $"{pc} {destSpaced}";
            yield return $"{m.FromSquare} to {dest}";
            yield return $"{m.FromSquare} {dest}";
        }

        static float Ratio(string a, string b)
        {
            if (a.Length == 0 && b.Length == 0) return 1f;
            if (a.Length == 0 || b.Length == 0) return 0f;
            int lcs = Lcs(a, b);
            return 2f * lcs / (a.Length + b.Length);
        }

        static int Lcs(string a, string b)
        {
            int[] prev = new int[b.Length + 1];
            int[] cur = new int[b.Length + 1];
            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                    cur[j] = a[i - 1] == b[j - 1] ? prev[j - 1] + 1 : Math.Max(prev[j], cur[j - 1]);
                (prev, cur) = (cur, prev);
            }
            return prev[b.Length];
        }

        static string Normalize(string input)
        {
            string s = input.ToLowerInvariant().Trim();
            s = s.Replace("-", " ").Replace(",", " ").Replace(".", " ").Replace("_", " ");

            s = Word(s, "two", "2"); s = Word(s, "three", "3");
            s = Word(s, "four", "4"); s = Word(s, "for", "4"); s = Word(s, "five", "5");
            s = Word(s, "six", "6"); s = Word(s, "seven", "7");
            s = Word(s, "eight", "8"); s = Word(s, "ate", "8"); s = Word(s, "one", "1");

            s = Regex.Replace(s, @"\b(a|ay|eh)\s*([1-8])", "a$2");
            s = Regex.Replace(s, @"\b(b|bee|be)\s*([1-8])", "b$2");
            s = Regex.Replace(s, @"\b(c|see|sea|cee)\s*([1-8])", "c$2");
            s = Regex.Replace(s, @"\b(d|dee)\s*([1-8])", "d$2");
            s = Regex.Replace(s, @"\b(e|ee)\s*([1-8])", "e$2");
            s = Regex.Replace(s, @"\b(f|ef|eff)\s*([1-8])", "f$2");
            s = Regex.Replace(s, @"\b(g|gee|ghee)\s*([1-8])", "g$2");
            s = Regex.Replace(s, @"\b(h|aitch|age)\s*([1-8])", "h$2");

            s = Regex.Replace(s, @"\b(night|nite|knights|horse)\b", "knight");
            s = Regex.Replace(s, @"\b(bishops)\b", "bishop");
            s = Regex.Replace(s, @"\b(rook|rooks|castle rook|rock)\b", "rook");
            s = Regex.Replace(s, @"\b(queens|green)\b", "queen");
            s = Regex.Replace(s, @"\btext\b", "takes");

            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }

        static string Word(string input, string word, string repl) =>
            Regex.Replace(input, $@"\b{word}\b", repl);
    }
}
