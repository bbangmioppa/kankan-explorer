// 칸칸 실행 인자 읽기 · 브라우저가 연 폴더에서 방금 받은 파일 고르기 · 파일 열기(화면 안 멈추게) (12/1)
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKan
{
    internal static class LaunchArgs
    {
        internal static readonly string[] Browsers = { "msedge", "chrome", "whale", "firefox", "opera", "brave", "naverwhale" };
        // 브라우저가 받는 중에 쓰는 임시 파일(다 받으면 이름이 바뀜)
        static readonly string[] PartialExt = { ".crdownload", ".tmp", ".partial", ".part", ".download", ".opdownload" };

        // "%1" 로 받은 경로를 바로잡음: Windows 규칙상 "D:\" 는 D:" 로 들어옴(끝 \" = 따옴표 글자) → D:\ 로 고침
        internal static string NormalizePathArg(string a)
        {
            if (a == null) return null;
            a = a.Trim().Trim('"').Trim();
            if (a.Length == 0) return null;
            if (a.Length == 2 && a[1] == ':' && Char.IsLetter(a[0])) a += "\\";
            return a;
        }

        // 인자 → 열 폴더와 고를 파일. 폴더·드라이브면 그 폴더, 파일이면 들어 있는 폴더 + 그 파일
        internal static void Parse(string[] args, out string folder, out string select)
        {
            folder = null; select = null;
            if (args == null || args.Length == 0) return;
            var tries = new List<string>();
            if (args.Length == 1) tries.Add(args[0]);
            else
            {
                tries.Add(String.Join(" ", args));   // 따옴표 없이 띄어쓰기 경로가 쪼개져 온 경우
                if (args.Length == 2 && args[0].EndsWith("\"")) tries.Add(args[0]);
            }
            foreach (string raw in tries)
            {
                string p = NormalizePathArg(raw);
                if (p == null) continue;
                try
                {
                    if (Directory.Exists(p)) { folder = Path.GetFullPath(p); return; }
                    if (File.Exists(p)) { select = Path.GetFullPath(p); folder = Path.GetDirectoryName(select); return; }
                }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
                catch (PathTooLongException) { }
            }
        }

        internal static bool IsPartial(string name)
        {
            string ext = Path.GetExtension(name ?? "");
            foreach (string e in PartialExt) if (String.Equals(ext, e, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // 폴더 맨 위 파일 중 window 안에 생기거나 바뀐 가장 최근 파일(받는 중 임시·숨김·시스템 파일 빼고). 없으면 null
        internal static string PickRecentDownload(string folder, DateTime nowUtc, TimeSpan window)
        {
            string best = null; DateTime bestTime = DateTime.MinValue;
            try
            {
                foreach (FileInfo f in new DirectoryInfo(folder).EnumerateFiles())
                {
                    try
                    {
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || IsPartial(f.Name)) continue;
                        DateTime t = f.CreationTimeUtc > f.LastWriteTimeUtc ? f.CreationTimeUtc : f.LastWriteTimeUtc;
                        if (nowUtc - t > window || t - nowUtc > TimeSpan.FromMinutes(1)) continue;
                        if (t > bestTime) { bestTime = t; best = f.FullName; }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return best;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public uint dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID; public int pcPriClassBase; public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        // 나를 실행한 프로그램 이름(소문자·.exe 빼고). 모르면 ""
        internal static string ParentName()
        {
#if KANKAN_TESTS
            string test = Environment.GetEnvironmentVariable("KANKAN_TEST_PARENT");
            if (!String.IsNullOrEmpty(test)) return test;
#endif
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return "";
            try
            {
                uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id, parent = 0;
                var names = new Dictionary<uint, string>();
                var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32)) };
                for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e))
                {
                    names[e.th32ProcessID] = e.szExeFile;
                    if (e.th32ProcessID == me) parent = e.th32ParentProcessID;
                }
                string name;
                if (parent == 0 || !names.TryGetValue(parent, out name)) return "";
                return Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            }
            catch { return ""; }
            finally { CloseHandle(snap); }
        }

        internal static bool IsBrowser(string processName)
        {
            return Array.IndexOf(Browsers, (processName ?? "").ToLowerInvariant()) >= 0;
        }

        // 칸칸이 못 켜졌을 때 Windows 탐색기로라도 열기(안 열리는 일 없게). 15초 안에 또 부르면 안 함(서로 부르기 고리 막기)
        internal static void OpenInWindowsExplorer(string folder, string select)
        {
            try
            {
                string dir = Store.Dir;
                Directory.CreateDirectory(dir);
                string stamp = Path.Combine(dir, "fallback.stamp");
                if (File.Exists(stamp) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp)).TotalSeconds < 15) return;
                File.WriteAllText(stamp, "");
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                string arg = select != null && File.Exists(select) ? "/select," + Quote(select) : Quote(folder);
                System.Diagnostics.Process.Start(explorer, arg);
                Program.Log("칸칸이 못 켜져서 Windows 탐색기로 열었어요");
            }
            catch (Exception ex) { Program.Log("탐색기로 열기도 실패: " + ex.Message); }
        }

        // 따옴표로 감쌀 때 끝 \ 가 따옴표를 먹지 않게(드라이브 맨 위 D:\ 는 띄어쓰기가 없어 그대로)
        internal static string Quote(string p)
        {
            // 쉼표도 감싸요: explorer.exe 는 따옴표 밖 쉼표를 인자 구분으로 읽어 엉뚱한 곳을 열어요
            if (p.IndexOfAny(new[] { ' ', '"', ',' }) < 0) return p;
            string trimmed = p.Length > 3 ? p.TrimEnd('\\') : p;
            return "\"" + (trimmed.EndsWith("\\") ? trimmed + "\\" : trimmed) + "\"";
        }
    }

    // 파일 열기: Windows 연결 프로그램 실행을 뒤에서 해서 칸칸 화면이 멈추지 않게.
    // 실패하면(연결 깨짐·없음) '연결 프로그램 고르기' 창을 띄움 — 연결 설정은 사용자가 그 창에서 직접 고름
    internal static class FileLauncher
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLEXECUTEINFO
        {
            public int cbSize; public uint fMask; public IntPtr hwnd;
            public string lpVerb, lpFile, lpParameters, lpDirectory;
            public int nShow; public IntPtr hInstApp, lpIDList; public string lpClass;
            public IntPtr hkeyClass; public uint dwHotKey; public IntPtr hIcon, hProcess;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteExW(ref SHELLEXECUTEINFO info);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenAsInfo { [MarshalAs(UnmanagedType.LPWStr)] public string File; [MarshalAs(UnmanagedType.LPWStr)] public string Class; public uint Flags; }
        [DllImport("shell32.dll", ExactSpelling = true)] static extern int SHOpenWithDialog(IntPtr owner, ref OpenAsInfo info);

        const uint SEE_MASK_NOASYNC = 0x100, SEE_MASK_FLAG_NO_UI = 0x400;

        // 실행만 해 봄(테스트·뒤 스레드용). 성공 0, 실패면 Windows 오류 번호
        internal static int Execute(string path, IntPtr owner)
        {
            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO)),
                fMask = SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI,
                hwnd = owner, lpFile = path, lpDirectory = Path.GetDirectoryName(path), nShow = 1
            };
            if (ShellExecuteExW(ref info)) return 0;
            int err = Marshal.GetLastWin32Error();
            return err == 0 ? 1155 : err;
        }

        internal static Func<string, IntPtr, int> Runner = Execute;   // 점검 때만 바꿔 끼움(실제 프로그램을 안 띄우게)

        // 지금 스레드에서 Windows 에 넘긴다. 성공 0, 실패면 Windows 오류 번호
        internal static int Launch(string path, IntPtr owner)
        {
            try { return Runner(path, owner); }
            catch (Exception ex) { Program.Log("파일 열기: " + ex.Message); return 1155; }
        }

        internal static void Open(Control owner, string path)
        {
            Form form = owner.FindForm();
            IntPtr hwnd = form != null && form.IsHandleCreated ? form.Handle : IntPtr.Zero;
            int ticket = RecentOpened.Generation;   // 이 사이에 기록을 지우거나 끄면 이 열기는 기록 안 함
            var t = new Thread(() =>
            {
                int err = Launch(path, hwnd);
                if (err == 0) { RecentOpened.Record(path, ticket); return; }   // 방금 연 파일(문서 종류만 · 폴더는 안 적음)
                if (err == 1223) return;   // 1223 = 사람이 취소
                Program.Log("파일 열기 실패(" + err + ") → 연결 프로그램 고르기");
                bool? there = RecentOpened.Timed<bool?>(() => File.Exists(path), 1500, null);   // 있는지 확인도 뒤에서
                try
                {
                    if (owner.IsDisposed) return;
                    owner.BeginInvoke((MethodInvoker)delegate { ShowOpenWith(owner, path, err, there); });
                }
                catch (InvalidOperationException) { }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        static void ShowOpenWith(Control owner, string path, int err, bool? there)
        {
            if (there != true)
            {   // 없거나 답이 늦으면 경로를 Windows 창에 넘기지 않고 안내만
                MessageBox.Show(owner, (there == false ? L.T("파일을 찾을 수 없어요.\n") : L.T("지금은 그 파일을 확인하지 못했어요(USB·네트워크가 답이 없어요). 잠시 뒤 다시 해 보세요.\n")) + path, L.T("파일을 열 수 없어요"));
                return;
            }
            // 1 = '항상 이 앱으로' 칸 보이기(고르는 건 사람) · 4 = 고르면 바로 열기
            var info = new OpenAsInfo { File = path, Flags = 1 | 4 };
            int hr = SHOpenWithDialog(owner.Handle, ref info);
            if (hr < 0 && hr != unchecked((int)0x800704C7))
                MessageBox.Show(owner, new System.ComponentModel.Win32Exception(err).Message, L.T("파일을 열 수 없어요"));
        }
    }
}
