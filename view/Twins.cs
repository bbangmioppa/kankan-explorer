// v1.33.0 똑같은 파일 찾기: 이 폴더와 안쪽 폴더에서, 이름이 달라도 내용이 한 글자까지 같은 파일을 묶어서 보여 준다.
//  - 크기가 같은 것끼리만 → 앞뒤 조각 → 전체 내용(SHA-256) 차례로 견준다. 읽기만 하고, 뒤 스레드에서 한다.
//  - 처음에는 아무것도 고르지 않는다. 고른 것만 휴지통으로 보내고, 묶음마다 하나는 꼭 남긴다.
//  - 보내기 직전에 남길 파일과 한 번 더 처음부터 끝까지 견줘서, 그새 바뀐 파일은 건드리지 않는다.
//  - 휴지통이 없는 곳(공유 폴더·USB)에서는 찾기만 한다. 이 PC에 없는 클라우드 파일은 내려받아지므로 읽지 않는다.
//  끄기: data\kankanview.txt 에 twins=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    static class Twins
    {
        public const int Limit = 100000, MaxRows = 3000; const string Title = "똑같은 파일 찾기";
        public static bool Enabled { get { return Prefs.On("twins"); } }
        static Dlg cur;

        public static void Install()
        {
            if (!Enabled) return; Func<string, string> say = t => (string)View.Call(Live.Kind("L"), "T", t); string group = say("정리 도구"), after = say("빈 폴더 청소…"), mine = Title + "…";
            Live.RowsCame += r => Live.FirstOpen(r.List.ContextMenuStrip, "똑같은 파일 메뉴", () =>
            {
                var menu = r.List.ContextMenuStrip; if (menu == null) return; var tidy = menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == group); if (tidy == null || tidy.DropDownItems.Cast<ToolStripItem>().Any(i => i.Text == mine)) return;
                var at = tidy.DropDownItems.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == after); var add = new ToolStripMenuItem(mine) { ToolTipText = Tip };
                add.Click += (s, e) => Open(View.Get(r.Box, "currentFolder") as string); tidy.DropDownItems.Insert(at == null ? tidy.DropDownItems.Count : tidy.DropDownItems.IndexOf(at) + 1, add);
                tidy.DropDownOpening += (s, e) => add.Enabled = Real(View.Get(r.Box, "currentFolder") as string);
            });
        }
        public const string Tip = "이 폴더와 안쪽 폴더에서, 이름이 달라도 내용이 완전히 같은 파일을 묶어서 보여 줘요. 직접 고른 것만 휴지통으로 보내요.";
        public static bool Real(string folder) { return folder != null && !folder.StartsWith("::"); }

        public static void Open(string folder)
        {
            if (!Real(folder)) return;
            View.Try(Title, () => { if (cur != null && !cur.IsDisposed) { if (!cur.Quit()) { cur.Activate(); return; } } cur = new Dlg(folder); cur.Show(View.Main); });
        }

        const string Busy = "열려 있어요"; static bool quiet; static string lastBox = "";
        static DialogResult Box(IWin32Window o, string text, MessageBoxButtons b, MessageBoxIcon i) { if (quiet) { lastBox = text; return b == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK; } return MessageBox.Show(o, text, Title, b, i, b == MessageBoxButtons.YesNo ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1); }

        // ───────────── 견주기 ─────────────
        internal sealed class One { public string Path, Name, Place; public long Size, Ticks; public DateTime When; public bool Check, Gone, Sent, Locked; public string Why; public One Keep; public bool Still { get { try { var f = new FileInfo(Path); return f.Exists && f.Length == Size && f.LastWriteTimeUtc.Ticks == Ticks; } catch (Exception) { return false; } } } }
        sealed class Result { public List<List<One>> Groups = new List<List<One>>(); public int Files, Empty, Away, Unread, Denied, Links; public bool Cut, Stopped; }
        internal const FileAttributes Cloud = (FileAttributes)0x00440000 | FileAttributes.Offline;      // 읽으면 내려받아지는 파일

        [ThreadStatic] static byte[] one, two, small; static byte[] Buf(ref byte[] b, int n) { return b ?? (b = new byte[n]); }
        static FileStream Read(string path) { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan); }
        internal static bool Usual(Exception e) { return e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException || e is NotSupportedException || e is ArgumentException; }
        static int Fill(Stream s, byte[] b) { int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k; return n; }

        // 전체(edge=false) 또는 앞뒤 64KB(edge=true)의 지문. 읽는 동안 크기·시각이 바뀌면 null
        internal static string Print(One f, bool edge, Func<bool> stop, Action<long> step)
        {
            using (var sha = SHA256.Create())
            using (var s = Read(f.Path))
            {
                if (s.Length != f.Size) return null; var b = edge ? Buf(ref small, 1 << 16) : Buf(ref one, 1 << 20); int n;
                if (edge) { n = Fill(s, b); sha.TransformBlock(b, 0, n, null, 0); s.Seek(-b.Length, SeekOrigin.End); n = Fill(s, b); sha.TransformBlock(b, 0, n, null, 0); }
                else while ((n = Fill(s, b)) > 0) { if (stop()) return null; sha.TransformBlock(b, 0, n, null, 0); step(n); }
                sha.TransformFinalBlock(b, 0, 0); var now = new FileInfo(f.Path); if (now.Length != f.Size || now.LastWriteTimeUtc.Ticks != f.Ticks) return null; return Convert.ToBase64String(sha.Hash);
            }
        }
        // 두 파일을 처음부터 끝까지 그대로 견준다(보내기 직전)
        static bool Same(string a, string b, Func<bool> stop)
        {
            using (var x = Read(a)) using (var y = Read(b))
            {
                if (x.Length != y.Length) return false; var p = Buf(ref one, 1 << 20); var q = Buf(ref two, 1 << 20);
                while (true) { if (stop()) return false; int n = Fill(x, p), m = Fill(y, q); if (n != m) return false; if (n == 0) return true; for (int i = 0; i < n; i++) if (p[i] != q[i]) return false; }
            }
        }
        static Result Find(string root, Func<bool> stop, Action<string> say)
        {
            var res = new Result(); var got = Walker.Files(root, Limit, stop, n => { if (n % 200 == 0) say("파일을 찾는 중 · " + n.ToString("N0") + "개"); }); res.Cut = got.Cut; res.Denied = got.Denied - got.Links; res.Links = got.Links; res.Stopped = got.Stopped; if (got.Stopped) return res;
            string head = root.TrimEnd('\\') + "\\"; var all = new List<One>();
            foreach (var x in got.Files)
            {
                try
                {
                    var f = x as FileInfo; if (f == null || f.Name.StartsWith("~$")) continue; res.Files++; if ((f.Attributes & Cloud) != 0) { res.Away++; continue; } if (f.Length == 0) { res.Empty++; continue; }
                    string dir = f.DirectoryName; all.Add(new One { Path = f.FullName, Name = f.Name, Size = f.Length, Ticks = f.LastWriteTimeUtc.Ticks, When = f.LastWriteTime, Place = (dir + "\\").Length <= head.Length ? "이 폴더" : dir.Substring(head.Length) });
                }
                catch (Exception e) { if (!Usual(e)) throw; res.Unread++; }
            }
            var pairs = all.GroupBy(f => f.Size).Where(g => g.Count() > 1).Select(g => g.ToList()).ToList(); long total = pairs.Sum(g => g[0].Size * g.Count), done = 0; var last = DateTime.MinValue;
            Action<long> step = n => { done += n; if ((DateTime.UtcNow - last).TotalMilliseconds < 150) return; last = DateTime.UtcNow; say("내용을 견주는 중 · " + Math.Min(99, done * 100 / Math.Max(1, total)) + "%  (" + Big(total) + ")"); };
            Func<One, bool, string> print = (f, edge) => { try { var p = Print(f, edge, stop, step); if (p == null && !stop()) res.Unread++; return p; } catch (Exception e) { if (!Usual(e)) throw; res.Unread++; return null; } };
            foreach (var g in pairs.OrderBy(g => g[0].Size))
            {
                var left = new List<List<One>> { g };
                if (g[0].Size > 1 << 18) { left = g.Select(f => new { f, p = print(f, true) }).Where(x => x.p != null).GroupBy(x => x.p).Where(x => x.Count() > 1).Select(x => x.Select(y => y.f).ToList()).ToList(); step(g[0].Size * (g.Count - left.Sum(x => x.Count))); }
                foreach (var part in left) foreach (var same in part.Select(f => new { f, p = print(f, false) }).Where(x => x.p != null).GroupBy(x => x.p).Where(x => x.Count() > 1)) res.Groups.Add(same.Select(x => x.f).OrderBy(Odd).ThenBy(x => x.Ticks).ThenBy(x => x.Path.Length).ToList());
                if (stop()) { res.Stopped = true; break; }
            }
            res.Groups = res.Groups.OrderByDescending(g => g[0].Size * (g.Count - 1)).ToList(); return res;
        }
        static readonly Regex Copyish = new Regex(@"\(\d+\)$|복사본|사본|\bcopy\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static int Odd(One f) { return Copyish.IsMatch(Path.GetFileNameWithoutExtension(f.Name).Trim()) ? 1 : 0; }      // 묶음의 첫 줄 = 원래 이름 같은 것
        internal static string Big(long n) { return n >= 1L << 30 ? (n / (double)(1L << 30)).ToString("0.0") + "GB" : n >= 1 << 20 ? (n / (double)(1 << 20)).ToString("0.0") + "MB" : Math.Max(1, n >> 10).ToString("N0") + "KB"; }
        internal static bool Protected(string path) { try { var k = Live.Kind("ProtectedFolders"); return k != null && (bool)View.Call(k, "IsBlocked", path); } catch (Exception e) { View.Log(Title + " 보호 확인: " + e.Message); return true; } }

        // ───────────── 창 ─────────────
        sealed class Dlg : Form
        {
            readonly string root; readonly bool noBin; readonly Control from = Here();      /* 창을 연 칸: 두 번 누르면 그 옆 칸에 보여 준다 */ readonly DataGridView grid = new DataGridView(); readonly Button go = new TitleName.AccentButton(), stop = new Button(), pick = new Button(), close = new Button(); readonly Label info = new Label(), head = new Label();
            volatile bool cancel; bool busy, sending, moving, building; Result res; string warn = "";
            public Dlg(string folder)
            {
                root = folder; noBin = (bool)View.Call(Live.Kind("FileOps"), "NoRecycleBin", folder); float k = Theme.Dpi; Func<int, int> px = n => (int)(n * k);
                Text = Title + " · " + Hubs.NameOf(folder); StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(px(820), px(500)); MinimumSize = new Size(px(620), px(320)); ShowInTaskbar = false; MinimizeBox = false; Font = Theme.Ui(9f, FontStyle.Regular); BackColor = Theme.Toolbar; ForeColor = Theme.Text;
                head.Dock = DockStyle.Top; head.Height = px(48); head.Padding = new Padding(px(10), px(7), px(10), 0); head.Text = "내용이 완전히 같은 파일끼리 묶었어요. 두 번 누르면 옆 칸에서 그 파일을 보여 줘요.\n" + (noBin ? "이곳은 휴지통이 없어서 찾기만 해요. 지울 수는 없어요." : "체크한 것만 휴지통으로 보내고, 묶음마다 하나는 꼭 남겨요.");
                var foot = new Panel { Dock = DockStyle.Bottom, Height = px(48), Padding = new Padding(px(10), px(8), px(10), px(8)) }; Func<Panel> gap = () => new Panel { Dock = DockStyle.Right, Width = px(8) };
                go.Text = "휴지통으로 보내기"; go.Width = px(140); go.Dock = DockStyle.Right; go.Enabled = false; go.Visible = !noBin; go.Click += (s, e) => Send();
                pick.Text = "하나씩만 남기고 고르기"; pick.Width = px(160); pick.Dock = DockStyle.Right; pick.Enabled = false; pick.Visible = !noBin; pick.Click += (s, e) => PickAll();
                close.Text = "닫기"; close.Width = px(70); close.Dock = DockStyle.Right; close.Click += (s, e) => Close(); CancelButton = close; stop.Text = "멈추기"; stop.Width = px(80); stop.Dock = DockStyle.Left; stop.Click += (s, e) => { cancel = true; stop.Enabled = false; };
                info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft; info.Padding = new Padding(px(8), 0, px(8), 0); info.AutoEllipsis = true;
                foreach (var c in new Control[] { info, stop, pick, gap(), go, gap(), close }) foot.Controls.Add(c);
                foreach (var b in new[] { go, pick, stop, close }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Divider; }
                go.EnabledChanged += (s, e) => go.Invalidate();
                grid.Dock = DockStyle.Fill; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false; grid.RowHeadersVisible = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect = false; grid.ShowCellToolTips = true;
                grid.BackgroundColor = Theme.Surface; grid.BorderStyle = BorderStyle.None; grid.EnableHeadersVisualStyles = false; grid.GridColor = Theme.Divider; grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None; grid.RowTemplate.Height = px(26);
                grid.DefaultCellStyle.BackColor = Theme.Surface; grid.DefaultCellStyle.ForeColor = Theme.Text; grid.DefaultCellStyle.SelectionBackColor = Theme.Mix(Theme.Surface, Theme.Accent, 0.25); grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
                grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Toolbar; grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text; grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Toolbar; grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; grid.ColumnHeadersHeight = px(28);
                grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "c", HeaderText = "버림", Width = px(48), Visible = !noBin }); Action<string, string, int> col = (n, t, w) => grid.Columns.Add(new DataGridViewTextBoxColumn { Name = n, HeaderText = t, ReadOnly = true, FillWeight = w, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                col("n", "이름", 40); col("p", "있는 곳", 32); col("d", "수정한 날짜", 17); col("s", "상태", 15); foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable; grid.Columns["d"].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns["d"].Width = px(122);
                grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
                grid.CellValueChanged += (s, e) => { if (building || e.RowIndex < 0 || e.ColumnIndex != 0) return; var f = grid.Rows[e.RowIndex].Tag as One; if (f != null) Check(f, (bool)grid[0, e.RowIndex].Value); };
                grid.KeyDown += (s, e) => { var f = grid.CurrentRow == null ? null : grid.CurrentRow.Tag as One; if (f == null) return; if (e.KeyCode == Keys.Enter) { Show(f); e.Handled = true; } else if (e.KeyCode == Keys.Space && !(grid.CurrentCell is DataGridViewCheckBoxCell)) { Check(f, !f.Check); e.Handled = true; } };
                grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex != 0) Show(grid.Rows[e.RowIndex].Tag as One); }; grid.CellPainting += PaintHead; grid.DataError += (s, e) => { View.Log(Title + " 표 " + e.RowIndex + "," + e.ColumnIndex + " " + e.Context + ": " + e.Exception); e.ThrowException = false; };
                Controls.Add(grid); Controls.Add(head); Controls.Add(foot); Shown += (s, e) => Start(); FormClosing += (s, e) => { if (moving && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; else cancel = true; };
            }
            static Control Here() { var a = View.Get(View.Main, "Active") as Control; return a != null && a.Visible ? a : Live.Panes.FirstOrDefault(p => p.Visible) ?? a; }
            public bool Quit() { if (moving) return false; Close(); return true; }

            void Start()
            {
                busy = true; info.Text = "파일을 찾는 중…"; new Thread(() =>
                {
                    Result r = null; string err = null; try { r = Find(root, () => cancel, Say); } catch (Exception e) { err = e.Message; View.Log(Title + ": " + e); }
                    try { BeginInvoke((Action)(() => { busy = false; res = r ?? new Result(); stop.Visible = false; warn = err == null ? "" : "찾다가 멈췄어요: " + err; Build(); })); } catch (InvalidOperationException) { }
                }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "KanKanView.twins" }.Start();
            }
            void Say(string s) { try { BeginInvoke((Action)(() => { if (busy || sending) info.Text = s; })); } catch (InvalidOperationException) { } }

            void Build()
            {
                building = true; grid.SuspendLayout(); grid.Rows.Clear(); int shown = 0; var cells = new List<DataGridViewRow>();
                foreach (var g in res.Groups)
                {
                    if (shown + g.Count > MaxRows && shown > 0) { warn += (warn.Length > 0 ? " · " : "") + "많아서 용량이 큰 " + shown.ToString("N0") + "개까지만 보여요"; break; } shown += g.Count;
                    var h = new DataGridViewRow { Height = grid.RowTemplate.Height, ReadOnly = false, Tag = g }; h.CreateCells(grid); var none = new DataGridViewTextBoxCell { Value = "" }; none.Style.NullValue = ""; h.Cells[0] = none; cells.Add(h);      /* 제목 줄: 체크 칸 대신 글자 칸(빈 값의 모양도 글자로 정해야 오류 창이 안 뜬다) */ h.DefaultCellStyle.BackColor = h.DefaultCellStyle.SelectionBackColor = Theme.Mix(Theme.Surface, Theme.Toolbar, 0.75);
                    foreach (var f in g) { f.Locked = Protected(f.Path); var x = new DataGridViewRow { Height = grid.RowTemplate.Height, Tag = f }; x.CreateCells(grid, false, f.Name, f.Place, f.When.ToString("yyyy-MM-dd HH:mm"), ""); x.Cells[1].ToolTipText = x.Cells[2].ToolTipText = f.Path; cells.Add(x); }
                }
                grid.Rows.AddRange(cells.ToArray()); foreach (DataGridViewRow x in grid.Rows) x.Cells[0].ReadOnly = !(x.Tag is One) || ((One)x.Tag).Locked; if (grid.Rows.Count > 1) grid.CurrentCell = grid[1, 1]; grid.ResumeLayout(); building = false; Look();
            }
            void PaintHead(object s, DataGridViewCellPaintingEventArgs e)
            {
                if (e.RowIndex < 0) return; var g = grid.Rows[e.RowIndex].Tag as List<One>; if (g == null) return;      // 묶음 제목 줄은 칸을 나누지 않고 한 줄로
                e.Handled = true; var row = grid.GetRowDisplayRectangle(e.RowIndex, false); using (var b = new SolidBrush(e.CellStyle.BackColor)) e.Graphics.FillRectangle(b, e.CellBounds); using (var p = new Pen(Theme.Divider)) e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
                using (var f = new Font(grid.Font, FontStyle.Bold)) { var was = e.Graphics.Save(); e.Graphics.SetClip(e.CellBounds); TextRenderer.DrawText(e.Graphics, "내용이 같은 파일 " + g.Count + "개  ·  하나에 " + Big(g[0].Size), f, new Rectangle(row.X + (int)(8 * Theme.Dpi), row.Y, row.Width - 16, row.Height), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping); e.Graphics.Restore(was); }
            }
            List<One> Of(One f) { return res.Groups.First(g => g.Contains(f)); }
            static bool Stays(One f) { return !f.Check && !f.Gone && !f.Sent; }
            void Check(One f, bool on)
            {
                if (f.Gone || f.Sent || f.Locked || sending) on = false; string why = null; if (on && !Of(f).Any(x => x != f && Stays(x))) { on = false; why = "묶음마다 하나는 남겨야 해서 이 파일은 고르지 않았어요"; }
                f.Check = on; if (on) f.Why = null; BeginInvoke((Action)(() => { Look(); if (why != null) info.Text = why; }));
            }
            void PickAll()
            {
                bool off = Files.Any(f => f.Check); foreach (var g in res.Groups) { var keep = g.FirstOrDefault(f => f.Locked && !f.Gone && !f.Sent) ?? g.FirstOrDefault(f => !f.Gone && !f.Sent); foreach (var f in g) { f.Check = !off && f != keep && !f.Gone && !f.Sent && !f.Locked && shownSet.Contains(f); if (f.Check) f.Why = null; } } Look();
            }
            IEnumerable<One> Files { get { return res.Groups.SelectMany(g => g); } } HashSet<One> shownSet = new HashSet<One>();
            void Look()
            {
                building = true; try
                {
                    shownSet = new HashSet<One>(); List<One> g = null; bool any = false;
                    foreach (DataGridViewRow row in grid.Rows)
                    {
                        var l = row.Tag as List<One>; if (l != null) { g = l; any = g.Any(x => x.Check || x.Sent); continue; } var f = (One)row.Tag; shownSet.Add(f); if (!Equals(row.Cells[0].Value, f.Check)) row.Cells[0].Value = f.Check;
                        row.Cells[4].Value = f.Sent ? "휴지통으로 갔어요" : f.Gone ? f.Why : f.Locked ? "보호 폴더" : f.Check ? "버릴 것" : f.Why != null ? f.Why : any ? "남아요" : ""; row.DefaultCellStyle.ForeColor = f.Sent || f.Gone ? Theme.Muted : Theme.Text; row.Cells[0].ReadOnly = f.Sent || f.Gone || f.Locked;
                    }
                    grid.RefreshEdit(); var on = Files.Where(f => f.Check).ToList(); go.Text = on.Count == 0 ? "휴지통으로 보내기" : on.Count + "개 휴지통으로"; go.Enabled = on.Count > 0 && !sending; pick.Text = on.Count > 0 ? "고른 것 모두 풀기" : "하나씩만 남기고 고르기"; pick.Enabled = !sending && Files.Any(f => !f.Sent && !f.Gone);
                    var parts = new List<string>(); if (res.Groups.Count == 0) parts.Add(res.Stopped ? "멈췄어요" : "내용이 같은 파일이 없어요"); else if (on.Count > 0) parts.Add("비우면 " + Big(on.Sum(f => f.Size)) + "가 줄어요"); else parts.Add(res.Groups.Count.ToString("N0") + "묶음을 찾았어요");
                    if (res.Stopped && res.Groups.Count > 0) parts.Add("멈춘 데까지만"); if (res.Cut) parts.Add("파일이 많아 " + Limit.ToString("N0") + "개까지만 봤어요"); if (res.Unread > 0) parts.Add("못 읽은 파일 " + res.Unread + "개"); if (res.Away > 0) parts.Add("이 PC에 없는 파일 " + res.Away + "개는 안 봤어요"); if (res.Denied > 0) parts.Add("못 연 폴더 " + res.Denied + "개"); if (res.Links > 0) parts.Add("연결된 폴더 " + res.Links + "개는 안 봤어요"); if (warn.Length > 0) parts.Add(warn);
                    info.Text = string.Join(" · ", parts.ToArray());
                }
                finally { building = false; }
            }
            void Show(One f)
            {
                if (f == null || f.Sent) return; if (!File.Exists(f.Path)) { f.Gone = true; f.Check = false; f.Why = "그새 없어졌어요"; Look(); return; }
                View.Try("똑같은 파일 보기", () => Side.Show(from, Path.GetDirectoryName(f.Path), f.Path));
            }

            // ───────────── 휴지통으로 ─────────────
            void Send()
            {
                var todo = Files.Where(f => f.Check).ToList(); if (todo.Count == 0 || sending || noBin) return;
                int away = todo.Count(f => !Of(f).Any(x => Stays(x) && x.Place == f.Place));
                if (Box(this, todo.Count + "개를 휴지통으로 보낼까요?\n같은 내용의 파일이 묶음마다 하나씩은 남아요. 칸칸 목록에서 Ctrl+Z를 누르면 되돌릴 수 있어요." + (away == 0 ? "" : "\n\n※ 이 중 " + away + "개는 그 폴더에 같은 파일이 안 남아요. 사업마다 따로 있어야 하는 서류는 아닌지 확인해 주세요."), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                var jobs = todo.Select(f => new { F = f, Keep = Of(f).Where(Stays).ToList() }).ToList(); sending = true; cancel = false; stop.Enabled = stop.Visible = true; go.Enabled = pick.Enabled = grid.Enabled = false; info.Text = "보내기 전에 한 번 더 견주는 중…";
                new Thread(() =>
                {
                    int n = 0; foreach (var j in jobs)
                    {
                        if (cancel) break;
                        Say("보내기 전에 한 번 더 견주는 중 · " + ++n + "/" + jobs.Count); string why = "남길 파일과 달라졌어요";
                        try { var now = new FileInfo(j.F.Path); if (!now.Exists) why = "그새 없어졌어요"; else if (now.Length != j.F.Size || now.LastWriteTimeUtc.Ticks != j.F.Ticks) why = "그새 바뀌었어요"; else { using (new FileStream(j.F.Path, FileMode.Open, FileAccess.Read, FileShare.Read)) { } foreach (var k in j.Keep) if (k.Still && Same(k.Path, j.F.Path, () => cancel)) { why = null; j.F.Keep = k; break; } } }
                        catch (Exception e) { why = e is IOException ? Busy : "못 읽었어요"; if (!Usual(e)) View.Log(Title + " 확인: " + e); } j.F.Why = why;
                    }
                    try { BeginInvoke((Action)(() => Finish(todo))); } catch (InvalidOperationException) { }
                }) { IsBackground = true, Name = "KanKanView.twins2" }.Start();
            }
            void Finish(List<One> todo)
            {
                if (cancel) { sending = false; stop.Visible = false; grid.Enabled = true; foreach (var f in todo) f.Why = null; Look(); info.Text = "멈췄어요. 아무것도 보내지 않았어요."; return; }
                moving = true; stop.Visible = close.Enabled = false; string msg; bool fine = false; try
                {
                    foreach (var f in todo) if (f.Why == null && !(f.Still && f.Keep.Still)) f.Why = "그새 바뀌었어요";      /* 견준 뒤 보내기까지 바뀐 것도 뺀다 */
                    foreach (var f in todo.Where(f => f.Why != null)) { f.Gone = f.Why != Busy; f.Check = false; } var ok = todo.Where(f => f.Why == null).ToList(); int sent = 0;
                    if (ok.Count > 0) { View.Call(Live.Kind("FileOps"), "Run", this, (uint)3, ok.Select(f => f.Path).ToArray(), null, false, true); foreach (var f in ok) if (!File.Exists(f.Path)) { f.Sent = true; f.Check = false; sent++; } }
                    int left = todo.Count - sent; fine = left == 0; msg = sent > 0 ? sent + "개를 휴지통으로 보냈어요." : "아무것도 보내지 않았어요."; if (left > 0) msg += "\n" + left + "개는 그새 바뀌었거나 열려 있거나 휴지통에 넣을 수 없어서 그대로 뒀어요. 이유는 표의 '상태'에 있어요."; foreach (var f in ok) if (!f.Sent) { f.Check = false; f.Why = "휴지통에 못 넣었어요"; }
                }
                catch (Exception e) { View.Log(Title + " 보내기: " + e); foreach (var f in todo) if (!File.Exists(f.Path)) { f.Sent = true; f.Check = false; } msg = "보내는 중에 문제가 생겼어요. 표에서 남은 파일을 확인해 주세요."; }
                sending = moving = false; close.Enabled = grid.Enabled = true; Look(); Box(this, msg, MessageBoxButtons.OK, fine ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }

            // ── 시험 ──
            public string Dump() { return "바쁨=" + busy + sending + " 휴지통없음=" + noBin + " 아래=" + info.Text + " 단추=" + go.Text + "/" + go.Enabled + " " + pick.Text + " 알림=" + lastBox.Replace("\n", " / ") + "\r\n" + string.Join("\r\n", grid.Rows.Cast<DataGridViewRow>().Select(r => { var f = r.Tag as One; return f == null ? "   ■ " + ((List<One>)r.Tag).Count + "개 " + ((List<One>)r.Tag)[0].Size : "      " + (f.Check ? "[x] " : "[ ] ") + f.Name + " | " + f.Place + " | " + r.Cells[4].Value; }).ToArray()); }
            public void Tick(string name) { var row = grid.Rows.Cast<DataGridViewRow>().First(r => r.Tag is One && ((One)r.Tag).Name == name); row.Cells[0].Value = !((One)row.Tag).Check; }
            public void Press(string what) { if (what == "send") Send(); else if (what == "stop") stop.PerformClick(); else PickAll(); }
            public void Look2(string name) { Show(Files.First(f => f.Name == name)); }
        }
        // twins open 폴더 | dump | tick 이름 | pick | send | stop | show 이름 | size 너비x높이 | shot 이름 | close
        public static string Test(string arg)
        {
            var w = arg.Split(new[] { ' ' }, 2); string a = w.Length > 1 ? w[1] : ""; quiet = true;
            switch (w[0])
            {
                case "open": Open(a); return a;
                case "tick": cur.Tick(a); return a;
                case "show": cur.Look2(a); return a;
                case "size": { var q = a.Split('x'); cur.ClientSize = new Size(int.Parse(q[0]), int.Parse(q[1])); return a; }
                case "shot": Shot.TakeAny(cur, a); return a;
                case "close": cur.Close(); return a;
                case "dump": return cur.Dump();
                case "undo": return "되돌리기 " + View.Call(Live.Kind("FileOps"), "UndoLast", View.Main, (long?)null);
                case "touch": File.AppendAllText(a, "x"); return a;
                default: cur.Press(w[0]); return w[0];
            }
        }
    }
}
