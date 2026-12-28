using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

namespace KanKanView
{
    // v1.35.0 엑셀 시트 골라 보기: 도구 모음 맨 아래 한 줄에 시트 이름을 늘어놓고, 누르면 그 시트만 읽어 보여 준다.
    // 시트가 하나면(숨긴 시트 빼고) 줄이 안 생긴다. 숨긴 시트는 엑셀처럼 안 보인다. 끄기: data\kankanview.txt 에 sheettabs=0
    // xlsx·xlsm 은 칸칸의 MoveSheet(고른 시트 하나만 뒤에서 읽음)를 그대로 쓰고, 옛 xls 는 글로 펼쳐져 있어 그 시트 자리로 옮긴다.
    sealed class SheetTabs : Control
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        sealed class Tab { public int Index; public string Name; public Rectangle R; public bool Cut; }
        readonly Strip strip; readonly ToolTip tips = new ToolTip { AutoPopDelay = 15000 };
        object book;                                    // 시트 목록을 읽어 둔 문서(칸칸의 direct)
        volatile int[] shown = new int[0];              // 보이는 시트의 원래 번호(숨긴 시트 뺌)
        string[] names = new string[0];
        bool injected;                                  // 첫 시트를 못 그려 칸칸이 시트 목록을 안 만든 문서
        int asked = -1, wanted = -1, failed = -1;       // 불러오는 중 · 다 되면 갈 곳 · 못 그린 시트
        int[] heads = new int[0]; int textLength = -1, chosen = -1, chosenTop;      // 옛 xls: 글 안의 시트 자리
        bool old;
        List<Tab> tabs = new List<Tab>(); Rectangle listRect; int first, lastActive = -1, lastWidth, hot = -1; string tipShown = "", signature = "";      // hot: -2 = 목록 단추

