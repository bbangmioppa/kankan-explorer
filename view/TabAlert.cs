using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.23.0 탭 알림: 안 보던 탭에 새 파일·수정이 오면 탭이 부드럽게 밝아졌다 꺼지고 점과 개수가 남는다. 탭 넘김 단추도 여기서.
    static class TabAlert
    {
        sealed class Tab { public int Total, High; public DateTime HighAt, Start = DateTime.MinValue; public bool Cold; }
        sealed class Bar { public object Pane; public TabControl Tabs; public TabNav Nav; }
        sealed class Ear : NativeWindow
        {
            public Bar B;
            protected override void WndProc(ref Message m)
            {
                int k = m.Msg; if (k == 0x205) { IntPtr at = m.LParam; bool done = false; View.Try("고른 탭 메뉴", () => done = PickClose.Menu((Control)B.Pane, B.Tabs, at)); if (done) return; }
                if (k == 0x208) { IntPtr at = m.LParam; View.Try("고정 탭 지키기", () => PickClose.Middle(B.Tabs, at)); }
                base.WndProc(ref m);
                if (k == 0xF) { try { using (var g = Graphics.FromHwnd(Handle)) Marks(B, g); } catch (Exception e) { View.Log("탭 표시: " + e.Message); } B.Nav.Later(); }
                else if (k == 0x114 || k == 5) B.Nav.Later();
                if (k == 0x82) Dress.Drop(this);
            }
        }
        static readonly ConditionalWeakTable<object, Tab> tabs = new ConditionalWeakTable<object, Tab>(); static readonly List<Bar> bars = new List<Bar>(); static Timer timer, anim;
        public static int Starts;

        public static double Seconds { get { double v; return double.TryParse(Prefs.Get("nfsec", "6"), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 1 && v <= 30 ? v : 6; } }
        public static int Power { get { string v = Prefs.Get("nfpower", "2"); return v == "0" ? 0 : v == "1" ? 1 : 2; } }        // 0 은은하게 1 점만 2 또렷하게
        public static bool? TestStill;
        public static bool Moving { get { if (TestStill != null) return !TestStill.Value; return Power != 1 && (bool)View.Get(View.KK.GetType("KanKan.Fx"), "Allowed") && !(bool)View.Get(View.KK.GetType("KanKan.Motion"), "Reduced"); } }

        public static void Install()
        {
            timer = new Timer { Interval = 400 }; timer.Tick += (s, e) => { try { Look(); } catch (Exception ex) { View.Log("탭: " + ex); } }; timer.Start();
            anim = new Timer { Interval = 33 }; anim.Tick += (s, e) => { try { Frame(); } catch (Exception ex) { anim.Stop(); View.Log("탭 깜빡임: " + ex); } };
            NewFiles.Changed += Refresh; RowMarks.Install(); Look();
        }
        static void Look()
        {
            foreach (object pane in (Array)View.Get(View.Main, "panes"))
            {
                if (pane == null || bars.Any(b => b.Pane == pane)) continue; var t = (TabControl)View.Get(pane, "Tabs"); if (!t.IsHandleCreated) continue;
                var bar = new Bar { Pane = pane, Tabs = t }; bar.Nav = new TabNav(t, CountOf); bars.Add(bar); var ear = new Ear { B = bar }; ear.AssignHandle(t.Handle); t.HandleCreated += (s, e) => ear.AssignHandle(t.Handle); Dress.Keep(ear); t.Invalidate(); View.Try("탭 설명", () => Explain(pane, t));
            }
        }
        // 탭에 붙은 표시(↔ · 새 파일 수 · 고정)가 무슨 뜻인지 탭 설명 끝에 덧붙인다. 본체와 탭 고르기가 설명을 넣은 뒤에 불림
        static void Explain(object pane, TabControl t)
        {
            var tip = (ToolTip)View.Get(View.Main, "Tip"); TabPage last = null; t.MouseLeave += (s, e) => last = null;
            t.MouseMove += (s, e) =>
            {
                TabPage p = null; if (e.Button == MouseButtons.None) for (int i = 0; i < t.TabCount; i++) if (t.GetTabRect(i).Contains(e.Location)) { p = t.TabPages[i]; break; } if (p == last) return; last = p; if (p == null) return;
                string now = tip.GetToolTip(t), more = Meaning(t, p); if (now.Length > 0 && more.Length > 0 && !now.EndsWith(more)) tip.SetToolTip(t, now + more);
            };
            foreach (ToolStripItem i in ((ToolStrip)View.Get(pane, "crumbs")).Items) if (i.Text == "…") i.ToolTipText = "자리가 좁아 숨긴 앞쪽 폴더들이에요. 누르면 골라서 갈 수 있어요.";
        }
        static string Meaning(TabControl t, TabPage p)
        {
            string s = ""; int n = CountOf(p); if (((HashSet<TabPage>)View.Get(t, "duplicateTabs")).Contains(p)) s += "\n↔: 같은 폴더가 다른 칸이나 탭에도 열려 있어요"; if (n > 0) s += "\n● " + n + ": 새로 오거나 고친 파일 수예요. 탭을 열면 그 줄이 밝아져요";
            if (p.Text.StartsWith("[고정]")) s += "\n[고정]: 닫히지 않게 잠근 탭이에요. 오른쪽 클릭으로 풀어요"; n = PickClose.Count(t, p); if (n > 0) s += "\n고른 탭 " + n + "개: 오른쪽 클릭이나 Ctrl+W로 함께 닫아요"; return s;
        }
        public static string TestMeaning(int pane) { var t = (TabControl)View.Get(Probe.PaneAt(pane), "Tabs"); return string.Join(" || ", t.TabPages.Cast<TabPage>().Select(p => p.Text + ":" + Meaning(t, p).Replace("\n", "⏎")).ToArray()); }
        static string PathOf(TabPage p) { return p.Controls.Count > 0 && p.Controls[0].GetType().Name == "BrowserHost" ? View.Get(p.Controls[0], "ParsingName") as string : null; }
        static int CountOf(TabPage p) { if (!NewFiles.On) return 0; int a, m; NewFiles.Count(PathOf(p), out a, out m); return a + m; }

        static void Refresh()
        {
            var now = DateTime.UtcNow; bool go = false;
            foreach (var b in bars)
            {
                if (b.Tabs.IsDisposed) continue; bool dirty = false;
                foreach (TabPage p in b.Tabs.TabPages)
                {
                    var t = tabs.GetOrCreateValue(p); int n = CountOf(p); if (n == t.Total) continue; bool up = n > t.Total; t.Total = n; dirty = true;
                    if (n == 0) { if (now - t.HighAt > TimeSpan.FromSeconds(20) || p == b.Tabs.SelectedTab) t.High = 0; t.Start = DateTime.MinValue; continue; }
                    if (!up) continue; bool fresh = n > t.High || now - t.HighAt > TimeSpan.FromMinutes(1); t.High = Math.Max(n, t.High); t.HighAt = now;       // 이름을 바꿔 가며 쓰는 스캔 파일이 두 번 깜빡이지 않게
                    if (fresh && Moving && (now - t.Start).TotalSeconds > Seconds + 1) { t.Start = now; t.Cold = NewFiles.Cold(PathOf(p)); go = true; Starts++; }      // 깜빡이는 동안 더 온 것은 개수만
                }
                if (dirty) { b.Tabs.Invalidate(new Rectangle(0, 0, b.Tabs.Width, b.Tabs.DisplayRectangle.Top)); b.Nav.Later(true); }
            }
            if (go) anim.Start();
        }
        static void Frame()
        {
            bool any = false;
            foreach (var b in bars)
            {
                if (b.Tabs.IsDisposed || !b.Tabs.IsHandleCreated) continue; bool mine = false;
                foreach (TabPage p in b.Tabs.TabPages) { Tab t; if (tabs.TryGetValue(p, out t) && t.Start != DateTime.MinValue) { mine = true; if ((DateTime.UtcNow - t.Start).TotalSeconds >= Seconds) t.Start = DateTime.MinValue; } }
                if (mine) { any = true; if (b.Tabs.Visible) using (var g = Graphics.FromHwnd(b.Tabs.Handle)) Marks(b, g); }
            }
            if (!any) anim.Stop();
        }
        static double Level(Tab t)
        {
            if (t.Start == DateTime.MinValue) return 0; double x = (DateTime.UtcNow - t.Start).TotalSeconds / Seconds; if (x < 0 || x >= 1) return 0;
            double s = Math.Sin(Math.PI * (t.Cold ? 1 : 3) * x); return s * s * (Power == 0 || t.Cold ? 0.5 : 1);      // 칸칸을 켤 때는 한 번만
        }

        // ── 색 ──
        static Color[] Colors { get { return (Color[])View.Get(View.KK.GetType("KanKan.TabDragStrip"), "TabColors"); } }
        public static Color TabBack(int color, bool on)
        {
            Color c = on ? (Color)View.Get(View.KK.GetType("KanKan.ExplorerTheme"), "Tab") : Theme.Toolbar; if (color > 0) c = Theme.Mix(c, Colors[color], on ? 0.28 : 0.19); return c;
        }
        static Color Mark { get { return (Color)View.Get(View.KK.GetType("KanKan.ExplorerTheme"), "Mark"); } }
        public static Color Dot(Color back) { return Strip.Contrast(Mark, back) >= 3 ? Mark : Dress.Nudge(Mark, back, 3); }
        public static Color Flash(Color back, double level)                                                   // 표시색 62%. 탭 글자가 계속 읽히게 글자 반대쪽으로 조금 옮김
        {
            Color m = Mark, ink = Strip.Ink(Theme.Text, back), away = Strip.Lum(ink) > 0.4 ? Color.Black : Color.White;
            for (int i = 0; i < 24 && Strip.Contrast(ink, Theme.Mix(back, m, 0.62)) < 4.5; i++) m = Theme.Mix(m, away, 0.12);
            return Theme.Mix(back, m, 0.62 * level);
        }

        const TextFormatFlags F = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int op);
        static void Marks(Bar b, Graphics screen)
        {
            if (!NewFiles.On || SystemInformation.HighContrast) return; var tc = b.Tabs; int edge = b.Nav.Visible ? b.Nav.Left - tc.Left : tc.Width;
            if ((bool)View.Get(tc, "rubberOn") || View.Get(tc, "dragged") != null || (int)View.Get(tc, "dropIndex") >= 0) return;             // 끌거나 옮겨 가는 동안은 본체 그림 그대로
            for (int i = 0; i < tc.TabCount; i++)
            {
                var p = tc.TabPages[i]; Tab t; if (!tabs.TryGetValue(p, out t) || t.Total == 0) continue; var r = tc.GetTabRect(i); if (r.Right <= 0 || r.X >= edge || r.Width < 4) continue;
                int keep = p.Tag is int && (int)p.Tag > 0 ? 4 : 0, wide = Math.Min(r.Width, edge - r.X);      // 탭 색 띠는 남겨 둠. 글자가 뭉개지지 않게 비트맵이 아니라 화면과 같은 버퍼에 그림
                using (var buf = BufferedGraphicsManager.Current.Allocate(screen, new Rectangle(0, 0, r.Width, r.Height)))
                {
                    One(buf.Graphics, b, i, p, t, new Rectangle(0, 0, r.Width, r.Height)); IntPtr from = buf.Graphics.GetHdc(), to = screen.GetHdc();
                    try { BitBlt(to, r.X, r.Y + keep, wide, r.Height - keep, from, 0, keep, 0xCC0020); } finally { screen.ReleaseHdc(to); buf.Graphics.ReleaseHdc(from); }
                }
            }
        }
        static void One(Graphics g, Bar b, int i, TabPage p, Tab t, Rectangle r)
        {
            bool on = b.Tabs.SelectedIndex == i; int color = p.Tag is int ? (int)p.Tag : 0; double v = Level(t); Color back = TabBack(color, on), face = Flash(back, v), ink = Strip.Ink(Theme.Text, back), dot = v > 0 ? Dress.Nudge(Mark, face, 3) : Dot(back);
            if (v > 0 && Strip.Contrast(Mark, face) >= 3) dot = Mark;
            g.Clear(Theme.Toolbar); g.SmoothingMode = SmoothingMode.AntiAlias; var chrome = View.KK.GetType("KanKan.RoundedChrome");
            using (var s = new SolidBrush(face)) View.Call(chrome, "Fill", g, s, r, 6, true); using (var n = new Pen(Theme.Divider)) View.Call(chrome, "Stroke", g, n, new Rectangle(0, 0, r.Width - 1, r.Height - 1), 6, true);
            if (v > 0.01) using (var s = new SolidBrush(Color.FromArgb((int)(255 * v), dot))) g.FillRectangle(s, 3, r.Height - 4, r.Width - 6, 3); else if (on) using (var s = new SolidBrush(Theme.Accent)) g.FillRectangle(s, 0, r.Height - 2, r.Width, 2);
            int right = r.Width - 5; var dup = (HashSet<TabPage>)View.Get(b.Tabs, "duplicateTabs"); Font small = Theme.Ui(8f, FontStyle.Bold), font = b.Tabs.Font;
            if (dup.Contains(p)) { right -= 14; TextRenderer.DrawText(g, "↔", font, new Rectangle(right, 0, 14, r.Height), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); right -= 1; }
            string num = t.Total > 99 ? "99+" : t.Total.ToString(); int w = TextRenderer.MeasureText(num, small, new Size(99, 99), TextFormatFlags.NoPadding).Width; right -= w; TextRenderer.DrawText(g, num, small, new Rectangle(right, 0, w + 2, r.Height), ink, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            right -= 10; using (var s = new SolidBrush(dot)) g.FillEllipse(s, right, r.Height / 2f - 3.5f, 7, 7); right -= 3; int left = 5;
            if (color > 0) { using (var s = new SolidBrush(Colors[color])) g.FillEllipse(s, 6, r.Height / 2f - 3, 6, 6); left = 14; }
            var icon = View.Call(View.KK.GetType("KanKan.FolderIcons"), "For", PathOf(p)) as Image; int z = icon == null ? 0 : Math.Min(icon.Width, r.Height - 8), room = right - left, tw = Math.Min(TextRenderer.MeasureText(p.Text, font, Size.Empty, TextFormatFlags.NoPrefix).Width, Math.Max(0, room - z - 3)), x = left + Math.Max(0, (room - tw - z - 3) / 2);
            if (icon != null && room > z) g.DrawImage(icon, x, (r.Height - z) / 2, z, z);
            TextRenderer.DrawText(g, p.Text, font, new Rectangle(x + z + 3, 0, Math.Max(0, right - x - z - 3), r.Height), ink, F);
        }
        public static string TestState()
        {
            return "깜빡임 시작 " + Starts + "번 / 움직임=" + Moving + "\r\n" + string.Join("\r\n", bars.Where(b => b.Tabs.Visible).Select(b => "   " + string.Join(" ", b.Tabs.TabPages.Cast<TabPage>().Select(p => { Tab t; tabs.TryGetValue(p, out t); return p.Text + ":" + (t == null ? 0 : t.Total) + (t != null && t.Start != DateTime.MinValue ? "*" + Level(t).ToString("0.00") : ""); }).ToArray()) + "  넘김[" + b.Nav.TestState() + "]").ToArray());
        }
        public static TabNav NavAt(int pane) { var p = Probe.PaneAt(pane); return bars.First(b => b.Pane == p).Nav; }
    }

    // 탭 넘김 [<][>][+숨은 개수 ⌄]. 자리는 윈도우의 작은 좌우 단추 위
    sealed class TabNav : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        readonly TabControl t; readonly Func<TabPage, int> count; readonly ToolTip tip = new ToolTip(); bool queued, left, right; int hot = -1, down = -1, hidden, news, lastLim; TabPage lastSel; Timer again; IntPtr spin; string sign = "", said = "";
        public TabNav(TabControl t, Func<TabPage, int> count)
        {
            this.t = t; this.count = count; Visible = false; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false);
            t.Parent.Controls.Add(this); BringToFront(); t.SizeChanged += (s, e) => Later(); t.SelectedIndexChanged += (s, e) => Later(); t.ControlAdded += (s, e) => Later(); t.ControlRemoved += (s, e) => Later(); t.Disposed += (s, e) => { tip.Dispose(); if (again != null) again.Dispose(); };
        }
        public void Later() { Later(false); }
        public void Later(bool force)
        {
            if (force) sign = ""; if (queued || !t.IsHandleCreated) return; queued = true;
            try { t.BeginInvoke(new Action(() => { queued = false; try { Sync(); } catch (Exception e) { View.Log("탭 넘김: " + e.Message); } })); } catch { queued = false; }
        }
        float K { get { return Dress.K(this); } }
        int[] Cells { get { int a = (int)(26 * K); return new[] { a, a, Width - a * 2 }; } }
        int Pos { get { return (short)((long)SendMessage(spin, 0x468, IntPtr.Zero, IntPtr.Zero) & 0xFFFF); } }
        void Sync()
        {
            if (t.IsDisposed || IsDisposed) return; spin = FindWindowEx(t.Handle, IntPtr.Zero, "msctls_updown32", null); bool on = spin != IntPtr.Zero && IsWindowVisible(spin) && t.Visible && !SystemInformation.HighContrast; int top = t.DisplayRectangle.Top;
            if (!on) { if (Visible) Visible = false; lastSel = t.SelectedTab; return; }
            int w = (int)(26 * K) * 2 + (int)(50 * K); var r = new Rectangle(t.Right - w, t.Top + 1, w, Math.Max(20, top - 4)); if (Bounds != r) Bounds = r; if (!Visible) { Visible = true; BringToFront(); }
            int lim = Left - t.Left, was0 = Pos;
            // 탭을 닫거나 칸이 넓어져 오른쪽이 비었는데도 앞쪽 탭이 숨어 있던 것: 마지막 탭까지 다 보이는 가장 앞자리로 되돌린다
            if (was0 > 0 && was0 < t.TabCount) { int end = t.GetTabRect(t.TabCount - 1).Right, to = was0; while (to > 0 && end - t.GetTabRect(to - 1).X + 2 <= lim) to--; if (to < was0) { if ((bool)View.Get(t, "TestClosing")) Soon(); else To(to); } }      // 닫는 효과(0.15초)가 도는 동안 옮기면 탭이 튄다
            if (t.SelectedTab != lastSel || lim < lastLim)                                                    // 고른 탭이 단추 밑에 깔리지 않게. 번호로 견주면 탭을 닫은 뒤 우연히 같은 번호일 때 놓친다
            {
                lastSel = t.SelectedTab; int at = t.SelectedIndex; for (int n = 0; n < t.TabCount && at >= 0 && t.GetTabRect(at).Right > lim && t.GetTabRect(at).X > 4; n++) { int was = t.GetTabRect(at).X; To(Pos + 1); if (t.GetTabRect(at).X == was) break; }
            }
            lastLim = lim;
            hidden = news = 0; foreach (TabPage p in t.TabPages) if (Hidden(p)) { hidden++; news += count(p); }
            left = Pos > 0; right = t.TabCount > 0 && t.GetTabRect(t.TabCount - 1).Right > lim + 1 && Pos < t.TabCount - 1;
            string now = hidden + "," + news + left + right + Theme.Text.ToArgb() + Theme.Toolbar.ToArgb() + Theme.Accent.ToArgb(); if (now != sign) { sign = now; Invalidate(); }
        }
        void Soon() { if (again == null) { again = new Timer { Interval = 200 }; again.Tick += (s, e) => { again.Stop(); Later(); }; } again.Stop(); again.Start(); }
        bool Hidden(TabPage p) { var r = t.GetTabRect(t.TabPages.IndexOf(p)); return r.X < -2 || r.Right > Left - t.Left + 1; }
        void To(int pos) { pos = Math.Max(0, Math.Min(t.TabCount - 1, pos)); SendMessage(spin, 0x46F, IntPtr.Zero, (IntPtr)(t.TabCount - 1)); SendMessage(spin, 0x467, IntPtr.Zero, (IntPtr)pos); SendMessage(t.Handle, 0x114, (IntPtr)(pos << 16 | 4), spin); t.Invalidate(); }
        int At(int x) { var c = Cells; return x < c[0] ? 0 : x < c[0] + c[1] ? 1 : 2; }
        bool Can(int i) { return i == 0 ? left : i == 1 ? right : hidden > 0; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); int n = At(e.X); if (n != hot) { hot = n; Invalidate(); }
            string s = n == 0 ? (left ? "앞쪽 탭 보기" : "맨 앞이에요") : n == 1 ? (right ? "뒤쪽 탭 보기" : "맨 끝이에요") : "자리가 좁아 숨은 탭 " + hidden + "개" + (news > 0 ? " · 새 파일·수정 " + news + "개" : "") + "\n누르면 목록이 나와요. 목록에서 오른쪽 클릭하면 탭 메뉴가 나와요"; if (s != said) { said = s; tip.SetToolTip(this, s); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = down = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = At(e.X); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); int n = down; down = -1; Invalidate(); if (e.Button == MouseButtons.Left && n == At(e.X) && ClientRectangle.Contains(e.Location)) Press(n); }
        protected override void OnMouseWheel(MouseEventArgs e) { Press(e.Delta > 0 ? 0 : 1); }
        void Press(int n)
        {
            if (!Can(n)) return; if (n < 2) { To(Pos + (n == 0 ? -1 : 1)); Sync(); Invalidate(); return; }
            var m = Menus.New(); foreach (TabPage p in t.TabPages.Cast<TabPage>().Where(Hidden).ToList()) { var q = p; int c = count(p); bool other = false; var i = Menus.Add(m, p.Text, () => { if (other) return; t.SelectedTab = q; Later(); });
                i.MouseDown += (s, e) => other = e.Button != MouseButtons.Left; i.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) return; var at = Cursor.Position; m.Close(); bool right = e.Button == MouseButtons.Right, wheel = e.Button == MouseButtons.Middle; t.BeginInvoke((Action)(() => View.Try("숨은 탭 메뉴", () => { if (right) TabMenu(q, at); else if (wheel) { View.Call(t.Parent, "CloseTab", t.TabPages.IndexOf(q)); Later(); } }))); };
                if (c > 0) i.ShortcutKeyDisplayString = "● " + (c > 99 ? "99+" : c.ToString()); i.ToolTipText = (string.IsNullOrEmpty(q.ToolTipText) ? "" : q.ToolTipText + "\n") + (q.Text.StartsWith("[고정]") ? "오른쪽 클릭: 탭 메뉴" : "오른쪽 클릭: 탭 메뉴 · 휠 단추 클릭: 닫기"); }
            m.Show(this, new Point(Width - m.PreferredSize.Width, Height + 2));
        }
        // 숨은 탭도 보이는 탭과 같은 메뉴. 본체는 고른 탭에 하는 두 가지(즐겨찾기·경로 복사)만 그 탭으로 옮긴 뒤 한다
        void TabMenu(TabPage p, Point at)
        {
            int n = t.TabPages.IndexOf(p); if (n < 0) return; var pane = t.Parent; var m = (ContextMenuStrip)View.Call(pane, "BuildTabMenu", n); m.ShowItemToolTips = true;
            PickClose.Guard(m); PickClose.Fix(m, pane, t, p);
            Func<string, string> say = s => (string)View.Call(Live.Kind("L"), "T", s);
            Action<string, string> swap = (text, what) =>
            {
                var old = m.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == say(text)); if (old == null) return; int k = m.Items.IndexOf(old);
                var mine = new ToolStripMenuItem(old.Text, old.Image, (s, e) => View.Try(text, () => { View.Call(View.Main, "SetActive", pane, true); t.SelectedTab = p; Later(); View.Call(View.Main, what); })) { ToolTipText = old.ToolTipText, ShortcutKeyDisplayString = old.ShortcutKeyDisplayString }; m.Items.RemoveAt(k); m.Items.Insert(k, mine);
            };
            swap("즐겨찾기에 추가", "AddFavorite"); swap("폴더 경로 복사", "CopyPath"); m.Items.Insert(0, new ToolStripMenuItem("이 탭 보기", null, (s, e) => View.Try("탭 보기", () => { t.SelectedTab = p; Later(); })) { ToolTipText = "숨어 있는 이 탭을 앞으로 가져와요." }); m.Closed += (s, e) => Later(true); Menus.Last = m; m.Show(at);
        }
        // 시험: 목록을 펴고 그 줄에 진짜 마우스 신호를 보낸다(k: 0x201 왼쪽 · 0x204 오른쪽 · 0x207 휠 단추)
        public void TestClick(string name, int k)
        {
            Press(2); var m = Menus.Last; var i = m.Items.Cast<ToolStripItem>().First(x => x.Text.Contains(name)); IntPtr at = (IntPtr)((i.Bounds.Y + i.Height / 2) << 16 | (i.Bounds.X + 40));
            SendMessage(m.Handle, 0x200, IntPtr.Zero, at); SendMessage(m.Handle, k, (IntPtr)(k == 0x201 ? 1 : k == 0x204 ? 2 : 16), at); SendMessage(m.Handle, k + 1, IntPtr.Zero, at);
        }
        public string TestMenu(string name) { TabMenu(t.TabPages.Cast<TabPage>().First(x => x.Text.Contains(name)), t.PointToScreen(new Point(40, 40))); return string.Join(" | ", Menus.Last.Items.Cast<ToolStripItem>().Select(i => i.Text).ToArray()); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Color bar = Theme.Toolbar, edge = Strip.EdgeOn(bar); g.Clear(bar); g.SmoothingMode = SmoothingMode.AntiAlias; var c = Cells; int x = 0;
            using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6 * K))
            {
                var s = g.Save(); g.SetClip(path);
                for (int i = 0; i < 3; i++)
                {
                    bool can = Can(i); Color face = can ? Strip.FaceOn(bar, false, i == hot, i == down, true) : bar, ink = can ? Strip.Ink(Theme.Text, face) : Theme.Mix(Strip.Ink(Theme.Text, bar), bar, 0.62); using (var b = new SolidBrush(face)) g.FillRectangle(b, x, 0, c[i], Height);
                    if (i < 2) Dress.Chevron(g, x + c[i] / 2f, Height / 2f, K, ink, i + 2);
                    else
                    {
                        int y = x + (int)(7 * K); if (news > 0) { using (var b = new SolidBrush(TabAlert.Dot(face))) g.FillEllipse(b, x + 4 * K, Height / 2f - 3 * K, 6 * K, 6 * K); y = x + (int)(12 * K); }
                        TextRenderer.DrawText(g, "+" + hidden, Theme.Ui(8.5f, FontStyle.Bold), new Rectangle(y, 0, c[2] - (y - x) - (int)(14 * K), Height), ink, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine); Dress.Chevron(g, Width - 10 * K, Height / 2f, 0.8f * K, ink, 0);
                    }
                    if (i > 0) { g.SmoothingMode = SmoothingMode.None; using (var p = new Pen(edge)) g.DrawLine(p, x, 0, x, Height); g.SmoothingMode = SmoothingMode.AntiAlias; }
                    x += c[i];
                }
                g.Restore(s); using (var p = new Pen(edge)) g.DrawPath(p, path);
            }
        }
        public string TestState() { return Visible ? "보임 자리" + Pos + " 숨은" + hidden + " 소식" + news + (left ? " <" : "") + (right ? " >" : "") + " 마지막 탭 끝 " + t.GetTabRect(t.TabCount - 1).Right + "/" + (Left - t.Left) + " 고른 탭 " + t.GetTabRect(Math.Max(0, t.SelectedIndex)) : "안 보임"; }
        public string TestPress(int n) { Press(n); return n == 2 && Menus.Last != null ? string.Join(" | ", Menus.Last.Items.Cast<ToolStripMenuItem>().Select(i => i.Text + " " + i.ShortcutKeyDisplayString).ToArray()) : TestState(); }
    }

    // 탭을 연 뒤 줄 표시: 새 파일·수정된 줄이 한 번 밝아지고 '새 파일'/'수정됨'이 남는다. 그 줄을 누르면 사라진다.
    static class RowMarks
    {
        sealed class Run { public object Rows; public ListView List; public DateTime Wait, Start; public HashSet<string> Names; }
        static readonly Dictionary<string, Dictionary<string, bool>> labels = new Dictionary<string, Dictionary<string, bool>>(StringComparer.OrdinalIgnoreCase);      // lock (labels): 뒤쪽 쓰레드도 봄
        static readonly ConditionalWeakTable<object, object> hooked = new ConditionalWeakTable<object, object>(); static readonly List<Run> runs = new List<Run>(); static Timer anim; public static int Flashes;
        public static void Install()
        {
            anim = new Timer { Interval = 33 }; anim.Tick += (s, e) => { try { Frame(); } catch (Exception ex) { runs.Clear(); anim.Stop(); View.Log("줄 표시: " + ex); } }; NewFiles.Opened += Open;
        }
        public static Color Paint(bool added)
        {
            var p = View.Get(View.KK.GetType("KanKan.ExplorerTheme"), "Palette"); Color c = (Color)View.Get(p, added ? "Ok" : "Warn"), s = Theme.Surface; if (Strip.Contrast(c, s) < 3) c = Dress.Nudge(c, s, 3);
            for (int i = 0; i < 12 && Strip.Contrast(Strip.Best(c), c) < 4.5; i++) c = Theme.Mix(c, Strip.Best(c) == Color.White ? Color.Black : Color.White, 0.08); return c;
        }
        public static bool? Label(string folder, string name) { lock (labels) { Dictionary<string, bool> d; bool v; return labels.TryGetValue(folder, out d) && d.TryGetValue(name, out v) ? v : (bool?)null; } }
        static void Open(string path, List<NewFiles.Item> items, bool watching)
        {
            lock (labels) { Dictionary<string, bool> d; if (!labels.TryGetValue(path, out d)) labels[path] = d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); foreach (var i in items) { bool was; d[i.Name] = i.Added || d.TryGetValue(i.Name, out was) && was; } }
            bool host = watching && (bool)View.Get(View.Main, "FlashExternalChanges");                         // 보고 있던 폴더는 본체가 이미 줄을 반짝였음 → 글자 표시만
            foreach (object pane in (Array)View.Get(View.Main, "panes"))
            {
                if (pane == null) continue; var h = View.Get(pane, "Current"); if (h == null || !string.Equals(View.Get(h, "ParsingName") as string, path, StringComparison.OrdinalIgnoreCase)) continue; var rows = View.Get(h, "fileRows"); if (rows == null) continue;
                var list = (ListView)View.Get(rows, "list"); Hook(list); list.Invalidate(); if (host || !TabAlert.Moving) continue;
                ((HashSet<string>)View.Get(rows, "newFilePaths")).Clear(); runs.RemoveAll(r => r.Rows == rows); runs.Add(new Run { Rows = rows, List = list, Wait = DateTime.UtcNow.AddSeconds(12), Names = new HashSet<string>(items.Select(i => System.IO.Path.Combine(path, i.Name)), StringComparer.OrdinalIgnoreCase) }); anim.Start();
            }
        }
        static void Hook(ListView list)
        {
            object x; if (hooked.TryGetValue(list, out x)) return; hooked.Add(list, list);
            list.DrawSubItem += (s, e) => { if (e.ColumnIndex == 0) try { Draw(e.Graphics, list, e.Item, e.Bounds); } catch { } };
            list.DrawItem += (s, e) => { if (list.View != System.Windows.Forms.View.Details) try { Draw(e.Graphics, list, e.Item, e.Bounds); } catch { } };
            list.MouseDown += (s, e) => { var i = list.GetItemAt(e.X, e.Y); if (i != null) Off(i, list); }; list.ItemActivate += (s, e) => { foreach (ListViewItem i in list.SelectedItems) Off(i, list); };
        }
        static bool Find(string p, out Dictionary<string, bool> d, out string name) { d = null; name = null; int cut = p == null ? -1 : p.LastIndexOf('\\'); if (cut < 0) return false; name = p.Substring(cut + 1); return labels.TryGetValue(p.Substring(0, cut), out d) || labels.TryGetValue(p.Substring(0, cut + 1), out d); }
        static void Off(ListViewItem i, ListView list) { Dictionary<string, bool> d; string n; lock (labels) if (Find(i.Tag as string, out d, out n) && d.Remove(n)) list.Invalidate(i.Bounds); }
        static void Draw(Graphics g, ListView list, ListViewItem i, Rectangle cell)
        {
            Dictionary<string, bool> d; string n; bool added; lock (labels) if (labels.Count == 0 || !Find(i.Tag as string, out d, out n) || !d.TryGetValue(n, out added)) return;
            string w = added ? "새 파일" : "수정됨"; Font f = Theme.Ui(8f, FontStyle.Bold); var z = TextRenderer.MeasureText(w, f, new Size(200, 99), TextFormatFlags.NoPadding); bool table = list.View == System.Windows.Forms.View.Details; if (table) cell.Width = Math.Min(cell.Width, list.Columns[0].Width);
            int h = Math.Min(z.Height + 2, cell.Height - 2), wide = z.Width + 10, right = table ? Math.Min(cell.Right - 38, list.ClientSize.Width - 4) : cell.Right - 4; var r = new Rectangle(right - wide, table ? cell.Y + (cell.Height - h) / 2 : cell.Y + 3, wide, h); if (r.X < cell.X + 30) return;      // 오른쪽 38 은 파일 종류 딱지 자리
            Color back = Paint(added); var s = g.Save(); Dress.Box(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), 4, back, back, 1); g.Restore(s); TextRenderer.DrawText(g, w, f, r, Strip.Best(back), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        static void Frame()
        {
            foreach (var r in runs.ToList())
            {
                if (r.List.IsDisposed) { runs.Remove(r); continue; }
                var set = (HashSet<string>)View.Get(r.Rows, "sparklingRows");
                if (r.Start == DateTime.MinValue)                                                             // 목록이 다 읽힐 때까지 기다림
                {
                    if (!r.List.Items.Cast<ListViewItem>().Any(i => i.Tag is string && r.Names.Contains((string)i.Tag))) { if (DateTime.UtcNow > r.Wait) runs.Remove(r); continue; }
                    r.Start = DateTime.UtcNow; Flashes++; var old = View.Get(r.Rows, "flashedRows") as HashSet<string>; if (old != null) old.ExceptWith(r.Names);
                }
                double x = (DateTime.UtcNow - r.Start).TotalSeconds / 2.4; if (x >= 1) { set.ExceptWith(r.Names); View.Set(r.Rows, "sparkle", 0.0); r.List.Invalidate(); runs.Remove(r); continue; }
                set.UnionWith(r.Names); double v = Math.Sin(Math.PI * x); View.Set(r.Rows, "sparkle", v * v * (TabAlert.Power == 0 ? 0.28 : 0.5)); foreach (ListViewItem i in Shown(r.List)) if (i.Tag is string && r.Names.Contains((string)i.Tag)) r.List.Invalidate(i.Bounds);
            }
            if (runs.Count == 0) anim.Stop();
        }
        static IEnumerable<ListViewItem> Shown(ListView l)
        {
            if (l.View != System.Windows.Forms.View.Details) { foreach (ListViewItem i in l.Items) yield return i; yield break; }
            var top = l.TopItem; if (top == null) yield break; for (int i = top.Index; i < l.Items.Count; i++) { if (l.Items[i].Bounds.Y > l.Height) yield break; yield return l.Items[i]; }
        }
        public static string TestState() { lock (labels) return "줄 반짝임 " + Flashes + "번 " + string.Join(" / ", labels.Where(l => l.Value.Count > 0).Select(l => System.IO.Path.GetFileName(l.Key) + "{" + string.Join(", ", l.Value.Take(6).Select(v => (v.Value ? "새 파일 " : "수정됨 ") + v.Key).ToArray()) + (l.Value.Count > 6 ? " … " + l.Value.Count + "개" : "") + "}").ToArray()); }
        public static void TestClick(int pane, string name) { foreach (var l in Dress.All(Probe.PaneAt(pane)).OfType<ListView>().Where(v => v.Visible)) foreach (ListViewItem i in l.Items) if (i.Text == name) { Probe.Click(l, i.Bounds.X + 40, i.Bounds.Y + i.Bounds.Height / 2, 0); return; } }
    }
}
