// 두 폴더 비교(12/2): 두 칸에 열린 폴더를 1단계만 이름·크기·수정 시각으로 비교해 표시만 한다.
// 파일을 복사·삭제·이동하지 않는다.
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using System;

namespace KanKan
{
    internal static class FolderCompare
    {
        internal const int OnlyHere = 1, Different = 2;
        // USB(FAT)는 수정 시각이 2초 단위라, 2초 이하 차이는 같은 것으로 본다.
        private const double SameSeconds = 2.0;
        // 배지 색: 한쪽만 = 파랑, 다름 = 칸칸 주의 색(DESIGN WARN #e0a100)
        internal static readonly Color OnlyColor = Color.FromArgb(37, 99, 235), DiffColor = SkinPalette.Warn;
        private static readonly Color DiffInk = Color.FromArgb(0x1D, 0x24, 0x30), DarkOnlyTint = Color.FromArgb(96, 165, 250);
        private static readonly Color LightDiffEdge = Color.FromArgb(0x8A, 0x5F, 0x00);

        // 파일 목록이 읽는다(UI 스레드 전용): 전체 경로 → 표시
        internal static Dictionary<string, int> Marks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        internal static Action<string> ListReloaded;   // 파일 목록이 폴더를 다시 읽으면 알림
        internal static BrowserHost MarkedA, MarkedB;  // 표시를 그리는 칸은 비교 중인 이 둘뿐
        // 요약 줄의 'OO에만 N'을 누르면 그 칸은 '한쪽만' 줄만 보여 준다(다시 누르면 전체). null = 전체.
        internal static BrowserHost OnlyShown;
        internal static bool Hides(BrowserHost host, string path) { return host != null && host == OnlyShown && MarkOf(host, path) != OnlyHere; }

        internal static int MarkOf(BrowserHost host, string path)
        {
            if (host == null || (host != MarkedA && host != MarkedB)) return 0;
            int m; return path != null && Marks.TryGetValue(path, out m) ? m : 0;
        }
        internal static Color ColorOf(int mark) { return mark == OnlyHere ? OnlyColor : DiffColor; }
        internal static Color InkOf(int mark) { return mark == OnlyHere ? Color.White : DiffInk; }
        // 줄 바탕은 옅게. 어두운 스킨은 따로 정한 색·세기를 쓴다.
        internal static Color RowTint(Color row, int mark)
        {
            bool only = mark == OnlyHere;
            if (ExplorerTheme.IsDark) return SkinPalette.Mix(row, only ? DarkOnlyTint : DiffColor, only ? .12 : .09);
            return SkinPalette.Mix(row, ColorOf(mark), only ? .12 : .16);
        }
        internal static string WordOf(int mark) { return mark == OnlyHere ? L.T("한쪽만") : L.T("다름"); }

        // 스킨 대비(12/2): 바탕에 묻히는 배지에만 테두리를 두른다(밝은 스킨의 노랑 · 어두운 스킨의 파랑). 나머지는 바탕색 그대로.
        internal static Color EdgeOf(int mark)
        {
            if (SystemInformation.HighContrast) return ColorOf(mark);
            if (ExplorerTheme.IsDark) return mark == OnlyHere ? DarkOnlyTint : ColorOf(mark);
            return mark == OnlyHere ? ColorOf(mark) : LightDiffEdge;
        }
        internal static void DrawBadge(Graphics g, Rectangle badge, int mark)
        {
            using (var brush = new SolidBrush(ColorOf(mark))) RoundedChrome.Fill(g, brush, badge, 4);
            if (EdgeOf(mark) == ColorOf(mark)) return;
            using (var pen = new Pen(EdgeOf(mark))) RoundedChrome.Stroke(g, pen, new Rectangle(badge.X, badge.Y, badge.Width - 1, badge.Height - 1), 4);
        }
        // 어두운 스킨의 강조색은 카드 바탕에서 흐려서 밝은 쪽을 쓴다.
        internal static Color CardEdge { get { return ExplorerTheme.IsDark ? ExplorerTheme.AccentText : ExplorerTheme.Accent(0); } }

        internal sealed class Result
        {
            public readonly Dictionary<string, int> Marks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public int OnlyA, OnlyB, Differ;
            public int FailedSide;      // 0 = 성공, 1 = 첫 폴더, 2 = 둘째 폴더를 못 읽음
            public string Why;
        }

        // 비교에 쓰는 값만 읽어 둔다.
        private sealed class Entry
        {
            public string FullName;
            public bool IsFile;
            public long Length;
            public DateTime Written;
        }

