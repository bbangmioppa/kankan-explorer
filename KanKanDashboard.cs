// 12/17 '새 배치'(구상안): 위 1층 도구줄 · 왼쪽 즐겨찾기/이 PC(드라이브 남은 공간) · 오른쪽 미리보기.
// 추가 모듈(KanKanPlus)의 '아이콘·색 설정'에서 켜고 꺼요. 끄면 윗줄·메뉴·폴더 나무·미리보기가 예전 자리로 돌아가요.
// 옛 단추·메뉴는 새로 만들지 않고 그대로 옮겨 담아서 하던 일과 단축키가 같아요. C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace KanKan
{
    public partial class MainForm
    {
        private bool newLayout;
        private ToolStrip dashBar;
        private DashNav dashNav;
        private MenuStrip dashMenu;
        private ToolStripDropDownButton dashGear;
        private ToolStripItem[] dashOldBar, dashOldMenu;
        private readonly Dictionary<ToolStripItem, ToolStripItemAlignment> dashAlign = new Dictionary<ToolStripItem, ToolStripItemAlignment>();
        private readonly List<ToolStripButton> dashPaneButtons = new List<ToolStripButton>();
        private System.Windows.Forms.Timer dashTimer;
        private string dashSavedSpot = "sidebar";
        internal bool DashTreeOpen;
        private ToolStripItem[] dashOwn;   // 새 줄에만 있는 것(이름·칸 수 단추·설정)

        // 부가 모듈이 윗줄에 넣은 단추([스킨]·[? 설명서] 등): 새 줄로 같이 옮김
        private bool DashForeign(ToolStripItem i)
        {
            return !(i is ToolStripSeparator) && i != layoutPicker && i != lookButton && i != searchButton
                && i != moreButton && i != todayButton && !optionalButtons.Contains(i as ToolStripButton);
        }

        // 새 배치에서는 메뉴 줄이 [설정] 안에 있음 → '써 보기' 반짝임은 그 단추에 (꺼져 있으면 빈 값)
        internal Rectangle NewLayoutMenuSpot()
        {
            return newLayout ? RectangleToClient(dashBar.RectangleToScreen(dashGear.Bounds)) : Rectangle.Empty;
        }

        // 저장할 때는 새 배치가 잠깐 옮긴 미리보기 자리 대신 내가 쓰던 자리를 적는다(직접 고른 자리는 그대로 저장)
        private string PreviewSpotToSave { get { return newLayout && !previewSpotExplicit && dashSavedSpot == "sidebar" && previewSpot == "right" ? "sidebar" : previewSpot; } }

        internal void SetDashboard(bool on)
        {
            if (on == newLayout || IsDisposed) return;
            SuspendLayout();
            try
            {
                if (on) DashOn(); else DashOff();
            }
            finally { ResumeLayout(true); }
            SyncSidebar();
        }

        private void DashOn()
        {
            if (dashBar == null) DashBuild();
            dashOldBar = mainToolbar.Items.Cast<ToolStripItem>().ToArray();
            dashOldMenu = dashMenu.Items.Cast<ToolStripItem>().ToArray();
            dashAlign.Clear();
            foreach (ToolStripItem item in dashOldBar) dashAlign[item] = item.Alignment;

            dashBar.Items.Insert(2 + dashPaneButtons.Count, layoutPicker);
            dashBar.Items.Add(lookButton);
            dashBar.Items.Add(previewButton);
            // [윗줄에 보일 버튼 고르기]로 꽂은 단추는 새 윗줄에도 그대로 (바탕화면·다운로드·내 PC는 왼쪽 목록에 늘 있음)
            foreach (ToolStripButton b in optionalButtons)
            {
                string name = L.Ko(b.Text);
                if (b != previewButton && name != "휴지통" && name != "바탕화면" && name != "다운로드" && name != "내 PC") dashBar.Items.Add(b);
            }
            // 오른쪽 정렬은 먼저 넣은 것이 맨 오른쪽
            dashBar.Items.Add(dashGear);
            var right = new List<ToolStripItem> { moreButton };
            ToolStripButton trash = optionalButtons.FirstOrDefault(b => L.Ko(b.Text) == "휴지통");
            if (trash != null) right.Add(trash);
            right.Add(todayButton);
            right.AddRange(dashOldBar.Where(DashForeign));
            right.Add(searchButton);
            foreach (ToolStripItem item in right) { item.Alignment = ToolStripItemAlignment.Right; dashBar.Items.Add(item); }
            dashGear.DropDownItems.Clear();
            var layoutMenu = new ToolStripMenuItem("화면 배치 바꾸기… (미리보기·폴더 목록·기능 줄 자리)", null, delegate { ShowLayoutDialog(); });
            layoutMenu.ToolTipText = "미리보기·폴더 목록·아래 기능 줄·상태 줄을 어디에 둘지, 숨길지 골라요.";
            dashGear.DropDownItems.Add(layoutMenu);
            dashGear.DropDownItems.Add(BuildPreviewSpotMenu());
            dashGear.DropDownItems.Add(new ToolStripSeparator());
            dashGear.DropDownItems.AddRange(dashOldMenu);

            Controls.Add(dashBar);
            Controls.SetChildIndex(dashBar, Controls.Count - 1);   // 맨 먼저 자리 잡아 창 너비 전체를 씀(오른쪽 미리보기 위까지)
            mainToolbar.Visible = false;
            dashMenu.Visible = false;

            sidebar.Controls.Add(dashNav);
            sidebar.Controls.SetChildIndex(dashNav, sidebar.Controls.Count - 1);
            newLayout = true;
            dashSavedSpot = previewSpot;
            if (previewSpot == "sidebar" && !previewSpotExplicit) PlacePreview("right");
            ApplyDashIconStyle();
            SyncPreviewSpotButton();
            SyncSidebar();
            DashPaint();
            dashTimer.Start();
            dashNav.ReadDrives();
            DashAOn();
        }

        private void DashOff()
        {
            DashAOff();
            dashTimer.Stop();
            newLayout = false;
            foreach (ToolStripItem item in dashOldMenu) dashMenu.Items.Add(item);
            // Plus 단추처럼 켠 뒤에 생긴 것까지 원래 순서로
            foreach (ToolStripItem item in dashOldBar)
            {
                ToolStripItemAlignment side;
                if (dashAlign.TryGetValue(item, out side)) item.Alignment = side;
                mainToolbar.Items.Add(item);
            }
            // 새 배치를 켠 뒤에 부가 모듈이 넣은 단추
            foreach (ToolStripItem item in dashBar.Items.Cast<ToolStripItem>().Where(i => !dashOwn.Contains(i)).ToArray()) mainToolbar.Items.Add(item);
            Controls.Remove(dashBar);
            sidebar.Controls.Remove(dashNav);
            mainToolbar.Visible = true;
            dashMenu.Visible = true;
            ApplyToolbarPins();
            tree.Visible = showTree;
            if (dashSavedSpot == "sidebar" && previewSpot == "right") PlacePreview("sidebar");
        }

        private void DashBuild()
        {
            dashMenu = Controls.OfType<MenuStrip>().First();
            dashBar = new SafeStrip { Name = "dashBar", GripStyle = ToolStripGripStyle.Hidden, ImageScalingSize = new Size(20, 20), Padding = new Padding(8, 6, 8, 6) };
            if (!SystemInformation.HighContrast) dashBar.Renderer = new ExplorerMenuRenderer();
            var brand = new ToolStripLabel(L.T("칸칸")) { Font = new Font(Font, FontStyle.Bold), Padding = new Padding(0, 0, 6, 0) };
            dashBar.Items.Add(brand);
            dashBar.Items.Add(new ToolStripSeparator());
            foreach (int mode in new[] { 1, 2, 4 })
            {
                int m = mode;
                var b = new HoverToolButton(L.F("{0}칸", m)) { Padding = new Padding(6, 2, 6, 2), Tag = m };
                b.ToolTipText = L.T("화면을 이 수만큼의 칸으로 나눠요. 폴더 여러 곳을 나란히 볼 때 눌러요. 다른 모양은 옆의 [칸 배치]에서 골라요.");
                b.Click += delegate { ApplyLayout(m); DashSync(); };
                dashPaneButtons.Add(b);
                dashBar.Items.Add(b);
            }
            dashBar.Items.Add(new ToolStripSeparator());
            dashGear = new ToolStripDropDownButton(L.T("설정")) { Alignment = ToolStripItemAlignment.Right, Padding = new Padding(6, 2, 6, 2) };
            dashGear.DropDown = new SafeDropDown();
            dashGear.ToolTipText = L.T("예전 메뉴 줄(파일·보기·즐겨찾기·최근 폴더·작업 세트·설정·도구·도움말)이 모두 여기에 있어요. 단축키는 그대로예요.");
            ToolStripButton drop = optionalButtons.FirstOrDefault(b => L.Ko(b.Text) == "휴지통");
            if (drop != null)
            {
                Func<DragEventArgs, bool> onTrash = e => drop.Owner == dashBar && dashBar.GetItemAt(dashBar.PointToClient(new Point(e.X, e.Y))) == drop;
                DragEventHandler over = (s, e) =>
                {
                    if (onTrash(e)) TrashDrag(drop, e, false);
                    else { e.Effect = DragDropEffects.None; drop.Checked = false; }
                };
                dashBar.AllowDrop = true;
                dashBar.DragEnter += over;
                dashBar.DragOver += over;
                dashBar.DragLeave += delegate { drop.Checked = false; };
                dashBar.DragDrop += (s, e) => { if (onTrash(e)) TrashDrag(drop, e, true); };
            }
            dashOwn = dashBar.Items.Cast<ToolStripItem>().Concat(new ToolStripItem[] { dashGear }).ToArray();
            dashNav = new DashNav(this) { Name = "dashNav" };
            sidebar.Resize += delegate { if (newLayout) DashSyncSide(); };
            dashTimer = new System.Windows.Forms.Timer { Interval = 800 };
            dashTimer.Tick += delegate { if (Visible && WindowState != FormWindowState.Minimized) DashSync(); };
            Disposed += delegate { dashTimer.Dispose(); };
        }

        // 칸 수 표시·왼쪽 목록을 지금 상태에 맞춤 (설정 창이 윗줄 고정 단추를 다시 정해도 새 줄의 단추는 보이게)
        private void DashSync()
        {
            if (!newLayout) return;
            foreach (ToolStripButton b in dashPaneButtons) b.Checked = layoutMode == (int)b.Tag;
            previewButton.Available = !dashA;   // 4칸 대시보드는 [왼][오][아래][접기]가 대신함
            foreach (ToolStripItem item in mainToolbar.Items.Cast<ToolStripItem>().Where(i => !dashOldBar.Contains(i) && DashForeign(i)).ToArray())
            {
                item.Alignment = ToolStripItemAlignment.Right;
                item.ForeColor = ExplorerTheme.Text;
                dashBar.Items.Add(item);
            }
            foreach (ToolStripItem item in dashBar.Items)
                if (item is ToolStripButton && L.Ko(item.Text) == "휴지통") item.Available = DashTopWants("trash");
            if (dashA) { DashSpotSync(); DashActionsSync(); DashPreviewOrder(); }
            dashNav.RefreshIfChanged();
        }

        private void DashSyncSide()
        {
            if (!newLayout) return;
            tree.Visible = showTree && DashTreeOpen && !DashRail && DashSideHas("tree");
            if (tree.Visible)
            {
                dashNav.Dock = DockStyle.Top;
                dashNav.Height = Math.Max(120, Math.Min(dashNav.ContentHeight, sidebar.ClientSize.Height * 6 / 10));
                tree.BringToFront();
            }
            else dashNav.Dock = DockStyle.Fill;
            dashNav.Visible = showTree;
            dashNav.Invalidate();
        }

        private void DashPaint()
        {
            if (!newLayout) return;
            dashBar.BackColor = ExplorerTheme.Toolbar;
            dashBar.ForeColor = ExplorerTheme.Text;
            foreach (ToolStripItem item in dashBar.Items) item.ForeColor = ExplorerTheme.Text;
            dashNav.BackColor = ExplorerTheme.SidebarBackground;
            dashNav.Invalidate();
        }

        // 왼쪽 목록: 즐겨찾기 · 이 PC(자주 쓰는 폴더와 드라이브 남은 공간) · 폴더 나무 펼치기
        internal sealed class DashNav : Control
        {
            private sealed class Row
            {
                public string Text, Path, Icon, Note, Tip;
                public Color Color;
                public double Used = -1;
                public bool Header, TreeSwitch;
                public Action Run;   // v1.9.8: 서랍에 옮겨 둔 기능(전체 검색·오늘 판 등)
                public Rectangle Box;
            }

            private readonly MainForm main;
            private readonly List<Row> rows = new List<Row>();
            private volatile KeyValuePair<string, long[]>[] drives = new KeyValuePair<string, long[]>[0];   // 이름, {전체, 남음}
            private int scroll, hot = -1;
            private double smoothRem;
            private readonly System.Windows.Forms.Timer smoothTimer = new System.Windows.Forms.Timer { Interval = 15 };
            private DateTime drivesAt;
            private bool reading, again;   // again: 읽는 중에 새 요청이 왔음 → 끝난 뒤 한 번 더
            private readonly object gate = new object();
            public int ContentHeight { get; private set; }

            public DashNav(MainForm owner)
            {
                main = owner;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
                AccessibleName = L.T("즐겨찾기와 이 PC");
                smoothTimer.Tick += delegate
                {
                    if (Math.Abs(smoothRem) < 1.5)
                    {
                        StepScroll((int)Math.Round(smoothRem));
                        smoothRem = 0;
                        smoothTimer.Stop();
                        return;
                    }
                    double move = smoothRem * 0.42;
                    if (Math.Abs(move) < 1) move = Math.Sign(smoothRem);
                    int dy = (int)Math.Round(move);
                    smoothRem -= dy;
                    if (!StepScroll(dy)) { smoothRem = 0; smoothTimer.Stop(); }
                };
            }

            private bool StepScroll(int dy)
            {
                int next = Math.Max(0, Math.Min(Math.Max(0, ContentHeight - Height), scroll + dy));
                if (next == scroll) return false;
                scroll = next;
                Invalidate();
                return true;
            }

            private float K { get { return DeviceDpi / 96f; } }

            // 드라이브 용량은 뒤에서 읽음(끊긴 네트워크 드라이브에 화면이 멈추지 않게 · 네트워크는 용량을 묻지 않음)
            public void ReadDrives()
            {
                lock (gate)
                {
                    if (reading) { again = true; return; }   // 읽는 중 온 요청은 버리지 않고 끝난 뒤 한 번 더(USB 꽂을 때 장치 메시지가 여러 번 옴)
                    reading = true;
                }
                drivesAt = DateTime.UtcNow;
                ThreadPool.QueueUserWorkItem(delegate { ReadLoop(); });
            }

            private void ReadLoop()
            {
                for (;;)
                {
                    var found = new List<KeyValuePair<string, long[]>>();
                    try
                    {
                        foreach (DriveInfo d in DriveInfo.GetDrives())
                        {
                            if (DriveFilter.IsHidden(d.Name)) continue;
                            long[] size = null;
                            try { if (d.DriveType != DriveType.Network && d.IsReady) size = new[] { d.TotalSize, d.AvailableFreeSpace }; }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                            found.Add(new KeyValuePair<string, long[]>(d.Name, size));
                        }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    drives = found.ToArray();
                    lock (gate)
                    {
                        if (!again) { reading = false; return; }
                        again = false;
                    }
                }
            }

            private void Fill()
            {
                rows.Clear();
                if (main.DashSideHas("fav"))
                {
                rows.Add(new Row { Text = L.T("즐겨찾기"), Header = true });
                foreach (string[] f in main.favorites)
                    rows.Add(new Row { Text = f[0], Path = f[1], Icon = "star", Color = Color.FromArgb(0xE0, 0xA8, 0x00), Tip = f[1] });
                if (main.favorites.Count == 0)
                    rows.Add(new Row { Text = L.T("(칸 머리의 ☆로 추가)"), Icon = "star", Color = Color.Gray, Tip = L.T("자주 여는 폴더에서 칸 머리의 ☆를 누르면 여기에 생겨요.") });
                }
                bool places = main.DashSideHas("places"), disks = main.DashSideHas("drives");
                if (places || disks) rows.Add(new Row { Text = L.T("이 PC"), Header = true });
                if (places)
                {
                rows.Add(new Row { Text = L.T("바탕화면"), Path = Places.Desktop, Icon = "home", Color = Color.FromArgb(0x4A, 0x7B, 0xE0) });
                rows.Add(new Row { Text = L.T("다운로드"), Path = Places.Downloads, Icon = "down", Color = Color.FromArgb(0x1F, 0xA3, 0x7F) });
                rows.Add(new Row { Text = L.T("문서"), Path = Places.Documents, Icon = "doc", Color = Color.FromArgb(0x1F, 0x9B, 0xAD) });
                rows.Add(new Row { Text = L.T("사진"), Path = Places.Pictures, Icon = "picture", Color = Color.FromArgb(0xD9, 0x68, 0x3C) });
                rows.Add(new Row { Text = L.T("내 PC"), Path = Places.ThisPC, Icon = "pc", Color = Color.FromArgb(0x7A, 0x86, 0x99) });
                }
                if (disks)
                foreach (var d in drives)
                {
                    var row = new Row { Text = L.F("{0} 드라이브", d.Key.TrimEnd('\\')), Path = d.Key, Icon = "disk", Color = Color.FromArgb(0x7A, 0x86, 0x99), Tip = d.Key };
                    if (d.Value != null && d.Value[0] > 0)
                    {
                        row.Used = 1.0 - (double)d.Value[1] / d.Value[0];
                        row.Note = L.F("남은 공간 {0}", Size_(d.Value[1]));
                        row.Tip = L.F("{0} · 전체 {1} 중 {2} 남음. 막대가 파랑이면 여유, 노랑이면 90% 넘게 찬 거예요.", d.Key, Size_(d.Value[0]), Size_(d.Value[1]));
                    }
                    rows.Add(row);
                }
                // v1.9.8: 윗줄에서 서랍으로 옮겨 온 기능(화면 꾸미기)
                var moved = main.dashA ? main.DashSide.Where(k => main.DashSideAction(k) != null).ToList() : new List<string>();
                if (moved.Count > 0)
                {
                    rows.Add(new Row { Text = L.T("살펴보기"), Header = true });
                    foreach (string k in moved)
                        rows.Add(new Row { Text = MainForm.DashName(k), Run = main.DashSideAction(k), Icon = k == "search" ? "search" : k == "trash" ? "trash" : k == "preview" ? "eye" : "today",
                            Color = Color.FromArgb(0x5B, 0x6B, 0x80), Tip = L.F("{0} · 누르면 바로 열려요.", MainForm.DashName(k)) });
                }
                if (main.DashSideHas("tree"))
                rows.Add(new Row { Text = main.DashTreeOpen ? L.T("폴더 나무 접기") : L.T("폴더 나무 펼치기"), TreeSwitch = true, Icon = main.DashTreeOpen ? "open" : "closed",
                    Color = Color.FromArgb(0xC1, 0x8A, 0x00), Tip = L.T("하위 폴더를 가지처럼 펼쳐 보거나 폴더에 끌어다 놓을 때 펼쳐요.") });
            }

            private static string Size_(long bytes)
            {
                double gb = bytes / 1073741824.0;
                return gb >= 1000 ? (gb / 1024).ToString("0.0") + "TB" : gb >= 10 ? gb.ToString("0") + "GB" : gb.ToString("0.0") + "GB";
            }

            private string Here
            {
                get { try { return (main.Active.CurrentPath ?? "").TrimEnd('\\'); } catch (NullReferenceException) { return ""; } }
            }

            // 왼쪽 목록이 기대는 값의 사본. 값이 그대로면 글을 새로 만들지 않고 비교만 함(0.8초마다 불리므로 새 글 만들기 없이)
            private sealed class Snap
            {
                public string Here = "", Fav = "";
                public bool Open, English, Taken, Rail;
                public int Back, Ver;
                public string[] Favs = new string[0];
                public string[] DriveNames = new string[0];
                public string[] DriveFree = new string[0];

                // 화면에 보이는 글(남은 공간·전체)과 막대 길이(1%)가 같으면 같은 값 · 전체가 바뀌면(다른 카드) 다시 그림
                private static string DriveKey(long[] v)
                {
                    return v == null ? "-" : Size_(v[0]) + "/" + Size_(v[1]) + "/" + (v[0] > 0 ? (int)(100.0 * v[1] / v[0]) : 0) + "/" + (v[0] > 0 && 1.0 - (double)v[1] / v[0] >= .9);   // 끝: 경고(90% 넘게 참) 여부
                }

                public bool Update(MainForm main, string here, KeyValuePair<string, long[]>[] drives)
                {
                    bool open = main.DashTreeOpen, english = L.English;
                    int back = ExplorerTheme.SidebarBackground.ToArgb();
                    var favorites = main.favorites;
                    bool same = Taken && Here == here && Open == open && English == english && Back == back && Rail == main.DashRail && Ver == main.DashCfgVersion
                        && Favs.Length == favorites.Count * 2 && DriveNames.Length == drives.Length;
                    for (int i = 0; same && i < favorites.Count; i++)
                        same = Favs[i * 2] == favorites[i][0] && Favs[i * 2 + 1] == favorites[i][1];
                    for (int i = 0; same && i < drives.Length; i++)
                        same = DriveNames[i] == drives[i].Key && DriveFree[i] == DriveKey(drives[i].Value);
                    if (same) return false;
                    Taken = true; Here = here; Open = open; English = english; Back = back; Rail = main.DashRail; Ver = main.DashCfgVersion;
                    Favs = new string[favorites.Count * 2];
                    for (int i = 0; i < favorites.Count; i++) { Favs[i * 2] = favorites[i][0]; Favs[i * 2 + 1] = favorites[i][1]; }
                    DriveNames = new string[drives.Length];
                    DriveFree = new string[drives.Length];
                    for (int i = 0; i < drives.Length; i++) { DriveNames[i] = drives[i].Key; DriveFree[i] = DriveKey(drives[i].Value); }
                    return true;
                }
            }

            private readonly Snap stateSnap = new Snap(), fillSnap = new Snap();
            private Font cacheSmall, cacheNote, cacheNoteBold;
            private string cacheKey = "";
            internal int StateChanges, RowFills, FontMakes;   // 시험에서 '바뀌지 않을 때 새로 만들지 않음'을 세는 숫자

            // 글꼴은 한 번만 만들고 본 글꼴이 바뀔 때만 새로 만듦
            private void EnsureFonts(Font font)
            {
                string key = font.FontFamily.Name + "|" + font.Size + "|" + font.Style;
                if (cacheSmall != null && key == cacheKey) return;
                DisposeFonts();
                cacheKey = key;
                cacheSmall = new Font(font.FontFamily, font.Size * .92f);
                cacheNote = new Font(cacheSmall, FontStyle.Regular);
                cacheNoteBold = new Font(cacheSmall, FontStyle.Bold);
                FontMakes += 3;
            }

            private void DisposeFonts()
            {
                if (cacheSmall != null) cacheSmall.Dispose();
                if (cacheNote != null) cacheNote.Dispose();
                if (cacheNoteBold != null) cacheNoteBold.Dispose();
                cacheSmall = cacheNote = cacheNoteBold = null;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { smoothTimer.Dispose(); DisposeFonts(); }
                base.Dispose(disposing);
            }

            public void RefreshIfChanged()
            {
                if ((DateTime.UtcNow - drivesAt).TotalSeconds > 60) ReadDrives();
                if (!stateSnap.Update(main, Here, drives)) return;
                StateChanges++;
                Invalidate();
                if (Dock == DockStyle.Top) main.DashSyncSide();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Color back = ExplorerTheme.SidebarBackground, text = ExplorerTheme.Text, muted = ExplorerTheme.MutedText, accent = ExplorerTheme.Accent(0);
                g.Clear(back);
                // 줄 목록은 값이 바뀌었을 때만 다시 만듦
                if (fillSnap.Update(main, Here, drives) || rows.Count == 0)
                {
                    Fill(); RowFills++;
                    if (hot >= 0 && hot < rows.Count) main.Tip.SetToolTip(this, rows[hot].Tip ?? L.F("{0} 폴더를 지금 칸에서 열어요.", rows[hot].Text));   // 줄을 다시 만들면 툴팁 글도 같이 새로
                }
                Font font = main.Font;
                EnsureFonts(font);
                Font small = cacheSmall;
                {
                    int line = Math.Max((int)(28 * K), font.Height + (int)(10 * K)), pad = (int)(8 * K), y = pad - scroll;
                    string here = Here;
                    bool rail = main.DashRail && main.dashA;   // v1.9.8 서랍 접힘: 아이콘만
                    for (int i = 0; i < rows.Count; i++)
                    {
                        Row r = rows[i];
                        int h = r.Header ? (rail ? (int)(10 * K) : line) : r.Note != null && !rail ? line + small.Height + (int)(10 * K) : line;
                        r.Box = rail ? new Rectangle(pad / 2, y, Width - pad, h) : new Rectangle(pad, y, Width - pad * 2, h);
                        y += h + (int)(2 * K);
                        // 폴더 나무를 펼치면 목록이 잘릴 수 있어 [접기] 줄은 맨 아래에 붙박이
                        if (r.TreeSwitch && Dock == DockStyle.Top)
                        {
                            r.Box = new Rectangle(pad, Height - h - (int)(2 * K), Width - pad * 2, h);
                            using (var cover = new SolidBrush(back)) g.FillRectangle(cover, 0, r.Box.Y - (int)(2 * K), Width, Height);
                        }
                        if (r.Header && rail)
                        {
                            using (var sep = new Pen(Mix(back, text, .16))) g.DrawLine(sep, r.Box.X + pad, r.Box.Y + h / 2, r.Box.Right - pad, r.Box.Y + h / 2);
                            continue;
                        }
                        if (r.Header)
                        {
                            TextRenderer.DrawText(g, r.Text, small, r.Box, muted, TextFormatFlags.Bottom | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                            continue;
                        }
                        bool current = r.Path != null && String.Equals(r.Path.TrimEnd('\\'), here, StringComparison.OrdinalIgnoreCase);
                        if (current || i == hot)
                            using (var fill = new SolidBrush(Mix(back, accent, current ? .24 : .12)))
                                g.FillRectangle(fill, r.Box);
                        int side = (int)(16 * K);
                        if (rail)
                        {
                            DrawIcon(g, r.Icon, new Rectangle(r.Box.X + (r.Box.Width - side) / 2, r.Box.Y + (line - side) / 2, side, side), r.Color);
                            continue;
                        }
                        DrawIcon(g, r.Icon, new Rectangle(r.Box.X + pad, r.Box.Y + (line - side) / 2, side, side), r.Color);
                        int left = r.Box.X + pad + side + pad;
                        TextRenderer.DrawText(g, r.Text, font, new Rectangle(left, r.Box.Y, r.Box.Right - left, line), text,
                            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                        if (r.Note == null) continue;
                        var bar = new Rectangle(left, r.Box.Y + line, Math.Max(10, r.Box.Right - left - pad), Math.Max(3, (int)(4 * K)));
                        bool full = r.Used >= .9;
                        Color used = full ? Color.FromArgb(0xE0, 0x9B, 0x00) : Color.FromArgb(0x4A, 0x7B, 0xE0);
                        using (var track = new SolidBrush(Mix(back, text, .18))) g.FillRectangle(track, bar);
                        using (var fill = new SolidBrush(used)) g.FillRectangle(fill, bar.X, bar.Y, (int)(bar.Width * Math.Max(0, Math.Min(1, r.Used))), bar.Height);
                        // 남은 공간 글자: 꽉 찬 드라이브는 굵게(색만으로 알리지 않게)
                        TextRenderer.DrawText(g, r.Note, full ? cacheNoteBold : cacheNote, new Point(left - (int)(3 * K), bar.Bottom + (int)(2 * K)), full ? text : muted, TextFormatFlags.NoPrefix);
                    }
                    ContentHeight = y + scroll + pad;
                }
            }

            private static Color Mix(Color a, Color b, double t)
            {
                return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
            }

            // 채움 아이콘(16×16 좌표)
            private static void DrawIcon(Graphics g, string name, Rectangle box, Color color)
            {
                GraphicsState saved = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(box.X, box.Y);
                g.ScaleTransform(box.Width / 16f, box.Height / 16f);
                using (var b = new SolidBrush(color))
                {
                    switch (name)
                    {
                        case "star":
                            var points = new PointF[10];
                            for (int i = 0; i < 10; i++)
                            {
                                double a = -Math.PI / 2 + i * Math.PI / 5, len = i % 2 == 0 ? 8 : 3.6;
                                points[i] = new PointF((float)(8 + Math.Cos(a) * len), (float)(8.4 + Math.Sin(a) * len));
                            }
                            g.FillPolygon(b, points);
                            break;
                        case "home":
                            g.FillPolygon(b, new[] { new PointF(8, 1), new PointF(15.5f, 7.5f), new PointF(13.5f, 7.5f), new PointF(13.5f, 15), new PointF(9.6f, 15),
                                new PointF(9.6f, 10), new PointF(6.4f, 10), new PointF(6.4f, 15), new PointF(2.5f, 15), new PointF(2.5f, 7.5f), new PointF(.5f, 7.5f) });
                            break;
                        case "down":
                            g.FillPolygon(b, new[] { new PointF(6, 1), new PointF(10, 1), new PointF(10, 7), new PointF(13.5f, 7), new PointF(8, 12.5f), new PointF(2.5f, 7), new PointF(6, 7) });
                            g.FillRectangle(b, 2, 13.5f, 12, 2);
                            break;
                        case "doc":
                            g.FillPolygon(b, new[] { new PointF(3, 1), new PointF(10, 1), new PointF(13.5f, 4.5f), new PointF(13.5f, 15), new PointF(3, 15) });
                            break;
                        case "picture":
                            g.FillEllipse(b, 9.5f, 2.5f, 4, 4);
                            g.FillPolygon(b, new[] { new PointF(1, 14), new PointF(6, 6), new PointF(9.5f, 11), new PointF(11.5f, 8.5f), new PointF(15, 14) });
                            break;
                        case "pc":
                            g.FillRectangle(b, 1.5f, 2.5f, 13, 9);
                            g.FillRectangle(b, 6.5f, 11.5f, 3, 2);
                            g.FillRectangle(b, 4, 13.5f, 8, 1.5f);
                            break;
                        case "disk":
                            g.FillRectangle(b, 1.5f, 4.5f, 13, 7);
                            using (var dot = new SolidBrush(Color.White)) g.FillEllipse(dot, 11, 7.5f, 2, 2);
                            break;
                        case "search":
                            using (var ring = new Pen(color, 2.2f)) { g.DrawEllipse(ring, 2, 2, 8.5f, 8.5f); g.DrawLine(ring, 9.5f, 9.5f, 14.5f, 14.5f); }
                            break;
                        case "trash":
                            g.FillRectangle(b, 2, 3, 12, 2);
                            g.FillRectangle(b, 6, 1, 4, 2);
                            g.FillPolygon(b, new[] { new PointF(3.5f, 6), new PointF(12.5f, 6), new PointF(11.5f, 15), new PointF(4.5f, 15) });
                            break;
                        case "eye":
                            g.FillEllipse(b, 1, 4, 14, 8);
                            using (var hole = new SolidBrush(Color.White)) g.FillEllipse(hole, 5.5f, 5.5f, 5, 5);
                            break;
                        case "today":
                            g.FillRectangle(b, 1.5f, 3, 13, 12);
                            using (var page = new SolidBrush(Color.White)) g.FillRectangle(page, 3.5f, 7, 9, 6);
                            break;
                        case "open":
                            g.FillPolygon(b, new[] { new PointF(3, 5.5f), new PointF(13, 5.5f), new PointF(8, 11.5f) });
                            break;
                        default:
                            g.FillPolygon(b, new[] { new PointF(5.5f, 3), new PointF(11.5f, 8), new PointF(5.5f, 13) });
                            break;
                    }
                }
                g.Restore(saved);
            }

            private int RowAt(Point p)
            {
                for (int i = rows.Count - 1; i >= 0; i--) if (!rows[i].Header && rows[i].Box.Contains(p)) return i;   // 뒤 줄이 위에 그려짐
                return -1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int at = RowAt(e.Location);
                if (at == hot) return;
                hot = at;
                Cursor = at < 0 ? Cursors.Default : Cursors.Hand;
                main.Tip.SetToolTip(this, at < 0 ? "" : rows[at].Tip ?? L.F("{0} 폴더를 지금 칸에서 열어요.", rows[at].Text));
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                int delta = -e.Delta / 2;
                if (SkinFileList.SmoothScrollOn && !Motion.Reduced && !SystemInformation.HighContrast)
                {
                    if (smoothRem * delta < 0) smoothRem = 0;
                    smoothRem = Math.Max(-360, Math.Min(360, smoothRem + delta));
                    if (!smoothTimer.Enabled) smoothTimer.Start();
                    return;
                }
                StepScroll(delta);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left) return;
                int at = RowAt(e.Location);
                if (at >= 0) Open(rows[at]);
            }

            // 줄 글자로 누르기(시험에서도 씀)
            internal void Open(string label)
            {
                Fill();
                Row r = rows.FirstOrDefault(x => !x.Header && x.Text == label);
                if (r != null) Open(r);
                Invalidate();
            }

            private void Open(Row r)
            {
                if (r.Run != null) { r.Run(); return; }
                if (r.TreeSwitch) { main.DashTreeOpen = !main.DashTreeOpen; main.DashSyncSide(); }
                else if (r.Path != null) main.GoActive(r.Path);
                RefreshIfChanged();
            }
        }
    }
}
