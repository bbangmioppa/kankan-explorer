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
    // 창으로 보기. 칸칸 원래 것(ShowLargePreview)은 ShowDialog 라 떠 있는 동안 본 창을 못 쓴다 →
    // 같은 내용 채우기(FillLarge)를 쓰되 본 창을 막지 않는 창으로 연다. 끄기: data\kankanview.txt 에 bigwin=0 (원래 창으로)
    // v1.20.0: 고정(여러 창·다시 열기) · 두 쪽 보기 · 전체 화면 · 비교. 끄기: bigpin=0 / bigtwo=0 / bigfull=0 / bigcompare=0
    sealed class BigWin : Form
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr ScrollMessage(IntPtr h, int m, IntPtr w, ref Point p);
        const uint NoSize = 1, NoMove = 2, NoZ = 4, NoActivate = 0x10;
        static readonly List<BigWin> all = new List<BigWin>();
        static readonly string[] Media4 = { "docHost", "text", "picture", "mediaPane" };

        Control panel; Bitmap snapshot;
        int side; Rectangle before, snapped; bool top;
        string path; bool pinned, quiet, queued; int queuedPage;
        Panel host; Control right;                      // 오른쪽 반: 두 쪽 보기의 다음 쪽 또는 비교할 문서
        bool two, comparing, together = true, diffOn;
        bool full, reveal; Rectangle beforeFull; FormWindowState stateFull;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 100 };
        readonly Loader leftLoad = new Loader(), rightLoad = new Loader();
        Control sameButton, diffButton;

        public static BigWin Current { get { return all.LastOrDefault(); } }
        public static Strip CurrentStrip { get { return Current == null ? null : Current.Left; } }
        new Strip Left { get { return Strips.Of(panel); } }
        new Strip Right { get { return right == null ? null : Strips.Of(right); } }

        public static void Open(Control from)
        {
            BigWin w = all.LastOrDefault(x => !x.pinned); bool fresh = w == null;      // 고정한 창은 그대로 두고 새 창
            if (fresh) w = new BigWin(from);
            w.Fill(from);
            if (fresh) w.Show();
            else { if (w.WindowState == FormWindowState.Minimized) w.WindowState = FormWindowState.Normal; w.Activate(); }
        }

        protected override bool ShowWithoutActivation { get { return quiet; } }

        BigWin(Control from)
        {
            Rectangle wa = Screen.FromControl(from).WorkingArea, owner = View.Main.Bounds;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(Math.Min(860, wa.Width * 4 / 5), Math.Min(650, wa.Height * 4 / 5));
            int step = 28 * (all.Count % 8);
            Location = new Point(Math.Max(wa.X, Math.Min(wa.Right - Width, owner.X + (owner.Width - Width) / 2 + step)), Math.Max(wa.Y, Math.Min(wa.Bottom - Height, owner.Y + (owner.Height - Height) / 2 + step)));
            Icon = View.Main.Icon; KeyPreview = true; ShowInTaskbar = true;
            BackColor = Theme.Toolbar;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F11 && Prefs.On("bigfull")) { e.Handled = true; ToggleFull(); }
                else if (e.KeyCode == Keys.Escape) { e.Handled = true; if (full) ToggleFull(); else if (!pinned) Close(); }      // 고정한 창은 Esc 로 안 닫힘(X 로 닫음)
            };
            AllowDrop = Prefs.On("bigcompare");
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.Link; };
            DragDrop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) BeginInvoke((Action)(() => Compare(f[0]))); };
            top = Prefs.Get("bigtop", "0") == "1";
            Shown += (s, e) => { ApplyTop(); Arrange(); };
            Resize += (s, e) => Arrange();
            tick.Tick += (s, e) => { try { Tick(); } catch (Exception ex) { View.Log("bigwin: " + ex.Message); } };
            tick.Start();
            FormClosed += (s, e) =>
            {
                if (e.CloseReason != CloseReason.UserClosing) EndSaving();      // Windows 끄기 등은 '사용자가 닫음'이 아님 → 목록에 남김
                all.Remove(this); tick.Dispose(); Drop(); SavePinned(); Dispose();
            };
            all.Add(this);
        }

        static void Free(Control p)
        {
            try { ((PictureBox)View.Get(p, "picture")).Image = null; var d = View.Get(p, "direct"); var im = d == null ? null : View.Get(d, "Thumb") as Image; if (im != null) im.Dispose(); } catch { }
        }
        void Drop()
        {
            DropRight();
            if (panel != null) { Free(panel); Controls.Remove(panel); panel.Dispose(); panel = null; }
            if (snapshot != null) { snapshot.Dispose(); snapshot = null; }
        }

        static Control NewPanel(Control parent)
        {
            var p = (Control)Activator.CreateInstance(View.KK.GetType("KanKan.PreviewPanel"), true);
            View.Set(p, "enlargedWindow", true);
            parent.Controls.Add(p);
            return p;
        }
        static void Skin(Control c) { try { View.Call(View.KK.GetType("KanKan.MainForm"), "ApplySkinTo", c); } catch (Exception e) { View.Log("bigwin skin: " + e.Message); } }

        void Fill(Control from)
        {
            bool again = two;
            queued = false; Drop();
            var pic = (PictureBox)View.Get(from, "picture"); var source = Strips.Of(from);
            Image shown = source == null ? pic.Image : source.Tools.Source;
            snapshot = pic.Visible && shown != null ? new Bitmap(shown) : null;
            path = View.Get(from, "key") as string;
            panel = NewPanel(this);
            Skin(this);
            var d = View.Get(from, "direct");
            if (snapshot != null && d != null && (bool)View.Get(d, "Sheet") && View.Get(d, "SheetNames") != null && !(bool)View.Get(from, "useWindowsThumbnail"))
            {   // 엑셀: 원래 큰 창은 그림만 옮겨 시트를 못 넘겼다 → 시트 정보도 넘겨 시트 이동·글 찾기가 되게
                var copy = Activator.CreateInstance(d.GetType(), true);
                foreach (string n in new[] { "Summary", "Sheet", "SheetNames", "SheetIndex", "SheetPath" }) View.Set(copy, n, View.Get(d, n));
                if (View.Get(copy, "SheetPath") == null) View.Set(copy, "SheetPath", path);
                View.Set(copy, "Thumb", new Bitmap(snapshot));
                View.Set(panel, "key", path); View.Set(panel, "direct", copy); View.Set(panel, "directMode", true);
                View.Set(View.Get(panel, "picture"), "<AnchorTopLeft>k__BackingField", true);
                View.Call(panel, "ShowDirect", true);
                View.Call(panel, "ShowZoomHelp", true);
            }
            else View.Call(from, "FillLarge", panel, snapshot);
            if (View.Get(panel, "key") == null) View.Set(panel, "key", path);
            leftLoad.Want = -1;
            Buttons();
            if (again && Prefs.On("bigtwo") && TwoOff() == null) ToggleTwo();
        }

        // 고정해 둔 파일을 다시 열 때: 본 창 미리보기를 거치지 않고 바로 읽는다
        void FillPath(string file, int page)
        {
            Drop(); path = file; panel = NewPanel(this); Skin(this);
            queued = true; queuedPage = page;
            Buttons();
        }

        void Buttons()
        {
            var strip = Strips.Attach(panel);
            var g = strip.ExtraGroup(true);
            strip.Extra(g, "항상 위", "top", "다른 프로그램 위에 계속 떠 있게 해요. 입력하던 창의 자리는 뺏지 않아요.", ToggleTop, () => top);
            strip.Extra(g, "옆에 붙이기", "half", "누를 때마다 화면 오른쪽 반 → 왼쪽 반 → 원래 크기로 바뀌어요.", Snap, () => side != 0 && Bounds == snapped, () => full ? "전체 화면에서는 쓸 수 없어요." : null);
            if (Prefs.On("bigpin")) strip.Extra(g, "고정", "pin", "이 창을 이 파일에 고정해요. 다른 파일은 새 창으로 열리고, 칸칸을 다시 켜면 이 창도 다시 열려요.", TogglePin, () => pinned, () => IsFile(path) ? null : "파일이 아니라서 고정할 수 없어요.");
            var v = strip.ExtraGroup(false);
            if (Prefs.On("bigtwo")) strip.Extra(v, "두 쪽 보기", "two", "책처럼 두 쪽을 나란히 봐요.", ToggleTwo, () => two, TwoOff);
            if (Prefs.On("bigfull")) strip.Extra(v, "전체 화면", "full", "화면을 가득 채워 봐요 (F11). 단추는 마우스를 맨 위로 올리면 나오고, Esc로 나가요.", ToggleFull, () => full);
            if (Prefs.On("bigcompare"))
            {
                strip.Extra(v, "비교", "compare", "다른 파일을 옆에 나란히 놓고 봐요. 파일을 이 창에 끌어 놓아도 돼요. 한 번 더 누르면 끝나요.", () => { if (comparing) StopCompare(); else PickCompare(); }, () => comparing);
                var c = strip.ExtraGroup(false);
                sameButton = strip.Extra(c, "같이 넘기기", "link", "쪽·확대·움직인 자리를 두 문서가 같이 따라가요. 끄고 한쪽만 넘긴 뒤 다시 켜면, 벌어진 쪽수 그대로 같이 넘어가요.", ToggleTogether, () => together && !mixed, () => mixed ? "같은 종류끼리만 돼요." : null);
                diffButton = strip.Extra(c, "다른 곳 표시", "diff", "두 문서에서 다른 글자를 분홍색으로 표시해요. 엑셀은 그림에 보이는 칸만 견줘요.", () => { diffOn = !diffOn; ApplyDiff(); }, () => diffOn, () => diffWhy);
                sameButton.Visible = diffButton.Visible = false;
            }
            strip.Find.Painted = () => Mirror(false);
            Retitle(); strip.Sync(); Arrange();
        }

        void Retitle() { Text = (pinned ? "[고정] " : "") + Path.GetFileName(path ?? "") + (comparing ? " ↔ " + Path.GetFileName(rightPath) : "") + " · 미리보기"; }
        static bool IsFile(string p) { return p != null && p.Length > 3 && (p[1] == ':' || p.StartsWith("\\\\")); }

        void ToggleTop() { top = !top; Prefs.Put("bigtop", top ? "1" : "0"); ApplyTop(); }
        void ApplyTop() { SetWindowPos(Handle, (IntPtr)(top ? -1 : -2), 0, 0, 0, 0, NoSize | NoMove | NoActivate); }

        void Snap()
        {
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            if (side == 0 || Bounds != snapped) { side = 0; before = Bounds; }      // 손으로 옮겼으면 지금 자리를 '원래'로
            side = (side + 1) % 3;
            Rectangle a = Screen.FromControl(this).WorkingArea;
            Rectangle r = side == 0 ? before : new Rectangle(side == 1 ? a.X + a.Width / 2 : a.X, a.Y, side == 1 ? a.Width - a.Width / 2 : a.Width / 2, a.Height);
            SetWindowPos(Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, NoZ | NoActivate);
            snapped = Bounds;
        }

        // ───────── 자리 잡기 ─────────
        static Control Media(Control p)
        {
            foreach (string n in Media4) { var c = (Control)View.Get(p, n); if (c.Visible) return c; }
            return (Control)View.Get(p, "picture");
        }
        bool arranging;
        void Arrange()
        {
            if (panel == null || arranging || WindowState == FormWindowState.Minimized) return;
            arranging = true;
            try
            {
                int W = ClientSize.Width, H = ClientSize.Height, head = Media(panel).Top;
                bool hide = full && !reveal;
                var at = new Rectangle(0, hide ? -head : 0, W, H + (full ? head : 0));       // 전체 화면: 도구줄만큼 위로 밀어 둠 → 나왔다 들어가도 그림 크기는 그대로
                if (panel.Bounds != at) panel.Bounds = at;
                int half = right == null ? 0 : W / 2;
                var max = right == null ? Size.Empty : new Size(Math.Max(10, W - half - 2 * panel.Padding.Left), 0);      // 오른쪽 그림과 같은 폭
                foreach (string n in Media4)
                {
                    var c = (Control)View.Get(panel, n);
                    if (c.MaximumSize != max) { c.MaximumSize = max; panel.PerformLayout(c, "MaximumSize"); }
                }
                if (right == null) return;
                if (comparing) Left.CaptionWidth = half - 10;
                Control bar = (Control)View.Get(panel, "bar"), rbar = (Control)View.Get(right, "bar");
                bool names = comparing && !hide;                                              // 비교: 파일 이름 줄부터, 그 밖은 그림부터
                int y = names ? panel.Top + bar.Top + Left.CaptionRect.Y : panel.Top + head, up = names ? rbar.Top : Media(right).Top;
                var hb = new Rectangle(half, y, W - half, Math.Max(10, panel.Bottom - y));
                if (host.Bounds != hb) host.Bounds = hb;
                var rb = new Rectangle(0, -up, hb.Width, hb.Height + up);
                if (right.Bounds != rb) right.Bounds = rb;
            }
            finally { arranging = false; }
        }

        void MakeRight()
        {
            host = new Panel { BackColor = panel.BackColor };
            Controls.Add(host); host.BringToFront();
            right = NewPanel(host);
            Skin(host);
        }
        void DropRight()
        {
            var l = panel == null ? null : Left;
            if (l != null) { l.PageStep = 1; l.Caption = null; l.Find.Buddy = null; l.Find.Echo = null; l.Find.SetMarks(null); }
            two = comparing = diffOn = settled = prepared = rightBusy = false; diffWhy = null; diff = null; diffJob++; rightPath = null; rightWant = -1;
            if (sameButton != null && !sameButton.IsDisposed) sameButton.Visible = diffButton.Visible = false;
            if (right == null) return;
            Control r = right, h = host; right = null; host = null;
            if (Strip.Touched == r) Strip.Touched = panel;
            Free(r); Controls.Remove(h); h.Dispose();
        }

        void Tick()
        {
            if (panel == null || IsDisposed) return;
            if (queued)
            {   // 여러 개를 한꺼번에 읽으면 서로 막혀 15초를 넘기는 파일이 생김 → 한 창씩. 오래 걸리는 한글은 맨 뒤에
                if (all.Any(o => !o.queued && o.leftLoad.Want >= 0) || all.Where(o => o.queued).OrderBy(o => IsHwp(o.path) ? 1 : 0).First() != this) return;
                queued = false; leftLoad.Begin(queuedPage);
                View.Call(panel, "ShowFiles", new object[] { new[] { path } });
                return;
            }
            leftLoad.Push(panel); if (comparing) rightLoad.Push(right);
            if (full)
            {
                Point m = PointToClient(Cursor.Position); bool inside = ClientRectangle.Contains(m);
                bool keep = Left.Find.Open || Left.Editing || Right != null && Right.Editing || testReveal;
                reveal = keep || inside && (reveal ? m.Y < Media(panel).Top + 12 : m.Y < 4);
            }
            if (two) TickTwo(); else if (comparing) TickCompare();
            Arrange();
            if (pinned) SavePinned();
        }

        // ───────── 전체 화면 ─────────
        void ToggleFull()
        {
            if (!full)
            {
                stateFull = WindowState; if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                beforeFull = Bounds; full = true; reveal = false;
                FormBorderStyle = FormBorderStyle.None; Bounds = Screen.FromRectangle(beforeFull).Bounds;
            }
            else
            {
                full = reveal = false; FormBorderStyle = FormBorderStyle.Sizable; Bounds = beforeFull;
                if (stateFull == FormWindowState.Maximized) WindowState = stateFull;
            }
            ApplyTop(); Arrange();
        }

        // ───────── 두 쪽 보기 ─────────
        string TwoOff()
        {
            if (comparing) return "비교하는 동안에는 쓸 수 없어요.";
            var f = Left.Find;
            if (f.IsSheet) return "엑셀에서는 쓸 수 없어요.";
            if (!f.CanReadPdf) return "쪽 그림이 있는 PDF·한글에서만 쓸 수 있어요.";
            return f.PageCount > 1 ? null : "한 쪽짜리 문서예요.";
        }
        void ToggleTwo()
        {
            if (two) { DropRight(); Arrange(); Left.Sync(); return; }
            if (TwoOff() != null) return;
            MakeRight(); two = true;
            using (var copy = new Bitmap((Image)View.Get(View.Get(panel, "direct"), "Thumb"))) View.Call(panel, "FillLarge", right, copy);       // 같은 PDF 내용을 나눠 씀
            right.Visible = false;
            var s = Strips.Attach(right); s.Slave = true; s.Master = Left; s.Find.Follow = Left.Find; s.Find.Painted = () => Mirror(true);
            Left.PageStep = 2; Left.Find.Echo = (PictureBox)View.Get(right, "picture");
            if (Left.Find.Page % 2 == 1) Left.Jump(Left.Find.Page + 1);
            Tick(); Left.Sync();
        }
        void TickTwo()
        {
            if (TwoOff() != null) { DropRight(); return; }
            int want = Left.Find.Page + 1; bool last = want >= Left.Find.PageCount;
            if (!last && !Left.Busy) RightPage(want);
            bool show = !last && (Right.Find.Page == want || Left.Busy && right.Visible);
            if (right.Visible != show) { right.Visible = show; if (show) { Arrange(); Mirror(false); } }
        }

        // 오른쪽 쪽 그림: 칸칸의 쪽 넘기기 자리(한 번에 하나)를 쓰지 않고 따로 그려 왼쪽과 부딪히지 않게 한다
        bool rightBusy; int rightWant = -1; DateTime rightRetry;
        void RightPage(int page)
        {
            rightWant = page;
            if (Right.Find.Page == page) { rightWant = -1; return; }
            if (rightBusy || DateTime.Now < rightRetry) return;
            object d = View.Get(right, "direct"); var bytes = d == null ? null : View.Get(d, "PdfBytes") as byte[]; if (bytes == null) return;
            Control r = right; rightBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Image im = null; try { im = PicFind.Draw(bytes, page); } catch (Exception e) { View.Log("오른쪽 " + (page + 1) + "쪽: " + (e.InnerException ?? e).Message); }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (r != right || r.IsDisposed || View.Get(r, "direct") != d) { if (im != null) im.Dispose(); return; }
                        rightBusy = false;
                        if (im == null) { rightRetry = DateTime.Now.AddSeconds(1); return; }
                        var pic = (PictureBox)View.Get(r, "picture"); var old = View.Get(d, "Thumb") as Image;
                        View.Set(d, "Thumb", im); View.Set(r, "pdfPage", (uint)page);
                        if (pic.Image == old) pic.Image = null;
                        if (old != null) old.Dispose();
                        View.Call(r, "ShowDirect", true);
                        Mirror(false); Tick();
                    }));
                }
                catch (InvalidOperationException) { if (im != null) im.Dispose(); }
            });
        }

        // 확대·움직인 자리를 다른 쪽 그림에 옮긴다. 움직인 비율로 옮겨 크기가 다른 문서도 맞음
        void Mirror(bool fromRight)
        {
            if (right == null || right.IsDisposed || !(two || comparing && together && !mixed)) return;
            if (fromRight != (Strip.Touched == right)) return;                                 // 방금 만진 쪽이 이끈다
            var a = (PictureBox)View.Get(fromRight ? right : panel, "picture"); var b = (PictureBox)View.Get(fromRight ? panel : right, "picture");
            if (a.Image == null || b.Image == null || !a.Visible || !b.Visible) return;
            double za = (double)View.Get(a, "zoom"); bool moved = Math.Abs(za - (double)View.Get(b, "zoom")) > 1e-6;
            if (moved) View.Set(b, "zoom", za);
            PointF ra = Range(a), rb = Range(b), oa = (PointF)View.Get(a, "offset"), ob = (PointF)View.Get(b, "offset");
            Func<float, float, float, float> map = (o, r, to) => r < 0.5f ? 0 : Math.Max(-1, Math.Min(1, o / r)) * to;
            var want = new PointF(map(oa.X, ra.X, rb.X), map(oa.Y, ra.Y, rb.Y));
            var has = new PointF(Math.Max(-rb.X, Math.Min(rb.X, ob.X)), Math.Max(-rb.Y, Math.Min(rb.Y, ob.Y)));
            if (Math.Abs(want.X - has.X) > 0.6f || Math.Abs(want.Y - has.Y) > 0.6f) { View.Set(b, "offset", want); moved = true; }
            if (moved) { b.Cursor = a.Cursor; b.Invalidate(); }
        }
        static PointF Range(PictureBox p) { var s = (RectangleF)View.Get(p, "Shown"); return new PointF(Math.Max(0, (s.Width - p.ClientSize.Width) / 2), Math.Max(0, (s.Height - p.ClientSize.Height) / 2)); }

        // ───────── 비교 ─────────
        bool mixed { get { return comparing && settled && Left.Find.Kind != Right.Find.Kind; } }
        string rightPath, diffWhy; int gap, lastLeft, lastRight, diffJob; bool settled, prepared; object diffLeft, diffRight; DiffResult diff;

        void PickCompare()
        {
            using (var d = new OpenFileDialog { Title = "비교할 파일 고르기", Filter = "모든 파일|*.*", CheckFileExists = true })
            {
                try { if (IsFile(path)) d.InitialDirectory = Path.GetDirectoryName(path); } catch (ArgumentException) { }
                if (d.ShowDialog(this) == DialogResult.OK) Compare(d.FileName);      // 고르는 창이 이 창 위에 뜸
            }
        }
        public void Compare(string file)
        {
            if (panel == null || !Prefs.On("bigcompare")) return;
            if (Directory.Exists(file)) { Left.Message = "폴더는 비교할 수 없어요. 파일을 놓아 주세요."; Left.Sync(); return; }
            Left.Message = "";
            DropRight(); MakeRight(); comparing = true; rightPath = file; diffWhy = "두 문서를 읽는 중이에요.";
            var s = Strips.Attach(right); s.Slave = s.Compact = true; s.Tail = Path.GetFileName(file); s.Find.Lead = Left.Find; s.Find.Painted = () => Mirror(true);
            Left.Caption = Path.GetFileName(path ?? ""); Left.Find.Buddy = s.Find; Strip.Touched = panel;
            sameButton.Visible = diffButton.Visible = true;
            rightLoad.Begin(0);
            View.Call(right, "ShowFiles", new object[] { new[] { file } });
            Retitle(); Left.Sync(); s.Sync(); Arrange();
        }
        void StopCompare() { if (Left.Find.Open) Left.Find.CloseFind(); DropRight(); Retitle(); Left.Sync(); Arrange(); }

        void ToggleTogether()
        {
            together = !together;
            gap = Right.Find.PageCount > 0 ? Right.Find.Page - Left.Find.Page : 0; lastLeft = Left.Find.Page; lastRight = Right.Find.Page; rightWant = -1;
            Mirror(false);
        }

        void TickCompare()
        {
            PicFind l = Left.Find, r = Right.Find;
            if (rightLoad.Want >= 0 || leftLoad.Want >= 0 || !l.Ready || !r.Ready) return;
            if (!settled) { settled = true; gap = 0; lastLeft = -1; lastRight = r.Page; if (l.Open) l.Echoes(); }
            if (!prepared || diffLeft != l.Doc || diffRight != r.Doc) PrepareDiff();
            if (!together || mixed) return;
            SameText();
            if (Left.Busy || Right.Busy || rightBusy) return;
            int lp = l.Page, rp = r.Page;
            if (rightWant >= 0) RightPage(rightWant);                                      // 앞의 그리기가 실패했으면 다시
            else if (rp != lastRight && Strip.Touched == right)
            {   // 오른쪽을 넘겼으면 왼쪽도
                int to = Math.Max(0, Math.Min(l.PageCount - 1, rp - gap)); lastRight = rp; lastLeft = to;
                if (to != lp && l.PageCount > 1) Left.Jump(to + 1);
            }
            else if (lp != lastLeft)
            {
                int to = Math.Max(0, Math.Min(r.PageCount - 1, lp + gap)); lastLeft = lp; lastRight = to;
                if (to != rp && r.PageCount > 1) { if (r.IsSheet) Right.Jump(to + 1); else RightPage(to); }
            }
        }

        // 글 화면끼리: 스크롤 자리와 글자 크기
        void SameText()
        {
            bool fromRight = Strip.Touched == right;
            var a = (RichTextBox)View.Get(fromRight ? right : panel, "text"); var b = (RichTextBox)View.Get(fromRight ? panel : right, "text");
            if (!a.Visible || !b.Visible) return;
            if (Math.Abs(a.ZoomFactor - b.ZoomFactor) > 0.01f) b.ZoomFactor = a.ZoomFactor;
            Point pa = Point.Empty, pb = Point.Empty; ScrollMessage(a.Handle, 0x4DD, IntPtr.Zero, ref pa); ScrollMessage(b.Handle, 0x4DD, IntPtr.Zero, ref pb);
            if (Math.Abs(pa.Y - pb.Y) > 2) ScrollMessage(b.Handle, 0x4DE, IntPtr.Zero, ref pa);
        }

        void PrepareDiff()
        {
            PicFind l = Left.Find, r = Right.Find; prepared = true; diffLeft = l.Doc; diffRight = r.Doc; diff = null; int my = ++diffJob;
            var a = l.AllText(); var b = r.AllText(); int kind = l.Kind;
            diffWhy = a == null || b == null ? "글을 읽을 수 있는 파일끼리만 돼요." : kind != r.Kind ? "같은 종류끼리만 돼요(PDF·한글끼리, 엑셀끼리, 글 파일끼리)." : "두 문서를 읽는 중이에요.";
            ApplyDiff();
            if (a == null || b == null || kind != r.Kind) return;
            new Thread(() =>
            {
                DiffResult res = null; string why = null;
                try
                {
                    var x = a(); var y = b();
                    if (x.All(p => p == null) || y.All(p => p == null)) why = "글자 정보가 없는 스캔 문서라 견줄 수 없어요.";
                    else res = kind == 2 ? DiffResult.Cells(x, y) : DiffResult.Text(x, y);
                }
                catch (Exception e) { why = "두 문서의 글을 견주지 못했어요."; View.Log("diff: " + e); }
                try { BeginInvoke((Action)(() => { if (my != diffJob || !comparing) return; diff = res; diffWhy = why; ApplyDiff(); })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "KanKanView.diff" }.Start();
        }
        void ApplyDiff()
        {
            bool on = diffOn && diff != null;
            Left.Find.SetMarks(on ? diff.Left : null); Right.Find.SetMarks(on ? diff.Right : null);
            Left.Caption = Path.GetFileName(path ?? "") + (on ? diff.Where(Left.Find.Kind) : ""); Right.Tail = Path.GetFileName(rightPath) + (on ? diff.HowMany : "");
            Left.Sync(); Right.Sync();
        }

        // ───────── 고정: 다음에 켤 때 다시 열기 (data\kankanview_windows.txt, 창마다 한 줄) ─────────
        static string ListFile { get { return Path.Combine(View.DataDir, "kankanview_windows.txt"); } }
        static readonly List<string> away = new List<string>();      // 드라이브가 안 잡혀 이번에는 못 연 것 → 지우지 않고 남겨 둠
        static string saved; static bool ending, restoring;

        void TogglePin() { pinned = !pinned; Retitle(); SavePinned(); }

        static void SavePinned()
        {
            if (ending || restoring || !Prefs.On("bigpin")) return;
            string now = string.Join("\r\n", all.Where(w => w.pinned && w.panel != null).Select(w => w.Record()).Concat(away).ToArray());
            if (now == saved || saved == null && now.Length == 0 && !File.Exists(ListFile)) return;
            saved = now;
            try { Directory.CreateDirectory(View.DataDir); File.WriteAllText(ListFile + ".new", now, Encoding.UTF8); File.Copy(ListFile + ".new", ListFile, true); }
            catch (Exception e) { View.Log("고정 저장: " + e.Message); }
        }
        static void EndSaving() { SavePinned(); ending = true; }

        string Record()
        {
            Rectangle r = full ? beforeFull : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            int page = queued ? queuedPage : leftLoad.Want > 0 ? leftLoad.Want : Left.Find.PageCount > 0 ? Left.Find.Page : 0;
            bool max = WindowState == FormWindowState.Maximized || full && stateFull == FormWindowState.Maximized;
            return string.Join("\t", new[] { path, page.ToString(), r.X.ToString(), r.Y.ToString(), r.Width.ToString(), r.Height.ToString(), max ? "1" : "0", top ? "1" : "0" });
        }

        public static void Install()
        {
            if (!Prefs.On("bigwin") || !Prefs.On("toolbar") || !Prefs.On("bigpin")) return;
            View.Main.FormClosed += (s, e) => EndSaving();
            if (!File.Exists(ListFile)) return;
            string[] lines = File.ReadAllLines(ListFile, Encoding.UTF8).Where(l => l.Split('\t').Length >= 8).Take(20).ToArray();
            if (lines.Length == 0) return;
            restoring = true;
            new Thread(() =>
            {   // 없는 파일·안 잡히는 드라이브 확인은 뒤에서(화면이 안 멈추게)
                Thread.Sleep(1200);
                var ready = new List<string[]>(); var later = new List<string>();
                foreach (string l in lines)
                {
                    string[] f = l.Split('\t');
                    try { if (File.Exists(f[0])) ready.Add(f); else if (!Directory.Exists(Path.GetDirectoryName(f[0]))) later.Add(l); else View.Log("고정 창: 파일이 없어 건너뜀"); }
                    catch (Exception e) { View.Log("고정 창: " + e.Message); }
                }
                try
                {
                    View.Main.BeginInvoke((Action)(() =>
                    {
                        away.AddRange(later);
                        foreach (var f in ready) try { Restore(f); } catch (Exception e) { View.Log("고정 창 열기: " + e); }
                        restoring = false; SavePinned();
                    }));
                }
                catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "KanKanView.pins" }.Start();
        }

        static void Restore(string[] f)
        {
            Func<int, int> n = i => { int v; return int.TryParse(f[i], out v) ? v : 0; };
            var w = new BigWin(View.Main) { quiet = true, pinned = true, top = f[7] == "1" };
            var r = new Rectangle(n(2), n(3), Math.Max(320, n(4)), Math.Max(240, n(5)));
            // 제목 줄이 어느 화면에서도 안 보이면(모니터가 바뀜) 본 창이 있는 화면으로
            var bar = new Rectangle(r.X + 40, r.Y, Math.Max(80, r.Width - 80), 30);
            if (!Screen.AllScreens.Any(s => { var x = Rectangle.Intersect(s.WorkingArea, bar); return x.Width >= 80 && x.Height >= 20; }))
            {
                Rectangle a = Screen.FromControl(View.Main).WorkingArea; r.Size = new Size(Math.Min(r.Width, a.Width), Math.Min(r.Height, a.Height));
                r.Location = new Point(a.X + (a.Width - r.Width) / 2, a.Y + (a.Height - r.Height) / 2);
            }
            w.Bounds = r;
            w.FillPath(f[0], n(1));
            if (f[6] == "1") w.WindowState = FormWindowState.Maximized;
            w.Show(); w.quiet = false;
        }

        static bool IsHwp(string p) { return p != null && (p.EndsWith(".hwp", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".hwpx", StringComparison.OrdinalIgnoreCase)); }
        static bool Converting(Control p) { return p != null && !p.IsDisposed && (bool)View.Get(p, "HwpPagesBusy"); }
        // 파일을 직접 연 미리보기: 첫 쪽 그리기가 다른 그리기와 겹쳐 실패하면 다시 하고, 준비되면 보던 쪽으로
        sealed class Loader
        {
            public int Want = -1; DateTime until, retry, began; int tries, jumps, again;
            public void Begin(int page) { Want = page; until = DateTime.Now.AddSeconds(180); retry = DateTime.MinValue; began = DateTime.Now; tries = jumps = again = 0; }
            public void Push(Control p)
            {
                if (Want < 0) return;
                if (DateTime.Now > until) { Want = -1; return; }
                var s = Strips.Of(p); object d = View.Get(p, "direct");
                if (s != null && ((Control)View.Get(p, "text")).Visible && !((Control)View.Get(p, "bar")).Visible) View.Call(p, "ShowZoomHelp", true);      // 글 파일은 단추 줄이 꺼진 채로 열림
                if (d == null && ((Control)View.Get(p, "text")).Visible) { Want = -1; return; }
                if (d == null && DateTime.Now > began.AddSeconds(17))
                {   // 15초 안에 못 읽었다고 멈춘 것: 두 번까지 다시
                    if (again++ >= 2) { Want = -1; return; }
                    string file = View.Get(p, "key") as string; began = DateTime.Now; View.Set(p, "key", null); View.Call(p, "ShowFiles", new object[] { new[] { file } }); return;
                }
                if (s == null || d == null || s.Busy || (bool)View.Get(p, "HwpPagesBusy")) return;
                string key = View.Get(p, "key") as string ?? "";
                if (View.Get(d, "PdfBytes") == null && IsHwp(key) && tries < 4)
                {   // 한글 쪽 그림은 칸칸이 한 번에 하나만 바꾸고, 새로 시작하면 앞의 것을 꺼 버린다 → 다른 창이 다 바꾸기를 기다렸다가 다시
                    if (retry == DateTime.MinValue) retry = DateTime.Now.AddSeconds(1);
                    if (DateTime.Now < retry || all.Any(o => Converting(o.panel) || Converting(o.right))) return;
                    tries++; retry = DateTime.Now.AddSeconds(2); View.Set(p, "hwpPagesGen", -1); View.Call(p, "MaybeStartPages");
                    return;
                }
                if (View.Get(d, "PdfBytes") != null && (uint)View.Get(d, "PdfPages") == 0)
                {
                    if (DateTime.Now > retry) { retry = DateTime.Now.AddSeconds(1.2); View.Call(p, "MovePdfPage", 0u); }
                    return;
                }
                if (Want > 0 && Want < s.Find.PageCount && s.Find.Page != Want && jumps < 10)
                {   // 다른 그리기와 겹치면 넘기기가 그냥 무시됨 → 그 쪽이 나올 때까지
                    if (DateTime.Now > retry || jumps == 0) { retry = DateTime.Now.AddSeconds(1.2); jumps++; s.Jump(Want + 1); }
                    return;
                }
                Want = -1;
            }
        }

        // 시험용
        bool testReveal;
        public static string TestList() { return all.Count + "개: " + string.Join(" | ", all.Select(w => w.Text + " " + w.Bounds + " " + (w.panel == null ? "" : w.Left.Find.Page + 1 + "/" + w.Left.Find.PageCount + "쪽")).ToArray()); }
        public void TestReveal(bool on) { testReveal = on; Tick(); }
        public void TestFull() { ToggleFull(); }
        public Strip TestRight { get { return Right; } }
        public string State()
        {
            Func<Control, string> z = p => { var pic = (PictureBox)View.Get(p, "picture"); return ((double)View.Get(pic, "zoom")).ToString("0.###") + "@" + View.Get(pic, "offset") + " 자리=" + pic.RectangleToScreen(pic.ClientRectangle); };
            return "창 top=" + top + " side=" + side + " 고정=" + pinned + " 두쪽=" + two + " 전체=" + full + " 비교=" + comparing + " 같이=" + together + " 다른곳=" + diffOn + "/" + (diff == null ? diffWhy : diff.HowMany + diff.Where(Left.Find.Kind)) + " bounds=" + Bounds + " 왼=" + z(panel) + (right == null ? "" : " 오=" + right.Visible + " " + (Right.Find.Page + 1) + "/" + Right.Find.PageCount + "쪽 " + z(right) + " 꼬리=" + Right.Tail) + " 본창 Enabled=" + View.Main.Enabled;
        }
    }
}
