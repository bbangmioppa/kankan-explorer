// 한꺼번에 PDF로(item 1017): 고른 한글·엑셀·파워포인트 문서를 PDF로 만든다. 표로 먼저 보여 주고, 만드는 동안에도 칸칸을 막지 않는다.
//  원본은 그대로이고 같은 폴더에 PDF를 새로 만든다(덮어쓰지 않음). 바꾸는 일은 BatchPdfCom.cs(엔진)가 한다.
//  끄기: data\kankanview.txt 에 batchpdf=0 (단추와 메뉴가 모두 사라진다)
//  되돌리기(롤백): 이 파일과 BatchPdfCom.cs, Core.cs 의 Try("BatchPdf"...) 한 줄, SmartBar 의 pdf 단추를 빼면 된다(커밋 하나로 되돌려도 됨).
// C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    static class BatchPdf
    {
        public static bool Enabled { get { return Prefs.On("batchpdf"); } }
        internal static bool Quiet; internal static string LastBox = ""; internal static int Answer = 1;     // 시험용: 창을 안 띄우고 정해 둔 답(1=계속 만들기, 2=멈추고 닫기)
        static Dlg Cur;
        const string Title = "한꺼번에 PDF로";

        // SmartBar 가 부른다: 고른 것 가운데 바꿀 수 있는 문서가 1개라도 있나(확장자만 본다). 빈 목록이면 이 기능이 켜져 있는지만 알려 준다.
        public static bool CanMake(string[] paths)
        {
            if (!Enabled) return false;
            if (paths == null || paths.Length == 0) return true;
            return paths.Any(p => PdfCom.KindOf(p) != PdfKind.None);
        }

        public static void Install()
        {
            if (!Enabled) return;
            PdfCom.PageCounter = bytes =>
            {
                Type doc = View.KK.GetType("KanKan.PdfMerge+Document"); object d = doc.GetMethod("Parse", View.All).Invoke(null, new object[] { bytes, "x.pdf" });
                return (int)View.Get(d, "PageCount");
            };
            string tail = "속 제목으로 이름 짓기…", body = (string)View.Call(Live.Kind("L"), "T", "이름 한꺼번에 바꾸기…"), mine = "PDF로 만들기…";
            Live.RowsCame += r =>
            {
                var menu = r.List.ContextMenuStrip; if (menu == null || menu.Items.Cast<ToolStripItem>().Any(i => i.Text == mine)) return;
                var at = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == tail) ?? menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == body); if (at == null) return;
                var add = new ToolStripMenuItem(mine) { Visible = false };
                add.Click += (s, e) => { var sel = (string[])View.Call(r.Box, "SelectedPaths"); Open(sel); };
                menu.Items.Insert(menu.Items.IndexOf(at) + 1, add);
                menu.Opening += (s, e) => { try { var sel = (string[])View.Call(r.Box, "SelectedPaths"); add.Visible = sel.Length > 0 && CanMake(sel); } catch (Exception) { add.Visible = false; } };
            };
            View.Main.FormClosing += (s, e) => { if (!MainClosing(e)) e.Cancel = true; };
        }

        // 칸칸을 닫으려 할 때 만드는 중이면 물어본다. 참이면 닫아도 된다.
        static bool MainClosing(FormClosingEventArgs e)
        {
            var d = Cur; if (d == null || d.IsDisposed || !d.Running) return true;
            if (d.CleaningUp) { d.CloseMainAfter = true; return false; }
            if (!d.AskStop()) return false; if (!d.Running) return true;      // 묻는 사이 다 끝났으면 바로 닫아도 된다
            d.CloseMainAfter = true; return false;
        }

        static string[] Paths(string[] sel) { return sel == null ? new string[0] : sel; }
        public static void Open(string[] sel)
        {
            View.Try("한꺼번에 PDF", () =>
            {
                if (!Enabled) return;
                if (Cur != null && !Cur.IsDisposed)
                {
                    if (Cur.Running) { Cur.Front(); return; }          // 도는 중에 또 누르면 그 창을 앞으로
                    Cur.Close(); Cur = null;                           // 끝난·준비만 된 창은 새 고른 것으로 바꾼다
                }
                var d = new Dlg(Paths(sel)); Cur = d; d.FormClosed += (s, e) => { if (Cur == d) Cur = null; };
                d.Show(View.Main);
            });
        }
        static DialogResult Box(IWin32Window o, string text, string cap)
        {
            if (Quiet) { LastBox = text; return DialogResult.OK; }
            return MessageBox.Show(o, text, cap, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ── 시험용 ──
        public static string TestShow(string[] files) { Quiet = true; Open(files); return Cur == null ? "안 열렸어요" : "열었어요 " + Cur.RowCount + "개"; }
        public static string TestDump() { return Cur == null ? "없음" : Cur.Dump(); }
        public static void TestCheck(int i, bool v) { if (Cur != null) Cur.SetCheck(i, v); }
        public static void TestGo() { if (Cur != null) Cur.Go(); }
        public static void TestStop() { if (Cur != null) Cur.StopNow(); }
        public static void TestRetry() { if (Cur != null) Cur.RetryNow(); }
        public static void TestSize(int w, int h) { if (Cur != null) { Cur.Size = new Size(w, h); Cur.Refresh(); } }
        public static string TestClose(int answer) { Answer = answer; if (Cur == null) return "없음"; Cur.Close(); return Cur == null || Cur.IsDisposed ? "닫혔어요" : "안 닫혔어요 " + Cur.Phase; }
        public static void TestEnd() { if (Cur != null) { Cur.ForceClose(); Cur = null; } Quiet = false; Answer = 1; }
        public static string TestState() { return Cur == null ? "없음" : Cur.Phase + " " + Cur.Dump(); }
        public static void TestView() { if (Cur != null) Cur.ShowMade(); }
        // Shot 의 "batch" 단계: show 파일|파일 · go · until · dump · shot 이름 · stop · retry · check 번호|0 · del 파일 · touch 파일 · close 답 · late(X) · latemain(칸칸 X) · now · keepmain
        internal static string TestPhase() { return Cur == null ? "" : Cur.Phase; }
        internal static string Test(string arg)
        {
            string cmd = arg.Split(' ')[0], a = arg.Length > cmd.Length ? arg.Substring(cmd.Length + 1) : "";
            switch (cmd)
            {
                case "show": return TestShow(a.Split('|'));
                case "go": TestGo(); return TestState();
                case "until": { var end = DateTime.Now.AddSeconds(60); while (Cur != null && Cur.Phase != a && DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(15); } return a + " " + (Cur == null ? "창 없음" : Cur.Phase); }
                case "dump": return TestState();
                case "shot": Shot.TakeAny(Cur, a); return a;
                case "ink": return Cur.TestInk();
                case "stop": TestStop(); return TestState();
                case "retry": TestRetry(); return TestState();
                case "check": TestCheck(int.Parse(a.Split('|')[0]), a.EndsWith("|1")); return a;
                case "del": File.Delete(a); return a;
                case "touch": File.SetLastWriteTime(a, DateTime.Now); return a;
                case "view": TestView(); return TestState();
                case "close": return TestClose(int.Parse(a));
                case "late": case "latemain": case "now": case "keepmain":
                    {   // 진짜 물음 창을 띄우고, 만드는 일이 끝난 뒤(now·keepmain 은 곧바로) 단추를 누른다
                        Quiet = false; Form last = null; var t = new System.Windows.Forms.Timer { Interval = 100 };
                        t.Tick += (s, e) =>
                        {
                            var ask = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == Title && f.FormBorderStyle == FormBorderStyle.FixedDialog); if (ask == null || ask == last) return;
                            if (cmd.StartsWith("late") && Cur.Phase != "Done") return;
                            last = ask; var b = ask.Controls.OfType<Button>().First(x => x.Text == (cmd == "keepmain" ? "계속 만들기" : "멈추고 닫기")); Shot.Note("batch 물음 창 뜸 → [" + b.Text + "] 누름 · 그때 " + Cur.Phase); b.PerformClick();
                        };
                        t.Start(); if (cmd.EndsWith("main")) View.Main.BeginInvoke((Action)View.Main.Close); else Cur.BeginInvoke((Action)Cur.Close); return cmd;
                    }
            }
            return "모르는 단계 " + cmd;
        }

        // ───────────────────────── 창 ─────────────────────────
        enum Ph { Ready, Running, Stopping, Done }
        enum St { Check, Ok, Warn, Block, Wait, Work, Made, Fail, Stopped }
        sealed class Row
        {
            public string Path, Dir, Name, Stem; public PdfKind Kind; public bool Check, Probed; public St State = St.Check; public string Text = "살펴보는 중…", Tip; public string Plan = "";
            public long Size, Ticks; public int Pages; public string Out; public bool Pre;       // Pre: 처음부터 막힘(못 만든 수에 넣는다)
            public bool Makeable { get { return Probed && (State == St.Ok || State == St.Warn); } }
        }
        [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO f);
        [StructLayout(LayoutKind.Sequential)] struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }
        const uint FLASHW_TRAY = 2;

        sealed class Bar : Control
        {
            public double Value;
            public Bar() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true); TabStop = false; }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Divider);
                int w = (int)(Width * Math.Max(0, Math.Min(1, Value))); if (w > 0) using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 0, 0, w, Height);
            }
        }

        sealed class Dlg : Form
        {
            readonly List<Row> rows = new List<Row>(); readonly DataGridView grid = new DataGridView(); readonly Label head = new Label(), info = new Label(); readonly Bar bar = new Bar();
            readonly Button go = new TitleName.AccentButton(), stop = new Button(), close = new Button(), retry = new Button(), view = new TitleName.AccentButton();
            Ph ph = Ph.Ready; volatile bool cancel; bool building, closeNow; int skippedDocs, skippedKinds; string viewFolder; int todoTotal, todoDone; string nowName = "";
            PdfCom.Runner runner; Thread worker; volatile bool probing; int probeRun;
            public bool CloseMainAfter, CleaningUp; bool closeAfter;
            public bool Running { get { return ph == Ph.Running || ph == Ph.Stopping; } }
            public string Phase { get { return ph.ToString(); } }
            public int RowCount { get { return rows.Count; } }
            public void Front() { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }
            public void ForceClose() { closeNow = true; cancel = true; try { Close(); } catch (Exception) { } }

            public Dlg(string[] sel)
            {
                Text = Title; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size((int)(760 * Theme.Dpi), (int)(430 * Theme.Dpi)); MinimumSize = new Size(560, 320); ShowInTaskbar = false; Icon = View.Main.Icon;
                Font = Theme.Ui(9f, FontStyle.Regular); BackColor = Theme.Toolbar; ForeColor = Theme.Text; KeyPreview = true;
                head.Dock = DockStyle.Top; head.Height = (int)(44 * Theme.Dpi); head.Padding = new Padding(10, 8, 10, 0);
                var foot = new Panel { Dock = DockStyle.Bottom, Height = (int)(52 * Theme.Dpi), Padding = new Padding(10, 12, 10, 8) };
                bar.Dock = DockStyle.Bottom; bar.Height = Math.Max(4, (int)(4 * Theme.Dpi)); bar.Visible = false;
                go.Width = (int)(150 * Theme.Dpi); go.Dock = DockStyle.Right; go.Click += (s, e) => Go();
                close.Text = "닫기"; close.Width = (int)(80 * Theme.Dpi); close.Dock = DockStyle.Right; close.Click += (s, e) => Close(); CancelButton = close;
                retry.Text = "남은 것만 다시"; retry.Width = (int)(130 * Theme.Dpi); retry.Dock = DockStyle.Right; retry.Click += (s, e) => RetryNow(); retry.Visible = false;
                view.Text = "만든 PDF 보기"; view.Width = (int)(140 * Theme.Dpi); view.Dock = DockStyle.Right; view.Click += (s, e) => ShowMade(); view.Visible = false;
                stop.Text = "멈추기"; stop.Width = (int)(80 * Theme.Dpi); stop.Dock = DockStyle.Left; stop.Click += (s, e) => StopNow(); stop.Visible = false;
                info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft; info.Padding = new Padding(8, 0, 8, 0); info.AutoEllipsis = true;
                // 오른쪽부터 [주 단추] [닫기] [남은 것만 다시]처럼 놓이도록 gap 을 사이에 둔다
                foot.Controls.Add(info); foot.Controls.Add(stop); foot.Controls.Add(retry); foot.Controls.Add(Gap()); foot.Controls.Add(close); foot.Controls.Add(Gap()); foot.Controls.Add(view); foot.Controls.Add(go);
                foreach (var b in new[] { stop, close, retry, view }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Divider; }
                grid.Dock = DockStyle.Fill; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false; grid.RowHeadersVisible = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect = false; grid.ReadOnly = false;
                grid.BackgroundColor = Theme.Surface; grid.BorderStyle = BorderStyle.None; grid.EnableHeadersVisualStyles = false; grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None; grid.GridColor = Theme.Divider; grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None; grid.RowTemplate.Height = (int)(26 * Theme.Dpi);
                grid.DefaultCellStyle.BackColor = Theme.Surface; grid.DefaultCellStyle.ForeColor = Theme.Text; grid.DefaultCellStyle.SelectionBackColor = Theme.Mix(Theme.Surface, Theme.Accent, 0.25); grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
                grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Toolbar; grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text; grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Toolbar; grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; grid.ColumnHeadersHeight = (int)(28 * Theme.Dpi);
                grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "c", HeaderText = "만들기", Width = (int)(56 * Theme.Dpi) });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "o", HeaderText = "원본", ReadOnly = true, FillWeight = 34, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "p", HeaderText = "만들 PDF", ReadOnly = true, FillWeight = 34, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "s", HeaderText = "상태", ReadOnly = true, FillWeight = 32, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
                grid.CellValueChanged += (s, e) => { if (!building && e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < rows.Count) { rows[e.RowIndex].Check = (bool)grid["c", e.RowIndex].Value; BeginInvoke((Action)Rebuild); } };
                grid.CellPainting += CellPaintStatus;
                grid.KeyDown += (s, e) => { if (e.KeyCode == Keys.Space && grid.CurrentRow != null) { var c = grid["c", grid.CurrentRow.Index]; if (!c.ReadOnly) c.Value = !(bool)c.Value; e.Handled = true; e.SuppressKeyPress = true; } };
                foot.Controls.Add(bar);
                Controls.Add(grid); Controls.Add(head); Controls.Add(foot);

                foreach (string p in sel)
                {
                    PdfKind k = PdfCom.KindOf(p);
                    if (k == PdfKind.None) { if (Directory.Exists(p) || !File.Exists(p) || System.IO.Path.GetExtension(p).Length == 0) skippedDocs++; else skippedKinds++; continue; }
                    if (Directory.Exists(p)) { skippedDocs++; continue; }
                    var fi = new FileInfo(p); var r = new Row { Path = p, Dir = fi.DirectoryName, Name = fi.Name, Stem = System.IO.Path.GetFileNameWithoutExtension(fi.Name), Kind = k };
                    try { r.Size = fi.Length; r.Ticks = fi.LastWriteTimeUtc.Ticks; } catch (Exception) { }
                    rows.Add(r);
                }
                Shown += (s, e) => { Rebuild(); StartProbe(rows, false); };
                FormClosing += OnClosing;
                FormClosed += (s, e) => { if (runner != null) { try { runner.Dispose(); } catch (Exception) { } runner = null; } };
            }

            static Panel Gap() { return new Panel { Dock = DockStyle.Right, Width = (int)(8 * Theme.Dpi) }; }

            // ── 닫기 ──
            void OnClosing(object s, FormClosingEventArgs e)
            {
                if (closeNow) return;
                if (!Running) { cancel = true; return; }
                if (e.CloseReason == CloseReason.FormOwnerClosing) return;      // 칸칸 X: 바로 뒤에 MainClosing 이 한 번만 묻는다
                e.Cancel = true; if (CleaningUp) return;
                if (AskStop() && !Running) e.Cancel = false;      // 묻는 사이 다 끝남: 닫아 줄 끝 신호가 이미 지나갔으니 여기서 닫는다
            }
            // 만드는 중에 닫으려 할 때: 참이면 멈추고 정리가 끝나면 닫는다(돌아왔을 때 Running 이 아니면 이미 끝난 것이라 부른 쪽이 바로 닫는다)
            public bool AskStop()
            {
                bool yes;
                if (BatchPdf.Quiet) { BatchPdf.LastBox = "아직 만드는 중이에요. 멈추고 닫을까요?"; yes = BatchPdf.Answer == 2; }
                else yes = AskStopBox();
                if (!yes) return false; if (!Running) return true;      // 물음 창이 떠 있는 동안 일이 끝났으면 정리할 것이 없다
                CleaningUp = true; closeAfter = true; cancel = true; ph = Ph.Stopping; Apply(); head.Text = "정리하는 중…"; info.Text = "정리하는 중…"; return true;
            }
            bool AskStopBox()
            {
                using (var f = new Form { Text = Title, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, ClientSize = new Size((int)(380 * Theme.Dpi), (int)(130 * Theme.Dpi)), Font = Font, BackColor = Theme.Toolbar, ForeColor = Theme.Text })
                {
                    var lb = new Label { Text = "아직 만드는 중이에요. 멈추고 닫을까요?", Dock = DockStyle.Top, Height = (int)(70 * Theme.Dpi), Padding = new Padding(16, 20, 16, 0) };
                    var yes = new Button { Text = "멈추고 닫기", Width = (int)(120 * Theme.Dpi), Height = (int)(32 * Theme.Dpi), DialogResult = DialogResult.Yes };
                    var no = new TitleName.AccentButton { Text = "계속 만들기", Width = (int)(130 * Theme.Dpi), Height = (int)(32 * Theme.Dpi), DialogResult = DialogResult.No };
                    yes.FlatStyle = FlatStyle.Flat; yes.BackColor = Theme.Field; yes.ForeColor = Theme.Text; yes.FlatAppearance.BorderColor = Theme.Divider;
                    no.Left = f.ClientSize.Width - no.Width - 16; no.Top = f.ClientSize.Height - no.Height - 14; yes.Left = no.Left - yes.Width - 8; yes.Top = no.Top;
                    f.Controls.Add(lb); f.Controls.Add(yes); f.Controls.Add(no); f.AcceptButton = no; f.CancelButton = no;
                    return f.ShowDialog(this) == DialogResult.Yes;
                }
            }

            // ── 살펴보기(파일만 보고: ① 인터넷 보관 파일 → ② 암호·열림) ──
            void StartProbe(List<Row> list, bool thenGo)
            {
                int my = ++probeRun; probing = true; var todo = list.Where(r => r.State != St.Made).ToList();
                foreach (var r in todo) { r.Probed = false; r.State = St.Check; r.Text = "살펴보는 중…"; r.Tip = null; r.Pre = false; }
                Rebuild();
                var t = new Thread(() =>
                {
                    foreach (var r in todo)
                    {
                        if (my != probeRun) return;
                        try { var fi = new FileInfo(r.Path); r.Size = fi.Length; r.Ticks = fi.LastWriteTimeUtc.Ticks; } catch (Exception) { }      // 지금 살펴보는 모습을 기준으로(안 그러면 한 번 바뀐 파일은 [남은 것만 다시]를 눌러도 계속 "그새 바뀌었어요")
                        PdfProbe p = PdfCom.Probe(r.Path, r.Kind); bool blocked = false;
                        if (!p.Block) { try { object o = View.Call(View.KK.GetType("KanKan.ProtectedFolders"), "IsBlocked", r.Dir); blocked = o is bool && (bool)o; } catch (Exception) { } }
                        var rr = r; var pp = p; bool bl = blocked;
                        try { BeginInvoke((Action)(() => { if (my != probeRun) return; Judge(rr, pp, bl); Rebuild(); })); } catch (Exception) { return; }
                    }
                    try { BeginInvoke((Action)(() => { if (my != probeRun) return; probing = false; Rebuild(); if (thenGo) Begin(); })); } catch (Exception) { }
                }) { IsBackground = true, Name = "KanKanView.pdfprobe" }; t.Start();
            }
            static void Judge(Row r, PdfProbe p, bool protectedDir)
            {
                r.Probed = true; r.Tip = p.Tip;
                if (protectedDir) { r.State = St.Fail; r.Text = "이 폴더에는 못 만들어요"; r.Tip = "보호 폴더라 새 파일을 만들 수 없어요."; r.Check = false; r.Pre = true; return; }
                if (p.Block) { r.State = St.Block; r.Text = p.Text; r.Check = false; r.Pre = true; return; }
                r.State = p.Warn ? St.Warn : St.Ok; r.Text = p.Text; r.Check = true;
            }

            // ── 표 다시 그리기 ──
            void Rebuild()
            {
                if (building) return; building = true;
                try
                {
                    if (ph == Ph.Ready) PlanNames(false);
                    grid.SuspendLayout();
                    while (grid.Rows.Count < rows.Count) grid.Rows.Add();
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var r = rows[i]; var row = grid.Rows[i];
                        Set(row, "c", r.Check); Set(row, "o", r.Name); Set(row, "p", r.State == St.Fail || r.State == St.Stopped || r.State == St.Block ? "–" : r.Out != null ? System.IO.Path.GetFileName(r.Out) : r.Plan.Length > 0 ? r.Plan : "–"); Set(row, "s", Mark(r) + r.Text);
                        row.Cells["c"].ReadOnly = ph != Ph.Ready || !r.Makeable;
                        row.Cells["s"].ToolTipText = r.Tip ?? ""; row.Cells["o"].ToolTipText = r.Path;
                    }
                    grid.ResumeLayout(); grid.Invalidate();
                    Apply();
                }
                finally { building = false; }
            }
            static void Set(DataGridViewRow row, string col, object v) { var c = row.Cells[col]; if (!Equals(c.Value, v)) c.Value = v; }
            static string Mark(Row r)
            {
                switch (r.State) { case St.Ok: return ""; case St.Warn: return "! "; case St.Block: return "– "; case St.Made: return "✓ "; case St.Fail: return "✕ "; case St.Stopped: return "– "; default: return ""; }
            }
            static Color MarkInk(St state, Color back)
            {
                var c = (Color)View.Get(View.Get(View.KK.GetType("KanKan.ExplorerTheme"), "Palette"), state == St.Made ? "Ok" : state == St.Warn ? "Warn" : "Bad");
                return Strip.Contrast(c, back) >= 4.5 ? c : Dress.Nudge(c, back, 4.5);
            }
            public string TestInk() { var a = grid.DefaultCellStyle; return string.Join(" ", new[] { St.Made, St.Warn, St.Fail }.Select(x => x + "=" + Strip.Contrast(MarkInk(x, a.BackColor), a.BackColor).ToString("0.0") + "/" + Strip.Contrast(MarkInk(x, a.SelectionBackColor), a.SelectionBackColor).ToString("0.0")).ToArray()) + " 어두움=" + Theme.Dark; }
            // 상태 칸의 앞 표시(✓ ! ✕ –)에만 색을 쓴다
            void CellPaintStatus(object s, DataGridViewCellPaintingEventArgs e)
            {
                if (e.RowIndex < 0 || e.RowIndex >= rows.Count || e.ColumnIndex != 3) return;
                var r = rows[e.RowIndex]; string t = Convert.ToString(e.Value) ?? ""; Color mark = Theme.Muted;
                bool picked = (e.State & DataGridViewElementStates.Selected) != 0; if (r.State == St.Made || r.State == St.Warn || r.State == St.Fail) mark = MarkInk(r.State, picked ? e.CellStyle.SelectionBackColor : e.CellStyle.BackColor);
                if (t.Length < 2 || t[1] != ' ' || "✓!✕–".IndexOf(t[0]) < 0) return;
                e.PaintBackground(e.CellBounds, picked);
                var fl = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.Left;
                Rectangle rc = Rectangle.Inflate(e.CellBounds, -6, 0); string m = t.Substring(0, 1); Size ms = TextRenderer.MeasureText(e.Graphics, m + " ", e.CellStyle.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, m, e.CellStyle.Font, rc, mark, fl);
                TextRenderer.DrawText(e.Graphics, t.Substring(2), e.CellStyle.Font, new Rectangle(rc.X + ms.Width, rc.Y, Math.Max(1, rc.Width - ms.Width), rc.Height), Theme.Text, fl | TextFormatFlags.EndEllipsis);
                e.Handled = true;
            }

            // 새 이름: 같은 폴더에서 원본이름.pdf, 겹치면 (2), (3). 체크한 것만 자리를 차지한다
            void PlanNames(bool finalPlan)
            {
                var taken = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows)
                {
                    r.Plan = ""; if (r.State == St.Made || !r.Check || !(r.Makeable || finalPlan && r.State == St.Wait)) continue;
                    if (!taken.ContainsKey(r.Dir)) { var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase); try { foreach (var x in Directory.GetFileSystemEntries(r.Dir)) h.Add(System.IO.Path.GetFileName(x)); } catch (Exception) { } taken[r.Dir] = h; }
                    string cand = r.Stem + ".pdf"; int k = 2; while (taken[r.Dir].Contains(cand)) cand = r.Stem + " (" + k++ + ").pdf";
                    taken[r.Dir].Add(cand); r.Plan = cand;
                }
            }

            // ── 위·아래 줄 ──
            void Apply()
            {
                int n = rows.Count(r => r.Check && r.Makeable), made = rows.Count(r => r.State == St.Made), failed = rows.Count(r => r.State == St.Fail || r.State == St.Block), stopped = rows.Count(r => r.State == St.Stopped);
                bool lead = ph == Ph.Ready;
                go.Visible = lead; close.Visible = ph == Ph.Ready || ph == Ph.Done; stop.Visible = Running; bar.Visible = Running;
                retry.Visible = ph == Ph.Done && rows.Any(r => (r.State == St.Fail && !r.Pre) || r.State == St.Stopped); view.Visible = ph == Ph.Done && made > 0;
                go.Text = "PDF " + n + "개 만들기"; go.Enabled = n > 0 && !probing;
                stop.Enabled = ph == Ph.Running; if (grid.Columns["c"].Visible != (ph != Ph.Done)) grid.Columns["c"].Visible = ph != Ph.Done;
                if (ph == Ph.Ready) { head.Font = Font; head.Text = "원본은 그대로 두고, 같은 폴더에 PDF를 새로 만들어요."; info.Text = LeftNote(); }
                else if (ph == Ph.Running) { head.Font = Font; head.Text = "다른 일을 하셔도 돼요. 이 창은 옆에 두면 돼요."; info.Text = todoDone + 1 > todoTotal ? "" : (todoDone + 1) + "/" + todoTotal + " · " + nowName; }
                else if (ph == Ph.Stopping) { if (!CleaningUp) head.Text = "멈추는 중… 지금 것만 끝낼게요."; }
                else if (ph == Ph.Done)
                {
                    head.Font = Theme.Ui(10f, FontStyle.Bold);
                    string t = made > 0 ? "PDF " + made + "개를 만들었어요" : "만든 PDF가 없어요"; if (failed > 0) t += " · " + failed + "개는 못 만들었어요"; if (stopped > 0) t += " · " + stopped + "개는 멈춰서 안 했어요";
                    head.Text = t; info.Text = noneLeft ? "남은 것이 없어요" : made > 0 && viewMany ? "첫 폴더의 PDF만 보여 줘요" : failed > 0 && made > 0 ? "이유는 상태 칸에" : failed > 0 ? "이유는 상태 칸에" : "";
                }
            }
            bool viewMany, noneLeft;
            string LeftNote()
            {
                var parts = new List<string>(); if (skippedDocs > 0) parts.Add("문서가 아닌 " + skippedDocs + "개는 뺐어요"); if (skippedKinds > 0) parts.Add("PDF로 못 바꾸는 " + skippedKinds + "개는 뺐어요");
                if (parts.Count == 0 && rows.Any(r => r.Kind == PdfKind.Excel || r.Kind == PdfKind.Slides)) parts.Add("숨긴 시트·슬라이드는 빼고 모두 담아요");
                return string.Join(" · ", parts.ToArray());
            }

            // ── 시험용 ──
            public string Dump()
            {
                var sb = new StringBuilder();
                foreach (var r in rows) sb.Append((r.Check ? "[x] " : "[ ] ") + r.Name + " → " + (r.Out != null ? System.IO.Path.GetFileName(r.Out) : r.Plan.Length > 0 ? r.Plan : "–") + " · " + Mark(r) + r.Text + " || ");
                return sb + "머리=" + head.Text.Replace("\n", " ") + " 아래=" + info.Text + " 단추=" + (go.Visible ? "[" + go.Text + (go.Enabled ? "" : "·꺼짐") + "]" : "") + (stop.Visible ? "[멈추기" + (stop.Enabled ? "" : "·꺼짐") + "]" : "") + (retry.Visible ? "[남은 것만 다시]" : "") + (close.Visible ? "[닫기]" : "") + (view.Visible ? "[만든 PDF 보기]" : "") + " 알림=" + BatchPdf.LastBox.Replace("\n", " ");
            }
            public void SetCheck(int i, bool v) { if (i >= 0 && i < rows.Count) { grid["c", i].Value = v; } }

            // ── 시작 ──
            public void Go()
            {
                if (ph != Ph.Ready || probing) return;
                Begin();
            }
            void Begin()
            {
                var todo = rows.Where(r => r.Check && r.Makeable && r.State != St.Made).ToList(); if (todo.Count == 0) { if (ph == Ph.Done) { noneLeft = true; Apply(); } return; }
                // 눌린 순간 다시 본다: 그새 바뀌었거나 없어졌으면 그 문서만 빼고, 파워포인트는 시작할 때 다시 확인한다
                bool slidesOn = PdfCom.SlidesRunning();
                foreach (var r in todo.ToList())
                {
                    try { var fi = new FileInfo(r.Path); if (!fi.Exists) { Fail(r, "파일이 없어졌어요", null); todo.Remove(r); continue; } if (fi.Length != r.Size || fi.LastWriteTimeUtc.Ticks != r.Ticks) { Fail(r, "그새 바뀌었어요", "살펴본 뒤 파일이 바뀌었어요. 다시 열어 확인해 주세요."); todo.Remove(r); continue; } }
                    catch (Exception) { Fail(r, "파일이 없어졌어요", null); todo.Remove(r); continue; }
                    if (r.Kind == PdfKind.Slides && slidesOn) { Fail(r, "파워포인트가 열려 있어요", "파워포인트가 켜져 있어서 하지 않았어요. 닫은 뒤 [남은 것만 다시]를 눌러 주세요."); todo.Remove(r); }
                }
                if (todo.Count == 0) { ph = Ph.Done; Rebuild(); return; }
                ph = Ph.Running; cancel = false; noneLeft = false; todoTotal = todo.Count; todoDone = 0; nowName = ""; foreach (var r in todo) { r.State = St.Wait; r.Text = "차례를 기다려요"; r.Tip = null; }
                PlanNames(true); bar.Value = 0; bar.Invalidate(); Rebuild();
                runner = runner ?? new PdfCom.Runner();
                var run = runner; var list = todo;
                worker = new Thread(() => Work(run, list)) { IsBackground = true, Name = "KanKanView.pdfwork" }; worker.SetApartmentState(ApartmentState.MTA); worker.Start();
            }
            static void Fail(Row r, string why, string tip) { r.State = St.Fail; r.Text = why; r.Tip = tip; r.Check = false; }

            void Ui(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (Exception) { } }

            void Work(PdfCom.Runner run, List<Row> list)
            {
                var stuck = new HashSet<PdfKind>(); int n = 0;
                foreach (var r in list)
                {
                    n++; var row = r; int num = n;
                    if (cancel) { Ui(() => { row.State = St.Stopped; row.Text = "멈춰서 안 만들었어요"; row.Check = false; todoDone++; Prog(); Rebuild(); }); continue; }
                    if (stuck.Contains(r.Kind)) { Ui(() => { row.State = St.Fail; row.Text = "못 만들었어요"; row.Tip = "앞의 " + PdfCom.Label(row.Kind) + " 문서가 멈춰서 같은 종류는 하지 않았어요."; todoDone++; Prog(); Rebuild(); }); continue; }
                    Ui(() => { row.State = St.Work; row.Text = "만드는 중…"; nowName = row.Name; Rebuild(); });
                    PdfResult res; string made = null; string fail = null, failTip = null;
                    try
                    {
                        res = run.Run(row.Path, row.Kind, num, () => cancel);
                        if (res.Ok)
                        {
                            try { made = PdfCom.Publish(res.Pdf, row.Dir, row.Plan.Length > 0 ? row.Plan : row.Stem + ".pdf", p => { try { View.Call(View.KK.GetType("KanKan.FileOps"), "MarkOwnWrite", p); } catch (Exception) { } }); }
                            catch (PdfCom.PdfFail f) { fail = f.Why; failTip = f.Message; }
                            catch (Exception e) { fail = "못 만들었어요"; failTip = e.Message; }
                        }
                        else { fail = res.Why; failTip = res.Detail; if (res.KindStuck) stuck.Add(row.Kind); }
                    }
                    catch (Exception e) { res = new PdfResult { Why = "못 만들었어요" }; fail = "못 만들었어요"; failTip = e.Message; }
                    run.Cleanup(num);
                    var rr = res; string mm = made, ff = fail, ft = failTip;
                    Ui(() =>
                    {
                        if (mm != null) { row.State = St.Made; row.Out = mm; row.Pages = rr.Pages; row.Text = rr.Pages + "쪽 만들었어요"; row.Tip = System.IO.Path.GetFileName(mm) + " · " + rr.Secs.ToString("0.0") + "초"; row.Check = false; }
                        else if (rr.Cancelled || ff == "멈춰서 안 만들었어요") { row.State = St.Stopped; row.Text = "멈춰서 안 만들었어요"; row.Tip = ft; row.Check = false; }
                        else { row.State = St.Fail; row.Text = ff ?? "못 만들었어요"; row.Tip = ft; row.Check = false; }
                        todoDone++; Prog(); Rebuild();
                    });
                }
                Ui(Finish);
            }
            void Prog() { bar.Value = todoTotal == 0 ? 0 : (double)todoDone / todoTotal; bar.Invalidate(); }

            void Finish()
            {
                bool leave = closeAfter || CloseMainAfter, wasClean = CleaningUp; ph = Ph.Done; CleaningUp = false;
                var mades = rows.Where(r => r.State == St.Made).ToList(); viewMany = mades.Select(r => r.Dir).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1; viewFolder = mades.Count > 0 ? mades[0].Dir : null;
                Rebuild();
                if (leave) { bool main = CloseMainAfter; closeNow = true; Close(); if (main) { try { View.Main.BeginInvoke((Action)(() => View.Main.Close())); } catch (Exception) { } } return; }
                if (wasClean || closeNow) return;
                try { if (Form.ActiveForm != this) { var f = new FLASHWINFO { cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO)), hwnd = View.Main.Handle, dwFlags = FLASHW_TRAY, uCount = 1, dwTimeout = 0 }; FlashWindowEx(ref f); } } catch (Exception) { }     // 앞으로 튀어나오지 않고 작업 표시줄만 한 번 깜빡
            }

            public void StopNow()
            {
                if (ph != Ph.Running) return; cancel = true; ph = Ph.Stopping; stop.Enabled = false; Apply();
            }
            // 만든 PDF 보기: 칸칸 목록에서 새 PDF를 골라 준다(PDF나 폴더 창을 저절로 열지 않는다)
            public void ShowMade()
            {
                if (viewFolder == null) return;
                var files = rows.Where(r => r.State == St.Made && string.Equals(r.Dir, viewFolder, StringComparison.OrdinalIgnoreCase)).Select(r => r.Out).ToArray();
                try { View.Call(View.Main, "RevealFiles", viewFolder, files); } catch (Exception e) { View.Log("만든 PDF 보기: " + e); }
            }
            // 못 만든 것·멈춘 것을 다시 살펴보고 되는 것만 만든다. 이미 만든 것은 다시 만들지 않는다
            public void RetryNow()
            {
                if (ph != Ph.Done || probing) return;
                var again = rows.Where(r => (r.State == St.Fail && !r.Pre) || r.State == St.Stopped).ToList(); if (again.Count == 0) return;
                noneLeft = false; foreach (var r in again) { r.Check = true; r.Out = null; }
                StartProbe(again, true);
            }
        }
    }
}
