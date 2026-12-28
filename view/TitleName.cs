// 속 제목으로 이름 짓기(T · item 1013): 문서 속 제목을 읽어 새 이름을 표로 제안한다. [바꾸기]를 누르기 전에는 아무것도 바뀌지 않는다.
//  확장자와 문서 내용은 그대로이고, 읽은 글은 저장하거나 밖으로 보내지 않는다. 이름 바꾸기는 본체의 바꾸기 엔진(RenameBatch.Execute: 기록·되돌리기 포함)을 그대로 쓴다.
//  되돌리기(롤백): 이 파일과 Core.cs 의 Try("TitleName"...) 한 줄을 빼면 된다(커밋 하나로 되돌려도 됨).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

namespace KanKanView
{
    static class TitleName
    {
        // 읽는 종류: 코드로 확인한 것만(pdf 는 줄바꿈이 없어 제목을 가를 수 없어 뺐다)
        static readonly HashSet<string> Kinds = new HashSet<string>(new[] { "hwp", "hwpx", "docx", "docm", "txt", "xlsx", "xlsm" });
        static readonly Regex NoMeaning = new Regex(@"^(?:문서\s?\d*|새 문서(?:\s?\(\d+\))?|제목\s?없음(?:\s?\(?\d+\)?)?|빈 문서\s?\d*|한글\s?\d*|document\s?\(?\d*\)?|doc\s?\d+|untitled\s?\(?\d*\)?|통합 문서\s?\d*|book\s?\d+|download\s?\(?\d*\)?|scan\s?\d+|새 텍스트 문서(?:\s?\(\d+\))?|새 excel 통합 문서(?:\s?\(\d+\))?|[\d\s._\-()]+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static bool Quiet; internal static string LastBox = ""; static Dlg Cur;       // 시험용: 창을 안 띄우고 '예'로 답한다
        static DialogResult Box(IWin32Window o, string text, string cap, MessageBoxButtons b = MessageBoxButtons.OK, MessageBoxIcon i = MessageBoxIcon.None, MessageBoxDefaultButton d = MessageBoxDefaultButton.Button1)
        { if (Quiet) { LastBox = text; return b == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK; } return MessageBox.Show(o, text, cap, b, i, d); }
        public static string TestShow(string[] files) { Quiet = true; Cur = new Dlg(files); Cur.Show(View.Main); return "열었어요 " + files.Length + "개"; }
        public static string TestSpace(int i) { var g = Cur.Grid; g.CurrentCell = g["n", i]; var m = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); var ke = new KeyEventArgs(Keys.Space); m.Invoke(g, new object[] { ke }); return "handled=" + ke.Handled + " 편집중=" + g.IsCurrentCellInEditMode + " 이름=" + g["n", i].Value; }
        public static void TestSize(int w, int h) { if (Cur != null) { Cur.Size = new Size(w, h); Cur.Refresh(); } }
        // 칸칸이 공통 단추를 모두 같은 모양으로 덮어 그려서, 강조 단추(바꾸기)는 따로 그린다
        internal sealed class AccentButton : Button
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(Theme.Surface); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var rc = new Rectangle(0, 0, Width - 1, Height - 1); Color fill = Enabled ? Theme.Accent : Theme.Field;
                Color ink = Enabled ? (Theme.Accent.GetBrightness() > 0.55f ? Color.Black : Color.White) : Theme.Muted;
                using (var gp = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    int d = (int)(10 * Theme.Dpi); gp.AddArc(rc.X, rc.Y, d, d, 180, 90); gp.AddArc(rc.Right - d, rc.Y, d, d, 270, 90); gp.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90); gp.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90); gp.CloseFigure();
                    using (var br = new SolidBrush(fill)) g.FillPath(br, gp);
                    if (!Enabled) using (var pn = new Pen(Theme.Divider)) g.DrawPath(pn, gp);
                }
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
        public static string TestDump()
        {
            var sb = new StringBuilder(); foreach (DataGridViewRow r in Cur.Grid.Rows) sb.Append((((bool)r.Cells["c"].EditedFormattedValue) ? "[x] " : "[ ] ") + r.Cells["o"].Value + " → " + r.Cells["n"].Value + " · " + r.Cells["s"].Value + " || ");
            return sb + "단추=" + Cur.Go.Text + "/" + Cur.Go.Enabled + " 색=" + Cur.Go.BackColor + "(바탕 " + Theme.Accent + ")" + " 알림=" + LastBox.Replace("\n", " ");
        }
        public static void TestEdit(int i, string text) { Cur.Grid["n", i].Value = text; }
        public static void TestCheck(int i, bool v) { Cur.Grid["c", i].Value = v; }
        public static void TestGo() { Cur.RunNow(); }
        public static void TestClose() { if (Cur != null) { Cur.Close(); Cur = null; } Quiet = false; }

        public static void Install()
        {
            string body = (string)View.Call(Live.Kind("L"), "T", "이름 한꺼번에 바꾸기…"), mine = "속 제목으로 이름 짓기…";
            Live.RowsCame += r =>
            {
                var menu = r.List.ContextMenuStrip; if (menu == null || menu.Items.Cast<ToolStripItem>().Any(i => i.Text == mine)) return;
                var at = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == body); if (at == null) return;
                var add = new ToolStripMenuItem(mine) { Visible = false };
                add.Click += (s, e) => { var sel = (string[])View.Call(r.Box, "SelectedPaths"); if (CanRead(sel)) Open(sel); };
                menu.Items.Insert(menu.Items.IndexOf(at) + 1, add);
                menu.Opening += (s, e) => { try { var sel = (string[])View.Call(r.Box, "SelectedPaths"); add.Visible = sel.Length > 0 && CanRead(sel); } catch (Exception) { add.Visible = false; } };
            };
        }

        // 한 줄이라도 읽을 수 있는 종류가 있으면 참. 빈 목록이면 이 기능이 있는지만 알려 준다(true)
        public static bool CanRead(string[] paths)
        {
            if (paths == null || paths.Length == 0) return true;
            return paths.Any(p => Kinds.Contains(Path.GetExtension(p).TrimStart('.').ToLowerInvariant()) && File.Exists(p));
        }

        public static void Open(string[] paths)
        {
            View.Try("속 제목으로", () =>
            {
                string why = BlockedReason(paths); if (why != null) { Box(View.Main, why, "속 제목으로 이름 짓기"); return; }
                var files = paths.Where(p => File.Exists(p)).ToArray();
                if (files.Length == 0) { Box(View.Main, "폴더가 아닌 파일을 골라 주세요.", "속 제목으로 이름 짓기"); return; }
                using (var d = new Dlg(files)) d.ShowDialog(View.Main);
            });
        }
        static string BlockedReason(string[] paths)
        {
            try
            {
                var rb = Live.Kind("RenameBatch"); if (rb == null) return "이 칸칸에는 이름 바꾸기 엔진이 없어요.";
                string r = View.Call(rb, "ProtectReason", (IEnumerable<string>)paths) as string; if (!string.IsNullOrEmpty(r)) return r;
                if ((bool)View.Call(rb, "AnyBlocked", new object[] { paths })) return "보호 폴더 안의 파일은 이름을 바꿀 수 없어요.";
            }
            catch (Exception e) { View.Log("속 제목 보호 검사: " + e.Message); return "이름을 바꿔도 되는 곳인지 확인하지 못했어요."; }
            return null;
        }

        // ───────────── 제목 읽기 ─────────────
        public sealed class Found { public string Title, How, Problem; }

        public static Found Read(string path, Func<bool> cancelled)
        {
            var f = new Found();
            try
            {
                var fi = new FileInfo(path);
                if ((fi.Attributes & (FileAttributes)0x00400000) != 0 || (fi.Attributes & (FileAttributes)0x00040000) != 0 || (fi.Attributes & FileAttributes.Offline) != 0) { f.Problem = "아직 이 PC에 없어요"; return f; }      // 읽으면 내려받아지므로 읽지 않는다
                if (fi.Length > 60L * 1024 * 1024) { f.Problem = "파일이 커서 안 읽었어요"; return f; }
                string ext = fi.Extension.TrimStart('.').ToLowerInvariant(); if (!Kinds.Contains(ext)) { f.Problem = "읽을 수 없는 형식이에요"; return f; }
                string text = null;
                if (ext == "xlsx" || ext == "xlsm") text = SheetText(path);
                else
                {
                    var dt = Live.Kind("DocumentText"); var args = new object[] { path, cancelled, null };
                    object st = dt.GetMethod("Read", View.All).Invoke(null, args); text = args[2] as string; if (st.ToString() != "Ok") text = null;
                }
                if (text == null || text.Trim().Length == 0) { f.Problem = "제목을 못 읽었어요"; return f; }
                Pick(text, f); if (f.Title == null) f.Problem = "제목을 못 읽었어요";
            }
            catch (Exception) { f.Problem = "제목을 못 읽었어요"; }
            return f;
        }

        static readonly Regex TitleLine = new Regex(@"^제\s?목\s*[:：\-]?\s*(?<t>.+)$", RegexOptions.Compiled);
        static readonly Regex DateOnly = new Regex(@"^[\d\s.\-/년월일()~:]+$|^\d{4}\s*[.\-/]\s*\d{1,2}\s*[.\-/]\s*\d{1,2}\.?$", RegexOptions.Compiled);
        static readonly Regex PageNo = new Regex(@"^[-–\s]*\d+\s*(?:/\s*\d+)?\s*[-–]?\s*쪽?$|^page\s*\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex Skipped = new Regex(@"^(?:수\s?신|\(경유\)|경유|참\s?조|발\s?신)", RegexOptions.Compiled);
        static readonly Regex Phone = new Regex(@"\d{2,4}[-)\s]\d{3,4}[-\s]\d{4}|전화|팩스|fax|주소|\(우\)|우\s?\d{5}|e-?mail|@\w", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static string Clean(string s) { return Regex.Replace(s.Replace('\u00A0', ' '), @"\s+", " ").Trim(); }
        static int Letters(string s) { int n = 0; foreach (char c in s) if ((c >= '가' && c <= '힣') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) n++; return n; }
        static bool Usable(string s) { return s.Length >= 4 && s.Length <= 60 && Letters(s) >= 2 && !DateOnly.IsMatch(s) && !PageNo.IsMatch(s) && !Skipped.IsMatch(s) && !Phone.IsMatch(s); }

        public static void Pick(string text, Found f)
        {
            var lines = text.Replace("\r", "").Split('\n'); int seen = 0; var first = new List<string>();
            foreach (var raw in lines) { string l = Clean(raw); if (l.Length == 0) continue; first.Add(l); if (++seen >= 40) break; }
            for (int i = 0; i < first.Count && i < 30; i++)
            {
                var m = TitleLine.Match(first[i]); if (!m.Success) continue;
                string t = Clean(m.Groups["t"].Value); if (t.Length >= 2 && t.Length <= 60 && Letters(t) >= 2) { f.Title = t; f.How = "제목 줄에서 읽음"; return; }
            }
            foreach (var l in first) if (Usable(l)) { f.Title = l; f.How = "첫 줄에서 읽음"; return; }
        }

        // 엑셀: 첫 시트를 행 순서로 읽고 글자 칸만 줄로 이어 준다(시트 이름은 쓰지 않는다)
        static string SheetText(string path)
        {
            using (var z = ZipFile.OpenRead(path))
            {
                string[] shared = new string[0]; var ss = z.GetEntry("xl/sharedStrings.xml");
                if (ss != null && ss.Length < 40 * 1024 * 1024)
                    using (var s = ss.Open()) { var d = new XmlDocument { XmlResolver = null }; d.Load(XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit })); shared = d.DocumentElement.ChildNodes.Cast<XmlNode>().Select(n => string.Concat(n.SelectNodes(".//*[local-name()='t']").Cast<XmlNode>().Select(t => t.InnerText))).ToArray(); }
                string sheet = FirstSheet(z); var en = z.GetEntry(sheet); if (en == null || en.Length > 60 * 1024 * 1024) return null;
                var sb = new StringBuilder(); int cells = 0;
                using (var s = en.Open())
                using (var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                {
                    while (r.Read() && cells < 400)
                    {
                        if (r.NodeType != XmlNodeType.Element || r.LocalName != "c") continue;
                        string t = r.GetAttribute("t"); using (var c = r.ReadSubtree())
                        {
                            c.Read(); string v = null, inl = null;
                            while (c.Read()) { if (c.NodeType != XmlNodeType.Element) continue; if (c.LocalName == "v") v = c.ReadElementContentAsString(); else if (c.LocalName == "is") inl = c.ReadInnerXml(); }
                            string txt = null;
                            if (t == "s" && v != null) { int i; if (int.TryParse(v, out i) && i >= 0 && i < shared.Length) txt = shared[i]; }
                            else if (t == "inlineStr" && inl != null) txt = Regex.Replace(inl, "<[^>]+>", "");
                            else if (t == "str") txt = v;
                            if (!string.IsNullOrWhiteSpace(txt)) { sb.Append(txt).Append('\n'); cells++; }
                        }
                    }
                }
                return sb.ToString();
            }
        }
        static string FirstSheet(ZipArchive z)
        {
            try
            {
                var wb = z.GetEntry("xl/workbook.xml"); var rel = z.GetEntry("xl/_rels/workbook.xml.rels"); if (wb == null || rel == null) return "xl/worksheets/sheet1.xml";
                var d = new XmlDocument { XmlResolver = null }; using (var s = wb.Open()) d.Load(XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }));
                var sh = d.SelectSingleNode("//*[local-name()='sheets']/*[local-name()='sheet'][1]"); if (sh == null) return "xl/worksheets/sheet1.xml";
                string id = sh.Attributes.Cast<XmlAttribute>().First(a => a.LocalName == "id").Value;
                var r = new XmlDocument { XmlResolver = null }; using (var s = rel.Open()) r.Load(XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }));
                foreach (XmlNode n in r.DocumentElement.ChildNodes) if (n.Attributes != null && n.Attributes["Id"] != null && n.Attributes["Id"].Value == id) { string t = n.Attributes["Target"].Value.TrimStart('/'); return t.StartsWith("xl/") ? t : "xl/" + t; }
            }
            catch (Exception) { }
            return "xl/worksheets/sheet1.xml";
        }

        // ───────────── 이름 다듬기 ─────────────
        static readonly Regex Reserved = new Regex(@"^(?:con|prn|aux|nul|com\d|lpt\d)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // 못 쓰는 글자를 고치고 길면 자른다. note 에 고친 이유를 적는다
        public static string Tidy(string s, out string note)
        {
            note = null; string o = s;
            s = s.Replace('/', '-').Replace(':', '-'); s = Regex.Replace(s, "[\\\\*?\"<>|\u0000-\u001f]", ""); s = Regex.Replace(s, @"\s+", " ").Trim().TrimEnd('.', ' ');
            if (s != o.Trim()) note = "못 쓰는 글자를 뺐어요";
            if (s.Length > 40) { int cut = s.LastIndexOf(' ', 40); s = (cut >= 10 ? s.Substring(0, cut) : s.Substring(0, 40)).TrimEnd('.', ' ', '-', '_'); note = "길어서 줄였어요"; }
            return s;
        }

        // ───────────── 표 창 ─────────────
        sealed class Row
        {
            public string Path, Dir, Name, Stem, Ext, Title, How, Problem, Shown, Note, Fix; public string NewStem = ""; public bool Check, Edited, Touched, Done, Gone; public string SkipWhy; public long Size, Ticks; public bool Skip;
        }
        sealed class Dlg : Form
        {
            public DataGridView Grid { get { return grid; } } public Button Go { get { return go; } } public void RunNow() { DoRun(); }
            readonly List<Row> rows = new List<Row>(); readonly DataGridView grid = new DataGridView(); readonly Button go = new AccentButton(), stop = new Button(), close = new Button(); readonly Label info = new Label();
            volatile bool cancel; bool busy, reading, building;
            public Dlg(string[] files)
            {
                Text = "속 제목으로 이름 짓기"; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size((int)(760 * Theme.Dpi), (int)(430 * Theme.Dpi)); MinimumSize = new Size(560, 320); ShowInTaskbar = false;
                Font = Theme.Ui(9f, FontStyle.Regular); BackColor = Theme.Toolbar; ForeColor = Theme.Text; KeyPreview = true;
                var head = new Label { Dock = DockStyle.Top, Height = (int)(44 * Theme.Dpi), Padding = new Padding(10, 8, 10, 0), Text = "문서 속 제목을 읽어 새 이름을 제안해요. 체크한 파일만 바뀌고, 확장자와 내용은 그대로예요. 새 이름 칸은 눌러서 고칠 수 있어요." };
                var foot = new Panel { Dock = DockStyle.Bottom, Height = (int)(48 * Theme.Dpi), Padding = new Padding(10, 8, 10, 8) };
                go.Text = "0개 바꾸기"; go.Width = (int)(120 * Theme.Dpi); go.Dock = DockStyle.Right; go.Enabled = false; go.Click += (s, e) => DoRun();
                close.Text = "닫기"; close.Width = (int)(80 * Theme.Dpi); close.Dock = DockStyle.Right; close.Click += (s, e) => Close(); CancelButton = close;
                stop.Text = "멈추기"; stop.Width = (int)(80 * Theme.Dpi); stop.Dock = DockStyle.Left; stop.Click += (s, e) => { cancel = true; stop.Enabled = false; };
                info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft; info.Padding = new Padding(8, 0, 8, 0);
                var gap = new Panel { Dock = DockStyle.Right, Width = (int)(8 * Theme.Dpi) }; foot.Controls.Add(info); foot.Controls.Add(stop); foot.Controls.Add(close); foot.Controls.Add(gap); foot.Controls.Add(go);
                foreach (var b in new[] { go, stop, close }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Divider; }
                go.BackColor = Theme.Accent; go.ForeColor = Theme.Accent.GetBrightness() > 0.55f ? Color.Black : Color.White; go.FlatAppearance.BorderColor = Theme.Accent; go.EnabledChanged += (s, e) => { go.Invalidate(); go.BackColor = go.Enabled ? Theme.Accent : Theme.Field; go.ForeColor = go.Enabled ? (Theme.Accent.GetBrightness() > 0.55f ? Color.Black : Color.White) : Theme.Muted; };
                grid.Dock = DockStyle.Fill; grid.EditMode = DataGridViewEditMode.EditOnF2; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false; grid.RowHeadersVisible = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect = false;
                grid.BackgroundColor = Theme.Surface; grid.BorderStyle = BorderStyle.None; grid.EnableHeadersVisualStyles = false; grid.GridColor = Theme.Divider; grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None; grid.RowTemplate.Height = (int)(26 * Theme.Dpi);
                grid.DefaultCellStyle.BackColor = Theme.Surface; grid.DefaultCellStyle.ForeColor = Theme.Text; grid.DefaultCellStyle.SelectionBackColor = Theme.Mix(Theme.Surface, Theme.Accent, 0.25); grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
                grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Toolbar; grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text; grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Toolbar; grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; grid.ColumnHeadersHeight = (int)(28 * Theme.Dpi);
                grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "c", HeaderText = "바꿈", Width = (int)(50 * Theme.Dpi) });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "o", HeaderText = "지금 이름", ReadOnly = true, FillWeight = 38, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "n", HeaderText = "새 이름 (확장자는 그대로)", FillWeight = 38, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "s", HeaderText = "상태", ReadOnly = true, FillWeight = 24, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
                grid.CellValueChanged += (s, e) => Edited(e.RowIndex, e.ColumnIndex);
                grid.KeyDown += (s, e) => { if (grid.IsCurrentCellInEditMode || grid.CurrentRow == null) return; if (e.KeyCode == Keys.Space) { var c = grid["c", grid.CurrentRow.Index]; if (!c.ReadOnly) c.Value = !(bool)c.Value; e.Handled = true; e.SuppressKeyPress = true; } else if (e.KeyCode == Keys.F2 && grid.CurrentCell != null && grid.CurrentCell.ColumnIndex == 2) { grid.BeginEdit(true); e.Handled = true; } };
                Controls.Add(grid); Controls.Add(head); Controls.Add(foot);
                foreach (var p in files)
                {
                    var fi = new FileInfo(p); var r = new Row { Path = p, Dir = fi.DirectoryName, Name = fi.Name, Ext = fi.Extension, Stem = Path.GetFileNameWithoutExtension(fi.Name) };
                    try { r.Size = fi.Length; r.Ticks = fi.LastWriteTimeUtc.Ticks; } catch (Exception) { }
                    r.Note = "아직 안 읽었어요"; rows.Add(r);
                }
                Shown += (s, e) => { Rebuild(); if (grid.Rows.Count > 0) grid.CurrentCell = grid["n", 0]; StartRead(); };
                FormClosing += (s, e) => { if (busy) { e.Cancel = true; return; } cancel = true; };
            }

            void StartRead()
            {
                reading = true; cancel = false; stop.Enabled = true; int total = rows.Count; int done = 0;
                var t = new Thread(() =>
                {
                    foreach (var r in rows)
                    {
                        if (cancel) break; var f = Read(r.Path, () => cancel); var rr = r; var ff = f; done++; int n = done;
                        try { BeginInvoke((Action)(() => { Fill(rr, ff); Info("전체 " + total + "개 중 " + n + "개 읽는 중"); Rebuild(); })); } catch (Exception) { return; }
                    }
                    try { BeginInvoke((Action)(() => { reading = false; stop.Enabled = false; Info(null); Rebuild(); })); } catch (Exception) { }
                }) { IsBackground = true }; t.Start();
            }
            void Info(string s) { info.Text = s ?? (rows.Any(r => r.Note == "아직 안 읽었어요" && r.Title == null && r.Problem == null) ? "멈췄어요. 읽은 것까지만 보여 줘요." : ""); }
            void Fill(Row r, Found f)
            {
                r.Note = null; r.Title = f.Title; r.How = f.How; r.Problem = f.Problem;
                if (f.Title != null)
                {
                    string why; string tidy = Tidy(f.Title, out why);
                    if (!r.Edited) { r.NewStem = tidy; r.Fix = why; }          // 손으로 고친 이름은 덮어쓰지 않는다
                    bool vain = NoMeaning.IsMatch(r.Stem.Trim()); if (!r.Touched) r.Check = vain && tidy.Length > 0 && !Reserved.IsMatch(tidy);
                    if (!vain) r.Note = "이미 이름이 있어요";
                }
                else if (r.Edited) r.Problem = null;
            }
            // 바뀐 파일을 다시 체크하면 크기·시간을 새로 읽고 제목도 다시 읽는다
            void Reread(Row r)
            {
                try { var fi = new FileInfo(r.Path); r.Size = fi.Length; r.Ticks = fi.LastWriteTimeUtc.Ticks; } catch (Exception) { }
                r.Gone = false; r.Note = "아직 안 읽었어요"; r.Problem = null;
                ThreadPool.QueueUserWorkItem(delegate { var f = Read(r.Path, () => false); try { BeginInvoke((Action)(() => { Fill(r, f); Rebuild(); })); } catch (Exception) { } });
            }

            // 체크·새 이름을 바꿀 때마다 겹침·번호·단추를 다시 계산한다(손으로 고친 값은 그대로 둔다)
            void Rebuild()
            {
                if (building) return; building = true;
                try
                {
                    var taken = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var r in rows) if (!taken.ContainsKey(r.Dir)) { var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase); try { foreach (var e in Directory.GetFileSystemEntries(r.Dir)) h.Add(System.IO.Path.GetFileName(e)); } catch (Exception) { } taken[r.Dir] = h; }
                    int n = 0;
                    foreach (var r in rows)
                    {
                        r.Shown = r.NewStem; r.Skip = true; r.SkipWhy = null;
                        string stem = r.NewStem.Trim(); string tidyNote; if (stem.Length > 0) stem = Tidy(stem, out tidyNote); else tidyNote = null;
                        if (!r.Check || r.Done) continue;
                        r.SkipWhy = null; if (stem.Length == 0) { r.Skip = true; r.SkipWhy = "새 이름이 비어 있어요 · 바꾸지 않아요"; continue; }
                        if (Reserved.IsMatch(stem)) { r.Skip = true; r.SkipWhy = "Windows에서 못 쓰는 이름이에요 · 바꾸지 않아요"; continue; }
                        string cand = stem + r.Ext; if (string.Equals(cand, r.Name, StringComparison.OrdinalIgnoreCase)) { r.Skip = true; r.SkipWhy = "이름이 같아서 바꾸지 않아요"; continue; }
                        int k = 2; while (taken[r.Dir].Contains(cand)) cand = stem + " (" + k++ + ")" + r.Ext;
                        taken[r.Dir].Add(cand); r.Shown = System.IO.Path.GetFileNameWithoutExtension(cand); r.Skip = false; n++;
                    }
                    grid.SuspendLayout();
                    while (grid.Rows.Count < rows.Count) grid.Rows.Add();
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var r = rows[i]; var row = grid.Rows[i];
                        Set(row, "c", r.Check); Set(row, "o", r.Name); Set(row, "n", r.Shown); Set(row, "s", Status(r));
                        row.Cells["c"].ReadOnly = r.Title == null && r.Problem != null && !r.Edited; row.Cells["n"].ReadOnly = r.Done;
                    }
                    grid.ResumeLayout(); grid.RefreshEdit(); grid.Invalidate(); go.Text = n + "개 바꾸기"; go.Enabled = n > 0 && !busy && !reading;
                }
                finally { building = false; }
            }
            static void Set(DataGridViewRow row, string col, object v) { var c = row.Cells[col]; if (!Equals(c.Value, v)) c.Value = v; }
            string Status(Row r)
            {
                if (r.Gone) return "그새 바뀌었어요 · 확인해 주세요";
                if (r.Done) return "바꿨어요";
                if (r.Note == "열려 있어요") return "열려 있어요 · 닫고 다시";
                if (r.Problem != null && !r.Edited) return r.Problem;
                if (r.Note == "아직 안 읽었어요") return reading ? "읽는 중…" : "아직 안 읽었어요";
                var parts = new List<string>();
                if (r.Check && r.SkipWhy != null) parts.Add(r.SkipWhy);
                if (r.Note != null && !r.Check) parts.Add(r.Note);          // 이유를 앞에
                if (r.Check && !r.Skip && r.Shown != r.NewStem.Trim() && r.NewStem.Trim().Length > 0 && r.Shown.StartsWith(r.NewStem.Trim())) parts.Add("번호를 붙였어요");
                if (r.Edited) parts.Add("직접 고쳤어요"); else { if (r.How != null) parts.Add(r.How); if (r.Fix != null) parts.Add(r.Fix); }
                return string.Join(" · ", parts.ToArray());
            }
            void Edited(int ri, int ci)
            {
                if (building || ri < 0 || ri >= rows.Count) return; var r = rows[ri]; var row = grid.Rows[ri];
                if (grid.Columns[ci].Name == "c") { bool v = (bool)row.Cells["c"].Value; if (v && !r.Check && (r.Gone || r.Note == "열려 있어요")) { r.Note = null; Reread(r); } r.Check = v; r.Touched = true; }
                else if (grid.Columns[ci].Name == "n") { string v = Convert.ToString(row.Cells["n"].Value) ?? ""; r.NewStem = v; r.Edited = true; if (v.Trim().Length > 0) r.Problem = null; }
                BeginInvoke((Action)Rebuild);
            }

            // ───────────── 바꾸기 ─────────────
            void DoRun()
            {
                var todo = rows.Where(r => r.Check && !r.Skip && !r.Done).ToList(); if (todo.Count == 0 || busy) return;
                bool stale = false;
                foreach (var r in todo)
                {      // 눌린 순간 다시 본다: 읽은 뒤 바뀌었거나 다른 프로그램이 열고 있으면 아무것도 바꾸지 않는다
                    try { var fi = new FileInfo(r.Path); if (!fi.Exists || fi.Length != r.Size || fi.LastWriteTimeUtc.Ticks != r.Ticks) { r.Gone = true; r.Check = false; stale = true; continue; } }
                    catch (Exception) { r.Gone = true; r.Check = false; stale = true; continue; }
                    try { using (new FileStream(r.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } } catch (IOException) { r.Note = "열려 있어요"; r.Check = false; stale = true; } catch (UnauthorizedAccessException) { }
                }
                if (stale) { Rebuild(); Box(this, "읽은 뒤에 바뀌었거나 열려 있는 파일이 있어서 아무것도 바꾸지 않았어요.\n표를 확인한 뒤 다시 눌러 주세요.", Text); return; }
                if (Box(this, todo.Count + "개의 이름을 바꿀까요?\n(지우는 건 없고, Ctrl+Z로 되돌릴 수 있어요)", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                var rb = Live.Kind("RenameBatch"); var pt = Live.Kind("RenamePlan"); var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(pt));
                foreach (var r in todo)
                {
                    string nn = r.Shown + r.Ext; string np = System.IO.Path.Combine(r.Dir, nn);
                    string bad = View.Call(rb, "BadNameReason", nn) as string; string len = bad == null ? View.Call(rb, "LengthReason", r.Path, np, false) as string : bad;
                    if (!string.IsNullOrEmpty(len)) { Box(this, r.Name + "\n" + len + "\n아무것도 바꾸지 않았어요.", Text); return; }
                    var p = Activator.CreateInstance(pt); View.Set(p, "Old", r.Path); View.Set(p, "NewPath", np); View.Set(p, "OldName", r.Name); View.Set(p, "NewName", nn); list.Add(p);
                }
                busy = true; go.Enabled = false; UseWaitCursor = true; info.Text = "바꾸는 중… (창은 닫지 마세요)";
                var exec = rb.GetMethods(View.All).First(m => m.Name == "Execute" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(Action<int, int>));
                ThreadPool.QueueUserWorkItem(delegate
                {
                    object res = null; string err = null;
                    try { res = exec.Invoke(null, new object[] { list, null }); } catch (Exception ex) { err = (ex.InnerException ?? ex).Message; }
                    try { BeginInvoke((Action)(() => Finish(res, err, todo))); } catch (Exception) { }
                });
            }
            void Finish(object r, string err, List<Row> todo)
            {
                busy = false; UseWaitCursor = false; string msg; bool ok = false;
                if (r == null) msg = "아무것도 바꾸지 않았어요.\n이유: " + err;
                else
                {
                    msg = (string)View.Call(Live.Kind("RenameDialog"), "RunMessage", r); ok = (bool)View.Get(r, "Ok");
                    int skipped = (int)View.Get(r, "Skipped"); if (ok && skipped > 0) msg += "\n" + skipped + "개는 그 사이 파일이 바뀌어 건너뛰었어요.";
                }
                Box(this, msg, Text, MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                if (ok) { foreach (var x in todo) x.Done = true; Close(); } else Rebuild();
            }
        }
    }
}
