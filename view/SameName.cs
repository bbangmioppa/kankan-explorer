// v1.34.0 같은 이름 구별하기: 이 폴더와 안쪽 폴더에서, 이름은 같은데 내용이 다른 문서를 묶어서 뒤에 붙일 말(사업 폴더 이름·속 제목·날짜)을 제안한다.
//  - [바꾸기]를 누르기 전에는 아무것도 바뀌지 않는다. 확장자와 내용은 그대로. 바꾸기는 본체의 엔진(RenameBatch.Execute: 기록·되돌리기 포함)을 쓴다.
//  - '계약서 (1)'·'계약서 - 복사본'은 '계약서'와 같은 이름으로 본다. 내용까지 같은 것은 고르지 않는다(똑같은 파일 찾기에서 본다).
//  - 찾은 폴더 안의 다른 엑셀이 연결해 쓰는 파일은 고르지 않고 알려 준다. 열려 있거나 그새 바뀐 파일, 보호 폴더는 건너뛴다.
//  끄기: data\kankanview.txt 에 samename=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    static class SameName
    {
        const string Title = "같은 이름 구별하기"; const int MaxRows = 3000;
        public const string Tip = "이 폴더와 안쪽 폴더에서, 이름은 같은데 내용이 다른 문서를 묶어서 보여 줘요. 이름 뒤에 사업 폴더 이름이나 날짜를 붙여 구별해요. 바꾸기 전에 표로 먼저 보여 줘요.";
        public static bool Enabled { get { return Prefs.On("samename"); } }
        static readonly HashSet<string> Kinds = new HashSet<string>("hwp hwpx doc docx docm rtf txt xls xlsx xlsm csv ppt pptx pdf jpg jpeg png gif bmp tif tiff heic dwg dxf zip 7z show cell".Split(' ').Select(x => "." + x), StringComparer.OrdinalIgnoreCase);      // 프로그램이 쓰는 파일은 이름을 바꾸면 안 되므로 문서·사진만
        static Dlg cur; static bool quiet; static string lastBox = "";

        public static void Install()
        {
            if (!Enabled) return; Func<string, string> say = t => (string)View.Call(Live.Kind("L"), "T", t); string after = say("이름 한꺼번에 바꾸기…"), group = say("정리 도구"), empty = say("빈 폴더 청소…"), mine = Title + "…";
            Live.RowsCame += r => Live.FirstOpen(r.List.ContextMenuStrip, Title + " 메뉴", () =>
            {
                var menu = r.List.ContextMenuStrip; if (menu == null) return; var tidy = menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == group); if (tidy == null || tidy.DropDownItems.Cast<ToolStripItem>().Any(i => i.Text == mine)) return;
                var at = tidy.DropDownItems.Cast<ToolStripItem>().LastOrDefault(i => i.Text == "똑같은 파일 찾기…" || i.Text == empty); var add = new ToolStripMenuItem(mine) { ToolTipText = Tip };
                add.Click += (s, e) => Open(View.Get(r.Box, "currentFolder") as string); tidy.DropDownItems.Insert(at == null ? tidy.DropDownItems.Count : tidy.DropDownItems.IndexOf(at) + 1, add);
                tidy.DropDownOpening += (s, e) => add.Enabled = Twins.Real(View.Get(r.Box, "currentFolder") as string);
            });
        }
        public static void Open(string folder)
        {
            if (!Twins.Real(folder)) return;
            View.Try(Title, () => { if (cur != null && !cur.IsDisposed && !cur.Quit()) { cur.Activate(); return; } cur = new Dlg(folder); cur.Show(View.Main); });
        }
        static DialogResult Box(IWin32Window o, string text, MessageBoxButtons b, MessageBoxIcon i) { if (quiet) { lastBox = text; return b == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK; } return MessageBox.Show(o, text, Title, b, i, b == MessageBoxButtons.YesNo ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1); }

        // ───────────── 찾기 ─────────────
        sealed class Row
        {
            public Twins.One F; public Group G; public string Dir, Stem, Ext, Folder, Heading, NoTitle; public string New, Tail, Why, Tested, Fault; public bool Check, Edited, Twin, Unknown, Linked, Locked, Done, Asked;
            public string Name { get { return New + Ext; } } public bool Moves { get { return !string.Equals(Name, F.Name, StringComparison.Ordinal); } }
        }
        sealed class Group { public string Name, Stem; public List<Row> Rows; }
        sealed class Result { public List<Group> Groups = new List<Group>(); public Dictionary<string, HashSet<string>> Names = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase); public int Unknown, Denied, Links, Blind; public bool Cut, Stopped; }
        static readonly Regex Extra = new Regex(@"(?:\s*\(\d{1,3}\)|\s*-\s*복사본|\s*-\s*copy)+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static string Bare(string stem) { string s = Extra.Replace(stem, "").Trim(); return s.Length == 0 ? stem : s; }

        static Result Find(string root, Func<bool> stop, Action<string> say)
        {
            var res = new Result(); var got = Walker.Files(root, Twins.Limit, stop, n => { if (n % 200 == 0) say("파일을 찾는 중 · " + n.ToString("N0") + "개"); }); res.Cut = got.Cut; res.Links = got.Links; res.Denied = got.Denied - got.Links; res.Stopped = got.Stopped; if (got.Stopped) return res;
            string head = root.TrimEnd('\\') + "\\"; var rows = new List<Row>(); var books = new List<FileInfo>();
            foreach (var x in got.Files)
            {
                try
                {
                    var f = x as FileInfo; if (f == null || f.Name.StartsWith("~$")) continue; string dir = f.DirectoryName; HashSet<string> set; if (!res.Names.TryGetValue(dir, out set)) res.Names[dir] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase); set.Add(f.Name);
                    if (!Kinds.Contains(f.Extension)) continue; bool away = (f.Attributes & Twins.Cloud) != 0; if (f.Extension.ToLowerInvariant() == ".xlsx" || f.Extension.ToLowerInvariant() == ".xlsm") { if (!away && f.Length < 60 << 20) books.Add(f); else res.Blind++; } else if (f.Extension.ToLowerInvariant() == ".xls") res.Blind++;
                    rows.Add(new Row { Dir = dir, Ext = f.Extension, Stem = Bare(Path.GetFileNameWithoutExtension(f.Name)), Unknown = away, F = new Twins.One { Path = f.FullName, Name = f.Name, Size = f.Length, Ticks = f.LastWriteTimeUtc.Ticks, When = f.LastWriteTime, Place = (dir + "\\").Length <= head.Length ? "이 폴더" : dir.Substring(head.Length) } });
                }
                catch (Exception e) { if (!Twins.Usual(e)) throw; res.Unknown++; }
            }
            var all = rows.GroupBy(r => r.Stem + r.Ext, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList(); int k = 0; long read = 0; var last = DateTime.UtcNow;
            foreach (var g in all)
            {
                if (++k % 20 == 0) say("내용을 견주는 중 · " + k + "/" + all.Count + "묶음"); int kinds = 0;
                foreach (var same in g.GroupBy(r => r.F.Size))
                {      // 크기가 다르면 내용도 다르다 → 크기가 같을 때만 읽는다
                    if (same.Count() == 1) { same.First().Unknown = false; kinds++; continue; } var seen = new HashSet<string>(); var left = same.ToList();
                    Func<Row, bool, string> print = (r, edge) => { if (r.Unknown) return null; try { return Twins.Print(r.F, edge, stop, x => { read += x; if ((DateTime.UtcNow - last).TotalMilliseconds > 200) { last = DateTime.UtcNow; say("내용을 견주는 중 · " + k + "/" + all.Count + "묶음 · " + Twins.Big(read) + " 읽음"); } }); } catch (Exception e) { if (!Twins.Usual(e)) throw; return null; } };
                    if (same.Key > 1 << 18)
                    {      // 큰 파일은 앞뒤 조각부터: 조각이 다르면 다 읽지 않아도 다른 내용이다
                        var ends = left.Select(r => new { r, p = stop() ? null : print(r, true) }).ToList(); if (ends.All(x => x.p != null)) { var alone = ends.GroupBy(x => x.p).Where(x => x.Count() == 1).Select(x => x.First().r).ToList(); kinds += alone.Count; left = left.Except(alone).ToList(); }
                    }
                    foreach (var r in left.OrderBy(r => r.F.Name.Length).ThenBy(r => r.F.Ticks))
                    {
                        if (stop()) { res.Stopped = true; break; } string p = print(r, false);
                        if (p == null) { r.Unknown = true; res.Unknown++; } else if (!seen.Add(p)) r.Twin = true; else kinds++;
                    }
                }
                if (res.Stopped) break; if (kinds < 2) continue;
                var one = new Group { Name = g.OrderBy(r => r.F.Name.Length).First().F.Name, Stem = g.First().Stem, Rows = g.OrderBy(r => r.F.Place, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.F.Name.Length).ToList() }; foreach (var r in one.Rows) r.G = one; Folders(one, root); res.Groups.Add(one);
            }
            res.Groups = res.Groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (!res.Stopped && res.Groups.Any(g => g.Rows[0].Ext.StartsWith(".xls", StringComparison.OrdinalIgnoreCase)))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int n = 0; foreach (var b in books) { if (stop()) { res.Stopped = true; res.Blind += books.Count - n; break; } if (++n % 20 == 0) say("엑셀끼리 연결된 곳을 보는 중 · " + n + "/" + books.Count); if (!Links(b.FullName, used)) res.Blind++; }
                foreach (var r in res.Groups.SelectMany(g => g.Rows)) r.Linked = used.Contains(r.F.Name);
            }
            return res;
        }
        // 이 엑셀이 끌어다 쓰는 다른 엑셀의 파일 이름들
        static bool Links(string book, HashSet<string> used)
        {
            try
            {
                using (var s = new FileStream(book, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var z = new ZipArchive(s, ZipArchiveMode.Read))
                    foreach (var e in z.Entries.Where(x => x.FullName.StartsWith("xl/externalLinks/_rels/", StringComparison.OrdinalIgnoreCase) && x.Length < 1 << 20))
                        using (var t = new StreamReader(e.Open(), Encoding.UTF8)) foreach (Match m in Regex.Matches(t.ReadToEnd(), "Target=\"([^\"]+)\"")) { string p = Uri.UnescapeDataString(WebUtility.HtmlDecode(m.Groups[1].Value)); used.Add(p.Substring(p.LastIndexOfAny(new[] { '/', '\\' }) + 1)); }
                return true;
            }
            catch (Exception e) { if (!(e is InvalidDataException) && !Twins.Usual(e)) View.Log(Title + " 연결 보기: " + e.Message); return false; }
        }
        // 묶음 안에서 처음으로 갈라지는 폴더의 이름. 모두 같은 폴더면 맨 바깥(사업) 폴더 이름
        static void Folders(Group g, string root)
        {
            string head = root.TrimEnd('\\') + "\\"; var parts = g.Rows.ToDictionary(r => r, r => (r.Dir + "\\").Length <= head.Length ? new string[0] : r.Dir.Substring(head.Length).Split('\\')); int d = 0, most = parts.Values.Max(p => p.Length);
            while (d < most && parts.Values.Select(p => p.Length > d ? p[d] : "").Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1) d++; if (d >= most) d = 0;
            foreach (var r in g.Rows) { var p = parts[r]; r.Folder = p.Length == 0 ? Hubs.NameOf(root) : p[Math.Min(d, p.Length - 1)]; }
        }

        // ───────────── 창 ─────────────
        sealed class Chip : Button
        {
            public bool On;
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; Color fill = On ? Theme.Accent : Theme.Field, ink = !Enabled ? Theme.Muted : On ? (Theme.Accent.GetBrightness() > 0.55f ? Color.Black : Color.White) : Theme.Text;
                using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), 6 * Theme.Dpi)) { using (var b = new SolidBrush(fill)) g.FillPath(b, p); using (var n = new Pen(On || Focused ? Theme.Accent : Theme.Divider)) g.DrawPath(n, p); }
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
        sealed class Dlg : Form
        {
            readonly string root; readonly Control from; readonly DataGridView grid = new DataGridView(); readonly Button go = new TitleName.AccentButton(), stop = new Button(), pick = new Button(), close = new Button(); readonly Label info = new Label(); readonly Chip[] chips;
            volatile bool cancel; bool busy, moving, building; int mode; Result res = new Result(); List<Row> shown = new List<Row>(); string warn = "";
            static readonly string[] Modes = { "사업 폴더 이름", "속 제목", "수정한 날짜", "직접 쓰기" };
            static readonly string[] ModeTips = { "파일이 들어 있는 폴더 가운데, 서로 갈라지는 폴더의 이름을 붙여요. 사업 모음을 정해 두었으면 사업 이름을 붙여요.", "문서 속 제목을 읽어 붙여요. 한글·워드·엑셀·글 파일만 읽을 수 있어요. 못 읽으면 폴더 이름을 붙여요.", "마지막으로 고친 날짜를 붙여요. 예: 계약서_1203", "붙인 말을 지우고 표에 직접 써요. 이름을 고친 줄만 바뀌어요." };
            public Dlg(string folder)
            {
                root = folder; var a = View.Get(View.Main, "Active") as Control; from = a != null && a.Visible ? a : Live.Panes.FirstOrDefault(p => p.Visible) ?? a; float k = Theme.Dpi; Func<int, int> px = n => (int)(n * k);
                Text = Title + " · " + Hubs.NameOf(folder); StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(px(940), px(520)); MinimumSize = new Size(px(660), px(340)); ShowInTaskbar = false; MinimizeBox = false; Font = Theme.Ui(9f, FontStyle.Regular); BackColor = Theme.Toolbar; ForeColor = Theme.Text;
                var head = new Label { Dock = DockStyle.Top, Height = px(46), Padding = new Padding(px(10), px(7), px(10), 0), Text = "이름은 같은데 내용이 다른 문서예요. 뒤에 붙일 말을 고르면 새 이름을 미리 보여 줘요.\n[바꾸기]를 누르기 전에는 아무것도 안 바뀌어요. 두 번 누르면 옆 칸에서 그 파일을 보여 줘요." };
                var bar = new Panel { Dock = DockStyle.Top, Height = px(38) }; var word = new Label { Text = "뒤에 붙일 말", AutoSize = false, Bounds = new Rectangle(px(10), px(3), px(80), px(28)), TextAlign = ContentAlignment.MiddleLeft }; bar.Controls.Add(word); var tips = new ToolTip(); Disposed += (s, e) => tips.Dispose(); int left = px(92);
                chips = Modes.Select((t, i) => { var c = new Chip { Text = t, Font = Font, Bounds = new Rectangle(left, px(3), px(i == 0 ? 112 : 90), px(28)), On = i == 0, Enabled = false }; left += c.Width + px(6); c.Click += (s, e) => Choose(i); tips.SetToolTip(c, ModeTips[i]); bar.Controls.Add(c); return c; }).ToArray();
                var foot = new Panel { Dock = DockStyle.Bottom, Height = px(48), Padding = new Padding(px(10), px(8), px(10), px(8)) }; Func<Panel> gap = () => new Panel { Dock = DockStyle.Right, Width = px(8) };
                go.Text = "바꾸기"; go.Width = px(120); go.Dock = DockStyle.Right; go.Enabled = false; go.Click += (s, e) => Send(); go.EnabledChanged += (s, e) => go.Invalidate(); pick.Text = "모두 고르기"; pick.Width = px(110); pick.Dock = DockStyle.Right; pick.Enabled = false; pick.Click += (s, e) => PickAll();
                close.Text = "닫기"; close.Width = px(70); close.Dock = DockStyle.Right; close.Click += (s, e) => Close(); CancelButton = close; stop.Text = "멈추기"; stop.Width = px(80); stop.Dock = DockStyle.Left; stop.Click += (s, e) => { cancel = true; stop.Enabled = false; };
                info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft; info.Padding = new Padding(px(8), 0, px(8), 0); info.AutoEllipsis = true; foreach (var c in new Control[] { info, stop, pick, gap(), go, gap(), close }) foot.Controls.Add(c);
                foreach (var b in new[] { go, pick, stop, close }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Divider; }
                grid.Dock = DockStyle.Fill; grid.EditMode = DataGridViewEditMode.EditOnF2; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false; grid.RowHeadersVisible = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect = false; grid.ShowCellToolTips = true;
                grid.BackgroundColor = Theme.Surface; grid.BorderStyle = BorderStyle.None; grid.EnableHeadersVisualStyles = false; grid.GridColor = Theme.Divider; grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None; grid.RowTemplate.Height = px(26);
                grid.DefaultCellStyle.BackColor = Theme.Surface; grid.DefaultCellStyle.ForeColor = Theme.Text; grid.DefaultCellStyle.SelectionBackColor = Theme.Mix(Theme.Surface, Theme.Accent, 0.25); grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
                grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Toolbar; grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text; grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Toolbar; grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; grid.ColumnHeadersHeight = px(28);
                grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "c", HeaderText = "바꿈", Width = px(48) }); Action<string, string, int> col = (n, t, w) => grid.Columns.Add(new DataGridViewTextBoxColumn { Name = n, HeaderText = t, ReadOnly = n != "n", FillWeight = w, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                col("o", "지금 이름", 22); col("p", "있는 곳", 24); col("d", "날짜 · 크기", 10); col("n", "새 이름 (눌러서 고쳐요)", 35); col("s", "상태", 21); grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False; foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable; grid.Columns["d"].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns["d"].Width = px(112);
                grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
                grid.CellBeginEdit += (s, e) => { var r = grid.Rows[e.RowIndex].Tag as Row; if (e.ColumnIndex == 4 && r != null) { building = true; grid[4, e.RowIndex].Value = r.New; building = false; } };      // 고칠 때는 확장자를 빼고 보여 준다
                grid.CellEndEdit += (s, e) => { if (e.ColumnIndex == 4) Later(); };
                grid.CellValueChanged += (s, e) => { if (building || e.RowIndex < 0) return; var r = grid.Rows[e.RowIndex].Tag as Row; if (r == null) return; if (e.ColumnIndex == 0) Check(r, (bool)grid[0, e.RowIndex].Value); else if (e.ColumnIndex == 4) Write(r, Convert.ToString(grid[4, e.RowIndex].Value)); };
                grid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 4 && grid.Rows[e.RowIndex].Tag is Row && !grid[4, e.RowIndex].ReadOnly) grid.BeginEdit(true); };
                grid.KeyDown += (s, e) => { var r = grid.CurrentRow == null ? null : grid.CurrentRow.Tag as Row; if (r == null || grid.IsCurrentCellInEditMode) return; if (e.KeyCode == Keys.Enter) { Show(r); e.Handled = true; } else if (e.KeyCode == Keys.Space && !(grid.CurrentCell is DataGridViewCheckBoxCell)) { Check(r, !r.Check); e.Handled = true; } };
                grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex != 0 && e.ColumnIndex != 4) Show(grid.Rows[e.RowIndex].Tag as Row); }; grid.CellPainting += PaintCell; grid.DataError += (s, e) => { View.Log(Title + " 표 " + e.RowIndex + "," + e.ColumnIndex + ": " + e.Exception.Message); e.ThrowException = false; };
                Controls.Add(grid); Controls.Add(bar); Controls.Add(head); Controls.Add(foot); Shown += (s, e) => Start(); FormClosing += (s, e) => { if (moving && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; else cancel = true; };
            }
            public bool Quit() { if (moving) return false; Close(); return true; }
            void Say(string s) { try { BeginInvoke((Action)(() => { if (busy) info.Text = s; })); } catch (InvalidOperationException) { } }

            void Start()
            {
                busy = true; info.Text = "파일을 찾는 중…"; new Thread(() =>
                {
                    Result r = null; string err = null; try { r = Find(root, () => cancel, Say); } catch (Exception e) { err = e.Message; View.Log(Title + ": " + e); }
                    try { BeginInvoke((Action)(() => { busy = false; stop.Visible = false; res = r ?? new Result(); if (err != null) warn = "찾다가 멈췄어요: " + err; Build(); })); } catch (InvalidOperationException) { }
                }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "KanKanView.same" }.Start();
            }
            void Build()
            {
                building = true; grid.SuspendLayout(); grid.Rows.Clear(); shown = new List<Row>(); var cells = new List<DataGridViewRow>();
                foreach (var g in res.Groups)
                {
                    if (g.Rows.Count > MaxRows) { warn += (warn.Length > 0 ? " · " : "") + "'" + g.Name + "'은 " + MaxRows.ToString("N0") + "개까지만 보여요"; g.Rows = g.Rows.Take(MaxRows).ToList(); }
                    if (shown.Count > 0 && shown.Count + g.Rows.Count > MaxRows) { warn += (warn.Length > 0 ? " · " : "") + "많아서 " + shown.Count.ToString("N0") + "개까지만 보여요"; break; }
                    var h = new DataGridViewRow { Height = grid.RowTemplate.Height, Tag = g }; h.CreateCells(grid); var none = new DataGridViewTextBoxCell { Value = "" }; none.Style.NullValue = ""; h.Cells[0] = none; h.DefaultCellStyle.BackColor = h.DefaultCellStyle.SelectionBackColor = Theme.Mix(Theme.Surface, Theme.Toolbar, 0.75); cells.Add(h);
                    foreach (var r in g.Rows)
                    {
                        r.Locked = Twins.Protected(r.F.Path); var spot = Hubs.Find(r.Dir); if (spot != null) r.Folder = spot.Project; r.Check = !r.Twin && !r.Unknown && !r.Linked && !r.Locked; shown.Add(r);
                        var x = new DataGridViewRow { Height = grid.RowTemplate.Height, Tag = r }; x.CreateCells(grid, false, r.F.Name, r.F.Place, r.F.When.ToString("MM-dd") + " · " + Twins.Big(r.F.Size), "", ""); x.Cells[1].ToolTipText = x.Cells[2].ToolTipText = r.F.Path; x.Cells[3].ToolTipText = r.F.When.ToString("yyyy-MM-dd HH:mm"); cells.Add(x);
                    }
                }
                grid.Rows.AddRange(cells.ToArray()); foreach (DataGridViewRow x in grid.Rows) if (!(x.Tag is Row)) foreach (DataGridViewCell c in x.Cells) c.ReadOnly = true; if (grid.Rows.Count > 1) grid.CurrentCell = grid[1, 1]; grid.ResumeLayout(); building = false; foreach (var c in chips) c.Enabled = shown.Count > 0; Plan(); Look();
            }

            // ───────────── 새 이름 ─────────────
            void Choose(int m)
            {
                if (moving || busy) return; grid.EndEdit(); mode = m; foreach (var c in chips) { c.On = c == chips[m]; c.Invalidate(); } foreach (var r in shown) if (!r.Done) r.Why = null;      /* 직접 고친 이름은 남긴다(칸을 비우면 제안으로 돌아간다) */
                if (m == 1) Titles(); Plan(); Look(); if (m == 3) { var row = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(x => x.Tag is Row && !x.Cells[4].ReadOnly); if (row != null) { grid.Focus(); grid.CurrentCell = row.Cells[4]; grid.BeginEdit(true); } }
            }
            void Titles()
            {
                var todo = shown.Where(r => !r.Asked && !r.Done).ToList(); if (todo.Count == 0) return; foreach (var r in todo) r.Asked = true; stop.Visible = stop.Enabled = true; cancel = false; busy = true; new Thread(() =>
                {
                    int n = 0; foreach (var r in todo) { if (cancel) break; var f = TitleName.Read(r.F.Path, () => cancel); if (cancel) break; string why; string t = f.Title == null ? null : TitleName.Tidy(f.Title, out why); r.Heading = string.IsNullOrEmpty(t) ? null : t; r.NoTitle = r.Heading == null ? f.Problem ?? "제목을 못 읽었어요" : null; Say("속 제목을 읽는 중 · " + ++n + "/" + todo.Count); }
                    int read = n; try { BeginInvoke((Action)(() => { busy = false; stop.Visible = false; for (int i = read; i < todo.Count; i++) todo[i].Asked = false; Plan(); Look(); })); } catch (InvalidOperationException) { }
                }) { IsBackground = true, Name = "KanKanView.titles" }.Start();
            }
            string Word(Row r) { return mode == 1 && r.Heading != null && !string.Equals(r.Heading, r.G.Stem, StringComparison.OrdinalIgnoreCase) ? r.Heading : mode == 2 ? "" : r.Folder; }
            void Plan()
            {
                string note; foreach (var g in shown.Select(r => r.G).Distinct())
                {
                    var rows = g.Rows.Where(r => !r.Done && !r.Edited).ToList(); if (rows.Count == 0) continue; if (mode == 3) { foreach (var r in rows) { r.New = Path.GetFileNameWithoutExtension(r.F.Name); r.Tail = ""; } continue; }
                    string day = g.Rows.Select(r => r.F.When.Year).Distinct().Count() > 1 ? "yyMMdd" : "MMdd"; foreach (var r in rows) { string w = TitleName.Tidy(Word(r) ?? "", out note); r.Tail = w.Length == 0 || r.Stem.EndsWith("_" + w, StringComparison.OrdinalIgnoreCase) ? "" : "_" + w; }
                    foreach (var same in rows.GroupBy(r => r.Tail, StringComparer.OrdinalIgnoreCase).Where(x => mode == 2 || x.Key.Length == 0 || x.Count() > 1).ToList()) foreach (var r in same) r.Tail += "_" + r.F.When.ToString(day);      // 붙인 말까지 같으면 날짜도
                    foreach (var r in rows) r.New = r.Stem + r.Tail;
                }
                Unique();
            }
            // 묶음 안에서도, 그 폴더 안에서도 겹치지 않게 번호를 붙인다
            void Unique()
            {
                var used = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase); foreach (string d in shown.Select(r => r.Dir).Distinct(StringComparer.OrdinalIgnoreCase)) used[d] = new HashSet<string>(res.Names[d], StringComparer.OrdinalIgnoreCase);
                foreach (var g in shown.Select(r => r.G).Distinct())
                {
                    var mine = new HashSet<string>(g.Rows.Where(r => r.Edited || r.Done).Select(r => r.Name), StringComparer.OrdinalIgnoreCase); foreach (var r in g.Rows.Where(r => r.Edited)) used[r.Dir].Add(r.Name);
                    foreach (var r in g.Rows) { if (r.Edited || r.Done || mode == 3) continue; string first = r.New; int n = 2; while (mine.Contains(r.Name) || (used[r.Dir].Contains(r.Name) && r.Moves)) r.New = first + " (" + n++ + ")"; r.Tail = r.New.Substring(Math.Min(r.Stem.Length, r.New.Length)); mine.Add(r.Name); used[r.Dir].Add(r.Name); }
                }
            }
            void Write(Row r, string text)
            {
                string s = (text ?? "").Trim(); if (s.EndsWith(r.Ext, StringComparison.OrdinalIgnoreCase) && s.Length > r.Ext.Length) s = s.Substring(0, s.Length - r.Ext.Length).Trim(); if (s == r.New || r.Done) return;
                r.Why = null; if (s.Length == 0) r.Edited = false; else { r.New = s; r.Tail = ""; r.Edited = true; if (!r.Locked) r.Check = r.Moves; } Later();
            }
            // 바꿀 수 없는 이유(없으면 null)
            string Bad(Row r)
            {
                if (r.New.Trim().Length == 0) return "새 이름이 비어 있어요"; if (!r.Moves) return "이름이 그대로예요"; if (r.Tested != r.Name) { var rb = Live.Kind("RenameBatch"); r.Fault = View.Call(rb, "BadNameReason", r.Name) as string ?? View.Call(rb, "LengthReason", r.F.Path, Path.Combine(r.Dir, r.Name), false) as string; r.Tested = r.Name; } if (!string.IsNullOrEmpty(r.Fault)) return r.Fault;
                if (!string.Equals(r.Name, r.F.Name, StringComparison.OrdinalIgnoreCase) && res.Names[r.Dir].Contains(r.Name)) return "그 폴더에 같은 이름이 있어요"; if (r.Edited && shown.Any(x => x != r && x.Check && x.Dir == r.Dir && string.Equals(x.Name, r.Name, StringComparison.OrdinalIgnoreCase))) return "바꿀 이름이 서로 같아요"; return null;
            }
            bool waiting; void Later() { if (waiting) return; waiting = true; BeginInvoke((Action)(() => { waiting = false; Plan(); Look(); })); }
            void Check(Row r, bool on) { if (r.Done || r.Locked || moving) on = false; r.Check = on; if (on) r.Why = null; Later(); }
            static void Put(DataGridViewCell c, object v) { if (!Equals(c.Value, v)) c.Value = v; }
            void PickAll() { bool off = shown.Any(r => r.Check); foreach (var r in shown) r.Check = !off && !r.Done && !r.Locked && !r.Twin && !r.Unknown && !r.Linked; Look(); }
            List<Row> todo = new List<Row>();
            void Look()
            {
                if (building || grid.IsCurrentCellInEditMode) return; building = true; todo.Clear(); try
                {
                    foreach (DataGridViewRow x in grid.Rows)
                    {
                        var r = x.Tag as Row; if (r == null) continue; string bad = r.Check ? Bad(r) : null; if (r.Check && bad == null) todo.Add(r);
                        string s = r.Done ? "바꿨어요" : r.Locked ? "보호 폴더라 못 바꿔요" : r.Why != null ? r.Why : bad != null ? bad : r.Linked ? "엑셀이 연결해 써요" : r.Twin ? "내용이 같은 파일이 있어요" : r.Unknown ? "내용을 못 견줬어요" : r.Edited ? "직접 고쳤어요" : mode == 1 && r.Heading == null && r.NoTitle != null ? "제목을 못 읽었어요" : "";
                        if (!Equals(x.Cells[0].Value, r.Check)) x.Cells[0].Value = r.Check; Put(x.Cells[4], r.Name); Put(x.Cells[5], s); string tip = r.Linked ? "이름을 바꾸면 그 엑셀의 연결이 끊겨요. 그래도 바꾸려면 직접 체크하세요." : s; if (x.Cells[5].ToolTipText != tip) x.Cells[5].ToolTipText = tip; bool shut = r.Done || r.Locked; if (x.Cells[4].ReadOnly != shut) x.Cells[0].ReadOnly = x.Cells[4].ReadOnly = shut; Color ink = r.Done || !r.Check ? Theme.Muted : Theme.Text; if (x.DefaultCellStyle.ForeColor != ink) x.DefaultCellStyle.ForeColor = ink;
                    }
                    grid.RefreshEdit(); go.Text = todo.Count == 0 ? "바꾸기" : todo.Count + "개 바꾸기"; go.Enabled = todo.Count > 0 && !moving && !busy; pick.Text = shown.Any(r => r.Check) ? "모두 풀기" : "모두 고르기"; pick.Enabled = !moving && shown.Any(r => !r.Done && !r.Locked); if (busy) return;
                    var parts = new List<string>(); int n = shown.Select(r => r.G).Distinct().Count(); parts.Add(n > 0 ? n.ToString("N0") + "묶음을 찾았어요" : res.Stopped ? "멈췄어요" : "이름은 같은데 내용이 다른 문서가 없어요"); if (res.Stopped && n > 0) parts.Add("멈춘 데까지만"); if (res.Cut) parts.Add("파일이 많아 " + Twins.Limit.ToString("N0") + "개까지만 봤어요"); if (res.Unknown > 0) parts.Add("못 견준 파일 " + res.Unknown + "개"); if (res.Denied > 0) parts.Add("못 연 폴더 " + res.Denied + "개"); if (res.Links > 0) parts.Add("연결된 폴더 " + res.Links + "개는 안 봤어요"); if (warn.Length > 0) parts.Add(warn); info.Text = string.Join(" · ", parts.ToArray());
                }
                finally { building = false; }
            }
            void PaintCell(object s, DataGridViewCellPaintingEventArgs e)
            {
                if (e.RowIndex < 0) return; var tag = grid.Rows[e.RowIndex].Tag; var g = tag as Group; var r = tag as Row; const TextFormatFlags flat = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;
                if (g != null)
                {
                    e.Handled = true; var row = grid.GetRowDisplayRectangle(e.RowIndex, false); using (var b = new SolidBrush(e.CellStyle.BackColor)) e.Graphics.FillRectangle(b, e.CellBounds); using (var p = new Pen(Theme.Divider)) e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
                    using (var f = new Font(grid.Font, FontStyle.Bold)) { var was = e.Graphics.Save(); e.Graphics.SetClip(e.CellBounds); TextRenderer.DrawText(e.Graphics, g.Name + "  ·  이름이 같은 파일 " + g.Rows.Count + "개", f, new Rectangle(row.X + (int)(10 * Theme.Dpi), row.Y, row.Width - 16, row.Height), Theme.Text, flat | TextFormatFlags.EndEllipsis); e.Graphics.Restore(was); } return;
                }
                if (r == null || e.ColumnIndex != 4 || r.Done || r.Edited || !r.Check || string.IsNullOrEmpty(r.Tail) || !r.New.EndsWith(r.Tail)) return;      // 붙인 말만 강조색으로
                e.Paint(e.ClipBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground); e.Handled = true; var at = new Rectangle(e.CellBounds.X + (int)(4 * Theme.Dpi), e.CellBounds.Y, e.CellBounds.Width - (int)(8 * Theme.Dpi), e.CellBounds.Height); var kept = e.Graphics.Save(); e.Graphics.SetClip(at);
                using (var bold = new Font(grid.Font, FontStyle.Bold)) foreach (var t in new[] { new { T = r.New.Substring(0, r.New.Length - r.Tail.Length), F = grid.Font, C = Theme.Text }, new { T = r.Tail, F = bold, C = Theme.Mix(Theme.Text, Theme.Accent, 0.75) }, new { T = r.Ext, F = grid.Font, C = Theme.Text } }) { if (at.Width <= 0) break; TextRenderer.DrawText(e.Graphics, t.T, t.F, at, t.C, flat | TextFormatFlags.EndEllipsis); int w = TextRenderer.MeasureText(e.Graphics, t.T, t.F, new Size(9999, 99), flat).Width; at.X += w; at.Width -= w; }
                e.Graphics.Restore(kept);
            }
            void Show(Row r)
            {
                if (r == null) return; string p = r.F.Path; if (!File.Exists(p)) { r.Check = false; r.Why = "그새 없어졌어요"; Look(); return; } View.Try(Title + " 보기", () => Side.Show(from, Path.GetDirectoryName(p), p));
            }

            // ───────────── 바꾸기 ─────────────
            void Send()
            {
                grid.EndEdit(); Plan(); Look(); var list = todo.ToList(); if (list.Count == 0 || moving || busy) return; bool book = list.Any(r => r.Ext.StartsWith(".xls", StringComparison.OrdinalIgnoreCase)); int linked = list.Count(r => r.Linked);
                if (Box(this, list.Count + "개의 이름을 바꿀까요?\n내용은 그대로예요. 칸칸 목록에서 Ctrl+Z를 누르면 되돌릴 수 있어요." + (linked > 0 ? "\n\n※ " + linked + "개는 다른 엑셀이 연결해 쓰고 있어서, 바꾸면 그 연결이 끊겨요." : "") + (book ? "\n\n※ 이 폴더 밖의 엑셀" + (res.Blind > 0 ? "과, 이 폴더에서 못 읽은 엑셀 " + res.Blind + "개" : "") + "에서 연결해 쓰는지는 확인하지 못했어요." : ""), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                var rb = Live.Kind("RenameBatch"); string why = View.Call(rb, "ProtectReason", (IEnumerable<string>)list.Select(r => r.F.Path).ToArray()) as string; if (!string.IsNullOrEmpty(why)) { Box(this, why, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                foreach (var r in list)
                {      // 눌린 순간 다시 본다: 그새 바뀌었거나 열려 있는 파일은 건너뛴다
                    if (!File.Exists(r.F.Path)) r.Why = "그새 없어졌어요"; else if (!r.F.Still) r.Why = "그새 바뀌었어요"; else if (!string.Equals(r.Name, r.F.Name, StringComparison.OrdinalIgnoreCase) && (File.Exists(Path.Combine(r.Dir, r.Name)) || Directory.Exists(Path.Combine(r.Dir, r.Name)))) r.Why = "그 폴더에 같은 이름이 있어요";
                    else try { using (new FileStream(r.F.Path, FileMode.Open, FileAccess.Read, FileShare.None)) { } } catch (IOException) { r.Why = "열려 있어요 · 닫고 다시"; } catch (UnauthorizedAccessException) { r.Why = "바꿀 권한이 없어요"; }
                    if (r.Why != null) r.Check = false;
                }
                int skip = list.RemoveAll(r => r.Why != null); if (list.Count == 0) { Look(); Box(this, "아무것도 바꾸지 않았어요.\n이유는 표의 '상태'에 있어요.", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                var pt = Live.Kind("RenamePlan"); var plans = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(pt)); foreach (var r in list) { var p = Activator.CreateInstance(pt); View.Set(p, "Old", r.F.Path); View.Set(p, "NewPath", Path.Combine(r.Dir, r.Name)); View.Set(p, "OldName", r.F.Name); View.Set(p, "NewName", r.Name); plans.Add(p); }
                var exec = rb.GetMethods(View.All).First(m => m.Name == "Execute" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(Action<int, int>));
                moving = true; go.Enabled = pick.Enabled = close.Enabled = grid.Enabled = false; foreach (var c in chips) c.Enabled = false; info.Text = "바꾸는 중…";
                ThreadPool.QueueUserWorkItem(delegate { object got = null; string err = null; try { got = exec.Invoke(null, new object[] { plans, null }); } catch (Exception e) { err = (e.InnerException ?? e).Message; } try { BeginInvoke((Action)(() => Finish(got, err, list, skip))); } catch (InvalidOperationException) { } });
            }
            void Finish(object got, string err, List<Row> list, int skip)
            {
                string msg = null; bool fine = false; try
                {
                var ops = Live.Kind("FileOps"); object before = View.Get(ops, "LatestUndo"); string said = got == null ? null : (string)View.Call(Live.Kind("RenameDialog"), "RunMessage", got); object after = View.Get(ops, "LatestUndo"); bool back = after != null && after != before;      /* RunMessage 가 Ctrl+Z 에도 넣어 준다(UndoFix) */
                bool ok = got != null && (bool)View.Get(got, "Ok"); int done = 0; if (ok) foreach (var r in list)
                    {
                        string to = Path.Combine(r.Dir, r.Name); r.Check = false; if (!File.Exists(to) || (File.Exists(r.F.Path) && !string.Equals(to, r.F.Path, StringComparison.OrdinalIgnoreCase))) { r.Why = "그새 바뀌어 건너뛰었어요"; skip++; continue; }
                        res.Names[r.Dir].Remove(r.F.Name); res.Names[r.Dir].Add(r.Name); r.F.Path = to; r.Done = true; done++;
                    }
                fine = ok && skip == 0; msg = ok ? done + "개의 이름을 바꿨어요." + (back ? "\n되돌리려면 칸칸 목록에서 Ctrl+Z를 누르세요." : "") + (skip > 0 ? "\n" + skip + "개는 열려 있거나 그새 바뀌는 등의 이유로 그대로 뒀어요. 이유는 표의 '상태'에 있어요." : "") : got == null ? "아무것도 바꾸지 않았어요.\n이유: " + err : said;
                }
                catch (Exception e) { View.Log(Title + " 끝내기: " + e); msg = "이름을 바꾼 뒤 화면을 고치다가 문제가 생겼어요. 이 창을 닫고 파일 이름을 확인해 주세요."; }
                moving = false; close.Enabled = grid.Enabled = true; foreach (var c in chips) c.Enabled = true; Look(); Box(this, msg, MessageBoxButtons.OK, fine ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }

            // ── 시험 ──
            public string Dump() { return "바쁨=" + busy + moving + " 아래=" + info.Text + " 단추=" + go.Text + "/" + go.Enabled + " " + pick.Text + " 알림=" + lastBox.Replace("\n", " / ") + "\r\n" + string.Join("\r\n", grid.Rows.Cast<DataGridViewRow>().Select(x => { var r = x.Tag as Row; return r == null ? "   ■ " + ((Group)x.Tag).Name : "      " + (r.Check ? "[x] " : "[ ] ") + r.F.Name + " | " + r.F.Place + " | " + r.Name + " | " + x.Cells[5].Value; }).ToArray()); }
            DataGridViewRow At(string a) { var q = a.Split('|'); return grid.Rows.Cast<DataGridViewRow>().First(x => x.Tag is Row && ((Row)x.Tag).F.Name == q[0] && ((Row)x.Tag).F.Place == q[1]); }
            public void Tick(string a) { var x = At(a); x.Cells[0].Value = !((Row)x.Tag).Check; }
            public void Type(string a) { At(a).Cells[4].Value = a.Split('|')[2]; }
            public void Press(string what) { if (what == "send") Send(); else if (what == "stop") stop.PerformClick(); else PickAll(); }
            public void Mode(int m) { chips[m].PerformClick(); }
            public void Seen(string a) { Show((Row)At(a).Tag); }
        }
        // same open 폴더 | dump | tick 이름*곳 | type 이름*곳*새이름 | mode 번호 | pick | send | stop | show 이름*곳 | size 너비x높이 | shot 이름 | undo | close
        public static string Test(string arg)
        {
            var w = arg.Split(new[] { ' ' }, 2); string a = w.Length > 1 ? w[1] : "", b = a.Replace('*', '|'); quiet = true;
            switch (w[0])
            {
                case "open": Open(a); return a;
                case "tick": cur.Tick(b); return a;
                case "type": cur.Type(b); return a;
                case "show": cur.Seen(b); return a;
                case "mode": cur.Mode(int.Parse(a)); return a;
                case "size": { var q = a.Split('x'); cur.ClientSize = new Size(int.Parse(q[0]), int.Parse(q[1])); return a; }
                case "shot": Shot.TakeAny(cur, a); return a;
                case "undo": return "되돌리기 " + View.Call(Live.Kind("FileOps"), "UndoLast", View.Main, (long?)null);
                case "close": cur.Close(); return a;
                case "dump": return cur.Dump();
                default: cur.Press(w[0]); return w[0];
            }
        }
    }
}
