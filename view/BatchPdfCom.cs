// 한꺼번에 PDF로(item 1017): 한글·엑셀·파워포인트 문서를 PDF로 바꾸는 엔진. 화면은 BatchPdf.cs.
//  원본은 읽기만 하고(임시 폴더에 복사본을 만들어 읽기 전용으로 연다), 사용자이 켜 둔 프로그램에는 붙지 않는다.
//  이 파일은 칸칸 본체(View)를 몰라도 되게 System 것만 쓴다(따로 떨어진 시험 프로그램에서도 돌려 볼 수 있게).
//  되돌리기(롤백): 이 파일과 BatchPdf.cs 를 빼고 Core.cs 의 Try("BatchPdf"...) 한 줄, SmartBar 의 pdf 단추를 빼면 v1.29.0 과 같다.
// C# 5.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace KanKanView
{
    enum PdfKind { None, Hwp, Excel, Slides }

    // 파일만 보고 알아낸 상태 (문서를 열기 전)
    sealed class PdfProbe { public bool Block, Warn; public string Text = "만들 수 있어요", Tip; }

    sealed class PdfResult
    {
        public bool Ok, Cancelled, KindStuck; public string Why, Detail, Pdf; public int Pages; public double Secs;
    }

    static class PdfCom
    {
        static readonly Dictionary<string, PdfKind> Ext = new Dictionary<string, PdfKind>(StringComparer.OrdinalIgnoreCase)
        {
            { ".hwp", PdfKind.Hwp }, { ".hwpx", PdfKind.Hwp }, { ".xlsx", PdfKind.Excel }, { ".xls", PdfKind.Excel }, { ".xlsm", PdfKind.Excel }, { ".xlsb", PdfKind.Excel }, { ".pptx", PdfKind.Slides }, { ".ppt", PdfKind.Slides }
        };
        public static Action<string> Trace;                                           // 시험용: 단계별 걸린 시간 적기
        static void T(DateTime t0, string what) { var t = Trace; if (t != null) t(what + " " + (DateTime.Now - t0).TotalSeconds.ToString("0.0")); }
        public static HashSet<PdfKind> PretendMissing = new HashSet<PdfKind>();      // 시험용: 프로그램이 없는 것처럼
        public static Func<byte[], int> PageCounter;                                  // 칸칸 PDF 읽기 부품(없으면 아래 대충 세기)
        public static TimeSpan Limit = TimeSpan.FromMinutes(3);                       // 한 파일을 기다리는 시간(짐작 · 재서 정하기)
        public static TimeSpan StopGrace = TimeSpan.FromSeconds(10);                  // [멈추기] 뒤 기다리는 시간

        public static PdfKind KindOf(string path)
        {
            PdfKind k; string e; try { e = Path.GetExtension(path); } catch (ArgumentException) { return PdfKind.None; }
            return e != null && Ext.TryGetValue(e, out k) ? k : PdfKind.None;
        }
        public static string ProgId(PdfKind k) { return k == PdfKind.Hwp ? "HWPFrame.HwpObject" : k == PdfKind.Excel ? "Excel.Application" : k == PdfKind.Slides ? "PowerPoint.Application" : null; }
        public static string Label(PdfKind k) { return k == PdfKind.Hwp ? "한글" : k == PdfKind.Excel ? "엑셀" : k == PdfKind.Slides ? "파워포인트" : "문서"; }
        static string Josa(PdfKind k) { return k == PdfKind.Slides ? "가" : "이"; }
        public static bool Installed(PdfKind k)
        {
            if (PretendMissing.Contains(k)) return false;
            try { return Type.GetTypeFromProgID(ProgId(k)) != null; } catch (Exception) { return false; }
        }
        public static string ProcName(PdfKind k) { return k == PdfKind.Hwp ? "Hwp" : k == PdfKind.Excel ? "EXCEL" : "POWERPNT"; }
        public static bool SlidesRunning() { try { return Process.GetProcessesByName("POWERPNT").Length > 0; } catch (Exception) { return false; } }

        // ───────────── 열기 전에 파일만 보고 살핀다 (① 인터넷 보관 파일 빼기 → ② 남은 것만 암호·열림) ─────────────
        public static PdfProbe Probe(string path, PdfKind k)
        {
            var r = new PdfProbe();
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) { r.Block = true; r.Text = "파일이 없어졌어요"; return r; }
                if ((fi.Attributes & (FileAttributes)0x00400000) != 0 || (fi.Attributes & (FileAttributes)0x00040000) != 0 || (fi.Attributes & FileAttributes.Offline) != 0)
                { r.Block = true; r.Text = "아직 이 PC에 없어요"; r.Tip = "인터넷에 보관된 파일이라 읽으면 내려받아져요. 먼저 이 PC로 내려받아 주세요."; return r; }      // 읽으면 내려받아지므로 읽지 않는다
                if (!Installed(k)) { r.Block = true; r.Text = Label(k) + Josa(k) + " 없어요"; r.Tip = "이 PC에 " + Label(k) + " 프로그램이 없어서 바꿀 수 없어요."; return r; }
                if (Encrypted(path, k)) { r.Block = true; r.Text = "암호가 걸려 있어요"; r.Tip = "암호가 걸린 문서는 열지 않아요."; return r; }
                if (k == PdfKind.Slides && SlidesRunning()) { r.Warn = true; r.Text = "파워포인트를 닫아 주세요"; r.Tip = "파워포인트가 켜져 있으면 열어 둔 발표를 건드릴 수 있어서 하지 않아요. 닫은 뒤 다시 눌러 주세요."; return r; }
                try { using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
                catch (IOException) { r.Warn = true; r.Text = "저장한 데까지만 담아요"; r.Tip = "다른 프로그램에서 열려 있어요. 저장한 내용까지만 PDF에 담아요."; }
                catch (UnauthorizedAccessException) { }
            }
            catch (Exception e) { r.Warn = true; r.Text = "만들 수 있어요"; r.Tip = "미리 살피지 못했어요: " + e.Message; }
            return r;
        }

        static readonly byte[] CfbSig = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };
        public static bool Encrypted(string path, PdfKind k)
        {
            try
            {
                byte[] head = new byte[8]; int got;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) got = f.Read(head, 0, 8);
                bool cfb = got == 8 && head.SequenceEqual(CfbSig); string ext = Path.GetExtension(path).ToLowerInvariant();
                if (k == PdfKind.Hwp)
                {
                    if (ext == ".hwpx") return !cfb && ZipHas(path, "META-INF/manifest.xml", "encryption-data");
                    if (!cfb) return false;
                    using (var c = Cfb.TryOpen(path)) { if (c == null) return false; byte[] h = c.Stream("FileHeader", 40); return h != null && h.Length >= 40 && (BitConverter.ToUInt32(h, 36) & (2u | 16u)) != 0; }
                }
                if (!cfb) return false;
                using (var c = Cfb.TryOpen(path))
                {
                    if (c == null) return false;
                    if (c.Has("EncryptedPackage")) return true;                 // 암호 건 xlsx·pptx
                    if (k == PdfKind.Excel)
                    {
                        byte[] w = c.Stream("Workbook", 2048) ?? c.Stream("Book", 2048); if (w == null) return false;
                        for (int p = 0; p + 4 <= w.Length;) { int id = BitConverter.ToUInt16(w, p), len = BitConverter.ToUInt16(w, p + 2); if (id == 0x2F) return true; p += 4 + len; }
                    }
                    else
                    {
                        if (c.Has("EncryptedSummary")) return true;
                        byte[] u = c.Stream("Current User", 16); if (u != null && u.Length >= 16 && BitConverter.ToUInt32(u, 12) == 0xF3D1C4DFu) return true;
                    }
                }
            }
            catch (Exception) { }
            return false;
        }
        static bool ZipHas(string path, string entry, string text)
        {
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var z = new ZipArchive(f, ZipArchiveMode.Read))
                {
                    var e = z.GetEntry(entry); if (e == null || e.Length > 4 * 1024 * 1024) return false;
                    using (var r = new StreamReader(e.Open(), Encoding.UTF8)) return r.ReadToEnd().IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch (Exception) { return false; }
        }

        // 아주 작은 복합 문서(OLE) 읽개: 이름으로 스트림의 앞부분만 읽는다
        sealed class Cfb : IDisposable
        {
            FileStream fs; int ssz, msz, cutoff; int[] fat, minifat = new int[0]; byte[] dir; int rootStart; byte[] mini;
            sealed class Ent { public string Name; public int Type, Start; public long Size; }
            List<Ent> ents = new List<Ent>();
            public void Dispose() { if (fs != null) fs.Dispose(); }
            public static Cfb TryOpen(string path)
            {
                var c = new Cfb();
                try { c.fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); c.Load(); return c; }
                catch (Exception) { c.Dispose(); return null; }
            }
            byte[] Sec(int id) { byte[] b = new byte[ssz]; fs.Position = (long)(id + 1) * ssz; int n = 0; while (n < ssz) { int r = fs.Read(b, n, ssz - n); if (r <= 0) break; n += r; } return b; }
            void Load()
            {
                byte[] h = new byte[512]; fs.Position = 0; if (fs.Read(h, 0, 512) != 512 || !h.Take(8).SequenceEqual(CfbSig)) throw new InvalidDataException();
                ssz = 1 << BitConverter.ToUInt16(h, 0x1E); msz = 1 << BitConverter.ToUInt16(h, 0x20); cutoff = (int)BitConverter.ToUInt32(h, 0x38);
                int firstDir = BitConverter.ToInt32(h, 0x30), firstMini = BitConverter.ToInt32(h, 0x3C), nMini = BitConverter.ToInt32(h, 0x40), difat = BitConverter.ToInt32(h, 0x44), nDifat = BitConverter.ToInt32(h, 0x48);
                if (ssz < 512 || ssz > 4096) throw new InvalidDataException();
                var fatIds = new List<int>(); for (int i = 0; i < 109; i++) { int v = BitConverter.ToInt32(h, 0x4C + i * 4); if (v >= 0) fatIds.Add(v); }
                for (int n = 0; n < nDifat && difat >= 0 && n < 4096; n++) { byte[] s = Sec(difat); for (int i = 0; i < ssz / 4 - 1; i++) { int v = BitConverter.ToInt32(s, i * 4); if (v >= 0) fatIds.Add(v); } difat = BitConverter.ToInt32(s, ssz - 4); }
                var fl = new List<int>(); foreach (int id in fatIds) { byte[] s = Sec(id); for (int i = 0; i < ssz / 4; i++) fl.Add(BitConverter.ToInt32(s, i * 4)); }
                fat = fl.ToArray();
                dir = Chain(firstDir, 4 * 1024 * 1024);
                for (int p = 0; p + 128 <= dir.Length; p += 128)
                {
                    int nl = BitConverter.ToUInt16(dir, p + 64); var e = new Ent { Type = dir[p + 66], Start = BitConverter.ToInt32(dir, p + 116), Size = BitConverter.ToUInt32(dir, p + 120) };
                    e.Name = nl >= 2 ? Encoding.Unicode.GetString(dir, p, Math.Min(64, nl) - 2) : ""; ents.Add(e);
                }
                if (ents.Count > 0) rootStart = ents[0].Start;
                if (nMini > 0 && firstMini >= 0) { byte[] m = Chain(firstMini, 4 * 1024 * 1024); minifat = new int[m.Length / 4]; Buffer.BlockCopy(m, 0, minifat, 0, minifat.Length * 4); }
            }
            byte[] Chain(int start, int max)
            {
                var ms = new MemoryStream(); int id = start, guard = 0;
                while (id >= 0 && id < fat.Length && guard++ < 1000000 && ms.Length < max) { byte[] s = Sec(id); ms.Write(s, 0, s.Length); id = fat[id]; }
                return ms.ToArray();
            }
            Ent Find(string name) { return ents.FirstOrDefault(e => e.Type == 2 && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)); }
            public bool Has(string name) { return ents.Any(e => (e.Type == 2 || e.Type == 1) && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)); }
            public byte[] Stream(string name, int max)
            {
                var e = Find(name); if (e == null) return null;
                int want = (int)Math.Min(e.Size, max);
                if (e.Size >= cutoff) { byte[] all = Chain(e.Start, want + ssz); return all.Take(want).ToArray(); }
                if (mini == null) mini = Chain(rootStart, 16 * 1024 * 1024);
                var o = new MemoryStream(); int id = e.Start, guard = 0;
                while (id >= 0 && id < minifat.Length && o.Length < want && guard++ < 100000) { long off = (long)id * msz; if (off + msz > mini.Length) break; o.Write(mini, (int)off, msz); id = minifat[id]; }
                return o.ToArray().Take(want).ToArray();
            }
        }

        // ───────────── 복사본 만들기 (원본은 읽기만) ─────────────
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        public static string CopyIn(string src, string root, int n)
        {
            string dir = Path.Combine(root, n.ToString()); Directory.CreateDirectory(dir);
            string dst = Path.Combine(dir, Path.GetFileName(src));
            using (var a = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var b = new FileStream(dst, FileMode.CreateNew, FileAccess.Write, FileShare.None)) a.CopyTo(b, 1 << 20);
            try
            {   // 인터넷에서 받은 표시(Zone.Identifier)는 복사본에도 그대로 둔다(지우지 않는다)
                using (var h = CreateFileW(src + ":Zone.Identifier", 0x80000000u, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (!h.IsInvalid)
                    {
                        byte[] z; using (var s = new FileStream(h, FileAccess.Read)) { z = new byte[4096]; int c = s.Read(z, 0, z.Length); Array.Resize(ref z, c); }
                        using (var w = CreateFileW(dst + ":Zone.Identifier", 0x40000000u, 0, IntPtr.Zero, 2, 0, IntPtr.Zero)) { if (!w.IsInvalid) using (var s = new FileStream(w, FileAccess.Write)) s.Write(z, 0, z.Length); }
                    }
                }
            }
            catch (Exception) { }
            return dst;
        }

        // ───────────── 만든 PDF 내보내기 ─────────────
        // 원본 폴더에 숨긴 임시 이름으로 끝까지 복사한 뒤 File.Move 로 이름만 바꾼다(같은 이름이 있으면 실패해 덮어쓰지 않고 다음 번호). 실패하면 우리가 만든 임시 파일만 지운다.
        public static string Publish(string tempPdf, string dir, string wantedName, Action<string> markOwn)
        {
            string stem = Path.GetFileNameWithoutExtension(wantedName);
            for (int i = 1; i < 10000; i++)
            {
                string name = i == 1 ? stem + ".pdf" : stem + " (" + i + ").pdf", fin = Path.Combine(dir, name);
                if (File.Exists(fin) || Directory.Exists(fin)) continue;
                string tmp = Path.Combine(dir, "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".pdf.tmp"); bool made = false;
                try
                {
                    using (var a = new FileStream(tempPdf, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var b = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { made = true; a.CopyTo(b, 1 << 20); }
                    try { File.SetAttributes(tmp, FileAttributes.Hidden); } catch (Exception) { }
                    if (markOwn != null) markOwn(fin);
                    File.Move(tmp, fin);                       // 같은 이름이 생겼으면 IOException (덮어쓰지 않음)
                    try { File.SetAttributes(fin, File.GetAttributes(fin) & ~FileAttributes.Hidden); } catch (Exception) { }   // 임시 때 붙인 숨김을 떼야 폴더에 보인다
                    return fin;
                }
                catch (IOException e)
                {
                    if (made) { try { File.SetAttributes(tmp, FileAttributes.Normal); File.Delete(tmp); } catch (Exception) { } }
                    if (File.Exists(fin)) continue;            // 그새 같은 이름이 생김 → 다음 번호
                    throw new PdfFail(IsFull(e) ? "저장할 자리가 모자라요" : "못 만들었어요", e.Message);
                }
                catch (UnauthorizedAccessException e)
                {
                    if (made) { try { File.SetAttributes(tmp, FileAttributes.Normal); File.Delete(tmp); } catch (Exception) { } }
                    throw new PdfFail("이 폴더에는 못 만들어요", e.Message);
                }
            }
            throw new PdfFail("못 만들었어요", "쓸 수 있는 이름을 찾지 못했어요");
        }
        static bool IsFull(IOException e) { int h = Marshal.GetHRForException(e) & 0xFFFF; return h == 112 || h == 39; }     // ERROR_DISK_FULL · ERROR_HANDLE_DISK_FULL

        public sealed class PdfFail : Exception { public PdfFail(string why, string detail) : base(detail) { Why = why; } public string Why; }

        // ───────────── 쪽수 ─────────────
        public static int Pages(string pdf)
        {
            byte[] b = File.ReadAllBytes(pdf); if (b.Length < 8 || b[0] != '%' || b[1] != 'P') return 0;
            if (PageCounter != null) { try { return PageCounter(b); } catch (Exception) { } }
            return Regex.Matches(Encoding.ASCII.GetString(b), @"/Type\s*/Page(?![s\w])").Count;
        }

        // ───────────── 뒤에서 일하는 부품 ─────────────
        static class L
        {
            [ThreadStatic] public static DateTime Deadline;
            public static object Get(object o, string n, params object[] a) { return Do(o, n, BindingFlags.GetProperty, a); }
            public static void Set(object o, string n, object v) { Do(o, n, BindingFlags.SetProperty, new[] { v }); }
            public static object Call(object o, string n, params object[] a) { return Do(o, n, BindingFlags.InvokeMethod, a); }
            static object Do(object o, string n, BindingFlags f, object[] a)
            {
                for (int tries = 0; ; tries++)
                {
                    try { return o.GetType().InvokeMember(n, f, null, o, a); }
                    catch (TargetInvocationException e)
                    {
                        var ce = e.InnerException as COMException; uint hr = ce == null ? 0u : (uint)ce.ErrorCode;
                        bool busy = hr == 0x8001010A || hr == 0x80010001;             // 프로그램이 바쁘다고 답함 → 잠깐 뒤 다시
                        if (busy && DateTime.Now < Deadline) { Thread.Sleep(400); continue; }
                        throw e.InnerException ?? e;
                    }
                }
            }
            public static void Free(object o) { try { if (o != null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o); } catch (Exception) { } }
        }

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        public static bool HasVisibleWindow(int pid)
        {
            bool any = false;
            EnumWindows(delegate(IntPtr h, IntPtr l) { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid && IsWindowVisible(h)) { any = true; return false; } return true; }, IntPtr.Zero);
            return any;
        }
        static int PidOfHwnd(object hwnd) { try { uint p; GetWindowThreadProcessId(new IntPtr(Convert.ToInt32(hwnd)), out p); return (int)p; } catch (Exception) { return 0; } }
        static HashSet<int> Pids(string name) { var s = new HashSet<int>(); try { foreach (var p in Process.GetProcessesByName(name)) s.Add(p.Id); } catch (Exception) { } return s; }

        // 한 파일 일하는 동안의 기록(밖에서 멎었을 때 끊어도 되는지 판단하려고)
        sealed class Live { public int Expect; public int Pid; public DateTime Start; public bool Certain; public string Name; public string PidFile; }

        public sealed class Runner : IDisposable
        {
            public readonly string Root; BlockingCollection<Action> q; Thread th;
            public Runner() { Root = Path.Combine(Path.GetTempPath(), "KanKanPdf_" + Process.GetCurrentProcess().Id + "_" + DateTime.Now.Ticks); Directory.CreateDirectory(Root); }
            void Ensure()
            {
                if (th != null && th.IsAlive) return;
                q = new BlockingCollection<Action>(); var my = q;
                th = new Thread(() => { try { foreach (var a in my.GetConsumingEnumerable()) a(); } catch (Exception) { } }) { IsBackground = true, Name = "KanKanView.batchpdf" };
                th.SetApartmentState(ApartmentState.STA); th.Start();
            }
            public void Cleanup(int n) { try { string d = Path.Combine(Root, n.ToString()); if (Directory.Exists(d)) Directory.Delete(d, true); } catch (Exception) { } try { string p = Path.Combine(Root, "o" + n + ".pdf"); if (File.Exists(p)) File.Delete(p); } catch (Exception) { } }
            public void Dispose() { try { if (q != null) q.CompleteAdding(); } catch (Exception) { } try { if (Directory.Exists(Root)) Directory.Delete(Root, true); } catch (Exception) { } }

            // 한 파일: 복사본을 열어 PDF 로. 돌려받는 PDF 는 임시 폴더에 있다(내보낸 뒤 Cleanup(n))
            public PdfResult Run(string src, PdfKind k, int n, Func<bool> cancelled)
            {
                var t0 = DateTime.Now; var live = new Live { Name = ProcName(k) }; PdfResult res = null; var done = new ManualResetEvent(false);
                Ensure();
                q.Add(delegate
                {
                    try { L.Deadline = DateTime.Now + Limit; res = Work(src, k, n, live); }
                    catch (PdfFail f) { res = new PdfResult { Why = f.Why, Detail = f.Message }; }
                    catch (Exception e) { res = new PdfResult { Why = "못 만들었어요", Detail = Short(e) }; }
                    finally { done.Set(); }
                });
                DateTime? cancelAt = null; bool timedOut = false, cancelCut = false;
                while (!done.WaitOne(200))
                {
                    if (cancelAt == null && cancelled != null && cancelled()) cancelAt = DateTime.Now;
                    timedOut = DateTime.Now - t0 > Limit; cancelCut = cancelAt != null && DateTime.Now - cancelAt.Value > StopGrace;
                    if (!timedOut && !cancelCut) continue;
                    bool killed = KillOurs(live);                                        // 두 가지가 모두 맞을 때만
                    if (!done.WaitOne(killed ? 15000 : 2000)) { th = null; return new PdfResult { Why = timedOut ? "너무 오래 걸렸어요" : "멈춰서 안 만들었어요", Cancelled = !timedOut, KindStuck = true, Detail = killed ? "끊었는데도 안 돌아왔어요" : "멎은 프로그램을 끊어도 되는지 확실하지 않아서 그대로 뒀어요", Secs = (DateTime.Now - t0).TotalSeconds }; }
                    break;
                }
                done.Dispose();
                if (res == null) res = new PdfResult { Why = "못 만들었어요" };
                if (timedOut || cancelCut) { res = new PdfResult { Why = timedOut ? "너무 오래 걸렸어요" : "멈춰서 안 만들었어요", Cancelled = !timedOut, Detail = res.Detail }; }
                try { Directory.Delete(Path.Combine(Root, n.ToString()), true); } catch (Exception) { }      // 복사본은 바로 지움(성공·실패 모두)
                res.Secs = (DateTime.Now - t0).TotalSeconds; return res;
            }

            static bool KillOurs(Live l)
            {
                try
                {
                    if (!l.Certain || l.Pid <= 0) return false;
                    var p = Process.GetProcessById(l.Pid);
                    if (!string.Equals(p.ProcessName, l.Name, StringComparison.OrdinalIgnoreCase) || Math.Abs((p.StartTime - l.Start).TotalSeconds) > 1) return false;     // ① 우리가 띄운 것이 확실함
                    if (HasVisibleWindow(l.Pid)) return false;                                                                                                            // ② 보이는 창이 하나도 없음
                    p.Kill(); return true;
                }
                catch (Exception) { return false; }
            }

            PdfResult Work(string src, PdfKind k, int n, Live live)
            {
                string copy = CopyIn(src, Root, n), pdf = Path.Combine(Root, "o" + n + ".pdf"); PdfResult r;
                if (k == PdfKind.Excel) r = Excel(copy, pdf, live);
                else if (k == PdfKind.Slides) r = Slides(copy, pdf, live);
                else r = HwpHidden(copy, pdf, live);
                if (r.Ok)
                {
                    if (!File.Exists(pdf)) return new PdfResult { Why = "못 만들었어요", Detail = "PDF 파일이 만들어지지 않았어요" };
                    r.Pages = Pages(pdf); r.Pdf = pdf;
                    if (live.Expect > 0 && r.Pages != live.Expect) { try { File.Delete(pdf); } catch (Exception) { } return new PdfResult { Why = "못 만들었어요", Detail = "쪽수(" + r.Pages + ")가 보이는 슬라이드 수(" + live.Expect + ")와 달라서 버렸어요" }; }
                    if (r.Pages < 1) { try { File.Delete(pdf); } catch (Exception) { } return new PdfResult { Why = "담을 내용이 없어요", Detail = "쪽이 0개인 PDF라 버렸어요" }; }
                }
                else { try { if (File.Exists(pdf)) File.Delete(pdf); } catch (Exception) { } }
                return r;
            }

            // 새로 띄운 프로그램임을 확인한다: 번호가 이전에 없던 것이고 시작 시각이 방금이어야 한다
            static bool Own(Live live, HashSet<int> before, int pid, DateTime t0, string procName)
            {
                if (pid <= 0)
                {   // 창 번호로 못 알아내면, 방금 새로 생긴 같은 이름 프로세스가 딱 하나일 때만 우리 것으로 본다
                    var fresh = new List<int>();
                    for (int i = 0; i < 10 && fresh.Count == 0; i++) { foreach (var p in Process.GetProcessesByName(procName)) { try { if (!before.Contains(p.Id) && p.StartTime >= t0.AddSeconds(-2)) fresh.Add(p.Id); } catch (Exception) { } } if (fresh.Count == 0) Thread.Sleep(200); }
                    if (fresh.Count != 1) return false; pid = fresh[0];
                }
                if (before.Contains(pid)) return false;
                try
                {
                    var p = Process.GetProcessById(pid); if (p.StartTime < t0.AddSeconds(-2)) return false; live.Pid = pid; live.Start = p.StartTime; live.Certain = true;
                    if (live.PidFile != null) { try { File.WriteAllText(live.PidFile, pid + " " + live.Start.Ticks); } catch (Exception) { } }   // 한글 도우미: 칸칸에 우리 한글 번호를 바로 알림
                    return true;
                }
                catch (Exception) { return false; }
            }
            // 프로그램 정리: 사용자이 그새 연 문서가 우리 쪽에 붙었으면 끄지 않고 손만 뗀다(그 프로그램이 보이게 하고)
            static void Leave(object app, bool foreign, Live live)
            {
                try
                {
                    if (foreign) { try { L.Set(app, "Visible", true); } catch (Exception) { } }
                    else { try { L.Call(app, "Quit"); } catch (Exception) { } }
                }
                catch (Exception) { }
                L.Free(app); GC.Collect(); GC.WaitForPendingFinalizers();          // 남은 연결을 놓아야 프로그램이 끝까지 닫힌다
                if (!foreign && live.Certain)
                {   // 끝났는지 잠깐 보고, 안 끝났고 두 가지가 맞을 때만 끊는다
                    for (int i = 0; i < 100; i++) { if (!Alive(live)) return; Thread.Sleep(200); }
                    KillOurs(live);
                }
            }
            static bool Alive(Live l) { try { var p = Process.GetProcessById(l.Pid); return !p.HasExited && Math.Abs((p.StartTime - l.Start).TotalSeconds) <= 1; } catch (Exception) { return false; } }

            // ── 엑셀 ──
            PdfResult Excel(string copy, string pdf, Live live)
            {
                object app = null, wbs = null, wb = null; bool foreign = false, attached = false; var t0 = DateTime.Now; var before = Pids("EXCEL");
                try
                {
                    app = Activator.CreateInstance(Type.GetTypeFromProgID("Excel.Application"));
                    int pid = 0; try { pid = PidOfHwnd(L.Get(app, "Hwnd")); } catch (Exception) { }
                    if (!Own(live, before, pid, t0, "EXCEL")) { attached = true; return new PdfResult { Why = "못 만들었어요", Detail = "켜져 있는 엑셀에 붙어서 하지 않았어요" }; }
                    T(t0, "엑셀 켜짐");
                    L.Set(app, "Visible", false); L.Set(app, "DisplayAlerts", false); L.Set(app, "AutomationSecurity", 3);
                    if (Convert.ToInt32(L.Get(app, "AutomationSecurity")) != 3) return new PdfResult { Why = "못 만들었어요", Detail = "매크로를 끄지 못해서 하지 않았어요" };
                    try { L.Set(app, "EnableEvents", false); L.Set(app, "ScreenUpdating", false); L.Set(app, "AskToUpdateLinks", false); L.Set(app, "Interactive", false); } catch (Exception) { }
                    wbs = L.Get(app, "Workbooks"); var M = Type.Missing;
                    try { wb = L.Call(wbs, "Open", copy, 0, true, M, "kk-nopass", "kk-nopass", true, M, M, false, false, M, false, M, 0); }
                    catch (Exception e) { return new PdfResult { Why = "문서를 열지 못했어요", Detail = Short(e) }; }
                    T(t0, "엑셀 문서 열림");
                    // 보이는 시트(완전히 숨긴 것 제외)에 내용이 있는지
                    object sheets = L.Get(wb, "Sheets"); int cnt = Convert.ToInt32(L.Get(sheets, "Count")); int visible = 0, filled = 0;
                    for (int i = 1; i <= cnt; i++)
                    {
                        object sh = L.Get(sheets, "Item", i);
                        try
                        {
                            if (Convert.ToInt32(L.Get(sh, "Visible")) != -1) continue; visible++;
                            bool isSheet = true; try { L.Get(sh, "UsedRange"); } catch (Exception) { isSheet = false; }
                            if (!isSheet) { filled++; continue; }                                    // 차트 시트
                            object cells = L.Get(sh, "Cells"); object wf = L.Get(app, "WorksheetFunction");
                            double a = Convert.ToDouble(L.Call(wf, "CountA", cells)); int shapes = Convert.ToInt32(L.Get(L.Get(sh, "Shapes"), "Count"));
                            if (a > 0 || shapes > 0) filled++;
                        }
                        finally { L.Free(sh); }
                    }
                    if (visible == 0 || filled == 0) return new PdfResult { Why = "담을 내용이 없어요", Detail = visible == 0 ? "보이는 시트가 없어요" : "보이는 시트가 모두 비어 있어요" };
                    try { L.Call(wb, "ExportAsFixedFormat", 0, pdf, 0, true, false, M, M, false); }
                    catch (Exception e) { return new PdfResult { Why = "못 만들었어요", Detail = Short(e) }; }
                    T(t0, "엑셀 PDF 저장됨");
                    return new PdfResult { Ok = true };
                }
                finally
                {
                    try { if (wb != null) L.Call(wb, "Close", false); } catch (Exception) { }
                    try { if (wbs != null && !foreign) foreign = Convert.ToInt32(L.Get(wbs, "Count")) > 0; } catch (Exception) { foreign = true; }
                    L.Free(wb); L.Free(wbs); if (app != null) { if (attached) L.Free(app); else Leave(app, foreign, live); T(t0, "엑셀 정리됨"); }
                }
            }

            // ── 파워포인트 ──
            PdfResult Slides(string copy, string pdf, Live live)
            {
                object app = null, pres0 = null, pres = null; bool foreign = false, attached = false; var t0 = DateTime.Now;
                if (SlidesRunning()) return new PdfResult { Why = "파워포인트가 열려 있어요", Detail = "파워포인트가 켜져 있어서 하지 않았어요" };
                var before = Pids("POWERPNT");
                try
                {
                    app = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application"));
                    int pid = 0; try { pid = PidOfHwnd(L.Get(app, "HWND")); } catch (Exception) { }
                    if (!Own(live, before, pid, t0, "POWERPNT")) { attached = true; return new PdfResult { Why = "파워포인트가 열려 있어요", Detail = "켜져 있는 파워포인트에 붙어서 하지 않았어요" }; }
                    T(t0, "파워포인트 켜짐");
                    try { L.Set(app, "AutomationSecurity", 3); } catch (Exception) { }
                    try { if (Convert.ToInt32(L.Get(app, "AutomationSecurity")) != 3) return new PdfResult { Why = "못 만들었어요", Detail = "매크로를 끄지 못해서 하지 않았어요" }; } catch (Exception) { }
                    pres0 = L.Get(app, "Presentations");
                    try { pres = L.Call(pres0, "Open", copy, -1, 0, 0); }          // 읽기 전용 · 제목 있음 · 창 없이
                    catch (Exception e) { return new PdfResult { Why = "문서를 열지 못했어요", Detail = Short(e) }; }
                    T(t0, "발표 열림");
                    object slides = L.Get(pres, "Slides"); int cnt = Convert.ToInt32(L.Get(slides, "Count")), shown = 0;
                    for (int i = 1; i <= cnt; i++) { object s = L.Call(slides, "Item", i); try { if (Convert.ToInt32(L.Get(L.Get(s, "SlideShowTransition"), "Hidden")) == 0) shown++; } finally { L.Free(s); } }
                    if (shown == 0) return new PdfResult { Why = "담을 내용이 없어요", Detail = cnt == 0 ? "슬라이드가 없어요" : "슬라이드가 모두 숨겨져 있어요" };
                    try { L.Set(L.Get(pres, "PrintOptions"), "PrintHiddenSlides", 0); } catch (Exception) { }   // 숨긴 슬라이드는 코드에서도 빼도록 정한다
                    T(t0, "슬라이드 셈 " + shown + "/" + cnt);
                    try { L.Call(pres, "SaveCopyAs", pdf, 32); live.Expect = shown; }                       // 32 = PDF (한 쪽에 슬라이드 하나)
                    catch (Exception e) { return new PdfResult { Why = "못 만들었어요", Detail = Short(e) }; }
                    return new PdfResult { Ok = true };
                }
                finally
                {
                    try { if (pres != null) L.Call(pres, "Close"); } catch (Exception) { }
                    try { if (pres0 != null && !foreign) foreign = Convert.ToInt32(L.Get(pres0, "Count")) > 0; } catch (Exception) { foreign = true; }
                    L.Free(pres); L.Free(pres0); if (app != null) { if (attached) L.Free(app); else Leave(app, foreign, live); }
                    if (!foreign) for (int i = 0; i < 100 && SlidesRunning(); i++) Thread.Sleep(200);   // 우리 파워포인트가 끝까지 닫힌 뒤 다음 문서로
                }
            }

            // ── 한글은 숨은 바탕화면의 도우미에서 ──
            //  한글은 켜지는 순간 작은 창(160x28)을 띄우고 맨 앞을 가져간다(켠 뒤 숨기기는 늦음). 한글은 '부르는 프로세스'의 바탕화면에
            //  켜지므로(같은 프로세스 안에서 스레드만 옮기는 것으로는 안 됨 · 재 봄), 이 dll 에 넣어 둔 작은 도우미 exe 를 숨은 바탕화면에
            //  켜서 그 안에서 한글을 부른다. 사용자 화면에는 한글 창이 뜨지도 맨 앞을 뺏지도 않는다.
            //  도우미를 못 꺼내거나 못 켜면 전처럼 여기서 한다(창은 뜨지만 PDF 는 만든다).
            //  되돌리기: Work() 의 HwpHidden(copy, pdf, live) 를 Hwp(copy, pdf, live) 로 바꾸면 전과 같다.
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            struct StartInfo { public int cb; public string reserved, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, stdIn, stdOut, stdErr; }
            [StructLayout(LayoutKind.Sequential)] struct ProcInfo { public IntPtr process, thread; public int pid, tid; }
            [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr dev, IntPtr mode, int flags, uint access, IntPtr sec);
            [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desk);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, IntPtr env, string dir, ref StartInfo si, out ProcInfo pi);
            [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
            [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
            [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
            [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
            static string Q(string s) { return "\"" + s + "\""; }

            static PdfResult HwpHidden(string copy, string pdf, Live live)
            {
                string host = HostExe(), dll = typeof(PdfCom).Assembly.Location;
                if (host == null || string.IsNullOrEmpty(dll) || !File.Exists(dll)) return Hwp(copy, pdf, live);
                string res = pdf + ".res", pidf = pdf + ".pid", dn = "KanKanPdf_" + Process.GetCurrentProcess().Id + "_" + DateTime.Now.Ticks;
                IntPtr desk = CreateDesktopW(dn, IntPtr.Zero, IntPtr.Zero, 0, 0x01FF, IntPtr.Zero);   // 0x01FF = 바탕화면 모든 권한
                if (desk == IntPtr.Zero) return Hwp(copy, pdf, live);
                var si = new StartInfo(); si.cb = Marshal.SizeOf(typeof(StartInfo)); si.desktop = dn; ProcInfo pi;
                if (!CreateProcessW(host, new StringBuilder(Q(host) + " " + Q(dll) + " " + Q(copy) + " " + Q(pdf) + " " + Q(res)), IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref si, out pi))   // 0x08000000 = 콘솔 창 없이
                { CloseDesktop(desk); return Hwp(copy, pdf, live); }
                bool fallback = false; PdfResult r = null;
                try
                {
                    while (WaitForSingleObject(pi.process, 200) != 0)
                    {
                        if (!live.Certain) ReadPid(pidf, live);
                        if (DateTime.Now > L.Deadline.AddSeconds(30)) TerminateProcess(pi.process, 1);   // 칸칸 쪽 시간 제한을 넘기고도 안 끝나면 도우미(우리가 켠 것)만 끊는다
                    }
                    if (!live.Certain) ReadPid(pidf, live);
                    uint code; GetExitCodeProcess(pi.process, out code);
                    string[] ln = null; try { if (File.Exists(res)) ln = File.ReadAllLines(res, Encoding.UTF8); } catch (Exception) { }
                    if (ln != null && ln.Length >= 1) r = new PdfResult { Ok = ln[0] == "1", Why = ln.Length > 1 && ln[1].Length > 0 ? ln[1] : null, Detail = ln.Length > 2 && ln[2].Length > 0 ? ln[2] : null };
                    else if ((code == 2 || code == 3) && !live.Certain) fallback = true;                 // 도우미가 엔진을 못 불러 한글도 안 켰음 → 전처럼
                    else r = new PdfResult { Why = "못 만들었어요", Detail = "한글 도우미가 결과를 남기지 못했어요(" + code + ")" };
                }
                finally
                {   // 숨은 바탕화면의 한글은 사용자이 볼 수도 쓸 수도 없으니, 우리 한글이 그래도 안 꺼졌으면 여기(보이는 쪽)에서 두 가지 확인 뒤 끊는다
                    for (int i = 0; i < 25 && live.Certain && Alive(live); i++) Thread.Sleep(200);
                    if (live.Certain && Alive(live)) KillOurs(live);
                    CloseHandle(pi.thread); CloseHandle(pi.process); CloseDesktop(desk);
                    try { File.Delete(res); } catch (Exception) { } try { File.Delete(pidf); } catch (Exception) { }
                }
                return fallback ? Hwp(copy, pdf, live) : r;
            }
            static void ReadPid(string pidf, Live live)
            {
                try
                {
                    if (!File.Exists(pidf)) return; var s = File.ReadAllText(pidf).Split(' '); if (s.Length < 2) return;
                    live.Pid = int.Parse(s[0]); live.Start = new DateTime(long.Parse(s[1])); live.Certain = true;
                }
                catch (Exception) { }
            }
            // 도우미 쪽(KanKanHwpPdf.exe 가 숨은 바탕화면에서 부름): 한글로 PDF 를 만들고 결과를 파일에 적는다
            static int HwpChild(string copy, string pdf, string res)
            {
                var live = new Live { Name = ProcName(PdfKind.Hwp), PidFile = pdf + ".pid" }; PdfResult r;
                L.Deadline = DateTime.Now + Limit;
                try { r = Hwp(copy, pdf, live); }
                catch (PdfFail f) { r = new PdfResult { Why = f.Why, Detail = f.Message }; }
                catch (Exception e) { r = new PdfResult { Why = "못 만들었어요", Detail = Short(e) }; }
                File.WriteAllText(res, (r.Ok ? "1" : "0") + "\n" + (r.Why ?? "") + "\n" + (r.Detail ?? "").Replace("\r", " ").Replace("\n", " "), Encoding.UTF8);
                return 0;
            }
            // dll 안의 도우미를 %LOCALAPPDATA%\KanKanView\hwppdf-<확인값>\ 에 꺼낸다(내용이 같으면 그대로 씀) · 없거나 못 꺼내면 null
            static string hostPath; static readonly object hostLock = new object();
            static string HostExe()
            {
                lock (hostLock)
                {
                    try
                    {
                        if (hostPath != null && File.Exists(hostPath)) return hostPath;
                        byte[] b; using (var s = typeof(PdfCom).Assembly.GetManifestResourceStream("KanKanView.hwppdf.exe")) { if (s == null) return null; var m = new MemoryStream(); s.CopyTo(m); b = m.ToArray(); }
                        string sha; using (var h = SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(b)).Replace("-", "");
                        string t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KanKanView", "hwppdf-" + sha.Substring(0, 8), "KanKanHwpPdf.exe");
                        if (!File.Exists(t) || !File.ReadAllBytes(t).SequenceEqual(b))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(t));
                            string tmp = t + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                            File.WriteAllBytes(tmp, b);
                            try { if (File.Exists(t)) File.Delete(t); File.Move(tmp, t); }
                            catch (Exception) { try { File.Delete(tmp); } catch (Exception) { } if (!File.Exists(t) || !File.ReadAllBytes(t).SequenceEqual(b)) return null; }
                        }
                        return hostPath = t;
                    }
                    catch (Exception) { return null; }
                }
            }

            // ── 한글 ──
            static PdfResult Hwp(string copy, string pdf, Live live)
            {
                object app = null; bool foreign = false, attached = false; var t0 = DateTime.Now; var before = Pids("Hwp");
                try
                {
                    app = Activator.CreateInstance(Type.GetTypeFromProgID("HWPFrame.HwpObject"));
                    int pid = 0; Thread.Sleep(200);
                    foreach (var p in Process.GetProcessesByName("Hwp")) { if (!before.Contains(p.Id) && p.StartTime >= t0.AddSeconds(-2)) { pid = p.Id; break; } }
                    if (!Own(live, before, pid, t0, "Hwp")) { attached = true; return new PdfResult { Why = "못 만들었어요", Detail = "켜져 있는 한글에 붙어서 하지 않았어요" }; }
                    try { object ws = L.Get(app, "XHwpWindows"); object w = L.Get(ws, "Active_XHwpWindow"); L.Set(w, "Visible", false); } catch (Exception) { }
                    bool ok; try { ok = Convert.ToBoolean(L.Call(app, "Open", copy, "", "lock:false;suspendpassword:true;versionwarning:false")); }
                    catch (Exception e) { return new PdfResult { Why = "문서를 열지 못했어요", Detail = Short(e) }; }
                    if (!ok) return new PdfResult { Why = "문서를 열지 못했어요", Detail = "한글이 문서를 열지 못했어요" };
                    try { ok = Convert.ToBoolean(L.Call(app, "SaveAs", pdf, "PDF", "")); }
                    catch (Exception e) { return new PdfResult { Why = "못 만들었어요", Detail = Short(e) }; }
                    if (!ok) return new PdfResult { Why = "못 만들었어요", Detail = "한글이 PDF로 저장하지 못했어요" };
                    return new PdfResult { Ok = true };
                }
                finally
                {
                    if (app != null && attached) L.Free(app);
                    else if (app != null)
                    {
                        // 우리 문서만 닫고, 우리 것이 아닌 문서(경로가 있거나 고친 것)가 있으면 끄지 않는다
                        try
                        {
                            object docs = L.Get(app, "XHwpDocuments"); int c = Convert.ToInt32(L.Get(docs, "Count"));
                            for (int i = c - 1; i >= 0; i--)
                            {
                                object d = L.Get(docs, "Item", i); string p = ""; bool dirty = false;
                                try { p = Convert.ToString(L.Get(d, "FullName")); } catch (Exception) { try { p = Convert.ToString(L.Get(d, "Path")); } catch (Exception) { } }
                                try { dirty = Convert.ToBoolean(L.Get(d, "Modified")); } catch (Exception) { }
                                if (p.Length > 0 && string.Equals(Path.GetFullPath(p), Path.GetFullPath(copy), StringComparison.OrdinalIgnoreCase)) { try { L.Call(d, "Close", false); } catch (Exception) { } }
                                else if (p.Length > 0 || dirty) foreign = true;
                                L.Free(d);
                            }
                            L.Free(docs);
                        }
                        catch (Exception) { foreign = true; }
                        if (!foreign) { try { L.Call(app, "Clear", 1); } catch (Exception) { } }
                        Leave(app, foreign, live);
                    }
                }
            }

            static string Short(Exception e)
            {
                string m = (e.Message ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); if (m.Length > 240) m = m.Substring(0, 240) + "…"; return m;
            }
        }
    }
}
