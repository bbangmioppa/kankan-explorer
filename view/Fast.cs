// v1.25.0: 켜는 시간 줄이기. 되돌리기: data\kankanview.txt 에 fast=0 (⑤ Bye 는 bye=0)
//  ① Fonts : 칸칸이 켤 때마다 설치된 글꼴 300여 개를 하나씩 열어 보던 것(0.6초) → 지난번 결과를 적어 두고 씀.
//            윈도우 글꼴 목록(레지스트리)이 바뀌었거나 고른 글꼴이 목록에 없으면 원래대로 읽는다. 켠 뒤 뒤에서 다시 확인해 다르면 고쳐 적는다.
//  ② Boot  : 창이 뜬 뒤 배치를 여러 번 옮기며 그때마다 다시 그리던 것 → 다 옮긴 뒤 한 번만 그림. 추가 기능도 1.5초 기다리지 않고 Plus 바로 뒤에 붙임.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    //  ③ Warm : .NET 의 "지난번에 쓴 코드 미리 번역해 두기"(ProfileOptimization)와, 윈도우 아이콘 읽기 준비를 옆 쓰레드에서 먼저 시작
    static class Warm
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Info { public IntPtr icon; public int index, attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string p, int a, ref Info i, int n, int f);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        // 번역 기록은 판(dll)마다 따로 둔다. 판이 바뀌면 지난 기록이 맞지 않아, 새 판을 처음 켤 때 1초쯤 더 걸리던 것 → 함께 넣어 둔 기록(KanKanView.jit)으로 처음부터 빠르게
        static void Jit()
        {
            string dir = View.DataDir, name = "kankanview_jit_" + typeof(View).Module.ModuleVersionId.ToString("N").Substring(0, 8) + ".prof", at = Path.Combine(dir, name), given = Path.Combine(View.AppDir, "KanKanView.jit");
            Directory.CreateDirectory(dir);
            if (!File.Exists(at))
            {
                foreach (string old in Directory.GetFiles(dir, "kankanview_jit*.prof")) try { File.Delete(old); } catch { }
                try { if (File.Exists(given)) File.Copy(given, at); } catch { }
            }
            System.Runtime.ProfileOptimization.SetProfileRoot(dir); System.Runtime.ProfileOptimization.StartProfile(name);
        }
        static readonly string[] Often = { ".txt", ".pdf", ".hwp", ".hwpx", ".xlsx", ".xls", ".docx", ".pptx", ".jpg", ".png", ".zip" }; static readonly string[] OwnExt = { ".exe", ".lnk", ".ico", ".url", ".scr", ".cpl", ".msc", ".appref-ms", ".cur", ".ani" };

        public static void Start()
        {
            if (Startup.ReadPref("fast") == "0") return;
            bool passing = Startup.Passing();      // 켜진 칸칸에 폴더만 넘기고 곧 끝날 것이면 번역 기록을 건드리지 않는다(짧은 기록이 긴 기록을 덮어써 다음에 켤 때 느려지던 것)
            if (!passing && Startup.ReadPref("fastjit") != "0") try { Jit(); } catch (Exception e) { View.Log("Warm: " + e.Message); }
            var t = new Thread(() =>
            {
                try
                {
                    foreach (var x in new[] { "a.txt", "folder" })
                    { var i = new Info(); SHGetFileInfo(x, x == "folder" ? 0x10 : 0x80, ref i, Marshal.SizeOf(i), 0x111); if (i.icon != IntPtr.Zero) DestroyIcon(i.icon); }
                    { var i = new Info(); SHGetFileInfo(Environment.GetFolderPath(Environment.SpecialFolder.Windows), 0, ref i, Marshal.SizeOf(i), 0x101); if (i.icon != IntPtr.Zero) DestroyIcon(i.icon); }
                }
                catch { }
            }) { IsBackground = true, Name = "KanKanView.warm" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
            // 켤 때 화면 쓰레드가 하나씩 묻던 폴더 그림(내 폴더·이 PC의 디스크·열어 둔 탭)을 옆에서 먼저 물어 둔다. 네트워크는 묻지 않는다. 되돌리기 fasticon=0
            if (passing || Startup.ReadPref("fasticon") == "0") return;
            var q = new Thread(() =>
            {
                try
                {
                    // 켜자마자 보일 폴더(칸마다 앞에 있는 탭)에 든 파일 종류의 그림을 먼저. 처음 묻는 종류는 하나에 5~30ms 라 화면 쓰레드가 줄줄이 기다리던 것
                    var l = new List<string>(); var kinds = new List<string>(); var own = new List<string>(); string sys = Path.GetPathRoot(Environment.SystemDirectory), f = Path.Combine(View.DataDir, "session.txt"); var tabs = new List<string>(); var front = new List<string>();
                    Func<string, bool> near = x => !string.IsNullOrEmpty(x) && x.StartsWith(sys, StringComparison.OrdinalIgnoreCase);
                    if (File.Exists(f)) foreach (string line in SafeFile.Lines(SafeFile.Read(f, 0)) ?? new string[0])
                        if (line.StartsWith("pane") && line.Length > 6 && line[5] == '=')
                        { var p = line.Substring(6).Split('\t'); int at; if (int.TryParse(p[0], out at) && at >= 0 && at + 1 < p.Length && near(p[at + 1])) front.Add(p[at + 1]); tabs.AddRange(p.Skip(1).Where(near)); }
                    if (Startup.ReadPref("fastkind") != "0")
                    {
                        foreach (string dir in front.Distinct(StringComparer.OrdinalIgnoreCase))
                            try
                            {
                                int n = 0; var d = new DirectoryInfo(dir); if (!d.Exists) continue;
                                foreach (var x in d.EnumerateFileSystemInfos())
                                {
                                    if (++n > 400) break; if ((x.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                                    bool dirs = (x.Attributes & FileAttributes.Directory) != 0; string ext = x.Extension.ToLowerInvariant();
                                    if (!dirs) kinds.Add("file" + ext);
                                    // 자기 그림이 따로 있는 것(본체 OwnIcon 과 같은 기준). 원드라이브 온라인 전용은 내려받게 되니 묻지 않는다
                                    if (((int)x.Attributes & 0x401000) == 0 && own.Count < 80 && (dirs ? (x.Attributes & FileAttributes.ReadOnly) != 0 && File.Exists(Path.Combine(x.FullName, "desktop.ini")) : Array.IndexOf(OwnExt, ext) >= 0)) own.Add(x.FullName);
                                }
                            }
                            catch { }
                        kinds = kinds.Distinct().Take(60).Union(Often.Select(x => "file" + x)).ToList(); /* 자주 쓰는 종류도 미리: 켠 뒤 처음 여는 폴더에서 20~50ms 멈칫하던 것 */ int types = kinds.Count, next = -1; kinds.AddRange(own.Distinct(StringComparer.OrdinalIgnoreCase));
                        ThreadStart ask = () => { try { int k; while ((k = Interlocked.Increment(ref next)) < kinds.Count) { if (k < types) Pics.Ask(kinds[k], 0x80, 0x111); else Pics.Ask(kinds[k], 0, 0x101); } } catch { } };
                        for (int w = 0; w < 2; w++) { var two = new Thread(ask) { IsBackground = true, Name = "KanKanView.warmkind" }; two.SetApartmentState(ApartmentState.STA); two.Start(); } ask(); Lap.At("종류그림" + kinds.Count);
                    }
                    foreach (var s in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures }) l.Add(Environment.GetFolderPath(s));
                    l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")); foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed) l.Add(d.Name);
                    l.AddRange(tabs);
                    foreach (string p in l.Where(x => !string.IsNullOrEmpty(x) && !x.StartsWith("\\\\") && (x.Length == 3 || near(x))).Distinct(StringComparer.OrdinalIgnoreCase).Take(40)) Pics.Ask(p, 0, 0x101);
                    Lap.At("폴더그림");
                }
                catch { }
            }) { IsBackground = true, Name = "KanKanView.warmicon" };
            q.SetApartmentState(ApartmentState.STA); q.Start();
        }
    }

    //  ⑦ Pics : 옆에서 미리 물어 둔 파일 그림을 켜는 동안(8초)만, 종류 그림은 계속 본체에 바로 건넨다. 없으면 본체와 똑같이 윈도우에 묻는다. 되돌리기 fastkind=0
    static class Pics
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Info { public IntPtr icon; public int index, attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string p, uint a, ref Info i, int n, uint f);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static readonly Dictionary<string, Icon> ready = new Dictionary<string, Icon>(StringComparer.OrdinalIgnoreCase); static readonly int born = Environment.TickCount; public static int Used;

        static Icon Read(string path, uint attr, uint flags)
        {
            var i = new Info(); SHGetFileInfo(path, attr, ref i, Marshal.SizeOf(i), flags); if (i.icon == IntPtr.Zero) return null;
            try { return (Icon)Icon.FromHandle(i.icon).Clone(); } finally { DestroyIcon(i.icon); }
        }
        public static void Ask(string path, uint attr, uint flags)
        {
            var icon = Read(path, attr, flags); if (icon == null) return; string key = attr + "|" + flags + "|" + path;
            lock (ready) if (!closed && !ready.ContainsKey(key)) { ready[key] = icon; return; } icon.Dispose();
        }
        static Icon Take(string path, uint attr, uint flags)
        {
            if (attr != 0 || unchecked(Environment.TickCount - born) < 8000) { Icon icon; lock (ready) if (ready.TryGetValue(attr + "|" + flags + "|" + path, out icon)) { Used++; return (Icon)icon.Clone(); } }
            return Read(path, attr, flags);
        }
        public static Icon Small(string path) { return Read(path, 0, 0x101); }      // 작은 그림 바로 묻기(뒤 쓰레드에서만)
        public static Icon Have(string path) { Icon icon; lock (ready) return ready.TryGetValue("0|257|" + path, out icon) ? (Icon)icon.Clone() : null; }      // 켤 때 미리 물어 둔 것만
        public static void Hook(Assembly a)
        {
            if (IntPtr.Size != 8 || Startup.ReadPref("fastkind") == "0") return; var t = a.GetType("KanKan.Native");
            SafeSave.Swap(t, "PathIcon", typeof(Pics), "PathIcon"); SafeSave.Swap(t, "FileTypeIcon", typeof(Pics), "FileTypeIcon");
        }
        static bool closed; public static void Clear() { lock (ready) { closed = true; foreach (string k in ready.Keys.Where(x => x.StartsWith("0|")).ToList()) { ready[k].Dispose(); ready.Remove(k); } } /* 종류 그림(최대 70개쯤)은 본체도 한 번 읽으면 계속 쓰므로 남겨 둔다 */ }
        // 본체 Native.PathIcon · FileTypeIcon 과 같은 일
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Icon PathIcon(string path, uint flags) { try { return Take(path, 0, flags); } catch { return null; } }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Icon FileTypeIcon(string extension, bool folder) { return folder ? Take("folder", 0x10, 0x111) : Take("file" + extension, 0x80, 0x111); }
    }

    static class Fonts
    {
        [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr a, UIntPtr n, uint p, out uint old);
        [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr p, IntPtr a, UIntPtr n);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr k, string s, int o, int sam, out IntPtr r);
        [DllImport("advapi32.dll")] static extern int RegCloseKey(IntPtr k);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegQueryInfoKey(IntPtr k, IntPtr c, IntPtr cc, IntPtr r, IntPtr s, IntPtr ms, IntPtr mc, out int values, IntPtr mv, IntPtr md, IntPtr sd, out long time);

        static string FilePath { get { return Path.Combine(View.DataDir, "kankanview_fonts.txt"); } }
        static MethodInfo read; static IntPtr code; static byte[] original; static string[] cached; static string key;
        public static bool Used;

        static string Stamp(long root)
        {
            IntPtr k; if (RegOpenKeyEx((IntPtr)root, @"Software\Microsoft\Windows NT\CurrentVersion\Fonts", 0, 0x20119, out k) != 0) return "-";
            try { int n; long t; return RegQueryInfoKey(k, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out n, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out t) == 0 ? n + "." + t : "?" + Guid.NewGuid(); }
            finally { RegCloseKey(k); }
        }
        static string Key() { return "1|" + Stamp(unchecked((int)0x80000002)) + "|" + Stamp(unchecked((int)0x80000001)) + "|" + System.Globalization.CultureInfo.CurrentCulture.Name + "|" + System.Globalization.CultureInfo.CurrentUICulture.Name; }

        // 적어 둔 내용이 깨졌는지 보는 셈(개수와 글자)
        static string Sum(IEnumerable<string> s) { int n = 0; uint h = 2166136261; foreach (var x in s) { n++; foreach (char c in x + "\n") h = unchecked((h ^ c) * 16777619); } return n + "." + h.ToString("x8"); }

        // 화면 쓰레드에서, 칸칸이 글꼴 목록을 처음 쓰기 전에 부른다. false 면 원래 길(미리 읽기)로
        public static bool Hook(Assembly kk)
        {
            if (IntPtr.Size != 8) return false;
            key = Key();
            if (!File.Exists(FilePath)) return false;
            var l = File.ReadAllLines(FilePath, Encoding.UTF8);
            if (l.Length < 12 || l[0] != key + "|" + Sum(l.Skip(1).Take(l.Length - 2)) || l[l.Length - 1] != "끝") return false;
            cached = l.Skip(1).Take(l.Length - 2).ToArray();
            string mine = Chosen(); if (mine != "" && Array.IndexOf(cached, mine) < 0) return false;
            read = kk.GetType("KanKan.InstalledSkinFonts").GetMethod("ReadNames", View.All);
            if (read == null || read.ReturnType != typeof(string[]) || read.GetParameters().Length != 0) return false;
            var mineM = typeof(Fonts).GetMethod("Names", View.All);
            // PrepareMethod(read) 를 부르면 칸칸 쪽 글꼴 읽기가 그때 실행돼 버린다 → 아직 번역되지 않은 호출 자리(precode)의 앞 5바이트만 우리 쪽으로 가는 jmp 로 바꾼다
            RuntimeHelpers.PrepareMethod(mineM.MethodHandle);
            code = read.MethodHandle.GetFunctionPointer(); byte first = Marshal.ReadByte(code);
            if (first != 0xE8 && first != 0x49) { View.Log("글꼴: 모르는 모양 " + first.ToString("X2")); return false; }
            IntPtr hop = Near(code); if (hop == IntPtr.Zero) return false;
            var b = new byte[12]; b[0] = 0x48; b[1] = 0xB8; Array.Copy(BitConverter.GetBytes(mineM.MethodHandle.GetFunctionPointer().ToInt64()), 0, b, 2, 8); b[10] = 0xFF; b[11] = 0xE0;   // mov rax, 주소 ; jmp rax
            Marshal.Copy(b, 0, hop, 12); uint was; VirtualProtect(hop, (UIntPtr)12, 0x20, out was);
            original = new byte[5]; Marshal.Copy(code, original, 0, 5);
            var j = new byte[5]; j[0] = 0xE9; Array.Copy(BitConverter.GetBytes((int)(hop.ToInt64() - code.ToInt64() - 5)), 0, j, 1, 4);
            return Put(j);
        }
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr n, uint t, uint p);
        internal static IntPtr Near(IntPtr at)
        {
            long c = at.ToInt64() & ~0xFFFFL;
            for (long d = 0x100000; d < 0x70000000; d += 0x100000)
                foreach (long s in new[] { c - d, c + d }) { if (s < 0x10000) continue; IntPtr p = VirtualAlloc((IntPtr)s, (UIntPtr)4096, 0x3000, 0x04); if (p != IntPtr.Zero) return p; }
            return IntPtr.Zero;
        }
        static bool Put(byte[] b) { uint old; if (!VirtualProtect(code, (UIntPtr)b.Length, 0x40, out old)) return false; Marshal.Copy(b, 0, code, b.Length); VirtualProtect(code, (UIntPtr)b.Length, old, out old); FlushInstructionCache(GetCurrentProcess(), code, (UIntPtr)b.Length); return true; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string[] Names() { Used = true; return (string[])cached.Clone(); }

        static string Chosen()
        {
            try { var f = Path.Combine(View.DataDir, "appearance.txt"); if (File.Exists(f)) foreach (var l in File.ReadAllLines(f, Encoding.UTF8)) if (l.StartsWith("fontFamily=")) return l.Substring(11).Trim(); } catch { }
            return "";
        }

        // 켜고 한참 뒤 뒤에서: 진짜 목록을 읽어 적어 둔다. 적어 둔 것과 다르면 바로 바꿔 준다
        public static void CheckLater()
        {
            new Thread(() =>
            {
                try
                {
                    Thread.Sleep(9000); Pics.Clear(); if (Used) Thread.Sleep(11000);      // Used 는 켠 뒤에야 정해진다
                    var t = View.KK.GetType("KanKan.InstalledSkinFonts"); string[] now;
                    if (Used) { Put(original); now = (string[])read.Invoke(null, null); }
                    else now = (string[])t.GetField("Names", View.All).GetValue(null);
                    if (now == null || now.Length < 5) return;
                    if (Used && !now.SequenceEqual(cached)) { t.GetField("Names", View.All).SetValue(null, now); View.Log("글꼴 목록이 바뀌어 고쳐 적음 " + cached.Length + " → " + now.Length); }
                    else if (Used) return;
                    Directory.CreateDirectory(View.DataDir); string tmp = FilePath + ".tmp";
                    File.WriteAllLines(tmp, new[] { (key ?? Key()) + "|" + Sum(now) }.Concat(now).Concat(new[] { "끝" }).ToArray(), Encoding.UTF8);
                    if (File.Exists(FilePath)) File.Delete(FilePath); File.Move(tmp, FilePath);
                }
                catch (Exception e) { View.Log("글꼴 목록 확인: " + e.Message); }
            }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "KanKanView.fonts" }.Start();
        }
    }

    //  ⑥ ThemeAsk : 화면 부품 하나를 만들고 칠할 때마다 .NET 이 윈도우에 "테마 켜져 있나요?"를 묻는다(켤 때 3,500번. PC 가 바쁘면 한 번에 2ms 씩 줄을 선다)
    //            → 답을 적어 두고 쓴다. 윈도우 설정이 바뀌었다는 알림이 오면 그때 다시 묻는다. 되돌리기 fasttheme=0
    static class ThemeAsk
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string n);
        [DllImport("kernel32.dll")] static extern IntPtr GetProcAddress(IntPtr m, string n);
        [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr a, UIntPtr n, uint p, out uint old);
        [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr p, IntPtr a, UIntPtr n);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, out long v, IntPtr n, IntPtr read);
        [DllImport("uxtheme.dll")] static extern int IsAppThemed();
        [DllImport("uxtheme.dll")] static extern int IsThemeActive();
        static IntPtr answer;       // 적어 둔 답(0/1)
        public static bool On { get { return answer != IntPtr.Zero; } }

        public static void Start()
        {
            if (IntPtr.Size != 8 || On || Startup.ReadPref("fast") == "0" || Startup.ReadPref("fasttheme") == "0") return;
            IntPtr at = GetProcAddress(LoadLibrary("uxtheme.dll"), "IsAppThemed");
            if (at == IntPtr.Zero || IsAppThemed() == 0 || IsThemeActive() == 0) return;     // 테마가 꺼져 있거나 고대비면 원래대로
            // .NET 이 이 함수를 부를 때 보는 주소 칸을 찾는다(윈도우·.NET 의 코드는 건드리지 않는다). 모르는 모양이면 그만둔다
            var m = typeof(Control).Assembly.GetType("System.Windows.Forms.SafeNativeMethods").GetMethod("IsAppThemed", View.All); m.Invoke(null, null);
            IntPtr slot = IntPtr.Zero; long found;
            for (int o = 0; o < 64 && slot == IntPtr.Zero; o += 8) { IntPtr p = Marshal.ReadIntPtr(m.MethodHandle.Value, o); if (ReadProcessMemory(GetCurrentProcess(), p, out found, (IntPtr)8, IntPtr.Zero) && found == at.ToInt64()) slot = p; }
            if (slot == IntPtr.Zero) return;
            IntPtr stub = Fonts.Near(at); if (stub == IntPtr.Zero) return; IntPtr hold = Fonts.Near(stub); if (hold == IntPtr.Zero) return;
            Marshal.WriteInt32(hold, 1);
            var b = new byte[7]; b[0] = 0x8B; b[1] = 0x05; Array.Copy(BitConverter.GetBytes((int)(hold.ToInt64() - stub.ToInt64() - 6)), 0, b, 2, 4); b[6] = 0xC3;      // mov eax,[적어 둔 답] ; ret
            uint old; Marshal.Copy(b, 0, stub, b.Length); if (!VirtualProtect(stub, (UIntPtr)4096, 0x20, out old)) return; FlushInstructionCache(GetCurrentProcess(), stub, (UIntPtr)b.Length);
            if (!VirtualProtect(slot, (UIntPtr)8, 0x04, out old)) return; Marshal.WriteIntPtr(slot, stub); VirtualProtect(slot, (UIntPtr)8, old, out old);
            answer = hold;
        }
        // 화면이 다 뜬 뒤: 윈도우 설정(테마·고대비)이 바뀌면 답을 다시 적는다
        public static void Watch()
        {
            if (!On) return;
            Ask(); Microsoft.Win32.SystemEvents.UserPreferenceChanging += (s, e) => Ask(); Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) => Ask();
        }
        static void Ask() { Marshal.WriteInt32(answer, IsThemeActive() != 0 ? 1 : 0); }
    }

    sealed class Boot : IMessageFilter
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr g, int f);
        static readonly List<Control> held = new List<Control>(); static bool going, told; static FieldInfo plusTimer; static Stopwatch since; static System.Windows.Forms.Timer guard;

        public static void Start() { Application.AddMessageFilter(new Boot()); }

        // 창이 뜬 뒤 화면 쓰레드가 받는 첫 메시지에서 시작 → 그리기를 잠깐 멈춰 두고, Plus 가 붙은 것을 보면 우리 것도 이어 붙인 뒤 한 번에 그림
        public bool PreFilterMessage(ref Message m)
        {
            try
            {
                if (since == null)
                {
                    var t = View.KK == null ? null : View.KK.GetType("KanKan.MainForm");
                    var f = t == null ? null : Application.OpenForms.Cast<Form>().FirstOrDefault(x => t.IsInstanceOfType(x) && x.IsHandleCreated && x.Visible);
                    if (f == null) return false;
                    since = Stopwatch.StartNew(); View.Main = f; Lap.At("창"); Hold(f);
                    guard = new System.Windows.Forms.Timer { Interval = 60 }; guard.Tick += (s, e) => Look(); guard.Start();
                }
                Look();
                if (going) Application.RemoveMessageFilter(this);
            }
            catch (Exception e) { View.Log("Boot: " + e.Message); told = true; Release(); Application.RemoveMessageFilter(this); }
            return false;
        }

        static void Look()
        {
            if (going) return;
            if (plusTimer == null)
            {
                var a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "KanKanPlus"); var t = a == null ? null : a.GetType("KanKanPlus.Ui");
                if (t != null) plusTimer = t.GetField("timer", View.All);
            }
            bool ready = plusTimer != null && plusTimer.GetValue(null) != null;
            if (!ready && since.ElapsedMilliseconds < (plusTimer == null ? 300 : 2500)) return;      // Plus 가 아예 없으면 오래 기다리지 않음
            going = true; Lap.At("Plus준비"); if (guard != null) { guard.Stop(); guard.Dispose(); guard = null; }
            View.Main.BeginInvoke((Action)(() => { Lap.At("붙이기"); try { View.InstallOnce(); } finally { Lap.At("붙임"); Release(); } }));
        }

        static void Hold(Form f) { if (Startup.ReadPref("fasthold") == "0") return; foreach (Control c in f.Controls) if (c.IsHandleCreated && c.Visible && IsWindowVisible(c.Handle)) { SendMessage(c.Handle, 0xB, IntPtr.Zero, IntPtr.Zero); held.Add(c); } }
        public static void Release()
        {
            foreach (var c in held) try { if (!c.IsDisposed && c.IsHandleCreated && c.Visible) SendMessage(c.Handle, 0xB, (IntPtr)1, IntPtr.Zero); } catch { }
            if (held.Count > 0) try { RedrawWindow(View.Main.Handle, IntPtr.Zero, IntPtr.Zero, 0x485); } catch { }   // INVALIDATE | ERASE | ALLCHILDREN | FRAME
            held.Clear(); Startup.MainShown(); if (!told) { told = true; try { View.Log("켜는 시간 " + (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds.ToString("0.00") + "초"); } catch { } Lap.At("그림"); var rest = new System.Windows.Forms.Timer { Interval = 1 }; rest.Tick += (s, e) => { rest.Dispose(); Lap.At("첫쉼"); View.Log("켜는 구간(ms) " + Lap.End()); }; rest.Start(); }
        }
    }

    //  ④ Sizer : 창 크기가 바뀔 때 안쪽 칸들을 하나씩 옮기며 그때마다 그리던 것 → 다 옮긴 뒤 한 번만 그림. 되돌리기 fastsize=0
    sealed class Sizer : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)] struct Pos { public IntPtr h, after; public int x, y, w, c, flags; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr g, int f);
        readonly Form main; bool inside; Size last;
        Sizer(Form f) { main = f; last = f.Size; AssignHandle(f.Handle); f.HandleDestroyed += (s, e) => ReleaseHandle(); f.HandleCreated += (s, e) => AssignHandle(f.Handle); }
        static Sizer one;
        public static void Install() { if (Startup.ReadPref("fast") != "0" && Startup.ReadPref("fastsize") != "0") one = new Sizer(View.Main); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg != 0x47 || inside || IsIconic(m.HWnd) || !IsWindowVisible(m.HWnd)) { base.WndProc(ref m); return; }   // WM_WINDOWPOSCHANGED
            var p = (Pos)Marshal.PtrToStructure(m.LParam, typeof(Pos)); var now = new Size(p.w, p.c);
            if ((p.flags & 1) != 0 || now == last) { base.WndProc(ref m); return; }
            last = now; inside = true; var held = new List<Control>();
            try
            {
                foreach (Control c in main.Controls) if (c.IsHandleCreated && c.Visible && IsWindowVisible(c.Handle)) { SendMessage(c.Handle, 0xB, IntPtr.Zero, IntPtr.Zero); held.Add(c); }
                base.WndProc(ref m);
            }
            finally
            {
                foreach (var c in held) try { if (!c.IsDisposed && c.IsHandleCreated && c.Visible) SendMessage(c.Handle, 0xB, (IntPtr)1, IntPtr.Zero); } catch { }
                if (held.Count > 0) RedrawWindow(m.HWnd, IntPtr.Zero, IntPtr.Zero, 0x85);
                inside = false;
            }
        }
    }

    //  ⑤ Bye : PDF·한글 미리보기를 본 뒤 창을 닫으면 윈도우 부품 정리 단계에서 붙잡혀 KanKan.exe 가 뒤에 계속 남던 것
    //     → 본체의 저장(FormClosed)과 앞쪽 쓰레드(복사 등)가 모두 끝나고 .NET 이 마지막으로 부르는 ProcessExit 에서 바로 끝낸다. 되돌리기 bye=0
    static class Bye
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, int code);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        public static void Install()
        {
            if (Startup.ReadPref("bye") == "0") return;
            View.Main.FormClosed += (s, e) => { AppDomain.CurrentDomain.ProcessExit -= End; AppDomain.CurrentDomain.ProcessExit += End; };   // 늦게 붙여서 다른 정리보다 뒤에
        }
        static void End(object s, EventArgs e)
        {
            if (GetModuleHandle("Windows.Data.Pdf.dll") == IntPtr.Zero) return;      // PDF 부품을 안 썼으면 원래 길로 끝냄
            try { System.Runtime.ProfileOptimization.StartProfile(null); } catch { }     // 번역 기록 저장
            TerminateProcess(GetCurrentProcess(), Environment.ExitCode);
        }
    }
}