// 12/15 스킨 고르기 카드: 펼침 목록 대신 스킨마다 작은 미리보기 + 이름 + 한 줄 설명.
// 속은 Windows 라디오 단추라 방향키·화면 읽기가 그대로 돼요. 쓰는 곳은 SkinDialog(KanKan.cs).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed class SkinPicker : Panel
    {
        // SkinSettings.Presets 와 같은 순서 · 같은 개수(시험이 확인)
        // 한 줄 설명은 모두 "바탕 느낌 · ○○ 강조" 한 가지 꼴(12/15 디자인 점검 3번)
        internal static readonly string[] Concepts = {
            L.T("깔끔한 흰색 · 청록 강조"), L.T("차분한 청회색 · 파랑 강조"), L.T("따뜻한 크림색 · 커피 갈색 강조"),
            L.T("어두운 남보라 · 보라 네온 강조"), L.T("연한 풀빛 · 초록 강조"), L.T("짙은 먹색 · 푸른 강조"),
            L.T("깊은 바다색 · 밝은 청록 강조"), L.T("따뜻한 살구색 · 흙빛 주황 강조"), L.T("연분홍 · 장밋빛 강조"),
            L.T("누런 종이색 · 남색 강조"), L.T("연한 보랏빛 · 보라 강조"), L.T("밝은 노랑 · 겨자색 강조"),
            L.T("시원한 민트 · 에메랄드 강조"), L.T("짙은 자주 · 분홍 강조"), L.T("어두운 초록 · 연두 강조"),
            L.T("포근한 귤빛 · 진한 주황 강조"), L.T("맑은 하늘색 · 파랑 강조"), L.T("상큼한 연분홍 · 체리 빨강 강조"),
            L.T("따뜻한 모래색 · 진한 갈색 강조"), L.T("부드러운 올리브 · 바다 파랑 강조"), L.T("순백색 · 파랑 강조"),
            L.T("비 갠 회청색 · 주황 강조"), L.T("깊은 밤하늘 · 오로라 초록 강조"), L.T("짙은 원목색 · 황동 금빛 강조"),
            L.T("순검정 · 선명한 노랑 강조"), L.T("깊은 코발트 · 하늘빛 강조"), L.T("어두운 현무암 · 용암 주황 강조"),
            L.T("어두운 풀숲 · 반딧불 연두 강조"), L.T("짙은 자두빛 · 화사한 분홍 강조"), L.T("차분한 강철색 · 주황 강조"),
            L.T("서늘한 빙하빛 · 피오르드 강조"), L.T("딸기우유 분홍 · 진분홍 강조"), L.T("상큼한 레몬빛 · 민트 초록 강조"),
            L.T("향긋한 라일락 · 진보라 강조"), L.T("눈부신 흰 파랑 · 에게해 강조"), L.T("저녁 보라빛 · 서울 노을 강조"),
            L.T("흑요석 검정 · 다이아 하늘 강조"), L.T("밤하늘 남색 · 은하수 별빛 강조"), L.T("깊은 장미빛 흑갈 · 로즈골드 강조"),
            L.T("깊은 차콜 검정 · 모노 회색 강조"),
            L.T("4칸 맑은 회색 · 먹빛 남색 강조"), L.T("4칸 맑은 회색 · 흙빛 주황 강조"), L.T("4칸 맑은 회색 · 이끼 초록 강조"),
            L.T("4칸 어두운 화면 · 청록 강조"), L.T("4칸 어두운 화면 · 먹빛 남색 강조"), L.T("4칸 어두운 화면 · 흙빛 주황 강조"), L.T("4칸 어두운 화면 · 이끼 초록 강조")
        };

        // 움직이는 스킨의 움직임 안내(설명 꼴을 맞추느라 카드 대신 마우스 올림 풍선에 보여요)
        internal static string MotionNote(int preset)
        {
            switch (preset)
            {
                case 16: return L.T("움직임: 구름이 흘러요");
                case 20: return L.T("움직임: 무지개 띠가 흘러요");
                case 21: return L.T("움직임: 무지개가 떠올라요");
                case 22: return L.T("움직임: 오로라가 일렁여요");
                case 26: return L.T("움직임: 용암 빛이 맥박처럼 뛰어요");
                case 27: return L.T("움직임: 반딧불이 떠다녀요");
                default: return null;
            }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);

        internal readonly SkinCard[] Cards = new SkinCard[SkinSettings.Presets.Length];
        private readonly ToolTip tip = new ToolTip { AutoPopDelay = 20000, InitialDelay = 400 };
        private int selected;
        internal event EventHandler SelectedIndexChanged;

        // columns 칸으로 늘어놓음. 카드 높이는 글꼴(배율·글자 크기)에 맞춰 늘어남
        internal SkinPicker(int current, int columns, int cardWidth, float scale, Font font)
        {
            AutoScroll = true;
            DoubleBuffered = true;
            AccessibleName = L.T("스킨");
            AccessibleRole = AccessibleRole.Grouping;
            Font = font;
            int gap = 8, pad = SkinCard.Pad, thumb = (int)(56 * scale);
            int lines = Concepts.Max(c => TextRenderer.MeasureText(c, font, new Size(cardWidth - pad * 2, 0), SkinCard.Wrap).Height);
            int height = pad + thumb + 4 + (font.Height + 2) + lines + pad;
            for (int i = 0; i < Cards.Length; i++)
            {
                var card = new SkinCard(i, thumb) { Font = font };
                card.SetBounds((i % columns) * (cardWidth + gap), (i / columns) * (height + gap), cardWidth, height);
                string motion = MotionNote(i);
                string background = SkinBackgroundMotion.Help(i);
                tip.SetToolTip(card, SkinSettings.Presets[i] + "\n" + Concepts[i] + (motion != null ? "\n" + motion : "") +
                    (background != null ? "\n" + background : "") + "\n" + L.T("눌러서 고른 뒤 [저장]하면 바뀌어요."));
                Cards[i] = card;
            }
            selected = current >= 0 && current < Cards.Length ? current : 0;
            Cards[selected].Checked = true;
            foreach (SkinCard card in Cards)
            {
                card.CheckedChanged += (s, e) =>
                {
                    var one = (SkinCard)s;
                    one.Recolor();
                    if (!one.Checked || one.Preset == selected) return;
                    selected = one.Preset;
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                };
                Controls.Add(card);
            }
        }

        internal int SelectedIndex
        {
            get { return selected; }
            set { Cards[value].Checked = true; }
        }

        // 고른 카드가 보이게 굴림(창을 열 때)
        internal void Reveal()
        {
            SkinCard card = Cards[selected];
            int top = card.Top - AutoScrollPosition.Y;
            AutoScrollPosition = new Point(0, Math.Max(0, top - (ClientSize.Height - card.Height) / 2));
        }

        // 반쯤 보이는 카드를 마우스로 누를 때 목록이 먼저 움직여 클릭이 빗나가지 않게(키보드로 옮길 땐 따라감)
        protected override Point ScrollToControl(Control activeControl)
        {
            return Control.MouseButtons != MouseButtons.None ? DisplayRectangle.Location : base.ScrollToControl(activeControl);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (ExplorerTheme.IsDark && !SystemInformation.HighContrast) try { SetWindowTheme(Handle, "DarkMode_Explorer", null); } catch { }
        }

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class SkinCard : RadioButton
    {
        internal const int Pad = 8;
        internal const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        internal readonly int Preset;
        private readonly SkinPalette look;   // 이 스킨의 색(미리보기 그림용)
        private readonly int thumb;
        private bool hover;

        internal SkinCard(int preset, int thumbHeight)
        {
            Preset = preset;
            thumb = thumbHeight;
            look = new SkinPalette(new SkinSettings { Preset = preset });
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            Cursor = Cursors.Hand;
            Text = SkinSettings.Presets[preset];
            AccessibleName = Text;
            AccessibleDescription = SkinPicker.Concepts[preset];
            Recolor();
        }

        // 카드 바탕·글자색은 지금 쓰는 스킨을 따름. 고른 카드는 '선택한 탭' 색
        internal void Recolor()
        {
            BackColor = Checked ? ExplorerTheme.Tab : ExplorerTheme.Field;
            ForeColor = ExplorerTheme.Text;
            Invalidate();
        }

        internal Color NoteInk { get { return ExplorerTheme.SubInk(BackColor); } }
        internal string NumberText { get { return (Preset + 1) + " / " + SkinSettings.Presets.Length; } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e.Graphics); }); }

        private void PaintBody(Graphics g)
        {
            bool high = SystemInformation.HighContrast;
            g.Clear(Parent != null ? Parent.BackColor : ExplorerTheme.Surface);
            var all = new Rectangle(0, 0, Width - 1, Height - 1);
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(BackColor)) RoundedChrome.Fill(g, fill, all, 8);
            using (var edge = new Pen(Checked || hover ? ExplorerTheme.Mark : ExplorerTheme.Divider, Checked ? 3f : 1f))
                RoundedChrome.Stroke(g, edge, Checked ? Rectangle.Inflate(all, -1, -1) : all, 8);
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(ExplorerTheme.Text, 1f) { DashStyle = DashStyle.Dot })
                    RoundedChrome.Stroke(g, pen, Rectangle.Inflate(all, -4, -4), 6);
            g.SmoothingMode = smooth;

            var shot = new Rectangle(Pad, Pad, Width - Pad * 2, thumb);
            DrawThumb(g, shot, high);

            using (var bold = new Font(Font, FontStyle.Bold))
            {
                // 870: 스킨 번호 딱지 "12 / 40"(스킨 카드 우측 상단 표시) · 어두운 반투명 바탕+흰 글자라 어느 스킨에서도 읽힘
                string number = NumberText;
                Size size = TextRenderer.MeasureText(number, bold, Size.Empty, TextFormatFlags.NoPadding);
                var badge = new Rectangle(shot.Right - size.Width - 12, shot.Top + 3, size.Width + 8, size.Height + 2);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var back = new SolidBrush(high ? SystemColors.WindowText : Color.FromArgb(225, 20, 24, 30))) RoundedChrome.Fill(g, back, badge, badge.Height / 2);
                g.SmoothingMode = smooth;
                TextRenderer.DrawText(g, number, bold, badge, high ? SystemColors.Window : Color.White,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                int y = shot.Bottom + 4;
                string name = (Checked ? "✓ " : "") + Text;
                TextRenderer.DrawText(g, name, bold, new Rectangle(Pad, y, Width - Pad * 2, Font.Height + 2), ForeColor,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                y += Font.Height + 2;
                TextRenderer.DrawText(g, SkinPicker.Concepts[Preset], Font, new Rectangle(Pad, y, Width - Pad * 2, Height - y - 4), NoteInk, Wrap);
            }
        }

        // 작은 칸칸 화면: 윗줄 · 왼쪽 목록 · 고른 탭 · 파일 줄(번갈아) · 고른 줄
        private void DrawThumb(Graphics g, Rectangle r, bool high)
        {
            Color surface = high ? SystemColors.Window : look.Surface, bar = high ? SystemColors.Control : look.Toolbar;
            Color text = high ? SystemColors.WindowText : look.Text, muted = high ? SystemColors.WindowText : look.Muted;
            Color line = high ? SystemColors.WindowFrame : look.Divider, accent = high ? SystemColors.Highlight : look.Accent;
            Color mark = high ? SystemColors.Highlight : look.Mark, tabFill = high ? SystemColors.Window : look.Tab;
            Color field = high ? SystemColors.Window : look.Field, picked = high ? SystemColors.Highlight : look.Hover;
            Action<Color, int, int, int, int> box = (color, x, y, w, h) => { using (var brush = new SolidBrush(color)) g.FillRectangle(brush, r.X + x, r.Y + y, w, h); };

            int top = r.Height / 4, side = r.Width / 4, tabH = r.Height / 5;
            box(surface, 0, 0, r.Width, r.Height);
            box(bar, 0, 0, r.Width, top);
            box(accent, r.Width - 34, 3, 28, top - 6);                       // 강조색 단추
            for (int i = 0; i < 3; i++) box(muted, 8 + i * 14, top / 2 - 2, 9, 4);
            box(line, 0, top, r.Width, 1);
            box(line, side, top, 1, r.Height - top);
            for (int i = 0; i < 3; i++)                                      // 왼쪽 폴더 목록
            {
                int y = top + 6 + i * (r.Height - top - 8) / 3;
                box(mark, 6, y, 6, 5);
                box(muted, 16, y + 1, side - 22, 3);
            }
            box(tabFill, side + 5, top + 3, r.Width / 3, tabH);
            box(mark, side + 5, top + 3 + tabH - 2, r.Width / 3, 2);
            box(text, side + 10, top + 3 + tabH / 2 - 2, r.Width / 3 - 18, 3);
            int rows = top + tabH + 6, rowH = Math.Max(5, (r.Height - rows - 2) / 3);
            for (int i = 0; i < 3; i++)                                      // 파일 줄
            {
                int y = rows + i * rowH;
                box(i == 1 ? picked : i == 0 ? field : surface, side + 3, y, r.Width - side - 5, rowH);
                box(accent, side + 8, y + rowH / 2 - 2, 5, 4);
                box(text, side + 18, y + rowH / 2 - 1, (r.Width - side) / (2 + i), 3);
                box(muted, r.Width - 34, y + rowH / 2 - 1, 24, 2);
            }
            SkinMotion.PaintCardAccent(g, r, Preset);
            using (var pen = new Pen(line)) g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
        }
    }
}
