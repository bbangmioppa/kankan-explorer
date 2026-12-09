// 폰 앱 느낌 공통 UI 조각 - 척척 도우미와 칸칸 탐색기가 같이 써요.
// 한 곳만 고치면 두 프로그램이 같이 바뀌어요. (C# 5 / .NET Framework 4, 외부 라이브러리 없음)
// 빌드: 각 프로그램 build.bat 이 ..\common-ui\PhoneUi.cs 를 함께 넣어서 만들어요.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PhoneUi
{
    // ───── 공통 규칙: 색 · 글자 크기 · 둥근 모서리 ─────
    public static class Look
    {
        public static readonly string[] ColorNames = { "청록", "남색", "주황", "보라", "초록", "먹색" };
        public static readonly Color[] Colors = {
            Color.FromArgb(14, 124, 134), Color.FromArgb(61, 79, 209), Color.FromArgb(217, 98, 43),
            Color.FromArgb(123, 75, 196), Color.FromArgb(46, 139, 87), Color.FromArgb(51, 65, 77) };
        public static readonly string[] SizeNames = { "보통", "크게", "아주 크게" };

        // 밝게/어둡게 모드(11/29): 프로그램이 켜질 때 UseDark 로 한 번 정해요(바꾸면 다시 켜서 적용).
        public static bool Dark;
        public static Color Ground = Color.FromArgb(243, 245, 247);   // 연회색 바탕
        public static Color Card = Color.White;
        public static Color Card2 = Color.FromArgb(246, 248, 250);
        public static Color Ink = Color.FromArgb(20, 32, 42);         // 먹색 글자
        public static Color Sub = Color.FromArgb(91, 104, 115);
        public static Color Line = Color.FromArgb(227, 232, 236);

        public static void UseDark(bool dark)
        {
            Dark = dark;
            if (dark)
            {
                Ground = Color.FromArgb(22, 25, 30); Card = Color.FromArgb(33, 37, 44); Card2 = Color.FromArgb(41, 46, 54);
                Ink = Color.FromArgb(234, 238, 243); Sub = Color.FromArgb(163, 173, 185); Line = Color.FromArgb(58, 65, 76);
            }
            else
            {
                Ground = Color.FromArgb(243, 245, 247); Card = Color.White; Card2 = Color.FromArgb(246, 248, 250);
                Ink = Color.FromArgb(20, 32, 42); Sub = Color.FromArgb(91, 104, 115); Line = Color.FromArgb(227, 232, 236);
            }
        }
        public static readonly Color Danger = Color.FromArgb(229, 72, 77);    // 위험한 일만 빨강
        public const int Radius = 18, ButtonRadius = 14;

        public static Color AccentFor(string name, Color fallback)
        {
            int i = Array.IndexOf(ColorNames, name);
            return i >= 0 ? Colors[i] : fallback;
        }

        public static float ScaleFor(string name)
        {
            if (name == "아주 크게") return 1.25f;
            if (name == "크게") return 1.12f;
            return 1f;
        }

        // 색을 바탕색 쪽으로 섞어 연한 색 만들기 (amount 0 = 그대로, 1 = 바탕색)
        public static Color Mix(Color c, Color toward, double amount)
        {
            return Color.FromArgb(
                (int)(c.R + (toward.R - c.R) * amount),
                (int)(c.G + (toward.G - c.G) * amount),
                (int)(c.B + (toward.B - c.B) * amount));
        }
        public static Color Soft(Color accent) { return Mix(accent, Card, Dark ? 0.78 : 0.87); }
        public static Color Darker(Color c) { return Mix(c, Color.Black, 0.15); }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, Color c, float width, RectangleF r, float radius)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Round(r, radius))
            using (Pen pen = new Pen(c, width)) g.DrawPath(pen, p);
        }

        public static Font Font(float size, bool bold)
        {
            return new Font("Malgun Gothic", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        // Windows 기본 아이콘 글꼴 (Segoe MDL2 Assets) 글자 하나를 아이콘처럼 그리기
        public static void Glyph(Graphics g, string glyph, Color color, Rectangle box, float px)
        {
            using (Font f = new Font("Segoe MDL2 Assets", px, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, glyph, f, box, color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        public static Color ParentBack(Control c)
        {
            Control p = c.Parent;
            while (p != null && p.BackColor.A < 255) p = p.Parent;
            return p != null ? p.BackColor : SystemColors.Control;
        }
    }

    // ───── 둥근 카드 (안에 다른 컨트롤을 넣을 수 있는 판) ─────
    public class RoundCard : Panel
    {
        public Color Fill = Look.Card;
        public Color Border = Color.Empty;
        public int Radius = Look.Radius;

        public RoundCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Look.ParentBack(this))) e.Graphics.FillRectangle(b, ClientRectangle);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Look.FillRound(e.Graphics, Fill, r, Radius);
            if (!Border.IsEmpty) Look.DrawRound(e.Graphics, Border, 1.2f, r, Radius);
        }

        // 안에 든 라벨들이 카드 색을 바탕으로 쓰게 해요
        public override Color BackColor { get { return Fill; } set { Fill = value; Invalidate(); } }
    }

    // ───── 둥근 버튼 ─────
    public class PillButton : Button
    {
        public Color Fill = Look.Colors[0];
        public Color TextColor = Color.White;
        public int Radius = Look.ButtonRadius;
        public string Glyph = "";
        public Color Border = Color.Empty;   // 비우면 테두리 없음(밝은 바탕에서 버튼 경계가 안 보일 때만)
        bool hover, down;

        public PillButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand; Height = 44;
            Font = Look.Font(10.5f, true);
        }

        public static PillButton Primary(string text, Color accent) { return new PillButton { Text = text, Fill = accent, TextColor = Color.White }; }
        public static PillButton Soft(string text) { return new PillButton { Text = text, Fill = Look.Card2, TextColor = Look.Ink }; }
        public static PillButton Danger(string text) { return new PillButton { Text = text, Fill = Look.Mix(Look.Danger, Look.Card, Look.Dark ? 0.75 : 0.88), TextColor = Look.Danger }; }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Look.ParentBack(this))) g.FillRectangle(b, ClientRectangle);
            Color c = !Enabled ? Look.Line : (down ? Look.Darker(Look.Darker(Fill)) : hover ? Look.Darker(Fill) : Fill);
            if (Fill == Look.Card2 && hover && Enabled) c = Look.Line;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Look.FillRound(g, c, r, Radius);
            if (Border != Color.Empty) Look.DrawRound(g, Border, 1f, r, Radius);
            if (Focused && ShowFocusCues) Look.DrawRound(g, Look.Ink, 2f, new RectangleF(2, 2, Width - 5, Height - 5), Radius - 2);
            Color tc = Enabled ? TextColor : Look.Sub;
            if (Glyph.Length > 0)
            {
                Size ts = TextRenderer.MeasureText(g, Text, Font);
                int gw = (int)(Font.Size * 1.6f), total = gw + 6 + ts.Width;
                int x = (Width - total) / 2;
                Look.Glyph(g, Glyph, tc, new Rectangle(x, 0, gw, Height), Font.Size * 1.45f);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(x + gw + 6, 0, ts.Width + 4, Height), tc,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            }
            else TextRenderer.DrawText(g, Text, Font, ClientRectangle, tc,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    // ───── 홈 타일 (아이콘 · 이름 · 설명 · 단축키 칩) ─────
    public class Tile : Control
    {
        public Bitmap Icon;
        public Color Accent = Look.Colors[0];
        public string Subtitle = "";
        public string KeyText = "";      // 예: "Ctrl+Alt+D". 비우면 칩 없음
        public bool Dim;                  // 꺼진 기능은 흐리게
        public float Zoom = 1f;
        // 바탕·글자 색(기본 = 밝은 척척 색 · 칸칸은 스킨 색을 넣어요)
        public Color CardColor = Look.Card, InkColor = Look.Ink, SubColor = Look.Sub, LineColor = Look.Line, DimColor = Look.Card2;
        public bool NoChipRow;            // 단축키 줄이 없는 타일(높이에서 뺌)
        bool Dark { get { return CardColor.GetBrightness() < 0.45f; } }
        Color AccentText { get { return Dark ? Look.Mix(Accent, Color.White, 0.45) : Look.Darker(Accent); } }
        bool hover, pressed;

        // ── 움직임: 마우스 올림(떠오름) · 누름(살짝 눌림) · 처음 나타남(아래에서 스르륵) ──
        // 움직이는 동안만 타이머가 돌고 끝나면 멈춰요(쉴 때 CPU 0). Windows '애니메이션 효과'를 끄면 움직임도 꺼져요.
        public static bool Motion = true;
        // 12/3 척척: 설정값을 그때그때 읽는 자리(비워 두면 위 Motion·Speed 값 · 칸칸은 그대로)
        public static Func<bool> MotionLive;
        public static Func<float> SpeedLive;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
        // Windows 설정 › 접근성 › '애니메이션 효과'·고대비를 지금 값으로 읽어요(바꾸면 다음 그리기부터 바로)
        public static bool WindowsAllows
        {
            get
            {
                bool anim = true;
                try { if (!SystemParametersInfo(0x1042, 0, ref anim, 0)) anim = true; } catch { anim = true; }
                return anim && SystemInformation.UIEffectsEnabled && !SystemInformation.HighContrast;
            }
        }
        public static bool MotionOn { get { return (MotionLive != null ? MotionLive() : Motion) && WindowsAllows; } }
        static float Pace { get { return Math.Max(0.2f, SpeedLive != null ? SpeedLive() : Speed); } }
        // 효과별 켬/끔(척척 '움직임 고르기': "intro"·"lift"·"press") · 비워 두면 다 켬(칸칸은 그대로)
        public static Func<string, bool> Allow;
        public static float Speed = 1f;   // 1 = 보통 · 0.6 = 빠름 · 1.7 = 느림
        public int TitleRightInset;       // 이름 오른쪽에 버튼을 얹을 때 비워 둘 너비
        static bool Can(string id) { return MotionOn && (Allow == null || Allow(id)); }
        static bool Shows(string id) { return Can(id); }   // 꺼진 효과(모든 움직임 끔·Windows 끔 포함)는 자리 이동도 안 함
        // 창이 안 보이거나 작게 줄였으면 움직임을 멈춰요(끝 모양으로 바로)
        bool Paused
        {
            get
            {
                if (!Visible) return true;
                Form f = TopLevelControl as Form;
                return f != null && (!f.Visible || f.WindowState == FormWindowState.Minimized);
            }
        }
        readonly Timer anim = new Timer { Interval = 15 };
        float hp, pp, ap = 1f;            // 올림·누름·나타남 진행(0~1)
        DateTime appearAt;
        bool appearing;

        public Tile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand; TabStop = true;
            anim.Tick += delegate { Step(); };
        }

        // 타일들을 순서대로 0.04초씩 늦게 나타나게 해요.
        public static void PlayIntro(IEnumerable<Tile> tiles)
        {
            int i = 0;
            foreach (Tile t in tiles)
            {
                if (!t.Visible) continue;
                if (!Can("intro") || t.Paused) { t.ap = 1f; t.appearing = false; t.Invalidate(); continue; }
                t.ap = 0f; t.appearing = true; t.appearAt = DateTime.Now.AddMilliseconds(40 * Pace * i++);
                t.anim.Start(); t.Invalidate();
            }
        }

        static float Toward(float v, float target, float step) { return v < target ? Math.Min(target, v + step) : Math.Max(target, v - step); }

        public bool Animating { get { return anim.Enabled; } }   // 점검용: 지금 움직임 타이머가 도는지

        void Kick()
        {
            if (MotionOn && !Paused && (appearing || Can("lift") || Can("press"))) anim.Start();
            else { hp = hover || Focused ? 1 : 0; pp = pressed ? 1 : 0; ap = 1f; appearing = false; anim.Stop(); }
            Invalidate();
        }

        void Step()
        {
            float hs = hover || Focused ? 1f : 0f, ps = pressed ? 1f : 0f, sp = Pace;
            if (Paused || !MotionOn) { hp = hs; pp = ps; ap = 1f; appearing = false; anim.Stop(); Invalidate(); return; }   // 숨음·움직임 끔 → 끝 모양으로 바로
            hp = Can("lift") ? Toward(hp, hs, 0.16f / sp) : hs;
            pp = Can("press") ? Toward(pp, ps, 0.34f / sp) : ps;
            if (appearing)
            {
                double ms = (DateTime.Now - appearAt).TotalMilliseconds;
                ap = ms <= 0 ? 0f : (float)Math.Min(1.0, ms / (280.0 * sp));
                if (ap >= 1f) appearing = false;
            }
            Invalidate();
            bool still = !appearing && hp == (hover || Focused ? 1f : 0f) && pp == (pressed ? 1f : 0f);
            if (still) anim.Stop();
        }

        protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }

        // 글자 크기(화면 배율 포함)에 맞춰 높이를 잰다: 아이콘·이름 한 줄 + 설명 두 줄 + 단축키 한 줄
        public int PreferredHeight
        {
            get
            {
                float s = Zoom;
                using (Font sub = Look.Font(9.5f * s, false))
                using (Font chip = Look.Font(8.5f * s, true))
                    return Lift + Pad + (int)(2 * s) + IconSize + (int)(12 * s) + sub.Height * 2 + (NoChipRow ? 0 : (int)(12 * s) + chip.Height + 8) + Pad + Lift;
            }
        }
        int Pad { get { return (int)(16 * Zoom); } }
        int IconSize { get { return (int)(38 * Zoom); } }
        int Lift { get { return (int)(3 * Zoom); } }    // 떠오를 자리(위)·그림자 자리(아래)

        Color Fade(Color c, bool dim) { return dim ? Look.Mix(c, DimColor, 0.55) : c; }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Kick(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Kick(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Kick(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Kick(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) { pressed = true; Kick(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Kick(); base.OnMouseUp(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        static float Ease(float t) { t = 1 - t; return 1 - t * t * t; }   // 끝에서 부드럽게 멈춤

        // 디자인(11/29 v3 · 사용자 '다양한 색으로 시인성'): 기능마다 제 색 — 위쪽 색 띠 · 아이콘 칸 · 단축키 칩 · 올림 테두리.
        // 글자는 먹색/회색 그대로라 읽기 쉬움. 간격 4·8·12·16, 모서리 14.
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Zoom;
            Color back = Look.ParentBack(this);
            using (SolidBrush b = new SolidBrush(back)) g.FillRectangle(b, ClientRectangle);
            bool live = !Dim;
            float h = live ? Ease(hp) : 0f, a = Ease(ap);
            float hm = Shows("lift") ? h : 0f, pm = Shows("press") ? pp : 0f;   // 꺼진 효과는 색만 바뀌고 자리는 그대로
            float radius = 14 * s, lift = Lift;
            // 위치: 나타날 때 아래에서 12px 올라옴 · 올리면 3px 떠오름 · 누르면 살짝 내려앉고 작아짐
            float dy = lift + (1 - a) * 12 * s - hm * lift + pm * 1.5f * s;
            float shrink = pm * 2f * s;
            RectangleF r = new RectangleF(0.5f + shrink, dy + shrink, Width - 1.5f - shrink * 2, Height - lift * 2 - 1.5f - shrink * 2);

            // 그림자: 떠오를수록 진하고 아래로
            if (live)
            {
                Color sh = Look.Mix(Accent, back, 0.82 - 0.14 * h);
                Look.FillRound(g, sh, new RectangleF(r.X + 1, r.Y + 2 + hm * 3 * s, r.Width - 2, r.Height), radius);
            }
            Color fill = Dim ? DimColor : Look.Mix(CardColor, Look.Mix(Accent, CardColor, Dark ? 0.86 : 0.94), h);
            Look.FillRound(g, fill, r, radius);

            // 위쪽 색 띠(기능 색) — 카드 모양 안쪽만
            if (live)
                using (GraphicsPath clip = Look.Round(r, radius))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(clip);
                    using (SolidBrush band = new SolidBrush(Accent))
                        g.FillRectangle(band, r.X, r.Y, r.Width, 4 * s);
                    g.Restore(st);
                }
            Color edge = live ? Look.Mix(LineColor, Accent, 0.12 + 0.55 * h) : LineColor;
            Look.DrawRound(g, edge, 1f + h * 0.6f, r, radius);

            int pad = Pad, icon = IconSize;
            float top = r.Y + pad + 2 * s;
            RectangleF ir = new RectangleF(r.X + pad, top, icon, icon);
            Look.FillRound(g, Fade(Look.Mix(Accent, CardColor, (Dark ? 0.72 : 0.86) - 0.10 * h), Dim), ir, 11 * s);
            if (Icon != null)
            {
                int iw = Icon.Width, ih = Icon.Height;
                g.DrawImage(Icon, ir.X + (icon - iw) / 2f, ir.Y + (icon - ih) / 2f - hm * 1.5f * s, iw, ih); // 올리면 아이콘이 살짝 톡
            }
            using (Font title = Look.Font(11f * s, true))
            using (Font sub = Look.Font(9.5f * s, false))
            using (Font chip = Look.Font(8.5f * s, true))
            {
                int x0 = (int)(r.X + pad), y0 = (int)top;
                int tx = x0 + icon + (int)(12 * s);
                TextRenderer.DrawText(g, Text, title, new Rectangle(tx, y0, Math.Max(10, (int)r.Right - tx - pad - TitleRightInset), icon), Fade(InkColor, Dim),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int w = (int)r.Width - pad * 2;
                int chipTop = NoChipRow ? (int)r.Bottom - pad + (int)(8 * s) : (int)(r.Bottom - pad - chip.Height - 8);
                int y = y0 + icon + (int)(12 * s);
                int subH = Math.Max(sub.Height, Math.Min(sub.Height * 2, chipTop - (int)(8 * s) - y));
                TextRenderer.DrawText(g, Subtitle, sub, new Rectangle(x0, y, w, subH), Fade(SubColor, Dim),
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                if (KeyText.Length > 0)
                {
                    var parts = new List<string>();
                    foreach (string part in KeyText.Split('+')) { string t = part.Trim(); if (t.Length > 0) parts.Add(t); }
                    string keys = String.Join(" + ", parts.ToArray());
                    Size ts = TextRenderer.MeasureText(g, keys, chip, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    int cw = Math.Min(w, ts.Width + (int)(18 * s));
                    Rectangle cr = new Rectangle(x0, chipTop, cw, chip.Height + 8);
                    Look.FillRound(g, Fade(Look.Mix(Accent, CardColor, (Dark ? 0.78 : 0.90) - 0.08 * h), Dim), cr, cr.Height / 2f);
                    TextRenderer.DrawText(g, keys, chip, cr, Fade(AccentText, Dim),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                }
            }
            // 나타나는 중: 바탕색을 덮어 서서히 보이게
            if (a < 1f)
                using (SolidBrush veil = new SolidBrush(Color.FromArgb((int)(255 * (1 - a)), back))) g.FillRectangle(veil, ClientRectangle);
            if (Focused && ShowFocusCues) Look.DrawRound(g, AccentText, 2f, new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4), radius - 2);
        }
    }

    // ───── 아래 탭 막대 (홈 · 내 목록 · 알림 · 설정) ─────
    public class NavBar : Control
    {
        public readonly List<string[]> Items = new List<string[]>();   // { 아이콘 글자, 이름 }
        public int Selected;
        public Color Accent = Look.Colors[0];
        public event Action<int> ItemClicked;
        int hover = -1;

        public NavBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 64; Dock = DockStyle.Bottom; BackColor = Look.Card; Cursor = Cursors.Hand;
        }

        public void Add(string glyph, string label) { Items.Add(new string[] { glyph, label }); Invalidate(); }

        int At(Point p) { return Items.Count == 0 ? -1 : Math.Min(Items.Count - 1, Math.Max(0, p.X * Items.Count / Math.Max(1, Width))); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i >= 0 && ItemClicked != null) ItemClicked(i);
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            using (Pen p = new Pen(Look.Line)) g.DrawLine(p, 0, 0, Width, 0);
            if (Items.Count == 0) return;
            int w = Width / Items.Count;
            using (Font f = Look.Font(9f, false))
            using (Font fb = Look.Font(9f, true))
                for (int i = 0; i < Items.Count; i++)
                {
                    bool on = i == Selected;
                    Color c = on ? Accent : (i == hover ? Look.Ink : Look.Sub);
                    Rectangle cell = new Rectangle(i * w, 0, w, Height);
                    if (on) Look.FillRound(g, Look.Soft(Accent), new RectangleF(cell.X + cell.Width / 2 - 30, 6, 60, 30), 15);
                    Look.Glyph(g, Items[i][0], c, new Rectangle(cell.X, 6, cell.Width, 30), 20);
                    TextRenderer.DrawText(g, Items[i][1], on ? fb : f, new Rectangle(cell.X, 38, cell.Width, 22), c,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
                }
        }
    }

    // ───── 고르는 칸 (1칸 · 2칸 처럼 하나만 고르는 버튼 묶음) ─────
    public class Segment : Control
    {
        public string[] Options = new string[0];
        public int Selected;
        public Color Accent = Look.Colors[0];
        public event Action<int> Changed;

        public Segment()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 44; Cursor = Cursors.Hand; Font = Look.Font(10f, true);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (Options.Length == 0) return;
            int i = Math.Min(Options.Length - 1, Math.Max(0, (e.X - 4) * Options.Length / Math.Max(1, Width - 8)));
            if (i != Selected) { Selected = i; Invalidate(); if (Changed != null) Changed(i); }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Look.ParentBack(this))) g.FillRectangle(b, ClientRectangle);
            Look.FillRound(g, Look.Card2, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 13);
            Look.DrawRound(g, Look.Line, 1f, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 13);
            if (Options.Length == 0) return;
            float w = (Width - 8f) / Options.Length;
            for (int i = 0; i < Options.Length; i++)
            {
                RectangleF r = new RectangleF(4 + i * w, 4, w, Height - 8);
                if (i == Selected) Look.FillRound(g, Look.Card, r, 10);
                TextRenderer.DrawText(g, Options[i], Font, Rectangle.Round(r), i == Selected ? Accent : Look.Sub,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