        public SheetTabs(Strip s)
        {
            strip = s; Visible = false; TabStop = false; Name = "kkviewSheets"; AccessibleName = "엑셀 시트 고르기";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false);
            Disposed += (o, e) => tips.Dispose();
        }

        Control Panel_ { get { return strip.Panel; } }
        RichTextBox TextBox_ { get { return (RichTextBox)View.Get(Panel_, "text"); } }
        public bool Known { get { return !old && shown.Length > 0; } }                 // 숨긴 시트까지 가려낸 목록이 있음
        public bool Small { get { return Known && shown.Length > 1 && !strip.Compact && Panel_.Height < strip.Px(300) && strip.SheetMode; } }      // 왼쪽 목록 아래처럼 낮은 칸: 줄을 더 쓰지 않고 "/ 5시트 ▾" 를 누르면 목록
        public bool Open { get { return shown.Length > 1 && !strip.Compact && !Small && (old ? TextBox_.Visible : strip.SheetMode); } }
        public int Count { get { return shown.Length; } }
        public int PlaceOf(int index) { int i = Array.IndexOf(shown, index); return i + 1; }        // 1부터, 없으면 0
        public int NumberOf(int index) { int n = Known ? PlaceOf(index) : 0; return n > 0 ? n : index + 1; }
        public bool Hides(int index) { var s = shown; return !old && s.Length > 0 && Array.IndexOf(s, index) < 0; }

        void Clear() { if (failed >= 0) strip.Unflash(); book = null; shown = heads = new int[0]; names = new string[0]; injected = old = false; asked = wanted = failed = chosen = lastActive = textLength = -1; first = 0; }

        // 도구 모음이 그려질 때마다(0.1초) 부름: 문서가 바뀌었으면 목록을 다시 읽음
        public void Track()
        {
            object d = Prefs.On("sheettabs") ? View.Get(Panel_, "direct") : null;
            string file = d == null ? null : (View.Get(d, "SheetPath") as string) ?? strip.File;
            if (file == null) { if (book != null) Clear(); return; }
            if (!ReferenceEquals(d, book))
            {
                Clear(); book = d; string ext = "";
                try { ext = Path.GetExtension(file).ToLowerInvariant(); } catch (ArgumentException) { }
                old = ext == ".xls" || ext == ".xlt";
                if ((ext == ".xlsx" || ext == ".xlsm") && View.Get(d, "PdfBytes") == null) Read(file, d);
            }
            if (old) { TrackOld(); return; }
            if (!Known) return;
            if (injected && !(bool)View.Get(d, "Sheet") && View.Get(d, "Thumb") != null && (int)View.Get(d, "SheetIndex") >= 0) View.Set(d, "Sheet", true);      // 이제 표 그림이 있음 → 서식·글 찾기도 되게
            if (strip.Busy) return;
            Count_(d);
            if (asked >= 0)
            {
                int was = asked; asked = -1;
                if ((int)View.Get(d, "SheetIndex") == was) { if (failed >= 0) strip.Unflash(); failed = -1; }
                else { failed = was; strip.Flash("'" + NameOf(was) + "' 시트는 비었거나 너무 커서 그림으로 못 보여 드려요.", 6); }
            }
            if (wanted >= 0) { int to = wanted; wanted = -1; Go(to); }
        }

        // "(2/6번째 시트)": 숨긴 시트를 뺀 수로
        void Count_(object d)
        {
            if (shown.Length == names.Length) return; int at = (int)View.Get(d, "SheetIndex"), place = PlaceOf(at); string sum = View.Get(d, "Summary") as string; if (place == 0 || sum == null) return;
            string was = "(" + (at + 1) + "/" + names.Length + "번째 시트)", now = "(" + place + "/" + shown.Length + "번째 시트)"; if (!sum.Contains(was)) return;
            View.Set(d, "Summary", sum.Replace(was, now)); var t = (Control)View.Get(Panel_, "details"); if (t.Text.Contains(was)) t.Text = t.Text.Replace(was, now);
        }
        string NameOf(int index) { return index >= 0 && index < names.Length ? names[index] : ""; }

        // workbook.xml 의 시트 목록만 읽음(시트 내용은 안 읽음)
        void Read(string file, object d)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var all = new List<string>(); var see = new List<int>(); long size = 0;
                try
                {
                    using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
                    {
                        size = fs.Length; var e = zip.GetEntry("xl/workbook.xml"); if (e == null) return;
                        using (var s = e.Open())
                        using (var x = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 << 20 }))
                            while (x.Read())
                                if (x.NodeType == XmlNodeType.Element && x.LocalName == "sheet")
                                {
                                    string state = x.GetAttribute("state") ?? "";
                                    if (state != "hidden" && state != "veryHidden") see.Add(all.Count);
                                    all.Add(x.GetAttribute("name") ?? "");
                                }
                    }
                    if (see.Count == 0) see.AddRange(Enumerable.Range(0, all.Count));
                    View.Main.BeginInvoke((Action)(() => { try { Got(d, all.ToArray(), see.ToArray(), size); } catch (Exception ex) { View.Log("시트 목록: " + ex.Message); } }));
                }
                catch (Exception ex) { if (!(ex is InvalidDataException)) View.Log("시트 목록: " + ex.GetType().Name); }      // 암호 걸린 문서 등은 목록 없이 예전대로
            });
        }

        void Got(object d, string[] all, int[] see, long size)
        {
            if (IsDisposed || Panel_.IsDisposed || !ReferenceEquals(d, book)) return;
            var had = View.Get(d, "SheetNames") as string[];
            if (had != null && had.Length != all.Length) return;       // 그새 파일이 바뀜
            if (had == null)
            {   // 첫 시트가 비었거나 너무 크면 칸칸은 글만 보여 주고 시트를 못 넘겼다 → 목록을 넣어 다른 시트로 갈 수 있게
                if (see.Length < 2 || (bool)View.Get(d, "Sheet") || size > (int)View.Get(View.KK.GetType("KanKan.PreviewPanel"), "ArchiveLimit")) return;
                View.Set(d, "SheetNames", all); View.Set(d, "SheetIndex", -1); injected = true;
            }
            else if ((int)View.Get(d, "SheetIndex") < 0) injected = true;      // 앞서 넣어 둔 문서를 다시 봄
            names = all; shown = see;
            if (injected) View.Call(Panel_, "UpdatePdfNavigation");
            strip.Sync();
        }

        // 옛 xls: "■ 이름   (3줄…)" 제목 줄에서 시트를 찾음(KanKanPlus 가 만든 글)
        void TrackOld()
        {
            var t = TextBox_; if (!t.Visible) { if (shown.Length > 0) { shown = heads = new int[0]; textLength = -1; } return; }
            int n = t.TextLength; if (n == textLength) return;
            textLength = n; chosen = -1;
            var m = Regex.Matches(t.Text, @"^■ (.+?)   \(\d+줄[^\n]*\)$", RegexOptions.Multiline).Cast<Match>().ToArray();
            names = m.Select(x => x.Groups[1].Value).ToArray(); heads = m.Select(x => x.Index).ToArray(); shown = Enumerable.Range(0, m.Length).ToArray();
        }

        int TopLine { get { return (int)SendMessage(TextBox_.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero); } }
        int Active
        {
            get
            {
                if (!old) return asked >= 0 ? asked : (int)View.Get(book, "SheetIndex");
                if (chosen >= 0 && TopLine == chosenTop) return chosen;
                chosen = -1; int at = TextBox_.GetCharIndexFromPosition(new Point(2, 4)); return Math.Max(0, Array.FindLastIndex(heads, h => h <= at));
            }
        }

        public void Go(int index)
        {
            if (index < 0 || index >= names.Length) return;
            if (old)
            {
                var t = TextBox_; t.Select(heads[index], 0); t.ScrollToCaret();
                SendMessage(t.Handle, 0xB6, IntPtr.Zero, (IntPtr)(t.GetLineFromCharIndex(heads[index]) - TopLine));
                chosen = index; chosenTop = TopLine; strip.Sync(); return;
            }
            if (!strip.SheetMode) return;
            if (strip.Busy) { wanted = index; return; }                 // 불러오는 중에 또 누르면 마지막에 누른 시트로
            if (index == (int)View.Get(book, "SheetIndex")) { failed = -1; return; }
            strip.Jump(index + 1); if (strip.Busy) asked = index; strip.Sync();
        }
        // ◀ ▶: 숨긴 시트는 건너뜀. 방금 못 그린 시트가 있으면 그 다음부터(빈 시트에 막히지 않게)
        public void Step(int by) { int to = StepTo(by); if (to >= 0) Go(to); }
        public int StepTo(int by)
        {
            int now = failed >= 0 ? failed : (int)View.Get(book, "SheetIndex"), i = Array.IndexOf(shown, now);
            if (i < 0) return by > 0 ? (now < 0 ? shown[0] : shown.Where(x => x > now).DefaultIfEmpty(-1).First()) : shown.Where(x => x < now).DefaultIfEmpty(-1).Last();
            i += by; return i >= 0 && i < shown.Length ? shown[i] : -1;
        }
        public void GoPlace(int oneBased) { if (oneBased >= 1 && oneBased <= shown.Length) Go(shown[oneBased - 1]); }

        // ── 자리 ──
        public void Lay(Rectangle r)
        {
            if (Bounds != r) Bounds = r;
            int gap = strip.Px(4), active = Active, cap = Math.Max(strip.Px(60), Math.Min(strip.Px(190), r.Width - strip.Px(20)));
            var w = shown.Select(i => Math.Max(strip.Px(34), Math.Min(cap, strip.W(names[i]) + strip.Px(20)))).ToArray();
            string list = ListText; bool over = w.Sum() + gap * (w.Length - 1) > r.Width;
            int left = 0; listRect = Rectangle.Empty;
            if (over) { listRect = new Rectangle(0, 0, Math.Min(r.Width, strip.W(list) + strip.Px(18)), r.Height); left = listRect.Right + gap; }
            int room = Math.Max(1, r.Width - left), at = Array.IndexOf(shown, active);
            if (!over) first = 0;
            else
            {
                if (at >= 0 && (active != lastActive || r.Width != lastWidth))
                {   // 고른 시트가 늘 보이게
                    if (at < first) first = at;
                    while (first < at && w.Skip(first).Take(at - first + 1).Sum() + gap * (at - first) > room) first++;
                }
                first = Math.Max(0, Math.Min(first, LastFirst(w, gap, room)));
            }
            lastActive = active; lastWidth = r.Width;
            var now = new List<Tab>(); int x = left;
            for (int i = first; i < w.Length && x < r.Width; i++)
            {
                int cw = Math.Min(w[i], r.Width - x); if (cw < Math.Min(w[i], strip.Px(44)) && now.Count > 0) break;
                now.Add(new Tab { Index = shown[i], Name = names[shown[i]], R = new Rectangle(x, 0, cw, r.Height), Cut = strip.W(names[shown[i]]) + strip.Px(12) > cw }); x += cw + gap;
            }
            tabs = now;
            string sig = string.Join("|", now.Select(t => t.Index + t.Name + t.R).ToArray()) + listRect + list + active + Theme.Text.ToArgb() + Theme.Accent.ToArgb() + Theme.Surface.ToArgb() + strip.Panel.BackColor.ToArgb();
            if (sig != signature) { signature = sig; Invalidate(); }
        }
        static int LastFirst(int[] w, int gap, int room) { int i = w.Length - 1, sum = w[i]; while (i > 0 && sum + gap + w[i - 1] <= room) { i--; sum += gap + w[i]; } return i; }
        string ListText { get { return "시트 " + shown.Length + "개 ▾"; } }

        // ── 그리기 ──
        protected override void OnPaintBackground(PaintEventArgs e) { using (var b = new SolidBrush(strip.Base)) e.Graphics.FillRectangle(b, ClientRectangle); }
        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                if (listRect.Width > 0) Chip(e.Graphics, listRect, ListText, false, hot == -2);
                foreach (var t in tabs) Chip(e.Graphics, t.R, t.Name, t.Index == lastActive, t.Index == hot);
            }
            catch (Exception ex) { View.Log("시트 줄: " + ex.Message); }
        }
        void Chip(Graphics g, Rectangle r, string text, bool on, bool over)
        {
            Color face = strip.Face(on, over, false, true);
            using (var path = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f), strip.Px(6)))
            using (var b = new SolidBrush(face)) using (var p = new Pen(strip.Edge())) { g.FillPath(b, path); g.DrawPath(p, path); }
            TextRenderer.DrawText(g, text, strip.Bold, Rectangle.Inflate(r, -strip.Px(6), 0), strip.InkOn(face, on), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        // ── 마우스 ──
        int At(Point p) { if (listRect.Contains(p)) return -2; var t = tabs.FirstOrDefault(x => x.R.Contains(p)); return t == null ? -1 : t.Index; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); int now = At(e.Location); if (now == hot) return;
            hot = now; Cursor = now == -1 ? Cursors.Default : Cursors.Hand; Invalidate();
            string tip = now == -2 ? "시트 목록을 모두 펼쳐요. 이 줄에서 휠을 굴려도 넘어가요." : now >= 0 ? NameOf(now) : "";
            if (tip != tipShown) { tipShown = tip; tips.SetToolTip(this, tip); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e); var h = e as HandledMouseEventArgs; if (h != null) h.Handled = true;
            if (listRect.Width > 0) { first = Math.Max(0, first + (e.Delta > 0 ? -1 : 1)); strip.Sync(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); if (e.Button != MouseButtons.Left) return;
            Strip.Touched = Panel_; int at = At(e.Location);
            try { if (at >= 0) Go(at); else if (at == -2) ShowList(); } catch (Exception ex) { View.Log("시트 고르기: " + ex.Message); }
        }
        void ShowList() { ShowList(this, new Point(listRect.X, listRect.Bottom + 2)); }
        public void ShowList(Control on, Point where)
        {
            var m = Menus.New(); int active = Active; object mine = book;
            foreach (int i in shown) { int to = i; Menus.Add(m, names[i].Length == 0 ? "(이름 없음)" : names[i], () => { if (ReferenceEquals(mine, book)) Go(to); }).Checked = i == active; }
            m.MaximumSize = new Size(0, Screen.FromControl(this).WorkingArea.Height * 2 / 3);      // 시트가 아주 많으면 위아래 화살표로 넘김
            m.Show(on, where);
        }

        // 시험용
        public string State() { return Open ? "시트줄[" + (listRect.Width > 0 ? ListText + " " : "") + string.Join(",", tabs.Select(t => (t.Index == lastActive ? "*" : "") + t.Name + (t.Cut ? "…" : "")).ToArray()) + "] 전체=" + shown.Length + "/" + names.Length : "시트줄 없음(보이는 시트 " + shown.Length + ")"; }
        public string TestClick(string name)
        {
            Rectangle r; if (name == "목록") r = listRect; else { var t = tabs.FirstOrDefault(x => x.Name == name); r = t == null ? Rectangle.Empty : t.R; }
            if (r.Width == 0 || !Visible) return "없음";
            IntPtr at = (IntPtr)(((r.Y + r.Height / 2) << 16) | (r.X + r.Width / 2)); PostMessage(Handle, 0x201, (IntPtr)1, at); PostMessage(Handle, 0x202, IntPtr.Zero, at); return "눌렀어요";
        }
        public void TestWheel(int n) { OnMouseWheel(new HandledMouseEventArgs(MouseButtons.None, 0, 5, 5, n * 120)); }
    }
}
