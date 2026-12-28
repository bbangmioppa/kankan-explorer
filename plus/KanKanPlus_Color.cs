// v1.4 '반반 색' (item 608): 바탕·배치는 스킨 그대로, 색은 아이콘과 칸 구분에만.
//   PaneColors = 칸마다 제 색(1번 칸은 스킨 색) · FuncBar = 아래 기능 줄 · PreviewButtons = 미리보기 아래 단추
//   SkinEverywhere = 설정·스킨 창 제목 줄, 표 머리글, 스크롤 막대, 설명 풍선까지 스킨 색
// C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanPlus
{
    // 지금 스킨의 색 (KanKan.ExplorerTheme.Palette)
    static class Pal
    {
        static object P { get { return Plus.Get(Plus.KK.GetType("KanKan.ExplorerTheme"), "Palette"); } }
        public static Color C(string name) { return (Color)Plus.Get(P, name); }
        public static int Preset { get { return (int)Plus.Get(P, "Preset"); } }
        public static bool Dark { get { return C("Surface").GetBrightness() < .45f; } }
        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static Color Ink(Color back)   // 색 바탕 위에 잘 보이는 글자색
        {
            Color dark = Color.FromArgb(16, 20, 26);
            return Tidy.Contrast(Color.White, back) >= Tidy.Contrast(dark, back) ? Color.White : dark;
        }
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ───────────────────────────── 칸마다 제 색 ─────────────────────────────
    static class PaneColors
    {
        // 산호 · 파랑 · 민트 · 노랑 · 분홍 — 1번 칸(스킨 색)과 비슷한 색은 건너뜀
        static readonly int[] Others = { 0xD9683C, 0x4A7BE0, 0x1FA37F, 0xC18A00, 0xD05590 };
        static readonly Dictionary<Control, Panel[]> strips = new Dictionary<Control, Panel[]>();
        static bool busy;

        public static Color Of(int index)
        {
            Color skin = Pal.C("Mark");
            if (index <= 0) return skin;
            List<Color> pick = new List<Color>();
            foreach (int rgb in Others)
            {
                Color c = Color.FromArgb(255, Color.FromArgb(rgb));
                float d = Math.Abs(c.GetHue() - skin.GetHue());
                if (Math.Min(d, 360 - d) > 34 || skin.GetSaturation() < .12f) pick.Add(c);
            }
            Color got = pick[(index - 1) % pick.Count];
            return Pal.Dark ? Pal.Mix(got, Color.White, .22) : got;
        }

        public static Control[] Panes()
        {
            Array a = (Array)Plus.Get(Plus.Main, "panes");
            return a.Cast<object>().Where(x => x != null).Cast<Control>().ToArray();
        }

        public static void Sync()
        {
            Control[] panes = Panes();
            for (int i = 0; i < panes.Length; i++)
            {
                if (!strips.ContainsKey(panes[i])) Hook(panes[i]);
                Apply(panes[i], i);
            }
        }

        static void Hook(Control pane)
        {
            Panel[] s = new Panel[4];
            for (int k = 0; k < 4; k++)
            {
                s[k] = new Panel { Name = "kkplusStrip", Visible = false, TabStop = false };
                pane.Controls.Add(s[k]);
                s[k].BringToFront();
            }
            strips[pane] = s;
            pane.SizeChanged += delegate { Refresh(pane); };
            ((Control)Plus.Get(pane, "number")).BackColorChanged += delegate { Refresh(pane); };
        }

        static void Refresh(Control pane)
        {
            if (busy) return;
            try { int i = Array.IndexOf(Panes(), pane); if (i >= 0) Apply(pane, i); }
            catch (Exception e) { Plus.Log("칸 색: " + e.Message); }
        }

        static void Apply(Control pane, int i)
        {
            Panel[] s = strips[pane];
            Control number = (Control)Plus.Get(pane, "number");
            // 새 배치의 4칸에서도 기존 '칸마다 색' 선택을 적용한다.
            object four = Plus.Get(Plus.Main, "dashA");
            bool dashboard = four is bool && (bool)four;
            bool showOnDashboard = dashboard && (int)Plus.Get(Plus.Main, "PaneCount") == 4;
            bool on = Look.PaneColor && (!dashboard || showOnDashboard);
            if (!on)
            {
                if (s[0].Tag == null) return;
                s[0].Tag = null;
                foreach (Panel p in s) p.Visible = false;
                Plus.Call(pane, "SetActiveLook", Plus.Get(pane, "IsActive"));
                return;
            }
            busy = true;
            try
            {
                bool active = (bool)Plus.Get(pane, "IsActive");
                s[0].Tag = true;   // 부모 창이 숨겨져 있어도 표시한 띠인지 기억한다.
                Color color = Of(i);
                int t = Math.Max(3, (int)Math.Round(3 * pane.DeviceDpi / 96.0)), w = pane.Width, h = pane.Height;
                Rectangle[] at = { new Rectangle(0, 0, w, t + 1), new Rectangle(0, 0, t, h), new Rectangle(w - t, 0, t, h), new Rectangle(0, h - t, w, t) };
                Color line = active ? color : Pal.Mix(Pal.C("Surface"), color, .55);
                for (int k = 0; k < 4; k++)
                {
                    if (s[k].Bounds != at[k]) s[k].Bounds = at[k];
                    if (s[k].BackColor != line) s[k].BackColor = line;
                    bool show = k == 0 || active;
                    if (s[k].Visible != show) s[k].Visible = show;
                }
                Color back = active ? color : Pal.Mix(Pal.C("Toolbar"), color, .24);
                Color ink = active ? Pal.Ink(color) : Pal.Mix(color, Pal.Dark ? Color.White : Color.Black, .45);
                if (showOnDashboard && Tidy.Contrast(ink, back) < 4.5)
                    ink = Tidy.Contrast(Color.White, back) >= Tidy.Contrast(Color.Black, back) ? Color.White : Color.Black;
                if (number.BackColor != back) number.BackColor = back;
                if (number.ForeColor != ink) number.ForeColor = ink;
            }
            finally { busy = false; }
        }
    }

    // ───────────────────────────── 색 타일 단추 (기능 줄·미리보기) ─────────────────────────────
    sealed class ColorButton : Control
    {
        public string Glyph = "";
        public Color Tile = Color.Gray;
        public string Key = "";
        public bool Tinted;       // 다른 칸으로 가는 단추: 바탕도 그 칸 색으로 옅게
        public bool Compact;      // 좁은 자리(미리보기 한 줄): 색 타일과 글자를 바짝
        public bool Dim;          // 지금은 못 쓰는 단추: 글·그림을 흐리게 그리되 눌림은 받아서 이유를 알려 줌
        public bool IconOnly;     // 아주 좁을 때: 그림만 (말풍선과 읽기용 이름은 그대로)
        public bool Pressed;      // 켜져 있는 단추(두 칸 비교)
        public MouseButtons LastDown = MouseButtons.None;
        bool hot;

        public ColorButton(string text, string glyph, Color tile, Action click)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);   // 누를 때 목록의 고른 파일·초점을 뺏지 않음
            Glyph = glyph; Tile = tile; Name = "kkplusButton"; Cursor = Cursors.Hand; TabStop = false;
            Text = text; AccessibleName = text; AccessibleRole = AccessibleRole.PushButton;
            Click += delegate { try { click(); } catch (Exception e) { Plus.Log("단추 " + Text + ": " + (e.InnerException ?? e).Message); } };
        }
        float K { get { return DeviceDpi / 96f; } }
        public int WantedWidth()
        {
            if (IconOnly) return (int)(34 * K);
            int w = (int)(30 * K) + TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width + (int)(6 * K);
            if (Key.Length > 0) w += TextRenderer.MeasureText(Key, Font).Width;
            return w;
        }
        public void Fit() { Size = new Size(WantedWidth(), (int)(28 * K)); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { LastDown = e.Button; base.OnMouseDown(e); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        public void PerformClick() { LastDown = MouseButtons.Left; OnClick(EventArgs.Empty); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color bar = Parent == null ? Pal.C("Toolbar") : Parent.BackColor;
            g.Clear(bar);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color back = Tinted ? Pal.Mix(Pal.C("Field"), Tile, .18) : Pal.C("Field");
            if (Pressed) back = Pal.Mix(back, Tile, .30);
            if (hot && !Dim) back = Pal.Mix(back, Tile, .16);
            Color tile = Dim ? Pal.Mix(Tile, Pal.C("Field"), .62) : Tile;
            Color edge = Tinted ? Pal.Mix(Pal.C("Divider"), Tile, .55) : Pal.C("Divider");
            using (GraphicsPath p = Pal.Round(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 6 * K))
            {
                using (SolidBrush b = new SolidBrush(back)) g.FillPath(b, p);
                using (Pen pen = new Pen(edge)) g.DrawPath(pen, p);
            }
            float side = (Compact ? 13 : 17) * K;
            if (IconOnly) { Icons.Tile(g, new RectangleF((Width - side) / 2f, (Height - side) / 2f, side, side), 1, Glyph, tile); return; }
            Icons.Tile(g, new RectangleF((Compact ? 4 : 6) * K, (Height - side) / 2f, side, side), 1, Glyph, tile);
            int left = (int)((Compact ? 19 : 27) * K);
            Rectangle text = new Rectangle(left, 0, Width - left, Height);
            TextRenderer.DrawText(g, Text, Font, text, Dim ? Pal.C("Muted") : Pal.C("Text"), TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | (Compact ? TextFormatFlags.NoPadding : TextFormatFlags.EndEllipsis));
            if (Key.Length > 0 && !Dim)
                TextRenderer.DrawText(g, Key, Font, new Rectangle(0, 0, Width - (int)(7 * K), Height), Pal.C("Muted"),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        }
    }

    // 지금 칸에서 고른 파일에 하는 일 (모두 칸칸이 원래 가진 기능을 부름 · 확인 창도 원래 것)
    static class Act
    {
        public static object ActivePane { get { return Plus.Get(Plus.Main, "Active"); } }
        public static object Host { get { object p = ActivePane; return p == null ? null : Plus.Get(p, "Current"); } }
        public static Control Rows { get { object h = Host; return h == null ? null : Plus.Get(h, "fileRows") as Control; } }
        public static string[] Selected()
        {
            object h = Host;
            return h == null ? new string[0] : (string[])Plus.Call(h, "SelectedPaths");
        }
        public static void Say(string text)
        {
            ToolStripItem status = Plus.Get(Plus.Main, "status") as ToolStripItem;
            if (status != null) status.Text = "  " + text;
            SmartBar.Note(text);
        }
        // 1-4 위험을 막음: 칸칸 목록이 보일 때만, 응답 없는 드라이브 안내가 안 떠 있을 때만 칸칸 목록(FileRows)에 일을 시킨다.
        // 보이는 것과 숨은 칸칸 목록의 선택이 다를 수 있는 Windows 기본 보기에서는 아무 일도 하지 않고 이유만 알린다. (list.Focus 도 하지 않음)
        public static string RowsWhy(object host)
        {
            if (host == null) return "칸을 찾지 못했어요";
            if (Plus.Get(host, "StuckShown") is bool && (bool)Plus.Get(host, "StuckShown")) return "드라이브가 응답하지 않아요";
            if (!(Plus.Get(host, "RowsVisible") is bool) || !(bool)Plus.Get(host, "RowsVisible")) return "Windows 기본 보기에서는 못 써요. 보기 방식을 바꾸면 쓸 수 있어요";
            return null;
        }
        static void OnRows(string method, params object[] args)
        {
            object h = Host;
            string why = RowsWhy(h);
            if (why != null) { Say(why); return; }
            Control rows = Rows;
            if (rows == null || Selected().Length == 0) { Say("먼저 목록에서 파일이나 폴더를 고르세요."); return; }
            Plus.Call(rows, method, args);
        }
        public static void Open() { OnRows("OpenSelected", false); }
        public static void Rename() { OnRows("StartRename"); }
        public static void Zip() { OnRows("CompressSelected"); }
        public static void Trash() { OnRows("DeleteSelected"); }
        public static void Send(bool move)
        {
            if (!(bool)Plus.Call(Plus.Main, "SendToNextPane", move))
                Say("파일을 고르고, 칸을 2개 이상 열어 다음 칸에 받을 폴더를 열어 주세요.");
        }
        public static void NewFolder()
        {
            object pane = ActivePane;
            string path = pane == null ? null : Plus.Get(pane, "CurrentPath") as string;
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) { Say("폴더를 연 칸에서 눌러 주세요."); return; }
            Plus.Call(Plus.Main, "NewFolderIn", path);
        }
        public static void CopyPath()
        {
            string[] s = Selected();
            if (s.Length == 0) { Plus.Call(Plus.Main, "CopyPath"); return; }
            try { Clipboard.SetText(string.Join("\r\n", s)); Say("경로를 복사했어요: " + (s.Length == 1 ? s[0] : s.Length + "개")); }
            catch (ExternalException) { Say("클립보드를 사용할 수 없어요."); }
        }
        public static void Compare() { Plus.Call(Plus.Main, "ToggleCompare"); }
    }

    // ───────────────────────────── 아래 기능 줄 ─────────────────────────────
    static class FuncBar
    {
        public static Panel Bar;
        static ToolTip tip;
        static string state = "";

        public static void Sync()
        {
            if (Bar == null) Build();
            if (Bar.Visible != Look.FuncBar) Bar.Visible = Look.FuncBar;
            if (!Look.FuncBar) return;

            string now = Pal.Preset + "|" + Pal.C("Surface").ToArgb() + "|" + Pal.C("Mark").ToArgb() + "|" + SmartBar.On;
            if (now == state) return;
            state = now;

            Bar.BackColor = Pal.C("Toolbar");
            SmartBar.Dirty(); SmartBar.Refresh();
            Bar.Invalidate(true);
        }

        static void Build()
        {
            Form main = Plus.Main;
            tip = new ToolTip { AutoPopDelay = 15000 };
            SkinEverywhere.PaintTip(tip);
            // 자리(상태줄 바로 위)·이름·켜고 끄는 설정은 그대로. 한 줄로만 놓고 높이는 어떤 상태에서도 같다.
            Bar = new BarPanel { Name = "kkplusFuncBar", Dock = DockStyle.Bottom, Height = (int)(37 * main.DeviceDpi / 96f) };
            SmartBar.Install((BarPanel)Bar, tip);
            main.Controls.Add(Bar);
            // 상태줄 바로 위에 놓기
            StatusStrip status = main.Controls.OfType<StatusStrip>().FirstOrDefault();
            if (status != null) main.Controls.SetChildIndex(Bar, main.Controls.GetChildIndex(status));
        }
    }

    // ───────────────────────────── 미리보기 아래 단추 ─────────────────────────────
    static class PreviewButtons
    {
        public static TableLayoutPanel Box;
        static ColorButton[] buttons;
        static ToolTip tip;
        static string painted = "";

        public static void Sync()
        {
            Control preview = (Control)Plus.Get(Plus.Main, "preview");
            if (preview == null) return;
            if (Box == null) Build(preview);
            // v1.9.8 4칸 대시보드(본체 dashA)는 본체가 [열기][★ 고정][경로 복사]를 그림 → 겹치지 않게 쉼
            object four = Plus.Get(Plus.Main, "dashA");
            bool want = Look.PreviewBar && !(four is bool && (bool)four) && preview.Height >= 200 && preview.Width >= 180 && Act.Selected().Length > 0;
            if (Box.Visible != want) Box.Visible = want;
            if (!want) return;
            Color back = Pal.C("Toolbar");
            bool wide = preview.Width >= 260;
            string now = back.ToArgb() + "|" + Pal.C("Mark").ToArgb() + "|" + wide;
            if (now == painted) return;
            painted = now;
            Box.BackColor = back;
            Arrange(3);
            buttons[0].Text = "열기";
            buttons[1].Text = wide ? "경로 복사" : "경로";
            buttons[2].Text = wide ? "이름 바꾸기" : "이름";
            buttons[0].Tile = Pal.C("Accent");
            foreach (ColorButton b in buttons) { b.Compact = !wide; b.Font = Plus.Main.Font; b.Height = (int)(28 * b.DeviceDpi / 96f); b.Invalidate(); }
        }

        static void Arrange(int columns)
        {
            Box.SuspendLayout();
            Box.Controls.Clear();
            Box.ColumnStyles.Clear();
            Box.ColumnCount = columns;
            Box.RowCount = 1;
            for (int i = 0; i < columns; i++) Box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int i = 0; i < buttons.Length; i++) Box.Controls.Add(buttons[i], i, 0);
            Box.ResumeLayout(true);
        }

        static void Build(Control preview)
        {
            tip = new ToolTip();
            SkinEverywhere.PaintTip(tip);
            Box = new TableLayoutPanel { Name = "kkplusPreviewButtons", Dock = DockStyle.Bottom, AutoSize = true, Visible = false, Padding = new Padding(0, 4, 0, 0) };
            buttons = new[] {
                new ColorButton("열기", "open", Color.Teal, Act.Open),
                new ColorButton("경로 복사", "copy", Color.FromArgb(0x1F, 0xA3, 0x7F), Act.CopyPath),
                new ColorButton("이름 바꾸기", "pen", Color.FromArgb(0x8A, 0x5B, 0xD6), Act.Rename)
            };
            string[] help = { "지금 고른 파일을 연결된 프로그램으로 열어요.",
                "고른 파일의 주소를 복사해 메일·메신저에 붙일 때 눌러요.", "고른 파일의 이름을 바로 고칠 때 눌러요." };
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].Dock = DockStyle.Fill;
                buttons[i].Margin = new Padding(2);
                buttons[i].Height = 28;
                tip.SetToolTip(buttons[i], help[i]);
            }
            Arrange(3);
            preview.Controls.Add(Box);
            preview.Controls.SetChildIndex(Box, preview.Controls.Count - 1);   // 맨 먼저 아래 자리를 차지
        }
    }

    // ───────────────────────────── 스킨을 모든 화면에 ─────────────────────────────
    static class SkinEverywhere
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);

        static readonly Dictionary<Form, string> done = new Dictionary<Form, string>();
        static readonly HashSet<Control> darkened = new HashSet<Control>();
        static readonly HashSet<ListView> headers = new HashSet<ListView>();
        static readonly HashSet<ListView> painted = new HashSet<ListView>();
        static readonly HashSet<ToolTip> tips = new HashSet<ToolTip>();

        public static void Install()
        {
            Application.Idle += delegate { try { Sync(); } catch (Exception e) { Plus.Log("스킨 덧칠: " + e.Message); } };
            ToolTip main = Plus.Get(Plus.Main, "Tip") as ToolTip;
            if (main != null) PaintTip(main);
        }

        // 설명 풍선도 스킨 색
        public static void PaintTip(ToolTip tip)
        {
            if (!tips.Add(tip)) return;
            tip.OwnerDraw = true;
            tip.Draw += delegate(object s, DrawToolTipEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Pal.C("Toolbar"))) e.Graphics.FillRectangle(b, e.Bounds);
                using (Pen p = new Pen(Pal.C("Divider"))) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, e.Font, e.Bounds, Pal.C("Text"),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            };
        }

        public static void Sync()
        {
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
            {
                if (!f.Visible || !f.IsHandleCreated) continue;
                string skin = Pal.Preset + "|" + Pal.C("Surface").ToArgb() + "|" + Pal.C("Toolbar").ToArgb();
                string had;
                if (done.TryGetValue(f, out had) && had == skin) continue;
                bool first = !done.ContainsKey(f);
                done[f] = skin;
                if (first) { Form x = f; f.FormClosed += delegate { done.Remove(x); }; }
                Type bar = Plus.KK.GetType("KanKan.TitleBar");
                if (bar != null && f.FormBorderStyle != FormBorderStyle.None) Plus.Call(bar, "Match", f);
                foreach (Control c in Ui.AllControls(f).ToList()) Dress(c, f == Plus.Main);
            }
        }

        static void Dress(Control c, bool main)
        {
            if (!c.IsHandleCreated) return;
            bool dark = Pal.Dark;
            ListView list = c as ListView;
            ScrollableControl scroll = c as ScrollableControl;
            // 본 창 목록·칸은 칸칸이 직접 그리므로 폴더 나무의 스크롤 막대만
            bool scrolls = main ? c is TreeView : (c is TreeView || c is ListBox || list != null || (scroll != null && scroll.AutoScroll) || (c is TextBoxBase && ((TextBoxBase)c).Multiline));
            if (scrolls)
            {
                if (dark) { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); darkened.Add(c); }
                else if (darkened.Remove(c)) SetWindowTheme(c.Handle, "Explorer", null);
            }
            ComboBox combo = c as ComboBox;
            if (!main && combo != null && (dark ? darkened.Add(combo) : darkened.Remove(combo)))
            {
                if (dark) { combo.FlatStyle = FlatStyle.Flat; combo.BackColor = Pal.C("Field"); combo.ForeColor = Pal.C("Text"); SetWindowTheme(combo.Handle, "DarkMode_CFD", null); }
                else SetWindowTheme(combo.Handle, "CFD", null);
            }
            if (main || list == null || list.View != View.Details || list.HeaderStyle == ColumnHeaderStyle.None) return;
            if (list.OwnerDraw && !headers.Contains(list))
            {
                // 스스로 그리는 표(폴더 크기 등)는 머리글만 덧그림 (나중에 붙은 처리기가 이김)
                if (dark && painted.Add(list))
                {
                    list.DrawColumnHeader += Header;
                    if (list.Columns.Count > 0) list.Columns[list.Columns.Count - 1].Width = -2;   // 오른쪽 흰 칸 없애기
                }
                return;
            }
            if (dark && headers.Add(list))
            {
                list.DrawColumnHeader += Header;
                list.DrawItem += Item;
                list.DrawSubItem += Sub;
                list.OwnerDraw = true;
                if (list.Columns.Count > 0) list.Columns[list.Columns.Count - 1].Width = -2;   // 머리글 오른쪽 흰 여백 없애기
            }
            else if (!dark && headers.Remove(list))
            {
                list.OwnerDraw = false;
                list.DrawColumnHeader -= Header;
                list.DrawItem -= Item;
                list.DrawSubItem -= Sub;
            }
        }

        static void Item(object s, DrawListViewItemEventArgs e) { e.DrawDefault = true; }
        static void Sub(object s, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; }
        static void Header(object s, DrawListViewColumnHeaderEventArgs e)
        {
            if (!Pal.Dark) return;   // 밝은 스킨은 원래 머리글
            e.DrawDefault = false;
            using (SolidBrush b = new SolidBrush(Pal.C("Toolbar"))) e.Graphics.FillRectangle(b, e.Bounds);
            using (Pen p = new Pen(Pal.C("Divider")))
            {
                e.Graphics.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 3, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
                e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
            Rectangle t = e.Bounds; t.X += 6; t.Width -= 8;
            TextRenderer.DrawText(e.Graphics, e.Header.Text, ((ListView)s).Font, t, Pal.C("Muted"),
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
