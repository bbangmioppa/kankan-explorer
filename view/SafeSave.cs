using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.2 본체의 저장·읽기 함수를 SafeFile 로 바꿔 끼운다(본체 exe 파일은 그대로, 켜져 있는 동안만).
    static class SafeSave
    {
        public static bool Ready;
        static readonly string[] Body = { "session.txt", "appearance.txt", "columns.txt", "folder-views.txt", "favorites.txt", "recent.txt", "visits.txt", "file-notes.txt", "extchip.txt", "news-state.txt", "search-places.txt" };
        static readonly List<FileStream> held = new List<FileStream>();
        static string At(string name) { return Path.Combine(View.DataDir, name); }

        // 켜질 때 맨 먼저
        public static void Recover()
        {
            SafeFile.Log = View.Log; SafeFile.Tell = Tell; AppDomain.CurrentDomain.ProcessExit += (s, e) => SafeFile.LastTry();
            bool keep = Startup.ReadPref("autokeep") != "0"; SafeFile.Recover(View.DataDir, Startup.ReadPref("safefile") != "1", n => n.Equals("session.txt", StringComparison.OrdinalIgnoreCase) && !keep);
        }
        // KanKan.exe 가 올라온 바로 뒤(본체가 설정을 읽기 전)
        public static void Hook(Assembly a)
        {
            foreach (string n in new[] { "favorites.txt", "recent.txt", "visits.txt", "file-notes.txt", "folder-views.txt", "rename_presets.tsv" }) try { var f = new FileInfo(At(n)); if (f.Exists && f.Length == 0) SafeFile.Write(f.FullName, new byte[0]); } catch { }
            if (Startup.ReadPref("safefile") != "1") Prefs.Put("safefile", "1");
            var store = a.GetType("KanKan.Store"); Swap(store, "SafeWrite", "Write"); Swap(store, "ReadPairs", "ReadPairs"); Swap(store, "ReadKV", "ReadKV"); Ready = true;
            // 본체가 다 읽을 때까지 다른 프로그램이 혼자 잡지 못하게 같이 열어 둔다. 이미 잡혀 있으면 잠깐 기다린다
            int until = Environment.TickCount + 3000;
            foreach (string n in Body)
                for (string p = At(n); File.Exists(p); System.Threading.Thread.Sleep(40))
                    try { var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); lock (held) held.Add(f); break; }
                    catch (Exception e) { if (unchecked(Environment.TickCount - until) >= 0) { SafeFile.MarkUnread(p, e.Message); break; } }
            // 본체는 폴더별 보기 파일이 잠겨 있으면 아예 켜지지 않는다. 그때만 읽기를 건너뛴다(저장은 위에서 막아 둠)
            if (SafeFile.Unread(At("folder-views.txt"))) Swap(a.GetType("KanKan.FolderViewMemory"), "Read", "Skip");
        }
        // 창이 뜬 뒤: 나중에 읽는 것(메모·찾기 폴더)도 잡고 있는 동안 읽혀 두고 손을 뗀다
        public static void Shown()
        {
            try
            {
                if (View.KK == null) return;
                View.Try("메모 읽기", () => View.Get(View.KK.GetType("KanKan.FileNotes"), "Count"));
                View.Try("찾기 폴더 읽기", () => { var t = View.KK.GetType("KanKan.SearchPlaces"); if (t != null && !(bool)View.Get(t, "loaded")) View.Call(t, "Load"); });
                View.Try("이름 바꾸기 규칙", () => Swap(View.KK.GetType("KanKan.RenamePresetStore"), "LoadAll", "Presets"));
                View.Try("글꼴 별표", () => Swap(View.KK.GetType("KanKan.FontSettings"), "Load", "FontStars"));
            }
            finally { lock (held) { foreach (var f in held) f.Dispose(); held.Clear(); } }
        }
        static void Swap(Type t, string theirs, string ours) { Swap(t, theirs, typeof(SafeSave), ours); }
        internal static void Swap(Type t, string theirs, Type from, string ours)
        {
            var a = t.GetMethods(View.All | BindingFlags.DeclaredOnly).Single(m => m.Name == theirs); var b = from.GetMethod(ours, View.All);
            if (!a.IsStatic || !a.GetParameters().Select(p => p.ParameterType).Zip(b.GetParameters().Select(p => p.ParameterType), (x, y) => x == y || y == typeof(object) && !x.IsValueType).All(v => v) || a.GetParameters().Length != b.GetParameters().Length || a.ReturnType != b.ReturnType && b.ReturnType != typeof(object)) throw new Exception("바꿔 끼울 함수가 달라요: " + theirs);
            SafeUnzip.Detour.Put(a, b);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Write(string path, List<string> lines) { try { SafeFile.Write(path, SafeFile.Bytes(lines, false)); } catch (SafeFile.Cut) { throw; } catch (Exception e) { View.Log("저장: " + e); } }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Skip(string path, object folders) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<string[]> ReadPairs(string file) { Directory.CreateDirectory(View.DataDir); return SafeFile.LinesOrMark(At(file), 1500).Select(l => l.Split('\t')).Where(p => p.Length >= 2 && p[1].Trim() != "").ToList(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Dictionary<string, string> ReadKV(string path)
        {
            var d = new Dictionary<string, string>(); foreach (string l in SafeFile.LinesOrMark(path, 1500)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } return d;
        }
        // 본체 RenamePresetStore.LoadAll 과 같음. 못 읽으면 빈 목록 대신 '덮어쓰지 않음'으로 표시
        [MethodImpl(MethodImplOptions.NoInlining)]
        static object Presets()
        {
            var t = View.KK.GetType("KanKan.RenamePresetStore"); var opt = View.KK.GetType("KanKan.RenameOptions"); var pair = typeof(KeyValuePair<,>).MakeGenericType(typeof(string), opt);
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(pair)); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var parse = t.GetMethod("TryParse", View.All);
            foreach (string l in SafeFile.LinesOrMark(At("rename_presets.tsv"), 1500)) { var a = new object[] { l, null, null }; if ((bool)parse.Invoke(null, a) && seen.Add((string)a[1])) list.Add(Activator.CreateInstance(pair, a[1], a[2])); }
            return list;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static object FontStars()
        {
            var t = View.KK.GetType("KanKan.FontSettings"); var s = Activator.CreateInstance(t, true); var stars = (HashSet<string>)View.Get(s, "Stars");
            foreach (string l in SafeFile.LinesOrMark(At((string)View.Get(t, "FileName")), 1500))
            {
                int i = l.IndexOf('='), n; if (i < 1) continue; string k = l.Substring(0, i), v = l.Substring(i + 1);
                if (k == "star" && v.Length > 0) stars.Add(v); else if (k == "text") View.Set(s, "Sample", v); else if (k == "size" && int.TryParse(v, out n)) View.Set(s, "Size", Math.Max(12, Math.Min(200, n)));
            }
            return s;
        }

        // ── 알림: 되돌리기 띠 자리에 한 줄(파일마다 한 번) ──
        static readonly HashSet<string> told = new HashSet<string>(StringComparer.OrdinalIgnoreCase); static readonly List<string[]> later = new List<string[]>(); static bool open;
        static readonly Dictionary<string, string> Names = new Dictionary<string, string> { { "session.txt", "열린 탭" }, { "appearance.txt", "화면 모양" }, { "columns.txt", "목록 열" }, { "folder-views.txt", "폴더별 보기" }, { "favorites.txt", "즐겨찾기" }, { "recent.txt", "최근 폴더" }, { "visits.txt", "자주 가는 폴더" }, { "file-notes.txt", "메모·색 태그" }, { "rename_presets.tsv", "이름 바꾸기 규칙" }, { "kankanview.txt", "보기 설정" }, { "kankanview_windows.txt", "고정한 창" }, { "kankanplus.txt", "추가 기능 설정" } };
        static void Tell(string path, string why, bool unread)
        {
            lock (told) if (!told.Add(Path.GetFileName(path) + unread)) return;
            lock (later) if (!open) { later.Add(new[] { path, why, unread ? "1" : "" }); return; }
            Say(Text(new[] { path }, why, unread));
        }
        static string Text(string[] paths, string why, bool unread)
        {
            string n = string.Join("·", paths.Select(p => { string f = Path.GetFileName(p), k; return Names.TryGetValue(f, out k) ? k : f; }).ToArray());
            return unread ? n + " 기록을 다른 프로그램이 잡고 있어 못 읽었어요. 원래 파일은 그대로예요. 칸칸을 껐다 켜 주세요(그 전에 바꾼 것은 저장되지 않아요)." : n + " 저장을 못 했어요. 원래 파일은 그대로고, 계속 다시 해 볼게요. (" + why.Trim() + ")";
        }
        // KanKanPlus.dll 안의 SafeFile 도 같은 기록·알림을 쓰게
        public static void Share(Assembly plus) { var t = plus.GetType("KanKanView.SafeFile"); if (t == null) return; t.GetField("Log", View.All).SetValue(null, SafeFile.Log); t.GetField("Tell", View.All).SetValue(null, SafeFile.Tell); }
        public static void Open()
        {
            List<string[]> l; lock (later) { open = true; l = later.ToList(); later.Clear(); }
            var u = l.Where(x => x[2] == "1" && SafeFile.Unread(x[0])).Select(x => x[0]).ToArray();      // 그 사이 다시 읽힌 것은 뺀다
            if (u.Length > 0) Say(Text(u, "", true)); else if (l.Any(x => x[2] == "")) { var x = l.First(y => y[2] == ""); Say(Text(new[] { x[0] }, x[1], false)); }
        }
        static void Say(string t) { View.Log("알림: " + t); try { View.Main.BeginInvoke((Action)(() => View.Try("저장 알림", () => View.Call(View.Main, "ShowUndoSkipped", t, false)))); } catch (InvalidOperationException) { } }
    }
}
