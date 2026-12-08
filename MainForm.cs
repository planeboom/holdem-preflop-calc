using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HoldemPreflopCalc
{
    public class MainForm : Form
    {
        // Color Palette (Modern Dark Poker Theme)
        private static readonly Color BgWindow = Color.FromArgb(15, 23, 42);       // #0F172A
        private static readonly Color BgCard = Color.FromArgb(30, 41, 59);         // #1E293B
        private static readonly Color BgCardHover = Color.FromArgb(51, 65, 85);    // #334155
        private static readonly Color BgInput = Color.FromArgb(15, 23, 42);        // #0F172A
        private static readonly Color BorderSubtle = Color.FromArgb(51, 65, 85);   // #334155
        private static readonly Color TextPrimary = Color.FromArgb(248, 250, 252); // #F8FAFC
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184); // #94A3B8
        private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);   // #64748B

        private static readonly Color AccentGreen = Color.FromArgb(16, 185, 129);  // #10B981
        private static readonly Color AccentGreenDark = Color.FromArgb(5, 150, 105);
        private static readonly Color AccentP1 = Color.FromArgb(56, 189, 248);     // #38BDF8 (Sky Blue)
        private static readonly Color AccentP1Bg = Color.FromArgb(12, 74, 110);    // Deep Sky
        private static readonly Color AccentP2 = Color.FromArgb(251, 113, 133);    // #FB7185 (Coral Rose)
        private static readonly Color AccentP2Bg = Color.FromArgb(136, 19, 55);    // Deep Rose
        private static readonly Color AccentGold = Color.FromArgb(245, 158, 11);   // #F59E0B (Amber)

        // 4-color deck suit colors (Spade, Heart, Diamond, Club)
        private static readonly Color[] SuitColorsOnLight =
        {
            Color.FromArgb(15, 23, 42),   // ♠ Black/Navy
            Color.FromArgb(220, 38, 38),  // ♥ Red
            Color.FromArgb(29, 78, 216),  // ♦ Blue
            Color.FromArgb(21, 128, 61)   // ♣ Green
        };

        private static readonly Color[] SuitColorsOnDark =
        {
            Color.FromArgb(226, 232, 240), // ♠ Silver-White
            Color.FromArgb(248, 113, 113), // ♥ Coral Red
            Color.FromArgb(96, 165, 250),  // ♦ Bright Blue
            Color.FromArgb(74, 222, 128)   // ♣ Bright Green
        };

        private float _dpi = 1.0f;

        // Player state
        private int _activePlayer = 1; // 1 or 2
        private readonly List<int> _p1Cards = new List<int>();
        private readonly List<int> _p2Cards = new List<int>();
        private bool _updatingText = false;
        private int _calcSerial = 0;

        // Controls
        private TextBox _txtHand1;
        private TextBox _txtHand2;
        private Label _lblHand1Desc;
        private Label _lblHand2Desc;
        private Panel _pnlPlayer1;
        private Panel _pnlPlayer2;
        private CardSlotControl _p1Slot0;
        private CardSlotControl _p1Slot1;
        private CardSlotControl _p2Slot0;
        private CardSlotControl _p2Slot1;

        private Button _btnCalculate;
        private Button _btnSwap;
        private Button _btnClear;

        private ResultPanelControl _resultPanel;
        private DeckPickerControl _deckPicker;
        private Label _lblError;

        private Font _fontTitle;
        private Font _fontSubtitle;
        private Font _fontSection;
        private Font _fontInput;
        private Font _fontNormal;
        private Font _fontSmall;
        private Font _fontButton;

        public MainForm()
        {
            using (Graphics g = CreateGraphics())
            {
                _dpi = g.DpiX / 96.0f;
                if (_dpi < 1.0f) _dpi = 1.0f;
            }

            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            Text = "德州扑克翻前全下胜率计算器 (Exact Equity Calculator)";
            BackColor = BgWindow;
            ForeColor = TextPrimary;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(960), S(756));

            InitFonts();
            BuildLayout();

            // Load default classic matchup AA vs KK immediately on startup
            Shown += delegate
            {
                ApplyPreset("AsAh", "KsKh");
            };
        }

        private int S(int v)
        {
            return (int)Math.Round(v * _dpi);
        }

        private void InitFonts()
        {
            string family = "Microsoft YaHei UI";
            _fontTitle = new Font(family, 16f, FontStyle.Bold);
            _fontSubtitle = new Font(family, 9f, FontStyle.Regular);
            _fontSection = new Font(family, 10.5f, FontStyle.Bold);
            _fontInput = new Font("Consolas", 13f, FontStyle.Bold);
            _fontNormal = new Font(family, 9.5f, FontStyle.Regular);
            _fontSmall = new Font(family, 8.5f, FontStyle.Regular);
            _fontButton = new Font(family, 10f, FontStyle.Bold);
        }

        private void BuildLayout()
        {
            // 1. Header
            Label lblTitle = new Label();
            lblTitle.Text = "\u2660  德州扑克翻前全下计算器";
            lblTitle.Font = _fontTitle;
            lblTitle.ForeColor = TextPrimary;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(S(24), S(16));
            Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "精确穷举全部 1,712,304 种公共牌面 · 毫秒级计算精确几几开";
            lblSub.Font = _fontSubtitle;
            lblSub.ForeColor = TextSecondary;
            lblSub.AutoSize = true;
            lblSub.Location = new Point(S(26), S(48));
            Controls.Add(lblSub);

            // Quick presets on top-right
            string[,] presets =
            {
                { "AA vs KK", "AsAh", "KsKh" },
                { "AKs vs QQ", "AKs", "QQ" },
                { "AKo vs JJ", "AKo", "JJ" },
                { "22 vs AKo", "22", "AKo" },
                { "JTs vs AKo", "JTs", "AKo" },
                { "AA vs 72o", "AA", "72o" }
            };

            Label lblPresetTitle = new Label();
            lblPresetTitle.Text = "经典对局：";
            lblPresetTitle.Font = _fontSmall;
            lblPresetTitle.ForeColor = TextMuted;
            lblPresetTitle.AutoSize = true;
            lblPresetTitle.Location = new Point(S(410), S(26));
            Controls.Add(lblPresetTitle);

            int px = S(476);
            int py = S(18);
            for (int i = 0; i < presets.GetLength(0); i++)
            {
                string label = presets[i, 0];
                string h1 = presets[i, 1];
                string h2 = presets[i, 2];

                Button btn = CreateFlatButton(label, BgCard, TextSecondary, S(74), S(28));
                btn.Font = new Font("Microsoft YaHei UI", 8f, FontStyle.Bold);
                btn.Location = new Point(px, py);
                btn.Click += delegate { ApplyPreset(h1, h2); };
                Controls.Add(btn);
                px += S(78);
            }

            // 2. Player Input Cards Row (Y = 76 .. 216)
            _pnlPlayer1 = CreatePlayerPanel(1, S(24), S(78), S(380), S(142), out _txtHand1, out _lblHand1Desc, out _p1Slot0, out _p1Slot1);
            _pnlPlayer2 = CreatePlayerPanel(2, S(556), S(78), S(380), S(142), out _txtHand2, out _lblHand2Desc, out _p2Slot0, out _p2Slot1);
            Controls.Add(_pnlPlayer1);
            Controls.Add(_pnlPlayer2);

            // Center Actions Column (X = 416 .. 544)
            _btnCalculate = CreateFlatButton("计算胜率", AccentGreen, Color.White, S(124), S(44));
            _btnCalculate.Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            _btnCalculate.Location = new Point(S(418), S(96));
            _btnCalculate.FlatAppearance.MouseOverBackColor = AccentGreenDark;
            _btnCalculate.Click += delegate { TriggerCalculate(); };
            Controls.Add(_btnCalculate);

            _btnSwap = CreateFlatButton("\u21C4 互换", BgCard, TextPrimary, S(59), S(30));
            _btnSwap.Font = _fontSmall;
            _btnSwap.Location = new Point(S(418), S(150));
            _btnSwap.Click += delegate { SwapHands(); };
            Controls.Add(_btnSwap);

            _btnClear = CreateFlatButton("清空", BgCard, TextSecondary, S(59), S(30));
            _btnClear.Font = _fontSmall;
            _btnClear.Location = new Point(S(483), S(150));
            _btnClear.Click += delegate { ClearAll(); };
            Controls.Add(_btnClear);

            Label lblVs = new Label();
            lblVs.Text = "ALL-IN";
            lblVs.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
            lblVs.ForeColor = AccentGold;
            lblVs.TextAlign = ContentAlignment.MiddleCenter;
            lblVs.Size = new Size(S(124), S(18));
            lblVs.Location = new Point(S(418), S(190));
            Controls.Add(lblVs);

            // Error / status strip (Y = 224)
            _lblError = new Label();
            _lblError.Text = "";
            _lblError.Font = _fontSmall;
            _lblError.ForeColor = AccentP2;
            _lblError.TextAlign = ContentAlignment.MiddleCenter;
            _lblError.Size = new Size(S(912), S(22));
            _lblError.Location = new Point(S(24), S(223));
            Controls.Add(_lblError);

            // 3. Hero Result Panel (Y = 248 .. 474)
            _resultPanel = new ResultPanelControl(_dpi);
            _resultPanel.Location = new Point(S(24), S(248));
            _resultPanel.Size = new Size(S(912), S(226));
            Controls.Add(_resultPanel);

            // 4. Interactive 52-Card Deck Picker (Y = 486 .. 714)
            _deckPicker = new DeckPickerControl(_dpi);
            _deckPicker.Location = new Point(S(24), S(486));
            _deckPicker.Size = new Size(S(912), S(228));
            _deckPicker.CardClicked += OnDeckCardClicked;
            Controls.Add(_deckPicker);

            // 5. Footer Hint
            Label lblHint = new Label();
            lblHint.Text = "提示：直接点击扑克牌选牌，或在输入框输入具体花色（AsKh、10s9s、黑桃A红桃K）或牌型缩写（AA、AKs、AKo、QQ）后按回车计算。";
            lblHint.Font = _fontSmall;
            lblHint.ForeColor = TextMuted;
            lblHint.TextAlign = ContentAlignment.MiddleCenter;
            lblHint.Size = new Size(S(912), S(22));
            lblHint.Location = new Point(S(24), S(722));
            Controls.Add(lblHint);

            UpdateActivePlayerVisuals();
        }

        private Panel CreatePlayerPanel(
            int playerNum, int x, int y, int w, int h,
            out TextBox txt, out Label lblDesc, out CardSlotControl slot0, out CardSlotControl slot1)
        {
            Color accent = playerNum == 1 ? AccentP1 : AccentP2;

            Panel pnl = new Panel();
            pnl.Location = new Point(x, y);
            pnl.Size = new Size(w, h);
            pnl.BackColor = BgCard;
            pnl.Tag = playerNum;
            pnl.Paint += delegate(object sender, PaintEventArgs e)
            {
                bool active = (_activePlayer == playerNum);
                using (Pen pen = new Pen(active ? accent : BorderSubtle, active ? 2f : 1f))
                {
                    e.Graphics.DrawRectangle(pen, 1, 1, pnl.Width - 3, pnl.Height - 3);
                }
            };
            pnl.Click += delegate { SetActivePlayer(playerNum); };

            Label lblHeader = new Label();
            lblHeader.Text = playerNum == 1 ? "● 玩家 1  手牌" : "● 玩家 2  手牌";
            lblHeader.Font = _fontSection;
            lblHeader.ForeColor = accent;
            lblHeader.AutoSize = true;
            lblHeader.Location = new Point(S(14), S(10));
            lblHeader.Click += delegate { SetActivePlayer(playerNum); };
            pnl.Controls.Add(lblHeader);

            Label lblTip = new Label();
            lblTip.Text = "点击选牌目标";
            lblTip.Font = _fontSmall;
            lblTip.ForeColor = TextMuted;
            lblTip.AutoSize = true;
            lblTip.Location = new Point(S(284), S(13));
            lblTip.Click += delegate { SetActivePlayer(playerNum); };
            pnl.Controls.Add(lblTip);

            // Visual card slots on the left
            slot0 = new CardSlotControl(_dpi, accent);
            slot0.Location = new Point(S(14), S(42));
            slot0.Size = new Size(S(64), S(86));
            int pNumLocal = playerNum;
            slot0.Click += delegate { OnSlotClicked(pNumLocal, 0); };
            pnl.Controls.Add(slot0);

            slot1 = new CardSlotControl(_dpi, accent);
            slot1.Location = new Point(S(86), S(42));
            slot1.Size = new Size(S(64), S(86));
            slot1.Click += delegate { OnSlotClicked(pNumLocal, 1); };
            pnl.Controls.Add(slot1);

            // Text input box on the right
            Label lblInputCaption = new Label();
            lblInputCaption.Text = "输入手牌 (如 AsKh / AKs / QQ):";
            lblInputCaption.Font = _fontSmall;
            lblInputCaption.ForeColor = TextSecondary;
            lblInputCaption.AutoSize = true;
            lblInputCaption.Location = new Point(S(164), S(44));
            pnl.Controls.Add(lblInputCaption);

            TextBox tb = new TextBox();
            tb.Font = _fontInput;
            tb.BackColor = BgInput;
            tb.ForeColor = TextPrimary;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Location = new Point(S(164), S(66));
            tb.Size = new Size(S(200), S(30));
            tb.Enter += delegate { SetActivePlayer(pNumLocal); };
            tb.TextChanged += delegate { OnHandTextChanged(pNumLocal); };
            tb.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    TriggerCalculate();
                }
            };
            pnl.Controls.Add(tb);
            txt = tb;

            Label desc = new Label();
            desc.Text = "等待输入或选牌";
            desc.Font = _fontSmall;
            desc.ForeColor = TextMuted;
            desc.Location = new Point(S(164), S(104));
            desc.Size = new Size(S(204), S(24));
            pnl.Controls.Add(desc);
            lblDesc = desc;

            return pnl;
        }

        private Button CreateFlatButton(string text, Color bg, Color fg, int w, int h)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Size = new Size(w, h);
            btn.BackColor = bg;
            btn.ForeColor = fg;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = BorderSubtle;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = BgCardHover;
            btn.Cursor = Cursors.Hand;
            btn.Font = _fontButton;
            return btn;
        }

        private void SetActivePlayer(int playerNum)
        {
            if (_activePlayer != playerNum)
            {
                _activePlayer = playerNum;
                UpdateActivePlayerVisuals();
            }
        }

        private void UpdateActivePlayerVisuals()
        {
            _pnlPlayer1.Invalidate();
            _pnlPlayer2.Invalidate();
            _deckPicker.SetActivePlayer(_activePlayer);
        }

        private void OnSlotClicked(int playerNum, int slotIdx)
        {
            SetActivePlayer(playerNum);
            List<int> list = playerNum == 1 ? _p1Cards : _p2Cards;
            if (slotIdx < list.Count)
            {
                list.RemoveAt(slotIdx);
                SyncTextFromCards(playerNum);
                RefreshDeckAndSlots();
            }
        }

        private void OnDeckCardClicked(int card)
        {
            // If card is already in P1, remove it from P1
            if (_p1Cards.Contains(card))
            {
                _p1Cards.Remove(card);
                SetActivePlayer(1);
                SyncTextFromCards(1);
                RefreshDeckAndSlots();
                return;
            }
            // If card is already in P2, remove it from P2
            if (_p2Cards.Contains(card))
            {
                _p2Cards.Remove(card);
                SetActivePlayer(2);
                SyncTextFromCards(2);
                RefreshDeckAndSlots();
                return;
            }

            List<int> target = _activePlayer == 1 ? _p1Cards : _p2Cards;
            if (target.Count >= 2)
            {
                // Replace oldest card or switch to other player if other player has < 2 cards
                List<int> other = _activePlayer == 1 ? _p2Cards : _p1Cards;
                if (other.Count < 2)
                {
                    _activePlayer = _activePlayer == 1 ? 2 : 1;
                    target = other;
                    UpdateActivePlayerVisuals();
                }
                else
                {
                    target.Clear();
                }
            }

            target.Add(card);
            SyncTextFromCards(_activePlayer);

            // Auto-advance focus when current player completes 2 cards
            if (target.Count == 2)
            {
                List<int> other = _activePlayer == 1 ? _p2Cards : _p1Cards;
                if (other.Count < 2)
                {
                    _activePlayer = _activePlayer == 1 ? 2 : 1;
                    UpdateActivePlayerVisuals();
                }
            }

            RefreshDeckAndSlots();

            // Auto-calculate when both inputs are ready
            if (!string.IsNullOrWhiteSpace(_txtHand1.Text) && !string.IsNullOrWhiteSpace(_txtHand2.Text))
            {
                string e1, e2;
                ParsedHand ph1 = PokerEngine.ParseHand(_txtHand1.Text, out e1);
                ParsedHand ph2 = PokerEngine.ParseHand(_txtHand2.Text, out e2);
                if (ph1 != null && ph2 != null)
                {
                    TriggerCalculate();
                }
            }
        }

        private void SyncTextFromCards(int playerNum)
        {
            _updatingText = true;
            try
            {
                List<int> cards = playerNum == 1 ? _p1Cards : _p2Cards;
                TextBox tb = playerNum == 1 ? _txtHand1 : _txtHand2;
                if (cards.Count == 0)
                {
                    tb.Text = "";
                }
                else if (cards.Count == 1)
                {
                    tb.Text = PokerEngine.FormatCardAscii(cards[0]);
                }
                else
                {
                    int c1 = cards[0], c2 = cards[1];
                    if (c2 > c1) { int tmp = c1; c1 = c2; c2 = tmp; }
                    tb.Text = PokerEngine.FormatCardAscii(c1) + PokerEngine.FormatCardAscii(c2);
                }
            }
            finally
            {
                _updatingText = false;
            }
        }

        private void OnHandTextChanged(int playerNum)
        {
            if (_updatingText) return;

            TextBox tb = playerNum == 1 ? _txtHand1 : _txtHand2;
            List<int> cards = playerNum == 1 ? _p1Cards : _p2Cards;
            Label lblDesc = playerNum == 1 ? _lblHand1Desc : _lblHand2Desc;

            string err;
            ParsedHand ph = PokerEngine.ParseHand(tb.Text, out err);
            cards.Clear();
            if (ph != null)
            {
                lblDesc.Text = ph.DisplayName + " · " + ph.Description;
                lblDesc.ForeColor = TextSecondary;
                if (ph.IsExactCards && ph.Combos.Count == 1)
                {
                    cards.Add(ph.Combos[0].Card1);
                    cards.Add(ph.Combos[0].Card2);
                }
            }
            else if (string.IsNullOrWhiteSpace(tb.Text))
            {
                lblDesc.Text = "等待输入或选牌";
                lblDesc.ForeColor = TextMuted;
            }
            else
            {
                lblDesc.Text = "输入中...";
                lblDesc.ForeColor = TextMuted;
            }

            RefreshDeckAndSlots();
        }

        private void RefreshDeckAndSlots()
        {
            // Update slots for P1
            UpdatePlayerSlots(1, _p1Cards, _txtHand1.Text, _p1Slot0, _p1Slot1, _lblHand1Desc);
            UpdatePlayerSlots(2, _p2Cards, _txtHand2.Text, _p2Slot0, _p2Slot1, _lblHand2Desc);
            _deckPicker.SetSelectedCards(_p1Cards, _p2Cards);
        }

        private void UpdatePlayerSlots(
            int playerNum, List<int> cards, string text,
            CardSlotControl slot0, CardSlotControl slot1, Label lblDesc)
        {
            if (cards.Count > 0)
            {
                slot0.SetCard(cards[0]);
                if (cards.Count > 1) slot1.SetCard(cards[1]);
                else slot1.SetEmpty();

                string err;
                ParsedHand ph = PokerEngine.ParseHand(text, out err);
                if (ph != null)
                {
                    lblDesc.Text = ph.DisplayName + " · " + ph.Description;
                    lblDesc.ForeColor = TextSecondary;
                }
                else
                {
                    lblDesc.Text = "已选 1 张牌，请再选 1 张";
                    lblDesc.ForeColor = AccentGold;
                }
            }
            else
            {
                string err;
                ParsedHand ph = PokerEngine.ParseHand(text, out err);
                if (ph != null && !ph.IsExactCards)
                {
                    // Display generic shorthand preview on slots
                    string dn = ph.DisplayName;
                    slot0.SetGenericRank(dn[0].ToString(), dn.EndsWith("s") ? "同花" : (dn.EndsWith("o") ? "杂色" : "范围"));
                    slot1.SetGenericRank(dn[1].ToString(), dn.Length == 2 && dn[0] == dn[1] ? "对子" : (dn.EndsWith("s") ? "同花" : "任意"));
                    lblDesc.Text = ph.DisplayName + " · " + ph.Description;
                    lblDesc.ForeColor = TextSecondary;
                }
                else
                {
                    slot0.SetEmpty();
                    slot1.SetEmpty();
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        lblDesc.Text = "等待输入或选牌";
                        lblDesc.ForeColor = TextMuted;
                    }
                }
            }
        }

        private void ApplyPreset(string h1, string h2)
        {
            _updatingText = true;
            _txtHand1.Text = h1;
            _txtHand2.Text = h2;
            _updatingText = false;

            OnHandTextChanged(1);
            OnHandTextChanged(2);
            TriggerCalculate();
        }

        private void SwapHands()
        {
            string t1 = _txtHand1.Text;
            string t2 = _txtHand2.Text;
            _updatingText = true;
            _txtHand1.Text = t2;
            _txtHand2.Text = t1;
            _updatingText = false;

            OnHandTextChanged(1);
            OnHandTextChanged(2);
            if (!string.IsNullOrWhiteSpace(_txtHand1.Text) && !string.IsNullOrWhiteSpace(_txtHand2.Text))
            {
                TriggerCalculate();
            }
        }

        private void ClearAll()
        {
            _p1Cards.Clear();
            _p2Cards.Clear();
            _updatingText = true;
            _txtHand1.Text = "";
            _txtHand2.Text = "";
            _updatingText = false;
            _lblError.Text = "";
            _activePlayer = 1;
            UpdateActivePlayerVisuals();
            RefreshDeckAndSlots();
            _resultPanel.SetResult(null);
        }

        private void TriggerCalculate()
        {
            _lblError.Text = "";

            string err1;
            ParsedHand ph1 = PokerEngine.ParseHand(_txtHand1.Text, out err1);
            if (ph1 == null)
            {
                _lblError.Text = "手牌 1 错误：" + err1;
                return;
            }

            string err2;
            ParsedHand ph2 = PokerEngine.ParseHand(_txtHand2.Text, out err2);
            if (ph2 == null)
            {
                _lblError.Text = "手牌 2 错误：" + err2;
                return;
            }

            // Check direct card collision if both are exact
            if (ph1.IsExactCards && ph2.IsExactCards)
            {
                CardCombo c1 = ph1.Combos[0];
                CardCombo c2 = ph2.Combos[0];
                int dup = -1;
                if (c1.Card1 == c2.Card1 || c1.Card1 == c2.Card2) dup = c1.Card1;
                else if (c1.Card2 == c2.Card1 || c1.Card2 == c2.Card2) dup = c1.Card2;
                if (dup >= 0)
                {
                    _lblError.Text = string.Format("手牌冲突：两副手牌不能同时包含 {0}", PokerEngine.FormatCard(dup));
                    return;
                }
            }

            int serial = ++_calcSerial;
            _btnCalculate.Enabled = false;
            _btnCalculate.Text = "计算中...";
            _resultPanel.SetCalculating(true);

            Task.Factory.StartNew(delegate
            {
                string calcErr;
                EquityResult res = PokerEngine.CalculatePreflopExact(ph1, ph2, out calcErr);

                BeginInvoke((Action)delegate
                {
                    if (serial != _calcSerial) return;
                    _btnCalculate.Enabled = true;
                    _btnCalculate.Text = "计算胜率";
                    _resultPanel.SetCalculating(false);

                    if (res == null)
                    {
                        _lblError.Text = calcErr;
                        return;
                    }

                    _resultPanel.SetResult(res);
                });
            });
        }

        // =====================================================================
        // Custom Control: Visual Playing Card Slot
        // =====================================================================
        private class CardSlotControl : Control
        {
            private readonly float _dpi;
            private readonly Color _accent;
            private int _card = -1;
            private string _genericRank = null;
            private string _genericSub = null;

            public CardSlotControl(float dpi, Color accent)
            {
                _dpi = dpi;
                _accent = accent;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
            }

            public void SetCard(int card)
            {
                _card = card;
                _genericRank = null;
                _genericSub = null;
                Invalidate();
            }

            public void SetGenericRank(string rank, string sub)
            {
                _card = -1;
                _genericRank = rank;
                _genericSub = sub;
                Invalidate();
            }

            public void SetEmpty()
            {
                _card = -1;
                _genericRank = null;
                _genericSub = null;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                Rectangle rect = new Rectangle(1, 1, Width - 3, Height - 3);
                int radius = (int)(8 * _dpi);

                using (GraphicsPath path = RoundedRect(rect, radius))
                {
                    if (_card >= 0)
                    {
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(248, 250, 252)))
                            g.FillPath(bg, path);
                        using (Pen pen = new Pen(_accent, 2f))
                            g.DrawPath(pen, path);

                        int r = PokerEngine.CardRank(_card);
                        int s = PokerEngine.CardSuit(_card);
                        Color suitCol = SuitColorsOnLight[s];
                        string rStr = PokerEngine.RankLabels[r];
                        string sStr = PokerEngine.SuitSymbols[s];

                        using (Font fRank = new Font("Consolas", rStr.Length > 1 ? 12.5f : 15f, FontStyle.Bold))
                        using (Font fSuit = new Font("Segoe UI Symbol", 20f, FontStyle.Regular))
                        using (SolidBrush br = new SolidBrush(suitCol))
                        {
                            g.DrawString(rStr, fRank, br, 6 * _dpi, 4 * _dpi);
                            SizeF sz = g.MeasureString(sStr, fSuit);
                            g.DrawString(sStr, fSuit, br, (Width - sz.Width) / 2f, Height - sz.Height - 4 * _dpi);
                        }
                    }
                    else if (_genericRank != null)
                    {
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(30, 41, 59)))
                            g.FillPath(bg, path);
                        using (Pen pen = new Pen(_accent, 1.8f))
                            g.DrawPath(pen, path);

                        string rText = _genericRank == "T" ? "10" : _genericRank;
                        using (Font fRank = new Font("Consolas", 18f, FontStyle.Bold))
                        using (Font fSub = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular))
                        using (SolidBrush br = new SolidBrush(TextPrimary))
                        using (SolidBrush brSub = new SolidBrush(_accent))
                        {
                            SizeF szR = g.MeasureString(rText, fRank);
                            g.DrawString(rText, fRank, br, (Width - szR.Width) / 2f, 14 * _dpi);
                            SizeF szS = g.MeasureString(_genericSub, fSub);
                            g.DrawString(_genericSub, fSub, brSub, (Width - szS.Width) / 2f, Height - szS.Height - 10 * _dpi);
                        }
                    }
                    else
                    {
                        using (SolidBrush bg = new SolidBrush(BgInput))
                            g.FillPath(bg, path);
                        using (Pen pen = new Pen(BorderSubtle, 1.5f))
                        {
                            pen.DashStyle = DashStyle.Dash;
                            g.DrawPath(pen, path);
                        }
                        using (Font fPlus = new Font("Consolas", 16f, FontStyle.Bold))
                        using (SolidBrush br = new SolidBrush(TextMuted))
                        {
                            SizeF sz = g.MeasureString("+", fPlus);
                            g.DrawString("+", fPlus, br, (Width - sz.Width) / 2f, (Height - sz.Height) / 2f);
                        }
                    }
                }
            }
        }

        // =====================================================================
        // Custom Control: Hero Equity & "几几开" Result Panel
        // =====================================================================
        private class ResultPanelControl : Control
        {
            private readonly float _dpi;
            private EquityResult _result;
            private bool _calculating;

            public ResultPanelControl(float dpi)
            {
                _dpi = dpi;
                DoubleBuffered = true;
            }

            public void SetResult(EquityResult res)
            {
                _result = res;
                Invalidate();
            }

            public void SetCalculating(bool calc)
            {
                _calculating = calc;
                Invalidate();
            }

            private int S(int v) { return (int)Math.Round(v * _dpi); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                Rectangle outer = new Rectangle(0, 0, Width - 1, Height - 1);
                using (GraphicsPath p = RoundedRect(outer, S(10)))
                {
                    using (SolidBrush bg = new SolidBrush(BgCard)) g.FillPath(bg, p);
                    using (Pen border = new Pen(BorderSubtle, 1f)) g.DrawPath(border, p);
                }

                if (_calculating)
                {
                    using (Font f = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold))
                    using (SolidBrush br = new SolidBrush(AccentGold))
                    {
                        DrawCenteredText(g, "正在精确穷举全部公共牌面...", f, br, new Rectangle(0, 0, Width, Height));
                    }
                    return;
                }

                if (_result == null)
                {
                    using (Font f = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular))
                    using (SolidBrush br = new SolidBrush(TextMuted))
                    {
                        DrawCenteredText(g, "请输入或点选两副手牌，立即查看精确胜率与几几开", f, br, new Rectangle(0, 0, Width, Height));
                    }
                    return;
                }

                // 1. Headline: Big "几几开" Ratio + Vernacular badge
                string ratioStr = PokerEngine.FormatJiJiKaiRatio(_result.Equity1Pct, _result.Equity2Pct);
                string colloquial = PokerEngine.FormatJiJiKaiColloquial(_result.Equity1Pct);

                using (Font fRatio = new Font("Microsoft YaHei UI", 22f, FontStyle.Bold))
                using (Font fColl = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold))
                using (Font fHand = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold))
                using (Font fBigPct = new Font("Consolas", 19f, FontStyle.Bold))
                using (Font fSub = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular))
                using (Font fMeta = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular))
                {
                    // Left Player Summary
                    using (SolidBrush bP1 = new SolidBrush(AccentP1))
                    using (SolidBrush bP2 = new SolidBrush(AccentP2))
                    using (SolidBrush bGold = new SolidBrush(AccentGold))
                    using (SolidBrush bText = new SolidBrush(TextPrimary))
                    using (SolidBrush bSec = new SolidBrush(TextSecondary))
                    using (SolidBrush bMuted = new SolidBrush(TextMuted))
                    {
                        // Center Headline: 几几开
                        DrawCenteredText(g, ratioStr, fRatio, bGold, new Rectangle(S(260), S(10), S(392), S(42)));
                        DrawCenteredText(g, colloquial, fColl, bText, new Rectangle(S(260), S(54), S(392), S(24)));

                        // Left Hand 1 Info
                        g.DrawString("手牌 1 · " + _result.Hand1.DisplayName, fHand, bP1, S(24), S(16));
                        g.DrawString(string.Format("{0:0.00}%", _result.Equity1Pct), fBigPct, bText, S(24), S(44));
                        g.DrawString(string.Format("纯胜 {0:0.00}%  |  平局 {1:0.00}%", _result.Win1Pct, _result.TiePct),
                            fSub, bSec, S(24), S(78));

                        // Right Hand 2 Info (right-aligned)
                        StringFormat rightFmt = new StringFormat { Alignment = StringAlignment.Far };
                        g.DrawString(_result.Hand2.DisplayName + " · 手牌 2", fHand, bP2,
                            new RectangleF(S(640), S(16), S(248), S(26)), rightFmt);
                        g.DrawString(string.Format("{0:0.00}%", _result.Equity2Pct), fBigPct, bText,
                            new RectangleF(S(640), S(44), S(248), S(34)), rightFmt);
                        g.DrawString(string.Format("纯胜 {0:0.00}%  |  平局 {1:0.00}%", _result.Win2Pct, _result.TiePct),
                            fSub, bSec, new RectangleF(S(620), S(78), S(268), S(22)), rightFmt);

                        // 2. Visual Equity Split Bar (Y = 108, H = 28)
                        int barX = S(24);
                        int barY = S(108);
                        int barW = Width - S(48);
                        int barH = S(28);

                        int wWin1 = (int)Math.Round(barW * (_result.Win1Pct / 100.0));
                        int wTie = (int)Math.Round(barW * (_result.TiePct / 100.0));
                        if (_result.Ties > 0 && wTie < S(3)) wTie = S(3);
                        int wWin2 = barW - wWin1 - wTie;
                        if (wWin2 < 0) wWin2 = 0;

                        using (GraphicsPath barClip = RoundedRect(new Rectangle(barX, barY, barW, barH), S(7)))
                        {
                            Region oldClip = g.Clip;
                            g.SetClip(barClip);

                            if (wWin1 > 0)
                                g.FillRectangle(bP1, barX, barY, wWin1, barH);
                            if (wTie > 0)
                                g.FillRectangle(bGold, barX + wWin1, barY, wTie, barH);
                            if (wWin2 > 0)
                                g.FillRectangle(bP2, barX + wWin1 + wTie, barY, wWin2 + S(2), barH);

                            g.Clip = oldClip;
                        }

                        // Labels inside bar if wide enough
                        using (Font fBar = new Font("Consolas", 9.5f, FontStyle.Bold))
                        using (SolidBrush bDark = new SolidBrush(Color.FromArgb(15, 23, 42)))
                        {
                            if (wWin1 >= S(70))
                                DrawCenteredText(g, string.Format("{0:0.0}%", _result.Equity1Pct), fBar, bDark,
                                    new Rectangle(barX, barY, wWin1, barH));
                            if (wWin2 >= S(70))
                                DrawCenteredText(g, string.Format("{0:0.0}%", _result.Equity2Pct), fBar, bDark,
                                    new Rectangle(barX + wWin1 + wTie, barY, wWin2, barH));
                        }

                        // 3. Top Winning Hand Categories Breakdown (Y = 148 .. 196)
                        string cat1 = FormatTopCategories(_result.Win1ByCategory, _result.TotalBoards);
                        string cat2 = FormatTopCategories(_result.Win2ByCategory, _result.TotalBoards);

                        g.DrawString("手牌 1 制胜牌型：" + cat1, fMeta, bSec, S(24), S(148));
                        g.DrawString("手牌 2 制胜牌型：" + cat2, fMeta, bSec, S(24), S(170));

                        // 4. Meta line (exact board count & compute time)
                        string meta = string.Format(
                            "精确穷举：{0:N0} 种牌面（{1} 组有效组合，等价归约 {2} 组）· 耗时 {3} ms · 综合权益 = 纯胜率 + 平局率/2",
                            _result.TotalBoards, _result.ValidComboPairs, _result.CanonicalGroups, _result.ElapsedMs);
                        g.DrawString(meta, fMeta, bMuted, S(24), S(197));
                    }
                }
            }

            private static string FormatTopCategories(long[] counts, long totalBoards)
            {
                var items = new List<Tuple<int, double>>();
                for (int i = 8; i >= 0; i--)
                {
                    if (counts[i] > 0)
                    {
                        double pct = counts[i] * 100.0 / totalBoards;
                        if (pct >= 0.1)
                            items.Add(Tuple.Create(i, pct));
                    }
                }
                items.Sort(delegate(Tuple<int, double> a, Tuple<int, double> b)
                {
                    return b.Item2.CompareTo(a.Item2);
                });

                if (items.Count == 0) return "—";
                StringBuilder sb = new StringBuilder();
                int take = Math.Min(5, items.Count);
                for (int i = 0; i < take; i++)
                {
                    if (i > 0) sb.Append("   ");
                    sb.AppendFormat("{0} {1:0.1}%", PokerEngine.CategoryNames[items[i].Item1], items[i].Item2);
                }
                return sb.ToString();
            }
        }

        // =====================================================================
        // Custom Control: Interactive 52-Card Deck Picker (4 Suits x 13 Ranks)
        // =====================================================================
        private class DeckPickerControl : Control
        {
            private readonly float _dpi;
            private readonly HashSet<int> _p1 = new HashSet<int>();
            private readonly HashSet<int> _p2 = new HashSet<int>();
            private int _hoverCard = -1;
            private int _activePlayer = 1;

            public event Action<int> CardClicked;

            public DeckPickerControl(float dpi)
            {
                _dpi = dpi;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
            }

            private int S(int v) { return (int)Math.Round(v * _dpi); }

            public void SetActivePlayer(int p)
            {
                _activePlayer = p;
                Invalidate();
            }

            public void SetSelectedCards(List<int> p1, List<int> p2)
            {
                _p1.Clear();
                _p2.Clear();
                foreach (int c in p1) _p1.Add(c);
                foreach (int c in p2) _p2.Add(c);
                Invalidate();
            }

            private Rectangle GetCardRect(int suit, int rankCol)
            {
                // rankCol 0..12 corresponds to A, K, Q, ..., 2 (rank = 12 - rankCol)
                int leftPad = S(42);
                int topPad = S(34);
                int gapX = S(6);
                int gapY = S(6);
                int cellW = (Width - leftPad - S(16) - gapX * 12) / 13;
                int cellH = (Height - topPad - S(14) - gapY * 3) / 4;

                int x = leftPad + rankCol * (cellW + gapX);
                int y = topPad + suit * (cellH + gapY);
                return new Rectangle(x, y, cellW, cellH);
            }

            private int HitTestCard(Point pt)
            {
                for (int s = 0; s < 4; s++)
                {
                    for (int col = 0; col < 13; col++)
                    {
                        if (GetCardRect(s, col).Contains(pt))
                        {
                            int rank = 12 - col;
                            return PokerEngine.MakeCard(rank, s);
                        }
                    }
                }
                return -1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int hit = HitTestCard(e.Location);
                if (hit != _hoverCard)
                {
                    _hoverCard = hit;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (_hoverCard != -1)
                {
                    _hoverCard = -1;
                    Invalidate();
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                int hit = HitTestCard(e.Location);
                if (hit >= 0 && CardClicked != null)
                {
                    CardClicked(hit);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                using (GraphicsPath bgPath = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), S(10)))
                {
                    using (SolidBrush bg = new SolidBrush(BgCard)) g.FillPath(bg, bgPath);
                    using (Pen pen = new Pen(BorderSubtle, 1f)) g.DrawPath(pen, bgPath);
                }

                // Header bar inside deck picker
                using (Font fHdr = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold))
                using (Font fBadge = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
                using (SolidBrush bSec = new SolidBrush(TextSecondary))
                using (SolidBrush bAct = new SolidBrush(_activePlayer == 1 ? AccentP1 : AccentP2))
                {
                    g.DrawString("52 张扑克选牌区（点击选牌 / 再次点击取消）", fHdr, bSec, S(16), S(9));
                    string targetTxt = _activePlayer == 1 ? "当前正在为【玩家 1】选牌" : "当前正在为【玩家 2】选牌";
                    StringFormat rf = new StringFormat { Alignment = StringAlignment.Far };
                    g.DrawString(targetTxt, fBadge, bAct, new RectangleF(S(500), S(9), Width - S(518), S(20)), rf);
                }

                // Suit row headers
                using (Font fSuitHdr = new Font("Segoe UI Symbol", 14f, FontStyle.Bold))
                using (Font fCard = new Font("Consolas", 10.5f, FontStyle.Bold))
                using (Font fTag = new Font("Consolas", 7.2f, FontStyle.Bold))
                {
                    for (int s = 0; s < 4; s++)
                    {
                        Rectangle firstRect = GetCardRect(s, 0);
                        using (SolidBrush brSuit = new SolidBrush(SuitColorsOnDark[s]))
                        {
                            DrawCenteredText(g, PokerEngine.SuitSymbols[s], fSuitHdr, brSuit,
                                new Rectangle(S(8), firstRect.Y, S(28), firstRect.Height));
                        }

                        for (int col = 0; col < 13; col++)
                        {
                            int rank = 12 - col;
                            int card = PokerEngine.MakeCard(rank, s);
                            Rectangle r = GetCardRect(s, col);

                            bool isP1 = _p1.Contains(card);
                            bool isP2 = _p2.Contains(card);
                            bool isHover = (_hoverCard == card);

                            Color fillCol = BgInput;
                            Color borderCol = BorderSubtle;
                            float borderW = 1f;

                            if (isP1)
                            {
                                fillCol = AccentP1Bg;
                                borderCol = AccentP1;
                                borderW = 2f;
                            }
                            else if (isP2)
                            {
                                fillCol = AccentP2Bg;
                                borderCol = AccentP2;
                                borderW = 2f;
                            }
                            else if (isHover)
                            {
                                fillCol = BgCardHover;
                                borderCol = _activePlayer == 1 ? AccentP1 : AccentP2;
                                borderW = 1.5f;
                            }

                            using (GraphicsPath cp = RoundedRect(r, S(5)))
                            {
                                using (SolidBrush br = new SolidBrush(fillCol)) g.FillPath(br, cp);
                                using (Pen pen = new Pen(borderCol, borderW)) g.DrawPath(pen, cp);
                            }

                            string label = PokerEngine.RankLabels[rank] + PokerEngine.SuitSymbols[s];
                            Rectangle txtRect = (isP1 || isP2) ? new Rectangle(r.X, r.Y + S(4), r.Width, r.Height - S(4)) : r;
                            using (SolidBrush brTxt = new SolidBrush(isP1 || isP2 ? Color.White : SuitColorsOnDark[s]))
                            {
                                DrawCenteredText(g, label, fCard, brTxt, txtRect);
                            }

                            if (isP1 || isP2)
                            {
                                using (SolidBrush brTag = new SolidBrush(isP1 ? AccentP1 : AccentP2))
                                {
                                    g.DrawString(isP1 ? "P1" : "P2", fTag, brTag, r.X + S(3), r.Y + S(1));
                                }
                            }
                        }
                    }
                }
            }
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DrawCenteredText(Graphics g, string text, Font font, Brush brush, Rectangle rect)
        {
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(text, font, brush, rect, sf);
            }
        }
    }
}
