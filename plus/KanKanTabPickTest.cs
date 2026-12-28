// 탭 여러 개 고르기·옮기기·'고정 탭 빼고 전부 닫기' 점검(v1.3).
// 마우스 메시지를 탭 줄에 직접 보내므로 진짜 마우스·키보드는 안 씀. 소스판 시험(build_test.bat)과 설치판 시험(추가 모듈)이 같이 씀.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanTabs
{
    internal sealed class Probe
    {
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public Action<Host, string> NewTab;
        public Action<Host, int, bool> Pin;
        public Func<Host, int, ContextMenuStrip> TabMenu;     // 오른쪽 클릭 메뉴(새 항목 포함)
        public Func<Host, ContextMenuStrip> PaneMenu;
        public Action<int> Pump;
        public Action<string, bool, string> Check;
        public string Work;       // 시험 폴더를 만들 곳
        public string ShotDir;    // 그림 저장할 곳(없으면 안 찍음)

        private readonly Dictionary<TabPage, string> names = new Dictionary<TabPage, string>();

        private string Order(Host h)
        {
            return String.Join("", h.Tabs.TabPages.Cast<TabPage>().Select(p => names.ContainsKey(p) ? names[p] : "?").ToArray());
        }

        private string Marked(Host h)
        {
            return String.Join("", TabPick.Picked(h.Tabs).Select(p => names.ContainsKey(p) ? names[p] : "?").ToArray());
        }

        private string Shown(Host h)
        {
            return h.Tabs.SelectedTab != null && names.ContainsKey(h.Tabs.SelectedTab) ? names[h.Tabs.SelectedTab] : "?";
        }

        private static IntPtr L(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)); }
        private static Point Middle(Host h, int i) { Rectangle r = h.Tabs.GetTabRect(i); return new Point(r.Left + r.Width / 2, r.Top + r.Height / 2); }

        // keys: 0 = 그냥, 4 = Shift, 8 = Ctrl
        private void Click(Host h, int i, int keys, int down = 0x201)
        {
            Point p = Middle(h, i);
            SendMessage(h.Tabs.Handle, down, (IntPtr)(1 | keys), L(p));
            SendMessage(h.Tabs.Handle, 0x202, (IntPtr)keys, L(p));
            Pump(60);
        }

        // 고른 탭(from 칸의 i번)을 눌러 to 칸의 x 자리에 끌어 놓은 것처럼
        private void Drag(Host from, int i, Host to, int x)
        {
            SendMessage(from.Tabs.Handle, 0x201, (IntPtr)1, L(Middle(from, i)));
            TabPage page = from.Tabs.TabPages[i];
            Point screen = to.Tabs.PointToScreen(new Point(x, Middle(to, 0).Y));
            var args = new DragEventArgs(new DataObject(typeof(TabPage).FullName, page), 0, screen.X, screen.Y, DragDropEffects.Move, DragDropEffects.Move);
            typeof(Control).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(to.Tabs, new object[] { args });
            from.Tabs.Capture = false;
            Pump(300);
        }

        private static int AfterLast(Host h) { return h.Tabs.GetTabRect(h.Tabs.TabCount - 1).Right + 4; }

        private static ToolStripMenuItem Item(ContextMenuStrip menu, string text)
        {
            return menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Text == text);
        }

        private Bitmap Snapshot(Control c)
        {
            var bmp = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height));
            c.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
            return bmp;
        }

        private static bool Near(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 6; }

        // 고른 표시 테두리(탭 왼쪽 안쪽)가 글자색인지
        private static bool Edge(Bitmap bmp, Host h, int i)
        {
            Rectangle r = h.Tabs.GetTabRect(i);
            return Near(bmp.GetPixel(r.X + 1, r.Y + r.Height / 2), h.Ink());
        }

        public void Run()
        {
            var panes = TabPick.Hosts.Where(x => !x.Pane.IsDisposed && x.Pane.Visible).OrderBy(x => x.Number()).ToList();
            Check("보이는 칸 2개에 걸림", panes.Count >= 2, "칸 " + panes.Count);
            if (panes.Count < 2) return;
            Host one = panes[0], two = panes[1];
            foreach (string n in new[] { "B", "C", "D", "E" })
            {
                string dir = Path.Combine(Work, n);
                Directory.CreateDirectory(dir);
                NewTab(one, dir);
                Pump(350);
                names[one.Tabs.TabPages[one.Tabs.TabCount - 1]] = n;
            }
            names[one.Tabs.TabPages[0]] = "A";
            names[two.Tabs.TabPages[0]] = "P";
            one.Tabs.SelectedIndex = 0;
            Pump(600);
            Check("준비: 1번 칸 탭 ABCDE · 2번 칸 P", Order(one) == "ABCDE" && Order(two) == "P", Order(one) + " / " + Order(two));

            Click(one, 2, 4);
            Check("Shift+클릭 = 지금 탭부터 끝까지 범위", Marked(one) == "ABC" && Shown(one) == "A", "고름 " + Marked(one) + " · 보는 탭 " + Shown(one));
            Click(one, 4, 8);
            Click(one, 1, 8);
            Check("Ctrl+클릭 = 하나씩 더하고 빼기", Marked(one) == "ACE" && Shown(one) == "A", "고름 " + Marked(one));
            Click(one, 3, 8, 0x203);
            Check("Ctrl+더블클릭은 탭을 복제하지 않고 고르기만", one.Tabs.TabCount == 5 && Marked(one) == "ACDE", "탭 " + one.Tabs.TabCount + " · 고름 " + Marked(one));
            Click(one, 3, 8);
            Click(one, 0, 8);
            Check("보던 탭을 Ctrl+클릭으로 빼면 고른 다른 탭을 보여 줌(엑셀처럼)", Marked(one) == "CE" && Shown(one) == "C", "고름 " + Marked(one) + " · 보는 탭 " + Shown(one));
            Click(one, 4, 8);
            Check("1개만 남으면 고른 표시 없음", Marked(one) == "", Marked(one));

            one.Tabs.SelectedIndex = 0;
            Pump(400);
            Click(one, 2, 4);
            using (var bmp = Snapshot(one.Tabs))
            {
                Check("고른 탭에 글자색 테두리가 보임", Edge(bmp, one, 1) && Edge(bmp, one, 2), "");
                Check("안 고른 탭에는 테두리 없음", !Edge(bmp, one, 3), "");
                if (ShotDir != null) bmp.Save(Path.Combine(ShotDir, "picked_strip.png"));
            }
            Click(one, 3, 0);
            Check("안 고른 탭을 그냥 누르면 풀림", Marked(one) == "" && Shown(one) == "D", "고름 " + Marked(one) + " · 보는 탭 " + Shown(one));
            one.Tabs.SelectedIndex = 0;
            Pump(300);
            Click(one, 2, 4);
            Click(one, 1, 0);
            Check("고른 탭을 끌지 않고 그냥 누르면 풀림", Marked(one) == "" && Shown(one) == "B", "고름 " + Marked(one) + " · 보는 탭 " + Shown(one));
            Click(one, 3, 4);
            one.Tabs.SelectedIndex = 4;   // Ctrl+Tab 처럼 다른 탭으로
            Pump(200);
            Check("키보드로 안 고른 탭에 가면 풀림", Marked(one) == "", Marked(one));

            one.Tabs.SelectedIndex = 0;
            Pump(400);
            Click(one, 2, 4);
            Drag(one, 1, one, AfterLast(one));
            Check("같은 칸: 고른 탭을 끌면 순서 그대로 함께 이동", Order(one) == "DEABC" && Marked(one) == "ABC" && Shown(one) == "B", Order(one) + " · 고름 " + Marked(one) + " · 보는 탭 " + Shown(one));
            Drag(one, 4, one, one.Tabs.GetTabRect(0).Left + 3);
            Check("같은 칸: 맨 앞으로 끌기", Order(one) == "ABCDE" && Marked(one) == "ABC", Order(one));
            // 설치판은 탭이 1개인 칸의 탭 줄을 숨기므로 끌어 놓을 2번 칸에 탭을 하나 더 둠
            Directory.CreateDirectory(Path.Combine(Work, "Q"));
            NewTab(two, Path.Combine(Work, "Q"));
            Pump(500);
            names[two.Tabs.TabPages[1]] = "Q";
            Drag(one, 2, two, AfterLast(two));
            Check("다른 칸: 고른 탭을 끌면 함께 건너감", Order(one) == "DE" && Order(two) == "PQABC" && Marked(two) == "ABC" && Shown(two) == "C", Order(one) + " / " + Order(two) + " · 고름 " + Marked(two));
            Click(two, 0, 0);
            Drag(one, 0, one, AfterLast(one));
            Check("고른 게 없으면 끌기는 탭 1개만(예전 그대로)", Order(one) == "ED" && Order(two) == "PQABC", Order(one) + " / " + Order(two));

            two.Tabs.SelectedIndex = 2;
            Pump(400);
            Click(two, 4, 4);
            string moveText = String.Format(two.T(TabPick.MoveText), 3);
            using (var menu = TabMenu(two, 3))
            {
                var move = Item(menu, moveText);
                Check("오른쪽 클릭 메뉴에 '선택한 탭 3개 옮기기'", move != null && move.ToolTipText.Length > 0, "");
                Check("메뉴에 '고정 탭 빼고 전부 닫기'와 설명", Item(menu, two.T(TabPick.CloseText)) != null && Item(menu, two.T(TabPick.CloseText)).ToolTipText.Length > 0, "");
                var to = move == null ? null : move.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Text == String.Format(two.T(TabPick.ToPane), 1));
                Check("옮길 곳에 '1번 칸으로'", to != null, "");
                Check("화면에 없는 칸은 옮길 곳에 안 나옴(2칸 배치)", move != null && move.DropDownItems.Count == 3, move == null ? "" : "항목 " + move.DropDownItems.Count);
                if (to != null) to.PerformClick();
                Pump(500);
            }
            Check("메뉴로 다른 칸에 함께 옮기기", Order(one) == "EDABC" && Order(two) == "PQ" && Marked(one) == "ABC", Order(one) + " / " + Order(two) + " · 고름 " + Marked(one));
            using (var menu = TabMenu(one, 3))
            {
                var move = Item(menu, moveText);
                var front = move == null ? null : move.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Text == one.T(TabPick.ToFront));
                if (front != null) front.PerformClick();
                Pump(500);
            }
            Check("메뉴로 이 칸 맨 앞으로", Order(one) == "ABCED", Order(one));
            using (var menu = TabMenu(one, 4))
                Check("안 고른 탭 메뉴에는 옮기기 항목 없음", Item(menu, moveText) == null, "");

            TabPick.Clear();
            one.Tabs.SelectedIndex = 0;
            Pump(400);
            Click(one, one.Tabs.TabCount - 1, 4);
            Drag(one, 0, two, AfterLast(two));
            Check("칸의 탭을 모두 옮기면 그 칸에는 새 탭 1개", one.Tabs.TabCount == 1 && two.Tabs.TabCount == 7, Order(one) + " / " + Order(two));
            TabPick.Clear();

            two.Tabs.SelectedIndex = 0;
            Pump(300);
            Click(two, 1, 4);
            using (var menu = TabMenu(two, 0))
            {
                var move = Item(menu, String.Format(two.T(TabPick.MoveText), 2));
                var to = move == null ? null : move.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Text == String.Format(two.T(TabPick.ToPane), 1));
                if (to != null) to.PerformClick();
                Pump(500);
            }
            Check("탭 1개뿐인 칸(설치판은 탭 줄 숨김)으로도 메뉴로 옮김", one.Tabs.TabCount == 3 && two.Tabs.TabCount == 5, Order(one) + " / " + Order(two));
            TabPick.Clear();

            // ── 고정 탭 빼고 전부 닫기
            two.Tabs.SelectedIndex = 0;
            Pump(300);
            Click(two, 1, 8);
            int had = two.Tabs.TabCount;
            SendMessage(two.Tabs.Handle, 0x207, (IntPtr)0x10, L(Middle(two, 1)));
            SendMessage(two.Tabs.Handle, 0x208, IntPtr.Zero, L(Middle(two, 1)));
            Pump(400);
            Check("고른 2개 중 하나를 가운데 클릭으로 닫으면 표시 풀림", two.Tabs.TabCount == had - 1 && Marked(two) == "", "탭 " + had + " → " + two.Tabs.TabCount + " · 고름 " + Marked(two));
            string before = Order(two);
            Pin(two, 1, true);
            Pin(two, 3, true);
            string keep = names[two.Tabs.TabPages[1]] + names[two.Tabs.TabPages[3]];
            using (var menu = TabMenu(two, 0)) Item(menu, two.T(TabPick.CloseText)).PerformClick();
            Pump(400);
            Check("고정 탭만 남음", Order(two) == keep && two.IsPinned(0) && two.IsPinned(1), before + " → " + Order(two));
            using (var menu = PaneMenu(two))
            {
                var item = Item(menu, two.T(TabPick.CloseText));
                Check("칸 번호 메뉴에도 같은 항목 · 닫을 게 없으면 흐림", item != null && !item.Enabled, item == null ? "없음" : "켜짐=" + item.Enabled);
            }
            Pin(two, 0, false);
            Pin(two, 1, false);
            two.Tabs.SelectedIndex = 1;
            Pump(300);
            string current = Shown(two);
            using (var menu = PaneMenu(two)) Item(menu, two.T(TabPick.CloseText)).PerformClick();
            Pump(400);
            Check("고정 탭이 없으면 보던 탭 하나만 남음", Order(two) == current, Order(two));
            using (var menu = PaneMenu(two)) Check("탭 1개면 흐림", !Item(menu, two.T(TabPick.CloseText)).Enabled, "");

            // ── 설치판: 실제 오른쪽 클릭 메시지로 메뉴가 뜨는지
            if (one.TabMenu != null)
            {
                NewTab(one, Path.Combine(Work, "B"));
                Pump(500);
                TabPick.LastMenu = null;
                Point p = Middle(one, 0);
                SendMessage(one.Tabs.Handle, 0x204, (IntPtr)2, L(p));
                SendMessage(one.Tabs.Handle, 0x205, IntPtr.Zero, L(p));
                Pump(400);
                var shown = TabPick.LastMenu;
                Check("탭 오른쪽 클릭 → 새 항목이 든 메뉴가 뜸", shown != null && shown.Visible && Item(shown, one.T(TabPick.CloseText)) != null && shown.Items.IndexOf(Item(shown, one.T(TabPick.CloseText))) == 4,
                    shown == null ? "안 뜸" : String.Join(" | ", shown.Items.Cast<ToolStripItem>().Select(x => x.Text).ToArray()));
                if (shown != null) shown.Close();
                Pump(300);
                TabPick.LastMenu = null;
                SendMessage(one.Badge.Handle, 0x204, (IntPtr)2, L(new Point(5, 5)));
                SendMessage(one.Badge.Handle, 0x205, IntPtr.Zero, L(new Point(5, 5)));
                Pump(400);
                shown = TabPick.LastMenu;
                Check("칸 번호 오른쪽 클릭 → 새 항목이 든 메뉴가 뜸", shown != null && shown.Visible && Item(shown, one.T(TabPick.CloseText)) != null, shown == null ? "안 뜸" : "");
                if (shown != null) shown.Close();
                Pump(300);
            }

            // ── Ctrl·Shift+클릭한 채 탭 줄 밖에서 떼기: 떼기(LUp)가 안 와도 마우스 움직임을 계속 먹으면 안 됨
            int moves = 0;
            MouseEventHandler count = delegate { moves++; };
            one.Tabs.MouseMove += count;
            Point q = Middle(one, 0), outside = new Point(q.X, q.Y + 400);
            SendMessage(one.Tabs.Handle, 0x201, (IntPtr)(1 | 8), L(q));                 // Ctrl+누름 (떼기는 밖이라 안 옴)
            SendMessage(one.Tabs.Handle, 0x200, IntPtr.Zero, L(outside));              // 단추 뗀 뒤 움직임
            SendMessage(one.Tabs.Handle, 0x200, IntPtr.Zero, L(q));
            Pump(100);
            Check("Ctrl+클릭 뒤 탭 줄 밖에서 떼도 움직임을 안 먹음", moves >= 1, "움직임 " + moves);
            moves = 0;
            SendMessage(one.Tabs.Handle, 0x201, (IntPtr)(1 | 4), L(q));                 // Shift+누름
            SendMessage(one.Tabs.Handle, 0x215, IntPtr.Zero, IntPtr.Zero);             // 잡기 풀림
            SendMessage(one.Tabs.Handle, 0x200, (IntPtr)1, L(q));
            Pump(100);
            Check("Shift+클릭 뒤 잡기가 풀리면 움직임을 다시 받음", moves >= 1, "움직임 " + moves);
            one.Tabs.MouseMove -= count;
            one.Tabs.Capture = false;
            Pump(200);
        }
    }
}

