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
        public int Clashed, Replaced;                     // 871: 이름이 겹쳐 건너뛴 것 · 덮어쓴 것
        public bool Cancelled;
        public string Error;
    }

    // 871: 압축을 풀 때 이름이 겹치면 어떻게 할지
    internal enum ZipClash { Rename = 0, SkipOnce = 1, Skip = 2, Overwrite = 3 }

    internal static class ZipWork
    {
        // 871: '항상 적용'으로 기억한 방법(-1 = 매번 묻기). 세션 파일 zipClash= 에 저장
        internal static int Remembered = -1;
        internal static readonly string[] ClashLabels = { "자동 이름 바꿔 풀기", "이번만 건너뛰기", "항상 건너뛰기", "항상 덮어쓰기" };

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
        internal static bool IsLink(DirectoryInfo dir)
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
                if (part.Length == 0 || part != part.TrimEnd(' ', '.')) return false;   // 빈 칸(\\로 시작) · . · ..
                if (part.IndexOfAny(bad) >= 0) return false;            // : 포함(드라이브·숨은 흐름)
                if (Reserved.Contains(part.Split('.')[0].TrimEnd(' '), StringComparer.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        internal sealed class EntryNames
        {
            private readonly Dictionary<string, bool> names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            private readonly string root;
            internal EntryNames(string root = null) { this.root = root; }

            // 같은 폴더의 여러 항목은 허용하고 파일 중복·파일/폴더 충돌은 막는다.
            internal bool Add(string relative)
            {
                string[] parts = relative.TrimEnd('/').Split('/');
                string prefix = "";
                for (int i = 0; i < parts.Length; i++)
                {
                    prefix = prefix.Length == 0 ? parts[i] : prefix + "/" + parts[i];
                    bool folder = i < parts.Length - 1 || relative.EndsWith("/");
                    bool oldFolder;
                    if (names.TryGetValue(prefix, out oldFolder) && (!oldFolder || !folder)) return false;
                    if (root != null)
                    {
                        string path = Path.Combine(root, prefix.Replace('/', '\\'));
                        if (File.Exists(path) || (Directory.Exists(path) && (!folder || IsLink(new DirectoryInfo(path))))) return false;
                    }
                    names[prefix] = folder;
                }
                return true;
            }
        }

        internal sealed class Conflicts
        {
            private readonly List<string> examples = new List<string>();
            internal int Count { get; private set; }
            internal ZipClash Choice = ZipClash.Rename;   // 871: 확인 창에서 고른 방법(기본 = 이름 바꿔 풀기)
            internal string List
            {
                get { return String.Join("\n", examples) + (Count > examples.Count ? "\n" + L.F("외 {0}개", Count - examples.Count) : ""); }
            }
            internal void Add(string name)
            {
                Count++;
                if (examples.Count < 8) examples.Add(name);
            }
            internal string Message(string policy)
            {
                string more = Count > examples.Count ? "\n" + L.F("외 {0}개", Count - examples.Count) : "";
                return L.F("이름이 겹치는 항목 {0}개를 발견했어요.", Count) + "\n\n" +
                    String.Join("\n", examples) + more + "\n\n" + policy + "\n" + L.T("압축을 계속 풀까요?");
            }
        }

        private static string ExtractBase(string zip)
        {
            string name = Path.GetFileNameWithoutExtension(zip).TrimEnd(' ', '.');
            return name.Length == 0 ? L.T("압축 풀기") : name;
        }

        private static void CheckConflicts(string[] zips, string parent, Func<bool> cancelled, Conflicts conflicts)
        {
            var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string zip in zips)
            {
                if (cancelled()) return;
                string name = ExtractBase(zip);
                string wanted = Path.Combine(parent, name);
                string next = wanted;
                for (int n = 2; File.Exists(next) || Directory.Exists(next) || outputs.Contains(next); n++)
                    next = Path.Combine(parent, name + " (" + n + ")");
                outputs.Add(next);
                if (next != wanted) conflicts.Add(Path.GetFileName(zip) + " → " + Path.GetFileName(next));

                ZipListing listing = ZipPeek.Read(zip, cancelled);
                if (listing.Problem != null || listing.Capped) continue;
                var names = new EntryNames();
                foreach (ZipEntryInfo entry in listing.Entries)
                {
                    string path = entry.Name.Replace('\\', '/');
                    if (!entry.Encrypted && SafeName(path) && !names.Add(path))
                        conflicts.Add(Path.GetFileName(zip) + " / " + path);
                }
            }
        }

        // 압축마다 parent 아래 '압축 이름' 새 폴더에 풀어요.
        internal static ZipResult Extract(string[] zips, string parent, Func<bool> cancelled, Action<long, long, string> progress, Func<Conflicts, bool> confirm = null)
        {
            var result = new ZipResult();
            ZipClash clash = ZipClash.Rename;   // 묻지 않는 길(시험·내부)은 예전처럼 새 이름
            if (confirm != null)
            {
                var conflicts = new Conflicts();
                CheckConflicts(zips, parent, cancelled, conflicts);
                if (cancelled() || (conflicts.Count > 0 && !confirm(conflicts)))
                {
                    result.Cancelled = true;
                    return result;
                }
                clash = conflicts.Choice;
            }
            foreach (string zip in zips)
            {
                if (cancelled()) { result.Cancelled = true; break; }
                string error = ExtractOne(zip, parent, cancelled, progress, result, clash);
                if (error != null) { result.Error = L.F("'{0}' 을(를) 풀지 않았어요.\n{1}", Path.GetFileName(zip), error); break; }
            }
            return result;
        }

        private static string ExtractOne(string zipPath, string parent, Func<bool> cancelled, Action<long, long, string> progress, ZipResult result, ZipClash clash)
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
                            {
                                // 871: 압축 안에 같은 이름이 또 있을 때 — 고른 방법대로
                                bool skip = clash == ZipClash.Skip || clash == ZipClash.SkipOnce || (clash == ZipClash.Overwrite && Directory.Exists(destination));
                                if (skip) { result.Clashed++; continue; }
                                if (clash == ZipClash.Overwrite) { File.Delete(destination); result.Replaced++; }
                                else destination = FreeName(folder, Path.GetFileNameWithoutExtension(destination), Path.GetExtension(destination));
                            }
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
                string baseName = ExtractBase(zipPath);
                string final = null;
                // 871: 건너뛰기·덮어쓰기는 이미 있는 같은 이름 폴더에 합쳐 풂(겹친 파일만 건너뛰거나 덮어씀) · 이름 바꾸기는 '이름 (2)' 새 폴더
                string same = Path.Combine(parent, baseName);
                if (clash != ZipClash.Rename && Directory.Exists(same) && !IsLink(new DirectoryInfo(same)))
                {
                    MergeInto(temp, same, clash == ZipClash.Overwrite, result);
                    FileOps.MarkOwnWrite(same);
                    result.Made.Add(same);
                    return null;
                }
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

        // 871: 임시 폴더에 푼 것을 이미 있는 폴더로 옮김. 같은 이름 파일은 덮어쓰거나(overwrite) 건너뜀. 파일↔폴더가 엇갈리면 건너뜀.
        private static void MergeInto(string from, string into, bool overwrite, ZipResult result)
        {
            Directory.CreateDirectory(into);
            foreach (string dir in Directory.GetDirectories(from))
            {
                string target = Path.Combine(into, Path.GetFileName(dir));
                if (File.Exists(target)) { result.Clashed++; continue; }
                MergeInto(dir, target, overwrite, result);
            }
            foreach (string file in Directory.GetFiles(from))
            {
                string target = Path.Combine(into, Path.GetFileName(file));
                if (Directory.Exists(target)) { result.Clashed++; continue; }
                if (File.Exists(target))
                {
                    if (!overwrite) { result.Clashed++; continue; }
                    File.Copy(file, target, true);
                    result.Replaced++;
                    continue;
                }
                File.Move(file, target);
            }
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

    internal sealed class ZipConflictDialog : Form
    {
        // 871: 겹칠 때 4가지 중 고르기(기본 = 자동 이름 바꿔 풀기) + '항상 적용'
        private readonly RadioButton[] choices = new RadioButton[4];
        private readonly CheckBox always;
        internal ZipClash Choice { get { for (int i = 0; i < choices.Length; i++) if (choices[i].Checked) return (ZipClash)i; return ZipClash.Rename; } }
        internal bool Remember { get { return always.Checked; } }
        internal void TestPick(ZipClash choice, bool remember) { choices[(int)choice].Checked = true; always.Checked = remember; }
#if KANKAN_TESTS
        internal static Func<ZipConflictDialog, DialogResult> TestAnswer;   // 시험: 창을 화면에 띄우지 않고 답함
#endif
        private static readonly string[] Helps =
        {
            "기존 것은 그대로 두고, 새로 푸는 것에 '이름 (2)'처럼 번호를 붙여요.",
            "이번에는 겹치는 것만 빼고 나머지를 풀어요. 다음에 또 물어봐요.",
            "겹치는 것은 늘 빼고 풀어요(기존 파일 그대로).",
            "겹치는 파일을 압축 안의 것으로 바꿔요(되돌릴 수 없어요)."
        };

        internal ZipConflictDialog(ZipWork.Conflicts conflicts, string policy)
        {
            Text = L.T("압축 풀기 전 이름 확인");
            ClientSize = new Size(620, 430);
            MinimumSize = new Size(440, 400);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            Padding = new Padding(12);
            var message = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
                ReadOnly = true, Text = (L.F("이름이 겹치는 항목 {0}개를 발견했어요.", conflicts.Count) + "\n\n" + conflicts.List).Replace("\n", "\r\n"), AccessibleName = Text };
            var pick = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, Padding = new Padding(0, 8, 0, 0) };
            pick.Controls.Add(new Label { Text = L.T("겹치는 이름은 어떻게 할까요?"), AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) });
            var tips = new ToolTip();
            for (int i = 0; i < choices.Length; i++)
            {
                choices[i] = new RadioButton { Text = L.T(ZipWork.ClashLabels[i]) + "  —  " + L.T(Helps[i]), AutoSize = true, Margin = new Padding(2, 1, 0, 1) };
                tips.SetToolTip(choices[i], L.T(Helps[i]));
                pick.Controls.Add(choices[i]);
            }
            choices[(int)ZipClash.Rename].Checked = true;   // 기본: 자동 이름 바꿔 풀기(아무것도 안 지움)
            always = new CheckBox { Text = L.T("항상 적용 (다음부터 묻지 않고 이 방법으로 · 설정 > 파일에서 다시 바꿀 수 있어요)"), AutoSize = true, Margin = new Padding(2, 6, 0, 0) };
            pick.Controls.Add(always);
            // '항상 ~' 을 고르면 '항상 적용'도 같이 켬, '이번만'은 끔
            choices[(int)ZipClash.Skip].CheckedChanged += delegate { if (choices[(int)ZipClash.Skip].Checked) always.Checked = true; };
            choices[(int)ZipClash.Overwrite].CheckedChanged += delegate { if (choices[(int)ZipClash.Overwrite].Checked) always.Checked = true; };
            choices[(int)ZipClash.SkipOnce].CheckedChanged += delegate { if (choices[(int)ZipClash.SkipOnce].Checked) always.Checked = false; };
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
            var cancel = new RoundedButton { Text = L.T("취소"), DialogResult = DialogResult.Cancel, Width = 100, Height = 32 };
            var proceed = new RoundedButton { Text = L.T("이대로 풀기"), DialogResult = DialogResult.OK, Width = 130, Height = 32 };
            footer.Controls.Add(cancel);
            footer.Controls.Add(proceed);
            Controls.Add(message);
            Controls.Add(pick);
            Controls.Add(footer);
            AcceptButton = proceed;
            CancelButton = cancel;
            Shown += delegate { choices[(int)ZipClash.Rename].Focus(); };
            Disposed += delegate { tips.Dispose(); };
            MainForm.ApplySkinTo(this);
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
