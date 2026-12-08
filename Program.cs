using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HoldemPreflopCalc
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            if (args != null && args.Length >= 1 && args[0] == "--test")
            {
                string outFile = args.Length >= 2 ? args[1] : null;
                return RunSelfTests(outFile);
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
                // Ignore on older OS versions
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        private static int RunSelfTests(string outFile)
        {
            StringBuilder sb = new StringBuilder();
            bool allPassed = true;

            Action<string, bool, string> check = delegate(string name, bool ok, string detail)
            {
                if (!ok) allPassed = false;
                sb.AppendLine(string.Format("[{0}] {1}: {2}", ok ? "PASS" : "FAIL", name, detail));
            };

            // 1. Hand evaluator edge-case unit tests
            // Royal Flush > 6-high Straight Flush > Steel Wheel (A-2-3-4-5 SF)
            int rf = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(12, 0), PokerEngine.MakeCard(11, 0), PokerEngine.MakeCard(10, 0),
                PokerEngine.MakeCard(9, 0), PokerEngine.MakeCard(8, 0), PokerEngine.MakeCard(0, 1), PokerEngine.MakeCard(1, 2));
            int sf6 = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(12, 0), PokerEngine.MakeCard(4, 0), PokerEngine.MakeCard(3, 0),
                PokerEngine.MakeCard(2, 0), PokerEngine.MakeCard(1, 0), PokerEngine.MakeCard(0, 0), PokerEngine.MakeCard(11, 1));
            int sf5 = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(12, 0), PokerEngine.MakeCard(3, 0), PokerEngine.MakeCard(2, 0),
                PokerEngine.MakeCard(1, 0), PokerEngine.MakeCard(0, 0), PokerEngine.MakeCard(11, 1), PokerEngine.MakeCard(10, 2));
            check("StraightFlush Ordering", (rf >> 20) == 8 && (sf6 >> 20) == 8 && (sf5 >> 20) == 8 && rf > sf6 && sf6 > sf5,
                string.Format("RF={0}, SF6={1}, SF5={2}", rf, sf6, sf5));

            // Full house with two trips: KKK 999 A > KKK 88 22
            int fhTwoTrips = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(11, 0), PokerEngine.MakeCard(11, 1), PokerEngine.MakeCard(11, 2),
                PokerEngine.MakeCard(7, 0), PokerEngine.MakeCard(7, 1), PokerEngine.MakeCard(7, 2), PokerEngine.MakeCard(12, 3));
            int fhStandard = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(11, 0), PokerEngine.MakeCard(11, 1), PokerEngine.MakeCard(11, 2),
                PokerEngine.MakeCard(6, 0), PokerEngine.MakeCard(6, 1), PokerEngine.MakeCard(0, 2), PokerEngine.MakeCard(0, 3));
            check("FullHouse TwoTrips", (fhTwoTrips >> 20) == 6 && (fhStandard >> 20) == 6 && fhTwoTrips > fhStandard,
                string.Format("KKK99={0}, KKK88={1}", fhTwoTrips, fhStandard));

            // Two pair with three pairs: AA KK QQ 2 > AA KK JJ 9 (Q kicker beats J kicker!)
            int tp3A = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(12, 0), PokerEngine.MakeCard(12, 1),
                PokerEngine.MakeCard(11, 0), PokerEngine.MakeCard(11, 1),
                PokerEngine.MakeCard(10, 0), PokerEngine.MakeCard(10, 1), PokerEngine.MakeCard(0, 2));
            int tp3B = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(12, 0), PokerEngine.MakeCard(12, 1),
                PokerEngine.MakeCard(11, 0), PokerEngine.MakeCard(11, 1),
                PokerEngine.MakeCard(9, 0), PokerEngine.MakeCard(9, 1), PokerEngine.MakeCard(7, 2));
            check("ThreePairs Kicker", (tp3A >> 20) == 2 && (tp3B >> 20) == 2 && tp3A > tp3B,
                string.Format("AAKKQ={0}, AAKKJ={1}", tp3A, tp3B));

            // 6-card flush selects top 5 of that suit
            int fl6A = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(12, 0), PokerEngine.MakeCard(10, 0), PokerEngine.MakeCard(8, 0),
                PokerEngine.MakeCard(6, 0), PokerEngine.MakeCard(4, 0), PokerEngine.MakeCard(0, 0), PokerEngine.MakeCard(11, 1));
            int fl6B = PokerEngine.Evaluate7(
                PokerEngine.MakeCard(12, 0), PokerEngine.MakeCard(10, 0), PokerEngine.MakeCard(8, 0),
                PokerEngine.MakeCard(6, 0), PokerEngine.MakeCard(3, 0), PokerEngine.MakeCard(1, 0), PokerEngine.MakeCard(11, 1));
            check("6-Card Flush Top5", (fl6A >> 20) == 5 && (fl6B >> 20) == 5 && fl6A > fl6B,
                string.Format("AQT86={0}, AQT85={1}", fl6A, fl6B));

            // 2. Differential fuzz test: compare fast Evaluate7 against independent brute-force 21-subset 5-card evaluator
            Random rng = new Random(20261208);
            int[] deck = new int[52];
            for (int i = 0; i < 52; i++) deck[i] = i;
            int mismatches = 0;
            for (int t = 0; t < 20000; t++)
            {
                // Partial Fisher-Yates for 9 cards (2 hole for P1, 2 hole for P2, 5 board)
                for (int i = 0; i < 9; i++)
                {
                    int j = rng.Next(i, 52);
                    int tmp = deck[i]; deck[i] = deck[j]; deck[j] = tmp;
                }
                int fast1 = PokerEngine.Evaluate7(deck[0], deck[1], deck[4], deck[5], deck[6], deck[7], deck[8]);
                int fast2 = PokerEngine.Evaluate7(deck[2], deck[3], deck[4], deck[5], deck[6], deck[7], deck[8]);
                int ref1 = BruteForceEval7(deck[0], deck[1], deck[4], deck[5], deck[6], deck[7], deck[8]);
                int ref2 = BruteForceEval7(deck[2], deck[3], deck[4], deck[5], deck[6], deck[7], deck[8]);
                int cmpFast = fast1.CompareTo(fast2);
                int cmpRef = ref1.CompareTo(ref2);
                if (cmpFast != cmpRef || (fast1 >> 20) != (ref1 >> 20) || (fast2 >> 20) != (ref2 >> 20))
                {
                    mismatches++;
                }
            }
            check("Differential Fuzz 20,000 Matchups vs Brute-Force", mismatches == 0,
                string.Format("mismatches={0}/20000", mismatches));

            // 3. Exact Hold'em pre-flop equity benchmarks (generic shorthand & specific hands)
            // Verified exact values from combinatoric Hold'em equity tables:
            var cases = new[]
            {
                Tuple.Create("AA",   "KK",   81.946, 0.02),
                Tuple.Create("AsAh", "KsKh", 82.637, 0.02),
                Tuple.Create("AKs",  "QQ",   46.049, 0.02),
                Tuple.Create("AKo",  "QQ",   43.242, 0.01),
                Tuple.Create("22",   "AKo",  52.649, 0.01),
                Tuple.Create("AA",   "72o",  88.203, 0.02),
                Tuple.Create("AsKs", "AdKd", 50.000, 0.001),
                Tuple.Create("JTs",  "AKo",  40.531, 0.05),
                Tuple.Create("黑桃A红桃A", "10s10h", 81.415, 0.02)
            };

            foreach (var tc in cases)
            {
                string e1, e2, ec;
                ParsedHand p1 = PokerEngine.ParseHand(tc.Item1, out e1);
                ParsedHand p2 = PokerEngine.ParseHand(tc.Item2, out e2);
                if (p1 == null || p2 == null)
                {
                    check(tc.Item1 + " vs " + tc.Item2, false, "Parse failed: " + (e1 ?? e2));
                    continue;
                }

                EquityResult res = PokerEngine.CalculatePreflopExact(p1, p2, out ec);
                if (res == null)
                {
                    check(tc.Item1 + " vs " + tc.Item2, false, "Calc failed: " + ec);
                    continue;
                }

                double diff = Math.Abs(res.Equity1Pct - tc.Item3);
                bool ok = diff <= tc.Item4 && (res.TotalBoards == 1712304L * res.ValidComboPairs);
                check(
                    string.Format("{0} vs {1}", tc.Item1, tc.Item2),
                    ok,
                    string.Format("Eq1={0:0.000}% (exp {1:0.000}%), Eq2={2:0.000}%, Win1={3:0.00}%, Tie={4:0.00}%, {5}, {6} ({7}ms, combos={8}, groups={9})",
                        res.Equity1Pct, tc.Item3, res.Equity2Pct, res.Win1Pct, res.TiePct,
                        PokerEngine.FormatJiJiKaiRatio(res.Equity1Pct, res.Equity2Pct),
                        PokerEngine.FormatJiJiKaiColloquial(res.Equity1Pct),
                        res.ElapsedMs, res.ValidComboPairs, res.CanonicalGroups));
            }

            sb.AppendLine(allPassed ? "ALL_TESTS_PASSED" : "SOME_TESTS_FAILED");
            string report = sb.ToString();
            if (!string.IsNullOrEmpty(outFile))
            {
                File.WriteAllText(outFile, report, Encoding.UTF8);
            }
            return allPassed ? 0 : 1;
        }

        // Completely independent naive brute-force 5-of-7 evaluator for differential testing
        private static int BruteForceEval7(int c0, int c1, int c2, int c3, int c4, int c5, int c6)
        {
            int[] cs = { c0, c1, c2, c3, c4, c5, c6 };
            int best = -1;
            int[] h = new int[5];
            for (int a = 0; a < 3; a++)
            for (int b = a + 1; b < 4; b++)
            for (int c = b + 1; c < 5; c++)
            for (int d = c + 1; d < 6; d++)
            for (int e = d + 1; e < 7; e++)
            {
                h[0] = cs[a]; h[1] = cs[b]; h[2] = cs[c]; h[3] = cs[d]; h[4] = cs[e];
                int v = BruteForceEval5(h);
                if (v > best) best = v;
            }
            return best;
        }

        private static int BruteForceEval5(int[] h)
        {
            int[] r = new int[5];
            bool flush = true;
            int s0 = h[0] & 3;
            for (int i = 0; i < 5; i++)
            {
                r[i] = h[i] >> 2;
                if ((h[i] & 3) != s0) flush = false;
            }
            Array.Sort(r);
            Array.Reverse(r);

            bool straight = false;
            int stHigh = 0;
            if (r[0] != r[1] && r[1] != r[2] && r[2] != r[3] && r[3] != r[4])
            {
                if (r[0] - r[4] == 4) { straight = true; stHigh = r[0]; }
                else if (r[0] == 12 && r[1] == 3 && r[2] == 2 && r[3] == 1 && r[4] == 0) { straight = true; stHigh = 3; }
            }

            if (straight && flush) return (8 << 20) | stHigh;

            int[] cnt = new int[13];
            for (int i = 0; i < 5; i++) cnt[r[i]]++;

            int q = -1, t = -1, p1 = -1, p2 = -1;
            int[] kick = new int[5];
            int kn = 0;
            for (int rk = 12; rk >= 0; rk--)
            {
                if (cnt[rk] == 4) q = rk;
                else if (cnt[rk] == 3) t = rk;
                else if (cnt[rk] == 2) { if (p1 == -1) p1 = rk; else p2 = rk; }
                else if (cnt[rk] == 1) kick[kn++] = rk;
            }

            if (q != -1) return (7 << 20) | (q << 4) | kick[0];
            if (t != -1 && p1 != -1) return (6 << 20) | (t << 4) | p1;
            if (flush) return (5 << 20) | (r[0] << 16) | (r[1] << 12) | (r[2] << 8) | (r[3] << 4) | r[4];
            if (straight) return (4 << 20) | stHigh;
            if (t != -1) return (3 << 20) | (t << 8) | (kick[0] << 4) | kick[1];
            if (p1 != -1 && p2 != -1) return (2 << 20) | (p1 << 8) | (p2 << 4) | kick[0];
            if (p1 != -1) return (1 << 20) | (p1 << 12) | (kick[0] << 8) | (kick[1] << 4) | kick[2];
            return (r[0] << 16) | (r[1] << 12) | (r[2] << 8) | (r[3] << 4) | r[4];
        }
    }
}
