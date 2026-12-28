using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.19.1 미리보기 도구 모음(C안). 칸칸의 원래 단추 줄(bar)은 그대로 살려 두고(보임·사용 가능·동작·포커스·설명의 원본),
    // 빈 Region 으로 화면에서만 감춘 뒤 같은 자리에 이 줄을 그린다. 누르면 원래 단추를 누른다 → 기능은 안 바뀜.
    // 미리보기 칸·창으로 보기·검색 창이 모두 이 코드 하나를 쓴다. 끄기: data\kankanview.txt 에 toolbar=0
    static class Strips
    {
        static readonly Dictionary<Control, Strip> all = new Dictionary<Control, Strip>();
        static Timer timer;
        static Type panelType;

        public static void Install()
        {
            if (!Prefs.On("toolbar")) return;
            panelType = View.KK.GetType("KanKan.PreviewPanel");
            Attach((Control)View.Get(View.Main, "preview"));
            timer = new Timer { Interval = 100 };
            timer.Tick += (s, e) => { try { Tick(); } catch (Exception ex) { View.Log("strip: " + ex.Message); } };
            timer.Start();
        }

        public static IEnumerable<Control> Panels { get { return all.Keys.ToList(); } }
        public static Strip Of(Control panel) { Strip s; return all.TryGetValue(panel, out s) ? s : null; }

        public static Strip Attach(Control panel)
        {
            Strip s;
            if (panel == null || all.TryGetValue(panel, out s)) return panel == null ? null : all[panel];
            s = new Strip(panel);
            all[panel] = s;
            panel.Disposed += (o, e) => { all.Remove(panel); };
            s.Sync();
            return s;
        }

        static void Tick()
        {
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) Seek(f, 0);
            SyncAll();
        }
        public static void SyncAll() { foreach (var s in all.Values.ToList()) if (!s.IsDisposed) s.Sync(); }

        static void Seek(Control c, int depth)
        {
            if (panelType.IsInstanceOfType(c)) { Attach(c); return; }
            if (depth > 6) return;
            foreach (Control k in c.Controls) if (k.HasChildren) Seek(k, depth + 1);
        }
    }

    sealed class Cell
    {
        public Control Src;            // 원래 단추(누름·보임·사용 가능의 원본)
        public string Icon;            // 아이콘 이름, 없으면 글자
        public Func<bool> On;          // 켜짐 = 강조색
        public bool Accent;
        public Action Do;              // 원래 단추 대신 할 일(있으면)
        public bool Wide;              // 자리가 넉넉하면 아이콘 대신 이름을 보임(창으로 보기 단추)
        public Func<string> Off;       // 못 쓰는 까닭(없으면 null). 있으면 단추를 끄고 설명에 보여 줌
        public int Kind;               // 0 단추, 1 쪽 번호 칸, 2 찾을 말 칸
        public Rectangle R;
    }

    sealed class Group { public List<Cell> Cells = new List<Cell>(); public bool Break; public Rectangle R; public List<Cell> Shown = new List<Cell>(); }

    sealed class Strip : Control, IMessageFilter
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetFocus();

        public readonly Control Panel;
        public readonly PicFind Find;
        public readonly PicTools Tools;
        public readonly Wheel Wheel;
        public readonly Freeze Freeze; public readonly Blocks Blocks; public readonly PageOut Out; public readonly PageMarks Marks; public readonly SheetTabs Tabs;
        readonly Cell starCell;
        public string File { get { return View.Get(Panel, "key") as string; } }
        string flash = "", said = ""; DateTime flashUntil;
        public void Flash(string text, double seconds) { flash = text; flashUntil = DateTime.Now.AddSeconds(seconds); if (!IsDisposed) Sync(); }
        public void Unflash() { flash = ""; }
        public Rectangle RectOf(Control src) { var c = groups.SelectMany(g => g.Shown).FirstOrDefault(x => x.Src == src); return c == null ? ClientRectangle : c.R; }
        public bool Slave; public Strip Master;      // 창으로 보기의 오른쪽 문서(Ctrl+F 는 왼쪽이 받음). Master = 두 쪽 보기에서 휠을 넘겨줄 왼쪽
        public static Control Touched;               // 마지막으로 휠·누르기를 받은 미리보기(같이 넘길 때 이쪽이 이끎)
        public int PageStep = 1;                     // 두 쪽 보기 = 2
        // 비교: Caption = 왼쪽 파일 이름 줄(오른쪽 반은 비워 둠), Compact = 오른쪽 문서의 짧은 줄(쪽 이동 + 파일 이름)
        public string Caption; public int CaptionWidth; public Rectangle CaptionRect { get; private set; }
        public bool Compact; public string Tail = ""; Rectangle tailRect;
        bool narrow; Group navGroup;
        readonly FlowLayoutPanel bar;
        readonly Control nav;
        readonly List<Group> groups = new List<Group>();
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 15000 };
        readonly object oldTips;
        readonly TextBox number = new TextBox { BorderStyle = BorderStyle.None, Visible = false, TextAlign = HorizontalAlignment.Center, MaxLength = 7, AccessibleName = "쪽 번호 바로 입력" };
        public readonly TextBox Query = new TextBox { BorderStyle = BorderStyle.None, Visible = false, AccessibleName = "미리보기에서 찾을 말" };
        readonly Cell navCell; readonly Group queryRow;
        Cell hot, down;
        string tipShown, signature = "";
        Font bold; string boldKey;
        Rectangle messageRect;
        public string Message = "", Note = "";       // Note = 작은 글씨 덧붙임
        Rectangle noteRect;
        int navNow, navMax; string navTail = "";
        public bool Editing { get { return number.Visible; } }

        public Strip(Control panel)
        {
            Panel = panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Name = "kkviewStrip";
            AccessibleName = "미리보기 도구 모음";
            bar = (FlowLayoutPanel)View.Get(panel, "bar");
            nav = (Control)View.Get(panel, "pdfNavigation");
            oldTips = View.Get(panel, "tips");
            Find = new PicFind(this); Tools = new PicTools(this); Wheel = new Wheel(this); Freeze = new Freeze(this); Blocks = new Blocks(this); Out = new PageOut(this); Marks = new PageMarks(this); Tabs = new SheetTabs(this);

            bool big = (bool)View.Get(panel, "enlargedWindow");
            navCell = new Cell { Kind = 1, Src = nav };
            navGroup = Add(false, B("pdfPrevious", "back"), navCell, B("pdfNext", "forward"));
            navGroup.Cells[0].Do = () => Turn(-1); navGroup.Cells[2].Do = () => Turn(1);
            var zoom = Add(false, B("smaller", "minus"), B("bigger", "plus"), B("fit", "fit"), B("drag", "move"), B("large", "open"), B("viewMode", "eye"));
            // 원래 보기에서만 나오는 − + (Zoom.cs)
            foreach (var pair in new[] { new[] { "kkviewZoomIn", "plus" }, new[] { "kkviewZoomOut", "minus" } })
            {
                var c = bar.Controls.Find(pair[0], false).FirstOrDefault();
                if (c != null) zoom.Cells.Insert(0, new Cell { Src = c, Icon = pair[1] });
            }
            if (Prefs.On("bigwin")) { var large = zoom.Cells.First(c => c.Icon == "open"); if (!big) large.Do = () => BigWin.Open(Panel); }
            Add(false, B("info", null));
            Add(false, new Cell { Src = Tools.TurnButton }, new Cell { Src = Tools.CheckButton, On = () => Tools.Checker });
            Add(!big, B("spotButton", null));
            Add(false, B("pdfRetry", "undo"));
            Add(false, new Cell { Src = Find.FindButton, Accent = true });
            Add(false, new Cell { Src = Find.ReadButton });
            Add(false, new Cell { Src = Blocks.Back, Off = Blocks.OffBack }, new Cell { Src = Blocks.Next, Off = Blocks.OffNext });
            Add(false, new Cell { Src = Freeze.Button, Icon = "freeze", On = () => Freeze.Picking || Freeze.On, Off = Freeze.Off });
            Add(false, new Cell { Src = Out.Button, Icon = "pageout", Off = Out.Off }, starCell = new Cell { Src = Marks.StarButton, Icon = "star", On = () => Marks.Starred, Off = Marks.Off }, new Cell { Src = Marks.ListButton, Icon = "list", Off = Marks.Off });
            queryRow = Add(true, new Cell { Kind = 2, Src = Find.NextButton }, new Cell { Src = Find.PrevButton, Icon = "up" }, new Cell { Src = Find.NextButton, Icon = "down" }, new Cell { Src = Find.CloseButton, Icon = "close" });

            Controls.Add(number); Controls.Add(Query); Controls.Add(Tabs);
            number.KeyPress += (s, e) => { if (!char.IsControl(e.KeyChar) && !(e.KeyChar >= '0' && e.KeyChar <= '9')) e.Handled = true; };
            number.TextChanged += (s, e) => { string t = Regex.Replace(number.Text, "[^0-9]", ""); if (t != number.Text) { number.Text = t; number.SelectionStart = t.Length; } };
            number.MouseWheel += (s, e) => { Step(e.Delta > 0 ? 1 : -1); var h = e as HandledMouseEventArgs; if (h != null) h.Handled = true; };
            number.LostFocus += (s, e) => EndEdit(false);
            Query.TextChanged += (s, e) => Find.QueryChanged();

            bar.AutoSize = false;
            var none = new Region(); none.MakeEmpty(); bar.Region = none;
            bar.SuspendLayout();        // 이 줄은 이제 안 보이고 이 Strip 이 대신 그린다 → 단추가 켜지고 꺼질 때마다 자리를 다시 재던 것을 쉼
            panel.Controls.Add(this);          // 맨 뒤에 둠: 칸칸이 정한 칸 순서(EnsureDockOrder)를 건드리지 않음
            bar.LocationChanged += (s, e) => Place();
            bar.SizeChanged += (s, e) => { Place(); Sync(); };
            bar.VisibleChanged += (s, e) => Sync();
            nav.TextChanged += (s, e) => Sync();
            FilterFirst();
            Disposed += (s, e) => { Application.RemoveMessageFilter(this); tips.Dispose(); Find.Dispose(); Tools.Dispose(); Freeze.Forget(); if (bold != null) bold.Dispose(); };
        }

        // 칸칸의 미리보기 필터가 휠을 먼저 먹어(확대) 버린다 → 이 필터를 맨 앞에 둔다(나머지 차례는 그대로)
        void FilterFirst()
        {
            Application.AddMessageFilter(this);
            try
            {
                object ctx = typeof(Application).GetNestedType("ThreadContext", View.All).GetMethod("FromCurrent", View.All).Invoke(null, null);
                var others = ((System.Collections.IEnumerable)View.Get(ctx, "messageFilters")).Cast<IMessageFilter>().Where(f => f != this).ToList();
                foreach (var f in others) Application.RemoveMessageFilter(f);
                foreach (var f in others) Application.AddMessageFilter(f);
            }
            catch (Exception e) { View.Log("filter: " + e.Message); }
        }

        void Turn(int by)
        {
            if (SheetMode && Tabs.Known) { Tabs.Step(by); return; }
            if (PageStep == 1) { ((Button)(by < 0 ? navGroup.Cells[0] : navGroup.Cells[2]).Src).PerformClick(); return; }
            int to = navNow + by * PageStep; if (to >= 1 && to <= navMax) Jump(to); else if (to < 1) Jump(1);
        }

        Cell B(string field, string icon) { return new Cell { Src = (Control)View.Get(Panel, field), Icon = icon }; }
        Group Add(bool brk, params Cell[] cells) { var g = new Group { Break = brk }; g.Cells.AddRange(cells); groups.Add(g); return g; }

        // 창으로 보기 전용 덩어리(BigWin 이 부름). 원래 단추를 하나 만들어 포커스·설명을 맡긴다.
        public Control Extra(Group into, string name, string icon, string tip, Action click, Func<bool> on, Func<string> off = null)
        {
            var b = MakeButton(name, tip, click);
            b.Visible = true;
            into.Cells.Add(new Cell { Src = b, Icon = icon, On = on, Wide = true, Off = off });
            return b;
        }
        public Group ExtraGroup(bool brk) { var g = Add(brk); groups.Remove(g); groups.Insert(groups.IndexOf(queryRow), g); return g; }
        public Control MakeButton(string name, string tip, Action click)
        {
            var b = (Control)View.Call(Panel, "BarButton", name, null, tip, click);
            b.Visible = false;
            return b;
        }

        // ── 색: 스킨에서 계산 ──
        static double Lin(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        internal static double Lum(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        internal static Color Best(Color back) { return Contrast(Color.White, back) >= Contrast(Color.Black, back) ? Color.White : Color.Black; }
        internal static Color Ink(Color want, Color back) { return Contrast(want, back) >= 4.5 ? want : Best(back); }
        internal Color Base { get { return Panel.BackColor.A == 255 ? Panel.BackColor : Theme.Toolbar; } }
        public Color Face(bool accent, bool hover, bool press, bool enabled) { return FaceOn(Base, accent, hover, press, enabled); }      // 다른 부품도 같은 색을 쓰게 바탕을 받는 것을 따로 둠
        internal static Color FaceOn(Color Base, bool accent, bool hover, bool press, bool enabled)
        {
            if (SystemInformation.HighContrast) return accent || hover ? SystemColors.Highlight : SystemColors.Control;
            Color text = Theme.Text;
            Color f = accent ? Theme.Accent : Lum(Base) < 0.2 ? Theme.Mix(Base, text, 0.15) : Theme.Mix(Base, Color.White, 0.85);
            if (!accent && Lum(Base) < 0.2 && Contrast(text, Theme.Mix(f, text, 0.11)) < 4.5 && Lum(text) > 0.5) f = Theme.Mix(Base, Color.Black, 0.25);      // 중간 밝기의 어두운 스킨(벽돌 등): 더 밝히면 흰 글자가 안 읽혀 어둡게
            if (enabled && (hover || press)) f = Theme.Mix(f, accent ? Best(f) : text, press ? 0.22 : 0.11);
            return f;
        }
        public Color Edge() { return EdgeOn(Base); }
        internal static Color EdgeOn(Color Base)
        {
            if (SystemInformation.HighContrast) return SystemColors.WindowText;
            Color f = FaceOn(Base, false, false, false, true), e = Theme.Mix(f, Theme.Text, 0.40);
            for (double t = 0.45; Contrast(e, Base) < 3.0 && t <= 1.0; t += 0.05) e = Theme.Mix(f, Theme.Text, t);   // 스킨 바탕과 3:1 이상
            return e;
        }
        public Color InkOn(Color face, bool accent) { return SystemInformation.HighContrast ? SystemColors.ControlText : accent ? Best(face) : Ink(Theme.Text, face); }

        // ── 크기 ──
        int Hgt { get { return Math.Max(22, (int)Math.Round(((Control)View.Get(Panel, "pdfPrevious")).Height * 30 / 28.0)); } }
        float K { get { return Hgt / 30f; } }
        internal int Px(double v) { return (int)Math.Round(v * K); }
        internal Font Bold
        {
            get
            {
                Font f = Theme.Ui(9f, FontStyle.Bold);     // 칸칸이 캐시해 쓰는 글꼴이라 복사해서 씀(지우면 단추 배치가 깨짐)
                string key = f.Name + f.Size;
                if (key != boldKey) { if (bold != null) bold.Dispose(); bold = (Font)f.Clone(); boldKey = key; }
                return bold;
            }
        }
        Font Small { get { return Theme.Ui(8f, FontStyle.Regular); } }
        const TextFormatFlags Flat = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        internal int W(string s) { return s.Length == 0 ? 0 : TextRenderer.MeasureText(s, Bold, new Size(9999, 99), Flat).Width; }

        void ReadNav()
        {
            navNow = navMax = 0; navTail = nav.Text ?? "";
            var m = Regex.Match(navTail, @"^\D*(\d+)\s*/\s*(\d+)(.*)$");
            if (!m.Success) return;
            navNow = int.Parse(m.Groups[1].Value); navMax = int.Parse(m.Groups[2].Value);
            bool sheet = SheetMode;
            if (sheet && Tabs.Known) { navMax = Tabs.Count; navNow = Tabs.PlaceOf((int)View.Get(View.Get(Panel, "direct"), "SheetIndex")); navTail = " / " + navMax + "시트" + (Tabs.Small ? " ▾" : Tabs.Open ? "" : m.Groups[3].Value); return; }      // 숨긴 시트는 세지 않음 · 이름은 시트 줄에 있음
            navTail = " / " + navMax + (sheet ? "시트" + m.Groups[3].Value : m.Groups[3].Value);
        }
        public bool SheetMode { get { try { return (bool)View.Get(Panel, "SheetMode") && !(bool)View.Get(Panel, "useWindowsThumbnail"); } catch { return false; } } }
        public bool Busy { get { return (bool)View.Get(Panel, "pdfBusy"); } }
        bool CanJump { get { return navMax > 1 && !Busy; } }

        bool Shown(Cell c)
        {
            if (Compact && !navGroup.Cells.Contains(c) && c.Icon != "undo") return false;
            if (c.Kind == 2) return Find.Open;
            return c.Src.Visible;
        }
        string Label(Cell c) { return c.Src.Text; }
        bool WordsFor(Cell c) { return c.Icon == null || c.Wide && !narrow || c.Icon == "eye" && c.Src.Text == "그래도 보기"; }
        int WidthOf(Cell c)
        {
            if (c.Kind == 1) return navMax == 0 ? W(navTail) + Px(20) : Math.Max(W(navNow.ToString()), W(new string('0', navMax.ToString().Length))) + Px(6) + W(navTail) + Px(18);
            if (c.Kind == 2) return Px(130);
            return WordsFor(c) ? W(Label(c)) + Px(22) : Px(34);
        }

        void Place() { if (Bounds != bar.Bounds) Bounds = bar.Bounds; }

        bool syncing;
        public void Sync()
        {
            if (syncing || IsDisposed || Panel.IsDisposed || bar.IsDisposed) return;
            syncing = true;
            try
            {
                Find.Track(); Tools.Track(); Wheel.Track(); Freeze.Track(); Blocks.Track(); Out.Track(); Marks.Track(); Tabs.Track(); Fix();
                starCell.Icon = Marks.Starred ? "starred" : "star";
                said = Freeze.Say; if (said.Length == 0) said = flash.Length > 0 && DateTime.Now < flashUntil ? flash : Message; if (said.Length == 0) said = Marks.Say;
                if (Visible != bar.Visible) Visible = bar.Visible;
                if (!bar.Visible) { if (Editing) EndEdit(false); return; }
                ReadNav();
                if (SheetMode && Tabs.Known && !Busy) for (int i = 0; i < 3; i += 2) { bool can = Tabs.StepTo(i - 1) >= 0; if (navGroup.Cells[i].Src.Enabled != can) navGroup.Cells[i].Src.Enabled = can; }
                if (Editing && !CanJump) EndEdit(false);
                int h = Hgt, gap = Px(6), x = 0, y = 0, width = Math.Max(60, bar.Width);
                foreach (var c in groups.SelectMany(g => g.Cells)) if (c.Off != null) { bool can = c.Off() == null; if (c.Src.Enabled != can) c.Src.Enabled = can; }
                narrow = false;
                var wide = groups.Where(g => g.Cells.Any(c => c.Wide && c.Src.Visible)).ToList();
                if (wide.Count > 0) narrow = wide.Sum(g => g.Cells.Where(Shown).Sum(c => WidthOf(c)) + 1 + gap) - gap > width;
                bool first = true, wrapped = false;     // 윗줄이 이미 넘쳐 줄이 바뀌었으면 정해 둔 줄바꿈은 건너뜀(세 줄 → 두 줄)
                foreach (var g in groups)
                {
                    g.Shown = g.Cells.Where(Shown).ToList();
                    if (g == queryRow) wrapped = false;
                    bool brk = g.Break && !first && !wrapped;
                    if (g.Break) wrapped = false;
                    if (g.Shown.Count == 0) { g.R = Rectangle.Empty; if (brk && x > 0 && g != queryRow) { x = 0; y += h + gap; } continue; }
                    int w = g.Shown.Sum(c => WidthOf(c)) + 1;
                    if (x > 0 && (brk || x + w > width)) { if (!brk) wrapped = true; x = 0; y += h + gap; }        // 덩어리째로만 줄을 바꿈
                    var box = g.Shown.FirstOrDefault(c => c.Kind != 0);
                    int cut = Math.Max(0, w - width);
                    g.R = new Rectangle(x, y, w - cut, h);
                    int cx = x;
                    foreach (var c in g.Shown) { int cw = WidthOf(c) - (c == box ? cut : 0); c.R = new Rectangle(cx, y, cw, h); cx += cw; }
                    x += w + gap; first = false;
                }
                int total = x > 0 ? y + h : y;
                messageRect = noteRect = tailRect = CaptionRect = Rectangle.Empty;
                if (Compact) { tailRect = new Rectangle(x + Px(2), 0, Math.Max(0, width - x - Px(2)), h); total = Math.Max(total, h); }
                else if (said.Length > 0)
                {
                    Size one = TextRenderer.MeasureText(said, Bold);
                    if (queryRow.Shown.Count > 0 && queryRow.R.Right + gap + one.Width + 4 <= width)      // 자리가 있으면 찾을 말 칸 옆에
                        messageRect = new Rectangle(queryRow.R.Right + gap, queryRow.R.Y + (h - one.Height) / 2, width - queryRow.R.Right - gap, one.Height);
                    else
                    {
                        int mh = TextRenderer.MeasureText(said, Bold, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                        messageRect = new Rectangle(0, total + Px(4), width, mh); total = messageRect.Bottom;
                    }
                }
                if (Note.Length > 0 && said.Length > 0 && said == Message && !Compact)
                {
                    Size one = TextRenderer.MeasureText(Note, Small);
                    int after = messageRect.X + TextRenderer.MeasureText(Message, Bold).Width + Px(2);
                    if (messageRect.Height < one.Height * 2 && after + one.Width <= width) noteRect = new Rectangle(after, messageRect.Bottom - one.Height, one.Width, one.Height);
                    else { noteRect = new Rectangle(0, total + Px(2), width, one.Height); total = noteRect.Bottom; }
                }
                bool sheets = Tabs.Open;
                if (sheets) { Tabs.Lay(new Rectangle(0, total + gap, width, h)); total = Tabs.Bottom; }
                if (Tabs.Visible != sheets) Tabs.Visible = sheets;
                if (Caption != null) { CaptionRect = new Rectangle(0, total + gap, Math.Max(10, CaptionWidth), h); total = CaptionRect.Bottom; }
                total += Px(6);
                if (bar.AutoSize) bar.AutoSize = false;
                if (bar.Height != total) bar.Height = total;
                Place();
                var q = groups.SelectMany(g => g.Shown).FirstOrDefault(c => c.Kind == 2);
                if (q != null)
                {
                    Dress(Query);
                    Query.SetBounds(q.R.X + Px(8), q.R.Y + (h - Query.PreferredHeight) / 2, Math.Max(20, q.R.Width - Px(14)), Query.PreferredHeight);
                }
                if (Query.Visible != (q != null)) Query.Visible = q != null;
                if (Editing) PlaceEditor();
                var sb = new System.Text.StringBuilder();
                foreach (var g in groups) foreach (var c in g.Shown) sb.Append(c.R).Append(Label(c)).Append(c.Src.Enabled).Append(c.Src.Focused).Append(c.On != null && c.On());
                sb.Append(Base.ToArgb()).Append(Theme.Text.ToArgb()).Append(Theme.Accent.ToArgb()).Append(Theme.Surface.ToArgb()).Append(said).Append(Marks.Starred).Append(messageRect).Append(Note).Append(noteRect).Append(Caption).Append(CaptionRect).Append(Compact ? Tail + tailRect : "").Append(narrow).Append(nav.Text);
                string now = sb.ToString();
                if (now != signature) { signature = now; Invalidate(); }
            }
            finally { syncing = false; }
        }

        // 아래 설명 글의 "휠로 확대"를 지금 동작에 맞춤
        void Fix()
        {
            var d = (Control)View.Get(Panel, "details"); string now = d.Text, want = Wheel.Say(now.Replace("Ctrl+휠로 확대", "\u0001")).Replace("\u0001", "Ctrl+휠로 확대");
            if (want != now) d.Text = want;
        }

        void Dress(TextBox t)
        {
            if (t.BackColor != Theme.Surface) t.BackColor = Theme.Surface;
            Color ink = Ink(Theme.Text, Theme.Surface);
            if (t.ForeColor != ink) t.ForeColor = ink;
            if (t.Font != Bold) t.Font = Bold;
        }

        // ── 그리기 ──
        protected override void OnPaintBackground(PaintEventArgs e) { using (var b = new SolidBrush(Base)) e.Graphics.FillRectangle(b, ClientRectangle); }
        protected override void OnPaint(PaintEventArgs e)
        {
            try { Draw(e.Graphics); } catch (Exception ex) { View.Log("strip paint: " + ex.Message); }
        }

        void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color edge = Edge(), back = Base;
            foreach (var grp in groups)
            {
                if (grp.Shown.Count == 0) continue;
                var r = new RectangleF(grp.R.X + 0.5f, grp.R.Y + 0.5f, grp.R.Width - 1.5f, grp.R.Height - 1f);
                bool dimAll = grp.Shown.All(c => !c.Src.Enabled && c.Kind == 0);
                using (var path = Theme.Round(r, 7 * K))
                {
                    var saved = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    foreach (var c in grp.Shown) DrawCell(g, c, edge);
                    g.SmoothingMode = SmoothingMode.None;
                    using (var p = new Pen(edge)) for (int i = 1; i < grp.Shown.Count; i++) g.DrawLine(p, grp.Shown[i].R.X, grp.R.Y, grp.Shown[i].R.X, grp.R.Bottom);
                    g.Restore(saved);
                    Color line = dimAll ? Theme.Mix(edge, back, 0.45) : edge;
                    using (var p = new Pen(line)) g.DrawPath(p, path);
                }
                foreach (var c in grp.Shown)
                    if (c.Src.Focused && c.Kind == 0)
                        using (var path = Theme.Round(new RectangleF(c.R.X + 3, c.R.Y + 3, c.R.Width - 6, c.R.Height - 6), 4 * K))
                        using (var p = new Pen(InkOn(Face(Lit(c), false, false, true), Lit(c)), 1.6f)) g.DrawPath(p, path);
            }
            const TextFormatFlags name = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (CaptionRect.Height > 0) TextRenderer.DrawText(g, Caption, Bold, CaptionRect, Ink(Theme.Text, back), name);
            if (tailRect.Width > 0) TextRenderer.DrawText(g, Tail + (Message.Length > 0 ? " · " + Message : ""), Bold, tailRect, Ink(Theme.Text, back), name);
            if (noteRect.Height > 0) TextRenderer.DrawText(g, Note, Small, noteRect, Ink(Theme.Mix(Theme.Text, back, 0.25), back), TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (messageRect.Height > 0)
                TextRenderer.DrawText(g, said, Bold, messageRect, Ink(Theme.Text, back), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        static bool Lit(Cell c) { return c.Accent || c.On != null && c.On(); }

        void DrawCell(Graphics g, Cell c, Color edge)
        {
            if (c.Kind != 0)
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillRectangle(b, c.R);
                if (c.Kind == 1) DrawNav(g, c);
                return;
            }
            bool en = c.Src.Enabled, lit = Lit(c);
            Color face = Face(lit, c == hot, c == down && c == hot, en), ink = InkOn(face, lit);
            if (!en) ink = Theme.Mix(ink, face, 0.45);
            using (var b = new SolidBrush(face)) g.FillRectangle(b, c.R);
            if (WordsFor(c)) TextRenderer.DrawText(g, Label(c), Bold, c.R, ink, Flat | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            else Glyph(g, c.Icon, new PointF(c.R.X + c.R.Width / 2f, c.R.Y + c.R.Height / 2f), K, ink);
        }

        Rectangle NumberRect()
        {
            int nw = Math.Max(W(navNow.ToString()), W(new string('0', navMax.ToString().Length))) + Px(6);
            return new Rectangle(navCell.R.X + Px(9), navCell.R.Y, nw, navCell.R.Height);
        }

        void DrawNav(Graphics g, Cell c)
        {
            Color ink = Ink(Theme.Text, Theme.Surface);
            if (navMax == 0) { TextRenderer.DrawText(g, navTail, Bold, c.R, ink, Flat | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis); return; }
            Rectangle n = NumberRect();
            if (!Editing) TextRenderer.DrawText(g, navNow == 0 ? "–" : navNow.ToString(), Bold, n, ink, Flat | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (navMax > 1)
            {
                Color mark = Contrast(Theme.Accent, Theme.Surface) >= 3 ? Theme.Accent : (Color)View.Get(View.KK.GetType("KanKan.ExplorerTheme"), "Mark");
                using (var b = new SolidBrush(mark)) g.FillRectangle(b, n.X, n.Bottom - Px(6), n.Width, Math.Max(2, Px(2)));
            }
            TextRenderer.DrawText(g, navTail, Bold, Rectangle.FromLTRB(n.Right, c.R.Y, c.R.Right - Px(3), c.R.Bottom), ink, Flat | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        internal static void Glyph(Graphics g, string icon, PointF o, float k, Color ink)
        {
            var st = g.Save();
            g.TranslateTransform(o.X, o.Y); g.ScaleTransform(k, k);
            using (var p = new Pen(ink, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(ink))
                switch (icon)
                {
                    case "back": g.DrawLine(p, -6, 0, 6, 0); g.DrawLines(p, Pts(-1, -5, -6, 0, -1, 5)); break;
                    case "forward": g.DrawLine(p, -6, 0, 6, 0); g.DrawLines(p, Pts(1, -5, 6, 0, 1, 5)); break;
                    case "up": g.DrawLines(p, Pts(-5, 3, 0, -3, 5, 3)); break;
                    case "down": g.DrawLines(p, Pts(-5, -3, 0, 3, 5, -3)); break;
                    case "close": g.DrawLine(p, -4.5f, -4.5f, 4.5f, 4.5f); g.DrawLine(p, 4.5f, -4.5f, -4.5f, 4.5f); break;
                    case "top": g.DrawLine(p, -5.5f, -6, 5.5f, -6); g.DrawLine(p, 0, -2.5f, 0, 6); g.DrawLines(p, Pts(-4, 1.5f, 0, -2.5f, 4, 1.5f)); break;
                    case "half": g.DrawRectangle(p, -7, -5.5f, 14, 11); g.FillRectangle(b, 0, -5.5f, 7, 11); break;
                    case "pin": g.DrawLine(p, -3.5f, -6.5f, 3.5f, -6.5f); g.DrawLines(p, Pts(-2.2f, -6.5f, -2.2f, -1, -5, 2, 5, 2, 2.2f, -1, 2.2f, -6.5f)); g.DrawLine(p, 0, 2, 0, 7); break;
                    case "two": g.DrawRectangle(p, -7, -6, 5.5f, 12); g.DrawRectangle(p, 1.5f, -6, 5.5f, 12); break;
                    case "full": g.DrawLines(p, Pts(-6, -2, -6, -6, -2, -6)); g.DrawLines(p, Pts(2, -6, 6, -6, 6, -2)); g.DrawLines(p, Pts(-6, 2, -6, 6, -2, 6)); g.DrawLines(p, Pts(2, 6, 6, 6, 6, 2)); break;
                    case "compare": g.DrawLine(p, 0, -7, 0, 7); g.DrawLines(p, Pts(-3.5f, -5, -7, -5, -7, 5, -3.5f, 5)); g.DrawLines(p, Pts(3.5f, -5, 7, -5, 7, 5, 3.5f, 5)); break;
                    case "link": g.DrawLine(p, -4, -6, -4, 6); g.DrawLines(p, Pts(-7, 3, -4, 6, -1, 3)); g.DrawLine(p, 4, -6, 4, 6); g.DrawLines(p, Pts(1, 3, 4, 6, 7, 3)); break;
                    case "diff": g.DrawLine(p, -5.5f, -2.5f, 5.5f, -2.5f); g.DrawLine(p, -5.5f, 2.5f, 5.5f, 2.5f); g.DrawLine(p, 3, -6.5f, -3, 6.5f); break;
                    case "freeze": g.DrawRectangle(p, -7, -6, 14, 12); g.FillRectangle(b, -7, -6, 14, 4.5f); g.DrawLine(p, -2.2f, -1.5f, -2.2f, 6); break;
                    case "pageout": g.DrawLines(p, Pts(2, -2.5f, 2, -4, -1, -7, -7, -7, -7, 7, 2, 7, 2, 5)); g.DrawLine(p, -2.5f, 1.3f, 7, 1.3f); g.DrawLines(p, Pts(4.2f, -1.5f, 7, 1.3f, 4.2f, 4)); break;
                    case "star": case "starred":
                        var star = new PointF[10]; for (int i = 0; i < 10; i++) { double t = Math.PI * i / 5 - Math.PI / 2, rr = i % 2 == 0 ? 7.6 : 3.4; star[i] = new PointF((float)(rr * Math.Cos(t)), (float)(rr * Math.Sin(t)) + 0.6f); }
                        if (icon == "starred") g.FillPolygon(b, star); p.Width = 1.5f; g.DrawPolygon(p, star); break;
                    case "list": for (int i = -5; i <= 5; i += 5) { g.FillEllipse(b, -7.3f, i - 1.4f, 2.8f, 2.8f); g.DrawLine(p, -2.2f, i, 6.8f, i); } break;
                    case "minus": g.DrawLine(p, -5.5f, 0, 5.5f, 0); break;
                    case "plus": g.DrawLine(p, -5.5f, 0, 5.5f, 0); g.DrawLine(p, 0, -5.5f, 0, 5.5f); break;
                    case "fit":
                        g.DrawLines(p, Pts(-6, -3, -6, -6, -3, -6)); g.DrawLines(p, Pts(3, -6, 6, -6, 6, -3));
                        g.DrawLines(p, Pts(-6, 3, -6, 6, -3, 6)); g.DrawLines(p, Pts(3, 6, 6, 6, 6, 3)); g.FillRectangle(b, -2.5f, -2.5f, 5, 5); break;
                    case "open": g.DrawLines(p, Pts(-1, -5, -6, -5, -6, 6, 5, 6, 5, 1)); g.DrawLine(p, -1, 1, 6, -6); g.DrawLines(p, Pts(2, -6, 6, -6, 6, -2)); break;
                    case "eye": g.DrawBezier(p, -7, 0, -3, -6, 3, -6, 7, 0); g.DrawBezier(p, -7, 0, -3, 6, 3, 6, 7, 0); g.FillEllipse(b, -2.2f, -2.2f, 4.4f, 4.4f); break;
                    case "undo": g.DrawArc(p, -5.5f, -5.5f, 11, 11, -40, 290); g.DrawLines(p, Pts(5.5f, -7, 5, -3, 1, -3.4f)); break;
                    case "move": g.DrawLine(p, -6, 0, 6, 0); g.DrawLine(p, 0, -6, 0, 6); g.DrawLines(p, Pts(-4, -2, -6, 0, -4, 2)); g.DrawLines(p, Pts(4, -2, 6, 0, 4, 2)); g.DrawLines(p, Pts(-2, -4, 0, -6, 2, -4)); g.DrawLines(p, Pts(-2, 4, 0, 6, 2, 4)); break;
                }
            g.Restore(st);
        }
        static PointF[] Pts(params float[] v) { var r = new PointF[v.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = new PointF(v[2 * i], v[2 * i + 1]); return r; }

        // ── 마우스 ──
        Cell At(Point p) { return groups.Where(g => g.R.Contains(p)).SelectMany(g => g.Shown).FirstOrDefault(c => c.R.Contains(p)); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cell c = At(e.Location);
            if (c != hot) { hot = c; Invalidate(); }
            Cursor = c != null && (c.Kind == 1 ? CanJump : c.Kind == 0 && c.Src.Enabled) ? Cursors.Hand : Cursors.Default;
            string tip = c == null ? "" : TipOf(c);
            if (tip != tipShown) { tipShown = tip; tips.SetToolTip(this, tip); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = down = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = At(e.Location); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Cell c = down; down = null; Invalidate();
            if (e.Button != MouseButtons.Left || c == null || c != At(e.Location)) return;
            if (c.Kind == 1 && Tabs.Small && !Busy && e.X > NumberRect().Right + Px(2)) { Touched = Panel; Tabs.ShowList(this, new Point(c.R.X, c.R.Bottom + 2)); return; }
            Press(c);
        }
        void Press(Cell c)
        {
            Touched = Panel;
            if (c.Kind == 1) { if (CanJump) BeginEdit(); return; }
            if (c.Kind == 2) { Query.Focus(); return; }
            if (!c.Src.Enabled) return;
            if (c.Do != null) c.Do(); else ((Button)c.Src).PerformClick();
            if (!IsDisposed) Sync();
        }
        string TipOf(Cell c)
        {
            string t = c.Off == null ? null : c.Off();
            if (t != null) return c.Src.Text + ": " + t;
            t = "";
            try { t = ((ToolTip)oldTips).GetToolTip(c.Src) ?? ""; } catch { }
            t = Wheel.Say(t);
            if (c.Kind == 1 && navMax > 1) return "숫자를 눌러 " + (SheetMode ? "시트" : "쪽") + " 번호를 바로 입력" + (Tabs.Small ? " · ▾ 를 눌러 시트 이름으로 고르기" : "") + (t.Length > 0 ? "\n" + t : "");
            return t.Length > 0 ? t : c.Src.AccessibleName ?? c.Src.Text;
        }

        // ── 쪽 번호 바로 입력 ──
        public void BeginEdit()
        {
            if (!CanJump) return;
            Dress(number);
            number.Text = navNow.ToString();
            PlaceEditor();
            number.Visible = true; number.BringToFront(); number.Focus(); number.SelectAll();
            Invalidate();
        }
        void PlaceEditor() { Rectangle n = NumberRect(); number.SetBounds(n.X, n.Y + (n.Height - number.PreferredHeight) / 2 - 1, n.Width, number.PreferredHeight); }
        bool ending;
        public void EndEdit(bool go)
        {
            if (!Editing || ending) return;
            ending = true;
            int v; bool ok = int.TryParse(number.Text, out v);
            number.Visible = false; ending = false; Invalidate();
            if (go && ok) { v = Math.Max(1, Math.Min(navMax, v)); if (SheetMode && Tabs.Known) Tabs.GoPlace(v); else Jump(v); }
        }
        void Step(int by) { int v; if (!int.TryParse(number.Text, out v)) v = navNow; number.Text = Math.Max(1, Math.Min(navMax, v + by)).ToString(); number.SelectAll(); }
        public void Jump(int oneBased)
        {
            if (PageStep > 1) oneBased -= (oneBased - 1) % PageStep;
            if (SheetMode) View.Call(Panel, "MoveSheet", oneBased - 1); else View.Call(Panel, "MovePdfPage", (uint)(oneBased - 1));
        }

        void Touch(ref Message m)
        {
            if (m.Msg != 0x20A && m.Msg != 0x201 && m.Msg != 0xA1 || !(bool)View.Get(Panel, "enlargedWindow")) return;
            long at = m.LParam.ToInt64(); var p = new Point(unchecked((short)at), unchecked((short)(at >> 16)));
            foreach (string n in new[] { "picture", "text" })
            {
                var c = (Control)View.Get(Panel, n); if (!c.Visible || !c.IsHandleCreated) continue;
                if (m.HWnd == c.Handle || m.Msg == 0x20A && c.RectangleToScreen(c.ClientRectangle).Contains(p) && Panel.FindForm() == Form.ActiveForm) Touched = Panel;
            }
        }

        // 미리보기 그림은 눌러도 포커스를 안 받음(목록에 남아 있어야 화살표로 파일을 고를 수 있음) → 마지막에 누른 곳이 미리보기였는지를 따로 기억
        bool aimed;
        void Aim(ref Message m)
        {
            if (m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 0xA1) { var c = FromHandle(m.HWnd); aimed = c != null && (c == Panel || Panel.Contains(c)); }
            else if (m.Msg == 0x100 && aimed)
            {
                Keys k = (Keys)(int)m.WParam; if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.F && ModifierKeys == Keys.Control) return;
                var c = FromHandle(m.HWnd); if (c == null || !Panel.Contains(c)) aimed = false;      // 목록에서 화살표 등을 쓰면 다시 목록 차례
            }
        }

        // Enter·Esc·위아래·Ctrl+F 는 칸칸 단축키나 창 닫기(Esc)보다 먼저 받는다.
        public bool PreFilterMessage(ref Message m)
        {
            if (IsDisposed || !Panel.Visible) return false;
            if (Editing && (m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 0xA1) && m.HWnd != number.Handle) { EndEdit(false); return false; }
            Aim(ref m);
            if (Freeze.Filter(ref m)) return true;
            Touch(ref m);
            if (m.Msg == 0x20A) { try { return Wheel.Filter(ref m); } catch (Exception e) { View.Log("wheel: " + e.Message); return false; } }
            if (m.Msg != 0x100) return false;
            Keys k = (Keys)(int)m.WParam;
            if (Editing && m.HWnd == number.Handle)
            {
                if (k == Keys.Enter) { EndEdit(true); return true; }
                if (k == Keys.Escape) { EndEdit(false); return true; }
                if (k == Keys.Up) { Step(1); return true; }
                if (k == Keys.Down) { Step(-1); return true; }
                return false;
            }
            if (Query.Visible && Query.IsHandleCreated && m.HWnd == Query.Handle)
            {
                if (k == Keys.Enter) { Find.Next((ModifierKeys & Keys.Shift) != 0 ? -1 : 1); return true; }
                if (k == Keys.Escape) { Find.CloseFind(); return true; }
                return false;
            }
            if (!Slave && k == Keys.F && ModifierKeys == Keys.Control && Find.CanFind)
            {
                Form f = Panel.FindForm();
                bool mine = Panel.ContainsFocus || aimed && f == Form.ActiveForm || f != null && f != View.Main && f.ContainsFocus && (bool)View.Get(Panel, "enlargedWindow");
                if (mine) { Find.OpenFind(); return true; }
            }
            return false;
        }

        // 시험용
        public string State() { return Tabs.State() + " nav=" + navNow + "/" + navMax + navTail + " editing=" + Editing + " 알림=" + said + " " + Freeze.State() + " " + Marks.State() + " find=" + Find.State() + " 작은글=" + Note + " " + Tools.State() + (Compact ? " 꼬리=" + Tail : "") + (Caption != null ? " 이름줄=" + Caption : "") + (narrow ? " 좁음" : "") + " 줄=" + string.Join(" | ", groups.Where(g => g.Shown.Count > 0).Select(g => "y" + g.R.Y + ":" + string.Join(",", g.Shown.Select(c => c.Kind == 1 ? "[쪽]" : c.Kind == 2 ? "[찾을 말]" : c.Src.Text + (c.Src.Enabled ? "" : "(끔)")).ToArray())).ToArray()); }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        public void TestKey(string box, int vk) { PostMessage((box == "number" ? (Control)number : box == "query" ? Query : (Control)Panel.FindForm()).Handle, 0x100, (IntPtr)vk, (IntPtr)1); }
        public bool TestClick(string text)
        {
            bool tail = text == "시트 ▾"; if (tail) text = "쪽";
            var c = groups.SelectMany(g => g.Shown).FirstOrDefault(x => text == "쪽" ? x.Kind == 1 : x.Kind == 0 && x.Src.Text == text); if (c == null) return false;
            IntPtr at = (IntPtr)(((c.R.Y + c.R.Height / 2) << 16) | (c.R.X + (tail ? c.R.Width - 8 : c.R.Width / 2)));
            PostMessage(Handle, 0x201, (IntPtr)1, at); PostMessage(Handle, 0x202, IntPtr.Zero, at); return true;
        }
        // 스킨마다: 글자/단추, 테두리/바탕, 글 찾기 글자/강조색 대비
        public string TestContrast()
        {
            Type st = View.KK.GetType("KanKan.SkinSettings"), pt = View.KK.GetType("KanKan.SkinPalette"), et = View.KK.GetType("KanKan.ExplorerTheme");
            var names = (string[])st.GetField("Presets", View.All).GetValue(null); var pal = et.GetField("Palette", View.All); object old = pal.GetValue(null); Color was = Panel.BackColor;
            var sb = new System.Text.StringBuilder("번호,이름,글자:단추,테두리:바탕,글찾기 글자:강조,쪽 번호 글자:칸\r\n");
            for (int i = 0; i < names.Length; i++)
            {
                object s = Activator.CreateInstance(st, true); st.GetField("Preset", View.All).SetValue(s, i);
                pal.SetValue(null, i >= Skins.First ? Skins.Build(s) : Activator.CreateInstance(pt, View.All, null, new[] { s }, null)); Panel.BackColor = Theme.Toolbar;
                Color f = Face(false, false, false, true), a = Face(true, false, false, true);
                sb.AppendFormat("{0},{1},{2:0.00},{3:0.00},{4:0.00},{5:0.00}\r\n", i, names[i], Contrast(InkOn(f, false), f), Contrast(Edge(), Base), Contrast(InkOn(a, true), a), Contrast(Ink(Theme.Text, Theme.Surface), Theme.Surface));
            }
            pal.SetValue(null, old); Panel.BackColor = was; return sb.ToString();
        }
        public string TestAt(string text) { var c = groups.SelectMany(g => g.Shown).FirstOrDefault(x => text == "쪽" ? x.Kind == 1 : text == "찾을 말" ? x.Kind == 2 : x.Kind == 0 && x.Src.Text == text); if (c == null) return "없음"; var r = RectangleToScreen(c.R); return r.X + "," + r.Y + "," + r.Width + "," + r.Height; }
        public void TestType(string s) { number.Text = s; }
        public void TestEnd(bool go) { EndEdit(go); }
        public bool TestPress(string text) { var c = groups.SelectMany(g => g.Shown).FirstOrDefault(x => x.Kind == 0 && x.Src.Text == text); if (c == null) return false; Press(c); return true; }
        public void TestHot(string text) { hot = groups.SelectMany(g => g.Shown).FirstOrDefault(x => x.Kind == 0 && x.Src.Text == text); Invalidate(); Update(); }
    }
}
