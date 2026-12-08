using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HoldemPreflopCalc
{
    public enum HandCategory
    {
        HighCard = 0,
        OnePair = 1,
        TwoPair = 2,
        ThreeOfAKind = 3,
        Straight = 4,
        Flush = 5,
        FullHouse = 6,
        FourOfAKind = 7,
        StraightFlush = 8
    }

    public struct CardCombo
    {
        public int Card1;
        public int Card2;

        public CardCombo(int c1, int c2)
        {
            if (c1 > c2)
            {
                Card1 = c1;
                Card2 = c2;
            }
            else
            {
                Card1 = c2;
                Card2 = c1;
            }
        }
    }

    public class ParsedHand
    {
        public string RawInput;
        public string DisplayName;
        public string Description;
        public bool IsExactCards;
        public List<CardCombo> Combos;
    }

    public class EquityResult
    {
        public ParsedHand Hand1;
        public ParsedHand Hand2;

        public long TotalBoards;
        public long Win1;
        public long Win2;
        public long Ties;

        public double Win1Pct;
        public double Win2Pct;
        public double TiePct;

        public double Equity1Pct;
        public double Equity2Pct;

        public int ValidComboPairs;
        public int CanonicalGroups;
        public long ElapsedMs;

        // Winning hand category breakdown (counts across evaluated weighted boards)
        public long[] Win1ByCategory;
        public long[] Win2ByCategory;
        public long[] TieByCategory;
    }

    public static class PokerEngine
    {
        // Ranks: 0='2', 1='3', ..., 8='T', 9='J', 10='Q', 11='K', 12='A'
        // Suits: 0=Spade(s), 1=Heart(h), 2=Diamond(d), 3=Club(c)
        // Card = (rank << 2) | suit  (0..51)

        public static readonly char[] RankChars = { '2', '3', '4', '5', '6', '7', '8', '9', 'T', 'J', 'Q', 'K', 'A' };
        public static readonly string[] RankLabels = { "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A" };
        public static readonly char[] SuitChars = { 's', 'h', 'd', 'c' };
        public static readonly string[] SuitSymbols = { "\u2660", "\u2665", "\u2666", "\u2663" }; // ♠ ♥ ♦ ♣
        public static readonly string[] CategoryNames =
        {
            "高牌", "一对", "两对", "三条", "顺子", "同花", "葫芦", "四条", "同花顺"
        };

        private static readonly int[] FlushTable = new int[8192];
        private static readonly int[] StraightTable = new int[8192];
        private static readonly int[] Top5Table = new int[8192];
        private static readonly int[] Top3Table = new int[8192];
        private static readonly int[] Top2Table = new int[8192];
        private static readonly int[] TopBitTable = new int[8192];

        private static readonly int[] CardRankBit = new int[52];
        private static readonly ulong[] CardSuitMask = new ulong[52];
        private static readonly int[] CardSuitCountInc = new int[52];

        static PokerEngine()
        {
            InitTables();
        }

        private static void InitTables()
        {
            // Straight bitmasks from highest (A-K-Q-J-T) to lowest (5-4-3-2-A)
            int[] straightMasks =
            {
                0x1F00, // A K Q J T (high = 12)
                0x0F80, // K Q J T 9 (high = 11)
                0x07C0, // Q J T 9 8 (high = 10)
                0x03E0, // J T 9 8 7 (high = 9)
                0x01F0, // T 9 8 7 6 (high = 8)
                0x00F8, // 9 8 7 6 5 (high = 7)
                0x007C, // 8 7 6 5 4 (high = 6)
                0x003E, // 7 6 5 4 3 (high = 5)
                0x001F, // 6 5 4 3 2 (high = 4)
                0x100F  // 5 4 3 2 A (high = 3)
            };
            int[] straightHigh = { 12, 11, 10, 9, 8, 7, 6, 5, 4, 3 };

            for (int m = 0; m < 8192; m++)
            {
                int topBit = -1;
                int top2 = 0, top3 = 0, top5 = 0;
                int cnt = 0;

                for (int b = 12; b >= 0; b--)
                {
                    if ((m & (1 << b)) != 0)
                    {
                        if (topBit == -1) topBit = b;
                        cnt++;
                        if (cnt <= 2) top2 |= (1 << b);
                        if (cnt <= 3) top3 |= (1 << b);
                        if (cnt <= 5) top5 |= (1 << b);
                    }
                }

                TopBitTable[m] = topBit;
                Top2Table[m] = top2;
                Top3Table[m] = top3;
                Top5Table[m] = top5;

                int stVal = 0;
                for (int s = 0; s < straightMasks.Length; s++)
                {
                    if ((m & straightMasks[s]) == straightMasks[s])
                    {
                        stVal = (4 << 20) | straightHigh[s];
                        break;
                    }
                }
                StraightTable[m] = stVal;

                if (cnt >= 5)
                {
                    if (stVal != 0)
                    {
                        // Straight Flush (category 8)
                        FlushTable[m] = (8 << 20) | (stVal & 0xFFFFF);
                    }
                    else
                    {
                        // Normal Flush (category 5)
                        FlushTable[m] = (5 << 20) | top5;
                    }
                }
            }

            for (int c = 0; c < 52; c++)
            {
                int r = c >> 2;
                int s = c & 3;
                CardRankBit[c] = 1 << r;
                CardSuitMask[c] = ((ulong)(1 << r)) << (s << 4);
                CardSuitCountInc[c] = 1 << (s << 2);
            }
        }

        public static int MakeCard(int rank, int suit)
        {
            return (rank << 2) | suit;
        }

        public static int CardRank(int card)
        {
            return card >> 2;
        }

        public static int CardSuit(int card)
        {
            return card & 3;
        }

        public static string FormatCard(int card)
        {
            return RankChars[card >> 2].ToString() + SuitSymbols[card & 3];
        }

        public static string FormatCardAscii(int card)
        {
            return RankChars[card >> 2].ToString() + SuitChars[card & 3];
        }

        private static int ParseRankChar(char ch)
        {
            switch (char.ToUpperInvariant(ch))
            {
                case '2': return 0;
                case '3': return 1;
                case '4': return 2;
                case '5': return 3;
                case '6': return 4;
                case '7': return 5;
                case '8': return 6;
                case '9': return 7;
                case 'T': return 8;
                case 'J': return 9;
                case 'Q': return 10;
                case 'K': return 11;
                case 'A': return 12;
                default: return -1;
            }
        }

        private static int ParseSuitChar(char ch)
        {
            switch (char.ToLowerInvariant(ch))
            {
                case 's':
                case '\u2660': // ♠
                    return 0;
                case 'h':
                case '\u2665': // ♥
                    return 1;
                case 'd':
                case '\u2666': // ♦
                    return 2;
                case 'c':
                case '\u2663': // ♣
                    return 3;
                default:
                    return -1;
            }
        }

        /// <summary>
        /// Parses user hand input:
        /// - Exact 2 cards: "AsAh", "Kh Qd", "10s9s", "A♠K♥", "黑桃A红桃K"
        /// - Generic shorthand: "AA", "AKs", "AKo", "AK", "1010", "J10s"
        /// </summary>
        public static ParsedHand ParseHand(string rawInput, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(rawInput))
            {
                error = "请输入手牌，例如 AsKh、AKs、QQ 或点击下方牌面选牌";
                return null;
            }

            string s = rawInput.Trim();
            // Normalize Chinese suit names and "10" -> "T"
            s = s.Replace("黑桃", "s")
                 .Replace("红桃", "h")
                 .Replace("红心", "h")
                 .Replace("方片", "d")
                 .Replace("方块", "d")
                 .Replace("梅花", "c")
                 .Replace("草花", "c")
                 .Replace("10", "T")
                 .Replace(" ", "")
                 .Replace(",", "")
                 .Replace("-", "")
                 .Replace("/", "");

            if (s.Length == 0)
            {
                error = "手牌格式无效";
                return null;
            }

            // Case 1: 4 chars -> exact 2 cards (rank+suit rank+suit OR suit+rank suit+rank)
            if (s.Length == 4)
            {
                int r1 = ParseRankChar(s[0]);
                int s1 = ParseSuitChar(s[1]);
                int r2 = ParseRankChar(s[2]);
                int s2 = ParseSuitChar(s[3]);

                // Also allow suit-first format like "sA hK" or "♠A ♥K"
                if (r1 < 0 || s1 < 0 || r2 < 0 || s2 < 0)
                {
                    int altS1 = ParseSuitChar(s[0]);
                    int altR1 = ParseRankChar(s[1]);
                    int altS2 = ParseSuitChar(s[2]);
                    int altR2 = ParseRankChar(s[3]);
                    if (altR1 >= 0 && altS1 >= 0 && altR2 >= 0 && altS2 >= 0)
                    {
                        r1 = altR1; s1 = altS1; r2 = altR2; s2 = altS2;
                    }
                }

                if (r1 >= 0 && s1 >= 0 && r2 >= 0 && s2 >= 0)
                {
                    int c1 = MakeCard(r1, s1);
                    int c2 = MakeCard(r2, s2);
                    if (c1 == c2)
                    {
                        error = string.Format("同一副手牌不能包含重复的牌 ({0})", FormatCard(c1));
                        return null;
                    }

                    var combo = new CardCombo(c1, c2);
                    return new ParsedHand
                    {
                        RawInput = rawInput,
                        DisplayName = FormatCard(combo.Card1) + " " + FormatCard(combo.Card2),
                        Description = "指定花色 (1种组合)",
                        IsExactCards = true,
                        Combos = new List<CardCombo> { combo }
                    };
                }
            }

            // Case 2: 2 chars -> Pair (e.g., "AA", "TT") or Unspecified non-pair (e.g., "AK")
            if (s.Length == 2)
            {
                int r1 = ParseRankChar(s[0]);
                int r2 = ParseRankChar(s[1]);
                if (r1 >= 0 && r2 >= 0)
                {
                    int hi = Math.Max(r1, r2);
                    int lo = Math.Min(r1, r2);
                    var combos = new List<CardCombo>();

                    if (hi == lo)
                    {
                        for (int su1 = 0; su1 < 4; su1++)
                            for (int su2 = su1 + 1; su2 < 4; su2++)
                                combos.Add(new CardCombo(MakeCard(hi, su1), MakeCard(lo, su2)));

                        string name = RankChars[hi].ToString() + RankChars[lo].ToString();
                        return new ParsedHand
                        {
                            RawInput = rawInput,
                            DisplayName = name,
                            Description = "口袋对子 (6种组合)",
                            IsExactCards = false,
                            Combos = combos
                        };
                    }
                    else
                    {
                        for (int su1 = 0; su1 < 4; su1++)
                            for (int su2 = 0; su2 < 4; su2++)
                                combos.Add(new CardCombo(MakeCard(hi, su1), MakeCard(lo, su2)));

                        string name = RankChars[hi].ToString() + RankChars[lo].ToString();
                        return new ParsedHand
                        {
                            RawInput = rawInput,
                            DisplayName = name,
                            Description = "同花+杂色全部 (16种组合)",
                            IsExactCards = false,
                            Combos = combos
                        };
                    }
                }
            }

            // Case 3: 3 chars -> Suited or Offsuit (e.g. "AKs", "AKo")
            if (s.Length == 3)
            {
                int r1 = ParseRankChar(s[0]);
                int r2 = ParseRankChar(s[1]);
                char suf = char.ToLowerInvariant(s[2]);

                if (r1 >= 0 && r2 >= 0 && (suf == 's' || suf == 'o'))
                {
                    if (r1 == r2)
                    {
                        error = string.Format("对子 {0}{1} 不分同花/非同花，直接输入 {0}{1} 即可", RankChars[r1], RankChars[r2]);
                        return null;
                    }

                    int hi = Math.Max(r1, r2);
                    int lo = Math.Min(r1, r2);
                    var combos = new List<CardCombo>();

                    if (suf == 's')
                    {
                        for (int su = 0; su < 4; su++)
                            combos.Add(new CardCombo(MakeCard(hi, su), MakeCard(lo, su)));

                        string name = RankChars[hi].ToString() + RankChars[lo].ToString() + "s";
                        return new ParsedHand
                        {
                            RawInput = rawInput,
                            DisplayName = name,
                            Description = "同花 (4种组合)",
                            IsExactCards = false,
                            Combos = combos
                        };
                    }
                    else
                    {
                        for (int su1 = 0; su1 < 4; su1++)
                            for (int su2 = 0; su2 < 4; su2++)
                                if (su1 != su2)
                                    combos.Add(new CardCombo(MakeCard(hi, su1), MakeCard(lo, su2)));

                        string name = RankChars[hi].ToString() + RankChars[lo].ToString() + "o";
                        return new ParsedHand
                        {
                            RawInput = rawInput,
                            DisplayName = name,
                            Description = "杂色/非同花 (12种组合)",
                            IsExactCards = false,
                            Combos = combos
                        };
                    }
                }
            }

            error = string.Format("无法识别手牌 \"{0}\"。支持格式：AsKh、10s9s、A♠K♥、AA、AKs、AKo", rawInput);
            return null;
        }

        /// <summary>
        /// Canonicalize a 4-card preflop matchup by suit isomorphism.
        /// Any permutation of the 4 suits preserves exact Hold'em equity.
        /// </summary>
        private static long CanonicalKey(int a1, int a2, int b1, int b2)
        {
            // Map each encountered suit to 0, 1, 2, 3 in order of first appearance
            int[] map = { -1, -1, -1, -1 };
            int nextSuit = 0;

            int[] cards = { a1, a2, b1, b2 };
            int[] norm = new int[4];

            for (int i = 0; i < 4; i++)
            {
                int r = cards[i] >> 2;
                int su = cards[i] & 3;
                if (map[su] == -1) map[su] = nextSuit++;
                norm[i] = (r << 2) | map[su];
            }

            // Normalize ordering inside hand 1 and hand 2 for pairs
            if ((norm[0] >> 2) == (norm[1] >> 2) && norm[0] < norm[1])
            {
                int tmp = norm[0]; norm[0] = norm[1]; norm[1] = tmp;
            }
            if ((norm[2] >> 2) == (norm[3] >> 2) && norm[2] < norm[3])
            {
                int tmp = norm[2]; norm[2] = norm[3]; norm[3] = tmp;
            }

            return (((long)(uint)norm[0]) << 18) | (((long)(uint)norm[1]) << 12) | (((long)(uint)norm[2]) << 6) | (long)(uint)norm[3];
        }

        /// <summary>
        /// Evaluate 7 cards directly (public helper for unit testing).
        /// </summary>
        public static int Evaluate7(int c0, int c1, int c2, int c3, int c4, int c5, int c6)
        {
            int[] cs = { c0, c1, c2, c3, c4, c5, c6 };
            ulong suitMasks = 0;
            int suitCounts = 0;
            int m1 = 0, m2 = 0, m3 = 0, m4 = 0;

            for (int i = 0; i < 7; i++)
            {
                int c = cs[i];
                suitMasks |= CardSuitMask[c];
                suitCounts += CardSuitCountInc[c];
                int bit = CardRankBit[c];
                m4 |= m3 & bit;
                m3 |= m2 & bit;
                m2 |= m1 & bit;
                m1 |= bit;
            }

            return EvaluateState(suitMasks, suitCounts, m1, m2, m3, m4);
        }

        private static int EvaluateState(ulong suitMasks, int suitCounts, int m1, int m2, int m3, int m4)
        {
            int flushFlag = (suitCounts + 0x3333) & 0x8888;
            if (flushFlag != 0)
            {
                int sMask;
                if (flushFlag == 0x0008) sMask = (int)(suitMasks & 0x1FFFUL);
                else if (flushFlag == 0x0080) sMask = (int)((suitMasks >> 16) & 0x1FFFUL);
                else if (flushFlag == 0x0800) sMask = (int)((suitMasks >> 32) & 0x1FFFUL);
                else sMask = (int)((suitMasks >> 48) & 0x1FFFUL);

                return FlushTable[sMask];
            }

            if (m4 != 0)
            {
                int q = TopBitTable[m4];
                int k = TopBitTable[m1 ^ m4];
                return (7 << 20) | (q << 4) | k;
            }

            if (m3 != 0)
            {
                int t = TopBitTable[m3];
                int pairMask = m2 ^ (1 << t);
                if (pairMask != 0)
                {
                    int p = TopBitTable[pairMask];
                    return (6 << 20) | (t << 4) | p;
                }
            }

            int st = StraightTable[m1];
            if (st != 0) return st;

            if (m3 != 0)
            {
                int t = TopBitTable[m3];
                int kickers = Top2Table[m1 ^ m3];
                return (3 << 20) | (t << 13) | kickers;
            }

            if (m2 != 0)
            {
                if ((m2 & (m2 - 1)) != 0)
                {
                    int pairs = Top2Table[m2];
                    int kicker = TopBitTable[m1 ^ pairs];
                    return (2 << 20) | (pairs << 4) | kicker;
                }
                else
                {
                    int p = TopBitTable[m2];
                    int kickers = Top3Table[m1 ^ m2];
                    return (1 << 20) | (p << 13) | kickers;
                }
            }

            return Top5Table[m1];
        }

        private class CanonicalMatchup
        {
            public int A1, A2, B1, B2;
            public int Weight;
        }

        private class ThreadAcc
        {
            public long Win1;
            public long Win2;
            public long Ties;
            public readonly long[] Win1Cat = new long[9];
            public readonly long[] Win2Cat = new long[9];
            public readonly long[] TieCat = new long[9];
        }

        /// <summary>
        /// Computes 100% exact pre-flop all-in equity across all C(48, 5) = 1,712,304 boards
        /// (weighted over all valid non-overlapping suit combinations when shorthand hands are used).
        /// </summary>
        public static EquityResult CalculatePreflopExact(ParsedHand hand1, ParsedHand hand2, out string error)
        {
            error = null;
            var sw = Stopwatch.StartNew();

            var groups = new Dictionary<long, CanonicalMatchup>();
            int validPairs = 0;

            for (int i = 0; i < hand1.Combos.Count; i++)
            {
                CardCombo c1 = hand1.Combos[i];
                for (int j = 0; j < hand2.Combos.Count; j++)
                {
                    CardCombo c2 = hand2.Combos[j];
                    if (c1.Card1 == c2.Card1 || c1.Card1 == c2.Card2 ||
                        c1.Card2 == c2.Card1 || c1.Card2 == c2.Card2)
                    {
                        continue;
                    }

                    validPairs++;
                    long key = CanonicalKey(c1.Card1, c1.Card2, c2.Card1, c2.Card2);
                    CanonicalMatchup grp;
                    if (!groups.TryGetValue(key, out grp))
                    {
                        grp = new CanonicalMatchup
                        {
                            A1 = c1.Card1,
                            A2 = c1.Card2,
                            B1 = c2.Card1,
                            B2 = c2.Card2,
                            Weight = 1
                        };
                        groups[key] = grp;
                    }
                    else
                    {
                        grp.Weight++;
                    }
                }
            }

            if (validPairs == 0)
            {
                error = "两副手牌存在冲突（使用了相同的牌），无法组成有效对局";
                return null;
            }

            long totalWin1 = 0;
            long totalWin2 = 0;
            long totalTies = 0;
            long[] totalWin1Cat = new long[9];
            long[] totalWin2Cat = new long[9];
            long[] totalTieCat = new long[9];

            foreach (var grp in groups.Values)
            {
                long w1, w2, ti;
                long[] w1c, w2c, tic;
                EvaluateExact4CardMatchup(grp.A1, grp.A2, grp.B1, grp.B2,
                    out w1, out w2, out ti, out w1c, out w2c, out tic);

                long wt = grp.Weight;
                totalWin1 += w1 * wt;
                totalWin2 += w2 * wt;
                totalTies += ti * wt;
                for (int k = 0; k < 9; k++)
                {
                    totalWin1Cat[k] += w1c[k] * wt;
                    totalWin2Cat[k] += w2c[k] * wt;
                    totalTieCat[k] += tic[k] * wt;
                }
            }

            sw.Stop();
            long totalBoards = totalWin1 + totalWin2 + totalTies;
            double win1Pct = (double)totalWin1 * 100.0 / totalBoards;
            double win2Pct = (double)totalWin2 * 100.0 / totalBoards;
            double tiePct = (double)totalTies * 100.0 / totalBoards;
            double eq1Pct = (totalWin1 + totalTies * 0.5) * 100.0 / totalBoards;
            double eq2Pct = (totalWin2 + totalTies * 0.5) * 100.0 / totalBoards;

            return new EquityResult
            {
                Hand1 = hand1,
                Hand2 = hand2,
                TotalBoards = totalBoards,
                Win1 = totalWin1,
                Win2 = totalWin2,
                Ties = totalTies,
                Win1Pct = win1Pct,
                Win2Pct = win2Pct,
                TiePct = tiePct,
                Equity1Pct = eq1Pct,
                Equity2Pct = eq2Pct,
                ValidComboPairs = validPairs,
                CanonicalGroups = groups.Count,
                ElapsedMs = sw.ElapsedMilliseconds,
                Win1ByCategory = totalWin1Cat,
                Win2ByCategory = totalWin2Cat,
                TieByCategory = totalTieCat
            };
        }

        private static void EvaluateExact4CardMatchup(
            int a1, int a2, int b1, int b2,
            out long win1, out long win2, out long ties,
            out long[] win1Cat, out long[] win2Cat, out long[] tieCat)
        {
            // Build remaining 48-card deck with pre-fetched bitmasks
            int[] deckRankBit = new int[48];
            ulong[] deckSuitMask = new ulong[48];
            int[] deckSuitInc = new int[48];

            int idx = 0;
            for (int c = 0; c < 52; c++)
            {
                if (c == a1 || c == a2 || c == b1 || c == b2) continue;
                deckRankBit[idx] = CardRankBit[c];
                deckSuitMask[idx] = CardSuitMask[c];
                deckSuitInc[idx] = CardSuitCountInc[c];
                idx++;
            }

            // Precompute player hole card constants
            int aBit1 = CardRankBit[a1], aBit2 = CardRankBit[a2];
            ulong aSuitMask = CardSuitMask[a1] | CardSuitMask[a2];
            int aSuitInc = CardSuitCountInc[a1] + CardSuitCountInc[a2];

            int bBit1 = CardRankBit[b1], bBit2 = CardRankBit[b2];
            ulong bSuitMask = CardSuitMask[b1] | CardSuitMask[b2];
            int bSuitInc = CardSuitCountInc[b1] + CardSuitCountInc[b2];

            // Local table references for faster JIT access
            int[] flushTable = FlushTable;
            int[] straightTable = StraightTable;
            int[] top5Table = Top5Table;
            int[] top3Table = Top3Table;
            int[] top2Table = Top2Table;
            int[] topBitTable = TopBitTable;

            long gWin1 = 0, gWin2 = 0, gTies = 0;
            long[] gWin1Cat = new long[9];
            long[] gWin2Cat = new long[9];
            long[] gTieCat = new long[9];
            object mergeLock = new object();

            // Enumerate all C(48, 5) = 1,712,304 5-card boards in parallel
            Parallel.For(0, 44,
                () => new ThreadAcc(),
                (i0, loopState, acc) =>
                {
                    int r0 = deckRankBit[i0];
                    ulong sm0 = deckSuitMask[i0];
                    int sc0 = deckSuitInc[i0];

                    for (int i1 = i0 + 1; i1 < 45; i1++)
                    {
                        int r1 = deckRankBit[i1];
                        ulong sm1 = sm0 | deckSuitMask[i1];
                        int sc1 = sc0 + deckSuitInc[i1];
                        int m2_1 = r0 & r1;
                        int m1_1 = r0 | r1;

                        for (int i2 = i1 + 1; i2 < 46; i2++)
                        {
                            int r2 = deckRankBit[i2];
                            ulong sm2 = sm1 | deckSuitMask[i2];
                            int sc2 = sc1 + deckSuitInc[i2];
                            int m3_2 = m2_1 & r2;
                            int m2_2 = m2_1 | (m1_1 & r2);
                            int m1_2 = m1_1 | r2;

                            for (int i3 = i2 + 1; i3 < 47; i3++)
                            {
                                int r3 = deckRankBit[i3];
                                ulong sm3 = sm2 | deckSuitMask[i3];
                                int sc3 = sc2 + deckSuitInc[i3];
                                int m4_3 = m3_2 & r3;
                                int m3_3 = m3_2 | (m2_2 & r3);
                                int m2_3 = m2_2 | (m1_2 & r3);
                                int m1_3 = m1_2 | r3;

                                for (int i4 = i3 + 1; i4 < 48; i4++)
                                {
                                    int r4 = deckRankBit[i4];
                                    ulong bsm = sm3 | deckSuitMask[i4];
                                    int bsc = sc3 + deckSuitInc[i4];

                                    int bm4 = m4_3 | (m3_3 & r4);
                                    int bm3 = m3_3 | (m2_3 & r4);
                                    int bm2 = m2_3 | (m1_3 & r4);
                                    int bm1 = m1_3 | r4;

                                    // --- Evaluate Player 1 ---
                                    int score1;
                                    int f1 = (bsc + aSuitInc + 0x3333) & 0x8888;
                                    if (f1 != 0)
                                    {
                                        ulong sm = bsm | aSuitMask;
                                        int sMask;
                                        if (f1 == 0x0008) sMask = (int)(sm & 0x1FFFUL);
                                        else if (f1 == 0x0080) sMask = (int)((sm >> 16) & 0x1FFFUL);
                                        else if (f1 == 0x0800) sMask = (int)((sm >> 32) & 0x1FFFUL);
                                        else sMask = (int)((sm >> 48) & 0x1FFFUL);
                                        score1 = flushTable[sMask];
                                    }
                                    else
                                    {
                                        int pm4 = bm4 | (bm3 & aBit1);
                                        int pm3 = bm3 | (bm2 & aBit1);
                                        int pm2 = bm2 | (bm1 & aBit1);
                                        int pm1 = bm1 | aBit1;

                                        pm4 |= pm3 & aBit2;
                                        pm3 |= pm2 & aBit2;
                                        pm2 |= pm1 & aBit2;
                                        pm1 |= aBit2;

                                        if (pm4 != 0)
                                        {
                                            score1 = (7 << 20) | (topBitTable[pm4] << 4) | topBitTable[pm1 ^ pm4];
                                        }
                                        else if (pm3 != 0)
                                        {
                                            int t = topBitTable[pm3];
                                            int pairMask = pm2 ^ (1 << t);
                                            if (pairMask != 0)
                                            {
                                                score1 = (6 << 20) | (t << 4) | topBitTable[pairMask];
                                            }
                                            else
                                            {
                                                int st = straightTable[pm1];
                                                score1 = st != 0 ? st : ((3 << 20) | (t << 13) | top2Table[pm1 ^ pm3]);
                                            }
                                        }
                                        else
                                        {
                                            int st = straightTable[pm1];
                                            if (st != 0)
                                            {
                                                score1 = st;
                                            }
                                            else if (pm2 != 0)
                                            {
                                                if ((pm2 & (pm2 - 1)) != 0)
                                                {
                                                    int pairs = top2Table[pm2];
                                                    score1 = (2 << 20) | (pairs << 4) | topBitTable[pm1 ^ pairs];
                                                }
                                                else
                                                {
                                                    int p = topBitTable[pm2];
                                                    score1 = (1 << 20) | (p << 13) | top3Table[pm1 ^ pm2];
                                                }
                                            }
                                            else
                                            {
                                                score1 = top5Table[pm1];
                                            }
                                        }
                                    }

                                    // --- Evaluate Player 2 ---
                                    int score2;
                                    int f2 = (bsc + bSuitInc + 0x3333) & 0x8888;
                                    if (f2 != 0)
                                    {
                                        ulong sm = bsm | bSuitMask;
                                        int sMask;
                                        if (f2 == 0x0008) sMask = (int)(sm & 0x1FFFUL);
                                        else if (f2 == 0x0080) sMask = (int)((sm >> 16) & 0x1FFFUL);
                                        else if (f2 == 0x0800) sMask = (int)((sm >> 32) & 0x1FFFUL);
                                        else sMask = (int)((sm >> 48) & 0x1FFFUL);
                                        score2 = flushTable[sMask];
                                    }
                                    else
                                    {
                                        int pm4 = bm4 | (bm3 & bBit1);
                                        int pm3 = bm3 | (bm2 & bBit1);
                                        int pm2 = bm2 | (bm1 & bBit1);
                                        int pm1 = bm1 | bBit1;

                                        pm4 |= pm3 & bBit2;
                                        pm3 |= pm2 & bBit2;
                                        pm2 |= pm1 & bBit2;
                                        pm1 |= bBit2;

                                        if (pm4 != 0)
                                        {
                                            score2 = (7 << 20) | (topBitTable[pm4] << 4) | topBitTable[pm1 ^ pm4];
                                        }
                                        else if (pm3 != 0)
                                        {
                                            int t = topBitTable[pm3];
                                            int pairMask = pm2 ^ (1 << t);
                                            if (pairMask != 0)
                                            {
                                                score2 = (6 << 20) | (t << 4) | topBitTable[pairMask];
                                            }
                                            else
                                            {
                                                int st = straightTable[pm1];
                                                score2 = st != 0 ? st : ((3 << 20) | (t << 13) | top2Table[pm1 ^ pm3]);
                                            }
                                        }
                                        else
                                        {
                                            int st = straightTable[pm1];
                                            if (st != 0)
                                            {
                                                score2 = st;
                                            }
                                            else if (pm2 != 0)
                                            {
                                                if ((pm2 & (pm2 - 1)) != 0)
                                                {
                                                    int pairs = top2Table[pm2];
                                                    score2 = (2 << 20) | (pairs << 4) | topBitTable[pm1 ^ pairs];
                                                }
                                                else
                                                {
                                                    int p = topBitTable[pm2];
                                                    score2 = (1 << 20) | (p << 13) | top3Table[pm1 ^ pm2];
                                                }
                                            }
                                            else
                                            {
                                                score2 = top5Table[pm1];
                                            }
                                        }
                                    }

                                    if (score1 > score2)
                                    {
                                        acc.Win1++;
                                        acc.Win1Cat[score1 >> 20]++;
                                    }
                                    else if (score2 > score1)
                                    {
                                        acc.Win2++;
                                        acc.Win2Cat[score2 >> 20]++;
                                    }
                                    else
                                    {
                                        acc.Ties++;
                                        acc.TieCat[score1 >> 20]++;
                                    }
                                }
                            }
                        }
                    }

                    return acc;
                },
                acc =>
                {
                    lock (mergeLock)
                    {
                        gWin1 += acc.Win1;
                        gWin2 += acc.Win2;
                        gTies += acc.Ties;
                        for (int k = 0; k < 9; k++)
                        {
                            gWin1Cat[k] += acc.Win1Cat[k];
                            gWin2Cat[k] += acc.Win2Cat[k];
                            gTieCat[k] += acc.TieCat[k];
                        }
                    }
                });

            win1 = gWin1;
            win2 = gWin2;
            ties = gTies;
            win1Cat = gWin1Cat;
            win2Cat = gWin2Cat;
            tieCat = gTieCat;
        }

        /// <summary>
        /// Formats equity percentages into intuitive Chinese "几几开" phrasing.
        /// </summary>
        public static string FormatJiJiKaiRatio(double eq1Pct, double eq2Pct)
        {
            double a = Math.Round(eq1Pct / 10.0, 1, MidpointRounding.AwayFromZero);
            double b = Math.Round(10.0 - a, 1, MidpointRounding.AwayFromZero);
            return string.Format("{0:0.0} : {1:0.0} 开", a, b);
        }

        public static string FormatJiJiKaiColloquial(double eq1Pct)
        {
            double diff = Math.Abs(eq1Pct - 50.0);
            if (diff < 0.05) return "纯五五开（完全均势）";
            if (diff <= 3.0) return "五五开（经典跑马 / 抛硬币）";
            if (eq1Pct > 53.0 && eq1Pct < 56.5) return "接近五五开（手牌1微优 / 跑马）";
            if (eq1Pct < 47.0 && eq1Pct > 43.5) return "接近五五开（手牌2微优 / 跑马）";

            if (eq1Pct >= 93.0) return "九五开以上（绝对压制）";
            if (eq1Pct <= 7.0) return "零五开以下（极端劣势）";

            if (eq1Pct >= 63.0 && eq1Pct <= 67.0) return "六五 / 三五开（手牌1占优）";
            if (eq1Pct >= 33.0 && eq1Pct <= 37.0) return "三五 / 六五开（手牌2占优）";

            string[] cn = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
            int r1 = (int)Math.Round(eq1Pct / 10.0, MidpointRounding.AwayFromZero);
            if (r1 < 1) r1 = 1;
            if (r1 > 9) r1 = 9;
            int r2 = 10 - r1;

            string tag = cn[r1] + cn[r2] + "开";
            if (eq1Pct >= 78.0) tag += "（大幅领先）";
            else if (eq1Pct <= 22.0) tag += "（大幅落后）";
            else if (eq1Pct >= 56.5) tag += "（手牌1占优）";
            else if (eq1Pct <= 43.5) tag += "（手牌2占优）";
            return tag;
        }
    }
}
