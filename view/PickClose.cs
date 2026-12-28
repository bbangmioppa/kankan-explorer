using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.32.0 고른 탭 함께 닫기. 원인: 본체의 [탭 닫기]와 Ctrl+W 는 고른 탭이 여러 개인지 안 보고 누른 탭 하나만 닫는다(함께 하는 일은 옮기기뿐)
    // 고정 탭은 남기고, 칸의 탭을 모두 골랐으면 보던 탭 하나를 남긴다(본체의 '고정 탭 빼고 전부 닫기'와 같은 규칙). 휠 단추는 전처럼 누른 탭 하나만
    sealed class PickClose : IMessageFilter
    {
        static bool on;
        public static void Install() { if (!Prefs.On("pickclose")) return; Picks((TabControl)View.Get(View.Get(View.Main, "activePane"), "Tabs")); NavSkip.Front(new PickClose()); on = true; }      // 본체 짜임이 다르면 여기서 멈추고 전처럼

        static Type Kind { get { return View.KK.GetType("KanKanTabs.TabPick"); } }
        static List<TabPage> Picks(TabControl t) { return (List<TabPage>)View.Call(Kind, "Picked", t); }
        public static int Count(TabControl t, TabPage p) { if (!on) return 0; var l = Picks(t); return l.Count > 1 && l.Contains(p) ? l.Count : 0; }

        // 본체의 TabIsPinned 는 탭의 첫 부품만 봐서, 탭을 막 바꾼 순간 고정 탭을 놓칠 때가 있다 → 부품을 다 본다
        static bool Pinned(TabPage p) { return p.Controls.Cast<Control>().Any(c => c.GetType().Name == "BrowserHost" && (bool)View.Get(c, "IsPinned")); }

        // 닫을 탭들. 고른 탭이 둘 이상이고 p 가 그 안에 있을 때만, 아니면 null
        static List<TabPage> Group(Control pane, TabControl t, TabPage p)
        {
            if (Count(t, p) == 0) return null; var l = Picks(t).Where(x => !Pinned(x)).ToList();
            if (l.Count == t.TabCount) l.Remove(t.SelectedTab); return l;
        }
        static void Close(Control pane, TabControl t, List<TabPage> l)
        {
            l = l.Where(x => x.Parent == t && !Pinned(x)).ToList(); if (l.Count == 0) View.Call(View.Main, "ShowStatus", "  고른 탭은 모두 고정이라 닫지 않았어요"); if (l.Count == 0 || l.Count >= t.TabCount) return;
            int at = t.SelectedIndex; View.Call(Kind, "Clear");
            if (l.Contains(t.SelectedTab)) t.SelectedTab = t.TabPages.Cast<TabPage>().Where(x => !l.Contains(x)).OrderBy(x => Math.Abs(t.TabPages.IndexOf(x) - at)).First();      // 남을 탭을 먼저 보여 줘야 닫을 때마다 폴더를 새로 읽지 않는다
            foreach (var x in l.OrderByDescending(x => t.TabPages.IndexOf(x)).ToList()) View.Call(pane, "CloseTabForce", t.TabPages.IndexOf(x));
            View.Call(View.Main, "ShowStatus", "  탭 " + l.Count + "개를 닫았어요 · Ctrl+Shift+T를 누르면 하나씩 되살려요");
        }

        // 본체가 만든 탭 메뉴의 [탭 닫기]를 [고른 탭 N개 닫기]로
        public static void Fix(ContextMenuStrip m, Control pane, TabControl t, TabPage p)
        {
            var l = Group(pane, t, p); if (l == null) return; string text = (string)View.Call(Live.Kind("L"), "T", "탭 닫기 (Ctrl+W, 가운데 클릭)");
            var old = m.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == text); if (old == null) return; int k = m.Items.IndexOf(old); m.Items.RemoveAt(k);
            m.Items.Insert(k, new ToolStripMenuItem(l.Count == 0 ? "고른 탭은 모두 고정이라 닫지 않아요" : "고른 탭 " + l.Count + "개 닫기 (Ctrl+W)", old.Image, (s, e) => View.Try("고른 탭 닫기", () => Close(pane, t, l))) { Enabled = l.Count > 0, ToolTipText = "고정한 탭은 남아요. 이 칸의 탭을 모두 골랐으면 보던 탭 하나는 남겨요.\n닫은 탭은 Ctrl+Shift+T로 되살려요." });
        }
        // 고른 탭 위에서 오른쪽 단추를 뗐을 때. 우리가 메뉴를 띄웠으면 true
        static int Under(TabControl t, IntPtr at, out Point pt) { long v = at.ToInt64(); pt = new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF)); int i = 0; while (i < t.TabCount && !t.GetTabRect(i).Contains(pt)) i++; return i < t.TabCount ? i : -1; }
        // 본체가 고정 탭을 알아보게, 효과 덮개 앞으로 목록을 꺼낸다
        static void Front(TabPage p) { var h = Live.HostOf(p); if (h != null && p.Controls[0] != h) h.BringToFront(); }
        public static void Middle(TabControl t, IntPtr at) { Point pt; int i = Under(t, at, out pt); if (i >= 0 && Pinned(t.TabPages[i])) Front(t.TabPages[i]); }
        public static bool Menu(Control pane, TabControl t, IntPtr at)
        {
            if (!on) return false; Point pt; int i = Under(t, at, out pt); if (i < 0 || Count(t, t.TabPages[i]) == 0) return false;
            View.Set(pane, "dragTab", null); t.Capture = false; t.SelectedIndex = i; Front(t.TabPages[i]); var m = (ContextMenuStrip)View.Call(pane, "BuildTabMenu", i); m.ShowItemToolTips = true; Fix(m, pane, t, t.TabPages[i]); Guard(m); Menus.Last = m; m.Show(t, pt); return true;
        }
        // 메뉴를 연 채 칸칸을 끄면 본체의 메뉴 정리가 사라진 창을 불러 오류가 났다 → 창보다 먼저 닫는다
        public static void Guard(ContextMenuStrip m) { FormClosingEventHandler bye = (s, e) => m.Close(); View.Main.FormClosing += bye; m.Closed += (s, e) => View.Main.FormClosing -= bye; }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x100 || (int)(m.WParam.ToInt64() & 0xFFFF) != 0x57 || Control.ModifierKeys != Keys.Control || !testing && Form.ActiveForm != View.Main) return false;
            try
            {
                var pane = (Control)(View.Call(View.Main, "PaneOf", m.HWnd) ?? View.Get(View.Main, "activePane")); var t = (TabControl)View.Get(pane, "Tabs"); var l = Group(pane, t, t.SelectedTab); if (l == null) return Pinned(t.SelectedTab);      // 고정 탭 하나: 본체도 안 닫지만, 탭 바꾸기 효과가 나오는 동안에는 고정인 줄 모르고 닫는다
                Close(pane, t, l); return true;
            }
            catch (Exception e) { View.Log("고른 탭 닫기: " + e); return false; }
        }

        // ── 시험 ── 탭 줄에 진짜 마우스 신호를 보낸다
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        static bool testing;      // 숨은 시험 화면에는 앞에 있는 창이 없다
        public static string TestKey(int pane) { testing = true; try { return Probe.CtrlW(pane); } finally { testing = false; } }
        public static void TestPin(string arg) { var q = arg.Split('|'); var t = At(q[0]); View.Call(Probe.PaneAt(int.Parse(q[0])), "SetTabPinned", t.TabPages.IndexOf(t.TabPages.Cast<TabPage>().First(x => x.Text.Contains(q[1]))), true); }
        public static void TestCover(int pane) { var p = At(pane.ToString()).SelectedTab; var c = p.Controls.Cast<Control>().FirstOrDefault(x => x.Name == "cover"); if (c != null) { c.Dispose(); return; } c = new Panel { Name = "cover", Size = new Size(9, 9) }; p.Controls.Add(c); c.BringToFront(); }      // 숨은 화면에서는 효과가 안 돌아 덮개를 흉내 낸다
        static TabControl At(string pane) { return (TabControl)View.Get(Probe.PaneAt(int.Parse(pane)), "Tabs"); }
        public static void TestMouse(string arg)      // 칸|탭 이름|c·s·- (Ctrl·Shift·그냥)|l·r·m
        {
            var q = arg.Split('|'); var t = At(q[0]); var r = t.GetTabRect(t.TabPages.IndexOf(t.TabPages.Cast<TabPage>().First(x => x.Text.Contains(q[1])))); IntPtr l = (IntPtr)((r.Y + r.Height / 2) << 16 | (r.X + r.Width / 2)); int k = q[2] == "c" ? 8 : q[2] == "s" ? 4 : 0, b = q[3] == "l" ? 0x201 : q[3] == "r" ? 0x204 : 0x207;
            SendMessage(t.Handle, b, (IntPtr)(k | (b == 0x201 ? 1 : b == 0x204 ? 2 : 16)), l); SendMessage(t.Handle, b + 1, (IntPtr)k, l);
        }
        public static string TestTabs(string pane) { var t = At(pane); return string.Join(" ", t.TabPages.Cast<TabPage>().Select(p => (p == t.SelectedTab ? "*" : "") + (Picks(t).Contains(p) ? "+" : "") + p.Text + (p.Text.StartsWith("[고정]") ? "{" + string.Join(",", p.Controls.Cast<Control>().Select(c => c.GetType().Name).ToArray()) + "}" : "")).ToArray()); }
    }
}
