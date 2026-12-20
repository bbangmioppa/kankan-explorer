// 칸칸 편의 2건: ① 폴더 크기 보기 ② 사진 '찍은 날짜로 정리'
// 둘 다 파일을 지우지 않는다. 정리는 이름 바꾸기+옮기기뿐이고 기록 파일로 한 번에 되돌린다.
// 기록은 data\photo-date-logs\ 안에만 남는다. C# 5 문법만 사용(Windows 기본 csc).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKan
{
    // 보호 폴더 검사 훅(빈 경로 차단).
    internal static class ProtectedFolders
    {
        internal static bool IsBlocked(string path)
        {
            if (String.IsNullOrEmpty(path)) return true;
            return false;
        }
    }

    // ───────────────────────── ① 폴더 크기 보기 ─────────────────────────
    internal sealed class FolderSizeDialog : Form
    {
        private sealed class Row { public string Name; public long Bytes; public int Denied; public bool Done; }

        private readonly string root;
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, OwnerDraw = true, MultiSelect = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        private readonly Label status = new Label { Dock = DockStyle.Top, Height = 34, Padding = new Padding(6, 4, 6, 0) };
        private readonly RoundedButton cancel = new RoundedButton { Text = L.T("취소"), Dock = DockStyle.Bottom, Height = 36 };
        private readonly List<Row> rows = new List<Row>();
        private volatile bool stop;
        private bool finished;
        private long maxBytes = 1;
        private int deniedTotal, linkSkipped;

        internal FolderSizeDialog(string folder)
        {
            root = folder;
            Text = L.F("폴더 크기 보기 · {0}", Path.GetFileName(folder.TrimEnd('\\')));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(640, 420);
            list.Columns.Add(L.T("하위 폴더"), 220);
            list.Columns.Add(L.T("크기"), 90);
            list.Columns.Add(L.T("막대 (큰 순)"), 300);
            list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e) { e.DrawDefault = true; };
            list.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { };
            list.DrawSubItem += DrawCell;
            status.Text = L.T("계산하고 있어요… (화면은 안 멈춰요)");
            Controls.Add(list); Controls.Add(status); Controls.Add(cancel);
            cancel.Click += delegate
            {
                if (finished) Close(); else { stop = true; cancel.Enabled = false; status.Text = L.T("취소하는 중…"); }
            };
            FormClosing += delegate { stop = true; };
            Shown += delegate { ThreadPool.QueueUserWorkItem(delegate { Calculate(); }); };
            MainForm.ApplySkinTo(this);
        }

        private void DrawCell(object sender, DrawListViewSubItemEventArgs e)
        {
            Color back = e.Item.Selected ? SystemColors.Highlight : list.BackColor;
            using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
            Row r = e.Item.Tag as Row;
            if (e.ColumnIndex == 2 && r != null)
            {
                double ratio = maxBytes <= 0 ? 0 : (double)r.Bytes / maxBytes;
                int w = (int)((e.Bounds.Width - 8) * ratio);
                if (r.Bytes > 0 && w < 2) w = 2;
                using (var b = new SolidBrush(r.Done ? Color.FromArgb(70, 130, 200) : Color.FromArgb(160, 190, 225)))
                    e.Graphics.FillRectangle(b, e.Bounds.X + 4, e.Bounds.Y + 4, w, e.Bounds.Height - 8);
            }
            else
            {
                Color fore = e.Item.Selected ? SystemColors.HighlightText : list.ForeColor;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, list.Font, e.Bounds, fore, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        internal static string Pretty(long bytes)
        {
            double mb = bytes / 1048576.0;
            if (mb >= 1024) return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            if (bytes > 0 && mb < 1) return Math.Max(1, (long)Math.Round(bytes / 1024.0)).ToString(CultureInfo.InvariantCulture) + " KB";
            return mb.ToString(mb >= 10 ? "0" : "0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }
        }

        // 한 폴더 아래 전체 크기. 링크(정션·심볼릭)는 따라가지 않고, 접근 거부는 세어서 건너뜀.
        internal static long Measure(string dir, Func<bool> cancelled, ref int denied, ref int links)
        {
            long total = 0;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0 && !cancelled())
            {
                string cur = stack.Pop();
                try
                {
                    foreach (string f in Directory.GetFiles(cur))
                    {
                        try { var fi = new FileInfo(f); if ((fi.Attributes & FileAttributes.ReparsePoint) == 0) total += fi.Length; }
                        catch { }
                    }
                    foreach (string sub in Directory.GetDirectories(cur))
                    {
                        if (IsLink(sub)) { links++; continue; }
                        stack.Push(sub);
                    }
                }
                catch (UnauthorizedAccessException) { denied++; }
                catch (IOException) { denied++; }
            }
            return total;
        }

        private void Calculate()
        {
            try
            {
                string[] subs;
                try { subs = Directory.GetDirectories(root); }
                catch (Exception ex) { Post(delegate { status.Text = L.F("폴더를 읽지 못했어요: {0}", ex.Message); Finish(); }); return; }
                Array.Sort(subs, StringComparer.CurrentCultureIgnoreCase);
                // 이 폴더 바로 아래 파일
                long direct = 0;
                try { foreach (string f in Directory.GetFiles(root)) { try { direct += new FileInfo(f).Length; } catch { } } } catch { }
                var own = new Row { Name = L.T("(이 폴더에 바로 있는 파일)"), Bytes = direct, Done = true };
                Post(delegate { rows.Add(own); Refresh2(); });
                foreach (string sub in subs)
                {
                    if (stop) break;
                    string name = Path.GetFileName(sub);
                    if (IsLink(sub))
                    {
                        Row lr = new Row { Name = L.F("{0}  (링크 · 따라가지 않음)", name), Done = true };
                        linkSkipped++;
                        Post(delegate { rows.Add(lr); Refresh2(); });
                        continue;
                    }
                    Row row = new Row { Name = name };
                    Post(delegate { rows.Add(row); Refresh2(); });
                    int denied = 0, links = 0;
                    row.Bytes = Measure(sub, () => stop, ref denied, ref links);
                    row.Denied = denied; row.Done = !stop;
                    deniedTotal += denied; linkSkipped += links;
                    Post(delegate { Refresh2(); });
                }
                Post(delegate { Finish(); });
            }
            catch (Exception ex) { Program.Log("폴더 크기 계산 실패: " + ex.Message); Post(delegate { status.Text = L.F("계산 중 문제가 생겼어요: {0}", ex.Message); Finish(); }); }
        }

        private void Post(MethodInvoker action)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        private void Refresh2()
        {
            var sorted = rows.OrderByDescending(r => r.Bytes).ToList();
            maxBytes = sorted.Count > 0 ? Math.Max(1, sorted[0].Bytes) : 1;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (Row r in sorted)
            {
                string size = Pretty(r.Bytes) + (r.Done ? "" : " …");
                string name = r.Name + (r.Denied > 0 ? L.F("  (접근 거부 {0}곳 건너뜀)", r.Denied) : "");
                list.Items.Add(new ListViewItem(new[] { name, size, "" }) { Tag = r });
            }
            list.EndUpdate();
            long sum = 0; foreach (Row r in rows) sum += r.Bytes;
            status.Text = L.F("{0}합계 {1} · 폴더 {2}개", (finished ? "" : L.T("계산 중… ")), Pretty(sum), (rows.Count - 1));
        }

        private void Finish()
        {
            finished = true;
            Refresh2();
            long sum = 0; foreach (Row r in rows) sum += r.Bytes;
            string note = stop ? L.T("취소했어요(여기까지만 계산) · ") : "";
            status.Text = L.F("{0}합계 {1} · 폴더 {2}개{3}{4}", note, Pretty(sum), (rows.Count - 1), (deniedTotal > 0 ? L.F(" · 접근 거부 {0}곳 건너뜀", deniedTotal) : ""), (linkSkipped > 0 ? L.F(" · 링크 {0}개 따라가지 않음", linkSkipped) : ""));
            cancel.Text = L.T("닫기"); cancel.Enabled = true;
        }
    }

    // ───────────────────────── ② 사진 찍은 날짜로 정리 ─────────────────────────
    internal sealed class PhotoPlan
    {
        public string Old, NewPath, Source;   // Source: "찍은 날짜" / "수정 날짜"
        public bool Skip;
    }

    internal static class PhotoDate
    {
        private static readonly string[] Exts = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".heic", ".webp" };
        internal static bool IsPhoto(string f) { return Exts.Contains(Path.GetExtension(f).ToLowerInvariant()); }

        internal static string LogDir
        {
            get { string d = Path.Combine(Store.Dir, "photo-date-logs"); Directory.CreateDirectory(d); return d; }
        }

        // EXIF 찍은 날짜(DateTimeOriginal 0x9003, 없으면 Digitized 0x9004). 없으면 null.
        internal static DateTime? ReadExif(string file)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext != ".jpg" && ext != ".jpeg" && ext != ".tif" && ext != ".tiff") return null;
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = Image.FromStream(fs, false, false))
                {
                    foreach (int id in new[] { 0x9003, 0x9004 })
                    {
                        if (Array.IndexOf(img.PropertyIdList, id) < 0) continue;
                        string s = Encoding.ASCII.GetString(img.GetPropertyItem(id).Value).Trim('\0', ' ');
                        DateTime t;
                        if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t.Year > 1971) return t;
                    }
                }
            }
            catch { }
            return null;
        }

        // 미리 보기 계획 만들기 (파일은 건드리지 않음)
        internal static List<PhotoPlan> Build(string root, bool sub, bool intoFolders, Func<bool> cancelled)
        {
            var files = new List<string>();
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string cur = stack.Pop();
                try
                {
                    foreach (string f in Directory.GetFiles(cur)) if (IsPhoto(f)) files.Add(f);
                    if (sub)
                        foreach (string d in Directory.GetDirectories(cur))
                        {
                            try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                            if (ProtectedFolders.IsBlocked(d)) continue;
                            stack.Push(d);
                        }
                }
                catch { }
                if (!sub) break;
            }
            files.Sort(StringComparer.CurrentCultureIgnoreCase);
            var plans = new List<PhotoPlan>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // 이미 있는 파일 이름도 충돌 대상
            foreach (string f in files) taken.Add(f);
            // 날짜 순으로 처리해야 번호가 안정적
            var dated = new List<KeyValuePair<string, KeyValuePair<DateTime, string>>>();
            foreach (string f in files)
            {
                if (cancelled()) return plans;
                DateTime? ex = ReadExif(f);
                DateTime t; string src;
                if (ex.HasValue) { t = ex.Value; src = L.T("찍은 날짜"); }
                else { try { t = File.GetLastWriteTime(f); } catch { continue; } src = L.T("수정 날짜"); }
                dated.Add(new KeyValuePair<string, KeyValuePair<DateTime, string>>(f, new KeyValuePair<DateTime, string>(t, src)));
            }
            foreach (var item in dated.OrderBy(x => x.Value.Key).ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                string f = item.Key; DateTime t = item.Value.Key;
                string ext = Path.GetExtension(f).ToLowerInvariant();
                string dir = intoFolders ? Path.Combine(root, t.ToString("yyyy-MM", CultureInfo.InvariantCulture)) : Path.GetDirectoryName(f);
                string baseName = t.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
                string target = Path.Combine(dir, baseName + ext);
                if (String.Equals(target, f, StringComparison.OrdinalIgnoreCase)) { plans.Add(new PhotoPlan { Old = f, NewPath = f, Source = item.Value.Value, Skip = true }); continue; }
                int n = 1;
                while (taken.Contains(target) || File.Exists(target))
                {
                    n++;
                    target = Path.Combine(dir, baseName + "_" + n + ext);
                    if (String.Equals(target, f, StringComparison.OrdinalIgnoreCase)) break;
                }
                taken.Add(target);
                plans.Add(new PhotoPlan { Old = f, NewPath = target, Source = item.Value.Value });
            }
            return plans;
        }

        // 실행: 기록 파일 이름을 돌려준다. 지우기 없음(File.Move만).
        internal static string Execute(List<PhotoPlan> plans, string root, out int moved, out int failed)
        {
            moved = 0; failed = 0;
            string log = Path.Combine(LogDir, DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".tsv");
            var lines = new List<string>();
            lines.Add("ROOT\t" + root);
            foreach (PhotoPlan p in plans)
            {
                if (p.Skip) continue;
                try
                {
                    string dir = Path.GetDirectoryName(p.NewPath);
                    if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); lines.Add("MKDIR\t" + dir); File.WriteAllLines(log, lines.ToArray(), Encoding.UTF8); }
                    if (File.Exists(p.NewPath)) { failed++; continue; }
                    File.Move(p.Old, p.NewPath);
                    lines.Add("MOVE\t" + p.Old + "\t" + p.NewPath);
                    moved++;
                }
                catch (Exception ex) { failed++; Program.Log("사진 날짜 정리 실패: " + ex.Message); }
                if (moved % 20 == 0) File.WriteAllLines(log, lines.ToArray(), Encoding.UTF8);
            }
            File.WriteAllLines(log, lines.ToArray(), Encoding.UTF8);
            return log;
        }

        internal static string LatestLog()
        {
            try { return Directory.GetFiles(LogDir, "*.tsv").Where(f => !f.EndsWith("_undone.tsv")).OrderByDescending(f => f).FirstOrDefault(); }
            catch { return null; }
        }

        // 되돌리기: 거꾸로 원래 이름·자리로. 원래 자리에 같은 이름이 생겨 있으면 번호를 붙여 둔다.
        internal static string Undo(string log, out int restored, out int failed)
        {
            restored = 0; failed = 0;
            var lines = File.ReadAllLines(log, Encoding.UTF8);
            var made = new List<string>();
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string[] c = lines[i].Split('\t');
                if (c[0] == "MKDIR" && c.Length > 1) made.Add(c[1]);
                if (c[0] != "MOVE" || c.Length < 3) continue;
                try
                {
                    string from = c[2], to = c[1];
                    if (!File.Exists(from)) { failed++; continue; }
                    if (File.Exists(to))
                    {
                        string dir = Path.GetDirectoryName(to), nm = Path.GetFileNameWithoutExtension(to), ext = Path.GetExtension(to);
                        int n = 1; do { n++; to = Path.Combine(dir, nm + "_복원" + n + ext); } while (File.Exists(to));
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Move(from, to);
                    restored++;
                }
                catch (Exception ex) { failed++; Program.Log("사진 날짜 되돌리기 실패: " + ex.Message); }
            }
            // 우리가 만든 폴더만, 비어 있을 때만 정리(파일은 안 지움)
            foreach (string d in made) { try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { } }
            string done = log.Substring(0, log.Length - 4) + "_undone.tsv";
            try { if (File.Exists(done)) File.Delete(done); File.Move(log, done); } catch { }
            return done;
        }
    }

    internal sealed class PhotoDateDialog : Form
    {
        private readonly string root;
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true };
        private readonly Label status = new Label { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6, 4, 6, 0) };
        private readonly CheckBox subBox = new CheckBox { Text = L.T("하위 폴더 사진까지 (기본: 이 폴더만)"), AutoSize = true, Left = 8, Top = 8 };
        private readonly CheckBox folderBox = new CheckBox { Text = L.T("날짜별 폴더(예: 2026-12)로 옮기기"), AutoSize = true, Left = 8, Top = 32, Checked = true };
        private readonly RoundedButton run = new RoundedButton { Text = L.T("실행"), Width = 96, Height = 36, Enabled = false, Kind = Kind.Primary };
        private readonly RoundedButton undo = new RoundedButton { Text = L.T("되돌리기"), Width = 112, Height = 36 };
        private readonly RoundedButton close = new RoundedButton { Text = L.T("닫기"), Width = 88, Height = 36 };
        private List<PhotoPlan> plans = new List<PhotoPlan>();
        private int version;
        private volatile bool closing;

        internal PhotoDateDialog(string folder)
        {
            root = folder;
            Text = L.F("사진 찍은 날짜로 정리 · {0}", Path.GetFileName(folder.TrimEnd('\\')));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(760, 480);
            list.Columns.Add(L.T("지금 이름"), 230);
            list.Columns.Add(L.T("→ 새 이름 / 폴더"), 330);
            list.Columns.Add(L.T("날짜 출처"), 90);
            list.Columns.Add("", 80);
            var top = new Panel { Dock = DockStyle.Top, Height = 58 };
            top.Controls.Add(subBox); top.Controls.Add(folderBox);
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            bottom.Controls.Add(close); bottom.Controls.Add(undo); bottom.Controls.Add(run);
            Controls.Add(list); Controls.Add(status); Controls.Add(top); Controls.Add(bottom);
            // Dock 순서: 표가 가운데를 채우도록 마지막에 맨 앞으로
            list.BringToFront();
            subBox.CheckedChanged += delegate { Reload(); };
            folderBox.CheckedChanged += delegate { Reload(); };
            close.Click += delegate { Close(); };
            run.Click += delegate { DoRun(); };
            undo.Click += delegate { DoUndo(); };
            FormClosing += delegate { closing = true; };
            Shown += delegate { Reload(); };
            MainForm.ApplySkinTo(this);
        }

        private void Reload()
        {
            int my = ++version;
            run.Enabled = false;
            status.Text = L.T("미리 보기 계산 중… (파일은 아직 안 바뀌어요)");
            list.Items.Clear();
            bool sub = subBox.Checked, into = folderBox.Checked;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<PhotoPlan> result;
                try { result = PhotoDate.Build(root, sub, into, () => closing || my != version); }
                catch (Exception ex) { Program.Log("사진 미리 보기 실패: " + ex.Message); result = new List<PhotoPlan>(); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (my != version) return;
                        plans = result;
                        ShowPlans(result);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private void ShowPlans(List<PhotoPlan> result)
        {
            list.BeginUpdate();
            list.Items.Clear();
            int todo = 0, exif = 0, mod = 0;
            foreach (PhotoPlan p in result)
            {
                string nw = p.Skip ? L.T("(이미 맞아요)") : Relative(p.NewPath);
                list.Items.Add(new ListViewItem(new[] { Relative(p.Old), nw, p.Source, "" }));
                if (!p.Skip) todo++;
                if (L.Ko(p.Source) == "찍은 날짜") exif++; else mod++;
            }
            list.EndUpdate();
            status.Text = L.F("사진 {0}장 · 바꿀 것 {1}장 (찍은 날짜 {2} · 수정 날짜 {3})\n표를 확인하고 [실행]을 누르세요. 지우기는 없고, [되돌리기]로 한 번에 원래대로 돌려요.", result.Count, todo, exif, mod);
            run.Enabled = todo > 0;
            string lastLog = PhotoDate.LatestLog();
            undo.Enabled = lastLog != null;
        }

        private string Relative(string path)
        {
            string r = root.TrimEnd('\\') + "\\";
            return path.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? path.Substring(r.Length) : path;
        }

        private void DoRun()
        {
            int todo = plans.Count(p => !p.Skip);
            if (todo == 0) return;
            if (MessageBox.Show(this, L.F("{0}장의 이름을 바꾸고 옮길까요?\n(지우는 건 없고, 나중에 [되돌리기]로 원래대로 돌릴 수 있어요)", todo), L.T("사진 정리"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            int moved, failed;
            string log;
            try { log = PhotoDate.Execute(plans, root, out moved, out failed); }
            finally { Cursor = Cursors.Default; }
            MessageBox.Show(this, L.F("{0}장을 정리했어요.{1}\n되돌리려면 [되돌리기]를 누르세요.", moved, (failed > 0 ? L.F("\n못 한 것 {0}장(그대로 있어요)", failed) : "")), L.T("사진 정리"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            Reload();
        }

        private void DoUndo()
        {
            string log = PhotoDate.LatestLog();
            if (log == null) { MessageBox.Show(this, L.T("되돌릴 기록이 없어요."), L.T("사진 정리")); return; }
            int lines = File.ReadAllLines(log, Encoding.UTF8).Count(l => l.StartsWith("MOVE\t"));
            if (MessageBox.Show(this, L.F("가장 최근 정리({0}장)를 한 번에 되돌릴까요?\n기록: {1}", lines, Path.GetFileName(log)), L.T("사진 정리 되돌리기"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            int restored, failed;
            PhotoDate.Undo(log, out restored, out failed);
            MessageBox.Show(this, L.F("{0}장을 원래대로 돌렸어요.{1}", restored, (failed > 0 ? L.F("\n못 돌린 것 {0}장", failed) : "")), L.T("사진 정리 되돌리기"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            Reload();
        }
    }
}
