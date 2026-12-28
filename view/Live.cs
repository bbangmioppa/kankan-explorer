using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.0 새 기능들이 같이 쓰는 '지금 열린 칸·탭·목록' 지켜보기. 타이머 하나로 새로 생긴 것만 한 번씩 알려 준다.
    static class Live
    {
        public sealed class Rows { Control first; public Control Host, Box; public Control Pane { get { return View.Get(Host, "OwnerPane") as Control ?? first; } set { first = value; } }      // 탭을 다른 칸으로 끌어 옮겨도 지금 칸
 public ListView List; public TextBox Filter; }
        public static event Action<Control> PaneCame;            // 칸(Pane)
        public static event Action<Control, Control> HostCame;   // 탭(BrowserHost), 칸
        public static event Action<Rows> RowsCame;               // 칸칸 목록(FileRows)
        public static readonly List<Rows> All = new List<Rows>();
        static readonly HashSet<Control> seen = new HashSet<Control>();
        static Timer timer; static int bad;

        public static void Install()
        {
            timer = new Timer { Interval = 250 };
            timer.Tick += (s, e) =>
            {
                if (View.Main.IsDisposed || View.Main.Disposing) { timer.Stop(); return; }
                try { Look(); bad = 0; } catch (Exception ex) { if (++bad == 20) { timer.Stop(); View.Log("칸 지켜보기: " + ex); } }
            };
            timer.Start(); Look();
        }

        public static IEnumerable<Control> Panes { get { return ((Array)View.Get(View.Main, "panes")).Cast<Control>().Where(p => p != null && !p.IsDisposed); } }
        // 탭 바꾸기 효과가 도는 0.2초 동안은 덮개(MoreLayer)가 맨 앞이라, 첫 부품만 보면 '보는 목록 없음'이 된다 → 부품을 다 본다
        public static Control HostOf(TabPage page) { return page == null ? null : page.Controls.Cast<Control>().FirstOrDefault(c => c.GetType().Name == "BrowserHost"); }
        public static Control Current(Control pane) { return HostOf(((TabControl)View.Get(pane, "Tabs")).SelectedTab); }

        static void Look()
        {
            foreach (var pane in Panes.ToList())
            {
                var tabs = (TabControl)View.Get(pane, "Tabs");
                if (New(pane)) { tabs.ControlAdded += (s, e) => { try { View.Main.BeginInvoke((Action)(() => View.Try("새 탭 보기", Look))); } catch (InvalidOperationException) { } }; if (PaneCame != null) PaneCame(pane); }
                foreach (TabPage page in tabs.TabPages)
                {
                    var host = HostOf(page); if (host == null || host.IsDisposed) continue;
                    if (New(host) && HostCame != null) HostCame(host, pane);
                    var box = View.Get(host, "fileRows") as Control;
                    if (box == null || !New(box)) continue;
                    var r = new Rows { Host = host, Pane = pane, Box = box, List = (ListView)View.Get(box, "list"), Filter = (TextBox)View.Get(box, "filter") };
                    All.Add(r); box.Disposed += (s, e) => All.Remove(r);
                    if (RowsCame != null) RowsCame(r);
                }
            }
        }
        // 오른쪽 클릭 메뉴가 처음 열릴 때 한 번만 한다. 하위 메뉴에 넣는 일은 그 메뉴의 창까지 만들어서, 켤 때 목록마다 하면 화면이 멈칫한다
        public static void FirstOpen(ContextMenuStrip menu, string what, Action once) { bool done = false; if (menu != null) menu.Opening += (s, e) => { if (done) return; done = true; View.Try(what, once); }; }
        static bool New(Control c) { if (!seen.Add(c)) return false; c.Disposed += (s, e) => seen.Remove(c); return true; }

        public static Type Kind(string name) { return View.KK.GetType("KanKan." + name); }
        public static void Listen(Type owner, string name, Delegate d) { owner.GetEvent(name, View.All).GetAddMethod(true).Invoke(null, new object[] { d }); }
        public static void Fire(Type owner, string name, params object[] args) { var d = View.Get(owner, name) as Delegate; if (d != null) d.DynamicInvoke(args); }
    }
}
