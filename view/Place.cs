using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.0 폴더를 드나들어도 보던 자리 그대로. 끄기: place=0
    //  - 뒤로·앞으로·위로 가면 보던 줄과 고른 파일, 이름 거르기까지 그때 모습으로 돌아온다. 위로 가면 방금 나온 폴더가 골라져 있다.
    //  - 새 폴더로 들어가면 이름 거르기가 저절로 풀린다(앞 폴더에서 친 글자 때문에 파일이 없어 보이던 것).
    static class Place
    {
        sealed class Spot { public object View; public string Filter; }
        sealed class Trail { public string[] History = new string[0]; public int At = -1; public string Folder; public readonly Dictionary<string, Spot> Spots = new Dictionary<string, Spot>(StringComparer.OrdinalIgnoreCase); }
        static readonly ConditionalWeakTable<Control, Trail> trails = new ConditionalWeakTable<Control, Trail>();
        static string wantFolder, wantFile; static DateTime wantAt;

        public static void Install() { Live.HostCame += Hook; }

        static void Hook(Control host, Control pane)
        {
            var t = trails.GetOrCreateValue(host); Remember(host, t); t.Folder = View.Get(host, "ParsingName") as string;
            var e = host.GetType().GetEvent("Navigated"); e.AddEventHandler(host, (EventHandler)((s, a) => View.Try("보던 자리", () => Moved(host, t))));
        }
        static void Remember(Control host, Trail t) { t.History = ((List<string>)View.Get(host, "history")).ToArray(); t.At = (int)View.Get(host, "historyIndex"); }

        // 칸칸이 새 폴더 목록을 부르기 바로 앞에 불린다(아직 앞 폴더 목록이 남아 있음)
        static void Moved(Control host, Trail t)
        {
            string from = t.Folder, to = View.Get(host, "ParsingName") as string; var was = t.History; int wasAt = t.At;
            Remember(host, t); t.Folder = to;
            string file = wantFile != null && Same(wantFolder, to) && (DateTime.UtcNow - wantAt).TotalSeconds < 5 ? wantFile : null; if (file != null) wantFile = null;
            if (to == null || from == null || Same(from, to)) return;
            bool on = Prefs.On("place"); if (!on && file == null) return;
            var box = View.Get(host, "fileRows") as Control;
            if (on && box != null && Same(View.Get(box, "currentFolder") as string, from) && !(bool)View.Get(box, "loadingFolder"))
            {
                if (t.Spots.Count > 200) t.Spots.Clear();
                t.Spots[from] = new Spot { View = View.Call(box, "CaptureTabView"), Filter = ((TextBox)View.Get(box, "filter")).Text };
            }
            bool walk = t.At != wasAt && t.At >= 0 && t.At < was.Length && t.History.Length == was.Length && Same(was[t.At], to);       // 뒤로·앞으로
            string child = Child(to, from); Spot spot = null;
            if (on && (walk || child != null)) t.Spots.TryGetValue(to, out spot);
            host.BeginInvoke((Action)(() => View.Try("보던 자리", () => Settle(host, to, spot, walk ? null : child, file, on))));
        }
        static void Settle(Control host, string to, Spot spot, string child, string file, bool on)
        {
            if (host.IsDisposed) return; var box = View.Get(host, "fileRows") as Control;
            if (box == null || box.IsDisposed || !Same(View.Get(box, "currentFolder") as string, to)) return;
            if (on)
            {
                var filter = (TextBox)View.Get(box, "filter"); string text = file != null || spot == null ? "" : spot.Filter; if (child != null && Path.GetFileName(child).IndexOf(text.Trim(), StringComparison.CurrentCultureIgnoreCase) < 0) text = "";      // 방금 나온 폴더가 가려지면 거르기를 풂

                if (filter.Text != text) { var hint = (Control)View.Get(box, "hint"); string say = hint.Text; bool loading = (bool)View.Get(box, "loadingFolder"); filter.Text = text; if (loading) hint.Text = say; }
            }
            var type = Live.Kind("TabViewState"); object view = null;
            if (file != null) view = Make(type, null, new[] { file }, 0);
            else if (child != null) view = Make(type, spot == null || spot.View == null ? null : (string)View.Get(spot.View, "TopPath"), new[] { child }, 0);
            else if (spot != null) view = spot.View;
            if (view == null) return;
            View.Set(box, "PendingTabView", view);
            if (!(bool)View.Get(box, "loadingFolder")) View.Call(box, "LoadFolder", to, false);      // 목록이 벌써 다 떴으면 한 번 더 읽어 자리만 맞춘다
        }
        static object Make(Type t, string top, string[] pick, int across) { return Activator.CreateInstance(t, View.All | System.Reflection.BindingFlags.CreateInstance, null, new object[] { top, pick, across }, null); }

        // 폴더를 열면서 그 안의 파일 하나를 골라 둔다
        public static void Want(string folder, string file) { wantFolder = folder; wantFile = file; wantAt = DateTime.UtcNow; }

        static bool Same(string a, string b) { return a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        // b 가 a 안쪽이면 a 바로 아래 폴더(= 방금 나온 폴더)
        static string Child(string a, string b)
        {
            if (a.StartsWith("::") || b.StartsWith("::")) return null;
            string head = a.TrimEnd('\\') + "\\"; if (!b.StartsWith(head, StringComparison.OrdinalIgnoreCase)) return null;
            string rest = b.Substring(head.Length).Trim('\\'); int i = rest.IndexOf('\\'); return rest.Length == 0 ? null : head + (i < 0 ? rest : rest.Substring(0, i));
        }
    }

    // v1.26.0 주소 칸에 파일 경로를 붙여도 찾아간다: 그 폴더를 열고 파일을 골라 둔다(파일을 실행하지는 않음). 끄기: pathpaste=0
    sealed class PathPaste : IMessageFilter
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetFocus();
        public static void Install() { if (Prefs.On("pathpaste")) Application.AddMessageFilter(new PathPaste()); }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x100 || (int)(long)m.WParam != 13 || (Control.ModifierKeys & Keys.Alt) != 0) return false;
            var box = Control.FromHandle(m.HWnd) as TextBox; if (box == null) return false;
            try
            {
                var pane = Live.Panes.FirstOrDefault(p => View.Get(p, "addr") == box); if (pane == null) return false;
                string text = Clean(box.Text); if (text == null) return false;
                var keys = Keys.Enter | Control.ModifierKeys; string was = box.Text; var clock = System.Diagnostics.Stopwatch.StartNew(); int found = -1;      // 1 파일 · 4 숨긴 파일(목록에 안 나옴) · 2 폴더 · 3 파일은 없고 그 폴더만 있음 · 0 없음
                string full = Environment.ExpandEnvironmentVariables(text);
                var th = new System.Threading.Thread(() => { int k = 0; try { k = File.Exists(full) ? (File.GetAttributes(full) & (FileAttributes.Hidden | FileAttributes.System)) != 0 ? 4 : 1 : Directory.Exists(full) ? 2 : Path.HasExtension(full) && Directory.Exists(Path.GetDirectoryName(full)) ? 3 : 0; } catch (Exception) { } found = k; }) { IsBackground = true, Name = "KanKanView.path" };
                th.Start(); th.Join(40);                                   // 내 PC 안 경로는 거의 바로 끝남
                if (found >= 0) { Finish(pane, box, was, text, full, found, keys); return true; }
                var wait = new Timer { Interval = 40 };
                wait.Tick += (s, e) => { if (found < 0 && clock.ElapsedMilliseconds < 1500) return; wait.Stop(); wait.Dispose(); var on = Control.FromHandle(GetFocus()); if (on != null && on != box) return;      // 기다리는 사이 다른 곳으로 갔으면 그만둠
                    View.Try("주소 칸", () => Finish(pane, box, was, text, full, found, keys)); };
                wait.Start(); return true;
            }
            catch (Exception e) { View.Log("주소 칸: " + e); return false; }
        }
        static void Finish(Control pane, TextBox box, string was, string text, string full, int found, Keys keys)
        {
            if (pane.IsDisposed || box.Text != was) return;
            string folder = found == 1 || found == 3 || found == 4 ? Path.GetDirectoryName(full) : null;
            if (folder == null) { if (box.Text != text) box.Text = text; View.Call(pane, "Addr_KeyDown", box, new KeyEventArgs(keys)); return; }
            var host = Live.Current(pane); var rows = View.Get(host, "fileRows") as Control; bool same = rows != null && rows.Visible && string.Equals(View.Get(rows, "currentFolder") as string, folder, StringComparison.OrdinalIgnoreCase);
            if (found == 1 && same && (keys & Keys.Control) == 0) { View.Call(rows, "Reveal", (object)new[] { full }); View.Call(pane, "UpdateAddress"); }
            else
            {
                var tabs = (TabControl)View.Get(pane, "Tabs"); bool pinned = (bool)View.Call(pane, "TabIsPinned", tabs.SelectedIndex);
                if (found == 1 && (pinned || (keys & Keys.Control) != 0 || (bool)View.Get(View.Main, "OpenFoldersInNewTabs"))) View.Call(pane, "NewTab", folder, true, Activator.CreateInstance(Live.Kind("TabViewState"), View.All | System.Reflection.BindingFlags.CreateInstance, null, new object[] { null, new[] { full }, 0 }, null));
                else { if (found == 1) Place.Want(folder, full); View.Call(pane, "OpenFolder", folder, (keys & Keys.Control) != 0); }
            }
            string name = "'" + Path.GetFileName(full) + "'";
            if (found == 1) Sure(pane, folder, full); else View.Call(View.Main, "ShowStatus", found == 4 ? "  " + name + " 파일은 숨긴 파일이라 목록에 안 나와요. 폴더만 열었어요" : "  " + name + " 파일은 없어서 그 폴더만 열었어요");
            host = Live.Current(pane); if (host != null) View.Call(host, "FocusView");
        }
        // 새 탭은 목록을 두 번 읽기도 해서(컴퓨터가 바쁠 때) 골라 둔 것이 풀린다. 목록이 다 뜬 뒤 골라졌는지 보고, 아니면 한 번 더 고른 다음에 알린다.
        static void Sure(Control pane, string folder, string full)
        {
            string name = "'" + Path.GetFileName(full) + "'"; int tick = 0, good = 0, tries = 0, next = 0; bool told = false; var t = new Timer { Interval = 150 };
            t.Tick += (s, e) => { bool stop = true; try { stop = Check(pane, folder, full, name, ++tick, ref good, ref told, ref tries, ref next); } catch (Exception x) { View.Log("파일 골라 두기: " + x); } if (stop) { t.Stop(); t.Dispose(); } };
            t.Start();
        }
        static bool Check(Control pane, string folder, string full, string name, int tick, ref int good, ref bool told, ref int tries, ref int next)
        {
            if (pane.IsDisposed || tick > 100) return true; var host = Live.Current(pane); if (host == null || host.IsDisposed) return false;      // 새 탭은 속이 한 박자 늦게 생김
            var rows = View.Get(host, "fileRows") as Control;
            if (rows == null || !rows.Visible) { if (tick < 14) return false; View.Call(View.Main, "ShowStatus", "  " + name + " 파일이 있는 폴더를 열었어요"); return true; }      // 윈도우 보기에서는 골라 두지 못함
            if (!string.Equals((View.Get(rows, "currentFolder") as string ?? "").TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return tick > 14;
            if (((TextBox)View.Get(rows, "filter")).Text.Length > 0) return true;      // 그 사이 사람이 이름 찾기를 시작했음(다시 고르면 친 글자가 지워짐)
            if ((bool)View.Get(rows, "loadingFolder") || View.Get(rows, "fillRows") != null) return false;      // 목록을 나눠 채우는 중에 다시 고르면 처음부터 다시 채워 끝나지 않음
            var list = (ListView)View.Get(rows, "list");
            if (list.SelectedItems.Count == 0) { good = 0; if (tick < next) return false; if (++tries > 3) return true; next = tick + 7; View.Call(rows, "Reveal", (object)new[] { full }); return false; }
            if (!list.SelectedItems.Cast<ListViewItem>().Any(i => string.Equals(i.Tag as string, full, StringComparison.OrdinalIgnoreCase))) return true;      // 사람이 다른 것을 골랐음
            if (!told && good >= 3) { told = true; View.Call(View.Main, "ShowStatus", "  폴더를 열고 " + name + " 파일을 골라 뒀어요"); }      // 새 탭이 뜨면서 칸칸이 아래 줄을 한 번 더 쓰므로 한 박자 뒤에
            return ++good >= 6;
        }
        // 따옴표·꺾쇠·file:/// 을 벗긴 경로. 경로 모양이 아니면 null(칸칸이 하던 대로)
        public static string Clean(string text)
        {
            string t = (text ?? "").Trim().Trim('"', '<', '>').Trim();      // 이 셋은 파일 이름에 못 쓰는 글자라 그냥 벗김. 다른 따옴표는 이름일 수 있어 앞뒤 짝이 맞을 때만
            if (t.Length > 2 && (t[0] == '\'' && t[t.Length - 1] == '\'' || t[0] == '“' && t[t.Length - 1] == '”' || t[0] == '‘' && t[t.Length - 1] == '’')) t = t.Substring(1, t.Length - 2).Trim();
            if (t.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) { Uri u; if (Uri.TryCreate(t, UriKind.Absolute, out u) && u.IsFile) t = u.LocalPath; }
            if (t.Length > 3 && t[1] == ':' && char.IsLetter(t[0]) || t.StartsWith(@"\\") || t.StartsWith("%")) t = t.Replace('/', '\\'); else return null;
            if (t.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            return t.Length > 3 ? t.TrimEnd('\\') : t;
        }
    }
}
