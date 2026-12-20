// 파일 정리 도구 묶음(칸칸): 843 옛 버전 정리 · 844 빈 폴더 청소 · 845 PDF 합치기·사진 용량 줄이기 · 846 오늘 바뀐 파일·확장자 색 표시 · 847 같은 확장자 고르기·바뀐 파일 복사
// 지우는 일은 빈 폴더를 휴지통으로 보내는 것 하나뿐이고, 덮어쓰기 전에는 받는 쪽 파일을 _이전버전에 남겨요. C# 5 문법.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKan
{
    // ── 843 옛 버전 정리 ──
    internal static class OldVersions
    {
        internal const string Folder = "_이전버전";

        private static readonly Regex Tail = new Regex(
            @"(?:[\s_\-\.]*(?:\((?:\d{1,3}|복사본|사본|최종|수정\s*\d*|초안)\)|\[(?:최종|수정\s*\d*|초안)\])"      // (2) (최종) [수정]
            + @"|[\s_\-\.]+(?:v|ver\.?)\s*\d+(?:\.\d+)*"                                                          // _v2 ver.3
            + @"|[\s_\-\.]*(?:초안|수정본|수정\s*\d*|최종본|최종\s*\d*|진짜\s*최종|복사본)"                       // 초안 수정2 최종
            + @"|\s*-\s*(?:복사본|사본)(?:\s*\(\d+\))?"
            + @"|[\s_\-\.]+(?:final|draft|rev\.?\s*\d*|copy)"
            + @"|[\s_\-\.]+(?:19|20)\d{6})$",                                                                     // _20261201
            RegexOptions.IgnoreCase);

        // 이름 뒤에 붙은 '판 표시'를 뗀 뿌리. 표시가 없으면 이름 그대로.
        internal static string Stem(string name)
        {
            string stem = Path.GetFileNameWithoutExtension(name).Trim();
            for (int i = 0; i < 6; i++)
            {
                string cut = Tail.Replace(stem, "").TrimEnd(' ', '_', '-', '.');
                if (cut.Length == 0 || cut == stem) break;
                stem = cut;
            }
            return stem;
        }

        internal sealed class Group
        {
            internal FileInfo Keep;
            internal List<FileInfo> Old = new List<FileInfo>();
        }

        // 같은 뿌리 이름 + 같은 확장자가 2개 넘고, 그중 하나라도 판 표시가 있는 묶음만. 가장 최근에 고친 것을 남겨요.
        internal static List<Group> Find(string folder)
        {
            var files = new DirectoryInfo(folder).GetFiles()
                .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !f.Name.StartsWith("~$"));
            var result = new List<Group>();
            foreach (var same in files.GroupBy(f => Stem(f.Name).ToLowerInvariant() + "|" + f.Extension.ToLowerInvariant()))
            {
                var list = same.OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
                if (list.Count < 2 || !list.Any(f => Stem(f.Name) != Path.GetFileNameWithoutExtension(f.Name).Trim())) continue;
                result.Add(new Group { Keep = list[0], Old = list.Skip(1).ToList() });
            }
            return result.OrderBy(g => g.Keep.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    // ── 844 빈 폴더 ──
    internal static class EmptyFolders
    {
        internal const int Limit = 100000;

        // 안에 파일이 하나도 없는 가장 바깥 폴더들. 숨김·시스템·바로가기식 폴더와 못 읽는 폴더는 '비어 있지 않음'으로 쳐요.
        internal static List<string> Find(string root, Func<bool> cancelled)
        {
            var found = new List<string>();
            int seen = 0;
            foreach (string child in Children(root)) Look(child, found, ref seen, cancelled, 0);
            found.Sort(StringComparer.CurrentCultureIgnoreCase);
            return found;
        }

        private static string[] Children(string folder)
        {
            try { return Directory.GetDirectories(folder); }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        private static bool Look(string folder, List<string> found, ref int seen, Func<bool> cancelled, int depth)
        {
            if (++seen > Limit || depth > 60 || (cancelled != null && cancelled())) return false;
            var inner = new List<string>();
            bool empty;
            try
            {
                if ((File.GetAttributes(folder) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) return false;
                if (ProtectedFolders.IsBlocked(folder)) return false;
                empty = !Directory.EnumerateFiles(folder).Any();
                foreach (string child in Directory.GetDirectories(folder))
                    if (!Look(child, inner, ref seen, cancelled, depth + 1)) empty = false;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            if (seen > Limit) return false;
            if (empty) found.Add(folder);
            else found.AddRange(inner);
            return empty;
        }

        // 휴지통으로 보내기 직전에 다시 확인(그사이 파일이 생겼으면 건드리지 않아요)
        internal static bool StillEmpty(string folder)
        {
            try { return Directory.Exists(folder) && !Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    // ── 845 사진 용량 줄이기 ──
    internal static class PhotoDiet
    {
        internal static readonly string[] Types = { ".jpg", ".jpeg", ".png", ".bmp" };
        internal static bool CanShrink(string path) { return Types.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase); }

        // 원본은 읽기만 하고 '이름_작게.jpg'를 새로 만들어요. 더 작아지지 않으면 만들지 않고 null.
        internal static string Shrink(string path, int longSide, long quality)
        {
            long before = new FileInfo(path).Length;
            byte[] data;
            using (var stream = new MemoryStream(File.ReadAllBytes(path)))
            using (var source = Image.FromStream(stream))
            {
                Turn(source);
                double scale = Math.Min(1.0, (double)longSide / Math.Max(source.Width, source.Height));
                int w = Math.Max(1, (int)Math.Round(source.Width * scale)), h = Math.Max(1, (int)Math.Round(source.Height * scale));
                using (var small = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(small))
                    using (var wrap = new ImageAttributes())
                    {
                        g.Clear(Color.White);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        wrap.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(source, new Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, wrap);
                    }
                    var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    using (var options = new EncoderParameters(1))
                    using (var output = new MemoryStream())
                    {
                        options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                        small.Save(output, codec, options);
                        data = output.ToArray();
                    }
                }
            }
            if (data.Length >= before) return null;
            string folder = Path.GetDirectoryName(path), stem = Path.GetFileNameWithoutExtension(path) + "_작게";
            return NewFile.Write(folder, stem, ".jpg", data);
        }

        // 휴대폰 사진의 '돌려서 보기' 표시를 실제 그림에 적용
        private static void Turn(Image image)
        {
            if (!image.PropertyIdList.Contains(0x112)) return;
            int way = image.GetPropertyItem(0x112).Value[0];
            var turns = new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipNone,
                RotateFlipType.Rotate180FlipX, RotateFlipType.Rotate90FlipX, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone };
            if (way > 1 && way < turns.Length) image.RotateFlip(turns[way]);
        }
    }

    internal static class NewFile
    {
        // 있던 파일은 절대 안 덮어써요(이름 뒤에 (2), (3)…)
        internal static string Write(string folder, string stem, string extension, byte[] data)
        {
            for (int i = 1; i < 1000; i++)
            {
                string path = Path.Combine(folder, stem + (i == 1 ? "" : " (" + i + ")") + extension);
                if (File.Exists(path) || Directory.Exists(path)) continue;
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) file.Write(data, 0, data.Length);
                return path;
            }
            throw new IOException(L.T("같은 이름의 파일이 너무 많아요."));
        }
    }

    // ── 847 두 폴더에서 바뀐 파일만 복사 ──
    internal static class FolderSync
    {
        internal sealed class Item
        {
            internal string Name;
            internal bool Overwrite, TargetNewer;
            internal long Size;
        }

        // 1단계 파일만(비교 표시와 같은 범위). 받는 쪽에 없거나 크기·시각이 다른 것.
        internal static List<Item> Plan(string from, string to)
        {
            var result = new List<Item>();
            foreach (FileInfo file in new DirectoryInfo(from).GetFiles())
            {
                if ((file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || file.Name.StartsWith("~$")) continue;
                var other = new FileInfo(Path.Combine(to, file.Name));
                if (Directory.Exists(other.FullName)) continue;
                double newer = other.Exists ? (other.LastWriteTimeUtc - file.LastWriteTimeUtc).TotalSeconds : 0;
                if (other.Exists && other.Length == file.Length && Math.Abs(newer) <= 2) continue;
                result.Add(new Item { Name = file.Name, Overwrite = other.Exists, TargetNewer = other.Exists && newer > 2, Size = file.Length });
            }
            return result.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // 덮어쓸 때는 받는 쪽 원래 파일을 to\_이전버전 에 먼저 남겨요. 반환: 복사한 수 · 못 한 이름
        internal static int Copy(string from, string to, IEnumerable<string> names, List<string> failed)
        {
            if (ProtectedFolders.IsBlocked(to)) throw new IOException(L.T("받는 폴더가 보호 폴더라 복사하지 않았어요."));
            int done = 0;
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            foreach (string name in names)
            {
                string source = Path.Combine(from, name), target = Path.Combine(to, name), temp = target + ".kankan-copy";
                try
                {
                    File.Copy(source, temp, false);
                    try
                    {
                        if (File.Exists(target))
                        {
                            string keep = Path.Combine(to, OldVersions.Folder);
                            Directory.CreateDirectory(keep);
                            string old = Path.Combine(keep, Path.GetFileNameWithoutExtension(name) + "_" + stamp + Path.GetExtension(name));
                            File.Replace(temp, target, old);
                        }
                        else File.Move(temp, target);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }   // 방금 만든 임시 복사본만
                    done++;
                }
                catch (IOException ex) { Program.Log("바뀐 파일 복사: " + ex.Message); failed.Add(name); }
                catch (UnauthorizedAccessException ex) { Program.Log("바뀐 파일 복사: " + ex.Message); failed.Add(name); }
            }
            return done;
        }
    }

    // ── 846 확장자 색 표시 ──
    internal static class ExtensionChip
    {
        private static bool? show;
        internal static bool Show
        {
            get
            {
                if (show == null)
                {
                    string value;
                    show = !(Store.ReadKV(Path.Combine(Store.Dir, "extchip.txt")).TryGetValue("show", out value) && value == "0");
                }
                return show.Value;
            }
            set { show = value; Store.SafeWrite(Path.Combine(Store.Dir, "extchip.txt"), new List<string> { "show=" + (value ? "1" : "0") }); }
        }

        internal static bool Of(string path, out string word, out Color color)
        {
            word = null; color = Color.Empty;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".pdf": word = "PDF"; color = Color.FromArgb(198, 40, 40); break;
                case ".xlsx": case ".xls": case ".xlsm": case ".csv": word = "XLS"; color = Color.FromArgb(27, 122, 61); break;
                case ".hwp": case ".hwpx": word = "HWP"; color = Color.FromArgb(0, 118, 168); break;
                case ".zip": case ".7z": case ".rar": word = "ZIP"; color = Color.FromArgb(150, 98, 0); break;
                case ".docx": case ".doc": word = "DOC"; color = Color.FromArgb(43, 87, 154); break;
                case ".pptx": case ".ppt": word = "PPT"; color = Color.FromArgb(183, 71, 42); break;
                default: return false;
            }
            return true;
        }

        // 이름 칸 오른쪽에 그리고, 쓴 너비를 돌려줘요(0 = 안 그림)
        internal static int Draw(Graphics g, Rectangle cell, string path, Font font)
        {
            string word; Color color;
            if (!Show || cell.Width < 170 || SystemInformation.HighContrast || !Of(path, out word, out color) || Directory.Exists(path)) return 0;
            using (var small = new Font(font.FontFamily, Math.Max(7f, font.SizeInPoints - 1.5f), FontStyle.Bold))
            {
                int wide = TextRenderer.MeasureText(g, word, small, Size.Empty, TextFormatFlags.NoPadding).Width + 8;
                int high = Math.Min(cell.Height - 4, small.Height + 2);
                var chip = new Rectangle(cell.Right - wide - 4, cell.Top + (cell.Height - high) / 2, wide, high);
                using (var brush = new SolidBrush(color)) RoundedChrome.Fill(g, brush, chip, 4);
                TextRenderer.DrawText(g, word, small, chip, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                return wide + 4;
            }
        }
    }

    // ── 목록을 보여 주고 고르게 하는 창(옛 버전·빈 폴더·바뀐 파일·PDF·사진이 같이 씀) ──
    internal sealed class PickDialog : Form
    {
        internal readonly Label Explain = new Label { Dock = DockStyle.Top, AutoSize = false, Padding = new Padding(0, 0, 0, 8) };
        internal readonly ListView List = new ListView { Dock = DockStyle.Fill, View = System.Windows.Forms.View.Details, CheckBoxes = true, FullRowSelect = true, ShowItemToolTips = true, HideSelection = false };
        internal readonly FlowLayoutPanel Extra = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Padding = new Padding(0, 8, 0, 0) };
        internal readonly Button Ok, Cancel;
        internal readonly ToolTip Tips = new ToolTip { AutoPopDelay = 20000 };

        internal PickDialog(string title, string explain, string okText, params string[] columns)
        {
            Text = title;
            Font = ExplorerTheme.UiFont(9.5f);
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            ShowInTaskbar = false; MinimizeBox = false; ShowIcon = false;
            Size = new Size((int)(720 * ExplorerTheme.Zoom), (int)(500 * ExplorerTheme.Zoom));
            Padding = new Padding(14, 12, 14, 12);
            Explain.Text = explain;
            Explain.Height = TextRenderer.MeasureText(explain, Font, new Size(Size.Width - 60, 0), TextFormatFlags.WordBreak).Height + 14;
            int first = Math.Max(240, Size.Width - 90 - (columns.Length - 1) * 150);
            for (int i = 0; i < columns.Length; i++) List.Columns.Add(columns[i], i == 0 ? first : 150);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
            Cancel = new RoundedButton { Text = L.T("취소"), AutoSize = true, MinimumSize = new Size(96, 34), DialogResult = DialogResult.Cancel, Kind = Kind.Normal };
            Ok = new RoundedButton { Text = okText, AutoSize = true, MinimumSize = new Size(140, 34), DialogResult = DialogResult.OK, Kind = Kind.Primary };
            buttons.Controls.Add(Cancel);
            buttons.Controls.Add(Ok);
            CancelButton = Cancel;
            Controls.Add(List);
            Controls.Add(Explain);
            Controls.Add(Extra);
            Controls.Add(buttons);
            MainForm.ApplySkinTo(this);
            List.BackColor = ExplorerTheme.Field;
            List.ForeColor = ExplorerTheme.Text;
        }

        internal ListViewItem Add(object tag, bool check, params string[] cells)
        {
            var item = new ListViewItem(cells) { Tag = tag, Checked = check, ToolTipText = cells[0] };
            List.Items.Add(item);
            return item;
        }

#if KANKAN_TESTS
        internal static Func<PickDialog, DialogResult> TestAnswer;
#endif
        internal DialogResult Ask(IWin32Window owner)
        {
#if KANKAN_TESTS
            if (TestAnswer != null) return TestAnswer(this);
#endif
            return ShowDialog(owner);
        }

        internal List<T> Picked<T>() { return List.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (T)i.Tag).ToList(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Tips.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static class Bundle864
    {
        internal static string SizeText(long bytes)
        {
            return bytes >= 1024 * 1024 ? (bytes / 1048576.0).ToString("0.0") + "MB" : Math.Max(1, bytes / 1024).ToString("N0") + "KB";
        }

#if KANKAN_TESTS
        internal static List<string> TestSaid;
#endif
        private static void Say(IWin32Window owner, string title, string text)
        {
#if KANKAN_TESTS
            if (TestSaid != null) { TestSaid.Add(text); return; }
#endif
            MessageBox.Show(owner, text, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static bool Usable(IWin32Window owner, string folder, string title)
        {
            if (folder == null || !Directory.Exists(folder)) { Say(owner, title, L.T("일반 폴더를 연 칸에서 눌러 주세요.")); return false; }
            if (ProtectedFolders.IsBlocked(folder)) { Say(owner, title, L.T("이 폴더는 보호 폴더라 정리할 수 없어요.")); return false; }
            return true;
        }

        // ── 843 ──
        internal static void CleanOldVersions(IWin32Window owner, string folder)
        {
            string title = L.T("옛 버전 파일 정리");
            if (!Usable(owner, folder, title)) return;
            if (String.Equals(Path.GetFileName(folder.TrimEnd('\\')), OldVersions.Folder, StringComparison.OrdinalIgnoreCase)) { Say(owner, title, L.T("여기는 이미 옛 버전을 모아 둔 폴더예요.")); return; }
            List<OldVersions.Group> groups;
            try { groups = OldVersions.Find(folder); }
            catch (Exception ex) { Say(owner, title, ex.Message); return; }
            if (groups.Count == 0) { Say(owner, title, L.T("옮길 옛 버전이 없어요.\n'보고서', '보고서_v2', '보고서 최종'처럼 이름이 비슷한 파일이 있을 때 정리해요.")); return; }
            using (var dlg = new PickDialog(title,
                L.T("이름이 비슷한 파일 중 가장 최근에 고친 것만 남기고, 체크한 것을 '_이전버전' 폴더로 옮겨요(지우지 않아요).\n남길 파일이 틀리면 체크를 풀어 주세요. 옮긴 뒤 Ctrl+Z 로 되돌릴 수 있어요."),
                L.T("체크한 것 옮기기"), L.T("옮길 옛 파일"), L.T("남는 최신 파일"), L.T("고친 때")))
            {
                foreach (OldVersions.Group g in groups)
                    foreach (FileInfo old in g.Old)
                        dlg.Add(old.FullName, true, old.Name, g.Keep.Name, old.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                if (dlg.Ask(owner) != DialogResult.OK) return;
                MoveOld(owner, folder, dlg.Picked<string>(), title);
            }
        }

        internal static void MoveOld(IWin32Window owner, string folder, List<string> picked, string title)
        {
            string keep = Path.Combine(folder, OldVersions.Folder);
            var move = picked.Where(p => !File.Exists(Path.Combine(keep, Path.GetFileName(p)))).ToArray();
            if (move.Length > 0)
            {
                Directory.CreateDirectory(keep);
                FileOps.Run(owner, FileOps.Move, move, keep);
            }
            if (move.Length < picked.Count)
                Say(owner, title, L.F("{0}개는 '_이전버전'에 같은 이름이 이미 있어 그대로 뒀어요.", picked.Count - move.Length));
        }

        // ── 844 ──
        internal static void CleanEmptyFolders(IWin32Window owner, string folder)
        {
            string title = L.T("빈 폴더 청소");
            if (!Usable(owner, folder, title)) return;
            if (FileOps.NoRecycleBin(folder)) { Say(owner, title, L.T("USB·네트워크처럼 휴지통이 없는 곳에서는 지우지 않아요.")); return; }
            Cursor.Current = Cursors.WaitCursor;
            var until = DateTime.UtcNow.AddSeconds(20);
            List<string> empty = EmptyFolders.Find(folder, () => DateTime.UtcNow > until);
            Cursor.Current = Cursors.Default;
            bool partial = DateTime.UtcNow > until;
            if (empty.Count == 0) { Say(owner, title, partial ? L.T("20초 안에 빈 폴더를 찾지 못했어요. 더 작은 폴더에서 눌러 주세요.") : L.T("이 폴더 아래에 빈 폴더가 없어요.")); return; }
            using (var dlg = new PickDialog(title,
                L.T("안에 파일이 하나도 없는 폴더예요. 체크한 것을 휴지통으로 보내요(휴지통에서 되살릴 수 있고, Ctrl+Z 도 돼요).")
                + (partial ? L.T("\n폴더가 많아 20초까지만 찾았어요.") : ""),
                L.T("휴지통으로 보내기"), L.T("빈 폴더")))
            {
                string root = folder.TrimEnd('\\') + "\\";
                foreach (string path in empty) dlg.Add(path, true, path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length) : path);
                if (dlg.Ask(owner) != DialogResult.OK) return;
                string[] go = dlg.Picked<string>().Where(EmptyFolders.StillEmpty).ToArray();
                if (go.Length > 0) FileOps.Run(owner, FileOps.Delete, go, null, false, true);
            }
        }

        // ── 845 PDF ──
        internal static void MergePdf(IWin32Window owner, string[] paths, string folder)
        {
            string title = L.T("PDF 합치기 · 쪽 빼기");
            var docs = new Dictionary<string, PdfMerge.Document>(StringComparer.OrdinalIgnoreCase);
            var skip = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                foreach (string path in paths) docs[path] = PdfMerge.Document.Open(path);
            }
            catch (Exception ex) { Say(owner, title, ex.Message); return; }
            finally { Cursor.Current = Cursors.Default; }

            using (var dlg = new PickDialog(title,
                L.T("위에서부터 순서대로 하나로 합쳐 새 PDF를 만들어요. 원본은 그대로예요.\n파일을 고르고 [▲ 위로]·[▼ 아래로]로 순서를 바꾸고, 뺄 쪽은 아래 칸에 2,4-6 처럼 적어요. 책갈피·입력 칸 기능은 빠질 수 있어요."),
                L.T("새 PDF 만들기"), L.T("파일"), L.T("쪽 수"), L.T("뺄 쪽")))
            {
                foreach (string path in paths.OrderBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase))
                    dlg.Add(path, true, Path.GetFileName(path), docs[path].PageCount.ToString(), "");
                var up = new RoundedButton { Text = L.T("▲ 위로"), AutoSize = true, MinimumSize = new Size(80, 32), Kind = Kind.Normal };
                var down = new RoundedButton { Text = L.T("▼ 아래로"), AutoSize = true, MinimumSize = new Size(80, 32), Kind = Kind.Normal };
                var label = new Label { Text = L.T("고른 파일에서 뺄 쪽:"), AutoSize = true, Margin = new Padding(12, 9, 4, 0) };
                var box = new TextBox { Width = 160, Margin = new Padding(0, 6, 0, 0) };
                box.BackColor = ExplorerTheme.Field; box.ForeColor = ExplorerTheme.Text;
                dlg.Tips.SetToolTip(box, L.T("예: 1 → 첫 쪽 빼기 · 2,4-6 → 2쪽과 4~6쪽 빼기"));
                Func<ListViewItem> current = () => dlg.List.SelectedItems.Count == 1 ? dlg.List.SelectedItems[0] : null;
                Action<int> shift = step =>
                {
                    ListViewItem item = current();
                    if (item == null) return;
                    int to = item.Index + step;
                    if (to < 0 || to >= dlg.List.Items.Count) return;
                    dlg.List.Items.Remove(item);
                    dlg.List.Items.Insert(to, item);
                    item.Selected = true;
                };
                up.Click += delegate { shift(-1); };
                down.Click += delegate { shift(1); };
                dlg.List.MultiSelect = false;
                dlg.List.SelectedIndexChanged += delegate { ListViewItem item = current(); box.Text = item == null ? "" : item.SubItems[2].Text; };
                box.TextChanged += delegate { ListViewItem item = current(); if (item != null) item.SubItems[2].Text = box.Text; };
                dlg.Extra.Controls.AddRange(new Control[] { up, down, label, box });
                dlg.List.Items[0].Selected = true;

                while (dlg.Ask(owner) == DialogResult.OK)
                {
                    var picks = new List<KeyValuePair<PdfMerge.Document, int[]>>();
                    string wrong = null;
                    foreach (ListViewItem item in dlg.List.Items)
                    {
                        if (!item.Checked) continue;
                        PdfMerge.Document doc = docs[(string)item.Tag];
                        HashSet<int> drop = PdfMerge.ParsePages(item.SubItems[2].Text, doc.PageCount);
                        if (drop == null) { wrong = item.Text; break; }
                        picks.Add(new KeyValuePair<PdfMerge.Document, int[]>(doc, Enumerable.Range(0, doc.PageCount).Where(i => !drop.Contains(i + 1)).ToArray()));
                    }
                    if (wrong != null) { Say(owner, title, L.F("「{0}」의 뺄 쪽을 다시 적어 주세요. 예: 2,4-6 (있는 쪽 번호만)", wrong)); continue; }
                    try
                    {
                        Cursor.Current = Cursors.WaitCursor;
                        int count = picks.Sum(p => p.Value.Length);
                        byte[] made = PdfMerge.Build(picks);
                        if (PdfMerge.Document.Parse(made, "merged").PageCount != count) throw new InvalidDataException(L.T("만든 PDF를 다시 읽어 보니 쪽 수가 달라 저장하지 않았어요."));
                        string first = Path.GetFileNameWithoutExtension((string)dlg.List.Items[0].Tag);
                        string path = NewFile.Write(folder, first + (picks.Count > 1 ? "_합침" : "_쪽뺌"), ".pdf", made);
                        Fx.Notify(L.F("✓ PDF {0}쪽 만듦: {1}", count, Path.GetFileName(path)));
                    }
                    catch (Exception ex) { Say(owner, title, ex.Message); }
                    finally { Cursor.Current = Cursors.Default; }
                    return;
                }
            }
        }

        // ── 845 사진 ──
        internal static void ShrinkPhotos(IWin32Window owner, string[] paths)
        {
            string title = L.T("사진 용량 줄이기");
            using (var dlg = new PickDialog(title,
                L.T("메일·메신저에 붙이기 좋게 '이름_작게.jpg'를 새로 만들어요. 원본은 그대로예요.\n줄여도 안 작아지는 사진은 만들지 않아요. 투명한 부분은 흰색이 돼요."),
                L.T("작은 사본 만들기"), L.T("사진"), L.T("지금 크기")))
            {
                foreach (string path in paths) dlg.Add(path, true, Path.GetFileName(path), SizeText(new FileInfo(path).Length));
                var label = new Label { Text = L.T("크기:"), AutoSize = true, Margin = new Padding(0, 9, 4, 0) };
                var size = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Margin = new Padding(0, 5, 0, 0) };
                size.Items.AddRange(new object[] { L.T("보통 (긴 쪽 1920 · 메일·메신저)"), L.T("크게 (긴 쪽 2560 · 확대해서 볼 때)"), L.T("아주 작게 (긴 쪽 1280)") });
                size.SelectedIndex = 0;
                size.BackColor = ExplorerTheme.Field; size.ForeColor = ExplorerTheme.Text;
                dlg.Extra.Controls.AddRange(new Control[] { label, size });
                if (dlg.Ask(owner) != DialogResult.OK) return;
                int longSide = size.SelectedIndex == 1 ? 2560 : size.SelectedIndex == 2 ? 1280 : 1920;
                long quality = size.SelectedIndex == 2 ? 75 : 82;
                int made = 0, same = 0, failed = 0;
                long before = 0, after = 0;
                Cursor.Current = Cursors.WaitCursor;
                foreach (string path in dlg.Picked<string>())
                {
                    try
                    {
                        string to = PhotoDiet.Shrink(path, longSide, quality);
                        if (to == null) { same++; continue; }
                        made++;
                        before += new FileInfo(path).Length;
                        after += new FileInfo(to).Length;
                    }
                    catch (Exception ex) { failed++; Program.Log("사진 줄이기: " + ex.Message); }
                }
                Cursor.Current = Cursors.Default;
                string text = made > 0 ? L.F("작은 사본 {0}개를 만들었어요: {1} → {2}", made, SizeText(before), SizeText(after)) : L.T("만든 사본이 없어요.");
                if (same > 0) text += "\n" + L.F("{0}개는 이미 작아서 건너뛰었어요.", same);
                if (failed > 0) text += "\n" + L.F("{0}개는 읽거나 저장하지 못했어요.", failed);
                Say(owner, title, text);
            }
        }

        // ── 847 바뀐 파일 복사 ──
        internal static void SyncFolders(IWin32Window owner, string first, string second, string firstName, string secondName)
        {
            string title = L.T("바뀐 파일만 복사");
            if (!Directory.Exists(first) || !Directory.Exists(second)) { Say(owner, title, L.T("두 칸의 폴더를 다시 확인해 주세요.")); return; }
            using (var dlg = new PickDialog(title,
                L.T("한쪽에만 있거나 더 새로 고친 파일을 다른 쪽에 복사해요. 지우는 것은 없고, 덮어쓰기 전 파일은 받는 쪽 '_이전버전'에 남겨요.\n폴더 안의 폴더는 복사하지 않아요. 받는 쪽이 더 새 파일은 체크를 풀어 뒀어요."),
                L.T("체크한 것 복사"), L.T("파일"), L.T("무엇"), L.T("크기")))
            {
                var way = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320 };
                way.Items.AddRange(new object[] { L.F("{0} → {1} 로 보내기", firstName, secondName), L.F("{0} → {1} 로 보내기", secondName, firstName) });
                way.BackColor = ExplorerTheme.Field; way.ForeColor = ExplorerTheme.Text;
                dlg.Extra.Controls.Add(way);
                string from = first, to = second;
                way.SelectedIndexChanged += delegate
                {
                    from = way.SelectedIndex == 0 ? first : second;
                    to = way.SelectedIndex == 0 ? second : first;
                    dlg.List.Items.Clear();
                    try
                    {
                        foreach (FolderSync.Item item in FolderSync.Plan(from, to))
                            dlg.Add(item.Name, !item.TargetNewer, item.Name, !item.Overwrite ? L.T("새로 복사") : item.TargetNewer ? L.T("받는 쪽이 더 새것") : L.T("덮어쓰기"), SizeText(item.Size));
                    }
                    catch (Exception ex) { Say(owner, title, ex.Message); }
                    dlg.Ok.Enabled = dlg.List.Items.Count > 0;
                };
                way.SelectedIndex = 0;
                if (dlg.Ask(owner) != DialogResult.OK) return;
                var failed = new List<string>();
                try
                {
                    Cursor.Current = Cursors.WaitCursor;
                    int done = FolderSync.Copy(from, to, dlg.Picked<string>(), failed);
                    Cursor.Current = Cursors.Default;
                    if (failed.Count > 0) Say(owner, title, L.F("{0}개 복사 · 못 한 것 {1}개: {2}", done, failed.Count, String.Join(", ", failed.Take(5).ToArray())));
                    else Fx.Notify(L.F("✓ {0}개 복사함", done));
                }
                catch (Exception ex) { Cursor.Current = Cursors.Default; Say(owner, title, ex.Message); }
            }
        }
    }

    // ── 파일 칸에 붙이는 부분 ──
    internal sealed partial class FileRows
    {
        // 고른 파일과 같은 확장자를 모두 골라요(폴더는 빼요). 고른 수를 돌려줘요.
        internal int SelectSameExtension()
        {
            FlushFill();
            var types = new HashSet<string>(SelectedPaths().Where(p => !Directory.Exists(p)).Select(p => Path.GetExtension(p)), StringComparer.OrdinalIgnoreCase);
            if (types.Count == 0) return 0;
            int count = 0;
            list.BeginUpdate();
            try
            {
                foreach (ListViewItem item in list.Items)
                {
                    string path = (string)item.Tag;
                    bool on = types.Contains(Path.GetExtension(path)) && !Directory.Exists(path);
                    item.Selected = on;
                    if (on) count++;
                }
            }
            finally { list.EndUpdate(); }
            list.Focus();
            return count;
        }

        // 오른쪽 클릭 [정리 도구] 묶음
        private ToolStripMenuItem BuildTidyMenu(out Action refresh)
        {
            var tidy = new ToolStripMenuItem(L.T("정리 도구"));
            tidy.ToolTipText = L.T("옛 버전·빈 폴더 정리, PDF 합치기, 사진 줄이기, 오늘 바뀐 파일");
            ToolStripItem same = tidy.DropDownItems.Add(L.T("같은 확장자 모두 고르기"), null, delegate { SelectSameExtension(); });
            ToolStripItem today = tidy.DropDownItems.Add(L.T("오늘 바뀐 파일 모아보기"), null, delegate
            {
                var window = FindForm() as MainForm;
                if (window != null) window.ShowTodayChanged();
            });
            tidy.DropDownItems.Add(new ToolStripSeparator());
            ToolStripItem merge = tidy.DropDownItems.Add(L.T("PDF 합치기 · 쪽 빼기…"), null, delegate
            {
                Bundle864.MergePdf(FindForm(), PickedOf(".pdf"), currentFolder);
                browser.RefreshView();
            });
            ToolStripItem shrink = tidy.DropDownItems.Add(L.T("사진 용량 줄이기…"), null, delegate
            {
                Bundle864.ShrinkPhotos(FindForm(), SelectedPaths().Where(p => File.Exists(p) && PhotoDiet.CanShrink(p)).ToArray());
                browser.RefreshView();
            });
            tidy.DropDownItems.Add(new ToolStripSeparator());
            ToolStripItem old = tidy.DropDownItems.Add(L.T("옛 버전 파일 정리…"), null, delegate
            {
                Bundle864.CleanOldVersions(FindForm(), currentFolder);
                browser.RefreshView();
            });
            ToolStripItem empty = tidy.DropDownItems.Add(L.T("빈 폴더 청소…"), null, delegate
            {
                Bundle864.CleanEmptyFolders(FindForm(), currentFolder);
                browser.RefreshView();
            });
            var chips = new ToolStripMenuItem(L.T("확장자 색 표시"), null, delegate
            {
                ExtensionChip.Show = !ExtensionChip.Show;
                var window = FindForm();
                if (window != null) window.Invalidate(true);
            });
            tidy.DropDownItems.Add(new ToolStripSeparator());
            tidy.DropDownItems.Add(chips);
            same.ToolTipText = L.T("파일 하나를 고르고 누르면 같은 종류(.pdf 등)가 모두 골라져요");
            today.ToolTipText = L.T("지금 폴더와 그 아래에서 오늘 고친 것만 새 창에 모아 보여 줘요");
            merge.ToolTipText = L.T("PDF를 Ctrl+클릭으로 여러 개 고른 뒤 누르면 하나로 합쳐요. 하나만 골라 쪽을 뺄 수도 있어요");
            shrink.ToolTipText = L.T("사진을 고른 뒤 누르면 메일에 붙이기 좋은 작은 사본을 만들어요");
            old.ToolTipText = L.T("'보고서_v2', '보고서 최종' 같은 옛 판을 _이전버전 폴더로 옮겨요. 옮기기 전에 목록을 보여 줘요");
            empty.ToolTipText = L.T("파일이 하나도 없는 폴더를 찾아 휴지통으로 보내요. 보내기 전에 목록을 보여 줘요");
            chips.ToolTipText = L.T("PDF·XLS·HWP·ZIP 같은 색 딱지를 이름 옆에 보여 줘요(눌러서 켜고 끄기)");
            refresh = delegate
            {
                string[] paths = SelectedPaths();
                bool here = currentFolder != null && Directory.Exists(currentFolder);
                same.Enabled = paths.Any(File.Exists);
                merge.Enabled = here && PickedOf(".pdf").Length > 0;
                shrink.Enabled = paths.Any(p => File.Exists(p) && PhotoDiet.CanShrink(p));
                old.Enabled = empty.Enabled = here && !ProtectedFolders.IsBlocked(currentFolder);
                chips.Checked = ExtensionChip.Show;
            };
            return tidy;
        }

        private string[] PickedOf(string extension)
        {
            return SelectedPaths().Where(p => p.EndsWith(extension, StringComparison.OrdinalIgnoreCase) && File.Exists(p)).ToArray();
        }
    }
}
