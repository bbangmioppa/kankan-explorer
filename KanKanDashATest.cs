// 시험 전용(part=dasha): v1.9.8 A안 4칸 대시보드 — 서랍 접기(Ctrl+B)·미리보기 자리 단추·[열기][★ 고정][경로 복사]·
// Tab 다음 칸·4칸 스킨/어두운 화면·화면 꾸미기(끌어 옮기기·저장·취소·기본값)·저장 값
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void DashATest()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            string dir = Path.Combine(work, "dasha");
            Directory.CreateDirectory(dir);
            string txt = Path.Combine(dir, "자재표_메모.txt");
            File.WriteAllText(txt, "4칸 대시보드 시험\n전선 120m\n차단기 4개", Encoding.UTF8);
            Session("layout=4", "welcome=0", "pane0=0\t" + dir, "pane1=0\t" + dir, "pane2=0\t" + work, "pane3=0\t" + dir, "showPreview=1");
            using (var form = Open())
            {
                Offscreen(form, 1440, 860);
                Pump(800);
                Func<string, object> get = n => { var f = typeof(MainForm).GetField(n, inner); if (f != null) return f.GetValue(form); var p = typeof(MainForm).GetProperty(n, inner); return p == null ? null : p.GetValue(form, null); };
                Func<string, object[], object> call = (n, a) => typeof(MainForm).GetMethod(n, inner).Invoke(form, a);
                Shot(form, "198_4칸_전(예전배치)");

                form.SetDashboard(true); Pump(1200);
                Check("새 배치를 켜면 4칸 대시보드도 켜짐(dashA)", (bool)get("dashA"), "");
                var bar = (ToolStrip)get("dashBar");
                var hint = (ToolStripStatusLabel)get("dashHint");
                Check("상태 줄 오른쪽에 'Tab 다음 칸 · Ctrl+B 서랍 · Ctrl+Z 되돌리기'", hint != null && hint.Visible && L.Ko(hint.Text).Contains("Ctrl+B"), hint == null ? "없음" : hint.Text);
                var spots = (List<ToolStripButton>)get("dashSpotButtons");
                Check("윗줄에 미리보기 [왼쪽][오른쪽][아래][접기]", spots.Count == 4 && spots.All(b => b.Owner == bar && b.Available), String.Join(",", spots.Select(b => b.Text)));
                var previewButton = (ToolStripButton)get("previewButton");
                Pump(1000);   // DashSync 한 번 이상
                Check("예전 [미리보기] 켜고 끄기 단추는 숨김(새 단추가 대신)", !previewButton.Available, "");
                var drawer = (ToolStripButton)get("dashDrawerButton");
                Check("윗줄 맨 앞에 [서랍 접기] 단추", drawer.Owner == bar && bar.Items.IndexOf(drawer) == 2, "자리 " + bar.Items.IndexOf(drawer));
                Shot(form, "198_4칸_오른쪽");

                // 서랍 접기
                var sidebar = (Control)get("sidebar");
                int wide = sidebar.Width;
                form.ToggleDrawer(); Pump(500);
                float k = form.DeviceDpi / 96f;
                Check("Ctrl+B(서랍 접기) → 아이콘 줄만 남음", form.DashRail && sidebar.Width <= (int)(60 * k), wide + " → " + sidebar.Width);
                bool viaKey = (bool)call("DashKey", new object[] { Keys.B, Keys.Control, false });
                Pump(500);
                Check("Ctrl+B 키로 다시 펴짐(원래 너비)", viaKey && !form.DashRail && Math.Abs(sidebar.Width - wide) <= 4, "너비 " + sidebar.Width + " / 전 " + wide);
                form.ToggleDrawer(); Pump(500);

                // 미리보기 자리
                call("DashPreviewSpot", new object[] { "bottom" }); Pump(400);
                Check("[아래] → 미리보기가 아래에 열림", (string)get("previewSpot") == "bottom" && (bool)get("showPreview") && spots.First(b => (string)b.Tag == "bottom").Checked, (string)get("previewSpot"));
                Shot(form, "198_4칸_아래_서랍접음");
                call("DashPreviewSpot", new object[] { "off" }); Pump(300);
                Check("[접기] → 미리보기 닫힘 · [접기]에 표시", !(bool)get("showPreview") && spots.First(b => (string)b.Tag == "off").Checked, "");
                call("DashPreviewSpot", new object[] { "left" }); Pump(400);
                Check("[왼쪽] → 미리보기가 다시 열리고 왼쪽", (string)get("previewSpot") == "left" && (bool)get("showPreview"), (string)get("previewSpot"));
                form.ToggleDrawer(); Pump(500);
                Shot(form, "198_4칸_왼쪽");
                call("DashPreviewSpot", new object[] { "right" }); Pump(400);

                // 미리보기 아래 단추
                var preview = (PreviewPanel)get("preview");
                var actions = (FlowLayoutPanel)get("dashActions");
                ((Timer)get("previewTimer")).Stop();   // 칸에서 고른 것(없음)으로 다시 덮지 않게
                preview.ShowFiles(new[] { txt }); Pump(800);
                Check("파일 하나를 보면 [열기][★ 고정][경로 복사]가 보임", actions.Visible && actions.Controls.Count == 3 && preview.ShownFile == txt,
                    String.Join(",", actions.Controls.Cast<Control>().Select(c => c.Text)));
                Check("단추 줄이 미리보기 아래쪽 가장자리", actions.Bottom >= preview.ClientSize.Height - preview.Padding.Bottom - 2 && actions.Height > 10, "위치 " + actions.Bounds + " / 미리보기 " + preview.ClientSize);
                try
                {
                    ((Control)actions.Controls[2]).GetType().GetMethod("OnClick", inner).Invoke(actions.Controls[2], new object[] { EventArgs.Empty });
                    Pump(200);
                    Check("[경로 복사] → 파일 전체 경로가 복사됨", Clipboard.GetText() == txt, Clipboard.GetText());
                }
                catch (Exception ex) { Note("클립보드 시험 건너뜀: " + ex.Message); }
                Shot(form, "198_4칸_미리보기단추");
                preview.ShowFiles(new[] { txt, txt + "x" }); Pump(300);
                Check("4칸에서 여러 개를 고르면 단추를 잠시 쓸 수 없음", actions.Visible && actions.Controls.Cast<Control>().All(c => !c.Enabled), "");
                preview.ShowFiles(new[] { txt }); Pump(300);

                // Tab 다음 칸
                var panes = (Pane[])get("panes");
                form.SetActive(panes[0], false); Pump(200);
                bool tab = (bool)call("DashKey", new object[] { Keys.Tab, Keys.None, true });
                Check("파일 목록에서 Tab → 다음 칸(2번)", tab && form.Active == panes[1], "지금 " + Array.IndexOf(panes, form.Active));
                call("DashKey", new object[] { Keys.Tab, Keys.Shift, true });
                Check("Shift+Tab → 앞 칸(1번)", form.Active == panes[0], "");
                form.SetActive(panes[3], false);
                call("DashKey", new object[] { Keys.Tab, Keys.None, true });
                Check("4번 칸에서 Tab → 1번으로 돌아옴", form.Active == panes[0], "");
                Check("목록 밖(inView 아님)의 Tab은 그대로 둠", !(bool)call("DashKey", new object[] { Keys.Tab, Keys.None, false }), "");

                // 4칸 스킨·어두운 화면
                form.DashUseSkin(40); Pump(800);
                Color ink = ExplorerTheme.Accent(0);
                Check("4칸 스킨 '먹' → 강조색 남색(#3B5B8C)", ink.ToArgb() == Color.FromArgb(0x3B, 0x5B, 0x8C).ToArgb(), ink.Name);
                var gear = (ToolStripDropDownButton)get("dashGear");
                call("DashGearItems", null);
                Check("[설정]에 4칸 스킨·어두운 화면·화면 꾸미기", gear.DropDownItems.Cast<ToolStripItem>().Any(i => L.Ko(i.Text) == "어두운 화면") && gear.DropDownItems.Cast<ToolStripItem>().Any(i => L.Ko(i.Text).StartsWith("화면 꾸미기")), "");
                var dark = gear.DropDownItems.Cast<ToolStripItem>().First(i => L.Ko(i.Text) == "어두운 화면");
                dark.PerformClick(); Pump(800);
                Check("어두운 화면 → 바탕이 어두움 · 같은 '먹' 색 계열", ExplorerTheme.Surface.GetBrightness() < .25f && ExplorerTheme.Accent(0).B > ExplorerTheme.Accent(0).R, ExplorerTheme.Surface.Name + " / " + ExplorerTheme.Accent(0).Name);
                Shot(form, "198_4칸_어두운");
                call("DashGearItems", null);
                gear.DropDownItems.Cast<ToolStripItem>().First(i => L.Ko(i.Text) == "어두운 화면").PerformClick(); Pump(600);
                Check("다시 누르면 밝은 화면(먹)", ExplorerTheme.Surface.GetBrightness() > .8f, ExplorerTheme.Surface.Name);
                form.DashUseSkin(0); Pump(600);

                // 화면 꾸미기
                form.ShowDashCustomize(); Pump(500);
                var dlg = form.dashCustom;
                Check("화면 꾸미기 창: 윗줄·서랍·안 쓰는 것 세 목록", dlg != null && dlg.TestTop.Items.Count >= 9 && dlg.TestSide.Items.Count == 4, dlg == null ? "없음" : dlg.TestTop.Items.Count + "/" + dlg.TestSide.Items.Count + "/" + dlg.TestUnused.Items.Count);
                Check("서랍 전용(즐겨찾기)은 윗줄로 못 옮김", !dlg.MoveKey("fav", 't', 0), "");
                Check("[전체 검색]을 서랍으로 옮김", dlg.MoveKey("search", 's', 0), "");
                Check("[오늘 판]은 안 쓰는 것으로", dlg.MoveKey("today", 'u', -1), "");
                Check("[보기 방식]을 맨 앞으로(순서 바꾸기)", dlg.MoveKey("look", 't', 0), "");
                Shot(dlg, "198_화면꾸미기");
                Check("바꾸면 '바뀜'으로 앎(X로 닫을 때 저장 물어봄)", dlg.Changed, "");
                dlg.Save(); Pump(800);
                var searchButton = (ToolStripItem)get("searchButton");
                var todayButton = (ToolStripItem)get("todayButton");
                var lookButton = (ToolStripItem)get("lookButton");
                Check("저장 → 윗줄에서 [전체 검색]·[오늘 판] 빠짐", !searchButton.Available && !todayButton.Available, "");
                Check("저장 → [보기 방식]이 윗줄 맨 앞", bar.Items.IndexOf(lookButton) == 2, "자리 " + bar.Items.IndexOf(lookButton));
                var nav = (MainForm.DashNav)get("dashNav");
                using (var bmp = new Bitmap(nav.Width, nav.Height)) nav.DrawToBitmap(bmp, new Rectangle(0, 0, nav.Width, nav.Height));   // 화면 밖 창은 그리기 신호가 안 와서 직접 그림
                var rows = (System.Collections.IList)typeof(MainForm.DashNav).GetField("rows", inner).GetValue(nav);
                Func<string, bool> hasRow = t => rows.Cast<object>().Any(r => L.Ko((string)r.GetType().GetField("Text").GetValue(r)) == t);
                Check("서랍에 '살펴보기 ▸ 전체 검색' 줄이 생김", hasRow("살펴보기") && hasRow("전체 검색"), String.Join("/", rows.Cast<object>().Select(r => (string)r.GetType().GetField("Text").GetValue(r))) + " · 보임 " + nav.Visible + " " + nav.Size);
                Pump(1000);
                Check("0.8초 갱신이 서랍으로 옮긴 휴지통 등을 다시 켜지 않음", !searchButton.Available, "");
                Shot(form, "198_4칸_꾸민뒤");

                // [취소]는 버림
                form.ShowDashCustomize(); Pump(300);
                dlg = form.dashCustom;
                dlg.MoveKey("drawer", 'u', -1);
                ((Button)dlg.Controls.Find("cancel", true)[0]).PerformClick(); Pump(300);
                var drawerBtn = (ToolStripItem)get("dashDrawerButton");
                Check("[취소] → 바꾼 것 버림(서랍 단추 그대로)", dlg.IsDisposed && drawerBtn.Available && form.DashTop.Contains("drawer"), "");

                // 저장 값
                call("SaveSession", null);
                string saved = File.ReadAllText(Path.Combine(Store.Dir, "session.txt"), Encoding.UTF8);
                Check("저장 파일에 윗줄·서랍 자리가 남음", saved.Contains("dashTop=look,") && saved.Contains("dashSide=search,") && !saved.Contains("today,") , saved.Split('\n').Where(l => l.StartsWith("dash")).Aggregate("", (a, l) => a + l.Trim() + " "));

                // 기본값으로
                form.ShowDashCustomize(); Pump(300);
                dlg = form.dashCustom;
                ((Button)dlg.Controls.Find("reset", true)[0]).PerformClick();
                dlg.Save(); Pump(600);
                Check("[기본값으로]+[저장] → 시안 그대로", String.Join(",", form.DashTop) == MainForm.DashTopDefault && String.Join(",", form.DashSide) == MainForm.DashSideDefault && searchButton.Available && todayButton.Available, String.Join(",", form.DashTop));

                // 끄면 예전 배치로
                form.ToggleDrawer(); Pump(400);
                form.SetDashboard(false); Pump(800);
                Check("새 배치를 끄면 대시보드도 꺼지고 서랍 너비·상태 줄 원래대로", !(bool)get("dashA") && !hint.Visible && sidebar.Width >= 160 && !actions.Visible, "너비 " + sidebar.Width);
                Check("끈 뒤 예전 줄에 [미리보기]·[전체 검색] 다시 보임", previewButton.Owner != bar && searchButton.Owner != bar && searchButton.Available, "");
                form.SetDashboard(true); Pump(800);
                Check("다시 켜도 잘 됨(서랍 접힘 상태 기억)", (bool)get("dashA") && form.DashRail, "");
                form.ToggleDrawer(); Pump(400);
                form.Close();
            }

            // 다시 열어도 기억
            using (var form = Open())
            {
                form.SetDashboard(true); Pump(800);
                Check("다시 열어도 서랍 펼침 상태·꾸민 자리 그대로", !form.DashRail && String.Join(",", form.DashTop) == MainForm.DashTopDefault, String.Join(",", form.DashTop));
                form.Close();
            }
        }
    }
}
#endif