#if KANKAN_TESTS
namespace KanKan
{
    // KANKAN_TEST_IDEAS=점검폴더 + KANKAN_TEST_IDEAS_PART=tabpick
    internal static partial class IdeasTest
    {
        private static void TabPickTest()
        {
            string folder = Path.Combine(work, "A"), other = Path.Combine(work, "P");
            Directory.CreateDirectory(folder); Directory.CreateDirectory(other);
            Session("layout=2", "welcome=0", "tip=0", "welcomed=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder, "pane1=0\t" + other);
            using (var form = Open())
            {
                Offscreen(form, 1500, 800);
                Pump(500);
                var panes = (Pane[])typeof(MainForm).GetField("panes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                Func<KanKanTabs.Host, Pane> paneOf = h => panes.First(p => p == h.Pane);
                new KanKanTabs.Probe
                {
                    Work = work, ShotDir = work, Pump = Pump, Check = Check,
                    NewTab = (h, path) => paneOf(h).NewTab(path, true),
                    Pin = (h, i, on) => paneOf(h).SetTabPinned(i, on),
                    TabMenu = (h, i) => paneOf(h).BuildTabMenu(i),
                    PaneMenu = h => paneOf(h).BuildPaneMenu()
                }.Run();
                Shot(form, "tabpick_main");
            }
        }
    }
}
#endif
