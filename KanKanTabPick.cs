// 탭 여러 개 고르기(Shift·Ctrl+클릭) · 함께 옮기기 · '고정 탭 빼고 전부 닫기' (v1.3)
// 소스판(KanKan.exe)과 설치판 추가 모듈(KanKanPlus.dll)이 이 파일 하나를 같이 써요. 칸 안쪽 일은 Host가 대신 해 줘요.
// C# 5 (.NET Framework 4 csc) 로 빌드해요.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KanKanTabs
{
    internal sealed class Host   // 칸 하나
    {
        public Control Pane, Badge;            // Badge = 칸 번호표
        public TabControl Tabs;
        public ToolTip Tip;
        public Func<int> Number;               // 1부터
        public Func<int, bool> IsPinned;
        public Action<int> CloseOthers;        // 이 탭과 고정 탭만 남기고 닫기
        public Action<TabPage, int> MoveHere;  // 다른 칸·다른 자리의 탭을 이 칸 index 로
        public Action<string> Status;
        public Func<Color> Ink;                // 지금 스킨의 글자색 (고른 탭 테두리)
        public Func<string, string> T = s => s;
        // 아래 셋은 메뉴를 고칠 수 없는 설치판 추가 모듈만 씀: 오른쪽 클릭을 가로채 메뉴에 항목을 더해 보여 줌
        public Func<int, ContextMenuStrip> TabMenu;
        public Func<ContextMenuStrip> PaneMenu;
        public Control Bar;
    }

    internal static class TabPick
    {
        internal const string CloseText = "고정 탭 빼고 전부 닫기";
        internal const string CloseTip = "탭이 쌓였을 때 써요. 고정한 탭만 남아요.\n고정한 탭이 없으면 지금 보는 탭 하나는 남겨요.\n닫은 탭은 Ctrl+Shift+T로 되살려요.";
        internal const string MoveText = "선택한 탭 {0}개 옮기기";
        internal const string MoveTip = "Shift·Ctrl+클릭으로 고른 탭을 한 번에 옮겨요. 고른 탭을 끌어 놓아도 돼요.";
        internal const string ToPane = "{0}번 칸으로";
        internal const string ToFront = "이 칸 맨 앞으로";
        internal const string ToBack = "이 칸 맨 뒤로";
        internal const string TabHint = "여러 탭 함께 옮기기: Shift+클릭 = 처음~끝 · Ctrl+클릭 = 하나씩";
        internal const string BadgeHint = "오른쪽 클릭: 고정 탭 빼고 전부 닫기";
        internal const string Picking = "  탭 {0}개 선택 · 끌어 놓거나 오른쪽 클릭으로 함께 옮겨요 · 그냥 누르면 풀려요";

        internal const int Shade = 24;   // 고른 탭 옅은 바탕의 진하기(글자색 24/255 · 모든 스킨에서 글씨 대비 4.5 이상)
        internal static readonly List<Host> Hosts = new List<Host>();
        private static readonly HashSet<TabPage> picked = new HashSet<TabPage>();   // 늘 한 칸의 탭들, 2개 이상일 때만
        private static List<TabPage> dragGroup;   // 고른 탭을 누른 순간의 묶음 (끌어 놓으면 이대로 옮김)
        internal static ContextMenuStrip LastMenu;

        internal static Host Attach(Host h)
        {
            Hosts.RemoveAll(x => x.Pane.IsDisposed);
            Hosts.Add(h);
            new Strip(h);
            h.Tabs.SelectedIndexChanged += delegate
            {
                if (picked.Any(p => p.Parent == h.Tabs) && !picked.Contains(h.Tabs.SelectedTab)) Clear();
            };
            h.Tabs.ControlRemoved += delegate
            {
                // 고른 탭을 닫아 1개만 남으면 표시를 지움 (닫기가 끝난 뒤에 확인)
                if (picked.Count > 0 && h.Tabs.IsHandleCreated) h.Tabs.BeginInvoke((MethodInvoker)delegate { if (picked.Count > 0) Changed(); });
            };
            h.Tabs.DragDrop += delegate(object sender, DragEventArgs e) { Dropped(h, e); };   // 원래 처리(끈 탭 하나 옮기기) 뒤에 돌아요
            TabPage hover = null;
            h.Tabs.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                int i = e.Button == MouseButtons.None ? At(h.Tabs, e.Location) : -1;
                TabPage page = i >= 0 ? h.Tabs.TabPages[i] : null;
                if (page == hover) return;
                hover = page;
                if (page != null && h.Tabs.TabCount > 1) h.Tip.SetToolTip(h.Tabs, page.ToolTipText + "\n" + h.T(TabHint));
            };
            h.Tabs.MouseLeave += delegate { hover = null; };
            h.Badge.MouseEnter += delegate
            {
                string hint = h.T(BadgeHint), old = h.Tip.GetToolTip(h.Badge);
                if (!old.Contains(hint)) h.Tip.SetToolTip(h.Badge, old + "\n" + hint);
            };
            if (h.PaneMenu != null) { new Head(h, h.Badge); new Head(h, h.Bar); }
            return h;
        }

        // ── 고르기 ──
        internal static List<TabPage> Picked(TabControl tabs)
        {
            return tabs.TabPages.Cast<TabPage>().Where(picked.Contains).ToList();
        }

        internal static void Clear()
        {
            if (picked.Count == 0) return;
            picked.Clear();
            Changed();
        }

        private static void Changed()
        {
            picked.RemoveWhere(p => p.IsDisposed);
            if (picked.Count < 2) picked.Clear();
            Hosts.RemoveAll(x => x.Pane.IsDisposed);
            foreach (Host h in Hosts) h.Tabs.Invalidate();
            Host owner = Hosts.FirstOrDefault(x => Picked(x.Tabs).Count > 0);
            if (Hosts.Count > 0)
                (owner ?? Hosts[0]).Status(owner == null ? "" : String.Format(owner.T(Picking), picked.Count));
        }

        private static void Choose(Host h, int index, bool ctrl, bool shift)
        {
            TabControl tabs = h.Tabs;
            TabPage page = tabs.TabPages[index], shown = tabs.SelectedTab;
            picked.RemoveWhere(p => p.Parent != tabs);          // 다른 칸에서 고른 것은 버림
            if (picked.Count == 0 && shown != null) picked.Add(shown);
            if (shift)
            {
                if (!ctrl) picked.Clear();
                int from = Math.Max(0, tabs.SelectedIndex);
                for (int i = Math.Min(from, index); i <= Math.Max(from, index); i++) picked.Add(tabs.TabPages[i]);
            }
            else if (!picked.Remove(page)) picked.Add(page);
            else if (page == shown)                              // 엑셀처럼: 보던 탭을 빼면 고른 다른 탭을 보여 줌
            {
                TabPage other = Picked(tabs).FirstOrDefault();
                if (other != null) tabs.SelectedTab = other;
            }
            Changed();
        }

        // ── 옮기기 ──
        // group 을 순서 그대로 붙여서, 나머지 탭 at 개 뒤에 놓음
        private static void Gather(Host target, List<TabPage> group, int at, TabPage show)
        {
            var order = target.Tabs.TabPages.Cast<TabPage>().Where(p => !group.Contains(p)).ToList();
            order.InsertRange(Math.Max(0, Math.Min(at, order.Count)), group);
            for (int i = 0; i < order.Count; i++)
                if (i >= target.Tabs.TabCount || target.Tabs.TabPages[i] != order[i]) target.MoveHere(order[i], i);
            picked.Clear();
            foreach (TabPage p in group) picked.Add(p);
            target.Tabs.SelectedTab = show;
            Changed();
        }

        private static void Dropped(Host target, DragEventArgs e)
        {
            var group = dragGroup;
            dragGroup = null;
            var page = e.Data == null ? null : e.Data.GetData(typeof(TabPage).FullName, false) as TabPage;
            if (group == null || page == null || !group.Contains(page) || page.Parent != target.Tabs) return;
            int before = target.Tabs.TabPages.Cast<TabPage>().TakeWhile(p => p != page).Count(p => !group.Contains(p));
            Gather(target, group, before, page);
        }

        private static void MoveGroup(Host from, Host to, bool front)
        {
            var group = Picked(from.Tabs);
            if (group.Count < 2) return;
            TabPage show = group.Contains(from.Tabs.SelectedTab) ? from.Tabs.SelectedTab : group[0];
            Gather(to, group, front ? 0 : to.Tabs.TabCount, show);
        }

        // ── 메뉴 ──
        internal static ToolStripMenuItem CloseItem(Host h)
        {
            int free = Enumerable.Range(0, h.Tabs.TabCount).Count(i => !h.IsPinned(i));
            bool anyPinned = free < h.Tabs.TabCount;
            var item = new ToolStripMenuItem(h.T(CloseText)) { ToolTipText = h.T(CloseTip), Enabled = anyPinned ? free > 0 : free > 1 };
            item.Click += delegate
            {
                int keep = h.Tabs.SelectedIndex;
                if (!h.IsPinned(keep))
                    for (int i = 0; i < h.Tabs.TabCount; i++) if (h.IsPinned(i)) { keep = i; break; }
                Clear();
                h.CloseOthers(keep);
            };
            return item;
        }

        // 고른 탭이 2개 이상이고 그중 하나를 오른쪽 클릭했을 때만. 아니면 null
        private static ToolStripMenuItem MoveItem(Host h, int index)
        {
            var group = Picked(h.Tabs);
            if (group.Count < 2 || index < 0 || index >= h.Tabs.TabCount || !group.Contains(h.Tabs.TabPages[index])) return null;
            var item = new ToolStripMenuItem(String.Format(h.T(MoveText), group.Count)) { ToolTipText = h.T(MoveTip) };
            var form = h.Pane.FindForm();
            foreach (Host other in Hosts.Where(x => x != h && !x.Pane.IsDisposed && x.Pane.Visible && x.Pane.FindForm() == form).OrderBy(x => x.Number()))
            {
                Host to = other;
                item.DropDownItems.Add(String.Format(h.T(ToPane), to.Number()), null, delegate { MoveGroup(h, to, false); });
            }
            item.DropDownItems.Add(h.T(ToFront), null, delegate { MoveGroup(h, h, true); });
            item.DropDownItems.Add(h.T(ToBack), null, delegate { MoveGroup(h, h, false); });
            return item;
        }

        internal static void AddTabItems(ContextMenuStrip menu, Host h, int index, int at)
        {
            at = Math.Min(at, menu.Items.Count);
            menu.Items.Insert(at, CloseItem(h));
            var move = MoveItem(h, index);
            if (move != null) menu.Items.Insert(at + 1, move);
        }

        private static int At(TabControl tabs, Point pt)
        {
            for (int i = 0; i < tabs.TabCount; i++) if (tabs.GetTabRect(i).Contains(pt)) return i;
            return -1;
        }

        private static Point PointOf(IntPtr l)
        {
            long v = l.ToInt64();
            return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        }

        private static void Show(Control at, ContextMenuStrip menu, Point pt)
        {
            at.Capture = false;   // 뗌을 먹었으니 잡고 있던 마우스를 놓아 줌
            LastMenu = menu;
            menu.Show(at, pt);
        }

        private class Hook : NativeWindow
        {
            protected Hook(Control c)
            {
                if (c.IsHandleCreated) AssignHandle(c.Handle);
                c.HandleCreated += delegate { if (Handle == IntPtr.Zero) AssignHandle(c.Handle); };
                c.HandleDestroyed += delegate { ReleaseHandle(); };
            }
        }

        // 탭 줄: Shift·Ctrl+클릭, 고른 탭 끌기 준비, 고른 표시 그리기
        private sealed class Strip : Hook
        {
            private readonly Host h;
            private Point down;
            private bool eating;

            internal Strip(Host host) : base(host.Tabs) { h = host; }

            protected override void WndProc(ref Message m)
            {
                const int Move = 0x200, LDown = 0x201, LUp = 0x202, LDouble = 0x203, RDown = 0x204, RUp = 0x205, Paint = 0x0F, Print = 0x317, CaptureLost = 0x215;
                // 탭 줄 밖에서 떼면 LUp이 안 옴 → 왼쪽 단추가 이미 떼진 움직임이나 잡기 풀림에서 먹기를 끝냄
                if (eating && (m.Msg == CaptureLost || (m.Msg == Move && (m.WParam.ToInt64() & 1) == 0))) eating = false;
                if (m.Msg == LDown || m.Msg == LDouble)
                {
                    Point pt = PointOf(m.LParam);
                    int i = At(h.Tabs, pt);
                    long keys = m.WParam.ToInt64();
                    bool shift = (keys & 4) != 0, ctrl = (keys & 8) != 0;
                    dragGroup = null;
                    eating = i >= 0 && (shift || ctrl);
                    if (eating) { Choose(h, i, ctrl, shift); return; }   // 보던 탭은 그대로, 복제(더블클릭)도 안 함
                    if (i >= 0)
                    {
                        if (picked.Contains(h.Tabs.TabPages[i])) { dragGroup = Picked(h.Tabs); down = pt; }
                        else Clear();
                    }
                }
                else if (eating && (m.Msg == Move || m.Msg == LUp))
                {
                    if (m.Msg == LUp) eating = false;
                    return;
                }
                else if (m.Msg == LUp && dragGroup != null)
                {
                    Point pt = PointOf(m.LParam);
                    Size drag = SystemInformation.DragSize;
                    if (Math.Abs(pt.X - down.X) <= drag.Width && Math.Abs(pt.Y - down.Y) <= drag.Height) { dragGroup = null; Clear(); }   // 끌지 않고 그냥 누름
                }
                else if (m.Msg == RDown)
                {
                    int i = At(h.Tabs, PointOf(m.LParam));
                    if (i >= 0 && !picked.Contains(h.Tabs.TabPages[i])) Clear();
                }
                else if (m.Msg == RUp && h.TabMenu != null)
                {
                    Point pt = PointOf(m.LParam);
                    int i = At(h.Tabs, pt);
                    if (i >= 0)
                    {
                        h.Tabs.SelectedIndex = i;
                        ContextMenuStrip menu = h.TabMenu(i);
                        AddTabItems(menu, h, i, 4);   // '다른 탭 닫기' 바로 아래
                        Show(h.Tabs, menu, pt);
                        return;
                    }
                }
                base.WndProc(ref m);
                if (picked.Count == 0) return;
                if (m.Msg == Paint) using (Graphics g = Graphics.FromHwnd(Handle)) Mark(g);
                else if (m.Msg == Print && m.WParam != IntPtr.Zero) using (Graphics g = Graphics.FromHdc(m.WParam)) Mark(g);
            }

            // 고른 탭: 글자색 테두리 + 옅은 바탕. 글자색을 쓰므로 어느 스킨에서도 보임
            private void Mark(Graphics g)
            {
                Color ink = SystemInformation.HighContrast ? SystemColors.Highlight : h.Ink();
                using (var fill = new SolidBrush(Color.FromArgb(Shade, ink)))
                using (var edge = new Pen(ink, 2))
                    for (int i = 0; i < h.Tabs.TabCount; i++)
                    {
                        if (!picked.Contains(h.Tabs.TabPages[i])) continue;
                        Rectangle r = h.Tabs.GetTabRect(i);
                        g.FillRectangle(fill, r);
                        g.DrawRectangle(edge, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                    }
            }
        }

        // 설치판: 칸 번호표·칸 머리 빈 곳의 오른쪽 클릭 메뉴에 '고정 탭 빼고 전부 닫기'
        private sealed class Head : Hook
        {
            private readonly Host h;
            private readonly Control at;

            internal Head(Host host, Control control) : base(control) { h = host; at = control; }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg != 0x205) { base.WndProc(ref m); return; }
                ContextMenuStrip menu = h.PaneMenu();
                menu.Items.Add(CloseItem(h));
                Show(at, menu, PointOf(m.LParam));
            }
        }
    }
}
