// v1.31.0 폴더별 서류표(구상 4): 사업 모음 폴더에서 [서류표]를 켜면 줄은 사업, 칸은 서류인 표로 보인다.
//  - 있으면 그 파일의 날짜, 없으면 [없음]. 파일 이름에 사람이 정한 말이 들어 있는지로만 찾는다(그렇다고 화면에 적어 둔다).
//  - 다 읽지 못한 사업(못 읽은 폴더·너무 많은 파일)은 없다고 하지 않고 [확인 안 됨]으로 보인다.
//  - 볼 서류는 모음마다 data\doctable.txt 에 적는다(모음 경로|서류|서류…). 쉼표로 나눈 말은 같은 서류의 다른 이름.
//  끄기: data\kankanview.txt 에 doctable=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    static class DocTable
    {
        const int Limit = 20000;
        sealed class Rec { public string Path, Norm; public DateTime At; }
        sealed class Proj { public string Name; public List<Rec> Files; public bool Whole; public Dictionary<string, Rec> Hits = new Dictionary<string, Rec>(); }      // Hits: 서류마다 찾아 둔 것(그릴 때마다 다시 찾지 않게)
        sealed class Table
        {
            public Live.Rows R; public bool On; public string Hub; public Panel Box; public Grid G; public Label Note; public List<Proj> Rows = new List<Proj>(); public List<string> Docs = new List<string>();
            public int Run, Done, Total; public bool Busy, Dirty; public DateTime Ended;
        }
        sealed class Grid : DataGridView { public Grid() { DoubleBuffered = true; } }
        static readonly ConditionalWeakTable<object, Table> tables = new ConditionalWeakTable<object, Table>();
        static Dictionary<string, List<string>> docs; static bool ready;
        public static bool Enabled { get { return ready && Prefs.On("doctable"); } }
        static string FileOf { get { return Path.Combine(View.DataDir, "doctable.txt"); } }

        public static void Install()
        {
            if (!Prefs.On("doctable")) return; ready = true; Live.RowsCame += Menu; Hubs.Came += hub => { foreach (var r in Live.All.ToList()) { var t = Of(r); if (t != null && t.On && Hubs.Same(t.Hub, hub)) t.Dirty = true; } };
            View.Main.Activated += (s, e) => { foreach (var r in Live.All.ToList()) { var t = Of(r); if (t != null && t.On && (DateTime.Now - t.Ended).TotalSeconds > 30) t.Dirty = true; } };
        }
        static Table Of(Live.Rows r) { Table t; return tables.TryGetValue(r.Box, out t) ? t : null; }
        public static bool Showing(Live.Rows r) { var t = Of(r); return t != null && t.On && t.Box.Visible; }

        // ── 볼 서류 적어 두기 ──
        static List<string> DocsOf(string hub)
        {
            if (docs == null)
            {
                docs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in SafeFile.LinesOrMark(FileOf, 1500) ?? new string[0]) { var p = line.Split('|'); if (p.Length > 1) docs[Hubs.Trim(p[0])] = p.Skip(1).Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); }
            }
            List<string> l; return docs.TryGetValue(Hubs.Trim(hub), out l) ? l : new List<string>();
        }
        static void Keep(string hub, List<string> list)
        {
            DocsOf(hub); docs[Hubs.Trim(hub)] = list; View.Try("서류표 저장", () => SafeFile.Write(FileOf, SafeFile.Bytes(docs.Where(d => d.Value.Count > 0).Select(d => d.Key + "|" + string.Join("|", d.Value.ToArray())).ToList(), true)));
        }
        static List<string> Clean(string text) { return text.Split('\n').Select(x => x.Replace("|", " ").Trim().Trim(',').Trim()).Where(x => x.Split(',').Any(w => Norm(w).Length > 0)).Distinct().Take(30).ToList(); }
        static string Norm(string s) { return Regex.Replace(s.Normalize(NormalizationForm.FormC).ToLowerInvariant(), @"[\s_\-.]+", ""); }

        // ── 켜기·끄기 ──
        public static void Toggle(Live.Rows r) { if (Showing(r)) Close(r); else Show(r); }
        static void Close(Live.Rows r) { bool was = Showing(r); Hide(r); if (!was) return; Deep.Recount(r); View.Call(r.Host, "RefreshView"); }
        public static void Hide(Live.Rows r) { var t = Of(r); if (t == null || !t.On) return; t.On = false; t.Run++; t.Busy = false; t.Box.Visible = false; }
        static void Show(Live.Rows r)
        {
            string hub = View.Get(r.Box, "currentFolder") as string; if (!Enabled || !Hubs.Is(hub)) return; Deep.Off(r); r.List.SelectedIndices.Clear(); var t = Of(r); if (t == null) { t = Build(r); tables.Add(r.Box, t); }
            if (!Hubs.Same(t.Hub, hub)) { t.Rows.Clear(); t.Hub = hub; } t.On = true; t.Docs = DocsOf(hub); Skin(t); Columns(t); Fit(t); t.Box.Visible = true; t.Box.BringToFront(); Scan(t); t.G.Focus(); if (t.Docs.Count == 0) View.Main.BeginInvoke((Action)(() => View.Try("서류 정하기", () => Ask(t))));
        }
        // 0.3초마다: 모음 폴더로 돌아오면 다시 보이고, 다른 폴더에서는 숨는다
        public static void Look()
        {
            foreach (var r in Live.All.ToList())
            {
                var t = Of(r); if (t == null || !t.On || r.Box.IsDisposed) continue; if (!Enabled || !Hubs.Is(t.Hub)) { Close(r); continue; }
                bool here = Hubs.Same(View.Get(r.Box, "currentFolder") as string, t.Hub); if (t.Box.Visible != here && (here || t.Box.Parent.Visible)) { t.Box.Visible = here; if (here) { Skin(t); t.Box.BringToFront(); t.Dirty = true; } }
                if (!here) { if (t.Busy) { t.Run++; t.Busy = false; t.Dirty = true; } continue; } Fit(t); if (t.Dirty && !t.Busy) Scan(t); Deep.Recount(r);
            }
        }
        public static void Reloaded(Live.Rows r) { var t = Of(r); if (t != null && t.On) t.Dirty = true; }

        // ── 뒤에서 읽기: 사업 하나를 다 읽을 때마다 그 줄을 채운다 ──
        static void Scan(Table t)
        {
            var names = Hubs.Names(t.Hub); if (names == null) { t.Dirty = true; return; } t.Dirty = false; int run = ++t.Run; string hub = t.Hub; var want = t.Docs.ToList(); var todo = names.ToList(); t.Busy = true; t.Done = 0; t.Total = todo.Count;
            var old = t.Rows.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase); t.Rows = todo.Select(n => old.ContainsKey(n) ? old[n] : new Proj { Name = n }).ToList(); Fill(t);
            new Thread(() =>
            {
                foreach (string n in todo)
                {
                    if (t.Run != run) return; List<Rec> files = null; bool whole = false;
                    try { var g = Walker.Files(Path.Combine(hub, n), Limit, () => t.Run != run, null); whole = g.Whole; files = g.Files.Where(f => !f.Name.StartsWith("~$")).Select(f => new Rec { Path = f.FullName, Norm = Norm(Path.GetFileNameWithoutExtension(f.Name)), At = f.LastWriteTime }).ToList(); } catch (Exception e) { View.Log("서류표 읽기: " + e); files = new List<Rec>(); }
                    var fresh = new Proj { Name = n, Files = files, Whole = whole }; foreach (string d in want) Find(fresh, d);
                    string name = n; try { View.Main.BeginInvoke((Action)(() => View.Try("서류표", () => { if (t.Run != run || t.R.Box.IsDisposed) return; var p = t.Rows.FirstOrDefault(x => x.Name == name); if (p != null) { p.Hits = fresh.Hits; p.Files = files; p.Whole = whole; } if (++t.Done == t.Total) { t.Busy = false; t.Ended = DateTime.Now; } t.G.Invalidate(); Deep.Recount(t.R); }))); } catch (InvalidOperationException) { return; }
                }
                if (todo.Count == 0) try { View.Main.BeginInvoke((Action)(() => { if (t.Run == run) { t.Busy = false; t.Ended = DateTime.Now; } })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "KanKanView.table" }.Start();
        }
        // 그 서류로 보이는 파일 가운데 가장 최근 것
        static Rec Find(Proj p, string doc)
        {
            if (p.Files == null) return null; Rec best = null; if (p.Hits.TryGetValue(doc, out best)) return best; foreach (string w in doc.Split(',')) { string k = Norm(w); if (k.Length == 0) continue; foreach (var f in p.Files) if (f.Norm.Contains(k) && (best == null || f.At > best.At)) best = f; } p.Hits[doc] = best; return best;
        }
        public static string Words(Live.Rows r)
        {
            var t = Of(r); if (t == null || !t.On || !t.Box.Visible || !Hubs.Same(View.Get(r.Box, "currentFolder") as string, t.Hub)) return null; if (t.Docs.Count == 0) return "사업 " + t.Rows.Count + "개 · 볼 서류를 정해 주세요";
            int none = 0, maybe = 0; foreach (var p in t.Rows) foreach (string d in t.Docs) if (p.Files != null && Find(p, d) == null) { if (p.Whole) none++; else maybe++; }
            return "사업 " + t.Rows.Count + "개 · 없는 서류 " + none + "개" + (maybe > 0 ? " · 확인 안 됨 " + maybe + "개" : "") + (t.Busy ? " · 읽는 중 " + t.Done + "/" + t.Total : "");
        }

        // ── 표 ──
        static Table Build(Live.Rows r)
        {
            var t = new Table { R = r, Box = new Panel { Visible = false }, G = new Grid(), Note = new Label() }; var g = t.G; float k = Theme.Dpi;
            g.Dock = DockStyle.Fill; g.AllowUserToAddRows = g.AllowUserToDeleteRows = g.AllowUserToResizeRows = g.AllowUserToOrderColumns = false; g.RowHeadersVisible = false; g.SelectionMode = DataGridViewSelectionMode.CellSelect; g.MultiSelect = false; g.ReadOnly = true; g.BorderStyle = BorderStyle.None; g.EnableHeadersVisualStyles = false;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None; g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; g.ColumnHeadersHeight = (int)(30 * k); g.RowTemplate.Height = (int)(30 * k); g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None; g.StandardTab = true; g.AccessibleName = "서류표";
            t.Note.Dock = DockStyle.Bottom; t.Note.Height = (int)(24 * k); t.Note.TextAlign = ContentAlignment.MiddleLeft; t.Note.AutoEllipsis = true; t.Note.Padding = new Padding(6, 0, 6, 0); t.Note.Text = "파일 이름으로만 찾아요. 이름이 다르면 [없음]으로 보여요 · 칸을 누르면 옆 칸에 보여요";
            t.Box.Controls.Add(g); t.Box.Controls.Add(t.Note); r.Box.Controls.Add(t.Box);
            g.CellPainting += (s, e) => { try { Paint(t, e); } catch (Exception x) { View.Log("서류표 그리기: " + x.Message); } };
            g.CellMouseClick += (s, e) => { if (e.Button == MouseButtons.Left) View.Try("서류표", () => { if (e.RowIndex < 0) { if (e.ColumnIndex > 0) Ask(t); } else Open(t, e.RowIndex, e.ColumnIndex); }); };
            g.CellMouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left && e.RowIndex >= 0 && e.ColumnIndex == 0) View.Try("서류표", () => View.Call(r.Pane, "OpenFolder", Path.Combine(t.Hub, ((Proj)g.Rows[e.RowIndex].Tag).Name), false)); };
            g.MouseDown += (s, e) => View.Call(View.Main, "SetActive", r.Pane, false); g.CellMouseEnter += (s, e) => g.Cursor = e.ColumnIndex > 0 || e.RowIndex >= 0 ? Cursors.Hand : Cursors.Default;
            g.CellToolTipTextNeeded += (s, e) => { if (e.RowIndex < 0 || e.ColumnIndex < 1 || e.ColumnIndex > t.Docs.Count) return; var p = (Proj)g.Rows[e.RowIndex].Tag; var f = Find(p, t.Docs[e.ColumnIndex - 1]); e.ToolTipText = f != null ? f.Path.Substring(Path.Combine(t.Hub, p.Name).Length + 1) + "\n" + f.At.ToString("yyyy-MM-dd HH:mm") : p.Files != null && !p.Whole ? "이 사업은 파일을 다 읽지 못했어요" : ""; };
            g.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && g.CurrentCell != null) { e.Handled = true; View.Try("서류표", () => Open(t, g.CurrentCell.RowIndex, g.CurrentCell.ColumnIndex)); } else if (e.KeyCode == Keys.F5) { e.Handled = true; t.Dirty = true; } else if (e.KeyCode == Keys.Back) { e.Handled = true; View.Call(r.Host, "Up"); } };
            r.Filter.TextChanged += (s, e) => { if (t.On) View.Try("서류표", () => Fill(t)); }; r.Box.Disposed += (s, e) => { t.On = false; t.Run++; }; return t;
        }
        static void Skin(Table t)
        {
            var g = t.G; g.BackgroundColor = t.Box.BackColor = Theme.Surface; g.GridColor = Theme.Divider; g.Font = t.R.List.Font; var c = g.DefaultCellStyle; c.BackColor = c.SelectionBackColor = Theme.Surface; c.ForeColor = c.SelectionForeColor = Theme.Text; var h = g.ColumnHeadersDefaultCellStyle; h.BackColor = h.SelectionBackColor = Theme.Toolbar; h.ForeColor = h.SelectionForeColor = Theme.Text;
            t.Note.BackColor = Theme.Surface; t.Note.ForeColor = Strip.Ink(Theme.Muted, Theme.Surface); t.Note.Font = Theme.Ui(8.5f, FontStyle.Regular);
        }
        static void Fit(Table t)
        {
            var box = t.R.Box; var list = t.R.List; var hint = (Control)View.Get(box, "hint"); var want = new Rectangle(0, list.Top, box.ClientSize.Width, (hint.Visible ? hint.Top : box.ClientSize.Height) - list.Top); if (t.Box.Bounds != want) t.Box.Bounds = want;
            if (t.G.Columns.Count == 0) return; int k0 = TextRenderer.MeasureText("가", t.G.Font).Width; int docs = t.G.Columns.Cast<DataGridViewColumn>().Skip(1).Sum(x => x.Width), first = Math.Max(k0 * 9, Math.Min(k0 * 22, want.Width - docs - 20)); if (t.G.Columns[0].Width != first) t.G.Columns[0].Width = first;
        }
        static void Columns(Table t)
        {
            var g = t.G; g.Columns.Clear(); int least = TextRenderer.MeasureText("확인 안 됨", g.Font).Width + 26; g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "사업", Frozen = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            foreach (string d in t.Docs) { string name = d.Split(',')[0].Trim(); g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = name, ToolTipText = "찾는 말: " + d + "\n누르면 볼 서류를 고쳐요", SortMode = DataGridViewColumnSortMode.NotSortable, Resizable = DataGridViewTriState.False, Width = Math.Min(least * 2, Math.Max(least, TextRenderer.MeasureText(name, g.Font).Width + 24)) }); }
            g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "+ 서류", ToolTipText = "볼 서류를 더하거나 고쳐요", SortMode = DataGridViewColumnSortMode.NotSortable, Resizable = DataGridViewTriState.False, Width = TextRenderer.MeasureText("+ 서류", g.Font).Width + 24 }); Fill(t);
        }
        static void Fill(Table t)
        {
            var g = t.G; if (g.Columns.Count == 0) return; string q = t.R.Filter.Text.Trim(); var rows = t.Rows.Where(p => q.Length == 0 || p.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            if (g.Rows.Count == rows.Count && g.Rows.Cast<DataGridViewRow>().Select(x => ((Proj)x.Tag).Name).SequenceEqual(rows.Select(x => x.Name))) { for (int i = 0; i < rows.Count; i++) g.Rows[i].Tag = rows[i]; g.Invalidate(); return; }
            int top = g.FirstDisplayedScrollingRowIndex; g.Rows.Clear(); foreach (var p in rows) { int i = g.Rows.Add(); g.Rows[i].Tag = p; g.Rows[i].Cells[0].Value = p.Name; } if (top > 0 && top < g.Rows.Count) g.FirstDisplayedScrollingRowIndex = top;
        }
        static void Paint(Table t, DataGridViewCellPaintingEventArgs e)
        {
            var g = e.Graphics; int c = e.ColumnIndex; if (c < 0) return; var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix; var font = t.G.Font; Color back = e.RowIndex < 0 ? Theme.Toolbar : e.RowIndex % 2 == 1 ? Theme.Mix(Theme.Surface, Theme.Text, 0.03) : Theme.Surface; bool now = e.RowIndex >= 0 && t.G.Focused && t.G.CurrentCell != null && t.G.CurrentCell.RowIndex == e.RowIndex && t.G.CurrentCell.ColumnIndex == c;
            using (var b = new SolidBrush(back)) g.FillRectangle(b, e.CellBounds); using (var pen = new Pen(Theme.Divider)) g.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1); e.Handled = true; var r = e.CellBounds;
            if (c == 0 || e.RowIndex < 0) { string s = e.RowIndex < 0 ? t.G.Columns[c].HeaderText : ((Proj)t.G.Rows[e.RowIndex].Tag).Name; bool add = e.RowIndex < 0 && c == t.G.Columns.Count - 1; TextRenderer.DrawText(g, s, font, new Rectangle(r.X + 8, r.Y, r.Width - 12, r.Height), add ? Strip.Ink(Theme.Accent, back) : Theme.Text, flags | (c == 0 ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter)); if (now) Ring(g, r); return; }
            if (c > t.Docs.Count) { if (now) Ring(g, r); return; } var p = (Proj)t.G.Rows[e.RowIndex].Tag; var f = Find(p, t.Docs[c - 1]); string text = f != null ? f.At.ToString(f.At.Year == DateTime.Now.Year ? "MM-dd" : "yy-MM-dd") : p.Files == null ? "…" : p.Whole ? "없음" : "확인 안 됨";
            if (p.Files == null) { TextRenderer.DrawText(g, text, font, r, Theme.Muted, flags | TextFormatFlags.HorizontalCenter); return; }
            int w = Math.Min(r.Width - 10, TextRenderer.MeasureText(text, font).Width + 14), h = Math.Min(r.Height - 7, font.Height + 6); var box = new RectangleF(r.X + (r.Width - w) / 2 + 0.5f, r.Y + (r.Height - 1 - h) / 2 + 0.5f, w - 1, h - 1); var smooth = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; Color ink;
            using (var path = Theme.Round(box, 5))
            {
                if (f != null) { Color face = Theme.Mix(back, Theme.Text, 0.10); using (var b = new SolidBrush(face)) g.FillPath(b, path); ink = Strip.Ink(Theme.Text, face); }
                else { Color line = p.Whole ? Theme.Dark ? Color.FromArgb(0xFF, 0xB8, 0x70) : Color.FromArgb(0xB4, 0x55, 0x09) : Theme.Muted; using (var pen = new Pen(line) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawPath(pen, path); ink = Strip.Ink(line, back); }
            }
            g.SmoothingMode = smooth; TextRenderer.DrawText(g, text, font, Rectangle.Round(box), ink, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding); if (now) Ring(g, r);
        }
        static void Ring(Graphics g, Rectangle r) { using (var p = new Pen(Theme.Accent)) g.DrawRectangle(p, r.X, r.Y, r.Width - 2, r.Height - 2); }
        static void Open(Table t, int row, int col)
        {
            if (row < 0) return; if (col > t.Docs.Count) { Ask(t); return; } var p = (Proj)t.G.Rows[row].Tag; string dir = Path.Combine(t.Hub, p.Name); var f = col < 1 ? null : Find(p, t.Docs[col - 1]);
            if (f != null) Side.Show(t.R.Pane, Path.GetDirectoryName(f.Path), f.Path); else Side.Show(t.R.Pane, dir, null);
        }

        // ── 볼 서류 정하는 창 ──
        static Pick cur;
        static void Ask(Table t)
        {
            if (cur != null) return; using (cur = new Pick(t.Docs)) try { if (cur.ShowDialog(View.Main) != DialogResult.OK) return; Keep(t.Hub, cur.Result); foreach (var r in Live.All.ToList()) { var o = Of(r); if (o != null && Hubs.Same(o.Hub, t.Hub)) { o.Docs = cur.Result; Columns(o); Fit(o); Deep.Recount(r); } } } finally { cur = null; }
        }
        sealed class Pick : Form
        {
            readonly TextBox text = new TextBox(); public readonly Button Ok = new TitleName.AccentButton(); public List<string> Result { get { return Clean(text.Text); } } public TextBox Box { get { return text; } }
            public Pick(List<string> now)
            {
                float k = Theme.Dpi; Func<double, int> u = v => (int)Math.Round(v * k); Text = "서류표에서 볼 서류"; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(u(380), u(320)); Font = Theme.Ui(9.5f, FontStyle.Regular); BackColor = Theme.Surface; ForeColor = Theme.Text;
                Controls.Add(new Label { Text = "한 줄에 서류 하나씩 적어 주세요", Font = Theme.Ui(11f, FontStyle.Bold), Left = u(16), Top = u(12), Width = u(348), Height = u(26), TextAlign = ContentAlignment.MiddleLeft }); Controls.Add(new Label { Text = "같은 서류를 다르게 부르면 쉼표로 이어요.\n예: 착공계, 착공신고서", ForeColor = Strip.Ink(Theme.Muted, Theme.Surface), Left = u(16), Top = u(40), Width = u(348), Height = u(40) });
                text.Multiline = true; text.AcceptsReturn = true; text.ScrollBars = ScrollBars.Vertical; text.SetBounds(u(16), u(86), u(348), u(176)); text.BackColor = Theme.Field; text.ForeColor = Theme.Text; text.BorderStyle = BorderStyle.FixedSingle; text.Text = string.Join("\r\n", now.ToArray()) + (now.Count > 0 ? "\r\n" : ""); text.AccessibleName = "볼 서류";
                var no = new Button { Text = "취소", DialogResult = DialogResult.Cancel }; Ok.Text = "저장"; Ok.DialogResult = DialogResult.OK; Ok.SetBounds(u(196), u(276), u(80), u(32)); no.SetBounds(u(284), u(276), u(80), u(32)); foreach (var b in new[] { Ok, no }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Divider; }
                Controls.AddRange(new Control[] { text, Ok, no }); CancelButton = no; Shown += (s, e) => { text.Focus(); text.Select(text.TextLength, 0); };
            }
        }

        static void Menu(Live.Rows r)
        {
            var menu = r.List.ContextMenuStrip; if (menu == null) return; var add = new ToolStripMenuItem("서류표로 보기") { Visible = false }; add.Click += (s, e) => View.Try("서류표", () => Toggle(r)); menu.Items.Add(add);
            menu.Opening += (s, e) => { try { add.Visible = Enabled && Hubs.Is(View.Get(r.Box, "currentFolder") as string); } catch (Exception) { add.Visible = false; } };
        }

        // 시험: table docs 경로|서류|서류 | table toggle 칸 | table state 칸 | table click 칸 줄 칸번호 | table ask 칸 | table type 글*글 | table shot 이름 | table save
        public static string Test(string arg)
        {
            var w = arg.Split(new[] { ' ' }, 2); string a = w.Length > 1 ? w[1] : ""; if (w[0] == "docs") { var p = a.Split('|'); Keep(p[0], p.Skip(1).ToList()); return a; } if (w[0] == "type") { cur.Box.Text = a.Replace("*", "\r\n"); return a; } if (w[0] == "shot") { Shot.TakeAny(cur, a); return a; } if (w[0] == "save") { var c = cur; View.Main.BeginInvoke((Action)(() => c.Ok.PerformClick())); return "저장"; }
            var n = a.Split(' ').Select(int.Parse).ToArray(); var row = Live.All.First(x => x.Host == Live.Current(Probe.PaneAt(n[0]))); if (w[0] == "toggle") { Toggle(row); return arg; } var t = Of(row); if (t == null) return "표 없음"; if (w[0] == "click") { Open(t, n[1], n[2]); return arg; } if (w[0] == "ask") { View.Main.BeginInvoke((Action)(() => Ask(t))); return arg; }
            return "켬=" + t.On + " 보임=" + t.Box.Visible + " 읽는중=" + t.Busy + " " + t.Box.Bounds + " 아래=" + ((Control)View.Get(row.Box, "hint")).Text + "\r\n" + string.Join("\r\n", t.G.Rows.Cast<DataGridViewRow>().Select(x => (Proj)x.Tag).Select(p => "   " + p.Name + " : " + string.Join(" | ", t.Docs.Select(d => { var f = Find(p, d); return f == null ? (p.Files == null ? "…" : p.Whole ? "없음" : "확인안됨") : f.At.ToString("MM-dd") + " " + Path.GetFileName(f.Path); }).ToArray())).ToArray());
        }
    }
}
