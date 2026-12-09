// 12/8 오른쪽 클릭 '압축하기'·'압축 풀기'(zip만). Windows 기본 기능(System.IO.Compression)만 써요. C# 5 문법.
// 원칙: 있는 파일은 절대 덮어쓰지 않음(이름 뒤에 (2)) · 임시 이름에 다 만든 뒤 바꿔 넣음 · 취소·실패하면 임시 것만 지움.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed class ZipResult
    {
        public List<string> Made = new List<string>();   // 새로 생긴 zip 또는 폴더
        public int Links, Skipped, Locked;               // 안 담은 바로 연결 폴더 · 위험하거나 못 만드는 이름 · 암호
        public bool Cancelled;
        public string Error;
    }

    internal static class ZipWork
    {
        // name.ext → name (2).ext … 파일·폴더 어느 쪽과도 안 겹치는 경로
        internal static string FreeName(string folder, string name, string extension)
        {
            for (int i = 1; ; i++)
            {
                string path = Path.Combine(folder, name + (i == 1 ? "" : " (" + i + ")") + extension);
                if (!File.Exists(path) && !Directory.Exists(path)) return path;
            }
        }

        // 하나면 그 이름(파일은 확장자 뺌), 여러 개면 지금 폴더 이름
        internal static string ZipBaseName(string[] sources, string folder)
        {
            string path = (sources.Length == 1 ? sources[0] : folder).TrimEnd('\\', '/');
            string name = sources.Length == 1 && !Directory.Exists(path) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
            return String.IsNullOrEmpty(name) || name.IndexOf(':') >= 0 ? L.T("압축 파일") : name;
        }

        private sealed class Item { public string Path, Name; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]   // 시각 3개는 4바이트 맞춤
        private struct FindData
        {
            public uint Attributes;
            public long Created, Accessed, Written;
            public uint SizeHigh, SizeLow, ReparseTag, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindFirstFileW(string path, out FindData data);
        [DllImport("kernel32.dll")] private static extern bool FindClose(IntPtr handle);

        // 정션·심볼릭 링크만 '바로 연결'로 봄(OneDrive 폴더도 같은 속성이 붙을 수 있어 종류까지 확인)
        private static bool IsLink(DirectoryInfo dir)
        {
            if ((dir.Attributes & FileAttributes.ReparsePoint) == 0) return false;
            FindData data;
            IntPtr h = FindFirstFileW(dir.FullName, out data);
            if (h == new IntPtr(-1)) return true;
            FindClose(h);
            return data.ReparseTag == 0xA0000003 || data.ReparseTag == 0xA000000C;
        }

        internal static ZipResult Compress(string[] sources, string folder, Func<bool> cancelled, Action<long, long, string> progress)
        {
            var result = new ZipResult();
            string temp = null, current = "";
            try
            {
                var items = new List<Item>();
                long total = 0;
                foreach (string source in sources)
                {
                    if (cancelled()) { result.Cancelled = true; return result; }
                    current = source;
                    string name = Path.GetFileName(source.TrimEnd('\\', '/'));
                    if (File.Exists(source)) { items.Add(new Item { Path = source, Name = name }); total += new FileInfo(source).Length; continue; }
                    if (!Directory.Exists(source)) { result.Error = L.F("'{0}'을(를) 찾지 못했어요.", name); return result; }
                    var stack = new Stack<KeyValuePair<DirectoryInfo, string>>();
                    stack.Push(new KeyValuePair<DirectoryInfo, string>(new DirectoryInfo(source), name + "/"));
                    while (stack.Count > 0)
                    {
                        if (cancelled()) { result.Cancelled = true; return result; }
                        var next = stack.Pop();
                        current = next.Key.FullName;
                        bool empty = true;
                        foreach (FileSystemInfo child in next.Key.EnumerateFileSystemInfos())
                        {
                            empty = false;
                            var sub = child as DirectoryInfo;
                            if (sub == null) { items.Add(new Item { Path = child.FullName, Name = next.Value + child.Name }); total += ((FileInfo)child).Length; }
                            else if (IsLink(sub)) result.Links++;
                            else stack.Push(new KeyValuePair<DirectoryInfo, string>(sub, next.Value + sub.Name + "/"));
                        }
                        if (empty) items.Add(new Item { Name = next.Value });
                    }
                }
                temp = Path.Combine(folder, "~kk" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                var buffer = new byte[131072];
                long done = 0;
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
                    foreach (Item item in items)
                    {
                        if (cancelled()) break;
                        if (item.Path == null) { zip.CreateEntry(item.Name); continue; }
                        current = item.Path;
                        progress(done, total, Path.GetFileName(item.Path));
                        using (var input = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            ZipArchiveEntry entry = zip.CreateEntry(item.Name, CompressionLevel.Optimal);
                            DateTime written = File.GetLastWriteTime(item.Path);
                            if (written.Year >= 1980 && written.Year <= 2107) entry.LastWriteTime = written;
                            using (Stream into = entry.Open())
                            {
                                int read;
                                while (!cancelled() && (read = input.Read(buffer, 0, buffer.Length)) > 0)
                                {
                                    into.Write(buffer, 0, read);
                                    done += read;
                                    progress(done, total, Path.GetFileName(item.Path));
                                    SlowTest.At("zip", item.Path);
                                }
                            }
                        }
                    }
                if (cancelled()) { result.Cancelled = true; return result; }
                string name2 = ZipBaseName(sources, folder);
                string final;
                for (int tries = 0; ; tries++)
                {
                    final = FreeName(folder, name2, ".zip");
                    try { File.Move(temp, final); break; }
                    catch (IOException) { if (tries >= 5) throw; Thread.Sleep(200); }
                }
                FileOps.MarkOwnWrite(final);
                result.Made.Add(final);
            }
            catch (Exception ex)
            {
                result.Error = L.F("압축 파일을 만들지 않았어요.\n{0}{1}", (current.Length > 0 ? "'" + Path.GetFileName(current.TrimEnd('\\')) + "' · " : ""), ex.Message);
            }
            finally { if (temp != null) Cleanup(() => { if (File.Exists(temp)) File.Delete(temp); }); }
            return result;
        }

        private static readonly string[] Reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        // 압축 안의 이름이 푸는 폴더 밖으로 나가거나(zip slip) Windows에서 못 쓰는 것이면 false
        internal static bool SafeName(string name)
        {
            if (String.IsNullOrEmpty(name)) return false;
            string trimmed = name.Replace('\\', '/');
            if (trimmed.EndsWith("/")) trimmed = trimmed.Substring(0, trimmed.Length - 1);
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (string part in trimmed.Split('/'))
            {
                if (part.TrimEnd(' ', '.').Length == 0) return false;   // 빈 칸(\\로 시작) · . · ..
                if (part.IndexOfAny(bad) >= 0) return false;            // : 포함(드라이브·숨은 흐름)
                if (Reserved.Contains(part.Split('.')[0].TrimEnd(' '), StringComparer.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        // 압축마다 parent 아래 '압축 이름' 새 폴더에 풀어요.
        internal static ZipResult Extract(string[] zips, string parent, Func<bool> cancelled, Action<long, long, string> progress)
        {
            var result = new ZipResult();
            foreach (string zip in zips)
            {
                if (cancelled()) { result.Cancelled = true; break; }
                string error = ExtractOne(zip, parent, cancelled, progress, result);
                if (error != null) { result.Error = L.F("'{0}' 을(를) 풀지 않았어요.\n{1}", Path.GetFileName(zip), error); break; }
            }
            return result;
        }

        private static string ExtractOne(string zipPath, string parent, Func<bool> cancelled, Action<long, long, string> progress, ZipResult result)
        {
            string temp = null;
            try
            {
                ZipListing listing = ZipPeek.Read(zipPath, cancelled);
                if (listing.Problem != null) return listing.Problem;
                if (listing.Capped) return L.T("안에 든 파일이 너무 많아요. 다른 압축 프로그램으로 풀어 주세요.");
                var locked = new HashSet<string>(listing.Entries.Where(e => e.Encrypted).Select(e => e.Name), StringComparer.Ordinal);
                if (listing.Files > 0 && locked.Count >= listing.Files) return L.T("암호가 걸린 압축이에요. 압축 프로그램에서 암호를 넣고 풀어 주세요.");
                string zone = null;
                try { zone = RecentDownload.ReadZone(zipPath); } catch (Exception) { }
                temp = Path.Combine(parent, "~kk" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                Directory.CreateDirectory(temp);
                string root = Path.GetFullPath(temp) + "\\";
                var buffer = new byte[131072];
                long done = 0, total = listing.Unpacked;
                using (var input = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var archive = new ZipArchive(input, ZipArchiveMode.Read, false, Encoding.Default))
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (cancelled()) break;
                        string name = entry.FullName.Replace('\\', '/');
                        if (locked.Contains(name)) { result.Locked++; continue; }
                        if (!SafeName(name)) { result.Skipped++; continue; }
                        string destination;
                        try
                        {
                            destination = Path.GetFullPath(root + name.TrimEnd('/').Replace('/', '\\'));
                            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { result.Skipped++; continue; }
                            if (name.EndsWith("/")) { Directory.CreateDirectory(destination); continue; }
                            string folder = Path.GetDirectoryName(destination);
                            Directory.CreateDirectory(folder);
                            if (File.Exists(destination) || Directory.Exists(destination))
                                destination = FreeName(folder, Path.GetFileNameWithoutExtension(destination), Path.GetExtension(destination));
                        }
                        catch (PathTooLongException) { result.Skipped++; continue; }
                        catch (IOException) { if (cancelled()) break; result.Skipped++; continue; }   // 같은 이름의 파일·폴더가 겹침
                        progress(done, total, Path.GetFileName(destination));
                        long wrote = 0;
                        FileStream output;
                        try { output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                        catch (PathTooLongException) { result.Skipped++; continue; }
                        using (output)
                        using (Stream source = entry.Open())
                        {
                            int read;
                            while (!cancelled() && (read = source.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                output.Write(buffer, 0, read);
                                wrote += read; done += read;
                                progress(done, total, Path.GetFileName(destination));
                                SlowTest.At("unzip", destination);
                            }
                        }
                        if (cancelled()) break;
                        if (wrote != entry.Length) return L.F("압축 파일이 깨졌어요({0}).", Path.GetFileName(destination));
                        try { File.SetLastWriteTime(destination, entry.LastWriteTime.LocalDateTime); } catch (Exception) { }
                        MarkZone(destination, zone, zipPath);
                    }
                if (cancelled()) { result.Cancelled = true; return null; }
                string baseName = Path.GetFileNameWithoutExtension(zipPath).TrimEnd(' ', '.');
                if (baseName.Length == 0) baseName = L.T("압축 풀기");
                string final = null;
                for (int tries = 0; ; tries++)
                {
                    final = FreeName(parent, baseName, "");
                    try { Directory.Move(temp, final); break; }
                    catch (IOException) { if (tries >= 10) throw; Thread.Sleep(200); }   // 백신이 잠깐 잡는 경우
                }
                temp = null;
                FileOps.MarkOwnWrite(final);
                result.Made.Add(final);
                return null;
            }
            catch (OperationCanceledException) { result.Cancelled = true; return null; }
            catch (InvalidDataException) { return L.T("압축 파일이 깨졌거나 칸칸이 못 푸는 방식이에요."); }
            catch (Exception ex) { return ex.Message; }
            finally { if (temp != null) Cleanup(() => { if (Directory.Exists(temp)) Directory.Delete(temp, true); }); }
        }

        // 임시 것 지우기: 백신이 잠깐 붙잡는 경우가 있어 몇 번 다시 해 봄
        private static void Cleanup(Action delete)
        {
            for (int tries = 0; tries < 5; tries++)
                try { delete(); return; }
                catch (Exception) { Thread.Sleep(200); }
        }

        // 인터넷에서 받은 압축이면 푼 파일에도 '받은 파일' 표시를 남겨 Windows의 경고가 계속 뜨게 함(탐색기와 같음)
        private static void MarkZone(string path, string zone, string zipPath)
        {
            if (zone == null) return;
            string id = zone.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l == "ZoneId=3" || l == "ZoneId=4");
            if (id == null) return;
            try
            {
                using (var handle = RecentDownload.CreateFileW(path + ":Zone.Identifier", 0x40000000, 7, IntPtr.Zero, 2, 0, IntPtr.Zero))
                {
                    if (handle.IsInvalid) return;
                    byte[] bytes = Encoding.UTF8.GetBytes("[ZoneTransfer]\r\n" + id + "\r\nReferrerUrl=" + zipPath + "\r\n");
                    using (var stream = new FileStream(handle, FileAccess.Write)) stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception) { }   // USB(FAT)처럼 표시를 못 남기는 곳
        }
    }

    // 뒤에서 압축·풀기: 작은 진행 창(막대·취소). 칸칸은 계속 쓸 수 있어요.
    internal sealed class ZipProgressForm : Form
    {
        private readonly Label line = new Label { UseMnemonic = false, AutoEllipsis = true };
        private readonly ProgressBar bar = new ProgressBar { Maximum = 1000 };
        private readonly RoundedButton stop = new RoundedButton { Text = L.T("취소") };
        private volatile bool cancel;
        private Thread work;
        private int shown = Environment.TickCount - 1000;
        internal ZipResult Result;   // 끝나기 전엔 null

        private ZipProgressForm(string title)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = ExplorerTheme.UiFont(9.5f);
            ClientSize = new Size(420, 118);
            line.SetBounds(14, 12, 392, 22);
            bar.SetBounds(14, 40, 392, 18);
            stop.SetBounds(310, 70, 96, 36);
            line.Text = L.T("준비 중…");
            Controls.AddRange(new Control[] { line, bar, stop });
            CancelButton = stop;
            stop.Click += delegate { Stop(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (Result != null) return;
                Stop();
                if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true;   // 임시 파일을 지운 뒤 저절로 닫힘
                else if (work != null) work.Join(3000);                           // 칸칸을 끌 때: 임시 파일 지울 시간
            };
            MainForm.ApplySkinTo(this);
        }

        private void Stop() { cancel = true; stop.Enabled = false; line.Text = L.T("멈추는 중…"); }

        internal static ZipProgressForm Start(Form owner, string title, Func<Func<bool>, Action<long, long, string>, ZipResult> job, Action<ZipResult> done)
        {
            var form = new ZipProgressForm(title);
            form.Show(owner);
            IntPtr unused = form.Handle;
            form.work = new Thread(delegate()
            {
                ZipResult result;
                try { result = job(() => form.cancel, form.Progress); }
                catch (Exception ex) { result = new ZipResult { Error = ex.Message }; }
                try
                {
                    form.BeginInvoke((MethodInvoker)delegate
                    {
                        form.Result = result;
                        form.Close();
                        form.Dispose();
                        done(result);
                    });
                }
                catch (InvalidOperationException) { }   // 창이 이미 닫힘
            }) { IsBackground = true, Name = "KanKan zip" };
            form.work.Start();
            return form;
        }

        private void Progress(long done, long total, string name)
        {
            if (unchecked(Environment.TickCount - shown) < 120) return;
            shown = Environment.TickCount;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (cancel || Result != null) return;
                    int value = total <= 0 ? 0 : (int)Math.Min(1000, done * 1000.0 / total);
                    bar.Value = value;
                    line.Text = value / 10 + "% · " + name;
                });
            }
            catch (InvalidOperationException) { }
        }
    }
}
