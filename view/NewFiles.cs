using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.23.0 새 파일·수정 알림의 속 부분(그리기는 TabAlert.cs). 켜고 끄기: kankanview.txt 의 newfiles
    // 보이는 칸의 모든 탭(아직 안 연 탭 포함) 폴더를 뒤쪽에서 살펴 '추가'와 '수정'을 폴더별로 센다. 탭을 열면 0.
    //  · 알림을 받으면 그 폴더 목록을 다시 읽어 지난 목록과 견준다. 알림은 '다시 볼 때'만 알려 줄 뿐이라, 임시 파일로 바꿔치기해 저장해도 '수정'이 된다.
    //  · 알림은 본체가 연 탭에 이미 붙여 둔 감시를 같이 쓴다. 안 연 탭에 감시를 새로 붙이지 않는 까닭: 감시가 붙은 폴더는 위 폴더 이름을 남이 못 바꾼다.
    //  · 폴더 바로 안의 파일만 센다(하위 폴더와 그 안의 변화는 안 봄). 새 파일은 크기가 2초쯤 그대로일 때 세고, 계속 커지면 30초까지만 기다린다(스캔).
    //  · 끌 때와 가끔 목록을 %LOCALAPPDATA%\KanKanPlus\새파일기록.txt 에 적어 두고, 다음에 켜면 견준다(newfiles_off).
    //  · 일은 서버·드라이브마다 따로인 뒤쪽 쓰레드에서만 → 공유폴더 하나가 끊겨도 화면과 다른 폴더는 멈추지 않는다.
    static class NewFiles
    {
        public sealed class Item { public string Name; public bool Added; public DateTime At; }
        struct Stamp { public long T, S; public FileAttributes A; public bool Same(Stamp o) { return T == o.T && S == o.S; } }
        sealed class Wait { public Stamp Now; public DateTime First; public bool Mine; }
        sealed class Lost { public Stamp Was; public DateTime At; public bool Added; }
        sealed class Folder
        {
            public string Path; public bool Live, Offline, Dead, Cold; public DateTime Born = DateTime.UtcNow, EmptyAt, Left = DateTime.MaxValue; public List<string> Snap; public DateTime Next, Done; public double Cost; public int Scans;
            public Dictionary<string, Stamp> Base;                                                                          // 지난 목록. 폴더 하나는 한 쓰레드만 만짐
            public readonly Dictionary<string, Wait> Waits = New<Wait>(); public readonly Dictionary<string, Lost> Gone = New<Lost>();
            public readonly Dictionary<string, Item> Items = New<Item>();                                                   // lock (Items)
            public List<Item> Seen = new List<Item>(); public DateTime SeenAt;                                              // 탭을 열 때 보여 준 것(줄 표시용)
        }
        sealed class Place { public string Key; public bool? Slow; public bool Ntfs; public readonly List<Folder> Folders = new List<Folder>(); public readonly AutoResetEvent Wake = new AutoResetEvent(false); public bool Ended; }

        static Dictionary<string, T> New<T>() { return new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase); }
        static readonly object gate = new object();                                                                          // all, places, Place.Folders, Folder.Next
        static readonly Dictionary<string, Folder> all = New<Folder>(); static readonly Dictionary<string, Place> places = New<Place>();
        static readonly ConditionalWeakTable<object, object> heard = new ConditionalWeakTable<object, object>();
        static readonly Dictionary<string, DateTime> unzipped = New<DateTime>();
        static System.Windows.Forms.Timer timer;
        public static event Action<string, List<Item>, bool> Opened;                                                        // 폴더, 넘어온 것, 이미 보고 있던 폴더인지
        public static event Action Changed;                                                                                  // 화면 쓰레드에서 부름
        public static bool? TestFront; public static string TestSlow, TestBroken; public static int TestSlowMs;

        public static bool On { get { return Prefs.On("newfiles"); } }

        public static void Install()
        {
            timer = new System.Windows.Forms.Timer { Interval = 3000 };                                                     // 켜는 동안은 비켜 줌
            timer.Tick += (s, e) => { timer.Interval = 1000; try { Sync(); } catch (Exception ex) { View.Log("새 파일: " + ex); } };
            ThreadPool.QueueUserWorkItem(_ => { try { Load(); } catch (Exception ex) { View.Log("새 파일 기록 읽기: " + ex.Message); } loaded = true; });
            timer.Start(); View.Main.FormClosed += (s, e) => { try { Last(); } catch (Exception ex) { View.Log("새 파일 기록: " + ex.Message); } };
        }
        public static bool Cold(string path) { Folder f; lock (gate) return path != null && all.TryGetValue(path, out f) && f.Cold && DateTime.UtcNow - f.Born < TimeSpan.FromSeconds(90); }

        // ── 꺼 둔 동안 바뀐 것: 이 PC에만 적어 둠 ──
        static bool OffOn { get { return Prefs.On("newfiles_off"); } }
        static string Book { get { return Path.Combine(Import.Home, "새파일기록.txt"); } }
        static volatile bool loaded, dirty; static DateTime savedAt = DateTime.UtcNow; static List<string> viewed = new List<string>(); static readonly object saving = new object();
        sealed class Page { public Dictionary<string, Stamp> Base = New<Stamp>(); public List<Item> Items = new List<Item>(); }
        static readonly Dictionary<string, Page> book = New<Page>();
        static void Load()
        {
            if (!On || !OffOn || !File.Exists(Book)) return; Page p = null;
            foreach (string l in File.ReadAllLines(Book, System.Text.Encoding.UTF8))
            {
                var v = l.Split((char)9); if (v[0] == "F" && v.Length > 1) { book[v[1]] = p = new Page(); continue; }
                long t, s; if (p == null || v.Length < 5 || !long.TryParse(v[2], out t) || !long.TryParse(v[3], out s)) continue;
                p.Base[v[1]] = new Stamp { T = t, S = s }; if (v[4] != "") p.Items.Add(new Item { Name = v[1], Added = v[4] == "+", At = DateTime.Now });
            }
        }
        static string Row(string name, Stamp s, bool? added) { return "\t" + name + "\t" + s.T + "\t" + s.S + "\t" + (added == null ? "" : added.Value ? "+" : "~"); }
        static void Remember(Folder f) { lock (f.Items) f.Snap = f.Base.Select(b => { Item i; return Row(b.Key, b.Value, f.Items.TryGetValue(b.Key, out i) ? i.Added : (bool?)null); }).ToList(); dirty = true; }
        static void Save()
        {
            if (!On || !OffOn) return; List<Folder> now; lock (gate) now = all.Values.ToList(); var o = new List<string> { "칸칸 새 파일 기록 (지워도 됩니다)" };
            foreach (var f in now) { List<string> s; lock (f.Items) s = f.Snap; if (s != null) { o.Add("F\t" + f.Path); o.AddRange(s); } }
            lock (saving) { dirty = false; savedAt = DateTime.UtcNow; Directory.CreateDirectory(Import.Home); File.WriteAllLines(Book + ".new", o.ToArray(), System.Text.Encoding.UTF8); if (File.Exists(Book)) File.Replace(Book + ".new", Book, null); else File.Move(Book + ".new", Book); }
        }
        // 끌 때: 방금 내가 한 일이 다음에 "새 파일"로 뜨지 않게 한 번 더 보고 적음. 끊긴 폴더 때문에 꺼지는 것이 늦어지지 않게 0.6초까지만
        static void Last()
        {
            timer.Stop(); if (!On || !OffOn || !loaded) return; List<Folder> now; lock (gate) now = all.Values.Where(f => !f.Offline).ToList(); var seen = viewed;
            var threads = now.GroupBy(f => KeyOf(f.Path)).Select(g => { var t = new Thread(() => { foreach (var f in g) try { Final(f, seen.Contains(f.Path)); } catch { } }) { IsBackground = true }; t.Start(); return t; }).ToList();
            var until = DateTime.UtcNow.AddMilliseconds(600); foreach (var t in threads) t.Join((int)Math.Max(0, (until - DateTime.UtcNow).TotalMilliseconds)); Save();
        }
        static void Final(Folder f, bool looking)
        {
            lock (f)
            {
                if (f.Base == null) return; bool any = false;
                foreach (var x in List(f.Path)) { Stamp was; if (f.Base.TryGetValue(x.Key, out was) && was.Same(x.Value) || !looking && !Mine(Path.Combine(f.Path, x.Key), x.Value, DateTime.UtcNow)) continue; f.Base[x.Key] = x.Value; any = true; }
                if (any) Remember(f);
            }
        }
        static string KeyOf(string path) { return path.StartsWith(@"\\") ? @"\\" + path.Substring(2).Split((char)92)[0] : path.Substring(0, 2); }

        // 폴더의 지금 개수
        public static void Count(string path, out int added, out int modified)
        {
            added = modified = 0; Folder f; lock (gate) if (path == null || !all.TryGetValue(path, out f)) return;
            lock (f.Items) { added = f.Items.Values.Count(i => i.Added); modified = f.Items.Count - added; }
        }
        // 탭을 열 때 넘어온 것(추가·수정 줄 표시용)
        public static List<Item> SeenNow(string path, TimeSpan within) { Folder f; lock (gate) if (!all.TryGetValue(path, out f)) return new List<Item>(); lock (f.Items) return DateTime.UtcNow - f.SeenAt < within ? f.Seen.ToList() : new List<Item>(); }

        // ── 화면 쓰레드: 어떤 폴더를 볼지 정하고, 열린 탭은 0으로 ──
        static void Sync()
        {
            if (!loaded) return; var want = New<bool>(); var seen = new List<string>(); bool told = false;
            if (dirty && DateTime.UtcNow - savedAt > TimeSpan.FromMinutes(1)) { savedAt = DateTime.UtcNow; ThreadPool.QueueUserWorkItem(_ => { try { Save(); } catch (Exception ex) { View.Log("새 파일 기록: " + ex.Message); } }); }
            if (On)
            {
                var slow = View.KK.GetType("KanKan.SlowPath"); int n = (int)View.Get(View.Main, "PaneCount"), k = 0; bool front = Front();
                foreach (object pane in (Array)View.Get(View.Main, "panes"))
                {
                    if (pane == null || k++ >= n) continue;
                    var tabs = (TabControl)View.Get(pane, "Tabs");
                    foreach (var host in NavSkip.Hosts(pane))
                    {
                        string path = View.Get(host, "ParsingName") as string; if (string.IsNullOrEmpty(path) || !(bool)View.Call(slow, "IsDriveOrUnc", path)) continue;
                        bool live = Listen(host, path), had; want.TryGetValue(path, out had); want[path] = had || live;
                        if (front && tabs.SelectedTab == host.Parent) seen.Add(path);
                    }
                }
                foreach (Form z in Application.OpenForms.Cast<Form>().ToList()) if (z.GetType().Name == "ZipBrowser") { var done = View.Get(z, "Extracted") as string[]; if (done != null) lock (unzipped) foreach (string p in done) if (!unzipped.ContainsKey(p)) unzipped[p] = DateTime.UtcNow; }
            }
            lock (gate)
            {
                foreach (var f in all.Values.ToList()) if (want.ContainsKey(f.Path)) f.Left = DateTime.MaxValue; else if (f.Left == DateTime.MaxValue && On) f.Left = DateTime.UtcNow; else if (!On || DateTime.UtcNow - f.Left > TimeSpan.FromSeconds(20)) { f.Dead = true; all.Remove(f.Path); }      // 탭을 막 열어 목록을 읽는 동안 길 이름이 잠깐 비므로 바로 버리지 않음
                foreach (var w in want)
                {
                    Folder f; if (all.TryGetValue(w.Key, out f)) { f.Live = w.Value; continue; }
                    f = new Folder { Path = w.Key, Live = w.Value, Next = DateTime.UtcNow }; all[f.Path] = f;
                    Page g; if (OffOn && book.TryGetValue(f.Path, out g)) { f.Base = g.Base; foreach (var i in g.Items) f.Items[i.Name] = i; f.Cold = true; told |= g.Items.Count > 0; book.Remove(f.Path); Remember(f); }
                    string key = f.Path.StartsWith(@"\\") ? @"\\" + f.Path.Substring(2).Split('\\')[0] : f.Path.Substring(0, 2);
                    Place p; if (!places.TryGetValue(key, out p) || p.Ended) { places[key] = p = new Place { Key = key }; var q = p; new Thread(() => Work(q), 256 * 1024) { IsBackground = true, Name = "KanKanView.newfiles", Priority = ThreadPriority.BelowNormal }.Start(); }
                    p.Folders.Add(f); p.Wake.Set();
                }
            }
            bool any = told; foreach (string p in seen) any |= Open(p, viewed.Contains(p)); viewed = seen;
            if (any) Tell();
        }

        static bool Open(string path, bool watching)
        {
            List<Item> got; Folder f; lock (gate) if (!all.TryGetValue(path, out f)) return false;
            lock (f.Items) { if (f.Items.Count == 0) return false; f.Seen = f.Items.Values.ToList(); f.SeenAt = DateTime.UtcNow; f.Items.Clear(); got = f.Seen; if (f.Snap != null) { f.Snap = f.Snap.Select(x => x.TrimEnd((char)43, (char)126)).ToList(); dirty = true; } }
            var o = Opened; if (o != null) View.Try("줄 표시", () => o(path, got, watching)); return true;
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        static readonly int me = Process.GetCurrentProcess().Id;
        // 칸칸이 뒤에 있거나 작아져 있으면 고른 탭도 '아직 안 본 것'
        static bool Front() { if (TestFront != null) return TestFront.Value; int pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid == me && View.Main.WindowState != FormWindowState.Minimized; }

        // 본체가 붙여 둔 감시에 귀만 댄다
        static bool Listen(object host, string path)
        {
            var rows = View.Get(host, "fileRows"); if (rows == null) return false;
            var w = View.Get(rows, "watcher") as FileSystemWatcher; if (w == null) return false;
            object x;
            try
            {
                if (!string.Equals(w.Path.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
                if (heard.TryGetValue(w, out x)) return w.EnableRaisingEvents;
                FileSystemEventHandler h = (s, e) => Kick(path); w.Created += h; w.Changed += h; w.Deleted += h; w.Renamed += (s, e) => Kick(path); w.Error += (s, e) => Kick(path);
                heard.Add(w, w); return w.EnableRaisingEvents;
            }
            catch (ObjectDisposedException) { return false; }
        }
        static void Kick(string path)
        {
            lock (gate)
            {
                Folder f; if (!all.TryGetValue(path, out f)) return; var now = DateTime.UtcNow;
                var at = now.AddMilliseconds(700); var rest = f.Done.AddMilliseconds(f.Cost * 20); if (rest > at) at = rest;    // 큰 폴더를 쉴 새 없이 다시 읽지 않게
                if (at < f.Next) { f.Next = at; Place p; if (places.TryGetValue(path.StartsWith(@"\\") ? @"\\" + path.Substring(2).Split('\\')[0] : path.Substring(0, 2), out p)) p.Wake.Set(); }
            }
        }
        static void Tell() { try { View.Main.BeginInvoke(new Action(() => { if (Front()) foreach (string p in viewed) Open(p, true); var c = Changed; if (c != null) View.Try("새 파일 알림", c); })); } catch { } }

        // ── 뒤쪽 쓰레드: 서버·드라이브마다 하나 ──
        static void Work(Place p)
        {
            var idle = DateTime.UtcNow;
            for (; ; )
            {
                Folder f; int wait = 30000;
                lock (gate)
                {
                    p.Folders.RemoveAll(x => x.Dead); f = p.Folders.OrderBy(x => x.Next).FirstOrDefault(); var now = DateTime.UtcNow;
                    if (f == null) { if (now - idle > TimeSpan.FromSeconds(20)) { p.Ended = true; return; } wait = 5000; }
                    else { idle = now; wait = (int)Math.Max(0, Math.Min(30000, (f.Next - now).TotalMilliseconds)); }
                }
                if (f == null || wait > 0) { p.Wake.WaitOne(Math.Max(20, wait)); continue; }
                var sw = Stopwatch.StartNew(); bool told = false;
                try { if (p.Slow == null) Kind(p); lock (f) told = Scan(f, p); f.Offline = false; }
                catch (Exception e) { if (!f.Offline) View.Log("새 파일: 지금 못 읽음(" + e.GetType().Name + ") " + p.Key); f.Offline = true; }   // 지난 목록은 그대로 두고 나중에 이어서
                f.Cost = sw.Elapsed.TotalMilliseconds; f.Scans++;
                lock (gate)
                {
                    f.Done = DateTime.UtcNow; double every = f.Offline ? 30000 : f.Waits.Count > 0 ? 2000 : p.Slow != false || f.Live ? 30000 : 10000;
                    f.Next = f.Done.AddMilliseconds(Math.Max(every, f.Cost * 50));
                }
                if (told) Tell();
            }
        }
        static void Kind(Place p)
        {
            if (p.Key.StartsWith(@"\\")) { p.Slow = true; p.Ntfs = true; return; }
            var d = new DriveInfo(p.Key); bool ntfs = d.IsReady && d.DriveFormat == "NTFS"; p.Ntfs = ntfs || d.DriveType == DriveType.Network; p.Slow = d.DriveType != DriveType.Fixed || !ntfs;
        }

        static readonly Regex skip = new Regex(@"^(~\$.*|~WR[A-Z]\d+.*|\.~lock\..*#|[0-9A-F]{8}|thumbs\.db|desktop\.ini|\.ds_store|.*\.(tmp|temp|crdownload|part|partial|opdownload|download|laccdb|ldb|dwl2?|lck|lock|asd|asv|kankan-copy))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static bool Skip(string name) { return skip.IsMatch(name); }

        static Dictionary<string, Stamp> List(string path)
        {
            if (TestSlow != null && path.StartsWith(TestSlow, StringComparison.OrdinalIgnoreCase)) Thread.Sleep(TestSlowMs);
            if (TestBroken != null && path.StartsWith(TestBroken, StringComparison.OrdinalIgnoreCase)) throw new IOException("시험: 끊김");
            var r = New<Stamp>();
            foreach (var x in new DirectoryInfo(path).EnumerateFiles())
            {
                if ((x.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || Skip(x.Name)) continue;
                r[x.Name] = new Stamp { T = x.LastWriteTimeUtc.Ticks, S = x.Length, A = x.Attributes };
            }
            foreach (string b in r.Keys.Where(k => k.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)).ToList())        // 저장할 때 옆에 생기는 백업
                if (r.Keys.Any(k => k.Length > 4 && !k.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) && (Path.GetFileNameWithoutExtension(k).Equals(Path.GetFileNameWithoutExtension(b), StringComparison.OrdinalIgnoreCase) || b.Equals(k + ".bak", StringComparison.OrdinalIgnoreCase)))) r.Remove(b);
            return r;
        }

        static bool Scan(Folder f, Place p)
        {
            var list = List(f.Path); var now = DateTime.UtcNow; bool told = false;
            if (f.Base == null) { f.Base = list; Remember(f); return false; }                                                // 처음 본 모습이 기준
            if (list.Count == 0 && f.Base.Count > 1 && p.Slow != false) { if (f.EmptyAt == DateTime.MinValue) f.EmptyAt = now; if (now - f.EmptyAt < TimeSpan.FromMinutes(5)) throw new IOException("갑자기 빔"); } else f.EmptyAt = DateTime.MinValue;      // 공유가 반쯤 끊겨 빈 폴더로 보일 때
            bool moved = false;
            foreach (string name in f.Base.Keys.Where(k => !list.ContainsKey(k)).ToList())
            {
                bool added = false; lock (f.Items) { Item i; if (f.Items.TryGetValue(name, out i)) { added = i.Added; f.Items.Remove(name); told = true; } }
                f.Gone[name] = new Lost { Was = f.Base[name], At = now, Added = added }; f.Base.Remove(name); moved = true;
            }
            foreach (string name in f.Gone.Where(g => now - g.Value.At > TimeSpan.FromMinutes(1)).Select(g => g.Key).ToList()) f.Gone.Remove(name);
            foreach (string name in f.Waits.Keys.Where(k => !list.ContainsKey(k)).ToList()) f.Waits.Remove(name);
            foreach (var x in list)
            {
                Stamp was; bool there = f.Base.TryGetValue(x.Key, out was); if (there && was.Same(x.Value)) { f.Waits.Remove(x.Key); continue; }
                string full = Path.Combine(f.Path, x.Key); Wait w;
                if (!f.Waits.TryGetValue(x.Key, out w)) { f.Waits[x.Key] = new Wait { Now = x.Value, First = now, Mine = Mine(full, x.Value, now) }; continue; }   // 저장·복사가 끝났는지 한 번 더 본 뒤에 셈
                var age = now - w.First; w.Mine |= Mine(full, x.Value, w.First);
                if (!w.Now.Same(x.Value) && age < TimeSpan.FromSeconds(there ? 10 : 30)) { w.Now = x.Value; continue; }
                if (!there && x.Value.S == 0 && age < TimeSpan.FromSeconds(12)) continue;                                      // 스캔기가 빈 파일부터 만들어 둔 때
                if (!there && p.Ntfs && age < TimeSpan.FromMinutes(1) && Busy(full, x.Value)) continue;       // 아직 복사해 넣는 중
                f.Waits.Remove(x.Key); f.Base[x.Key] = x.Value; moved = true;
                Lost l; bool back = f.Gone.TryGetValue(x.Key, out l); if (back) { f.Gone.Remove(x.Key); if (l.Was.Same(x.Value) && !l.Added) continue; }
                else { string old = f.Gone.Where(g => g.Value.Was.T == x.Value.T && g.Value.Was.S == x.Value.S).Select(g => g.Key).FirstOrDefault(); if (old != null) { l = f.Gone[old]; f.Gone.Remove(old); back = true; } }   // 이름만 바뀜
                if (w.Mine) continue;
                lock (f.Items)
                {
                    Item i; bool added = back ? l.Added : !there; if (f.Items.TryGetValue(x.Key, out i)) added = i.Added;
                    else if (RowMarks.Label(f.Path, x.Key) == true) { var s = f.Seen.FirstOrDefault(y => y.Name.Equals(x.Key, StringComparison.OrdinalIgnoreCase)); if (s != null && DateTime.Now - s.At < TimeSpan.FromMinutes(3)) { s.At = DateTime.Now; continue; } added = true; }      // 스캔기가 이어서 쓰는 중: "새 파일" 표시 그대로
                    f.Items[x.Key] = new Item { Name = x.Key, Added = added, At = DateTime.Now }; }
                told = true;
            }
            if (moved || told) Remember(f); return told;
        }

        static bool Busy(string path, Stamp s)
        {
            if (((int)s.A & (0x1000 | 0x40000 | 0x400000)) != 0) return false;                                               // 클라우드에만 있는 파일은 건드리지 않음
            try { using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return false; }
            catch (IOException e) { return (Marshal.GetHRForException(e) & 0xFFFF) == 32; } catch { return false; }
        }

        // 칸칸으로 한 일인지. 본체가 남긴 기록만 읽는다.
        static bool Mine(string path, Stamp s, DateTime first)
        {
            try
            {
                var ops = View.KK.GetType("KanKan.FileOps"); var own = (Dictionary<string, DateTime>)View.Get(ops, "ownWrites"); DateTime until; bool hit; lock (own) hit = own.TryGetValue(path, out until);
                if (hit) { var mark = until.AddSeconds(-3); if (first - mark < TimeSpan.FromMinutes(10) && ((s.T <= mark.AddSeconds(2).Ticks) || first - mark < TimeSpan.FromSeconds(15))) return true; }
                var arrived = View.Get(ops, "ArrivedPaths") as HashSet<string>;                                              // '- 복사본'처럼 이름이 달라진 결과
                if (arrived != null && arrived.Contains(path)) { var at = (DateTime)View.Get(ops, "ArrivedAt"); if (at.Kind != DateTimeKind.Utc) at = at.ToUniversalTime(); if (Math.Abs((first - at).TotalSeconds) < 30) return true; }
                lock (unzipped) { DateTime at; if (unzipped.TryGetValue(path, out at) && Math.Abs((first - at).TotalSeconds) < 60) return true; }
                foreach (string type in new[] { "RenameBatch", "PhotoDate" })                                                // 한꺼번에 바꾸기·사진 날짜 정리는 되돌리기 기록에서
                {
                    string dir = View.Get(View.KK.GetType("KanKan." + type), "LogDir") as string; if (dir == null || !Directory.Exists(dir)) continue;
                    foreach (var log in new DirectoryInfo(dir).GetFiles().Where(l => Math.Abs((first - l.LastWriteTimeUtc).TotalSeconds) < 60))
                        using (var r = new StreamReader(new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) if (r.ReadToEnd().IndexOf(path, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            catch (Exception e) { View.Log("새 파일(내 작업): " + e.Message); }
            return false;
        }

        public static string TestState()
        {
            lock (gate) return string.Join("\r\n", all.Values.OrderBy(f => f.Path).Select(f => { lock (f.Items) return "   " + Path.GetFileName(f.Path.TrimEnd('\\')) + (f.Live ? " [알림]" : " [목록]") + (f.Offline ? " 끊김" : "") + (f.Base == null ? " 아직" : "") + " 추가" + f.Items.Values.Count(i => i.Added) + " 수정" + f.Items.Values.Count(i => !i.Added) + " {" + string.Join(", ", f.Items.Values.Select(i => (i.Added ? "+" : "~") + i.Name).ToArray()) + "} 본것{" + string.Join(", ", f.Seen.Select(i => (i.Added ? "+" : "~") + i.Name).ToArray()) + "} 읽음" + f.Scans + "번 " + f.Cost.ToString("0.0") + "ms"; }).ToArray()) + "\r\n   쓰레드 " + places.Values.Count(p => !p.Ended);
        }
    }
}