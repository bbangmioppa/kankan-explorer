// v1.35.2: 켠 직후와 폴더를 열 때 화면이 멈칫하던 것 줄이기
//  ① LateIcon : 실행 파일·바로가기·그림을 바꾼 폴더는 목록을 채우며 화면 쓰레드가 하나씩 그림을 물었다(공유폴더·다른 디스크는 하나에 최대 0.12초, 처음 보는 바로가기는 5~30ms)
//               → 종류 그림으로 먼저 보여 주고, 진짜 그림은 뒤에서 읽어 오는 대로 바꿔 끼운다. 읽은 그림은 5분 동안 기억해 다시 열 때 바로 쓴다. 되돌리기 lateicon=0
//  ② LateIndex: 공유폴더 검색 목록(최대 25만 줄)을 창이 뜨는 바로 그때 읽어, 메모리 정리로 화면이 끊겼다
//               → 켠 뒤 손을 잠깐 쉴 때(늦어도 30초) 조금씩 읽는다. 검색 창을 열면 바로 읽는다. 되돌리기 lateindex=0
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    static class LateIcon
    {
        sealed class Box { public Control Host; public ImageList Icons; public Dictionary<string, int> Index; public ListView List; public string Folder { get { return folder.GetValue(Host) as string; } } }
        sealed class Want { public Box B; public string Path, Key, Folder; public long Stamp; public Icon Got; }
        sealed class Kept { public Icon Icon; public long Stamp; public int At; }
        static FieldInfo folder; static Func<object, bool> isDir, isOwn; static Func<object, string> typeKey;
        static readonly ConditionalWeakTable<object, Box> boxes = new ConditionalWeakTable<object, Box>();
        static readonly Dictionary<string, Kept> kept = new Dictionary<string, Kept>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Queue<Want>> lines = new Dictionary<string, Queue<Want>>(StringComparer.OrdinalIgnoreCase);      // 드라이브·서버마다 줄 하나 = 일꾼 하나
        static readonly Dictionary<string, int> tired = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        const int Keep = 300, Fresh = 300000, Most = 600;

        public static void Hook(Assembly a)
        {
            if (Startup.ReadPref("lateicon") == "0") return;
            var rows = a.GetType("KanKan.FileRows", true); var meta = rows.GetNestedType("EntryMeta", View.All); folder = Need(rows, "currentFolder"); Need(rows, "icons"); Need(rows, "iconIndex"); Need(rows, "list");
            isDir = Read<bool>(meta, "IsDir"); isOwn = Read<bool>(meta, "IsOwnIcon"); typeKey = Read<string>(meta, "IconTypeKey");
            var theirs = rows.GetMethod("IconKey", View.All); var p = theirs.GetParameters(); if (theirs.IsStatic || theirs.ReturnType != typeof(string) || p.Length != 2 || p[0].ParameterType != typeof(FileSystemInfo) || p[1].ParameterType != meta) throw new MissingMethodException("FileRows", "IconKey");
            SafeUnzip.Detour.Put(theirs, typeof(LateIcon).GetMethod("IconKey", View.All));
        }
        static FieldInfo Need(Type t, string n) { var f = t.GetField(n, View.All); if (f == null) throw new MissingFieldException(t.Name, n); return f; }
        static Func<object, T> Read<T>(Type t, string n) { var o = Expression.Parameter(typeof(object)); return Expression.Lambda<Func<object, T>>(Expression.Field(Expression.Convert(o, t), Need(t, n)), o).Compile(); }
        static Box Make(object host) { return new Box { Host = (Control)host, Icons = (ImageList)View.Get(host, "icons"), Index = (Dictionary<string, int>)View.Get(host, "iconIndex"), List = (ListView)View.Get(host, "list") }; }

        // 본체 FileRows.IconKey 자리(화면 쓰레드). 기다리는 일이 없다
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string IconKey(object host, FileSystemInfo entry, object meta)
        {
            var b = boxes.GetValue(host, Make); string key = typeKey(meta);
            if (isOwn(meta) && b.Icons.Images.Count < 4000)
            {
                string full = entry.FullName, own = "path:" + full.ToLowerInvariant(); if (b.Index.ContainsKey(own)) return own;
                long stamp = 0; try { stamp = entry.LastWriteTimeUtc.Ticks; } catch (Exception) { }
                var have = Remembered(full, stamp); if (have != null) { Add(b, own, have); return own; }
                using (var early = Pics.Have(full)) if (early != null) { Add(b, own, early); return own; }
                Ask(new Want { B = b, Path = full, Key = own, Folder = b.Folder, Stamp = stamp });
            }
            if (b.Index.ContainsKey(key)) return key;
            using (var icon = Pics.FileTypeIcon(entry.Extension, isDir(meta))) Add(b, key, icon ?? SystemIcons.Application); return key;
        }
        static void Add(Box b, string key, Icon icon) { var h = b.Icons.Handle; b.Icons.Images.Add(key, icon); b.Index[key] = b.Icons.Images.Count - 1; }
        static Icon Remembered(string path, long stamp) { Kept k; lock (kept) return kept.TryGetValue(path, out k) && k.Stamp == stamp && unchecked(Environment.TickCount - k.At) < Fresh ? k.Icon : null; }
        static void Remember(Want w)
        {
            lock (kept) { if (kept.Count >= Keep && !kept.ContainsKey(w.Path)) foreach (string old in kept.OrderBy(x => unchecked(x.Value.At - Environment.TickCount)).Take(Keep / 4).Select(x => x.Key).ToList()) kept.Remove(old); kept[w.Path] = new Kept { Icon = w.Got, Stamp = w.Stamp, At = Environment.TickCount }; }
        }

        static void Ask(Want w)
        {
            string root; try { root = Path.GetPathRoot(w.Path) ?? ""; } catch (Exception) { return; }
            lock (lines)
            {
                int until; if (tired.TryGetValue(root, out until)) { if (unchecked(until - Environment.TickCount) > 0) return; tired.Remove(root); }
                Queue<Want> q; if (lines.TryGetValue(root, out q)) { if (q.Count < Most) q.Enqueue(w); return; }
                lines[root] = q = new Queue<Want>(); q.Enqueue(w);
                var t = new Thread(() => Work(root, q)) { IsBackground = true, Name = "KanKanView.lateicon" }; t.SetApartmentState(ApartmentState.STA); t.Start();
            }
        }
        static void Work(string root, Queue<Want> q)
        {
            var done = new List<Want>(); var since = Stopwatch.StartNew();
            while (true)
            {
                Want w = null; lock (lines) { if (q.Count > 0) w = q.Dequeue(); else if (done.Count == 0) { lines.Remove(root); return; } }
                if (w != null)
                    try
                    {
                        if (!w.B.Host.IsDisposed && w.B.Folder == w.Folder)      // 그새 다른 폴더로 갔으면 묻지 않는다
                        {
                            w.Got = Remembered(w.Path, w.Stamp);
                            if (w.Got == null)
                            {
                                var one = Stopwatch.StartNew(); w.Got = Pics.Small(w.Path); if (w.Got != null) Remember(w);
                                if (one.ElapsedMilliseconds > 2000) lock (lines) { tired[root] = unchecked(Environment.TickCount + 30000); q.Clear(); }      // 아주 느린 곳은 30초 쉰다(종류 그림으로 보임)
                            }
                            if (w.Got != null) done.Add(w);
                        }
                    }
                    catch (Exception) { }
                if (done.Count == 0 || w != null && since.ElapsedMilliseconds < 80) continue;
                foreach (var g in done.GroupBy(x => x.B)) { var b = g.Key; var some = g.ToList(); try { b.Host.BeginInvoke((Action)(() => View.Try("그림 끼우기", () => Show(b, some)))); } catch (InvalidOperationException) { } }
                done = new List<Want>(); since.Restart();
            }
        }
        // 목록 부품이 이미 가진 줄 묶음을 바로 훑는다(Items 로 훑으면 줄마다 윈도우에 물어 줄이 많은 폴더에서 화면이 멈춘다)
        static readonly FieldInfo table = typeof(ListView).GetField("listItemsTable", View.All);
        static System.Collections.IEnumerable Rows(ListView l) { var t = l.IsHandleCreated && !l.VirtualMode && table != null ? table.GetValue(l) as System.Collections.Hashtable : null; return t != null && t.Count == l.Items.Count ? new System.Collections.ArrayList(t.Values) : (System.Collections.IEnumerable)l.Items; }
        static void Show(Box b, List<Want> some)
        {
            if (b.Host.IsDisposed || b.List.IsDisposed) return; var by = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); string now = b.Folder;
            foreach (var w in some) { if (w.Folder != now) continue; if (!b.Index.ContainsKey(w.Key)) Add(b, w.Key, w.Got); by[w.Path] = w.Key; }
            if (by.Count == 0) return; int left = by.Count; string key;
            foreach (ListViewItem i in Rows(b.List)) { var p = i.Tag as string; if (p == null || !by.TryGetValue(p, out key)) continue; if (i.ImageKey != key) i.ImageKey = key; if (--left == 0) break; }
        }
    }

    static class LateIndex
    {
        [StructLayout(LayoutKind.Sequential)] struct Last { public int size, time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Last l);
        static Type net, edge;
        public static void Hook(Assembly a)
        {
            if (Startup.ReadPref("lateindex") == "0") return; net = a.GetType("KanKanEdge.NetSearch", true); edge = a.GetType("KanKanEdge.Edge", true);
            foreach (string n in new[] { "entryCtor", "lastScan", "netVersion" }) if (net.GetField(n, View.All) == null) throw new MissingFieldException("NetSearch", n);
            SafeSave.Swap(net, "LoadCache", typeof(LateIndex), "LoadCache");
        }
        static bool Searching { get { try { return View.Main != null && View.Get(View.Main, "searchWindow") != null; } catch (Exception) { return false; } } }
        // 켠 뒤 5초가 지나고 1.5초 손을 쉬면, 또는 검색 창이 열리면, 늦어도 30초
        static void Rest()
        {
            var w = Stopwatch.StartNew();
            while (w.ElapsedMilliseconds < 30000)
            {
                if (Searching) return; Thread.Sleep(100); if (w.ElapsedMilliseconds < 5000) continue;
                var l = new Last { size = 8 }; if (GetLastInputInfo(ref l) && unchecked(Environment.TickCount - l.time) >= 1500) return;
            }
        }
        // KanKanEdge.NetSearch.LoadCache 와 같은 일(제 쓰레드). 읽는 때와 빠르기만 다르다
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void LoadCache()
        {
            try
            {
                if (!(bool)View.Call(net, "Init")) return; string path = (string)View.Get(net, "CachePath"); if (!File.Exists(path)) return;
                Rest(); var c = (ConstructorInfo)View.Get(net, "entryCtor"); var p = c.GetParameters().Select(x => Expression.Parameter(x.ParameterType)).ToArray();
                var make = Expression.Lambda<Func<string, long, DateTime, object>>(Expression.Convert(Expression.New(c, p), typeof(object)), p).Compile(); List<object> all;
                using (var r = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16), Encoding.UTF8))
                {
                    if (r.ReadInt32() != 1) return; int n = r.ReadInt32(); all = new List<object>(Math.Max(0, Math.Min(n, 1000000)));
                    for (int i = 0; i < n; i++) { string s = r.ReadString(); long size = r.ReadInt64(), t = r.ReadInt64(); all.Add(make(s, size, t == 0 ? DateTime.MinValue : DateTime.FromBinary(t))); if (i % 4000 == 3999 && !Searching) Thread.Sleep(15); }
                }
                if ((int)View.Get(net, "netVersion") > 0 && !(bool)View.Get(net, "scanning")) return;      // 그새 새로 훑었으면 그것이 더 새것
                View.Call(net, "Publish", all, true); net.GetField("lastScan", View.All).SetValue(null, File.GetLastWriteTime(path)); View.Call(edge, "Log", "공유폴더 목록 저장본 " + all.Count + "개 불러옴");
            }
            catch (Exception e) { View.Log("공유폴더 목록 읽기: " + e.Message); }
        }
    }
}