        // 파일 목록(FileRows.LoadFolder)과 같게 숨김·시스템 항목은 뺀다.
        private static Dictionary<string, Entry> Read(string folder)
        {
            SlowTest.At("compare", folder);
            var found = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (FileSystemInfo item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                if ((item.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                SlowTest.At("compare-item", folder);
                FileInfo file = item as FileInfo;
                found[item.Name] = new Entry { FullName = item.FullName, IsFile = file != null, Length = file == null ? 0 : file.Length, Written = item.LastWriteTimeUtc };
            }
            return found;
        }

        // 뒤 스레드에서 부른다. 크기·시각은 목록을 읽을 때 같이 온 값이라 파일을 따로 열지 않는다.
        // 항목 값 읽기까지 폴더별 예외 처리 안이라 예외가 밖으로 나가지 않는다.
        internal static Result Run(string a, string b)
        {
            var result = new Result();
            Dictionary<string, Entry> left = null, right;
            try { left = Read(a); right = Read(b); }
            catch (Exception ex)
            {
                result.FailedSide = left == null ? 1 : 2;
                // 요약 줄 틀이 '폴더를 {1}.'라서 이유는 '읽을 수 없어요'로 시작해야 문장이 된다.
                result.Why = ex is UnauthorizedAccessException || ex is System.Security.SecurityException ? L.T("읽을 수 없어요") + "(" + L.T("접근 권한이 없어요") + ")" :
                    ex is PathTooLongException ? L.T("읽을 수 없어요(경로가 너무 긴 항목이 있어요)") : L.T("읽을 수 없어요");
                return result;
            }
            foreach (var pair in left)
            {
                Entry other;
                if (!right.TryGetValue(pair.Key, out other)) { result.Marks[pair.Value.FullName] = OnlyHere; result.OnlyA++; }
                else if (Differs(pair.Value, other)) { result.Marks[pair.Value.FullName] = Different; result.Marks[other.FullName] = Different; result.Differ++; }
            }
            foreach (var pair in right)
                if (!left.ContainsKey(pair.Key)) { result.Marks[pair.Value.FullName] = OnlyHere; result.OnlyB++; }
            return result;
        }

        private static bool Differs(Entry x, Entry y)
        {
            if (!x.IsFile && !y.IsFile) return false;       // 폴더끼리는 안을 보지 않으므로 이름이 같으면 같음
            if (!x.IsFile || !y.IsFile) return true;        // 같은 이름인데 한쪽은 파일, 한쪽은 폴더
            return x.Length != y.Length || Math.Abs((x.Written - y.Written).TotalSeconds) > SameSeconds;
        }
    }

    public partial class BrowserHost { internal void CompareFilterChanged() { if (fileRows != null) fileRows.CompareFilterChanged(); } }
    internal sealed partial class FileRows { internal void CompareFilterChanged() { RenderRows(); } }

    // 좁아져도 두 줄로 접히지 않고 가운데 한 줄 + 줄임표.
    internal sealed class OneLineLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class NoFocusButton : Button
    {
        public NoFocusButton()
        {
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false; FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand; UseVisualStyleBackColor = false;
            FlatAppearance.BorderSize = 0; AutoSize = true; Padding = new Padding(6, 1, 6, 1);
        }
    }

    // 맨 위 요약 줄 + 비교 진행. 두 칸 중 하나가 다른 폴더·탭으로 가면 저절로 해제한다.
    internal sealed class CompareBar : Panel
    {
        // 요약: 굵은 head + 회색 작은 tail. 안내 글은 head 만 보통 글씨로.
        private readonly Label head = new OneLineLabel { Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
        private readonly Label tail = new OneLineLabel { Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
        // 회색 글 바로 뒤의 '?' → 요약 줄 아래 설명 카드(초점 안 뺏음)
        internal readonly NoFocusButton HelpButton = new NoFocusButton { Text = "?", AutoSize = false, Padding = new Padding(0), AccessibleName = L.T("색 표시 뜻과 쓰는 예"), Visible = false };
        internal CompareHelpCard Card { get; private set; }
        internal int TailRight { get { return tail.Right; } }
        internal Button CloseButton { get { return close; } }
        private readonly ToolTip helpTip = new ToolTip();
        internal readonly Button SyncButton = new RoundedButton { Text = L.T("바뀐 것 복사…"), Dock = DockStyle.Right, AutoSize = true, TabStop = false, Kind = Kind.Quiet };
        private readonly Button close = new RoundedButton { Text = L.T("비교 해제"), Dock = DockStyle.Right, AutoSize = true, TabStop = false, Kind = Kind.Quiet };
        private readonly Timer watch = new Timer { Interval = 300 };
        private readonly Timer again = new Timer { Interval = 700 };
        // 아직 안 돌아온 드라이브(시스템 드라이브 포함: C: 아래 USB·네트워크 연결 지점도 멈출 수 있다)에는 스레드를 또 쌓지 않는다.
        private static readonly HashSet<string> busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private BrowserHost first, second;
        private Pane firstPane, secondPane;
        private readonly EventHandler moved;
        private string firstPath, secondPath, firstName, secondName;
        private int version, runningVersion = -1, startedAt;
        private bool queued, slowShown;
        private int onlySide;                   // 0 = 전체, 1·2 = 그 칸의 '한쪽만' 줄만 보는 중
        internal int OnlySide { get { return onlySide; } }
        internal static int ThreadsStarted;     // 점검용
        internal int Applied;                   // 점검용: 결과를 화면에 적용한 횟수

        internal bool Active { get; private set; }
        internal FolderCompare.Result Last { get; private set; }
        internal string Message { get { return tail.Text.Length == 0 ? head.Text : head.Text + " · " + tail.Text; } }
        internal void TestStopWatch() { watch.Stop(); }

        public CompareBar()
        {
            Dock = DockStyle.Top;
            Visible = false;
            Padding = new Padding(10, 3, 6, 3);
            Controls.Add(HelpButton);    // 자리는 FitTail 이 회색 글 바로 뒤로 잡는다
            Controls.Add(tail);
            Controls.Add(head);
            Controls.Add(SyncButton);
            Controls.Add(close);
            SyncButton.Click += delegate
            {
                if (!Active || Last == null || Last.FailedSide != 0) return;
                Bundle864.SyncFolders(FindForm(), firstPath, secondPath, firstName, secondName);
                Scan();
            };
            helpTip.SetToolTip(SyncButton, L.T("한쪽에만 있거나 새로 고친 파일을 다른 쪽으로 복사해요.\n복사할 목록을 먼저 보여 주고, 덮어쓰기 전 파일은 _이전버전에 남겨요."));
            moved = delegate { Watch(); };      // 이동·탭 전환 알림이 오면 바로 확인
            close.Click += delegate { Clear(); };
            HelpButton.Click += delegate { ToggleCard(); };
            helpTip.SetToolTip(HelpButton, L.T("색 표시의 뜻을 알려 줘요\n헷갈릴 때 눌러 보세요"));
            tail.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowOnly(PartAt(e.X)); };
            tail.MouseMove += delegate(object s, MouseEventArgs e) { tail.Cursor = PartAt(e.X) != 0 ? Cursors.Hand : Cursors.Default; };
            watch.Tick += delegate { Watch(); };
            again.Tick += delegate { again.Stop(); Scan(); };
        }

        private void Say(string bold, string small)
        {
            bool summary = small.Length > 0;
            head.Font = ExplorerTheme.UiFont(9.5f, summary ? FontStyle.Bold : FontStyle.Regular);
            head.Text = bold;
            tail.Text = small;
            tail.Visible = summary;
            // 요약은 글 너비만큼(위아래 가운데 맞춤), 안내 글은 줄 전체.
            head.Dock = summary ? DockStyle.Left : DockStyle.Fill;
            HelpButton.Visible = summary;
            if (!summary) CloseCard();
            FitTail();
        }

        // '?'·'비교 해제' 자리를 먼저 잡고, 남는 폭에 굵은 글 → 회색 글 순서로(모자라면 줄임표). '?'는 글 바로 뒤.
        private void FitTail()
        {
            if (tail.Text.Length == 0) return;
            int all = Math.Max(0, ClientSize.Width - Padding.Horizontal - close.Width - SyncButton.Width - HelpButton.Width - 4);
            head.Width = Math.Min(all, TextRenderer.MeasureText(head.Text, head.Font).Width + 10);
            int room = all - head.Width;
            tail.Width = Math.Max(0, Math.Min(room, TextRenderer.MeasureText(tail.Text, tail.Font).Width + 4));
            HelpButton.Location = new Point(Padding.Left + head.Width + tail.Width, Padding.Top);
            HelpButton.Height = Math.Max(1, ClientSize.Height - Padding.Vertical);
            HelpButton.BringToFront();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (HelpButton != null) { CloseCard(); FitTail(); } }

        private void ToggleCard()
        {
            if (Card != null) { CloseCard(); return; }
            Form form = FindForm();
            if (form == null) return;
            Card = new CompareHelpCard(form, HelpButton, this);
            Card.Disposed += delegate { Card = null; };
        }

        private void CloseCard() { if (Card != null) Card.Dispose(); }

        // 회색 글의 x 자리 → 1 = 첫 칸 'OO에만 N', 2 = 둘째 칸, 0 = 그 밖(0개인 쪽은 누를 것이 없음)
        private int PartAt(int x)
        {
            if (Last == null || Last.FailedSide != 0 || !tail.Visible) return 0;
            const TextFormatFlags f = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            string one = L.F("{0}에만 {1}", firstName, Last.OnlyA), two = L.F("{0}에만 {1}", secondName, Last.OnlyB);
            if (x < TextRenderer.MeasureText(one, tail.Font, Size.Empty, f).Width) return Last.OnlyA > 0 ? 1 : 0;
            if (x < TextRenderer.MeasureText(one + " · " + two, tail.Font, Size.Empty, f).Width) return Last.OnlyB > 0 ? 2 : 0;
            return 0;
        }

        // 같은 쪽을 다시 누르면 전체로 돌아간다.
        internal void ShowOnly(int side)
        {
            if (side == 0 || !Active || Last == null) return;
            SetOnly(onlySide == side ? 0 : side);
            ShowSummary();
        }

        private void SetOnly(int side)
        {
            BrowserHost before = FolderCompare.OnlyShown;
            onlySide = side;
            FolderCompare.OnlyShown = side == 1 ? first : side == 2 ? second : null;
            if (before != null && before != FolderCompare.OnlyShown && !before.IsDisposed) before.CompareFilterChanged();
            if (FolderCompare.OnlyShown != null && !FolderCompare.OnlyShown.IsDisposed) FolderCompare.OnlyShown.CompareFilterChanged();
        }

        private void ShowSummary()
        {
            FolderCompare.Result result = Last;
            // 빈 화면 안내(12/16): 차이가 하나도 없으면 무엇을 봤는지 알려 준다.
            helpTip.SetToolTip(tail, result.OnlyA + result.OnlyB == 0 ? "" : L.T("'○번 칸에만 N'을 누르면 그 칸에서 한쪽에만 있는 것만 보여요.\n다시 누르면 전체가 보여요."));
            if (result.OnlyA + result.OnlyB + result.Differ == 0)
            {
                Say(L.F("한쪽에만 {0} · 다름 {1}", 0, 0), L.T("차이가 없어요. 이름·크기·수정 시각이 모두 같아요 · 하위 폴더 안은 안 봐요"));
                return;
            }
            Say(L.F("한쪽에만 {0} · 다름 {1}", (result.OnlyA + result.OnlyB), result.Differ),
                L.F("{0}에만 {1} · {2}에만 {3} · 하위 폴더 안은 안 봐요{4}", firstName, result.OnlyA, secondName, result.OnlyB, (!first.RowsVisible || !second.RowsVisible ? L.T(" · Windows 기본 목록 칸에는 색 표시가 안 보여요") : "")) +
                (onlySide == 0 ? "" : L.F(" · 지금 {0}에는 한쪽에만 있는 것만 보여요(다시 누르면 전체)", onlySide == 1 ? firstName : secondName)));
        }

        // 비교할 수 없으면 이유를 돌려준다(null = 가능). 화면·설정은 건드리지 않는다.
        private static string Refuse(BrowserHost a, BrowserHost b)
        {
            if (a == null || b == null) return L.T("비교할 두 칸에 폴더를 먼저 열어 주세요.");
            if (!SlowPath.IsDriveOrUnc(a.ParsingName) || !SlowPath.IsDriveOrUnc(b.ParsingName)) return L.T("두 칸 모두 실제 폴더를 열어야 비교할 수 있어요.");
            if (Same(a.ParsingName, b.ParsingName)) return L.T("두 칸이 같은 폴더예요. 다른 폴더를 열고 비교하세요.");
            return null;
        }

        // 못 시작하면 이유를 돌려준다(null = 시작함).
        internal string Start(BrowserHost a, string nameA, BrowserHost b, string nameB)
        {
            Clear();
            string why = Refuse(a, b);
            if (why != null) return why;
            first = a; second = b; firstPath = a.ParsingName; secondPath = b.ParsingName; firstName = nameA; secondName = nameB;
            // 색 표시는 칸칸 목록에서만 보여, Windows 보기면 비교하는 동안만 줄 구분 목록으로 보여 준다.
            foreach (BrowserHost h in new[] { a, b })
                if (!BrowserHost.IsSkinnedList(h.CurrentLook) && PreviewPanel.IsLocalPath(h.ParsingName)) h.SetTemporaryLook(FolderLook.Grid);
            firstPane = a.OwnerPane; secondPane = b.OwnerPane;
            a.Navigated += moved; b.Navigated += moved;
            if (firstPane != null) firstPane.Tabs.SelectedIndexChanged += moved;
            if (secondPane != null) secondPane.Tabs.SelectedIndexChanged += moved;
            Active = true;
            Height = Font.Height + 20;
            BackColor = head.BackColor = tail.BackColor = ExplorerTheme.Toolbar;
            head.ForeColor = ExplorerTheme.Text; tail.ForeColor = ExplorerTheme.SubInk(ExplorerTheme.Toolbar);
            tail.Font = ExplorerTheme.UiFont(8.5f, FontStyle.Regular);
            HelpButton.Width = Font.Height + 8;
            HelpButton.Font = ExplorerTheme.UiFont(8.5f, FontStyle.Bold);
            HelpButton.BackColor = ExplorerTheme.Field; HelpButton.ForeColor = ExplorerTheme.Text;
            close.BackColor = ExplorerTheme.Field; close.ForeColor = ExplorerTheme.Text;
            SyncButton.BackColor = ExplorerTheme.Field; SyncButton.ForeColor = ExplorerTheme.Text;
            Say(L.T("두 폴더를 비교하는 중…"), "");
            Visible = true;
            FolderCompare.ListReloaded = Reloaded;
            watch.Start();
            Scan();
            return null;
        }

        internal void Clear()
        {
            CloseCard();
            version++;          // 늦게 오는 결과는 버린다
            queued = false;
            Active = false;
            Last = null;
            watch.Stop(); again.Stop();
            FolderCompare.ListReloaded = null;
            FolderCompare.Marks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            FolderCompare.MarkedA = FolderCompare.MarkedB = null;
            if (onlySide != 0) SetOnly(0);      // 거른 칸은 전체 줄로 되돌림
            Visible = false;
            Repaint();
            var temporary = new List<BrowserHost>();
            foreach (BrowserHost h in new[] { first, second })
            {
                if (h == null) continue;
                h.Navigated -= moved;
                if (h.LookBeforeTemporary.HasValue) temporary.Add(h);
            }
            if (firstPane != null) firstPane.Tabs.SelectedIndexChanged -= moved;
            if (secondPane != null) secondPane.Tabs.SelectedIndexChanged -= moved;
            first = second = null; firstPane = secondPane = null;
            // 이동 알림 도중일 수 있어 원래 보기로는 한 박자 뒤에 돌린다.
            if (temporary.Count > 0 && IsHandleCreated)
                BeginInvoke((MethodInvoker)delegate
                {
                    foreach (BrowserHost h in temporary)
                        if (!h.IsDisposed && !(Active && (h == first || h == second))) h.EndTemporaryLook();
                });
        }

        private static bool Same(string a, string b) { return String.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        private static bool Gone(BrowserHost h, string path, Pane pane)
        {
            if (h.IsDisposed || !Same(h.ParsingName, path) || h.OwnerPane != pane) return true;
            return pane != null && (pane.Current != h || pane.Parent == null);    // 다른 탭으로 갔거나 칸이 화면에서 빠짐
        }

        private bool Moved() { return Gone(first, firstPath, firstPane) || Gone(second, secondPath, secondPane); }

        private void Watch()
        {
            if (!Active) return;
            if (Moved()) { Clear(); return; }
            if (runningVersion == version && !slowShown && unchecked(Environment.TickCount - startedAt) >= SlowPath.LimitMs)
            {
                slowShown = true;
                Say(L.T("드라이브 응답이 늦어요. 답이 오면 바로 표시해요. (그만두려면 '비교 해제')"), "");
            }
        }

        private void Reloaded(string folder)
        {
            if (!Active || folder == null || !(Same(folder, firstPath) || Same(folder, secondPath))) return;
            // 이미 기다리는 중이면 다시 미루지 않는다(계속 바뀌는 폴더에서도 갱신되게).
            if (!again.Enabled) again.Start();
        }

        private void Scan()
        {
            if (!Active) return;
            if (runningVersion == version) { queued = true; return; }
            var keys = new List<string>();
            foreach (string p in new[] { firstPath, secondPath }) keys.Add(SlowGuard.Key(p));
            foreach (string k in keys)
                if (busy.Contains(k)) { queued = true; Say(L.T("앞서 시작한 비교가 아직 안 끝났어요. 끝나면 바로 비교해요."), ""); return; }
            foreach (string k in keys) busy.Add(k);
            int mine = version;
            runningVersion = mine; startedAt = Environment.TickCount; slowShown = false; queued = false;
            string a = firstPath, b = secondPath;
            IntPtr unused = Handle;
            ThreadsStarted++;
            var thread = new System.Threading.Thread(delegate()
            {
                FolderCompare.Result result = FolderCompare.Run(a, b);
                try { BeginInvoke((MethodInvoker)delegate { Finish(mine, keys, result); }); }
                catch (InvalidOperationException) { }     // 창이 닫힘
            });
            thread.IsBackground = true;                    // 안 돌아오는 드라이브가 앱 종료를 막지 않게
            thread.Start();
        }

        private void Finish(int mine, List<string> keys, FolderCompare.Result result)
        {
            foreach (string k in keys) busy.Remove(k);
            if (runningVersion == mine) runningVersion = -1;
            if (mine == version && Active && Moved()) Clear();   // 감시 타이머보다 먼저 끝난 경우: 적용 직전에 다시 확인
            if (mine == version && Active)
            {
                Applied++;
                Last = result;
                FolderCompare.Marks = result.Marks;
                FolderCompare.MarkedA = first; FolderCompare.MarkedB = second;
                if (result.FailedSide != 0)
                {
                    if (onlySide != 0) SetOnly(0);
                    Say(L.F("비교 못 함: {0} 폴더를 {1}.", (result.FailedSide == 1 ? firstName : secondName), result.Why), "");
                }
                else
                {
                    // 새 결과로 거른 줄을 다시 고름 · 그 칸에 한쪽만 항목이 없어졌으면 전체로(요약 줄에서 다시 누를 곳이 없으므로)
                    if (onlySide != 0) SetOnly((onlySide == 1 ? result.OnlyA : result.OnlyB) > 0 ? onlySide : 0);
                    ShowSummary();
                }
                Repaint();
            }
            if (queued && Active) Scan();
        }

        private void Repaint()
        {
            if (first != null && !first.IsDisposed) first.Invalidate(true);
            if (second != null && !second.IsDisposed) second.Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { CloseCard(); helpTip.Dispose(); watch.Dispose(); again.Dispose(); FolderCompare.ListReloaded = null; }
            base.Dispose(disposing);
        }
    }

#if KANKAN_TESTS
    // 두 폴더 비교 점검(평소엔 안 씀): KANKAN_TEST_COMPARE="%TEMP%\빈폴더" → 그 안에 임시 폴더를 만들어 시험하고
    // 결과를 compare_test.txt, 화면 밖 창 그림을 compare.png 로 남긴다. 진짜 입력·초점은 안 씀.
    internal sealed partial class FileRows
    {
        internal int TestShownRows { get { FlushFill(); return list.Items.Count; } }
        internal string TestEmptyText { get { return list.EmptyText; } }
        internal void TestSetFilter(string text) { filter.Text = text; RenderRows(); }
    }

    internal static class CompareSelfTest
    {
        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        private static void Shot(Form form, string file)
        {
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(form.Handle, dc, 2); g.ReleaseHdc(dc); }
                bmp.Save(file);
            }
        }

        private static void Pump(int ms)
        {
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        }

        // 본창(화면 밖) 점검. 설정을 쓰므로 시험용 exe를 점검 폴더 안에 둔 때만 돈다.
        private static void MainFormChecks(string work, string a, string b, Action<string, bool, string> check)
        {
            if (!AppDomain.CurrentDomain.BaseDirectory.StartsWith(Path.GetFullPath(work), StringComparison.OrdinalIgnoreCase))
            { check("본창 점검(시험 exe를 점검 폴더 안에 두어야 함)", false, AppDomain.CurrentDomain.BaseDirectory); return; }
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), new[] { "layout=2", "rememberFolderViews=1", "welcome=0", "preview=0", "dashboard=0",
                "browserFolderCatch=0", "pane0=0\t" + a, "pane1=0\t" + a }, Encoding.UTF8);
            using (var form = new MainForm())
            {
                form.TestQuiet = true; form.ShowInTaskbar = false; form.WindowState = FormWindowState.Normal;
                form.StartPosition = FormStartPosition.Manual; form.Bounds = new Rectangle(-32000, -32000, 1280, 640);
                form.Show(); Pump(2500);
                Pane p = form.TestPane(0), q = form.TestPane(1);
                CompareBar bar = form.TestCompareBar;
                form.SetActive(p, false);
                p.ChangeLook(FolderLook.Windows); q.ChangeLook(FolderLook.Windows); Pump(1500);
                check("본창 준비: 두 칸 Windows 기본 보기", form.PaneCount == 2 && p.Look == FolderLook.Windows && q.Look == FolderLook.Windows, "칸=" + form.PaneCount + " " + p.Look + "/" + q.Look);

                string saved = form.TestSavedState();
                form.ToggleCompare(); Pump(500);
                check("거절(같은 폴더) → 보기·설정 그대로", !bar.Active && p.Look == FolderLook.Windows && q.Look == FolderLook.Windows && form.TestSavedState() == saved, form.TestStatus);
                q.Current.Go(Places.ThisPC); Pump(1500);
                saved = form.TestSavedState();
                form.ToggleCompare(); Pump(500);
                check("거절(가상 폴더) → 보기·설정 그대로", !bar.Active && p.Look == FolderLook.Windows && form.TestSavedState() == saved, form.TestStatus);

                q.Current.Go(b); Pump(1500);
                q.ChangeLook(FolderLook.Windows); Pump(1500);
                saved = form.TestSavedState();
                form.ToggleCompare(); Pump(2000);
                // 줄 구분 목록은 스크롤 위치(tabView)도 같이 담으므로 그 줄만 빼고, 보기·설정 값을 비교한다.
                Func<string, string> settings = s => String.Join("\n", s.Split('\n').Where(l => !l.StartsWith("tabView")).ToArray());
                check("비교 중엔 임시 줄 구분 목록 · 저장하는 보기·설정은 그대로", bar.Last != null && p.Look == FolderLook.Grid && q.Look == FolderLook.Grid && settings(form.TestSavedState()) == settings(saved), bar.Message);
                form.ToggleCompare(); Pump(2000);
                check("해제하면 원래 보기로 · 저장하는 보기·설정 그대로", !bar.Active && p.Look == FolderLook.Windows && q.Look == FolderLook.Windows && settings(form.TestSavedState()) == settings(saved), p.Look + "/" + q.Look);

                form.ToggleCompare(); Pump(1500);
                p.NewTab(b, true);
                check("탭 전환 → 그 자리에서 바로 해제", !bar.Active && FolderCompare.Marks.Count == 0, "");
                Pump(500); p.Tabs.SelectedIndex = 0; Pump(1500);

                // 캡처: 밝은 스킨(0) · 어두운 스킨(3)
                foreach (int preset in new[] { 0, 3 })
                {
                    form.TestSkinScript("1:" + preset); Pump(1500);
                    form.ToggleCompare(); Pump(2500);
                    check((preset == 0 ? "밝은" : "어두운") + " 스킨 비교 화면", bar.Last != null && ExplorerTheme.IsDark == (preset == 3), bar.Message);
                    Shot(form, Path.Combine(work, preset == 0 ? "light.png" : "dark.png"));
                    form.ToggleCompare(); Pump(1500);
                }
                form.Close();
            }
        }

