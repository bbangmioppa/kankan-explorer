// 시험 전용(part=layout): 새 배치를 켜고 끌 때 모양·기능·저장 값·스킨 대비
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        // 649·647·648: 장치 변경 때 드라이브 줄 바로 갱신 · 안 바뀌면 상태 글·글꼴·줄 목록을 새로 만들지 않음 · 그림은 그대로
        private static void DashPerfTest()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic;
            Session("layout=2", "welcome=0", "dashboard=0", "pane0=0\t" + work, "pane1=0\t" + work);
            using (var form = Open())
            {
                Pump(800);
                form.SetDashboard(true); Pump(1500);
                var nav = (MainForm.DashNav)typeof(MainForm).GetField("dashNav", inner).GetValue(form);
                Func<string, FieldInfo> f = n => typeof(MainForm.DashNav).GetField(n, inner);
                Func<string> shot = () => { using (var bmp = new Bitmap(Math.Max(1, nav.Width), Math.Max(1, nav.Height))) { nav.DrawToBitmap(bmp, new Rectangle(0, 0, nav.Width, nav.Height)); using (var ms = new MemoryStream()) { bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return Convert.ToBase64String(System.Security.Cryptography.SHA1.Create().ComputeHash(ms.ToArray())); } } };
                nav.Refresh(); Pump(300);
                string pic = shot();
                int s0 = nav.StateChanges, r0 = nav.RowFills, k0 = nav.FontMakes;
                Pump(6000);   // 0.8초 타이머 약 7번
                nav.Refresh(); nav.Refresh();
                Check("가만히 있으면 상태 글 새로 만들기 0번", nav.StateChanges - s0 == 0, "6초 동안 " + (nav.StateChanges - s0) + "번");
                Check("가만히 있으면 줄 목록 새로 만들기 0번", nav.RowFills - r0 == 0, "6초+그리기 2번 동안 " + (nav.RowFills - r0) + "번");
                Check("가만히 있으면 글꼴 새로 만들기 0번", nav.FontMakes - k0 == 0, "6초+그리기 2번 동안 " + (nav.FontMakes - k0) + "번");
                Check("그린 모양이 전과 같음", shot() == pic, "");

                // 649: 장치 변경 메시지 → 드라이브 줄 바로 다시 읽음
                f("drives").SetValue(nav, new KeyValuePair<string, long[]>[0]);
                f("drivesAt").SetValue(nav, DateTime.UtcNow);   // 60초 주기가 아직 아님
                SendMessage(form.Handle, 0x0219, (IntPtr)0x0007, IntPtr.Zero);
                Pump(800);
                var read = (KeyValuePair<string, long[]>[])f("drives").GetValue(nav);
                Check("장치 변경 메시지 → 드라이브 줄 바로 다시 읽음", read.Length > 0, "드라이브 " + read.Length + "개");
                Pump(1000);
                Check("다시 읽은 뒤 그림이 전과 같음", shot() == pic, "");

                // 읽는 중에 새 요청이 와도 버리지 않고 끝난 뒤 한 번 더 읽음
                f("drives").SetValue(nav, new KeyValuePair<string, long[]>[0]);
                f("reading").SetValue(nav, true);   // 읽는 중인 것처럼
                nav.ReadDrives();
                Check("읽는 중 온 요청을 기억함", (bool)f("again").GetValue(nav), "");
                typeof(MainForm.DashNav).GetMethod("ReadLoop", inner).Invoke(nav, null);   // 읽기가 끝나면 한 번 더 읽고 마침
                var again = (KeyValuePair<string, long[]>[])f("drives").GetValue(nav);
                Check("끝난 뒤 한 번 더 읽고 읽기 표시를 내림", again.Length > 0 && !(bool)f("reading").GetValue(nav) && !(bool)f("again").GetValue(nav), "드라이브 " + again.Length + "개");

                // 서로 다른 두 읽기 결과로 줄·툴팁이 실제로 갱신되는지: (가) 남은 공간만 다름 (나) 글·막대는 같고 경고(90%)만 다름
                const long GB = 1073741824L;
                Func<long, KeyValuePair<string, long[]>[]> one = free => new[] { new KeyValuePair<string, long[]>("Z:\\", new[] { 1000 * GB, free }) };
                var rowsF = f("rows");
                Func<int> diskAt = () => { var l = (System.Collections.IList)rowsF.GetValue(nav); for (int i = 0; i < l.Count; i++) { var p = l[i].GetType().GetField("Path"); if ((string)p.GetValue(l[i]) == "Z:\\") return i; } return -1; };
                Func<string> tip = () => { var l = (System.Collections.IList)rowsF.GetValue(nav); int i = diskAt(); return i < 0 ? "" : (string)l[i].GetType().GetField("Tip").GetValue(l[i]); };
                Func<double> used = () => { var l = (System.Collections.IList)rowsF.GetValue(nav); int i = diskAt(); return i < 0 ? -9 : (double)l[i].GetType().GetField("Used").GetValue(l[i]); };
                Action<long> apply = free => { f("drives").SetValue(nav, one(free)); Pump(1000); shot(); };
                Func<string> hotTip = () => { f("hot").SetValue(nav, diskAt()); return null; };
                apply(500 * GB);
                int r1 = nav.RowFills; string t1 = tip();
                hotTip();
                apply(300 * GB);
                Check("남은 공간이 다른 읽기 결과 → 줄을 다시 만들고 툴팁도 새 글", nav.RowFills > r1 && tip() != t1 && tip().Contains("300") && main_Tip(form, nav).Contains("300"), t1 + " → " + tip());
                apply(100 * GB + 1048576);   // 100GB·10% · 경고 아님
                int r2 = nav.RowFills; string t2 = tip(); double u2 = used();
                apply(100 * GB);   // 같은 글·같은 길이 · 90% 정확히 → 경고
                Check("경고 전·후만 다른 읽기 결과 → 줄을 다시 만듦", u2 < .9 && used() >= .9 && nav.RowFills > r2 && tip() == t2, "used " + u2.ToString("0.0000") + " → " + used().ToString("0.0000") + " · 다시 만들기 " + (nav.RowFills - r2) + "번");
                form.Close();
            }
        }

        private static string main_Tip(MainForm form, Control nav)
        {
            return form.Tip.GetToolTip(nav) ?? "";
        }

        private static double Ratio(Color a, Color b)
        {
            Func<Color, double> l = c =>
            {
                Func<int, double> f = v => v / 255.0 <= .03928 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + .055) / 1.055, 2.4);
                return .2126 * f(c.R) + .7152 * f(c.G) + .0722 * f(c.B);
            };
            double x = l(a), y = l(b);
            return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        }

        private static void LayoutTest()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic;
            Func<object, string, object> get = (o, n) => o.GetType().GetField(n, inner).GetValue(o);
            var applySkin = typeof(MainForm).GetMethod("ApplySelectedSkin", inner);
            Session("layout=4", "welcome=0", "dashboard=0", "previewSpot=sidebar", "pane0=0\t" + work, "pane1=0\t" + work, "pane2=0\t" + work, "pane3=0\t" + work);
            using (var form = Open())
            {
                Pump(800);
                var menu = form.Controls.OfType<MenuStrip>().First();
                var bar = (ToolStrip)get(form, "mainToolbar");
                var preview = (Control)get(form, "preview");
                var tree = (TreeView)get(form, "tree");
                Func<string> shape = () => String.Join(",", menu.Items.Cast<ToolStripItem>().Select(i => i.Text).ToArray()) + "|" +
                    String.Join(",", bar.Items.Cast<ToolStripItem>().Select(i => i.Text + ":" + i.Alignment + ":" + i.Available).ToArray()) + "|" +
                    menu.Visible + bar.Visible + tree.Visible + "|" + preview.Parent.Bounds + preview.Bounds;
                string before = shape();
                Shot(form, "layout_off");

                var early = new ToolStripButton("모듈 단추"); bar.Items.Add(early);
                before = shape();
                form.SetDashboard(true); Pump(1500);
                var dash = (ToolStrip)get(form, "dashBar");
                var gear = (ToolStripDropDownButton)get(form, "dashGear");
                var nav = (MainForm.DashNav)get(form, "dashNav");
                Check("켜면 윗줄 1층 · 예전 메뉴 줄과 도구줄은 숨김", dash.Visible && !menu.Visible && !bar.Visible && dash.Width == form.ClientSize.Width, dash.Bounds.ToString());
                Check("메뉴 8개가 모두 [설정] 안에", new[] { "파일", "보기", "즐겨찾기", "최근 폴더", "작업 세트", "설정", "도구", "도움말" }.All(n => gear.DropDownItems.Cast<ToolStripItem>().Any(i => i.Text.StartsWith(n))), gear.DropDownItems.Count.ToString());
                var shown = dash.Items.Cast<ToolStripItem>().Where(i => i.Available).Select(i => i.Text).ToArray();
                Check("윗줄에 꽂아 둔 [사용법]·[폴더 목록] 단추가 새 윗줄에도 있음", shown.Contains("사용법") && shown.Contains("폴더 목록"), String.Join(",", shown));
                Check("안 꽂은 [메모장] 단추는 안 보임", !shown.Contains("메모장"), "");
                var late = new ToolStripButton("늦은 모듈 단추"); bar.Items.Add(late); Pump(1500);
                Check("부가 모듈 단추는 켜기 전·후에 넣은 것 모두 새 윗줄에", early.Owner == dash && late.Owner == dash, "");
                Check("미리보기가 오른쪽 칸", preview.Parent == get(form, "previewHost") && ((Control)get(form, "previewHost")).Dock == DockStyle.Right, preview.Parent.Bounds.ToString());
                Check("저장 값은 내가 쓰던 미리보기 자리 그대로", form.TestSessionLines().Contains("previewSpot=sidebar"), "");
                Check("왼쪽 목록이 보이고 폴더 나무는 접힘", nav.Visible && !tree.Visible, nav.Bounds.ToString());
                var buttons = dash.Items.OfType<ToolStripButton>().ToList();
                Check("4칸 단추가 눌린 모양 · 칸 수 그대로", form.PaneCount == 4 && buttons.Any(b => b.Text == "4칸" && b.Checked), form.PaneCount.ToString());
                buttons.First(b => b.Text == "2칸").PerformClick(); Pump(300);
                Check("2칸 단추", form.PaneCount == 2, form.PaneCount.ToString());
                buttons.First(b => b.Text == "4칸").PerformClick(); Pump(300);
                Shot(form, "layout_on");

                // 메뉴가 [설정] 안으로 옮겨져도 항목이 그대로 일해야 함(단축키는 창이 직접 처리)
                int tabs = form.Active.Tabs.TabCount;
                var file = (ToolStripMenuItem)gear.DropDownItems.Cast<ToolStripItem>().First(i => i.Text.StartsWith("파일"));
                file.DropDownItems.Cast<ToolStripItem>().First(i => i.Text == "새 탭").PerformClick(); Pump(500);
                Check("[설정] → 파일 → 새 탭", form.Active.Tabs.TabCount == tabs + 1, tabs + " → " + form.Active.Tabs.TabCount);

                string sub = Path.Combine(work, "layout_sub");
                Directory.CreateDirectory(sub);
                var favorites = (List<string[]>)get(form, "favorites");
                favorites.Add(new[] { "시험 즐겨찾기", sub });
                nav.RefreshIfChanged(); nav.Refresh(); Pump(300);
                nav.Open("시험 즐겨찾기"); Pump(1200);
                Check("왼쪽 즐겨찾기를 누르면 지금 칸이 그 폴더로", String.Equals(form.Active.CurrentPath, sub, StringComparison.OrdinalIgnoreCase), form.Active.CurrentPath);
                favorites.RemoveAt(favorites.Count - 1);
                nav.Refresh(); nav.Open("폴더 나무 펼치기"); Pump(500);
                Check("폴더 나무 펼치기", tree.Visible && tree.Height > 100 && nav.Visible, tree.Bounds.ToString());
                Shot(form, "layout_tree");
                nav.Refresh(); nav.Open("폴더 나무 접기"); Pump(300);
                Check("폴더 나무 접기", !tree.Visible, "");

                for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                {
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = preset } });
                    Pump(250);
                    string name = SkinSettings.Presets[preset];
                    double a = Ratio(dash.ForeColor, dash.BackColor), b = Ratio(ExplorerTheme.Text, nav.BackColor), c = Ratio(ExplorerTheme.MutedText, nav.BackColor);
                    Check(name + " · 윗줄·왼쪽 글자 대비", a >= 4.5 && b >= 4.5 && c >= 3, a.ToString("0.0") + " / " + b.ToString("0.0") + " / " + c.ToString("0.0"));
                    Shot(form, "layout_skin_" + preset);
                }
                applySkin.Invoke(form, new object[] { new SkinSettings { Preset = 0 } });

                form.SetDashboard(false); Pump(1200);
                Check("끄면 모듈 단추도 예전 줄로", early.Owner == bar && late.Owner == bar, "");
                bar.Items.Remove(late);
                Check("끄면 메뉴·도구줄·나무·미리보기가 예전과 같음", shape() == before, shape() == before ? "" : before + " ≠ " + shape());
                form.SetDashboard(true); Pump(500); form.SetDashboard(false); Pump(800);
                Check("켜고 끄기를 거듭해도 같음", shape() == before, shape() == before ? "" : shape());
                form.Close();
            }
        }
    }
}
