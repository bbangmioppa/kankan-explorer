using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKanView
{
    // 후보 (item 998 · 윗줄 ① '화면 단추 하나'): 윗줄 단추 18개를 5개로.
    //   왼쪽 [화면 ▾] 하나(칸 모양 6 · 미리보기 자리 4 · 목록 모양 3을 그림으로 고르면 바로 적용, 창은 안 닫힘) / 오른쪽 [전체 검색] [오늘 판] [휴지통] [더보기]
    //   서랍 접기·폴더 목록·사용법·설정은 [더보기] 맨 위로. 단추를 없애지 않고 숨기기만 하며, 눌렀을 때 하는 일은 칸칸 본체의 것을 그대로 부른다.
    //   기본 고정 단추(사용법|폴더 목록|미리보기)는 비운다 — 직접 바꾼 고정은 그대로 윗줄에 보인다. 끄기: data\kankanview.txt 에 screenmenu=0
    static class ScreenMenu
    {
        const string DefaultPins = "사용법|폴더 목록|미리보기";
        static readonly string[] SpotNames = { "오른쪽", "왼쪽", "아래", "접기" };
        static readonly string[] LookNames = { "줄 구분 목록", "자세히 보기", "큰 아이콘" };
        static readonly int[] Modes = { 1, 2, 21, 3, 31, 4 };
        static readonly string[] ModeNames = { "1칸", "좌우 2칸", "상하 2칸", "왼쪽 큰 3칸", "위쪽 큰 3칸", "4칸" };
        static ToolStrip bar; static ToolStripDropDownItem more, settings; static ToolStripDropDownButton screen; static ToolStripDropDown drop; static ScreenPanel panel;
        static ToolStripMenuItem drawerItem, treeItem, helpItem, settingsItem; static ToolStripSeparator topSep;
        static readonly List<ToolStripItem> hidden = new List<ToolStripItem>();
        static readonly List<ToolStripItem> mirrors = new List<ToolStripItem>();
        static bool fixing;

        public static bool Installed { get { return screen != null; } }

        public static void Install()
        {
            if (!Prefs.On("screenmenu")) return;
            more = (ToolStripDropDownItem)View.Get(View.Main, "moreButton"); bar = more.Owner; if (bar == null) return;
            FixPins();
            var drawer = Field("dashDrawerButton");
            var kill = new List<ToolStripItem>(); kill.Add(drawer);
            kill.AddRange(List("dashPaneButtons")); kill.Add(Field("layoutPicker")); kill.Add(Field("lookButton")); kill.Add(Field("dashPreviewLabel")); kill.AddRange(List("dashSpotButtons"));
            foreach (var i in bar.Items.Cast<ToolStripItem>().ToList())
                if (i.Alignment == ToolStripItemAlignment.Right && (i.Text == "스킨" || i.Text == "설명서" || i.Text == "설정") && i != more) kill.Add(i);
            settings = bar.Items.Cast<ToolStripItem>().OfType<ToolStripDropDownItem>().FirstOrDefault(i => i.Text == "설정" && i.Alignment == ToolStripItemAlignment.Right);
            int at = drawer == null ? 2 : Math.Max(0, bar.Items.IndexOf(drawer));
            BuildScreen(at);
            foreach (var i in bar.Items.Cast<ToolStripItem>().Where(i => i.Alignment == ToolStripItemAlignment.Right && i != more && (i.Text == "전체 검색" || i.Text == "휴지통" || (i.Text ?? "").StartsWith("오늘 판"))))
                { i.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText; i.TextImageRelation = TextImageRelation.ImageBeforeText; }      // 그림만 있던 오른쪽 단추에 이름을 붙임
            foreach (var i in kill) if (i != null) Hide(i);
            // 두 번째 가름선(칸 모양·미리보기 줄과 고정 단추 사이)은 고정 단추가 있을 때만 보임
            var seps = bar.Items.Cast<ToolStripItem>().Where(i => i is ToolStripSeparator && i.Alignment == ToolStripItemAlignment.Left).ToList();
            if (seps.Count >= 2) { var s2 = seps[1]; Hide(s2, () => !OptionalButtons().Any(b => b.Visible && b.Alignment == ToolStripItemAlignment.Left)); foreach (ToolStripItem b in OptionalButtons()) b.VisibleChanged += (s, e) => { fixing = true; try { s2.Visible = OptionalButtons().Any(x => x.Visible && x.Alignment == ToolStripItemAlignment.Left); } finally { fixing = false; } }; }
            BuildMore();
        }

        // ── 고정 단추: 기본값이면 비움 ──
        static void FixPins()
        {
            try
            {
                string pins = (string)View.Get(View.Main, "toolbarPins");
                if (pins == DefaultPins) { View.Set(View.Main, "toolbarPins", ""); View.Call(View.Main, "ApplyToolbarPins"); }
            }
            catch (Exception e) { View.Log("윗줄 고정: " + e.Message); }
        }
        static IEnumerable<ToolStripItem> OptionalButtons()
        {
            try { return ((System.Collections.IEnumerable)View.Get(View.Main, "optionalButtons")).Cast<ToolStripItem>().ToList(); } catch { return new ToolStripItem[0]; }
        }
        // ── 숨기기: 칸칸 본체가 다시 켜도 도로 숨김 ──
        static void Hide(ToolStripItem i) { Hide(i, () => true); }
        static void Hide(ToolStripItem i, Func<bool> when)
        {
            if (i == null || hidden.Contains(i)) return; hidden.Add(i); i.Visible = !when();
            i.VisibleChanged += (s, e) => { if (!fixing && i.Visible && when()) { fixing = true; try { i.Visible = false; } finally { fixing = false; } } };
        }
        static ToolStripItem Field(string name) { try { return View.Get(View.Main, name) as ToolStripItem; } catch { return null; } }
        static IEnumerable<ToolStripItem> List(string name)
        {
            try { return ((System.Collections.IEnumerable)View.Get(View.Main, name)).Cast<object>().OfType<ToolStripItem>().ToList(); } catch { return new ToolStripItem[0]; }
        }
        // 숨은 단추도 눌러 주기 (PerformClick 은 숨은 단추에는 안 먹음)
        static void Fire(ToolStripItem i)
        {
            if (i == null) return;
            typeof(ToolStripItem).GetMethod("OnClick", View.All).Invoke(i, new object[] { EventArgs.Empty });
        }
        static ToolStripItem Bar(string text) { return bar.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == text); }

        // ── [화면 ▾] ──
        static void BuildScreen(int at)
        {
            panel = new ScreenPanel();
            var host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = panel.Size };
            drop = new ToolStripDropDown { AutoClose = true, Padding = Padding.Empty, DropShadowEnabled = true };
            drop.Items.Add(host);
            screen = new ToolStripDropDownButton("화면") { Name = "screenButton", DropDown = drop, DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, ImageScaling = ToolStripItemImageScaling.None, ToolTipText = "화면 모양 고르기: 칸 모양 · 미리보기 자리 · 목록 모양", AccessibleName = "화면" };
            screen.Image = Glyph();
            screen.DropDownOpening += (s, e) => { try { screen.Image = Glyph(); panel.Reload(); } catch (Exception ex) { View.Log("화면 단추: " + ex.Message); } };
            drop.Closed += (s, e) => { };
            bar.Items.Insert(Math.Min(at, bar.Items.Count), screen);
        }
        static Image Glyph()
        {
            var b = new Bitmap(18, 16);
            using (var g = Graphics.FromImage(b))
            using (var p = new Pen(Theme.Text, 1.4f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawRectangle(p, 1.5f, 1.5f, 14, 12); g.DrawLine(p, 8.5f, 1.5f, 8.5f, 13.5f); g.DrawLine(p, 1.5f, 7.5f, 15.5f, 7.5f);
            }
            return b;
        }

        // 눌렀을 때 하는 일 (칸칸 본체의 것을 그대로 부름)
        internal static void SetLayout(int mode) { View.Call(View.Main, "ApplyLayout", mode); }
        internal static void SetSpot(string name)
        {
            var b = List("dashSpotButtons").FirstOrDefault(i => i.Text == name); Fire(b);
        }
        internal static void SetLook(string name)
        {
            var look = Field("lookButton") as ToolStripDropDownItem; if (look == null) return;
            try { typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", View.All).Invoke(look, new object[] { EventArgs.Empty }); } catch { }      // 본체가 쓰는 쪽 표시를 먼저 갱신
            Fire(look.DropDownItems.Cast<ToolStripItem>().FirstOrDefault(i => (i.Text ?? "").Replace("&", "") == name));
        }
        internal static int CurrentMode() { try { return (int)View.Get(View.Main, "layoutMode"); } catch { return 0; } }
        internal static string CurrentSpot()
        {
            foreach (var b in List("dashSpotButtons")) { var tb = b as ToolStripButton; if (tb != null && tb.Checked) return tb.Text; }
            return "";
        }
        internal static string CurrentLook()
        {
            var look = Field("lookButton"); string t = look == null ? "" : look.Text ?? ""; int i = t.IndexOf(": ");
            return i >= 0 ? t.Substring(i + 2) : t;
        }

        // ── [더보기] 맨 위 ──
        static void BuildMore()
        {
            drawerItem = new ToolStripMenuItem("서랍 펼치기", null, (s, e) => View.Call(View.Main, "ToggleDrawer"));
            treeItem = new ToolStripMenuItem("폴더 목록", null, (s, e) => Fire(Bar("폴더 목록") ?? Field("treeButton")));
            helpItem = new ToolStripMenuItem("사용법", null, (s, e) => Fire(Bar("사용법")));
            settingsItem = new ToolStripMenuItem("설정");
            if (settings != null)
            {
                settingsItem.DropDown = settings.DropDown;
                settingsItem.DropDownOpening += (s, e) => { try { typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", View.All).Invoke(settings, new object[] { EventArgs.Empty }); } catch { } };
            }
            else settingsItem.Enabled = false;
            topSep = new ToolStripSeparator();
            mirrors.AddRange(new ToolStripItem[] { drawerItem, treeItem, helpItem, settingsItem, topSep });
            for (int k = 0; k < mirrors.Count; k++) more.DropDownItems.Insert(k, mirrors[k]);
            // 스킨·설명서는 윗줄에서 숨겼으니 더보기에 같은 이름이 없으면 넣어 준다
            foreach (string name in new[] { "스킨", "설명서" })
            {
                var src = Bar(name); if (src == null || src == more || src.Alignment != ToolStripItemAlignment.Right || more.DropDownItems.Cast<ToolStripItem>().Any(x => x.Text == name)) continue;
                var s2 = src; var mi = new ToolStripMenuItem(name, s2.Image, (s, e) => Fire(s2)) { ToolTipText = s2.ToolTipText };
                more.DropDownItems.Insert(mirrors.Count - 1 + 0, mi); mirrors.Insert(mirrors.Count - 1, mi);
            }
            more.DropDownOpening += (s, e) => { try { SyncMore(); } catch (Exception ex) { View.Log("더보기: " + ex.Message); } };
        }
        static void SyncMore()
        {
            var drawer = Field("dashDrawerButton"); string t = drawer == null ? "" : drawer.Text ?? "";
            drawerItem.Text = t.Contains("접") ? "서랍 접기" : "서랍 펼치기";
            var tree = (Bar("폴더 목록") as ToolStripButton) ?? Field("treeButton") as ToolStripButton; treeItem.Checked = tree != null && tree.Checked;
            // 본체가 만든 같은 이름 줄은 맨 위에 새로 만든 줄이 있으니 숨김
            foreach (ToolStripItem i in more.DropDownItems) if (!mirrors.Contains(i) && (i.Text == "사용법" || i.Text == "폴더 목록") && i.Tag is ToolStripButton) i.Visible = false;
            // 미리보기·줄 구분은 [화면 ▾] 창이 대신하니 더보기에서는 뺌 (단축키 F7·F8·메뉴는 그대로)
            foreach (ToolStripItem i in more.DropDownItems) if (!mirrors.Contains(i) && (i.Text == "미리보기" || i.Text == "줄 구분") && i.Tag is ToolStripButton) i.Visible = false;
        }

        // ── 시험용 ──
        public static string TestState()
        {
            return "모양=" + CurrentMode() + " 자리=" + CurrentSpot() + " 목록=" + CurrentLook() + " 서랍=" + (Field("dashDrawerButton") == null ? "?" : Field("dashDrawerButton").Text) + " 폴더목록=" + ((Field("treeButton") as ToolStripButton) != null && ((ToolStripButton)Field("treeButton")).Checked) + " 미리보기켜짐=" + View.Get(View.Main, "showPreview") + " 자리값=" + View.Get(View.Main, "previewSpot") + " 고정=" + (string)View.Get(View.Main, "toolbarPins");
        }
        public static string TestBar() { return string.Join(" | ", bar.Items.Cast<ToolStripItem>().Select(i => i.GetType().Name + ":" + i.Text + ":" + (i.Visible ? "V" : "-") + (i.Available ? "A" : "-")).ToArray()); }
        public static string TestSettings() { more.ShowDropDown(); settingsItem.ShowDropDown(); string t = TestTree(settingsItem.DropDownItems, "  "); settingsItem.HideDropDown(); more.DropDown.Close(); return t; }
        public static void TestOpen() { screen.ShowDropDown(); }
        public static void TestClose() { drop.Close(); }
        public static bool TestOpened { get { return drop != null && drop.Visible; } }
        public static bool TestAutoClose { get { return drop.AutoClose; } }
        public static bool TestEsc() { return panel.TestEsc(); }
        public static void TestShot(string path)
        {
            using (var bmp = new Bitmap(drop.Width, drop.Height)) { drop.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size)); bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png); }
        }
        public static bool TestPick(string kind, string key)
        {
            return panel.TestPick(kind, key);
        }
        public static string TestTree(ToolStripItemCollection items, string pad)
        {
            var sb = new System.Text.StringBuilder();
            foreach (ToolStripItem i in items)
            {
                sb.AppendLine(pad + (i is ToolStripSeparator ? "----" : i.Text) + (i.Available ? "" : " [숨김]") + ((i as ToolStripMenuItem) != null && ((ToolStripMenuItem)i).Checked ? " ✓" : ""));
                var d = i as ToolStripDropDownItem; if (d != null && d.HasDropDownItems && pad.Length < 4) sb.Append(TestTree(d.DropDownItems, pad + "    "));
            }
            return sb.ToString();
        }

        // ── 그림으로 고르는 칸 ──
        sealed class ScreenPanel : Control
        {
            struct Hit { public Rectangle R; public string Kind, Key; }
            readonly List<Hit> hits = new List<Hit>(); int hot = -1; float s = 1f;
            int mode; string spot = "", look = "";
            static readonly RectangleF[][] LayoutIcons = {
                new[] { new RectangleF(0, 0, 1, 1) },
                new[] { new RectangleF(0, 0, .5f, 1), new RectangleF(.5f, 0, .5f, 1) },
                new[] { new RectangleF(0, 0, 1, .5f), new RectangleF(0, .5f, 1, .5f) },
                new[] { new RectangleF(0, 0, .5f, 1), new RectangleF(.5f, 0, .5f, .5f), new RectangleF(.5f, .5f, .5f, .5f) },
                new[] { new RectangleF(0, 0, 1, .5f), new RectangleF(0, .5f, .5f, .5f), new RectangleF(.5f, .5f, .5f, .5f) },
                new[] { new RectangleF(0, 0, .5f, .5f), new RectangleF(.5f, 0, .5f, .5f), new RectangleF(0, .5f, .5f, .5f), new RectangleF(.5f, .5f, .5f, .5f) } };
            // 미리보기 자리 그림: 앞 칸이 칸 자리, 뒤 칸이 미리보기(진하게)
            static readonly RectangleF[][] SpotIcons = {
                new[] { new RectangleF(0, 0, .66f, 1), new RectangleF(.66f, 0, .34f, 1) },
                new[] { new RectangleF(.34f, 0, .66f, 1), new RectangleF(0, 0, .34f, 1) },
                new[] { new RectangleF(0, 0, 1, .64f), new RectangleF(0, .64f, 1, .36f) },
                new[] { new RectangleF(0, 0, 1, 1) } };

            public ScreenPanel()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                s = Theme.Dpi; Size = new Size((int)(402 * s), (int)(290 * s)); TabStop = false; Cursor = Cursors.Default;
                AccessibleName = "화면 모양 고르기"; AccessibleRole = AccessibleRole.Grouping;
            }
            public void Reload() { s = Theme.Dpi; Size = new Size((int)(402 * s), (int)(290 * s)); mode = CurrentMode(); spot = CurrentSpot(); look = CurrentLook(); Invalidate(); }
            int Px(float v) { return (int)Math.Round(v * s); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                Color sf = Theme.Surface, tx = Theme.Text, mu = Theme.Muted, ac = Theme.Accent, ln = Theme.Divider, fl = Theme.Field;
                g.Clear(Theme.Dark ? Theme.Toolbar : Color.White); hits.Clear();      // 창 바탕 = 카드색, 안의 칸 바탕은 sf(=BG)
                Font small = Theme.Ui(9f, FontStyle.Regular), sbold = Theme.Ui(9f, FontStyle.Bold), norm = Theme.Ui(9.5f, FontStyle.Regular), bold = Theme.Ui(9.5f, FontStyle.Bold);      // 본체가 돌려주는 글꼴은 공용이라 닫지 않는다
                if (Width < 200) return;
                using (var bp = new Pen(ln)) g.DrawRectangle(bp, 0, 0, Width - 1, Height - 1);      // 바깥 1px 테두리
                using (var muted = new SolidBrush(mu))
                {
                    var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, };
                    int pad = Px(12), gap = Px(6), y = pad, w = Width - pad * 2;
                    // 칸 모양
                    g.DrawString("칸 모양", small, muted, pad, y); y += Px(20);
                    int tw = (w - gap * 5) / 6, th = Px(76);
                    for (int i = 0; i < Modes.Length; i++)
                    {
                        var r = new Rectangle(pad + i * (tw + gap), y, tw, th); bool on = Modes[i] == mode;
                        Tile(g, r, on, Add(r, "mode", Modes[i].ToString()));
                        Icon(g, new Rectangle(r.X + (r.Width - Px(36)) / 2, r.Y + Px(9), Px(36), Px(26)), LayoutIcons[i], -1, on, ac, tx, sf);
                        using (var tb = new SolidBrush(tx)) g.DrawString(ModeNames[i], on ? sbold : small, tb, new RectangleF(r.X + 1, r.Y + Px(38), r.Width - 2, th - Px(40)), center);
                    }
                    y += th + Px(12);
                    // 미리보기 자리
                    g.DrawString("미리보기 자리", small, muted, pad, y); y += Px(20);
                    int sw = (w - gap * 3) / 4;
                    for (int i = 0; i < SpotNames.Length; i++)
                    {
                        var r = new Rectangle(pad + i * (sw + gap), y, sw, th); bool on = SpotNames[i] == spot;
                        Tile(g, r, on, Add(r, "spot", SpotNames[i]));
                        Icon(g, new Rectangle(r.X + (r.Width - Px(44)) / 2, r.Y + Px(9), Px(44), Px(26)), SpotIcons[i], i == 3 ? 0 : 1, on, ac, tx, sf);
                        using (var tb = new SolidBrush(tx)) g.DrawString(SpotNames[i], on ? bold : norm, tb, new RectangleF(r.X, r.Y + Px(38), r.Width, th - Px(40)), center);
                    }
                    y += th + Px(12);
                    // 목록 모양
                    g.DrawString("목록 모양", small, muted, pad, y); y += Px(20);
                    int segW = w / 3, segH = Px(30), x0 = pad;
                    var all = new Rectangle(x0, y, w, segH);
                    using (var path = Theme.Round(all, Px(6))) { using (var b = new SolidBrush(sf)) g.FillPath(b, path); using (var p = new Pen(ln)) g.DrawPath(p, path); }
                    for (int i = 0; i < LookNames.Length; i++)
                    {
                        var r = new Rectangle(x0 + i * segW, y, i == 2 ? w - segW * 2 : segW, segH); bool on = LookNames[i] == look; int k = Add(r, "look", LookNames[i]);
                        if (on) using (var path = Theme.Round(new RectangleF(r.X, r.Y, r.Width, r.Height), Px(6))) using (var b = new SolidBrush(ac)) g.FillPath(b, path);
                        else if (k == hot) using (var b = new SolidBrush(fl)) g.FillRectangle(b, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
                        if (i > 0 && !on && LookNames[i - 1] != look) using (var p = new Pen(ln)) g.DrawLine(p, r.X, r.Y + Px(6), r.X, r.Bottom - Px(6));
                        using (var b = new SolidBrush(on ? Strip.Ink(Color.White, ac) : tx)) g.DrawString(LookNames[i], on ? bold : norm, b, new RectangleF(r.X, r.Y, r.Width, r.Height), center);
                    }
                }
            }
            int Add(Rectangle r, string kind, string key) { hits.Add(new Hit { R = r, Kind = kind, Key = key }); return hits.Count - 1; }
            void Tile(Graphics g, Rectangle r, bool on, int idx)
            {
                Color sf = Theme.Surface, ac = Theme.Accent;
                using (var path = Theme.Round(new RectangleF(r.X, r.Y, r.Width, r.Height), Px(6)))
                {
                    using (var b = new SolidBrush(on ? Theme.Mix(ac, sf, 0.88) : idx == hot ? Theme.Field : sf)) g.FillPath(b, path);
                    using (var p = new Pen(on ? ac : Theme.Divider, on ? 2f : 1f)) g.DrawPath(p, path);
                }
            }
            // 칸 그림: strong>=0 이면 그 번호부터 진하게(미리보기), 없으면(-1) 모두 같은 색
            void Icon(Graphics g, Rectangle box, RectangleF[] parts, int strong, bool on, Color ac, Color tx, Color sf)
            {
                int gap = Math.Max(2, Px(2));
                for (int i = 0; i < parts.Length; i++)
                {
                    var p = parts[i]; var r = new RectangleF(box.X + p.X * box.Width, box.Y + p.Y * box.Height, p.Width * box.Width, p.Height * box.Height); r.Inflate(-gap / 2f, -gap / 2f);
                    bool pv = strong >= 0 && (strong == 0 ? true : i >= 1);
                    Color c = strong < 0 ? (on ? ac : Theme.Mix(tx, sf, 0.62)) : pv ? (on ? ac : Theme.Mix(tx, sf, 0.6)) : (on ? Theme.Mix(ac, sf, 0.5) : Theme.Mix(tx, sf, 0.82));
                    if (strong == 0) c = on ? Theme.Mix(ac, sf, 0.55) : Theme.Mix(tx, sf, 0.82);
                    using (var path = Theme.Round(r, Px(2.5f))) using (var b = new SolidBrush(c)) g.FillPath(b, path);
                }
            }
            int At(Point p) { for (int i = 0; i < hits.Count; i++) if (hits[i].R.Contains(p)) return i; return -1; }
            protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { if (hot >= 0) { hot = -1; Invalidate(); } base.OnMouseLeave(e); }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e); if (e.Button != MouseButtons.Left) return; int h = At(e.Location); if (h < 0) return;
                Do(hits[h].Kind, hits[h].Key);
            }
            void Do(string kind, string key)
            {
                try
                {
                    if (kind == "mode") SetLayout(int.Parse(key)); else if (kind == "spot") SetSpot(key); else if (kind == "look") SetLook(key);
                }
                catch (Exception ex) { View.Log("화면 단추 고르기 " + kind + " " + key + ": " + ex); }
                // 칸칸 본체가 다 바꾼 뒤의 모습으로 다시 그림 (창은 닫지 않음)
                BeginInvoke(new Action(() => { Reload(); }));
            }
            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == Keys.Escape) { drop.Close(); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            public bool TestEsc() { var m = new Message(); var f = typeof(Control).GetMethod("ProcessCmdKey", View.All); f.Invoke(this, new object[] { m, Keys.Escape }); return !drop.Visible; }
            public bool TestPick(string kind, string key) { Do(kind, key); return true; }
        }
    }
}