        internal static void Run(string work)
        {
            var log = new StringBuilder();
            int fails = 0;
            Directory.CreateDirectory(work);
            string outFile = Path.Combine(work, "compare_test.txt");
            Action<string, bool, string> check = delegate(string title, bool ok, string detail)
            {
                if (!ok) fails++;
                log.AppendLine((ok ? "[통과] " : "[실패] ") + title + (detail.Length > 0 ? " · " + detail : ""));
                File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
            };
            string root = Path.Combine(work, "kankan_compare_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Func<string, string> dir = delegate(string name) { string d = Path.Combine(root, name); Directory.CreateDirectory(d); return d; };
            DateTime when = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            Action<string, string, string, DateTime> make = delegate(string d, string name, string body, DateTime t)
            {
                string f = Path.Combine(d, name); File.WriteAllText(f, body); File.SetLastWriteTimeUtc(f, t);
            };

            string a = dir("a"), b = dir("b");
            make(a, "같음.txt", "same", when); make(b, "같음.txt", "same", when);
            make(a, "USB오차1초.txt", "same", when); make(b, "USB오차1초.txt", "same", when.AddSeconds(1));
            make(a, "Case.TXT", "x", when); make(b, "case.txt", "x", when);
            make(a, "왼쪽만.txt", "L", when);
            make(b, "오른쪽만.txt", "R", when);
            make(a, "크기다름.txt", "123", when); make(b, "크기다름.txt", "123456", when);
            make(a, "시각다름.txt", "tt", when); make(b, "시각다름.txt", "tt", when.AddHours(1));
            dir("a\\공통폴더"); dir("b\\공통폴더"); make(Path.Combine(a, "공통폴더"), "속.txt", "1", when);   // 하위는 안 봄
            dir("a\\폴더파일"); make(b, "폴더파일", "f", when);
            make(a, "숨김.txt", "h", when); File.SetAttributes(Path.Combine(a, "숨김.txt"), FileAttributes.Hidden);

            FolderCompare.Result r = FolderCompare.Run(a, b);
            Func<string, string, int> mark = delegate(string d, string n) { int m; return r.Marks.TryGetValue(Path.Combine(d, n), out m) ? m : 0; };
            check("같음 · USB 1초 오차 · 대소문자만 다름 · 같은 이름 폴더는 표시 없음",
                mark(a, "같음.txt") == 0 && mark(a, "USB오차1초.txt") == 0 && mark(a, "Case.TXT") == 0 && mark(a, "공통폴더") == 0, "");
            check("한쪽에만", mark(a, "왼쪽만.txt") == 1 && mark(b, "오른쪽만.txt") == 1 && r.OnlyA == 1 && r.OnlyB == 1, "A만=" + r.OnlyA + " B만=" + r.OnlyB);
            check("크기 다름 · 시각 다름 · 폴더↔파일 (양쪽 다 표시)",
                new[] { "크기다름.txt", "시각다름.txt", "폴더파일" }.All(n => mark(a, n) == 2 && mark(b, n) == 2) && r.Differ == 3, "다름=" + r.Differ);
            check("숨김 파일은 목록처럼 제외", mark(a, "숨김.txt") == 0, "");

            string e1 = dir("empty1"), e2 = dir("empty2");
            r = FolderCompare.Run(e1, e2);
            check("빈 폴더 ↔ 빈 폴더", r.FailedSide == 0 && r.Marks.Count == 0, "");
            r = FolderCompare.Run(e1, b);
            check("빈 폴더 ↔ 파일 있는 폴더", r.FailedSide == 0 && r.OnlyB == Directory.GetFileSystemEntries(b).Length, "B만=" + r.OnlyB);

            string denied = dir("denied");
            var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.ListDirectory, AccessControlType.Deny);
            DirectorySecurity sec = Directory.GetAccessControl(denied); sec.AddAccessRule(rule); Directory.SetAccessControl(denied, sec);
            try
            {
                r = FolderCompare.Run(a, denied);
                check("접근 거부 폴더 → 어느 쪽인지·이유, 표시 없음", r.FailedSide == 2 && r.Why == "읽을 수 없어요(접근 권한이 없어요)" && r.Marks.Count == 0, "쪽=" + r.FailedSide + " " + r.Why);
            }
            finally { sec.RemoveAccessRule(rule); Directory.SetAccessControl(denied, sec); }
            r = FolderCompare.Run(Path.Combine(root, "없는폴더"), b);
            check("없는 폴더 → 실패로 알림", r.FailedSide == 1, r.Why);

            string big1 = dir("big1"), big2 = dir("big2");
            for (int i = 0; i < 10000; i++)
            {
                string n = "f" + i.ToString("00000") + ".txt";
                if (i % 100 != 1) make(big1, n, "x", when);
                if (i % 100 != 2) make(big2, n, i % 100 == 3 ? "xx" : "x", when);
            }
            var sw = Stopwatch.StartNew();
            r = FolderCompare.Run(big1, big2);
            long took = sw.ElapsedMilliseconds;
            check("1만 개 비교 2초 안", took < 2000 && r.OnlyA == 100 && r.OnlyB == 100 && r.Differ == 100, took + "ms · A만=" + r.OnlyA + " B만=" + r.OnlyB + " 다름=" + r.Differ);

            // 긴 경로(260자 넘는 항목) · 깨진 연결 지점 · 열거 뒤 값 읽기 실패 → 예외가 밖으로 안 나감
            string longRoot = dir("long"), shortSub = Path.Combine(longRoot, "s");
            Directory.CreateDirectory(shortSub); make(shortSub, new string('f', 100) + ".txt", "x", when);
            string longSub = Path.Combine(longRoot, new string('d', Math.Max(1, 240 - longRoot.Length)));
            Directory.Move(shortSub, longSub);
            string threw = "";
            try { r = FolderCompare.Run(longSub, e1); } catch (Exception ex) { threw = ex.GetType().Name; }
            check("긴 경로 항목 → 예외 없이 처리", threw == "", "실패쪽=" + r.FailedSide + " A만=" + r.OnlyA + " 이유=" + r.Why + " 폴더길이=" + longSub.Length + " " + threw);
            Directory.Move(longSub, shortSub);

            string links = dir("links"), target = dir("linktarget"), link = Path.Combine(links, "깨진연결");
            var mk = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"") { CreateNoWindow = true, UseShellExecute = false });
            mk.WaitForExit(); Directory.Delete(target);
            threw = "";
            try { r = FolderCompare.Run(links, e1); } catch (Exception ex) { threw = ex.GetType().Name; }
            check("깨진 연결이 든 폴더 → 이름만 비교", mk.ExitCode == 0 && threw == "" && r.FailedSide == 0 && r.OnlyA == 1, "실패쪽=" + r.FailedSide + " A만=" + r.OnlyA + " " + threw);
            try { r = FolderCompare.Run(link, e1); } catch (Exception ex) { threw = ex.GetType().Name; }
            check("깨진 연결 자체를 비교 → 실패로 알림", threw == "" && r.FailedSide == 1, r.Why + " " + threw);
            Directory.Delete(link);
            foreach (Exception boom in new Exception[] { new PathTooLongException(), new FileNotFoundException(), new ArgumentException() })
            {
                Exception thrown = boom;
                SlowTest.Hook = delegate(string stage, string path) { if (stage == "compare-item" && path == b) throw thrown; };
                threw = "";
                try { r = FolderCompare.Run(a, b); } catch (Exception ex) { threw = ex.GetType().Name; }
                SlowTest.Hook = null;
                check("항목 값 읽기 실패(" + boom.GetType().Name + ") → 그 폴더 실패로", threw == "" && r.FailedSide == 2 && r.Marks.Count == 0, r.Why + " " + threw);
            }

