// v1.9.8 'A안 4칸 대시보드'.
// 새 배치(KanKanDashboard.cs)가 켜지면 같이 켜져요:
//  · 접히는 서랍(Ctrl+B · 접으면 아이콘 줄만) · 2×2 4칸(처음 켜면 기본 4칸, 고른 칸 수는 그대로 둠) · 칸마다 색 띠
//  · 윗줄 '미리보기 [왼][오][아래][접기]' · 미리보기 아래 [열기][★ 고정][경로 복사] · 상태 줄 오른쪽 단축키 안내
//  · [설정] ▸ 4칸 스킨 4종·어두운 화면 · '화면 꾸미기'(윗줄·서랍의 기능을 끌어서 옮기기/빼기 · 기본값·저장·취소)
// C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    public partial class MainForm
    {
        internal bool dashA;                 // 4칸 대시보드가 켜져 있음 (추가 모듈의 '칸 색'이 이 값을 봄)
        internal bool DashRail;              // 서랍을 접어 아이콘만 보임
        internal int DashCfgVersion;         // 화면 꾸미기 값이 바뀔 때마다 +1 (서랍이 다시 그림)
        private int dashWideWidth;           // 서랍을 접기 전 너비
        private ToolStripButton dashDrawerButton;
        private ToolStripLabel dashPreviewLabel;
        private readonly List<ToolStripButton> dashSpotButtons = new List<ToolStripButton>();
        private ToolStripStatusLabel dashHint;
        private FlowLayoutPanel dashActions;
        private ToolStripItem[] dashAItems;   // 이 파일이 만든 윗줄 항목(새 배치를 끌 때 예전 줄로 옮기지 않음)

        internal const string DashTopDefault = "drawer,panes,layout,look,preview,|,search,today,trash,more";
        internal const string DashSideDefault = "fav,places,drives,tree";
        internal List<string> DashTop = DashTopDefault.Split(',').ToList();
        internal List<string> DashSide = DashSideDefault.Split(',').ToList();

        // 꾸미기 창에 보일 이름 · 어디에 둘 수 있는지(t=윗줄, s=서랍)
        internal static readonly string[][] DashFeatures =
        {
            new[] { "drawer", "서랍 접기 단추", "t" },
            new[] { "panes", "칸 수 (1·2·4칸)", "t" },
            new[] { "layout", "칸 배치 고르기", "t" },
            new[] { "look", "보기 방식", "t" },
            new[] { "preview", "미리보기 자리 (왼·오·아래·접기)", "ts" },
            new[] { "search", "전체 검색", "ts" },
            new[] { "today", "오늘 판", "ts" },
            new[] { "trash", "휴지통", "ts" },
            new[] { "more", "더보기", "t" },
            new[] { "|", "──── 여기부터 오른쪽 끝 ────", "t" },
            new[] { "fav", "즐겨찾기", "s" },
            new[] { "places", "자주 쓰는 폴더 (바탕화면·다운로드…)", "s" },
            new[] { "drives", "드라이브와 남은 공간", "s" },
            new[] { "tree", "폴더 나무 펼치기", "s" },
        };

        internal static string DashName(string key)
        {
            foreach (string[] f in DashFeatures) if (f[0] == key) return L.T(f[1]);
            return key;
        }

        internal static bool DashAllowed(string key, char zone)
        {
            foreach (string[] f in DashFeatures) if (f[0] == key) return f[2].IndexOf(zone) >= 0;
            return false;
        }

        internal bool DashSideHas(string key) { return !dashA || DashSide.Contains(key); }

        // 저장 값 읽기(알 수 없는 이름·자리에 못 두는 이름은 버림 · '|'는 윗줄에 꼭 하나)
        internal static List<string> DashParse(string text, char zone)
        {
            var list = new List<string>();
            foreach (string part in (text ?? "").Split(','))
            {
                string k = part.Trim();
                if (k.Length > 0 && DashAllowed(k, zone) && !list.Contains(k)) list.Add(k);
            }
            if (zone == 't' && !list.Contains("|")) list.Add("|");
            return list;
        }

        private void DashLoad(Dictionary<string, string> kv)
        {
            string v;
            DashRail = kv.TryGetValue("dashRail", out v) && v == "1";
            if (kv.TryGetValue("dashTop", out v)) DashTop = DashParse(v, 't');
            if (kv.TryGetValue("dashSide", out v)) DashSide = DashParse(v, 's');
            DashSide.RemoveAll(k => DashTop.Contains(k));   // 한 기능은 한 자리에만
        }

        private void DashSave(List<string> l)
        {
            l.Add("dashRail=" + (DashRail ? "1" : "0"));
            l.Add("dashTop=" + String.Join(",", DashTop));
            l.Add("dashSide=" + String.Join(",", DashSide));
        }

        // 새 배치를 켤 때(DashOn 끝)
        private void DashAOn()
        {
            if (dashAItems == null) DashABuild();
            dashA = true;
            if (!mainStatus.Items.Contains(dashHint)) mainStatus.Items.Add(dashHint);
            dashHint.Visible = true;
            DashArrange();
            DashApplyRail(false);
            foreach (Pane p in panes) if (p != null) p.SetActiveLook(p == Active);
            DashActionsSync();
            DashPreviewOrder();
        }

        // 새 배치를 끌 때(DashOff 처음)
        private void DashAOff()
        {
            dashA = false;
            DashPreviewOrderUndo();
            if (DashRail) { sidebar.Width = DashWideWidth(); }
            if (dashHint != null) dashHint.Visible = false;
            foreach (ToolStripItem item in new ToolStripItem[] { layoutPicker, lookButton, searchButton, moreButton, todayButton }) item.Available = true;
            foreach (ToolStripButton b in dashPaneButtons) b.Available = true;
            DashActionsSync();
        }

        private int DashWideWidth()
        {
            int w = dashWideWidth >= 160 ? dashWideWidth : sidebarWidth >= 160 ? sidebarWidth : 240;
            return Math.Min(w, Math.Max(160, Width - 400));
        }

        private void DashABuild()
        {
            dashDrawerButton = new HoverToolButton(L.T("서랍")) { Padding = new Padding(6, 2, 6, 2), CheckOnClick = false };
            dashDrawerButton.ToolTipText = L.T("왼쪽 서랍(즐겨찾기·드라이브)을 접어 아이콘만 남기거나 다시 펼쳐요. 단축키 Ctrl+B");
            dashDrawerButton.Click += delegate { ToggleDrawer(); };
            dashPreviewLabel = new ToolStripLabel(L.T("미리보기")) { ForeColor = ExplorerTheme.MutedText, Padding = new Padding(6, 0, 0, 0) };
            dashPreviewLabel.ToolTipText = L.T("파일을 한 번 누르면 내용을 보여 주는 칸을 어디에 둘지 골라요.");
            foreach (string[] s in new[] { new[] { "left", "왼쪽", "미리보기를 파일 칸 왼쪽에 붙여요." }, new[] { "right", "오른쪽", "미리보기를 파일 칸 오른쪽에 붙여요." },
                new[] { "bottom", "아래", "미리보기를 파일 칸 아래에 넓게 붙여요." }, new[] { "off", "접기", "미리보기를 닫아 파일 칸을 넓게 써요. 다시 [왼쪽]·[오른쪽]·[아래]를 누르면 열려요. (F7)" } })
            {
                string spot = s[0];
                var b = new HoverToolButton(L.T(s[1])) { Padding = new Padding(4, 2, 4, 2), Tag = spot, ToolTipText = L.T(s[2]) };
                b.Click += delegate { DashPreviewSpot(spot); };
                dashSpotButtons.Add(b);
            }
            dashHint = new ToolStripStatusLabel(L.T("Tab 다음 칸 · Ctrl+B 서랍 · Ctrl+Z 되돌리기")) { ForeColor = ExplorerTheme.MutedText, Padding = new Padding(8, 3, 8, 3) };
            dashHint.ToolTipText = L.T("파일 목록에서 Tab을 누르면 다음 칸으로, Ctrl+B는 서랍 접기/펴기, Ctrl+Z는 방금 한 파일 작업 되돌리기예요.");
            var mine = new List<ToolStripItem> { dashDrawerButton, dashPreviewLabel };
            mine.AddRange(dashSpotButtons);
            dashAItems = mine.ToArray();
            dashOwn = dashOwn.Concat(dashAItems).ToArray();

            // 설정 메뉴: 4칸 스킨 · 어두운 화면 · 화면 꾸미기
            dashGear.DropDownOpening += delegate { DashGearItems(); };

            // 미리보기 아래 [열기][★ 고정][경로 복사]
            dashActions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, 6, 0, 0), Visible = false, Name = "dashActions" };
            dashActions.Controls.Add(DashActionButton(L.T("열기"), "open", L.T("이 파일을 연결된 프로그램으로 열어요. (Enter와 같아요)"), delegate { string f = preview.ShownFile; if (f != null) FileLauncher.Open(this, f); }));
            dashActions.Controls.Add(DashActionButton(L.T("★ 고정"), null, L.T("이 파일이 있는 폴더를 왼쪽 서랍의 즐겨찾기에 고정해요."), delegate
            {
                string f = preview.ShownFile;
                if (f != null) AddFavoritePath(Path.GetDirectoryName(f));
            }));
            dashActions.Controls.Add(DashActionButton(L.T("경로 복사"), null, L.T("이 파일의 전체 경로를 복사해요. 메일·메신저에 붙여 넣을 때 써요."), delegate
            {
                string f = preview.ShownFile;
                if (f == null) return;
                try { Clipboard.SetText(f); status.Text = L.F("  경로를 복사했어요: {0}", f); }
                catch (System.Runtime.InteropServices.ExternalException) { status.Text = L.T("  클립보드를 쓸 수 없어요. 잠시 뒤 다시 눌러 주세요."); }
            }));
            preview.Controls.Add(dashActions);
            preview.FileChanged += DashActionsSync;
        }

        private RoundedButton DashActionButton(string text, string icon, string tip, Action click)
        {
            var b = new RoundedButton { Text = text, AccessibleName = text, Icon = icon, IconOnly = false, Kind = Kind.Quiet, Font = ExplorerTheme.UiFont(9f), Margin = new Padding(0, 0, 6, 0) };
            int k = (int)Math.Round(Math.Max(1f, ExplorerTheme.Zoom) * 30);
            b.Size = new Size(TextRenderer.MeasureText(text, b.Font).Width + (icon != null ? 44 : 26), k);
            b.Click += delegate { click(); };
            Tip.SetToolTip(b, tip);
            return b;
        }

        internal void DashActionsSync()
        {
            if (dashActions == null) return;
            bool hasFile = preview.ShownFile != null;
            foreach (Control button in dashActions.Controls) button.Enabled = hasFile;
            dashActions.Visible = dashA && (PaneCount == 4 || hasFile);
        }

        // 시안처럼 서랍이 맨 왼쪽 끝, 미리보기는 서랍과 파일 칸 사이(왼쪽)·파일 칸 아래(아래)에 오게 붙는 차례를 바꿈
        private int[] dashPreviewIdx;
        private void DashPreviewOrder()
        {
            if (!dashA || previewHost.Parent != this || sidebar.Parent != this || treeSplit.Parent != this) return;
            int side = Math.Min(Controls.GetChildIndex(sidebar), Controls.GetChildIndex(treeSplit));
            int host = Controls.GetChildIndex(previewHost), split = Controls.GetChildIndex(previewSplit);
            if (host < side && split < side) return;   // 이미 서랍 다음에 붙음
            if (dashPreviewIdx == null) dashPreviewIdx = new[] { host, split };
            Controls.SetChildIndex(previewHost, side);
            Controls.SetChildIndex(previewSplit, side);
        }

        private void DashPreviewOrderUndo()
        {
            if (dashPreviewIdx == null) return;
            if (previewSplit.Parent == this) Controls.SetChildIndex(previewSplit, Math.Min(dashPreviewIdx[1], Controls.Count - 1));
            if (previewHost.Parent == this) Controls.SetChildIndex(previewHost, Math.Min(dashPreviewIdx[0], Controls.Count - 1));
            dashPreviewIdx = null;
        }

        // 미리보기 자리 단추
        private void DashPreviewSpot(string spot)
        {
            if (spot == "off")
            {
                if (showPreview) TogglePreview();
            }
            else
            {
                previewSpotExplicit = true;
                if (previewSpot != spot) PlacePreview(spot);
                if (!showPreview) TogglePreview();
                SyncPreviewSpotButton();
                DashPreviewOrder();
            }
            DashSpotSync();
        }

        private void DashSpotSync()
        {
            foreach (ToolStripButton b in dashSpotButtons)
            {
                string s = (string)b.Tag;
                b.Checked = s == "off" ? !showPreview : showPreview && previewSpot == s;
            }
            if (dashDrawerButton != null)
            {
                dashDrawerButton.Checked = !DashRail;
                dashDrawerButton.Text = DashRail ? L.T("서랍 펴기") : L.T("서랍 접기");
            }
        }

        // 윗줄 순서대로 다시 놓기 (꾸미기 창에서 저장했을 때·켤 때)
        private void DashArrange()
        {
            if (!dashA) return;
            var groups = new Dictionary<string, ToolStripItem[]>();
            var panesGroup = new List<ToolStripItem>(dashPaneButtons.Cast<ToolStripItem>());
            groups["drawer"] = new ToolStripItem[] { dashDrawerButton };
            groups["panes"] = panesGroup.ToArray();
            groups["layout"] = new ToolStripItem[] { layoutPicker };
            groups["look"] = new ToolStripItem[] { lookButton };
            groups["preview"] = new ToolStripItem[] { dashPreviewLabel }.Concat(dashSpotButtons.Cast<ToolStripItem>()).ToArray();
            groups["search"] = new ToolStripItem[] { searchButton };
            groups["today"] = new ToolStripItem[] { todayButton };
            ToolStripButton trash = optionalButtons.FirstOrDefault(b => L.Ko(b.Text) == "휴지통");
            groups["trash"] = trash != null ? new ToolStripItem[] { trash } : new ToolStripItem[0];
            groups["more"] = new ToolStripItem[] { moreButton };

            dashBar.SuspendLayout();
            try
            {
                foreach (var g in groups.Values) foreach (ToolStripItem item in g) if (item.Owner == dashBar) dashBar.Items.Remove(item);
                int cut = DashTop.IndexOf("|");
                if (cut < 0) cut = DashTop.Count;
                var left = DashTop.Take(cut).Where(groups.ContainsKey).ToList();
                var right = DashTop.Skip(cut + 1).Where(groups.ContainsKey).ToList();
                int at = 2;   // 이름(칸칸)·가는 줄 다음
                foreach (string k in left)
                    foreach (ToolStripItem item in groups[k]) { item.Alignment = ToolStripItemAlignment.Left; item.Available = true; dashBar.Items.Insert(Math.Min(at++, dashBar.Items.Count), item); }
                // 오른쪽 정렬은 먼저 놓은 것이 맨 오른쪽 → [설정] 바로 뒤에 오른쪽 끝부터 차례로
                int gear = dashBar.Items.IndexOf(dashGear);
                int rat = gear + 1;
                for (int i = right.Count - 1; i >= 0; i--)
                {
                    ToolStripItem[] g = groups[right[i]];
                    for (int j = g.Length - 1; j >= 0; j--) { g[j].Alignment = ToolStripItemAlignment.Right; g[j].Available = true; dashBar.Items.Insert(Math.Min(rat++, dashBar.Items.Count), g[j]); }
                }
                // 안 쓰는 것·서랍으로 옮긴 것은 윗줄에서 숨김(새 배치를 끄면 예전 줄로 돌아감)
                foreach (var pair in groups)
                    if (!left.Contains(pair.Key) && !right.Contains(pair.Key))
                        foreach (ToolStripItem item in pair.Value) { item.Available = false; if (item.Owner != dashBar) dashBar.Items.Add(item); }
            }
            finally { dashBar.ResumeLayout(true); }
            DashSpotSync();
            DashCfgVersion++;
            if (dashNav != null) dashNav.RefreshIfChanged();
        }

        // DashSync(0.8초마다)이 윗줄에 꼭 보이게 하던 단추도 꾸미기 값을 따름
        internal bool DashTopWants(string key) { return !dashA || DashTop.Contains(key); }

        // ── 서랍 접기(Ctrl+B) ──
        internal void ToggleDrawer()
        {
            if (!dashA) return;
            if (!showTree) { showTree = true; DashRail = false; SyncSidebar(); }   // 서랍을 아예 숨겼으면(F9) 펼쳐서 보여 줌
            else DashRail = !DashRail;
            DashApplyRail(true);
            status.Text = DashRail ? L.T("  서랍을 접었어요. 아이콘에 마우스를 올리면 이름이 보여요. 다시 펴려면 Ctrl+B") : L.T("  서랍을 폈어요. 다시 접으려면 Ctrl+B");
        }

        private void DashApplyRail(bool animate)
        {
            if (!dashA) return;
            int rail = (int)Math.Round(52 * DeviceDpi / 96f);
            if (DashRail)
            {
                if (sidebar.Width > rail + 20) dashWideWidth = sidebar.Width;
                DashSlide(rail, animate);
            }
            else if (sidebar.Width < 160) DashSlide(DashWideWidth(), animate);
            DashSyncSide();
            DashSpotSync();
            DashCfgVersion++;
            dashNav.RefreshIfChanged();
            dashNav.Invalidate();
        }

        // 가벼운 움직임: 0.15초 동안 너비가 스르륵 (움직임 줄이기 설정이면 바로)
        private void DashSlide(int to, bool animate)
        {
            int from = sidebar.Width;
            if (!animate || Motion.Reduced || SystemInformation.HighContrast || Math.Abs(to - from) < 8) { sidebar.Width = to; return; }
            var timer = new System.Windows.Forms.Timer { Interval = 15 };
            DateTime start = DateTime.UtcNow;
            timer.Tick += delegate
            {
                double p = Math.Min(1, (DateTime.UtcNow - start).TotalMilliseconds / 150.0);
                if (IsDisposed) { timer.Dispose(); return; }
                sidebar.Width = (int)Math.Round(from + (to - from) * Fx.Ease(p));
                if (p >= 1) { timer.Stop(); timer.Dispose(); sidebar.Width = to; dashNav.Invalidate(); }
            };
            timer.Start();
        }

        // ── 키: Tab = 다음 칸, Shift+Tab = 앞 칸 (파일 목록에서만) · Ctrl+B = 서랍 ──
        private bool DashKey(Keys key, Keys mods, bool inView)
        {
            if (!dashA) return false;
            if (key == Keys.B && mods == Keys.Control) { ToggleDrawer(); return true; }
            if (key == Keys.Tab && (mods == Keys.None || mods == Keys.Shift) && inView && PaneCount > 1 && !Native.FocusIsEdit())
            {
                int i = 0;
                for (; i < PaneCount; i++) if (panes[i] == activePane) break;
                int next = (i + (mods == Keys.Shift ? PaneCount - 1 : 1)) % PaneCount;
                SetActive(panes[next], true);
                return true;
            }
            return false;
        }

        // ── 설정 메뉴: 4칸 스킨·어두운 화면·화면 꾸미기 ──
        private ToolStripItem[] dashGearOwn;
        private void DashGearItems()
        {
            if (!dashA) { if (dashGearOwn != null) foreach (ToolStripItem i in dashGearOwn) dashGear.DropDownItems.Remove(i); return; }
            if (dashGearOwn != null) foreach (ToolStripItem i in dashGearOwn) dashGear.DropDownItems.Remove(i);
            var skins = new ToolStripMenuItem(L.T("4칸 스킨 (청록·먹·흙·이끼)"));
            skins.ToolTipText = L.T("시안의 4가지 색. 고른 칸의 테두리와 강조색이 이 색으로 바뀌어요.");
            string[] names = { "청록", "먹", "흙", "이끼" };
            int now = skin != null ? skin.Preset : 0;
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                var it = new ToolStripMenuItem(L.T(names[i]), null, delegate { DashUseSkin(DashDark ? DashDarkSkins[n] : DashLightSkins[n]); });
                it.Checked = now == DashLightSkins[i] || now == DashDarkSkins[i];
                skins.DropDownItems.Add(it);
            }
            var dark = new ToolStripMenuItem(L.T("어두운 화면"), null, delegate
            {
                int p = skin != null ? skin.Preset : 0;
                int li = Array.IndexOf(DashLightSkins, p), di = Array.IndexOf(DashDarkSkins, p);
                DashUseSkin(di >= 0 ? DashLightSkins[di] : li >= 0 ? DashDarkSkins[li] : DashDarkSkins[0]);
            });
            dark.Checked = DashDark;
            dark.ToolTipText = L.T("밤이나 어두운 곳에서 눈이 덜 부시게 바탕을 어둡게 해요. 다시 누르면 밝은 화면.");
            var custom = new ToolStripMenuItem(L.T("화면 꾸미기… (윗줄·서랍 기능 옮기기)"), null, delegate { ShowDashCustomize(); });
            custom.ToolTipText = L.T("윗줄과 왼쪽 서랍에 둘 기능을 끌어서 옮기거나 빼요. [저장]을 눌러야 바뀌어요.");
            var drawer = new ToolStripMenuItem(DashRail ? L.T("서랍 펴기") : L.T("서랍 접기"), null, delegate { ToggleDrawer(); }) { ShortcutKeyDisplayString = "Ctrl+B" };
            dashGearOwn = new ToolStripItem[] { custom, drawer, skins, dark, new ToolStripSeparator() };
            int at = 0;
            // 추가 모듈의 '새 배치·아이콘·색' 줄이 맨 위에 있으면 그 다음부터
            if (dashGear.DropDownItems.Count > 0 && "kkplusLook".Equals(dashGear.DropDownItems[0].Tag)) at = 1;
            foreach (ToolStripItem i in dashGearOwn) dashGear.DropDownItems.Insert(at++, i);
        }

        // 시안 4색: 청록·먹·흙·이끼 (밝은 청록은 0번 기본 스킨이 시안과 같은 색)
        internal static readonly int[] DashLightSkins = { 0, 40, 41, 42 }, DashDarkSkins = { 43, 44, 45, 46 };
        private bool DashDark { get { return skin != null && Array.IndexOf(DashDarkSkins, skin.Preset) >= 0; } }

        internal void DashUseSkin(int preset)
        {
            if (skin == null || preset < 0 || preset >= SkinSettings.Presets.Length) return;
            var next = new SkinSettings { Preset = preset, Font = skin.Font, Background = 0, Banner = skin.Banner, Tab = 0, FontFamilyName = skin.FontFamilyName };
            SaveSkin(next);
            status.Text = L.F("  스킨을 바꿨어요: {0}", SkinSettings.Presets[preset]);
        }

        internal DashCustomizeForm dashCustom;
        internal void ShowDashCustomize()
        {
            if (dashCustom != null && !dashCustom.IsDisposed) { dashCustom.Activate(); return; }
            dashCustom = new DashCustomizeForm(this);
            ApplySkinTo(dashCustom);
            dashCustom.Show(this);
        }

        internal void DashApplyCustom(List<string> top, List<string> side)
        {
            DashTop = top;
            DashSide = side;
            DashArrange();
            DashSyncSide();
            dashNav.Invalidate();
        }

        // 서랍에 둔 기능 줄(누르면 바로 실행)
        internal Action DashSideAction(string key)
        {
            switch (key)
            {
                case "search": return delegate { ShowPcSearch(); };
                case "today": return delegate { ToggleToday(); };
                case "trash":
                    return delegate
                    {
                        ToolStripButton trash = optionalButtons.FirstOrDefault(b => L.Ko(b.Text) == "휴지통");
                        if (trash != null) trash.PerformClick();
                    };
                case "preview": return delegate { TogglePreview(); DashSpotSync(); };
            }
            return null;
        }
    }

    // 화면 꾸미기: 세 목록(윗줄 · 서랍 · 안 쓰는 것) 사이로 끌어서 옮기고, 같은 목록 안에서는 끌어서 순서를 바꿈
    internal sealed class DashCustomizeForm : Form
    {
        private readonly MainForm main;
        private readonly ListBox top = new ListBox(), side = new ListBox(), unused = new ListBox();
        private readonly Label help = new Label();
        private string start;
        private bool saving;
        private Point downAt;
        private int downIndex = -1;
        private ListBox downList;

        internal ListBox TestTop { get { return top; } }
        internal ListBox TestSide { get { return side; } }
        internal ListBox TestUnused { get { return unused; } }

        public DashCustomizeForm(MainForm owner)
        {
            main = owner;
            Text = L.T("화면 꾸미기 · 윗줄과 서랍");
            Name = "dashCustomize";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            Font = ExplorerTheme.UiFont(9.5f);
            ClientSize = new Size(760, 470);
            MinimumSize = new Size(640, 380);

            help.Text = L.T("기능을 마우스로 끌어 다른 목록에 놓으면 자리가 옮겨져요. 같은 목록 안에서 끌면 순서가 바뀌어요(윗줄은 위에서부터 왼쪽→오른쪽).\n'안 쓰는 것'에 놓으면 화면에서 빠져요. 두 번 누르면 '안 쓰는 것'↔원래 자리로 가요. [저장]을 눌러야 바뀌어요.");
            help.Dock = DockStyle.Top;
            help.Height = 80;
            help.Padding = new Padding(12, 10, 12, 0);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(10, 4, 10, 4) };
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            string[] heads = { "윗줄 (도구 줄)", "왼쪽 서랍", "안 쓰는 것" };
            ListBox[] lists = { top, side, unused };
            for (int i = 0; i < 3; i++)
            {
                grid.Controls.Add(new Label { Text = L.T(heads[i]), Font = new Font(Font, FontStyle.Bold), Dock = DockStyle.Fill, TextAlign = ContentAlignment.BottomLeft }, i, 0);
                ListBox l = lists[i];
                l.Dock = DockStyle.Fill;
                l.IntegralHeight = false;
                l.AllowDrop = true;
                l.Margin = new Padding(4);
                l.ItemHeight = Math.Max(22, Font.Height + 8);
                l.DrawMode = DrawMode.OwnerDrawFixed;
                l.DrawItem += DrawRow;
                l.MouseDown += ListMouseDown;
                l.MouseMove += ListMouseMove;
                l.MouseUp += delegate { downIndex = -1; };
                l.DragOver += ListDragOver;
                l.DragDrop += ListDragDrop;
                l.DoubleClick += ListDoubleClick;
                grid.Controls.Add(l, i, 1);
            }

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 48, Padding = new Padding(10, 8, 10, 8) };
            var cancel = new RoundedButton { Text = L.T("취소"), Width = 90, Height = 30, DialogResult = DialogResult.Cancel, Name = "cancel" };
            var save = new RoundedButton { Text = L.T("저장"), Kind = Kind.Primary, Width = 90, Height = 30, Name = "save" };
            var reset = new RoundedButton { Text = L.T("기본값으로"), Width = 110, Height = 30, Name = "reset" };
            var up = new RoundedButton { Text = L.T("▲ 위로"), Width = 80, Height = 30 };
            var down = new RoundedButton { Text = L.T("▼ 아래로"), Width = 80, Height = 30 };
            save.Click += delegate { Save(); };
            cancel.Click += delegate { saving = true; Close(); };   // [취소]·Esc = 묻지 않고 버림 (X로 닫을 때만 물어봄)
            reset.Click += delegate { Fill(MainForm.DashTopDefault.Split(',').ToList(), MainForm.DashSideDefault.Split(',').ToList()); };
            up.Click += delegate { MoveSelected(-1); };
            down.Click += delegate { MoveSelected(1); };
            main.Tip.SetToolTip(reset, L.T("처음 모양(시안 그대로)으로 되돌려요. [저장]을 눌러야 바뀌어요."));
            main.Tip.SetToolTip(up, L.T("고른 기능을 한 칸 위로(윗줄이면 왼쪽으로) 옮겨요."));
            buttons.Controls.AddRange(new Control[] { cancel, save, reset, down, up });
            AcceptButton = save;
            CancelButton = cancel;

            Controls.Add(grid);
            Controls.Add(buttons);
            Controls.Add(help);
            Fill(new List<string>(main.DashTop), new List<string>(main.DashSide));
            start = Snapshot();
        }

        private sealed class Item
        {
            public readonly string Key;
            public Item(string key) { Key = key; }
            public override string ToString() { return MainForm.DashName(Key); }
        }

        private void Fill(List<string> t, List<string> s)
        {
            top.Items.Clear(); side.Items.Clear(); unused.Items.Clear();
            foreach (string k in t) if (MainForm.DashAllowed(k, 't')) top.Items.Add(new Item(k));
            foreach (string k in s) if (MainForm.DashAllowed(k, 's') && !t.Contains(k)) side.Items.Add(new Item(k));
            foreach (string[] f in MainForm.DashFeatures)
                if (!t.Contains(f[0]) && !s.Contains(f[0])) unused.Items.Add(new Item(f[0]));
            if (!Keys_(top).Contains("|")) top.Items.Add(new Item("|"));
        }

        private static List<string> Keys_(ListBox l) { return l.Items.Cast<Item>().Select(i => i.Key).ToList(); }
        private string Snapshot() { return String.Join(",", Keys_(top)) + "/" + String.Join(",", Keys_(side)); }
        internal bool Changed { get { return Snapshot() != start; } }

        internal void Save()
        {
            main.DashApplyCustom(Keys_(top), Keys_(side));
            start = Snapshot();
            saving = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (saving || !Changed || e.CloseReason != CloseReason.UserClosing) return;
            DialogResult r = MessageBox.Show(this, L.T("바꾼 자리를 저장할까요?\n[예] 저장 · [아니요] 버리고 닫기 · [취소] 계속 고치기"), Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) e.Cancel = true;
            else if (r == DialogResult.Yes) { main.DashApplyCustom(Keys_(top), Keys_(side)); start = Snapshot(); }
        }

        private void DrawRow(object sender, DrawItemEventArgs e)
        {
            var l = (ListBox)sender;
            if (e.Index < 0 || e.Index >= l.Items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Color back = sel ? ExplorerTheme.Tab : l.BackColor;
            using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
            var it = (Item)l.Items[e.Index];
            Color ink = it.Key == "|" ? ExplorerTheme.MutedText : ExplorerTheme.Text;
            var r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, (it.Key == "|" ? "" : "⋮⋮  ") + it, l.Font, r, ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (sel) using (var p = new Pen(ExplorerTheme.Mark, 2)) e.Graphics.DrawRectangle(p, e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 3, e.Bounds.Height - 3);
        }

        private void ListMouseDown(object sender, MouseEventArgs e)
        {
            downList = (ListBox)sender;
            downIndex = downList.IndexFromPoint(e.Location);
            downAt = e.Location;
        }

        private void ListMouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || downIndex < 0 || downList != sender) return;
            if (Math.Abs(e.X - downAt.X) < SystemInformation.DragSize.Width && Math.Abs(e.Y - downAt.Y) < SystemInformation.DragSize.Height) return;
            var it = (Item)downList.Items[downIndex];
            downIndex = -1;
            downList.DoDragDrop(it, DragDropEffects.Move);
        }

        private char Zone(ListBox l) { return l == top ? 't' : l == side ? 's' : 'u'; }

        private bool CanDrop(Item it, ListBox to)
        {
            if (to == unused) return it.Key != "|";
            return MainForm.DashAllowed(it.Key, Zone(to));
        }

        private void ListDragOver(object sender, DragEventArgs e)
        {
            var it = e.Data.GetData(typeof(Item)) as Item;
            e.Effect = it != null && CanDrop(it, (ListBox)sender) ? DragDropEffects.Move : DragDropEffects.None;
        }

        private void ListDragDrop(object sender, DragEventArgs e)
        {
            var to = (ListBox)sender;
            var it = e.Data.GetData(typeof(Item)) as Item;
            if (it == null || !CanDrop(it, to)) return;
            int at = to.IndexFromPoint(to.PointToClient(new Point(e.X, e.Y)));
            MoveItem(it, to, at);
        }

        // 기능 하나를 목록 to의 at 자리(-1이면 맨 끝)로
        private void MoveItem(Item it, ListBox to, int at)
        {
            ListBox from = new[] { top, side, unused }.First(l => l.Items.Contains(it));
            int old = from.Items.IndexOf(it);
            from.Items.Remove(it);
            if (from == to && at > old) at--;
            if (at < 0 || at > to.Items.Count) at = to.Items.Count;
            to.Items.Insert(at, it);
            to.SelectedIndex = at;
        }

        // 시험·키보드용: 이름으로 옮기기
        internal bool MoveKey(string key, char zone, int at)
        {
            ListBox to = zone == 't' ? top : zone == 's' ? side : unused;
            Item it = new[] { top, side, unused }.SelectMany(l => l.Items.Cast<Item>()).FirstOrDefault(i => i.Key == key);
            if (it == null || !CanDrop(it, to)) return false;
            MoveItem(it, to, at);
            return true;
        }

        private void ListDoubleClick(object sender, EventArgs e)
        {
            var l = (ListBox)sender;
            var it = l.SelectedItem as Item;
            if (it == null || it.Key == "|") return;
            if (l != unused) MoveItem(it, unused, -1);
            else MoveItem(it, MainForm.DashAllowed(it.Key, 't') ? top : side, -1);
        }

        private void MoveSelected(int step)
        {
            ListBox l = new[] { top, side, unused }.FirstOrDefault(x => x.Focused) ?? new[] { top, side, unused }.FirstOrDefault(x => x.SelectedIndex >= 0);
            if (l == null || l.SelectedIndex < 0) return;
            int i = l.SelectedIndex, j = i + step;
            if (j < 0 || j >= l.Items.Count) return;
            object it = l.Items[i];
            l.Items.RemoveAt(i);
            l.Items.Insert(j, it);
            l.SelectedIndex = j;
        }
    }

    internal sealed partial class PreviewPanel
    {
        // 지금 보여 주는 파일 하나(여러 개·없음이면 null) · 4칸 대시보드의 [열기][★ 고정][경로 복사]가 씀
        internal string ShownFile { get { return !blank && IsFilePath(key) ? key : null; } }
        internal event Action FileChanged;
        private void RaiseFileChanged() { if (FileChanged != null) FileChanged(); }
    }
}
