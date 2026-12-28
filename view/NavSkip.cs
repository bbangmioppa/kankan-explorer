using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.23.0 뒤로·앞으로: 없어진 폴더는 기록에서 빼고 건너뛴다.
    // 원인: 본체의 Back/Forward 는 폴더를 못 열어도 결과를 안 보고 기록 자리도 그대로라, 없어진 폴더 앞에서 영영 막혔다.
    // 방법: 본체가 움직이기 바로 전에 옆 폴더가 있는지 보고, 없으면 기록에서 뺀 뒤 본체에 그대로 맡긴다.
    //       공유폴더·다른 드라이브는 화면이 멈추지 않게 미리 보지 않고, 본체가 못 열었다고 알려 오면(OpenFailed) 그때 뒤쪽에서 까닭을 가린다.
    //       연결이 끊긴 것(서버·드라이브가 안 보임)이면 기록을 지우지 않는다.
    sealed class NavSkip : IMessageFilter
    {
        public enum State { Alive, Gone, Offline }
        sealed class Step { public string Name; public int Dir; public DateTime At; }
        static readonly ConditionalWeakTable<object, Step> steps = new ConditionalWeakTable<object, Step>();
        static readonly ConditionalWeakTable<object, object> hooked = new ConditionalWeakTable<object, object>();
        static System.Windows.Forms.Timer timer;
        public static string LastNotice = "";

        public static void Install()
        {
            if (!Prefs.On("navskip")) return;
            Front(new NavSkip());
            timer = new System.Windows.Forms.Timer { Interval = 500 };
            timer.Tick += (s, e) => { try { Hook(); } catch (Exception ex) { timer.Stop(); View.Log("뒤로·앞으로: " + ex); } };
            timer.Start(); Hook();
        }

        // 본체 필터보다 먼저 봐야 한다(나머지 차례는 그대로)
        internal static void Front(IMessageFilter me)
        {
            Application.AddMessageFilter(me);
            object ctx = typeof(Application).GetNestedType("ThreadContext", View.All).GetMethod("FromCurrent", View.All).Invoke(null, null);
            var others = ((IEnumerable)View.Get(ctx, "messageFilters")).Cast<IMessageFilter>().Where(f => f != me).ToList();
            foreach (var f in others) Application.RemoveMessageFilter(f);
            foreach (var f in others) Application.AddMessageFilter(f);
        }

        static void Hook()
        {
            foreach (object pane in (Array)View.Get(View.Main, "panes"))
            {
                if (pane == null) continue;
                foreach (var host in Hosts(pane)) HookHost(host);
                if (Once(pane)) continue;
                var p = pane;
                First((Control)View.Get(p, "backButton"), () => Ready(Current(p), -1));
                First((Control)View.Get(p, "forwardButton"), () => Ready(Current(p), 1));
                First((Control)View.Get(p, "moreButton"), () => { Ready(Current(p), -1); Ready(Current(p), 1); });      // 칸이 좁을 때 뜨는 메뉴
            }
        }
        static bool Once(object o) { object x; if (hooked.TryGetValue(o, out x)) return true; hooked.Add(o, o); return false; }
        public static IEnumerable<Control> Hosts(object pane)
        {
            foreach (TabPage t in ((TabControl)View.Get(pane, "Tabs")).TabPages) if (t.Controls.Count > 0 && t.Controls[0].GetType().Name == "BrowserHost") yield return t.Controls[0];
        }
        static object Current(object pane) { return View.Get(pane, "Current"); }

        // 원래 누름 처리보다 먼저 불리게
        static void First(Control b, Action a)
        {
            if (b == null) return;
            var events = (EventHandlerList)typeof(Component).GetProperty("Events", View.All).GetValue(b, null); object key = View.Get(typeof(Control), "EventClick");
            events[key] = Delegate.Combine(new EventHandler((s, e) => View.Try("뒤로·앞으로", a)), events[key]);
        }

        static void HookHost(object host)
        {
            if (Once(host)) return;
            var old = (Action<string>)View.Get(host, "OpenFailed");
            View.Set(host, "OpenFailed", new Action<string>(name =>
            {
                Step s; bool mine = steps.TryGetValue(host, out s) && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase) && DateTime.UtcNow - s.At < TimeSpan.FromMinutes(3);
                steps.Remove(host);
                if (!mine) { if (old != null) old(name); return; }
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var st = Look(name); if (st == State.Gone) { Thread.Sleep(400); st = Look(name); }          // 잠깐 흔들린 것이 아닌지 한 번 더
                    try { View.Main.BeginInvoke(new Action(() => View.Try("뒤로·앞으로", () => Failed(host, name, s.Dir, st, old)))); } catch { }
                });
            }));
        }

        static void Failed(object host, string name, int dir, State st, Action<string> old)
        {
            if (((Control)host).IsDisposed) return;
            if (st == State.Alive) { if (old != null) old(name); return; }
            try { View.Call(View.Get(host, "OwnerPane"), "UpdateAddress"); } catch { }
            if (st == State.Offline) { Say("지금 연결이 안 돼서 못 열었어요. 기록은 그대로 있어요"); return; }
            var h = (List<string>)View.Get(host, "history"); int at = (int)View.Get(host, "historyIndex") + dir;
            if (at < 0 || at >= h.Count || !string.Equals(h[at], name, StringComparison.OrdinalIgnoreCase)) return;      // 그사이 다른 폴더로 갔음
            Drop(host, h, at); Say(Ready(host, dir) ? Skipped : NoMore);
            View.Call(host, dir < 0 ? "Back" : "Forward");
        }

        const string Skipped = "폴더가 없어져 건너뛰었어요", NoMore = "폴더가 없어졌고, 더 갈 폴더가 없어요";

        // 옆 폴더가 없어졌으면 기록에서 뺀다. 갈 곳이 남았으면 true
        static bool Ready(object host, int dir)
        {
            if (host == null) return false;
            var h = (List<string>)View.Get(host, "history"); int dropped = 0;
            if ((int)View.Get(host, "historyTarget") >= 0 || View.Get(host, "waiting") != null) return true;                // 지금 여는 중이면 자리 번호를 건드리지 않음
            steps.Remove(host);
            for (; ; )
            {
                int now = (int)View.Get(host, "historyIndex"), at = now + dir;
                if (at < 0 || at >= h.Count) { if (dropped > 0) Say(NoMore); return false; }
                string name = h[at];
                if (dropped > 0 && now >= 0 && now < h.Count && string.Equals(h[now], name, StringComparison.OrdinalIgnoreCase)) { Drop(host, h, at); continue; }   // 빼고 나니 지금 폴더와 같으면 그것도
                var slow = View.KK.GetType("KanKan.SlowPath");
                if ((bool)View.Call(slow, "IsDriveOrUnc", name))
                {
                    if (!(bool)View.Call(slow, "IsQuick", name)) steps.Add(host, new Step { Name = name, Dir = dir, At = DateTime.UtcNow });
                    else if (Look(name) == State.Gone) { Drop(host, h, at); dropped++; continue; }
                }
                if (dropped > 0) Say(Skipped);
                return true;
            }
        }
        static void Drop(object host, List<string> h, int at)
        {
            int now = (int)View.Get(host, "historyIndex"); h.RemoveAt(at); if (at < now) View.Set(host, "historyIndex", now - 1);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFileAttributesW(string path);
        static int Error(string path) { return GetFileAttributesW(path) != 0xFFFFFFFF ? 0 : Marshal.GetLastWin32Error(); }
        public static string RootOf(string path)
        {
            if (!path.StartsWith(@"\\")) return path.Substring(0, Math.Min(2, path.Length)) + "\\";
            var p = path.Substring(2).Split('\\'); return p.Length < 2 ? path : @"\\" + p[0] + "\\" + p[1] + "\\";
        }
        // 지워진 것: 드라이브·공유는 보이는데 그 폴더만 없을 때
        public static State Look(string path)
        {
            int e = Error(path); if (e == 0 || e == 5 || e == 32) return State.Alive;
            return (e == 2 || e == 3) && Error(RootOf(path)) == 0 ? State.Gone : State.Offline;
        }

        static void Say(string text)
        {
            LastNotice = text; View.Log("뒤로·앞으로: " + text);
            View.Call(View.Main, "ShowStatus", "  " + text);
            View.Call(View.Main, "ShowFxNotice", text, 2500);
        }

        public bool PreFilterMessage(ref Message m)
        {
            try
            {
                int dir = 0; if (m.Msg == 0x104 && Control.ModifierKeys == Keys.Alt) { int k = (int)(m.WParam.ToInt64() & 0xFFFF); dir = k == 37 ? -1 : k == 39 ? 1 : 0; if (dir != 0 && Form.ActiveForm != View.Main) dir = 0; }
                else if (m.Msg == 0x20C) dir = ((m.WParam.ToInt64() >> 16) & 0xFFFF) == 1 ? -1 : 1;
                if (dir == 0) return false;
                object pane = View.Call(View.Main, "PaneOf", m.HWnd);
                if (pane == null && m.Msg == 0x20C)
                    pane = ((Array)View.Get(View.Main, "panes")).Cast<Control>().FirstOrDefault(p => p != null && p.IsHandleCreated && p.Visible && p.RectangleToScreen(p.ClientRectangle).Contains(Cursor.Position));
                if (pane == null) pane = View.Get(View.Main, "activePane");
                if (pane != null) Ready(Current(pane), dir);
            }
            catch (Exception e) { View.Log("뒤로·앞으로 키: " + e.Message); }
            return false;                          // 움직이는 일은 본체가 그대로
        }
    }
}