            // ── 화면(화면 밖, 초점 안 뺏음)
            long maxGap = 0, last = 0;
            var clock = Stopwatch.StartNew();
            using (Form form = new PreviewPanel.QuietForm())
            using (var watch = new Timer { Interval = 15 })
            using (var bar = new CompareBar())
            {
                form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-32000, -32000);
                form.ClientSize = new Size(1500, 460); form.Font = ExplorerTheme.UiFont(9.5f, FontStyle.Regular);
                var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
                for (int c = 0; c < 3; c++) split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
                split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                form.Controls.Add(split); form.Controls.Add(bar);
                watch.Tick += delegate { long now = clock.ElapsedMilliseconds; if (last > 0 && now - last > maxGap) maxGap = now - last; last = now; };
                Func<Func<bool>, int, long> until = delegate(Func<bool> cond, int ms)
                {
                    var t = Stopwatch.StartNew();
                    while (!cond() && t.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
                    return cond() ? t.ElapsedMilliseconds : -1;
                };
                Action<int> pump = delegate(int ms) { until(() => false, ms); };
                Action resetGap = delegate { Application.DoEvents(); maxGap = 0; last = 0; };
                Func<string, int, BrowserHost> host = delegate(string path, int col)
                {
                    var h = new BrowserHost(path) { Dock = DockStyle.Fill };
                    h.SetFolderLook(FolderLook.Grid);
                    split.Controls.Add(h, col, 0);
                    IntPtr unused = h.Handle;
                    return h;
                };
                form.Show(); watch.Start();
                BrowserHost left = host(a, 0), right = host(b, 1), third = host(a, 2);
                until(() => left.RowsVisible && right.RowsVisible, 8000); pump(1500);

                string why = bar.Start(left, "1번 칸", right, "2번 칸");
                took = until(() => bar.Last != null, 8000); pump(600);
                check("요약 줄 표시", why == null && took >= 0 && bar.Visible && bar.Message.StartsWith("한쪽에만 2 · 다름 3"), bar.Message);

                Shot(form, Path.Combine(work, "compare.png"));
                string onlyLeft = Path.Combine(a, "왼쪽만.txt");
                check("제3의 칸(같은 폴더)에는 표시 없음", third.RowsVisible && FolderCompare.MarkOf(left, onlyLeft) == 1 && FolderCompare.MarkOf(third, onlyLeft) == 0,
                    "비교 칸=" + FolderCompare.MarkOf(left, onlyLeft) + " 제3 칸=" + FolderCompare.MarkOf(third, onlyLeft));

                // ── 12/16 요약 줄 'OO에만 N'을 누르면 그 칸은 그 줄만 → 다시 누르면 전체
                var tailLabel = (Label)typeof(CompareBar).GetField("tail", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(bar);
                var onMouseClick = typeof(Control).GetMethod("OnMouseClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Action<int> clickTail = delegate(int x) { onMouseClick.Invoke(tailLabel, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, 5, 0) }); pump(300); };
                int allLeft = left.TestRows.TestShownRows, allRight = right.TestRows.TestShownRows;
                clickTail(4);
                check("'1번 칸에만 1'을 누르면 그 줄만 남음", bar.OnlySide == 1 && left.TestRows.TestShownRows == 1 && right.TestRows.TestShownRows == allRight && bar.Message.Contains("지금 1번 칸에는"),
                    "줄 " + allLeft + " → " + left.TestRows.TestShownRows + " · " + bar.Message);
                Shot(form, Path.Combine(work, "compare_only.png"));
                clickTail(4);
                check("다시 누르면 전체로 돌아옴", bar.OnlySide == 0 && left.TestRows.TestShownRows == allLeft && !bar.Message.Contains("지금 1번 칸에는"), "줄 " + left.TestRows.TestShownRows);
                int x2 = TextRenderer.MeasureText(L.F("{0}에만 {1}", "1번 칸", 1) + " · ", tailLabel.Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + 4;
                clickTail(x2);
                check("'2번 칸에만 1'을 누르면 2번 칸만 거름", bar.OnlySide == 2 && right.TestRows.TestShownRows == 1 && left.TestRows.TestShownRows == allLeft, "줄 " + right.TestRows.TestShownRows);
                clickTail(tailLabel.Width - 3);
                check("설명 글 부분을 누르면 그대로", bar.OnlySide == 2, "");

                make(b, "왼쪽만.txt", "L", when);     // 오른쪽에 같은 파일이 생기면 저절로 다시 비교
                took = until(() => bar.Last != null && bar.Last.OnlyA == 0, 8000);
                check("파일이 바뀌면 자동으로 다시 비교", took >= 0, took + "ms · " + bar.Message);

                bar.Clear();
                check("비교 해제 → 표시·요약 사라짐", !bar.Visible && FolderCompare.Marks.Count == 0, "");
                check("비교 해제 → 거른 칸도 전체 줄로", FolderCompare.OnlyShown == null && bar.OnlySide == 0 && right.TestRows.TestShownRows == allRight + 1, "줄 " + right.TestRows.TestShownRows);

                why = bar.Start(left, "1번 칸", left, "2번 칸");
                check("같은 폴더면 시작 안 함", why != null && !bar.Active, why ?? "");

                bar.Start(left, "1번 칸", right, "2번 칸"); until(() => bar.Last != null, 8000);
                right.Go(e1);
                check("다른 폴더로 가면 그 자리에서 바로 해제", !bar.Active && FolderCompare.Marks.Count == 0, "");

                right.Go(b); pump(1000);
                var hold = new System.Threading.ManualResetEvent(false);
                SlowTest.Hook = delegate(string stage, string path) { if (stage == "compare" && path == a) hold.WaitOne(); };
                int applied = bar.Applied;
                bar.Start(left, "1번 칸", right, "2번 칸"); pump(100);
                right.Go(e1);
                bool atOnce = !bar.Active;
                hold.Set(); pump(800);
                check("비교 끝나기 직전 이동 → 옛 결과 안 칠함", atOnce && bar.Applied == applied && FolderCompare.Marks.Count == 0 && !bar.Visible, "바로 해제=" + atOnce);

                right.Go(b); pump(1000); hold.Reset(); applied = bar.Applied;
                bar.Start(left, "1번 칸", right, "2번 칸"); pump(100);
                bar.TestStopWatch(); right.ParsingName = e1;     // 알림도 감시도 못 본 이동
                hold.Set(); pump(800);
                check("알림 없이 바뀌어도 적용 직전 확인에서 해제", !bar.Active && bar.Applied == applied && FolderCompare.Marks.Count == 0, "");
                SlowTest.Hook = null; right.ParsingName = b;

                // ── 시스템 드라이브가 예외 없이 멈춰도(연결 지점 흉내) 해제·재시도로 작업이 안 쌓임
                hold.Reset(); pump(300);
                SlowTest.Hook = delegate(string stage, string path) { if (stage == "compare" && path == a) hold.WaitOne(); };
                int before = CompareBar.ThreadsStarted;
                for (int i = 0; i < 20; i++) { bar.Clear(); bar.Start(left, "1번 칸", right, "2번 칸"); pump(10); }
                check("시스템 드라이브 멈춤 + 20번 재시도 → 스레드 1개", CompareBar.ThreadsStarted - before == 1, "시작한 스레드=" + (CompareBar.ThreadsStarted - before));
                SlowTest.Hook = null; hold.Set();
                took = until(() => bar.Last != null, 8000);
                check("풀리면 기다리던 비교가 표시", took >= 0 && bar.Last.FailedSide == 0, bar.Message);
                bar.Clear();

                left.Go(big1); right.Go(big2);
                until(() => String.Equals(right.ParsingName, big2, StringComparison.OrdinalIgnoreCase), 8000); pump(6000);
                resetGap(); sw = Stopwatch.StartNew();
                bar.Start(left, "1번 칸", right, "2번 칸");
                took = until(() => bar.Last != null, 8000);
                left.Refresh(); right.Refresh(); Application.DoEvents();
                long total = sw.ElapsedMilliseconds; pump(200);
                check("1만 개 화면 표시까지 2초 안", took >= 0 && total < 2000 && bar.Last.Differ == 100, "결과 " + took + "ms · 그리기까지 " + total + "ms · UI최대멈춤=" + maxGap + "ms");
                bar.Clear();

                // ── 12/16 빈 화면 안내(1차 · 글만)
                var listGate = new System.Threading.ManualResetEvent(false);
                SlowTest.Hook = delegate(string stage, string path) { if (stage == "list" && String.Equals(path.TrimEnd('\\'), e2, StringComparison.OrdinalIgnoreCase)) listGate.WaitOne(); };
                third.Go(e2); pump(400);
                third.TestRows.TestSetFilter("");     // 읽는 도중 다시 그려도
                check("폴더를 다 읽기 전엔 '비어 있어요'를 안 띄움", third.TestRows.TestEmptyText == null, third.TestRows.TestEmptyText ?? "");
                SlowTest.Hook = null; listGate.Set();
                until(() => third.TestRows.TestEmptyText != null, 5000);
                check("다 읽으면 빈 폴더 안내", (third.TestRows.TestEmptyText ?? "").Contains("비어 있어요"), third.TestRows.TestEmptyText ?? "없음");
                third.Go(e1);
                until(() => third.TestRows != null && third.TestRows.TestEmptyText != null, 5000);
                check("빈 폴더 → 가운데 안내 글", third.TestRows != null && (third.TestRows.TestEmptyText ?? "").Contains("비어 있어요"), third.TestRows == null ? "목록 없음" : third.TestRows.TestEmptyText ?? "없음");
                Shot(form, Path.Combine(work, "empty_hint.png"));
                third.Go(a);
                until(() => third.TestRows.TestShownRows > 0, 5000);
                check("항목이 있으면 안내 글 없음", third.TestRows.TestEmptyText == null, third.TestRows.TestEmptyText ?? "");
                third.TestRows.TestSetFilter("zz없는이름zz");
                check("이름 찾기 결과 없음 → 안내 글", (third.TestRows.TestEmptyText ?? "").Contains("찾는 글자"), third.TestRows.TestEmptyText ?? "없음");
                third.TestRows.TestSetFilter("");
                check("찾기 글을 지우면 안내 글 사라짐", third.TestRows.TestEmptyText == null && third.TestRows.TestShownRows > 0, "");
                left.Go(e1); right.Go(e2);
                until(() => String.Equals(right.ParsingName, e2, StringComparison.OrdinalIgnoreCase), 8000); pump(1000);
                bar.Start(left, "1번 칸", right, "2번 칸");
                took = until(() => bar.Last != null, 8000);
                check("차이 없는 두 폴더 → '차이가 없어요' 안내", took >= 0 && bar.Message.Contains("차이가 없어요"), bar.Message);
                bar.Clear();

                // ── 느린(외장 흉내) 드라이브: 3초 안내 · 스레드 안 쌓임 · 해제 뒤 늦은 결과 버림
                left.Go(a); right.Go(e1);
                until(() => String.Equals(right.ParsingName, e1, StringComparison.OrdinalIgnoreCase), 8000); pump(1500);
                SlowGuard.fakeExternal.Add(e1);
                var gate = new System.Threading.ManualResetEvent(false);
                SlowTest.Hook = delegate(string stage, string path) { if (stage == "compare" && path == e1) gate.WaitOne(); };
                int started = CompareBar.ThreadsStarted;
                resetGap();
                bar.Start(left, "1번 칸", right, "2번 칸");
                took = until(() => bar.Message.Contains("응답이 늦어요"), 8000);
                check("느린 드라이브 → 3초 안내 · 화면 안 멈춤", took >= 2700 && took < 4500 && maxGap < 200, "안내 " + took + "ms · UI최대멈춤=" + maxGap + "ms");
                for (int i = 0; i < 20; i++) { bar.Clear(); bar.Start(left, "1번 칸", right, "2번 칸"); pump(10); }
                check("해제·다시 20번 해도 같은 드라이브에 스레드 안 쌓임", CompareBar.ThreadsStarted - started == 1, "시작한 스레드=" + (CompareBar.ThreadsStarted - started));
                bar.Clear(); SlowTest.Hook = null; gate.Set(); pump(800);
                check("해제 뒤 늦게 온 결과는 버림", !bar.Visible && FolderCompare.Marks.Count == 0 && bar.Last == null, "");

                gate.Reset();
                SlowTest.Hook = delegate(string stage, string path) { if (stage == "compare" && path == e1) gate.WaitOne(); };
                bar.Start(left, "1번 칸", right, "2번 칸"); pump(200);
                bar.Clear(); bar.Start(left, "1번 칸", right, "2번 칸"); pump(200);
                SlowTest.Hook = null; gate.Set();
                took = until(() => bar.Last != null, 8000);
                check("드라이브가 답하면 기다리던 비교가 자동 표시", took >= 0 && bar.Last.FailedSide == 0, bar.Message);
                bar.Clear();
                watch.Stop();
            }
            File.Delete(Path.Combine(b, "왼쪽만.txt"));     // 본창 캡처엔 두 칸 모두 '한쪽만'이 보이게
            MainFormChecks(work, a, b, check);
            log.AppendLine(fails == 0 ? "모두 통과" : "실패 " + fails + "건");
            File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
            try { Directory.Delete(root, true); } catch (Exception ex) { File.AppendAllText(outFile, "임시 폴더 정리 못 함: " + ex.Message, Encoding.UTF8); }
        }
    }
#endif
}
