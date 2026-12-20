using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    // 칸마다 보이는 정렬 단추: 지금 기준을 보여 주고, 누르면 기준·방향·적용할 곳을 고른다.
    // 정렬 자체와 저장은 원래 있던 머리글 정렬(Pane.OrderFor / RememberOrder)을 그대로 쓴다.
    internal static class SortText
    {
        private static readonly string[] Short = { L.T("이름"), L.T("날짜"), L.T("종류"), L.T("크기"), L.T("만든 날"), L.T("확장자"), L.T("경로"), L.T("메모") };
        internal static readonly int[] Basic = { 0, 1, 3, 2 };   // 이름 · 수정한 날짜 · 크기 · 종류

        // 기본 네 가지는 열을 숨겨도 정렬할 수 있다. 그 밖의 기준은 그 열이 보일 때만.
        internal static int Shown(int field, int[] columns) { return field <= 3 || columns.Contains(field) ? field : columns[0]; }

        internal static string Button(ListOrder order) { return Short[order.Field] + (order.Descending ? " ▼" : " ▲"); }

        internal static string Direction(int field, bool descending)
        {
            if (field == 0) return descending ? L.T("ㅎ→ㄱ, Z→A") : L.T("ㄱ→ㅎ, A→Z");
            if (field == 1 || field == 4) return descending ? L.T("최근 것 먼저") : L.T("오래된 것 먼저");
            if (field == 3) return descending ? L.T("큰 것 먼저") : L.T("작은 것 먼저");
            return descending ? L.T("거꾸로") : L.T("차례대로");
        }
    }

    public partial class BrowserHost
    {
        // 칸칸이 직접 그리는 목록일 때만 정렬 단추가 통한다(Windows 기본 보기·내 PC는 아님).
        internal bool CanSortRows { get { return UsesFileRows(ParsingName) && !UsesDriveRows(ParsingName, folderLook); } }
    }

    public partial class Pane
    {
        internal Button SortButton;

        private Panel paneBar;
        private Button starButton, addTabButton, backButton, forwardButton;
        private RoundedButton moreButton;
        internal int BarLevel;   // 0 다 보임 · 1 아이콘만 · 2 오른쪽 셋은 [더보기] · 3 뒤·앞도 [더보기]

        // 좁은 칸(4칸 · 560px 등)에서 머리 단추가 잘리지 않게
        internal void FitBar()
        {
            if (paneBar == null) return;
            var sort = (RoundedButton)SortButton;
            var add = (RoundedButton)addTabButton;
            sort.IconOnly = false; sort.Icon = "";
            add.IconOnly = false; add.Icon = null;
            int one = starButton.Width, addWide = Math.Max(one * 56 / 30, add.GetPreferredSize(Size.Empty).Width);   // 글자를 키우면 56px로는 '+ …'
            int sortWide = sort.GetPreferredSize(Size.Empty).Width;
            int width = paneBar.ClientSize.Width, left = number.Width + one * 3 + paneBar.Padding.Horizontal;
            BarLevel = width >= left + sortWide + one * 2 + addWide ? 0 : width >= left + one * 3 ? 1 : width >= left + one ? 2 : 3;
            sort.AutoSize = BarLevel == 0;
            if (BarLevel == 1) { sort.Icon = "sort"; sort.IconOnly = true; sort.Width = one; }
            add.Icon = BarLevel == 1 ? "plus" : null; add.IconOnly = BarLevel == 1;
            add.Width = BarLevel == 0 ? addWide : one;
            sort.Visible = starButton.Visible = add.Visible = BarLevel < 2;
            moreButton.Visible = BarLevel >= 2;
            backButton.Visible = forwardButton.Visible = BarLevel < 3;
            number.Visible = BarLevel < 3 || width >= number.Width + one * 2 + paneBar.Padding.Horizontal;
        }

        private void ShowBarMenu()
        {
            ContextMenuStrip menu = BuildBarMenu();
            menu.Closed += delegate { form.BeginInvoke((MethodInvoker)menu.Dispose); };
            menu.Show(moreButton, new Point(0, moreButton.Height));
        }

        internal ContextMenuStrip BuildBarMenu()
        {
            ContextMenuStrip menu = MainForm.CreateSkinMenu();
            if (BarLevel == 3)
            {
                menu.Items.Add(L.T("뒤로 (Alt+←)"), null, delegate { if (Current != null) Current.Back(); });
                menu.Items.Add(L.T("앞으로 (Alt+→)"), null, delegate { if (Current != null) Current.Forward(); });
            }
            var sorting = new ToolStripMenuItem(L.T("정렬 바꾸기"));
            ContextMenuStrip orders = BuildSortMenu();
            sorting.DropDown = orders;
            menu.Disposed += delegate { orders.Dispose(); };   // 직접 붙인 하위 메뉴는 부모를 버려도 같이 안 버려져요
            menu.Items.Add(sorting);
            menu.Items.Add(L.T("즐겨찾기에 추가 (Ctrl+D)"), null, delegate { form.SetActive(this, true); form.AddFavorite(); });
            menu.Items.Add(L.T("새 탭 (Ctrl+T)"), null, delegate { NewTab(CurrentPath, true); });
            return menu;
        }

        private Button MakeSortButton()
        {
            Button button = MakeBtn(L.T("정렬"), L.T("정렬 기준 바꾸기"), delegate { ShowSortMenu(); }, DockStyle.Right);
            button.Font = ExplorerTheme.UiFont(9f);
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(34, 0);
            return button;
        }

        internal ListOrder ShownOrder(string path)
        {
            ListOrder order = OrderFor(path);
            return new ListOrder(SortText.Shown(order.Field, FileColumns.Active), order.Descending);
        }

        internal void RefreshSortButton()
        {
            if (SortButton == null) return;
            BrowserHost host = Current;
            string text = L.T("정렬"), tip = L.T("정렬 순서를 바꿔요\n파일을 찾기 쉽게 볼 때 눌러요");
            if (host != null && host.CanSortRows)
            {
                ListOrder order = ShownOrder(host.ParsingName);
                text = SortText.Button(order);
                tip = L.F("{0} · {1}{2}\n순서를 바꿔 볼 때 눌러요", FileColumns.Names[order.Field], SortText.Direction(order.Field, order.Descending), (form.SharedSort ? L.T(" (모든 칸)") : ""));
            }
            if (SortButton.Text != text) SortButton.Text = text;
            SortButton.AccessibleName = L.F("정렬: {0}", tip.Replace("\n", ". "));
            if (form.Tip.GetToolTip(SortButton) != tip) form.Tip.SetToolTip(SortButton, tip);
        }

        private void ShowSortMenu()
        {
            ContextMenuStrip menu = BuildSortMenu();
            menu.Closed += delegate { form.BeginInvoke((MethodInvoker)menu.Dispose); };
            menu.Show(SortButton, new Point(0, SortButton.Height));
        }

        internal ContextMenuStrip BuildSortMenu()
        {
            ContextMenuStrip menu = MainForm.CreateSkinMenu();
            BrowserHost host = Current;
            if (host == null || !host.CanSortRows)
            {
                bool windowsLook = host != null && !BrowserHost.IsSkinnedList(Look) && PreviewPanel.IsLocalPath(host.ParsingName);
                SortTitle(menu, windowsLook ? L.T("Windows 보기는 목록 제목을 눌러 정렬해요") : L.T("여기서는 이 단추로 정렬할 수 없어요"));
                if (windowsLook) SortItem(menu, L.T("칸칸 목록 보기로 바꾸기"), false, L.T("칸칸 목록으로 바꿔요.\n이 단추로 정렬하고 싶을 때 써요."),
                    delegate { ChangeLook(FolderLook.Details); RefreshSortButton(); form.SavePaneSettings(); });
                return menu;
            }
            ListOrder now = ShownOrder(host.ParsingName);
            SortTitle(menu, L.T("무엇으로"));
            int[] fields = SortText.Basic.Contains(now.Field) ? SortText.Basic : SortText.Basic.Concat(new[] { now.Field }).ToArray();
            string[] whens = { L.T("이름으로 파일을 찾을 때 써요."), L.T("방금 바꾼 파일을 찾을 때 써요."), L.T("같은 종류끼리 모아 볼 때 써요."), L.T("자리를 많이 쓰는 파일을 볼 때 써요.") };
            foreach (int field in fields)
            {
                int picked = field;
                SortItem(menu, FileColumns.Names[field], field == now.Field,
                    L.F("{0} 순서로 세워요.\n{1}", FileColumns.Names[field], (field < 4 ? whens[field] : L.T("지금 고른 기준이에요."))),
                    delegate { ChooseOrder(new ListOrder(picked, now.Descending)); });
            }
            menu.Items.Add(new ToolStripSeparator());
            SortTitle(menu, L.T("어느 쪽부터"));
            foreach (bool down in new[] { false, true })
            {
                bool picked = down;
                SortItem(menu, (down ? L.T("내림차순 ▼  ") : L.T("오름차순 ▲  ")) + SortText.Direction(now.Field, down), down == now.Descending,
                    L.F("{0} 순서예요.\n위아래를 뒤집고 싶을 때 써요.", SortText.Direction(now.Field, down)),
                    delegate { ChooseOrder(new ListOrder(now.Field, picked)); });
            }
            menu.Items.Add(new ToolStripSeparator());
            SortTitle(menu, L.T("어느 칸에"));
            SortItem(menu, L.T("이 칸만"), !form.SharedSort, L.T("칸마다 다른 순서로 봐요.\n칸 쓰임이 서로 다를 때 써요."), delegate { ChooseScope(false); });
            SortItem(menu, L.T("모든 칸 똑같이"), form.SharedSort, L.T("모든 칸을 같은 순서로 봐요.\n칸끼리 파일을 비교할 때 써요."), delegate { ChooseScope(true); });
            return menu;
        }

        private static void SortTitle(ContextMenuStrip menu, string text)
        {
            menu.Items.Add(new ToolStripMenuItem(text) { Enabled = false });
        }

        private static void SortItem(ContextMenuStrip menu, string text, bool chosen, string tip, EventHandler click)
        {
            menu.Items.Add(new ToolStripMenuItem(text, null, click) { Checked = chosen, ToolTipText = tip });
        }

        private void ChooseOrder(ListOrder order)
        {
            BrowserHost host = Current;
            if (host == null) return;
            RememberOrder(host.ParsingName, order);
            host.SyncListSettings();
            form.SavePaneSettings();
        }

        private void ChooseScope(bool all)
        {
            BrowserHost host = Current;
            if (host == null || all == form.SharedSort) return;
            ListOrder shown = ShownOrder(host.ParsingName);
            form.SetSharedSort(all, this);
            // "이 칸만"으로 돌아올 때 보고 있던 칸은 순서가 튀지 않게 그대로 둔다(다른 칸은 각자 순서로).
            if (!all) { RememberOrder(host.ParsingName, shown); host.SyncListSettings(); }
            form.SavePaneSettings();
        }
    }
}
