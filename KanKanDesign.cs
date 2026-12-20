// 12/7 C안(계기판) 디자인: 버튼 · 선 아이콘 · 켜기/끄기 토글 · 고르는 칸.
// 모양·수치는 척척 도우미 C안(common-ui\PhoneUi.cs)과 같게 · 색은 칸칸 스킨(ExplorerTheme)에서 가져온다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KanKan
{
    internal enum Kind { Auto, Normal, Primary, Quiet, Danger, On }

    internal static class ButtonHover
    {
        internal const int Duration = 230;
        internal static int Lift(float t) { return t >= 0 && t < .72f ? 1 : 0; }
        internal static int Bounce(float t) { return t < 0 ? 0 : (int)Math.Round(2 * Math.Sin(Math.PI * t)); }

        internal static void Paint(Graphics g, Rectangle bounds, float t, Color ink)
        {
            if (t < 0 || bounds.Width < 8 || bounds.Height < 8) return;
            float fillWidth = (float)(bounds.Width * Fx.Ease(t));
            var state = g.Save();
            using (var path = RoundedChrome.Path(bounds, 5))
            using (var fill = new SolidBrush(Color.FromArgb(22, ink)))
            using (var line = new SolidBrush(Color.FromArgb(145, ink)))
            {
                g.SetClip(path, CombineMode.Intersect);
                g.FillEllipse(fill, bounds.Left - bounds.Width / 2f, bounds.Top - bounds.Height / 2f,
                    bounds.Width / 2f + fillWidth, bounds.Height * 2);
                g.FillRectangle(line, bounds.Left + 4, bounds.Bottom - 2, (bounds.Width - 8) * (float)Fx.Ease(t), 1);
            }
            g.Restore(state);
        }
    }

    internal sealed class HoverToolButton : ToolStripButton
    {
        private readonly FxRun run = new FxRun();
        private float progress = -1;
        internal float HoverProgress { get { return Enabled && !Pressed && Fx.Allowed ? progress : -1; } }

        internal HoverToolButton(string text) : base(text) { }
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Enabled || !Fx.Allowed) return;
            run.Start(Owner, ButtonHover.Duration, t => { progress = (float)t; Invalidate(); },
                delegate { progress = -1; Invalidate(); });
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            run.Stop();
            progress = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }
        protected override void Dispose(bool disposing) { if (disposing) run.Dispose(); base.Dispose(disposing); }
    }

    internal static class TransferVisual
    {
        internal static readonly Color Accent = Color.FromArgb(0x0e, 0x7c, 0x86);
    }

    internal static class CButton
    {
        private static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        private static bool High { get { return SystemInformation.HighContrast; } }

        // 어두운 스킨의 단추 바탕 = 그 스킨의 도구줄 색을 조금 밝게(스킨마다 색이 따라감)
        private static Color Lift(double level) { return SkinPalette.Mix(ExplorerTheme.Palette.Toolbar, Color.White, level); }

        // 밝은 강조색(노랑·연두·민트 등) 위에서는 어두운 글자가 더 잘 보여요(기존 어두운 강조색은 흰색 그대로)
        private static Color BestInk(Color back)
        {
            Color darkInk = C(17, 17, 17);
            return ExplorerTheme.Contrast(Color.White, back) >= ExplorerTheme.Contrast(darkInk, back) ? Color.White : darkInk;
        }

        // 한 상태(쉼·올림·누름·못 누름)의 바탕·글·아이콘 색
        internal static void Tones(Kind kind, bool hover, bool down, bool enabled, out Color fill, out Color ink, out Color icon)
        {
            if (High)
            {
                bool lit = enabled && (hover || down);
                fill = lit ? SystemColors.Highlight : SystemColors.Control;
                ink = !enabled ? SystemColors.GrayText : lit ? SystemColors.HighlightText : SystemColors.ControlText;
                icon = ink; return;
            }
            bool dark = ExplorerTheme.IsDark;
            if (!enabled)
            {
                fill = dark ? Lift(0.02) : C(236, 238, 241);
                ink = dark ? C(140, 149, 162) : C(98, 108, 122);
                icon = ink; return;
            }
            Color accent = ExplorerTheme.Palette.Accent, text = dark ? Color.White : ExplorerTheme.Text;
            switch (kind)
            {
                case Kind.Primary: fill = hover ? SkinPalette.Mix(accent, Color.White, 0.04) : accent; ink = BestInk(fill); break;
                case Kind.Danger: fill = hover ? C(200, 69, 63) : C(189, 59, 54); ink = Color.White; break;
                case Kind.Quiet: fill = dark ? Lift(hover ? 0.12 : 0.05) : (hover ? C(222, 227, 233) : C(235, 238, 242)); ink = text; break;
                case Kind.On: fill = dark ? SkinPalette.Mix(ExplorerTheme.Palette.Toolbar, accent, hover ? 0.75 : 0.60) : (hover ? C(191, 225, 228) : C(207, 232, 234)); ink = dark ? BestInk(fill) : text;
                    if (dark) fill = SkinPalette.EnsureContrast(fill, ink, ink == Color.White ? Color.Black : Color.White, 4.55);   // 중간 밝기 색은 두 글자색 다 4.5가 안 될 수 있음
                    break;
                default: fill = dark ? Lift(hover ? 0.18 : 0.11) : (hover ? C(211, 217, 225) : C(224, 229, 235)); ink = text; break;
            }
            icon = kind == Kind.Primary || kind == Kind.Danger ? SkinPalette.Mix(fill, ink, 0.78) : (kind == Kind.On && dark ? ink : ExplorerTheme.Mark);
            if (down) fill = SkinPalette.Mix(fill, Color.Black, 0.16);
        }

        private const TextFormatFlags Measure = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        private static int Side(Font font) { return Math.Max(12, Math.Min(24, (int)Math.Round(font.Height * 0.85))); }

        // [아이콘 + 간격 + 글] 을 가운데(또는 왼쪽)에. 좁으면 아이콘을 빼고, 그래도 좁으면 보통 굵기, 마지막에 말줄임.
        internal static void Draw(Graphics g, Size size, Color back, Color fill, Color ink, Color iconInk, string text, Font font,
            string icon, bool down, bool focused, bool onLine, bool whiteFocus, bool left, float sheen, int sheenAlpha)
        {
            g.Clear(back);
            if (size.Width <= 0 || size.Height <= 0) return;   // 크기 0이면 둥근 길·그라데이션 붓이 예외를 냄
            var smooth = g.SmoothingMode; var offset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            int radius = Math.Max(2, size.Height / 4);
            var all = new Rectangle(0, 0, size.Width, size.Height);
            int lift = ButtonHover.Lift(sheen);
            var body = new Rectangle(0, 0, size.Width, Math.Max(1, size.Height - lift));
            using (var path = RoundedChrome.Path(body, radius))
            using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
            if (!High) ButtonHover.Paint(g, body, sheen, ink);
            // 빛 스침: 20px 흰 띠를 왼쪽 밖에서 오른쪽 밖으로(sheen 0→1). 둥근 모양 그대로 칠해 모서리가 안 깨져요.
            bool band = sheen >= 0f && sheen < 1f && !High;
            float at = -20f + (size.Width + 40f) * sheen;
            if (band)
            {
                float whole = size.Width + 80f;
                using (var path = RoundedChrome.Path(all, radius))
                using (var brush = new LinearGradientBrush(new RectangleF(-40, 0, whole, size.Height), Color.Transparent, Color.Transparent, 20f))
                {
                    Color none = Color.FromArgb(0, Color.White), lit = Color.FromArgb(sheenAlpha, Color.White);
                    brush.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { none, none, lit, lit, none, none },
                        Positions = new[] { 0f, (at + 30f) / whole, (at + 32f) / whole, (at + 48f) / whole, (at + 50f) / whole, 1f }
                    };
                    g.FillPath(brush, path);
                }
            }
            if (High)
                using (var pen = new Pen(SystemColors.WindowFrame))
                    RoundedChrome.Stroke(g, pen, new Rectangle(0, 0, size.Width - 1, size.Height - 1), radius);
            if (focused)
                using (var pen = new Pen(whiteFocus ? ink : ExplorerTheme.Mark, 2f))
                    RoundedChrome.Stroke(g, pen, new Rectangle(1, 1, size.Width - 2, size.Height - 2), radius);
            g.SmoothingMode = smooth; g.PixelOffsetMode = offset;

            int shift = down ? 1 : -lift;
            text = text ?? "";
            using (var bold = new Font(font, FontStyle.Bold))
            {
                Font use = bold;
                int tw = text.Length == 0 ? 0 : TextRenderer.MeasureText(g, text, use, Size.Empty, Measure).Width;
                int side = Side(font);
                int gap = text.Length > 0 ? Math.Max(4, side / 2 - 1) : 0;
                bool show = Icons.Has(icon) && (text.Length == 0 || side + gap + tw <= size.Width - 10);
                if (!show && tw > size.Width - 8) { use = font; tw = TextRenderer.MeasureText(g, text, use, Size.Empty, Measure).Width; }
                int total = (show ? side + gap : 0) + tw;
                int x = left ? 12 : Math.Max(3, (size.Width - total) / 2);
                if (text.Length == 0) x = (size.Width - side) / 2;
                if (show)
                {
                    Icons.Draw(g, icon, band && Math.Abs(at - (x + side / 2f)) < 10 + side / 2f ? Color.White : iconInk, x,
                        (size.Height - side) / 2f + shift - ButtonHover.Bounce(sheen), side);
                    x += side + gap;
                }
                if (text.Length > 0)
                    TextRenderer.DrawText(g, text, use, new Rectangle(x, shift, Math.Max(1, Math.Min(tw + 2, size.Width - x - 1)), size.Height), ink,
                        Measure | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }
            if (onLine)
                using (var brush = new SolidBrush(High ? ink : ExplorerTheme.Mark))
                    g.FillRectangle(brush, (size.Width - 14) / 2, size.Height - 4, 14, 2);
        }

        // 아이콘까지 다 보이려면 필요한 폭
        internal static int WantWidth(string text, Font font, string icon)
        {
            using (var bold = new Font(font, FontStyle.Bold))
            {
                int tw = TextRenderer.MeasureText(text ?? "", bold, Size.Empty, Measure).Width;
                int side = Side(font);
                return tw + (Icons.Has(icon) ? side + Math.Max(4, side / 2 - 1) : 0) + 20;
            }
        }
    }

    // C안 선 아이콘: 16칸 · 선 1.5 · 둥근 끝 · 선/네모/동그라미만 (글꼴·그림 파일 없음) · l=이은 선 p=닫힌 선 r=네모 c=동그라미 d=채운 동그라미 f=채운 네모
    internal static class Icons
    {
        private static readonly Dictionary<string, string> data = new Dictionary<string, string>
        {
            { "save", "p 2.5 2.5 11 2.5 13.5 5 13.5 13.5 2.5 13.5;r 5 9 6 4.5;l 5.5 2.5 5.5 5.5 9.5 5.5 9.5 2.5" },
            { "cancel", "c 8 8 5.5;l 4.1 4.1 11.9 11.9" },
            { "trash", "l 2.5 4.5 13.5 4.5;l 6 4.5 6 2.5 10 2.5 10 4.5;l 4 4.5 4.5 13.5 11.5 13.5 12 4.5;l 6.5 7 6.5 11;l 9.5 7 9.5 11" },
            { "search", "c 7 7 4.2;l 10.1 10.1 13.5 13.5" },
            { "eye", "p 1.5 8 4.5 4.8 8 3.8 11.5 4.8 14.5 8 11.5 11.2 8 12.2 4.5 11.2;c 8 8 2" },
            { "folder", "l 2 12.5 2 3.5 6 3.5 7.5 5.5 12.5 5.5 12.5 7.5;p 2 13 4.5 7.5 15 7.5 12.5 13" },
            { "copypath", "r 5.5 5.5 8 8.5;l 5.5 11 2.5 11 2.5 2 10.5 2 10.5 5.5;l 10.5 8 8.5 11.5" },
            { "stop", "f 4 4 8 8" },
            { "play", "p 5 3 13 8 5 13" },
            { "gear", "c 8 8 2.2;c 8 8 4.8;l 8 1.2 8 3.2;l 8 12.8 8 14.8;l 1.2 8 3.2 8;l 12.8 8 14.8 8;l 3.2 3.2 4.6 4.6;l 11.4 11.4 12.8 12.8;l 12.8 3.2 11.4 4.6;l 4.6 11.4 3.2 12.8" },
            { "close", "l 4 4 12 12;l 12 4 4 12" },
            { "plus", "l 8 3 8 13;l 3 8 13 8" },
            { "edit", "p 2.5 13.5 3.5 10 10.5 3 13 5.5 6 12.5;l 9 4.5 11.5 7" },
            { "dup", "r 5.5 5.5 8 8;l 3 10.5 2.5 10.5 2.5 2.5 10.5 2.5 10.5 3" },
            { "open", "l 7 3 3 3 3 13 13 13 13 9;l 9.5 2.5 13.5 2.5 13.5 6.5;l 13.5 2.5 8 8" },
            { "undo", "l 5.5 3 2.5 6 5.5 9;l 2.5 6 10.5 6 13 8 13 10.5 10.5 13 7 13" },
            { "check", "l 3 8.5 6.5 12 13 4.5" },
            { "up", "l 8 13 8 3.5;l 4 7.5 8 3.5 12 7.5" },
            { "down", "l 8 3 8 12.5;l 4 8.5 8 12.5 12 8.5" },
            { "back", "l 13 8 3.5 8;l 7.5 4 3.5 8 7.5 12" },
            // 칸칸에서만 쓰는 것(같은 선 규칙)
            { "forward", "l 3 8 12.5 8;l 8.5 4 12.5 8 8.5 12" },
            { "minus", "l 3 8 13 8" },
            { "fit", "l 2.5 5.5 2.5 2.5 5.5 2.5;l 10.5 2.5 13.5 2.5 13.5 5.5;l 13.5 10.5 13.5 13.5 10.5 13.5;l 5.5 13.5 2.5 13.5 2.5 10.5;r 5.5 5.5 5 5" },
            { "move", "l 8 2 8 14;l 2 8 14 8;l 6 4 8 2 10 4;l 6 12 8 14 10 12;l 4 6 2 8 4 10;l 12 6 14 8 12 10" },
            { "sort", "l 3 4 13 4;l 3 8 10.5 8;l 3 12 7.5 12" },
            { "more", "d 3.5 8 1.3;d 8 8 1.3;d 12.5 8 1.3" },
            { "star", "p 8 2 9.8 5.9 14 6.4 10.9 9.3 11.8 13.5 8 11.4 4.2 13.5 5.1 9.3 2 6.4 6.2 5.9" }
        };

        internal static bool Has(string id) { return !String.IsNullOrEmpty(id) && data.ContainsKey(id); }

        internal static void Draw(Graphics g, string id, Color color, float x, float y, float side)
        {
            if (!Has(id) || side <= 0) return;
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(x, y); g.ScaleTransform(side / 16f, side / 16f);
            using (var pen = new Pen(color, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
                foreach (string part in data[id].Split(';'))
                {
                    string[] t = part.Split(' ');
                    var v = new float[t.Length - 1];
                    for (int i = 0; i < v.Length; i++) v[i] = float.Parse(t[i + 1], System.Globalization.CultureInfo.InvariantCulture);
                    if (t[0] == "l" || t[0] == "p")
                    {
                        var points = new PointF[v.Length / 2];
                        for (int i = 0; i < points.Length; i++) points[i] = new PointF(v[i * 2], v[i * 2 + 1]);
                        if (t[0] == "p") g.DrawPolygon(pen, points); else g.DrawLines(pen, points);
                    }
                    else if (t[0] == "r") g.DrawRectangle(pen, v[0], v[1], v[2], v[3]);
                    else if (t[0] == "f") g.FillRectangle(brush, v[0], v[1], v[2], v[3]);
                    else if (t[0] == "c") g.DrawEllipse(pen, v[0] - v[2], v[1] - v[2], v[2] * 2, v[2] * 2);
                    else g.FillEllipse(brush, v[0] - v[2], v[1] - v[2], v[2] * 2, v[2] * 2);
                }
            g.Restore(state);
        }

        // 버튼 글 → 아이콘 이름("" = 없음). 앞에 있는 줄이 먼저예요.
        private static readonly string[][] words =
        {
            new[] { "star", "즐겨찾기" }, new[] { "folder", "폴더" }, new[] { "undo", "되돌리", "되살리" }, new[] { "copypath", "경로 복사" },
            new[] { "dup", "복제", "복사" }, new[] { "trash", "지우", "비우" }, new[] { "stop", "멈춤", "멈추", "정지" },
            new[] { "gear", "설정", "옵션" }, new[] { "edit", "고치", "편집", "바꾸" },
            new[] { "eye", "미리 보기", "미리보기" }, new[] { "search", "검색", "찾기" },
            new[] { "plus", "추가", "새로", "넣기" }, new[] { "play", "실행", "재생" }, new[] { "save", "저장" },
            new[] { "cancel", "취소", "그만두" }, new[] { "close", "닫기" }, new[] { "open", "열기" },
            new[] { "up", "위로" }, new[] { "down", "아래로" }, new[] { "check", "확인", "적용", "켜기" }
        };

        internal static string For(string text)
        {
            string t = text ?? "";
            foreach (var row in words)
                for (int i = 1; i < row.Length; i++)
                    if (t.IndexOf(row[i], StringComparison.Ordinal) >= 0) return row[0];
            return "";
        }
    }

    // 켜기·끄기 토글(체크 상자와 똑같이 동작 · 글은 왼쪽, 손잡이는 오른쪽) — 척척 ToggleBox 와 같은 모양
    internal sealed class ToggleSwitch : CheckBox
    {
        private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        private float knob = -1f;               // 움직이는 중의 손잡이 위치 0~1
        private FxRun run;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        private int Track { get { return Math.Max(18, Font.Height); } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int track = Track * 2 + 16;
            return new Size(TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width + track, Math.Max(Track + 8, Font.Height + 8));
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            if (Visible && IsHandleCreated)
            {
                if (run == null) run = new FxRun();
                float from = Checked ? 0f : 1f, to = Checked ? 1f : 0f;
                run.Start(this, 150, t => { knob = from + (to - from) * (float)Fx.Ease(t); Invalidate(); }, delegate { knob = -1f; Invalidate(); });
            }
            Invalidate();
            base.OnCheckedChanged(e);
        }

        protected override void Dispose(bool disposing) { if (disposing && run != null) run.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool high = SystemInformation.HighContrast;
            g.Clear(high ? SystemColors.Control : BackColor);
            int h = Track, w = h * 2, x = ClientSize.Width - w - 4, y = Math.Max(0, (ClientSize.Height - h) / 2);
            float t = knob >= 0 ? knob : Checked ? 1f : 0f;
            Color off = ExplorerTheme.IsDark ? Color.FromArgb(70, 78, 92) : Color.FromArgb(176, 184, 194);
            Color track = high ? (Checked ? SystemColors.Highlight : SystemColors.ControlDark) : Fx.Blend(off, ExplorerTheme.Palette.Accent, t);
            if (!Enabled) track = SkinPalette.Mix(track, ExplorerTheme.Surface, 0.55);
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(track)) RoundedChrome.Fill(g, brush, new Rectangle(x, y, w, h), h / 2);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color knobInk = !Enabled ? ExplorerTheme.MutedText
                : high ? SystemColors.HighlightText
                : Checked && ExplorerTheme.Contrast(Color.FromArgb(17, 17, 17), track) > ExplorerTheme.Contrast(Color.White, track) ? Color.FromArgb(17, 17, 17)
                : Color.White;
            using (var brush = new SolidBrush(knobInk))
                g.FillEllipse(brush, x + 3 + (w - h) * t, y + 3, h - 6, h - 6);
            g.SmoothingMode = smooth;
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(ExplorerTheme.Mark, 2f)) RoundedChrome.Stroke(g, pen, new Rectangle(x - 3, Math.Max(0, y - 2), w + 6, h + 4), h / 2 + 2);
            Color ink = high ? SystemColors.ControlText : Enabled ? ForeColor : ExplorerTheme.MutedText;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Math.Max(10, x - 12), ClientSize.Height), ink, Wrap | TextFormatFlags.VerticalCenter);
        }
    }

    // 고르는 칸: 몇 개 중 하나만 고를 때(2~3개). 속은 Windows 라디오 단추라 ←→ 키·화면 읽기가 그대로 된다.
    internal sealed class SegmentButton : RadioButton
    {
        private bool hover;

        public SegmentButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            Kind kind = Checked ? Kind.On : Kind.Quiet;
            Color fill, ink, icon;
            CButton.Tones(kind, hover, false, Enabled, out fill, out ink, out icon);
            CButton.Draw(e.Graphics, ClientSize, Parent != null ? Parent.BackColor : ExplorerTheme.Surface, fill, ink, icon, Text, Font, "",
                false, Focused && ShowFocusCues, Checked, Checked, false, -1f, 0);
        }
    }

    // 화면에서 쓰는 둥근 버튼. Text 는 그대로 두고(화면 읽기·시험이 씀) 그릴 때만 앞의 화살표·＋ 를 아이콘으로 바꾼다.
    internal sealed class RoundedButton : Button
    {
        private Kind kind;
        private string icon;                      // null = 글에서 고름 · "" = 없음
        private bool iconOnly, hover, down;
        private float sheen = -1f;
        private int sheenAt;
        private FxRun run;
        private Color ink = Color.Empty;

        internal Kind Kind
        {
            get { return kind != Kind.Auto ? kind : DialogResult == DialogResult.OK ? Kind.Primary : Kind.Normal; }
            set { kind = value; Invalidate(); }
        }
        internal string Icon { get { return icon ?? Icons.For(L.Ko(Text)); } set { icon = value; Invalidate(); } }   // 영어 화면에서도 한국어 낱말로 고름
        internal bool IconOnly { get { return iconOnly; } set { iconOnly = value; Invalidate(); } }
        internal Color Ink { get { return ink; } set { ink = value; Invalidate(); } }   // 태그 색처럼 글 색이 뜻인 단추만

        public RoundedButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        }

        private string Label
        {
            get
            {
                string t = Text ?? "";
                if (iconOnly) return "";
                if (Icons.Has(Icon))
                    foreach (string mark in new[] { "+ ", "↑ ", "→ ", "▲ ", "▼ " })
                        if (t.StartsWith(mark, StringComparison.Ordinal)) return t.Substring(mark.Length);
                return t;
            }
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int width = CButton.WantWidth(Label, Font, Icon) + Padding.Horizontal;
            return new Size(Math.Max(MinimumSize.Width, width), Math.Max(MinimumSize.Height, Font.Height + 12));
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true; Invalidate();
            Sweep();
            base.OnMouseEnter(e);
        }

        // 올렸을 때 빛이 한 번 스침(0.24초). 위험 버튼·못 누르는 버튼은 없음 · 0.6초 안에 다시 안 함
        private void Sweep()
        {
            int now = Environment.TickCount;
            if (!Enabled || Kind == Kind.Danger || !Fx.Allowed || (sheenAt != 0 && unchecked(now - sheenAt) < 600)) return;
            sheenAt = now == 0 ? 1 : now;
            if (run == null) run = new FxRun();
            run.Start(this, ButtonHover.Duration, t => { sheen = (float)t; Invalidate(); }, delegate { sheen = -1f; Invalidate(); });
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (run != null) run.Stop();
            sheen = -1;
            hover = false; down = false; Invalidate();
            base.OnMouseLeave(e);
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { down = true; Invalidate(); } base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (down) { down = false; Invalidate(); } base.OnKeyUp(e); }

        protected override void Dispose(bool disposing) { if (disposing && run != null) run.Dispose(); base.Dispose(disposing); }

        private Color Back
        {
            get
            {
                Control p = Parent;
                while (p != null && p.BackColor.A < 255) p = p.Parent;
                return p != null ? p.BackColor : ExplorerTheme.Surface;
            }
        }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            Kind k = Kind;
            Color fill, text, mark;
            CButton.Tones(k, hover, down, Enabled, out fill, out text, out mark);
            if (!ink.IsEmpty && Enabled && !SystemInformation.HighContrast) text = ink;
            CButton.Draw(e.Graphics, ClientSize, Back, fill, text, mark, Label, Font, Icon, down && Enabled, Focused && ShowFocusCues,
                k == Kind.On, k == Kind.Primary || k == Kind.On || k == Kind.Danger,
                TextAlign == ContentAlignment.MiddleLeft, sheen, k == Kind.Primary ? 60 : 40);
        }
    }
}
