using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KanKanView
{
    // v1.26.2 설정·즐겨찾기·탭 기록을 안전하게 적고 되살린다. KanKanView.dll 과 KanKanPlus.dll 이 이 파일을 같이 쓴다(파일 형식은 예전 그대로).
    //  적기: 옆에 새 파일을 다 적어 디스크까지 내린다 → 지금 것을 .bak 으로 남긴다 → 한 번에 자리만 바꾼다. 어느 순간 끊겨도 원래 이름에는 옛 것이나 새 것이 온전히 있다.
    //  되살리기: 켤 때 본체가 읽기 전에, 없어졌거나 비었거나 잘린 파일을 가장 최근의 온전한 것(.tmp·.new·.bak·.keep)으로 되돌린다. 깨진 것도 '.깨짐_날짜'로 남긴다.
    //  잠김: 끝내 못 읽은 파일은 이번에 켠 동안 덮어쓰지 않는다(기본값으로 지워지는 것을 막음).
    static class SafeFile
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileEx(string from, string to, int how);
        public static Action<string> Log = s => { };
        public static Action<string, string, bool> Tell = (path, why, unread) => { };      // 못 적었을 때 알림(파일, 까닭, 못 읽어서인지)
        public sealed class Cut : Exception { }
        public static string TestCut;      // 시험: 이 걸음에서 프로그램이 꺼진 척(half·tmp·bak·swap)
        static readonly object gate = new object();
        static readonly HashSet<string> unread = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, byte[]> waiting = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        static readonly byte[] Bom = { 0xEF, 0xBB, 0xBF };
        static readonly string[] Sides = { ".tmp", ".tmp2", ".new", ".bak", ".keep" };
        static readonly string[] NeverEmpty = { "session.txt", "appearance.txt", "columns.txt", "kankanview.txt", "kankanplus.txt" };

        static void At(string step) { if (TestCut == step) throw new Cut(); }
        public static bool Unread(string path) { lock (gate) return unread.Contains(path); }
        public static void MarkUnread(string path, string why) { lock (gate) if (!unread.Add(path)) return; Log("못 읽어서 이번에는 덮어쓰지 않음: " + Path.GetFileName(path) + " " + why); Tell(path, why, true); }
        public static void ClearUnread(string path) { lock (gate) unread.Remove(path); }

        // ── 읽기 ── 없으면 null. 잠겨 있으면 wait(ms) 만큼 다시 해 보고 안 되면 오류
        public static byte[] Read(string path, int wait)
        {
            for (int until = Environment.TickCount + wait; ; Thread.Sleep(40))
                try
                {
                    using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var m = new MemoryStream(); f.CopyTo(m); return m.ToArray(); }
                }
                catch (FileNotFoundException) { return null; }
                catch (DirectoryNotFoundException) { return null; }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException) || unchecked(Environment.TickCount - until) >= 0) throw; }
        }
        public static string[] Lines(byte[] b)
        {
            var l = new List<string>(); if (b != null) using (var r = new StreamReader(new MemoryStream(b), Encoding.UTF8)) { string s; while ((s = r.ReadLine()) != null) l.Add(s); } return l.ToArray();
        }
        // 못 읽으면 표시해 두고 빈 것을 준다(다음 저장이 덮어쓰지 않는다)
        public static string[] LinesOrMark(string path, int wait)
        {
            try { var b = Read(path, Unread(path) ? 0 : wait); ClearUnread(path); return Lines(b); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; MarkUnread(path, e.Message); return new string[0]; }
        }

        // ── 적기 ──
        public static byte[] Bytes(IEnumerable<string> lines, bool bom) { var m = new MemoryStream(); using (var w = new StreamWriter(m, new UTF8Encoding(bom))) foreach (var l in lines) w.WriteLine(l); return m.ToArray(); }
        public static byte[] Bytes(string text) { return Bom.Concat(new UTF8Encoding(false).GetBytes(text)).ToArray(); }
        public static bool Write(string path, byte[] data)
        {
            if (data.Length == 0) data = Bom;      // 일부러 비운 것은 표시(BOM)만 있는 파일로. 0바이트는 '적다가 끊긴 것'으로 가린다
            lock (gate)
            {
                if (unread.Contains(path)) { Tell(path, "", true); return false; }
                waiting.Remove(path); string why = "";
                for (int i = 0; i < 8; i++)
                {
                    try { Once(path, data, i); return true; }
                    catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; why = e.Message; if ((Marshal.GetHRForException(e) & 0xffff) == 112) break; }
                    Thread.Sleep(60);
                }
                Log("저장을 못 함(원래 파일은 그대로, 뒤에서 다시 해 봄): " + Path.GetFileName(path) + " " + why);
                waiting[path] = data; if (!trying) { trying = true; new Thread(Again) { IsBackground = true, Name = "KanKan.save" }.Start(); }
                return false;
            }
        }
        static bool trying;
        static void Again()
        {
            var tries = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                Thread.Sleep(1000);
                lock (gate)
                {
                    foreach (var p in waiting.ToList())
                    {
                        int n; tries.TryGetValue(p.Key, out n); tries[p.Key] = ++n;
                        try { Once(p.Key, p.Value, n); waiting.Remove(p.Key); tries.Remove(p.Key); Log("다시 해서 저장함: " + Path.GetFileName(p.Key)); }
                        catch (Exception e) { if (n == 4) Tell(p.Key, e.Message, false); if (n >= 600) waiting.Remove(p.Key); }
                    }
                    if (waiting.Count == 0) { trying = false; return; }
                }
            }
        }
        public static void LastTry() { lock (gate) foreach (var p in waiting.ToList()) try { Once(p.Key, p.Value, 1); waiting.Remove(p.Key); } catch (Exception e) { Log("끝내 저장을 못 함: " + Path.GetFileName(p.Key) + " " + e.Message); } }

        static void Once(string path, byte[] data, int turn)
        {
            var old = Read(path, 0); if (old != null && old.SequenceEqual(data)) return;
            string tmp = path + (turn % 2 == 0 ? ".tmp" : ".tmp2");      // 백신 등이 앞 임시 파일을 잡고 있으면 다른 이름으로
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                int half = data.Length / 2; f.Write(data, 0, half); if (TestCut == "half") { f.Flush(); At("half"); }
                f.Write(data, half, data.Length - half); f.Flush(true);
            }
            At("tmp");
            if (old != null && Healthy(path, old)) Spare(path, old);
            At("bak");
            Swap(tmp, path);
            At("swap");
            foreach (string s in new[] { ".tmp", ".tmp2", ".new" }) try { if (File.Exists(path + s)) File.Delete(path + s); } catch { }      // 우리가 적다 남긴 임시 파일만
        }
        static void Spare(string path, byte[] old)
        {
            try
            {
                string bak = path + ".bak"; if (old.Length <= 3) { var was = Read(bak, 0); if (was != null && was.Length > 3) return; }      // 빈 것이 내용 있는 예비를 밀어내지 않게
                var when = File.GetLastWriteTimeUtc(path); File.WriteAllBytes(bak, old); File.SetLastWriteTimeUtc(bak, when);
            }
            catch (Exception e) { Log("예비(.bak) 남기기: " + Path.GetFileName(path) + " " + e.Message); }
        }
        // 원래 이름이 비는 순간 없이 자리만 바꾼다
        static void Swap(string tmp, string path)
        {
            if (MoveFileEx(tmp, path, 1 | 8)) return; int code = Marshal.GetLastWin32Error();
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, null, true); }
            catch (Exception e) { if (!File.Exists(path) && File.Exists(tmp)) { File.Move(tmp, path); return; } throw new IOException(e.Message + " (" + code + ")", e); }
        }

        // ── 되살리기 ──
        public static bool Healthy(string path, byte[] b)
        {
            if (b == null || b.Length == 0) return false;
            bool wide = b.Length > 1 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF);
            if (!wide && Array.IndexOf(b, (byte)0) >= 0) return false;
            return !Path.GetFileName(path).Equals("session.txt", StringComparison.OrdinalIgnoreCase) || Lines(b).Any(l => l.StartsWith("pane0="));
        }
        static string Raw(byte[] b) { int s = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0; return Encoding.GetEncoding(28591).GetString(b, s, b.Length - s); }
        // 줄 가운데에서 끊겼는지: 끝이 줄바꿈이 아니고, 마지막 토막이 온전한 사본에 있는 줄의 앞부분일 때만(손으로 고친 파일을 잘못 되돌리지 않게)
        static bool Chopped(byte[] b, byte[] whole)
        {
            string s = Raw(b), w = Raw(whole); if (s.Length == 0 || s.Length >= w.Length || s.EndsWith("\n")) return false;
            string last = s.Substring(s.LastIndexOf('\n') + 1).TrimEnd('\r');
            return last.Length > 0 && w.Split('\n').Select(l => l.TrimEnd('\r')).Any(l => l.Length > last.Length && l.StartsWith(last, StringComparison.Ordinal)) && !w.Split('\n').Any(l => l.TrimEnd('\r') == last);
        }
        sealed class Copy { public string Path; public byte[] Data; public DateTime When; }

        // old0 = 예전 판이 일부러 비운 0바이트 파일이 섞여 있을 수 있음(새 판을 처음 켤 때)
        public static List<string> Recover(string dir, bool old0, Func<string, bool> skip)
        {
            var back = new List<string>(); if (!Directory.Exists(dir)) return back;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in Directory.GetFiles(dir)) foreach (string s in Sides) if (f.EndsWith(s, StringComparison.OrdinalIgnoreCase)) { string b = f.Substring(0, f.Length - s.Length), x = Path.GetExtension(b).ToLowerInvariant(); if (x == ".txt" || x == ".tsv") names.Add(b); }
            foreach (string path in names) try { if (!skip(Path.GetFileName(path)) && One(path, old0)) back.Add(Path.GetFileName(path)); } catch (Exception e) { Log("되살리기: " + Path.GetFileName(path) + " " + e.Message); }
            return back;
        }
        static bool One(string path, bool old0)
        {
            byte[] now; try { now = Read(path, 1500); } catch (Exception) { return false; }      // 잠긴 것은 읽는 쪽에서 다룬다
            var sides = Sides.Where(s => File.Exists(path + s)).Select(s => { try { return new Copy { Path = path + s, Data = Read(path + s, 300), When = File.GetLastWriteTimeUtc(path + s) }; } catch (Exception) { return null; } }).Where(c => c != null && Healthy(path, c.Data)).ToList();
            if (now == null) { if (!File.Exists(path + ".tmp") && !File.Exists(path + ".tmp2")) return false; }      // 일부러 지운 것은 그대로. 적다가 끊긴 것(.tmp 가 남음)만
            else if (now.Length == 0) { if (old0 && !NeverEmpty.Contains(Path.GetFileName(path).ToLowerInvariant())) return false; }
            else if (Healthy(path, now))
            {
                // .new 는 새 판이 저장할 때마다 치우므로, 남아 있으면 옛 판이 목록을 옮겨 적다 끊긴 것
                bool cut = sides.Any(c => Chopped(now, c.Data)) || sides.Any(c => c.Path.EndsWith(".new") && !Raw(now).EndsWith("\n") && Raw(c.Data).StartsWith(Raw(now), StringComparison.Ordinal) && c.Data.Length > now.Length);
                if (!cut) return false;
            }
            // 임시 파일은 끝까지 적힌 것만. 고정 창 목록(.new)은 끝에 줄바꿈이 없는 형식이라 칸 수로 본다
            var good = sides.Where(c => c.Path.EndsWith(".bak") || c.Path.EndsWith(".keep") || (c.Path.EndsWith(".new") ? Raw(c.Data).Split('\n').Last().Split('\t').Length >= 8 : Raw(c.Data).EndsWith("\n") && !sides.Any(o => o != c && Chopped(c.Data, o.Data))))
                .Where(c => c.Data.Length > 3).OrderByDescending(c => c.When).FirstOrDefault();
            if (good == null) return false;
            if (now != null && now.Length > 0) File.Copy(path, path + ".깨짐_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
            string side = path + ".되살림"; using (var f = new FileStream(side, FileMode.Create, FileAccess.Write)) { f.Write(good.Data, 0, good.Data.Length); f.Flush(true); }
            Swap(side, path); Log("되살림: " + Path.GetFileName(path) + " (" + (now == null ? "없어짐" : now.Length == 0 ? "비어 있음" : "깨짐") + ") ← " + Path.GetExtension(good.Path) + " " + good.When.ToLocalTime().ToString("MM-dd HH:mm:ss"));
            return true;
        }
    }
}
