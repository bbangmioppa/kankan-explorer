using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KanKan
{
    // 12/7 아이디어 3: zip 안의 목록만 읽기. 파일 끝의 '목차'만 읽으므로 몇 GB짜리도 빠르고, 아무것도 풀지 않는다.
    internal sealed class ZipEntryInfo
    {
        public string Name;
        public long Length;
        public DateTime Time;
        public bool Encrypted;
    }

    internal sealed class ZipListing
    {
        public string Problem;           // 목록을 못 읽은 이유(쉬운 말). null이면 정상
        public List<ZipEntryInfo> Entries = new List<ZipEntryInfo>();
        public long Total;               // 목차에 적힌 항목 수
        public int Files, Folders, Encrypted;
        public long Unpacked;
        public bool Capped;              // 너무 많아 앞부분만
    }

    internal static class ZipPeek
    {
        internal const int EntryLimit = 200000;
        private const long DirectoryLimit = 64L * 1024 * 1024;

        internal static ZipListing Read(string path, Func<bool> cancelled)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return Read(stream, cancelled);
        }

        internal static ZipListing Read(Stream stream, Func<bool> cancelled)
        {
            var list = new ZipListing();
            long length = stream.Length;
            if (length == 0) return Fail(list, L.T("빈 파일(0바이트)이에요."));
            var tail = Block(stream, Math.Max(0, length - 65557), (int)Math.Min(length, 65557));
            int end = -1;
            for (int i = tail.Length - 22; i >= 0; i--)
                if (tail[i] == 'P' && tail[i + 1] == 'K' && tail[i + 2] == 5 && tail[i + 3] == 6) { end = i; break; }
            if (end < 0)
            {
                var head = Block(stream, 0, (int)Math.Min(4, length));
                return Fail(list, head.Length >= 2 && head[0] == 'P' && head[1] == 'K'
                    ? L.T("압축 파일 끝부분이 없어요. 깨졌거나 아직 다 복사·내려받지 못한 것 같아요.")
                    : L.T("이름은 압축 파일이지만 실제로는 zip 형식이 아니에요."));
            }
            long endAt = length - tail.Length + end;
            long total = BitConverter.ToUInt16(tail, end + 10);
            long size = BitConverter.ToUInt32(tail, end + 12);
            long offset = BitConverter.ToUInt32(tail, end + 16);
            int disk = BitConverter.ToUInt16(tail, end + 4);
            long directoryEnd = endAt;
            if (total == 0xFFFF || size == 0xFFFFFFFFL || offset == 0xFFFFFFFFL)
            {
                // 큰 압축(zip64): 20바이트 앞의 위치표 → 진짜 끝 기록
                if (endAt >= 20)
                {
                    var locator = Block(stream, endAt - 20, 20);
                    if (BitConverter.ToUInt32(locator, 0) == 0x07064b50)
                    {
                        long at = BitConverter.ToInt64(locator, 8);
                        // 앞에 다른 것이 붙은 파일이면 적힌 위치가 어긋남 → 위치표 바로 앞도 본다
                        foreach (long candidate in new[] { at, endAt - 20 - 56 })
                        {
                            if (candidate < 0 || candidate + 56 > length) continue;
                            var big = Block(stream, candidate, 56);
                            if (BitConverter.ToUInt32(big, 0) != 0x06064b50) continue;
                            total = BitConverter.ToInt64(big, 32);
                            size = BitConverter.ToInt64(big, 40);
                            directoryEnd = candidate;
                            disk = 0;
                            break;
                        }
                    }
                }
            }
            if (disk != 0 && disk != 0xFFFF) return Fail(list, L.T("여러 조각으로 나눈 압축(분할 압축)이라 목록을 못 읽어요."));
            list.Total = total;
            if (total == 0) return list;
            if (size <= 0 || size > directoryEnd) return Fail(list, L.T("압축 파일의 목차가 깨졌어요."));
            if (size > DirectoryLimit) return Fail(list, L.F("안에 든 파일이 너무 많아서({0}개) 목록을 읽지 않았어요.", total.ToString("N0")));
            var directory = Block(stream, directoryEnd - size, (int)size);
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int p = 0;
            while (p + 46 <= directory.Length && BitConverter.ToUInt32(directory, p) == 0x02014b50)
            {
                if (cancelled != null && (list.Entries.Count & 2047) == 0 && cancelled()) throw new OperationCanceledException();
                if (list.Entries.Count >= EntryLimit) { list.Capped = true; break; }
                int flags = BitConverter.ToUInt16(directory, p + 8);
                ushort time = BitConverter.ToUInt16(directory, p + 12), date = BitConverter.ToUInt16(directory, p + 14);
                long unpacked = BitConverter.ToUInt32(directory, p + 24);
                int nameLength = BitConverter.ToUInt16(directory, p + 28), extra = BitConverter.ToUInt16(directory, p + 30), comment = BitConverter.ToUInt16(directory, p + 32);
                if (p + 46 + nameLength + extra + comment > directory.Length) break;
                // 이름 글자판은 '풀기'(ZipArchive + Encoding.Default)와 똑같이 읽어야 고른 이름이 맞는다
                string name = ((flags & 0x800) != 0 ? Encoding.UTF8 : Encoding.Default).GetString(directory, p + 46, nameLength).Replace('\\', '/');
                if (unpacked == 0xFFFFFFFFL)
                    for (int x = p + 46 + nameLength; x + 4 <= p + 46 + nameLength + extra; x += 4 + BitConverter.ToUInt16(directory, x + 2))
                        if (BitConverter.ToUInt16(directory, x) == 1 && x + 12 <= directory.Length) { unpacked = BitConverter.ToInt64(directory, x + 4); break; }
                var entry = new ZipEntryInfo { Name = name, Length = unpacked, Encrypted = (flags & 1) != 0, Time = DosTime(date, time) };
                list.Entries.Add(entry);
                for (int slash = name.IndexOf('/'); slash > 0; slash = name.IndexOf('/', slash + 1)) folders.Add(name.Substring(0, slash));
                if (!name.EndsWith("/"))
                {
                    list.Files++;
                    if (unpacked > 0 && list.Unpacked < Int64.MaxValue - unpacked) list.Unpacked += unpacked;
                    if (entry.Encrypted) list.Encrypted++;
                }
                p += 46 + nameLength + extra + comment;
            }
            list.Folders = folders.Count;
            if (list.Entries.Count == 0) return Fail(list, L.T("압축 파일의 목차가 깨졌어요."));
            // 한도가 아닌데 목차가 중간에 끊긴 건 '너무 많음'이 아니라 깨진 것
            if (!list.Capped && total != 0xFFFF && list.Entries.Count < total) return Fail(list, L.T("압축 파일의 목차가 깨졌어요."));
            return list;
        }

        private static ZipListing Fail(ZipListing list, string why) { list.Problem = why; return list; }

        private static byte[] Block(Stream stream, long at, int count)
        {
            var bytes = new byte[count];
            stream.Position = at;
            int done = 0, n;
            while (done < count && (n = stream.Read(bytes, done, count - done)) > 0) done += n;
            if (done < count) Array.Resize(ref bytes, done);
            return bytes;
        }

        private static DateTime DosTime(int date, int time)
        {
            try { return new DateTime(1980 + (date >> 9), (date >> 5) & 15, date & 31, time >> 11, (time >> 5) & 63, Math.Min(59, (time & 31) * 2)); }
            catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
        }
    }

    internal sealed partial class PreviewPanel
    {
        private const int ZipPreviewLines = 300;

        // zip 미리보기: 크기와 상관없이 목차만 읽어서 보여 줌
        private static void ZipPreview(string path, SlowRead job, PreviewData result)
        {
            ZipListing zip;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (job != null) job.Attach(stream);
                try { zip = ZipPeek.Read(stream, () => job != null && job.Cancelled); }
                finally { if (job != null) job.Detach(); }
            }
            if (zip.Problem != null)
            {
                result.Summary += L.T("\n압축 안의 목록을 못 읽었어요");
                result.Body = L.F("{0}\r\n\r\n파일은 건드리지 않았어요.", zip.Problem);
                result.Unreadable = true;
                return;
            }
            result.Summary += L.F("\n압축 파일 · 파일 {0}개{1} · 풀면 {2}{3}", zip.Files.ToString("N0"), (zip.Folders > 0 ? L.F(" · 폴더 {0}개", zip.Folders.ToString("N0")) : ""), FormatSize(zip.Unpacked), (zip.Capped ? L.T(" (앞부분만 셈)") : ""));
            if (zip.Encrypted > 0) result.Summary += L.F("\n🔒 암호가 걸린 파일 {0}개", zip.Encrypted.ToString("N0"));
            var body = new StringBuilder(L.T("압축 안의 목록 · 파일을 풀지 않았어요\r\n"));
            if (zip.Encrypted > 0) body.Append(L.T("[암호] 표시는 암호가 걸린 파일이에요. 칸칸은 암호 압축을 풀지 못해요.\r\n"));
            body.Append("\r\n");
            if (zip.Entries.Count == 0) body.Append(L.T("비어 있는 압축 파일이에요."));
            var files = zip.Entries.Where(e => !e.Name.EndsWith("/")).Take(ZipPreviewLines).ToList();
            foreach (var entry in files.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                string name = entry.Name.Length > 180 ? "…" + entry.Name.Substring(entry.Name.Length - 180) : entry.Name;
                body.Append(entry.Encrypted ? L.T("[암호] ") : "").Append(name.Replace('/', '\\')).Append("   ").Append(FormatSize(entry.Length)).Append("\r\n");
            }
            if (zip.Files > files.Count) body.Append(L.T("… 외 ")).Append((zip.Files - files.Count).ToString("N0")).Append(L.T("개 더 · 파일을 두 번 누르면 폴더별로 볼 수 있어요"));
            result.Body = body.ToString();
            // 870: 같은 목록을 파일 종류 아이콘이 붙은 표로도(로컬·공유 폴더·G: 모두)
            result.ZipRows = files.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(e => new KeyValuePair<string, long>((e.Encrypted ? L.T("[암호] ") : "") + e.Name.Replace('/', '\\'), e.Length)).ToList();
            result.ZipMore = zip.Files > files.Count ? zip.Files - files.Count : 0;
        }

        // 870: zip 안 목록을 아이콘 표로 보여 줌. 글 칸(text) 위에 덮어서 글 칸 자리·크기·확대 단추 흐름은 그대로 둠.
        private System.Windows.Forms.ListView zipList;
        private static System.Windows.Forms.ImageList zipIcons;
        internal bool TestZipListVisible { get { return zipList != null && zipList.Visible && text.Visible; } }
        internal int TestZipListIcons { get { return zipList == null ? 0 : zipList.Items.Cast<System.Windows.Forms.ListViewItem>().Count(i => i.ImageIndex >= 0); } }

        private void ShowZipRows(PreviewData data)
        {
            List<KeyValuePair<string, long>> rows = data != null && text.Visible ? data.ZipRows : null;
            if (rows == null || rows.Count == 0) { if (zipList != null) zipList.Visible = false; return; }
            if (zipIcons == null) zipIcons = new System.Windows.Forms.ImageList { ColorDepth = System.Windows.Forms.ColorDepth.Depth32Bit, ImageSize = new System.Drawing.Size(16, 16) };
            if (zipList == null)
            {
                zipList = new System.Windows.Forms.ListView
                {
                    View = System.Windows.Forms.View.Details, FullRowSelect = true, HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable,
                    BorderStyle = System.Windows.Forms.BorderStyle.None, Dock = System.Windows.Forms.DockStyle.Fill, SmallImageList = zipIcons,
                    MultiSelect = false, HideSelection = true, AccessibleName = L.T("압축 안의 목록")
                };
                zipList.Columns.Add(L.T("이름"), 220);
                zipList.Columns.Add(L.T("크기"), 80, System.Windows.Forms.HorizontalAlignment.Right);
                zipList.Resize += delegate { if (zipList.Columns.Count == 2) zipList.Columns[0].Width = Math.Max(120, zipList.ClientSize.Width - zipList.Columns[1].Width - 4); };
                text.Controls.Add(zipList);
            }
            zipList.BackColor = text.BackColor;   // 지금 스킨의 글 칸 색 그대로 → 어느 스킨에서도 읽힘
            zipList.ForeColor = text.ForeColor;
            zipList.Font = text.Font;
            zipList.BeginUpdate();
            zipList.Items.Clear();
            foreach (var row in rows)
            {
                string ext = Path.GetExtension(row.Key).ToLowerInvariant();
                if (!zipIcons.Images.ContainsKey(ext))
                {
                    try { using (var icon = Native.FileTypeIcon(ext, false)) if (icon != null) zipIcons.Images.Add(ext, icon.ToBitmap()); }
                    catch (Exception) { }
                }
                var item = new System.Windows.Forms.ListViewItem(row.Key, zipIcons.Images.IndexOfKey(ext));
                item.SubItems.Add(FormatSize(row.Value));
                zipList.Items.Add(item);
            }
            if (data.ZipMore > 0) zipList.Items.Add(new System.Windows.Forms.ListViewItem(L.F("… 외 {0}개 더 · 파일을 두 번 누르면 폴더별로 볼 수 있어요", data.ZipMore.ToString("N0"))));
            zipList.EndUpdate();
            zipList.Columns[0].Width = Math.Max(120, zipList.ClientSize.Width - zipList.Columns[1].Width - 4);
            zipList.Visible = true;
        }
    }
}
