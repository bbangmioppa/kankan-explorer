#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed partial class FileRows
    {
        internal void TestPick(string name)
        {
            foreach (ListViewItem item in list.Items) item.Selected = item.Text.StartsWith(name, StringComparison.Ordinal);
        }
    }

    public partial class Pane
    {
        internal double TestEdgeGrow { get { return edgeGrow; } }
    }

    // 12/7 C안 디자인: 화면을 찍기만 하는 시험(전/후 비교용). KANKAN_TEST_IDEAS_PART=design, 글자 배율 흉내 KANKAN_TEST_SCALE=1.25
    internal static partial class IdeasTest
    {
        private static void ShotModal(Func<Form> find, Action open, Action<Form> shoot)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 900 };
            timer.Tick += delegate
            {
                var f = find();
                if (f == null) return;
                timer.Stop();
                try { shoot(f); }
                catch (Exception ex) { Note("모달 그림 실패: " + ex.Message); }
                f.Close();
            };
            timer.Start();
            open();
            timer.Dispose();
        }

        private static void ShowShot(Form owner, Form dialog, string name)
        {
            Offscreen(dialog, dialog.Width, dialog.Height);
            dialog.Show(owner); Pump(600);
            Shot(dialog, name);
        }

        private static void Design()
        {
            string folder = Path.Combine(work, "7월 공사 자료"), other = Path.Combine(work, "정리할 곳"), links = Path.Combine(work, "바로가기 모음");
            foreach (string p in new[] { folder, other, links, Path.Combine(folder, "도면"), Path.Combine(folder, "사진") }) Directory.CreateDirectory(p);
            File.WriteAllText(Path.Combine(folder, "작업 메모.txt"), "문서 검토 기록\r\n목록 점검 ZEBRA-774\r\n", Encoding.UTF8);
            File.WriteAllText(Path.Combine(folder, "품목 목록.csv"), "품명,수량\r\n노트,12\r\n", Encoding.UTF8);
            using (var bmp = new Bitmap(480, 300))
            {
                using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.SteelBlue); g.FillEllipse(Brushes.Gold, 150, 60, 180, 180); }
                bmp.Save(Path.Combine(folder, "현장 사진.png"));
            }
            string zip = Path.Combine(folder, "보낸 자료.zip");
            using (var stream = File.Create(zip))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                foreach (string name in new[] { "설계서/내역서.txt", "설계서/도면 목록.txt", "읽어 주세요.txt" })
                    using (var writer = new StreamWriter(archive.CreateEntry(name).Open(), Encoding.UTF8)) writer.Write("x");
            File.Copy(Path.Combine(folder, "작업 메모.txt"), Path.Combine(other, "작업 메모.txt"), true);
            MakeLink(Path.Combine(links, "지운 도면.lnk"), Path.Combine(folder, "없는 도면.dwg"));
            MakeLink(Path.Combine(links, "정상.lnk"), folder);

            Session("layout=2", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder, "pane1=0	" + links);
            Store.WritePairs("favorites.txt", new List<string[]> { new[] { "도면", Path.Combine(folder, "도면"), "", "", "" }, new[] { "정리할 곳", other, "", "", "" } });
            using (var form = Open())
            {
                var pane = form.TestPane(0);
                form.SetActive(pane, false);
                Pump(500);
                if (pane.Current.TestRows != null) pane.Current.TestRows.TestPick("현장 사진");
                Pump(1500);
                Shot(form, "01_main");
                if (pane.Current.TestRows != null) pane.Current.TestRows.TestPick("작업 메모");
                Pump(1200);
                Shot(form, "02_main_text");

                var sort = pane.BuildSortMenu();
                sort.Show(new Point(100, 100)); Pump(500);
                ShotControl(sort, "03_sort_menu");
                sort.Close(); sort.Dispose();

                ShotModal(() => Application.OpenForms.OfType<SettingsDialog>().FirstOrDefault(), () => form.ShowSettings(SettingsGroup.Panes), f =>
                {
                    var settings = (SettingsDialog)f;
                    foreach (SettingsGroup group in Enum.GetValues(typeof(SettingsGroup)))
                    {
                        settings.SelectGroup(group); Pump(300);
                        Shot(settings, "04_settings_" + (int)group);
                    }
                });

                form.ShowWelcomeGuide(false); Pump(600);
                Shot(form.welcomeGuide, "05_welcome");
                form.welcomeGuide.Close();

                using (var dialog = new BundleSaveDialog(form.OpenFolderList(), "묶음 1")) { ShowShot(form, dialog, "06_bundle_save"); dialog.Close(); }

                form.SetActive(form.TestPane(1), false);
                Pump(800);
                using (var dialog = form.NewBrokenLinkDialog())
                {
                    Offscreen(dialog, 920, 560);
                    dialog.Show(form); Pump(400);
                    dialog.Start();
                    WaitFor(() => dialog.TestFinished, 20000);
                    Pump(300);
                    Shot(dialog, "07_broken");
                    dialog.Close();
                }

                form.SetActive(pane, false);
                form.ShowContentSearch();
                var window = form.TestSearchWindow;
                window.Location = new Point(-32000, -32000);
                window.Size = new Size(1200, 640);
                Pump(600);
                Search(window, "ZEBRA-774", 20000);
                Shot(window, "08_search");
                window.Close();

                using (var dialog = new ZipBrowser(zip, folder)) { ShowShot(form, dialog, "09_zip"); dialog.Close(); }
                using (var dialog = new SkinDialog(new SkinSettings())) { ShowShot(form, dialog, "10_skin"); dialog.Close(); }
                using (var dialog = new ShortcutDialog(delegate { })) { ShowShot(form, dialog, "11_keys"); dialog.Close(); }
                using (var dialog = new HelpDialog(form.Font, new Rectangle(0, 0, 1920, 1080))) { ShowShot(form, dialog, "12_help"); dialog.Close(); }
                using (var dialog = new FavoritesDialog(Store.ReadPairs("favorites.txt"))) { ShowShot(form, dialog, "13_favorites"); dialog.Close(); }
            }
            Check("화면 찍기 끝", true, "");
        }

        // 12/8 스킨 10개 화면 + 지금 칸 테두리(두께·색·움직임·끄기)
        private static void SkinShots()
        {
            string a = Path.Combine(work, "왼쪽 자료"), b = Path.Combine(work, "오른쪽 자료");
            foreach (string p in new[] { a, b, Path.Combine(a, "도면"), Path.Combine(b, "사진") }) Directory.CreateDirectory(p);
            File.WriteAllText(Path.Combine(a, "작업 메모.txt"), "점검", Encoding.UTF8);
            File.WriteAllText(Path.Combine(b, "자재 목록.csv"), "품명,수량", Encoding.UTF8);
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0	" + a, "pane1=0	" + b);
            bool? keepAllow = Fx.TestAllow;
            using (var form = Open())
            {
                Pane left = form.TestPane(0), right = form.TestPane(1);
                var apply = typeof(MainForm).GetMethod("ApplySelectedSkin", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Fx.TestAllow = false;
                form.SetActive(left, false); Pump(600);
                Func<Pane, int, Color> pixel = (pane, x) =>
                {
                    using (var bmp = new Bitmap(pane.Width, pane.Height))
                    {
                        pane.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                        return bmp.GetPixel(x, pane.Height / 2);
                    }
                };
                Func<Color, Color, bool> near = (x, y) => Math.Abs(x.R - y.R) + Math.Abs(x.G - y.G) + Math.Abs(x.B - y.B) < 40;
                var thin = new List<string>();
                for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                {
                    apply.Invoke(form, new object[] { new SkinSettings { Preset = preset } });
                    form.SetActive(left, false); Pump(700);
                    Shot(form, "skin_" + preset);
                    // 왼쪽 끝에서 0~2번째 픽셀 가운데 2개 이상이 표시선 색이면 3px 테두리
                    int hit = Enumerable.Range(0, 3).Count(x => near(pixel(left, x), ExplorerTheme.Mark));
                    bool idle = !near(pixel(right, 1), ExplorerTheme.Mark);
                    if (hit < 2 || !idle) thin.Add(SkinSettings.Presets[preset] + " 맞은 픽셀 " + hit + " 안 쓰는 칸 " + (idle ? "O" : "X"));
                }
                Check("10개 스킨에서 지금 칸만 굵은 표시선 테두리", thin.Count == 0, String.Join(" / ", thin.ToArray()));

                apply.Invoke(form, new object[] { new SkinSettings { Preset = 0 } });
                Fx.TestAllow = true;
                form.SetActive(left, false); Pump(100);
                form.SetActive(right, false);
                double start = right.TestEdgeGrow;
                Pump(90); double middle = right.TestEdgeGrow; Shot(form, "edge_middle");
                Pump(500);
                Check("칸을 바꾸면 테두리가 스르르 나옴", start < 0.05 && middle > start && middle < 1.0001 && right.TestEdgeGrow == 1 && left.TestEdgeGrow == 1,
                    "시작 " + start.ToString("0.00") + " 중간 " + middle.ToString("0.00") + " 끝 " + right.TestEdgeGrow.ToString("0.00"));
                Check("움직임이 끝나면 시계가 멈춤", !FxRun.ClockOn, "");
                apply.Invoke(form, new object[] { new SkinSettings { Preset = 3 } });
                Check("스킨만 바꿀 때는 다시 안 움직임", right.TestEdgeGrow == 1 && right.IsActive, right.TestEdgeGrow.ToString("0.00"));
                // 빠르게 오가도 마지막 칸만 남음
                for (int i = 0; i < 6; i++) { form.SetActive(i % 2 == 0 ? left : right, false); Pump(40); }
                Pump(500);
                Check("빠르게 오가도 마지막 칸 테두리만", right.IsActive && !left.IsActive && right.TestEdgeGrow == 1, "");
                Fx.TestAllow = false;
                form.SetActive(left, false);
                Check("움직임을 끄면 바로 굵은 테두리", left.TestEdgeGrow == 1 && !FxRun.ClockOn, left.TestEdgeGrow.ToString("0.00"));
                // 작은 창
                form.Size = new Size(900, 520); Pump(700); Shot(form, "small_dark");
                apply.Invoke(form, new object[] { new SkinSettings { Preset = 9 } }); Pump(700); Shot(form, "small_light");
            }
            Fx.TestAllow = keepAllow;
        }

        private static double Light(Color c)
        {
            Func<int, double> one = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            return 0.2126 * one(c.R) + 0.7152 * one(c.G) + 0.0722 * one(c.B);
        }

        private static double Contrast(Color a, Color b)
        {
            double x = Light(a), y = Light(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        // 12/7 버그 찾기: 메뉴·말풍선·회색 글자·고른 줄 글자의 대비(스킨 10개 × '탭 색' 10가지)
        private static double DrawnContrast(ContextMenuStrip menu, ToolStripItem item)
        {
            using (var shot = new Bitmap(menu.Width, menu.Height))
            {
                menu.DrawToBitmap(shot, new Rectangle(Point.Empty, shot.Size));
                Rectangle r = item.Bounds;
                Color back = shot.GetPixel(r.Right - 6, r.Top + 2);
                double best = 1;
                for (int x = r.Left + 20; x < r.Right - 6; x++)
                    for (int y = r.Top + 3; y < r.Bottom - 3; y++) best = Math.Max(best, Contrast(shot.GetPixel(x, y), back));
                return best;
            }
        }

        private static void Contrasts()
        {
            SkinPalette saved = ExplorerTheme.Palette;
            ToolStripRenderer keep = ToolStripManager.Renderer;
            var weak = new List<string>();
            Note("| 스킨 | 메뉴 글 | 메뉴 올림 | 메뉴 회색(실제 그림) | 말풍선 | 고른 줄 글 | 고른 줄 흐린 글 | 목록 흐린 글 |");
            double worstPick = 99, worstFaint = 99;
            for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
            {
                for (int tab = 0; tab < 10; tab++)
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset, Tab = tab });
                    double pick = Contrast(ExplorerTheme.Text, ExplorerTheme.Tab), faint = Contrast(ExplorerTheme.SubInk(ExplorerTheme.Tab), ExplorerTheme.Tab);
                    worstPick = Math.Min(worstPick, pick); worstFaint = Math.Min(worstFaint, faint);
                    if (pick < 4.5 || faint < 4.5) weak.Add(SkinSettings.Presets[preset] + "/탭색" + tab + " 고른 줄 " + pick.ToString("0.0") + "·" + faint.ToString("0.0"));
                }
                ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset });
                ToolStripManager.Renderer = new ExplorerMenuRenderer();
                double text = Contrast(ExplorerTheme.Text, ExplorerTheme.Toolbar), hover = Contrast(ExplorerTheme.Text, ExplorerTheme.Hover);
                double off;
                using (var menu = MainForm.CreateSkinMenu())
                {
                    menu.Items.Add("누를 수 있는 항목 가나다");
                    ToolStripItem grey = menu.Items.Add("못 누르는 항목 가나다라");
                    grey.Enabled = false;
                    menu.Show(new Point(40, 40));
                    Application.DoEvents();
                    off = DrawnContrast(menu, grey);
                    menu.Close();
                }
                double muted = Math.Min(Contrast(ExplorerTheme.MutedText, ExplorerTheme.Field), Contrast(ExplorerTheme.MutedText, ExplorerTheme.Surface));
                double tabFaint = Contrast(ExplorerTheme.SubInk(ExplorerTheme.Tab), ExplorerTheme.Tab), tabText = Contrast(ExplorerTheme.Text, ExplorerTheme.Tab);
                Note("| " + SkinSettings.Presets[preset] + " | " + text.ToString("0.0") + " | " + hover.ToString("0.0") + " | " + off.ToString("0.0")
                    + " | " + text.ToString("0.0") + " | " + tabText.ToString("0.0") + " | " + tabFaint.ToString("0.0") + " | " + muted.ToString("0.0") + " |");
                if (Math.Min(text, Math.Min(hover, muted)) < 4.5) weak.Add(SkinSettings.Presets[preset] + " 메뉴·목록");
                if (off < 3.5) weak.Add(SkinSettings.Presets[preset] + " 회색 메뉴 " + off.ToString("0.0"));
            }
            // 12/8 스킨 겹침·지금 칸 테두리: 스킨끼리 눈에 띄게 다르고, 바탕을 따로 골라도 테두리·글이 보임
            var same = new List<string>();
            var faintEdge = new List<string>();
            Func<Color, Color, double> far = (a, b) => Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));
            double nearest = 999, worstEdge = 99;
            for (int a = 0; a < SkinSettings.Presets.Length; a++)
                for (int b = a + 1; b < SkinSettings.Presets.Length; b++)
                {
                    var x = new SkinPalette(new SkinSettings { Preset = a });
                    var y = new SkinPalette(new SkinSettings { Preset = b });
                    double apart = far(x.Surface, y.Surface) + far(x.Mark, y.Mark);
                    nearest = Math.Min(nearest, apart);
                    if (apart < 30) same.Add(SkinSettings.Presets[a] + "=" + SkinSettings.Presets[b] + " " + apart.ToString("0"));
                }
            for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                for (int back = 0; back < SkinSettings.BackgroundLabels.Length; back++)
                {
                    var p = new SkinPalette(new SkinSettings { Preset = preset, Background = back });
                    ExplorerTheme.Palette = p;
                    double edge = Math.Min(Contrast(p.Mark, p.Surface), Contrast(p.Mark, p.Tab));
                    double read = Math.Min(Math.Min(Contrast(p.Text, p.Tab), Contrast(ExplorerTheme.SubInk(p.Tab), p.Tab)),
                        Math.Min(Contrast(p.Muted, p.Surface), Contrast(p.Muted, p.Field)));
                    worstEdge = Math.Min(worstEdge, edge);
                    if (edge < 3 || read < 4.5) faintEdge.Add(SkinSettings.Presets[preset] + "/바탕" + back + " 테두리 " + edge.ToString("0.0") + " 글 " + read.ToString("0.0"));
                }
            Note("가장 비슷한 두 스킨의 색 거리: " + nearest.ToString("0") + " · 테두리 대비 최저: " + worstEdge.ToString("0.0"));
            Check("스킨 10개가 서로 다른 색", same.Count == 0, String.Join(" / ", same.ToArray()));
            Check("스킨×바탕 110가지에서 지금 칸 테두리 3 이상, 글 4.5 이상", faintEdge.Count == 0, String.Join(" / ", faintEdge.ToArray()));
            ExplorerTheme.Palette = saved;
            ToolStripManager.Renderer = keep;
            Note("고른 줄 최저(스킨×탭색 100가지): 글 " + worstPick.ToString("0.0") + " · 흐린 글 " + worstFaint.ToString("0.0"));
            Check("메뉴·말풍선·고른 줄·흐린 글 대비 4.5 이상, 회색 메뉴 3.5 이상", weak.Count == 0, String.Join(" / ", weak.ToArray()));
        }

        // 12/7 버그 찾기: 오른쪽 클릭한 대상 = 메뉴가 적용되는 대상(진짜 클립보드는 건드리지 않고 메뉴 모양만 확인)
        private static void SideWidth()
        {
            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0");
            using (var form = Open())
            {
                ((Splitter)Field(form, "treeSplit")).SplitPosition = 330;
                Pump(200);
                Check("왼쪽 목록 너비를 끌면 330", ((Control)Field(form, "sidebar")).Width == 330, "너비 " + ((Control)Field(form, "sidebar")).Width);
                form.Close();
            }
            using (var form = Open())
                Check("다시 켜도 왼쪽 목록 너비 그대로", ((Control)Field(form, "sidebar")).Width == 330, "너비 " + ((Control)Field(form, "sidebar")).Width);
        }

        // [더보기] 빨간 X: 스킨을 바꾸면 옛 아이콘을 버리는데 목록 항목이 그걸 계속 들고 있으면 그리다 예외 → 빨간 X
        private static void RedX()
        {
            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0");
            using (var form = Open())
            {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var more = (ToolStripDropDownButton)typeof(MainForm).GetField("moreButton", flags).GetValue(form);
                typeof(MainForm).GetMethod("ApplySkin", flags).Invoke(form, null);
                Pump(300);
                var dead = new List<string>();
                var strips = new Queue<ToolStrip>(form.Controls.OfType<ToolStrip>());
                while (strips.Count > 0)
                    foreach (ToolStripItem item in strips.Dequeue().Items)
                    {
                        var drop = item as ToolStripDropDownItem;
                        if (drop != null && drop.HasDropDownItems) strips.Enqueue(drop.DropDown);
                        if (item.Image == null) continue;
                        try { if (item.Image.Width < 1) dead.Add(item.Text); }
                        catch (ArgumentException) { dead.Add(item.Text); }
                    }
                Check("스킨 바꾼 뒤 윗줄·목록에 버려진 그림이 없음", dead.Count == 0, string.Join(", ", dead.ToArray()));
                more.ShowDropDown();
                Pump(600);
                Shot(more.DropDown, "more");
                Check("[더보기] 목록이 열려 있고 항목이 보임", more.DropDown.Visible && more.DropDownItems.Cast<ToolStripItem>().Count(i => i.Available) > 3, more.DropDown.Size.ToString());
                more.HideDropDown();

                // 안전망: 그리다 예외를 내는 항목이 있어도 목록 전체가 빨간 X가 되지 않고 기록만 남음
                var boom = new Boom { Text = "시험 항목" };
                more.DropDownItems.Add(boom);
                more.ShowDropDown();
                Pump(600);
                Shot(more.DropDown, "more_broken");
                more.HideDropDown();
                more.DropDownItems.Remove(boom);
                string log = Path.Combine(Store.Dir, "error.log");
                Check("그리기 실패는 기록만 남고 화면 예외로 번지지 않음", File.Exists(log) && File.ReadAllText(log).Contains("그리기 실패(SafeDropDown)"), boom.Hits + "번 던짐");
            }
        }

        private sealed class Boom : ToolStripMenuItem
        {
            internal int Hits;
            protected override void OnPaint(PaintEventArgs e) { Hits++; throw new InvalidOperationException("시험용 그리기 실패"); }
        }

        private static object Get(object target, string name)
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            for (Type type = target.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, flags);
                if (field != null) return field.GetValue(target);
            }
            throw new MissingFieldException(name);
        }

        private static string[] SessionNow() { return File.ReadAllLines(Path.Combine(Store.Dir, "session.txt")); }

        // 끄고 다시 켜도 남는 것 · 미리보기 '정보 보이기' 단추 · 높이 손잡이
        private static void Kept()
        {
            string folder = Path.Combine(work, "남기기");
            Directory.CreateDirectory(Path.Combine(folder, "하위"));
            string memo = Path.Combine(folder, "메모.txt");
            File.WriteAllText(memo, "한 줄\r\n두 줄", Encoding.UTF8);
            Session("layout=1", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder);
            using (var form = Open())
            {
                var preview = (PreviewPanel)Get(form, "preview");
                Pump(800); form.TestPane(0).Current.TestRows.TestPick("메모");
                Pump(2500);
                var title = (Label)Get(preview, "title");
                var details = (Label)Get(preview, "details");
                var info = (RoundedButton)Get(preview, "info");
                var text = (RichTextBox)Get(preview, "text");
                Check("처음에는 제목·이름 줄이 숨고 '정보 보이기' 단추가 보임", text.Visible && !title.Visible && !details.Visible && info.Visible && info.Text == "정보 보이기",
                    text.Visible + "/" + title.Visible + "/" + details.Visible + "/" + info.Text);
                Shot(form, "info_off");
                info.PerformClick();
                Pump(300);
                Check("누르면 '파일 미리보기' 제목과 이름·크기·날짜 줄이 보임", title.Visible && details.Visible && details.Text.Contains("메모.txt") && info.Text == "정보 숨기기" && title.Top < details.Top,
                    title.Visible + "/" + details.Visible + "/" + details.Text.Replace("\n", " | "));
                Shot(form, "info_on");

                var split = (Splitter)Get(form, "previewSideSplit");
                Check("높이 손잡이: 보이고 두께 6px 이상 · 위아래 화살표", split.Visible && split.Height >= 6 && split.Cursor == Cursors.HSplit, split.Visible + " h=" + split.Height + " " + split.Cursor);
                split.SplitPosition = 300;
                typeof(Splitter).GetMethod("OnSplitterMoved", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(split, new object[] { new SplitterEventArgs(0, 0, 0, 0) });
                Pump(300);

                var list = (ListView)Get(form.TestPane(0).Current.TestRows, "list");
                list.Columns[0].Width = 333;
                Pump(300);

                var tree = (TreeView)Get(form, "tree");
                TreeNode fav = Nodes(tree.Nodes).First(n => n.Text == "★ 즐겨찾기");
                TreeNode desk = tree.Nodes.Cast<TreeNode>().First(n => n.Text == "문서");
                fav.Collapse();
                desk.Expand();

                PreviewPanel.TextZoom = 1.44f;
                PreviewPanel.PreferOriginal.Add(".pdf");
                SearchWindow.LastSize = new Size(800, 500);
                form.Close();
            }
            string[] saved = SessionNow();
            Func<string, string> value = key => (saved.FirstOrDefault(x => x.StartsWith(key + "=")) ?? "=").Substring(key.Length + 1);
            string width0 = value("columnWidths").Split(',')[0];
            Check("저장: 정보 보이기·글 확대·원래 보기·열 너비·검색 창 크기", value("previewInfo") == "1" && value("previewTextZoom") == "1.44" && value("previewOriginal") == ".pdf" && width0 == "333" && value("searchWindow") == "800,500",
                value("previewInfo") + " " + value("previewTextZoom") + " " + value("previewOriginal") + " " + width0 + " " + value("searchWindow"));
            int height = int.Parse(value("previewSideHeight"));

            PreviewPanel.ShowInfo = false; PreviewPanel.TextZoom = 1f; PreviewPanel.PreferOriginal.Clear(); SearchWindow.LastSize = Size.Empty; FileColumns.Widths[0] = 215;
            using (var form = Open())
            {
                var preview = (PreviewPanel)Get(form, "preview");
                Pump(800); form.TestPane(0).Current.TestRows.TestPick("메모");
                Pump(2500);
                var text = (RichTextBox)Get(preview, "text");
                Check("다시 켜면 '정보 보이기'가 켜진 채", ((Label)Get(preview, "title")).Visible && ((Label)Get(preview, "details")).Visible, "");
                Check("다시 켜면 글 확대 정도 그대로", Math.Abs(text.ZoomFactor - 1.44f) < 0.02f, text.ZoomFactor.ToString());
                Check("다시 켜면 '원래 보기' 선택·검색 창 크기 그대로", PreviewPanel.PreferOriginal.Contains(".pdf") && SearchWindow.LastSize == new Size(800, 500), SearchWindow.LastSize.ToString());
                var list = (ListView)Get(form.TestPane(0).Current.TestRows, "list");
                Check("다시 켜면 열 너비 그대로", list.Columns[0].Width == 333, list.Columns[0].Width.ToString());
                var tree = (TreeView)Get(form, "tree");
                Check("다시 켜면 왼쪽 목록 펼침 그대로(즐겨찾기 접힘 · 문서 펼침)", !Nodes(tree.Nodes).First(n => n.Text == "★ 즐겨찾기").IsExpanded && tree.Nodes.Cast<TreeNode>().First(n => n.Text == "문서").IsExpanded, "");
                Check("다시 켜면 미리보기 높이 그대로", Math.Abs(preview.Height - height) <= 2 && height >= 200, preview.Height + " / " + height);
                form.Close();
            }
            PreviewPanel.ShowInfo = false; PreviewPanel.TextZoom = 1f; PreviewPanel.PreferOriginal.Clear(); SearchWindow.LastSize = Size.Empty; FileColumns.Widths[0] = 215;
        }

        private static void BrokenSettings()
        {
            string junk = "\u0000\u0001깨짐\r\nlayout=abc\r\npane0=x\t<>|\r\nwindow=1,2\r\nsplits=a,b\r\ncolumnWidths=x,-5,999999\r\ntreeOpen=|||>\r\nsearchWindow=1\r\npreviewTextZoom=NaN\r\npreviewSideHeight=-1\r\npreviewOriginal=zzz\r\ntoolbarPins=\r\npaneOrder0=?\r\ntabView0.0=?\r\n";
            foreach (string name in new[] { "session.txt", "columns.txt", "appearance.txt", "folder-views.txt", "favorites.txt" })
                File.WriteAllText(Path.Combine(Store.Dir, name), junk, Encoding.UTF8);
            try
            {
                using (var form = Open())
                {
                    Check("설정 파일이 깨져도 기본값으로 켜짐", form.Visible && FileColumns.Widths[0] == 215 && PreviewPanel.TextZoom == 1f && !PreviewPanel.ShowInfo, FileColumns.Widths[0] + " " + PreviewPanel.TextZoom);
                    form.Close();
                }
            }
            catch (Exception ex) { Check("설정 파일이 깨져도 기본값으로 켜짐", false, ex.ToString()); }
            foreach (string name in new[] { "session.txt", "columns.txt", "appearance.txt", "folder-views.txt", "favorites.txt" })
                File.Delete(Path.Combine(Store.Dir, name));
        }

        private static void TrashBar()
        {
            string file = Path.Combine(work, "버릴것.txt");
            File.WriteAllText(file, "x");
            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "toolbarPins=사용법|미리보기", "toolbarDedup1=1");
            var saved = FileRows.TrashConfirm;
            int asked = 0;
            FileRows.TrashConfirm = (o, n) => { asked = n; return false; };
            try
            {
                using (var form = Open())
                {
                    var button = ((List<ToolStripButton>)Get(form, "optionalButtons")).First(b => b.Text == "휴지통");
                    Check("예전 설정이어도 윗줄에 휴지통 단추가 나옴 · 설명 있음", button.Available && button.ToolTipText.Contains("끌어"), button.Available + " " + button.ToolTipText);
                    Shot(form, "trash");
                    var data = new DataObject(DataFormats.FileDrop, new[] { file });
                    var move = new DragEventArgs(data, 0, 0, 0, DragDropEffects.Move, DragDropEffects.None);
                    form.TrashDrag(button, move, false);
                    Check("'이동'만 허용한 끌기는 안 받음", move.Effect == DragDropEffects.None && !button.Checked, move.Effect.ToString());
                    var over = new DragEventArgs(data, 0, 0, 0, DragDropEffects.All, DragDropEffects.None);
                    form.TrashDrag(button, over, false);
                    Check("파일을 올리면 '복사'로 받고 단추가 눌린 모양", over.Effect == DragDropEffects.Copy && button.Checked, over.Effect + " " + button.Checked);
                    form.TrashDrag(button, over, true);
                    Pump(500);
                    Check("놓으면 한 번 묻고, '아니요'면 파일 그대로", asked == 1 && File.Exists(file) && !button.Checked, asked + " " + File.Exists(file));
                    TrashReal(form, button);
                    typeof(MainForm).GetMethod("SetPinned", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(form, new object[] { "휴지통", false });
                    form.Close();
                }
                using (var form = Open())
                {
                    var button = ((List<ToolStripButton>)Get(form, "optionalButtons")).First(b => b.Text == "휴지통");
                    Check("설정에서 숨기면 다시 켜도 숨은 채", !button.Available, button.Available.ToString());
                    form.Close();
                }
            }
            finally { FileRows.TrashConfirm = saved; }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);

        // 12/8: Windows가 끌어 놓기를 넘겨주는 길 그대로 · 진짜 휴지통 · 휴지통 없는 곳 거부
        private static void TrashReal(MainForm form, ToolStripButton button)
        {
            ToolStrip strip = button.Owner;
            Check("휴지통이 윗줄 오른쪽 끝", button.Bounds.Right >= strip.DisplayRectangle.Right - 12 && strip.Items.Cast<ToolStripItem>().All(i => i == button || !i.Available || i.Bounds.Right <= button.Bounds.Left + 1), button.Bounds + " / " + strip.Width);
            string mark = "kankan_trashtest_" + Guid.NewGuid().ToString("N");
            string one = Path.Combine(work, mark + ".txt"), folder = Path.Combine(work, mark + "_dir");
            File.WriteAllText(one, "x"); Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "a.txt"), "y");

            IntPtr registered = GetProp(strip.Handle, "OleDropTargetInterface");
            Check("윗줄이 Windows에 '놓을 수 있는 곳'으로 등록됨", registered != IntPtr.Zero, registered.ToString());
            var saved = FileRows.TrashConfirm;
            var notice = MainForm.TrashNotice;
            var kind = FileOps.DriveKind;
            var notes = new List<string>();
            MainForm.TrashNotice = (o, t) => notes.Add(t);
            try
            {
                int confirms = 0;
                FileRows.TrashConfirm = (o, n) => { confirms++; return true; };
                FileOps.DriveKind = r => DriveType.Removable;
                form.RecycleDropped(new[] { one, folder }); Pump(300);
                Check("USB처럼 휴지통 없는 곳은 안 지우고 알림만", File.Exists(one) && Directory.Exists(folder) && notes.Count == 1 && notes[0].Contains("지우지 않았"), notes.Count + " " + File.Exists(one));
                FileOps.DriveKind = kind;
                Check("네트워크 경로·모르는 드라이브는 휴지통 없는 곳", FileOps.NoRecycleBin(@"\\server\share\a.txt") && !FileOps.NoRecycleBin(one), "");

                var sinkType = typeof(FileOps).GetNestedType("ResultSink", System.Reflection.BindingFlags.NonPublic);
                object sink = Activator.CreateInstance(sinkType, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, new object[] { new[] { one }, false }, null);
                var flag = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                sinkType.GetField("RecycleOnly", flag).SetValue(sink, true);
                int answer = (int)sinkType.GetMethod("PreDeleteItem", flag).Invoke(sink, new object[] { 0u, null });
                Check("Windows가 영구 삭제하려 하면 직전에 멈춤", answer == unchecked((int)0x80004004) && (bool)sinkType.GetField("Blocked", flag).GetValue(sink), answer.ToString("X"));

                if (registered != IntPtr.Zero)
                {
                    object com = System.Runtime.InteropServices.Marshal.GetObjectForIUnknown(registered);
                    var target = (System.Windows.Forms.IDropTarget)com.GetType().GetField("owner", flag).GetValue(com);
                    var data = new DataObject(DataFormats.FileDrop, new[] { one, folder });
                    Point at = strip.PointToScreen(new Point(button.Bounds.Left + button.Width / 2, button.Bounds.Top + button.Height / 2));
                    var move = new DragEventArgs(data, 0, at.X, at.Y, DragDropEffects.All, DragDropEffects.None);
                    target.OnDragEnter(move); target.OnDragOver(move);
                    Check("끌어 올리면 휴지통이 강조됨(윗줄 → 단추로 전달)", move.Effect == DragDropEffects.Copy && button.Checked, move.Effect + " " + button.Checked);
                    Shot(form, "trash_over");
                    var away = new DragEventArgs(data, 0, strip.PointToScreen(new Point(3, 3)).X, strip.PointToScreen(new Point(3, 3)).Y, DragDropEffects.All, DragDropEffects.None);
                    target.OnDragOver(away);
                    Check("휴지통 밖 윗줄에는 안 놓임", away.Effect == DragDropEffects.None && !button.Checked, away.Effect.ToString());
                    target.OnDragOver(move);
                    target.OnDragDrop(move);
                    Pump(2500);
                    Check("여러 개를 놓으면 한 번에 사라짐 · 휴지통으로 2개", !File.Exists(one) && !Directory.Exists(folder) && FileOps.LastRecycled == 2 && notes.Count == 1 && confirms == 1, File.Exists(one) + " " + Directory.Exists(folder) + " " + FileOps.LastRecycled);
                    int found = TakeFromBin(mark);
                    Check("Windows 휴지통에 실제로 들어 있음(시험 뒤 그 2개만 치움)", found == 2, found.ToString());
                }
            }
            finally { FileRows.TrashConfirm = saved; MainForm.TrashNotice = notice; FileOps.DriveKind = kind; }
        }

        // 휴지통에서 이번 시험 이름(mark)이 든 것만 세고 지움
        private static int TakeFromBin(string mark)
        {
            var invoke = System.Reflection.BindingFlags.InvokeMethod;
            var get = System.Reflection.BindingFlags.GetProperty;
            Type type = Type.GetTypeFromProgID("Shell.Application");
            object shell = Activator.CreateInstance(type);
            object bin = type.InvokeMember("NameSpace", invoke, null, shell, new object[] { 10 });
            object items = bin.GetType().InvokeMember("Items", invoke, null, bin, null);
            int count = (int)items.GetType().InvokeMember("Count", get, null, items, null), found = 0;
            var take = new List<string>();
            for (int i = 0; i < count; i++)
            {
                object item = items.GetType().InvokeMember("Item", invoke, null, items, new object[] { i });
                string name = (string)item.GetType().InvokeMember("Name", get, null, item, null);
                if (name.StartsWith(mark, StringComparison.Ordinal)) take.Add((string)item.GetType().InvokeMember("Path", get, null, item, null));
            }
            foreach (string path in take)
            {
                string file = Path.GetFileName(path);
                if (!file.StartsWith("$R", StringComparison.Ordinal)) continue;
                found++;
                if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path);
                File.Delete(Path.Combine(Path.GetDirectoryName(path), "$I" + file.Substring(2)));
            }
            return found;
        }

        private static IEnumerable<Control> Inside(Control root)
        {
            foreach (Control child in root.Controls) { yield return child; foreach (Control deeper in Inside(child)) yield return deeper; }
        }

        private static void InSettings(MainForm form, params Action<SettingsDialog>[] steps)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 700 };
            int next = 0;
            timer.Tick += delegate
            {
                var f = Application.OpenForms.OfType<SettingsDialog>().FirstOrDefault();
                if (f == null) return;
                try { if (next < steps.Length) steps[next++](f); else { next++; Press(f, "취소"); } }
                catch (Exception ex) { Check("설정 창 시험", false, ex.ToString()); Press(f, "취소"); }
            };
            timer.Start();
            form.ShowSettings(SettingsGroup.Appearance);
            timer.Dispose();
            if (next < steps.Length) Check("설정 창이 중간에 닫히지 않음", false, next + "/" + steps.Length);
        }

        private static CheckBox Switch(Control dialog, string title) { return Inside(dialog).OfType<CheckBox>().First(c => c.Text == title); }
        private static void Press(Control dialog, string text) { Inside(dialog).OfType<Button>().First(b => b.Text == text).PerformClick(); }

        // 12/8: 설정은 [저장]해야 남음 · [취소]는 버림 · X/Esc는 바꾼 게 있으면 묻기
        private static void SaveCancel()
        {
            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0");
            var asking = SaveAsk.Answer;
            int asked = 0;
            DialogResult reply = DialogResult.Cancel;
            Func<Form, DialogResult> counted = o => { asked++; return reply; };
            string path = Path.Combine(Store.Dir, "session.txt");
            const string Ext = "파일 확장자 표시", Recent = "방금 연 파일 기록하기 (이 PC에만 · 10개까지)";
            Func<string> read = () => File.ReadAllText(path);
            try
            {
                SaveAsk.Answer = counted;
                using (var form = Open())
                {
                    InSettings(form, d => Press(d, "저장"));
                    string before = read();
                    bool was = false, recent = RecentOpened.Enabled;
                    InSettings(form, d =>
                    {
                        Shot(d, "save_settings");
                        var box = Switch(d, Ext); was = box.Checked; box.Checked = !was;
                        Switch(d, Recent).Checked = !recent;
                        Check("바꾸면 화면엔 바로 · 파일엔 아직 안 씀", form.ShowExtensions == !was && read() == before && RecentOpened.Enabled == recent, form.ShowExtensions + " " + (read() == before));
                        Press(d, "취소");
                    });
                    Check("[취소] = 묻지 않고 연 때 값으로", asked == 0 && form.ShowExtensions == was && read() == before && RecentOpened.Enabled == recent, asked + " " + form.ShowExtensions + " " + (read() == before));

                    InSettings(form, d => d.Close());
                    Check("안 바꾸고 닫으면 안 물음", asked == 0, asked.ToString());

                    InSettings(form,
                        d => { Switch(d, Ext).Checked = !was; d.Close(); },
                        d => { Check("X → 묻고, '취소'면 창에 남음", asked == 1 && d.Visible && form.ShowExtensions == !was, asked + " " + d.Visible); d.CancelButton.PerformClick(); },
                        d => { Check("Esc도 X처럼 물음", asked == 2 && d.Visible, asked + " " + d.Visible); reply = DialogResult.No; d.Close(); });
                    Check("'저장 안 함' = 되돌림", form.ShowExtensions == was && read() == before, form.ShowExtensions + "");

                    reply = DialogResult.Yes;
                    InSettings(form, d => { Switch(d, Ext).Checked = !was; d.Close(); });
                    Check("'저장' = 남고 파일에 씀", form.ShowExtensions == !was && read() != before, form.ShowExtensions + "");
                    InSettings(form, d => { Switch(d, Ext).Checked = was; Press(d, "저장"); });
                    InSettings(form, d => { Switch(d, Ext).Checked = !was; Press(d, "저장"); });

                    string skinFile = (string)Get(form, "skinPath");
                    var skin = (SkinSettings)Get(form, "skin");
                    string skinWas = File.Exists(skinFile) ? File.ReadAllText(skinFile) : "";
                    int preset = skin.Preset, background = skin.Background;
                    InSettings(form, d =>
                    {
                        Inside(d).OfType<ComboBox>().First(c => c.AccessibleName == "배경").SelectedIndex = background == 1 ? 2 : 1;
                        Check("스킨은 미리 보이고 파일은 그대로", ((SkinSettings)Get(form, "skin")).Background != background && (File.Exists(skinFile) ? File.ReadAllText(skinFile) : "") == skinWas, "");
                        Press(d, "취소");
                    });
                    Check("[취소] = 스킨도 원래대로", ((SkinSettings)Get(form, "skin")).Preset == preset && ((SkinSettings)Get(form, "skin")).Background == background && (File.Exists(skinFile) ? File.ReadAllText(skinFile) : "") == skinWas, ((SkinSettings)Get(form, "skin")).Preset.ToString());
                    form.Close();
                }
                using (var form = Open())
                {
                    bool kept = true;
                    InSettings(form, d => kept = Switch(d, Ext).Checked);
                    Check("저장한 값은 다시 켜도 그대로", kept == form.ShowExtensions && read().Length > 0, kept + "");

                    // 하위 설정 창: 안 바꾸면 안 묻고, 바꾼 뒤 '저장 안 함'이면 그대로
                    asked = 0; reply = DialogResult.No;
                    foreach (Form sub in new Form[] { new ColumnChooser(FileColumns.Active), new SkinDialog(new SkinSettings()), new ShortcutDialog(delegate { }) })
                        using (sub) { Offscreen(sub, sub.Width, sub.Height); sub.Show(form); Pump(300); Shot(sub, "save_" + sub.GetType().Name); sub.Close(); }
                    Check("열 편집·스킨·단축키 창: 안 바꾸면 안 물음", asked == 0, asked.ToString());

                    string keys = Shortcuts.Snapshot();
                    int applied = 0;
                    using (var dialog = new ShortcutDialog(() => applied++))
                    {
                        dialog.Show(form); Pump(200);
                        dialog.Apply(Shortcuts.Today, Keys.Control | Keys.Shift | Keys.F11);
                        reply = DialogResult.Cancel; dialog.Close();
                        Check("단축키 창 X → '취소'면 남음", dialog.Visible && Shortcuts.Snapshot() != keys, dialog.Visible + "");
                        reply = DialogResult.No; dialog.Close();
                    }
                    Check("단축키 '저장 안 함' = 원래 키", Shortcuts.Snapshot() == keys && applied == 2, applied.ToString());
                }
                using (var box = SaveAsk.Box()) { Offscreen(box, box.Width, box.Height); box.Show(); Pump(300); Shot(box, "save_ask"); box.Close(); }
            }
            finally { SaveAsk.Answer = asking; }
        }

        private static void MaximizeKept()
        {
            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0");
            using (var form = Open())
            {
                form.WindowState = FormWindowState.Maximized; Pump(300);
                form.WindowState = FormWindowState.Minimized; Pump(300);
                form.Close();
            }
            string line = File.ReadAllLines(Path.Combine(Store.Dir, "session.txt")).FirstOrDefault(x => x.StartsWith("window=")) ?? "";
            Check("최대화 → 최소화한 채 닫아도 '최대화'로 저장", line.EndsWith(",1"), line);
        }

        private delegate bool ThreadWindow(IntPtr window, IntPtr data);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, ThreadWindow call, IntPtr data);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int size);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        // open() 중에 뜬 Windows 확인 창의 처음 선택(6=예, 7=아니요)을 읽고 answer 로 닫음. 창이 안 뜨면 0
        private static int Asked(Action open, int answer)
        {
            int chosen = 0;
            var timer = new System.Windows.Forms.Timer { Interval = 250 };
            timer.Tick += delegate
            {
                EnumThreadWindows(GetCurrentThreadId(), (window, data) =>
                {
                    var name = new System.Text.StringBuilder(16);
                    GetClassName(window, name, 16);
                    if (name.ToString() != "#32770") return true;
                    chosen = (int)(SendMessage(window, 0x400, IntPtr.Zero, IntPtr.Zero).ToInt64() & 0xFFFF);   // DM_GETDEFID
                    PostMessage(window, 0x111, (IntPtr)answer, IntPtr.Zero);
                    return false;
                }, IntPtr.Zero);
                if (chosen != 0) timer.Stop();
            };
            timer.Start();
            open();
            timer.Dispose();
            return chosen;
        }

        // 12/7 목록만 했던 4건: 확인 창 처음 선택 · 여러 개 Enter · 압축 풀기 뒤에서 · 좁은 칸 머리 단추
        private static void ListFix()
        {
            string a = Path.Combine(work, "왼쪽"), b = Path.Combine(work, "오른쪽");
            Directory.CreateDirectory(Path.Combine(a, "하위")); Directory.CreateDirectory(b);
            File.WriteAllText(Path.Combine(a, "a1.txt"), "1"); File.WriteAllText(Path.Combine(a, "a2.txt"), "2");
            for (int i = 10; i < 21; i++) File.WriteAllText(Path.Combine(a, "다수_" + i + ".txt"), "x");
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + a, "pane1=0\t" + b);
            var opened = new List<string>();
            var runner = FileLauncher.Runner;
            FileLauncher.Runner = (path, owner) => { lock (opened) opened.Add(Path.GetFileName(path)); return 0; };
            try
            {
                using (var form = Open())
                {
                    var any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var pane = form.TestPane(0);
                    var rows = pane.Current.TestRows;
                    var list = (Control)Get(rows, "list");
                    Action enter = () => typeof(Control).GetMethod("OnKeyDown", any).Invoke(list, new object[] { new KeyEventArgs(Keys.Enter) });

                    rows.TestPick("a1");
                    bool sent = (bool)typeof(MainForm).GetMethod("SendToNextPane", any).Invoke(form, new object[] { true });
                    Check("F6 옆 칸 이동 기능 제거 확인", !sent && File.Exists(Path.Combine(a, "a1.txt")) && !File.Exists(Path.Combine(b, "a1.txt")), "");

                    rows.TestPick("a");
                    enter();
                    WaitFor(() => { lock (opened) return opened.Count >= 2; }, 3000);
                    int two = opened.Count;
                    rows.TestPick("다수");
                    int many = Asked(enter, 7);
                    Pump(500);
                    int after = opened.Count;
                    rows.TestPick("");
                    enter();
                    WaitFor(() => pane.Current.ParsingName.EndsWith("하위"), 3000);
                    Check("여러 개 Enter: 파일 2개는 둘 다 열고, 11개는 묻고(처음 '아니요'), 폴더가 섞이면 그 폴더로",
                        two == 2 && many == 7 && after == 2 && opened.Count == 2 && pane.Current.ParsingName.EndsWith("하위"),
                        two + " · " + many + " · " + after + " · " + Path.GetFileName(pane.Current.ParsingName));
                    form.Close();
                }
            }
            finally { FileLauncher.Runner = runner; }

            // 압축 풀기: 뒤에서 · 멈추기 · 푸는 중 닫기
            string zip = Path.Combine(work, "묶음.zip");
            using (var stream = new FileStream(zip, FileMode.Create))
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
            {
                using (var big = archive.CreateEntry("큰.bin").Open()) { var block = new byte[1 << 20]; for (int i = 0; i < 30; i++) big.Write(block, 0, block.Length); }
                using (var small = new StreamWriter(archive.CreateEntry("둘.txt").Open())) small.Write("둘");
            }
            var all = new List<string> { "큰.bin", "둘.txt" };
            Func<string, string> folder = name => Directory.CreateDirectory(Path.Combine(work, name)).FullName;
            Func<string, int> temps = dir => Directory.GetFiles(dir, "~kk*").Length;
            Func<ZipBrowser> show = () =>
            {
                var window = new ZipBrowser(zip, work);
                Offscreen(window, 640, 460); window.Show();
                WaitFor(() => window.Loaded, 5000);
                return window;
            };
            SlowTest.Hook = (stage, path) => { if (stage == "unzip") System.Threading.Thread.Sleep(20); };
            try
            {
                string t1 = folder("풀기1");
                File.WriteAllText(Path.Combine(t1, "큰.bin"), "원래 내용");
                using (var window = show())
                {
                    // 870/871: 이름 겹침 확인은 칸칸 자체 창(ZipConflictDialog)이라 Asked(#32770)로는 답할 수 없어 화면에 떠서 기다렸음(화면에 뜨던 '큰.bin' 창)
                    // → 시험 답 고리로 화면에 안 띄우고 답함: 기본 선택이 '이름 바꿔 풀기'인지 보고, 기본(이름 바꿔 풀기) 그대로 풀어 큰.bin이 천천히 풀리는 동안 멈춤을 봄
                    ZipClash seenDefault = (ZipClash)(-1);
                    ZipConflictDialog.TestAnswer = d => { seenDefault = d.Choice; d.TestPick(ZipClash.Rename, false); return DialogResult.OK; };
                    int chosen;
                    try { Asked(() => { window.StartExtract(all, t1, true); Pump(1500); }, 6); }
                    finally { ZipConflictDialog.TestAnswer = null; }
                    chosen = seenDefault == ZipClash.Rename ? 7 : 0;
                    int ticks = 0;
                    var beat = new System.Windows.Forms.Timer { Interval = 20 };
                    beat.Tick += delegate { ticks++; };
                    beat.Start(); Pump(1000); beat.Dispose();
                    var button = (Button)Get(window, "extract");
                    string hintText = ((Control)Get(window, "hint")).Text;
                    bool running = window.Extracting && button.Text == "멈추기" && hintText.StartsWith("푸는 중") && ticks >= 15;
                    Shot(window, "unzip_progress");
                    button.PerformClick();
                    bool stopped = WaitFor(() => !window.Extracting, 5000);
                    Check("압축 풀기: 푸는 동안 화면이 살아 있고 '멈추기'로 멈춤 · 덮어쓰려던 파일은 그대로 · 임시 파일 없음",
                        chosen == 7 && running && stopped && File.ReadAllText(Path.Combine(t1, "큰.bin")) == "원래 내용" && temps(t1) == 0,
                        chosen + " · 틱 " + ticks + " · " + hintText + " · 임시 " + temps(t1));
                    window.Close();
                }
                string t2 = folder("풀기2");
                using (var window = show())
                {
                    window.StartExtract(all, t2, false); Pump(500);
                    window.Close();
                    bool waited = window.Visible;
                    bool closed = WaitFor(() => !window.Visible, 5000);
                    Check("압축 푸는 중에 닫기: 정리한 뒤 닫히고 반쪽 파일이 안 남음", waited && closed && !File.Exists(Path.Combine(t2, "큰.bin")) && temps(t2) == 0,
                        waited + " · " + closed + " · " + Directory.GetFiles(t2).Length);
                }
                SlowTest.Hook = null;
                string t3 = folder("풀기3");
                using (var window = show())
                {
                    window.StartExtract(all, t3, false);
                    WaitFor(() => !window.Extracting, 15000);
                    Check("압축 풀기 끝까지: 파일 2개가 그대로", File.Exists(Path.Combine(t3, "큰.bin")) && new FileInfo(Path.Combine(t3, "큰.bin")).Length == 30L << 20
                        && File.ReadAllText(Path.Combine(t3, "둘.txt")) == "둘" && temps(t3) == 0, "" + Directory.GetFiles(t3).Length);
                    window.Close();
                }
                // 클릭 줄이기(item 708): 잘 풀렸으면 '풀었어요' 확인 창이 안 뜨고 아래 글로만 알림
                string t4 = folder("풀기4");
                using (var window = show())
                {
                    int popped = Asked(() => { window.StartExtract(all, t4, true); WaitFor(() => !window.Extracting, 15000); Pump(1200); }, 1);
                    string done4 = ((Control)Get(window, "hint")).Text;
                    Check("압축 풀기 잘 끝남: 확인 창 안 뜸(클릭 1번 줄임) · 아래 글에 개수 · 파일 2개",
                        popped == 0 && done4.Contains("2개 파일을 풀었어요") && File.Exists(Path.Combine(t4, "큰.bin")) && File.Exists(Path.Combine(t4, "둘.txt")), popped + " · " + done4);
                    window.Close();
                }
            }
            finally { SlowTest.Hook = null; }

            // 좁은 칸 머리 단추
            Session("layout=4", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + a, "pane1=0\t" + b, "pane2=0\t" + a, "pane3=0\t" + b);
            using (var form = Open())
            {
                var bad = new List<string>();
                var levels = new List<string>();
                foreach (Size size in new[] { new Size(560, 400), new Size(800, 520), new Size(1000, 600), new Size(1600, 900) })
                {
                    form.Size = size; Pump(700);
                    Shot(form, "head_" + size.Width);
                    for (int i = 0; i < 4; i++)
                    {
                        var pane = form.TestPane(i);
                        var bar = (Panel)Get(pane, "paneBar");
                        foreach (Control c in bar.Controls)
                            if (c.Visible && (c is Button || c is Label) && (c.Left < 0 || c.Right > bar.ClientSize.Width || c.Width < 10))
                                bad.Add(size.Width + " 칸" + (i + 1) + " " + (c.AccessibleName ?? c.Text) + " " + c.Left + "~" + c.Right + "/" + bar.ClientSize.Width);
                        if (i == 0) levels.Add(size.Width + ":" + pane.BarLevel + "(" + bar.ClientSize.Width + "px)");
                        // 글자를 키워도(KANKAN_TEST_SCALE=1.5) 글 있는 단추가 '…'로 잘리지 않게
                        foreach (var tab in bar.Controls.OfType<RoundedButton>())
                            if (tab.Visible && tab.Text == "+ 탭" && !tab.IconOnly && tab.Width < tab.GetPreferredSize(Size.Empty).Width)
                                bad.Add(size.Width + " 칸" + (i + 1) + " 새 탭 글 " + tab.Width + "<" + tab.GetPreferredSize(Size.Empty).Width);
                        if (pane.BarLevel >= 2)
                            using (var menu = pane.BuildBarMenu())
                            {
                                var names = menu.Items.Cast<ToolStripItem>().Select(item => item.Text).ToList();
                                if (!names.Contains("정렬 바꾸기") || !names.Contains("즐겨찾기에 추가 (Ctrl+D)") || !names.Contains("새 탭 (Ctrl+T)")
                                    || (pane.BarLevel == 3 && !names.Contains("뒤로 (Alt+←)"))) bad.Add("더보기 항목 " + String.Join(",", names.ToArray()));
                            }
                    }
                }
                var wide = form.TestPane(0);
                Check("좁은 칸에서도 머리 단추가 안 잘리고, 빠진 것은 [더보기]에 · 넓으면 다 보임",
                    bad.Count == 0 && wide.BarLevel == 0 && wide.SortButton.Visible && wide.SortButton.Text == "이름 ▲",
                    String.Join(" ", levels.ToArray()) + " · " + String.Join(" / ", bad.Take(6).ToArray()));
                form.Close();
            }
        }

        private static void RightClick()
        {
            string folder = Path.Combine(work, "누름");
            Directory.CreateDirectory(Path.Combine(folder, "도면 & 사진"));
            File.WriteAllText(Path.Combine(folder, "메모.txt"), "x");
            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder);
            using (var form = Open())
            {
                var rows = form.TestPane(0).Current.TestRows;
                Pump(600);
                ContextMenuStrip menu = rows.TestMenu;
                Func<string, ToolStripItem> item = name => menu.Items.Cast<ToolStripItem>().First(i => i.Name == name);
                Action<string> pick = name => { rows.TestPick(name); menu.Show(new Point(60, 60)); Application.DoEvents(); };
                pick("도면");
                Check("폴더 하나를 고르고 연 메뉴: 붙여넣기는 그 폴더 안", item("붙여넣기 (Ctrl+V)").Text == "「도면 && 사진」 안에 붙여넣기" && item("열기").Enabled, item("붙여넣기 (Ctrl+V)").Text);
                menu.Close();
                pick("메모");
                Check("파일을 고르고 연 메뉴: 붙여넣기는 지금 폴더", item("붙여넣기 (Ctrl+V)").Text == "붙여넣기 (Ctrl+V)" && item("열기").Enabled, item("붙여넣기 (Ctrl+V)").Text);
                menu.Close();
                pick("");
                Check("두 개를 고르고 연 메뉴: '열기'를 누를 수 있음(둘 다 열림)", item("열기").Enabled && item("붙여넣기 (Ctrl+V)").Text == "붙여넣기 (Ctrl+V)", "열기=" + item("열기").Enabled);
                menu.Close();
                form.Close();
            }
        }

        // 12/7 버그 찾기: 좁은 창·4칸·아주 긴 이름·'&' 이름 — 눈으로 겹침·잘림을 보는 사진
        private static void Narrow()
        {
            string folder = Path.Combine(work, "아주 긴 이름의 2026년도 전기설비 정기점검 결과 & 보완 조치 보고서 모음");
            string other = Path.Combine(work, "A&B 도면");
            Directory.CreateDirectory(folder); Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(folder, "아주 긴 파일 이름 문서 정리 점검표 최종 수정본 2차 검토 완료.txt"), "x");
            Session("layout=4", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder + "\t" + other, "pane1=0\t" + other, "pane2=0\t" + folder, "pane3=0\t" + other);
            Store.WritePairs("favorites.txt", new List<string[]> { new[] { "A&B 도면", other, "R&D 묶음", "", "" } });
            using (var form = Open())
            {
                foreach (Size size in new[] { new Size(1280, 720), new Size(800, 520), new Size(560, 400) })
                {
                    form.Size = size; Pump(900);
                    Shot(form, "narrow_" + size.Width);
                    Note("shot " + size.Width);
                }
                Note("closing");
                form.Close();
                Note("closed");
            }
            Check("좁은 창 사진 3장", Directory.GetFiles(Path.Combine(work, "shots"), "narrow_*.png").Length == 3, "");
        }

        private static void PreviewNew()
        {
            // 1) 스킨 10개의 글자·아이콘 대비(WCAG): 단추 4종 + 쪽 번호·알림 글
            SkinPalette saved = ExplorerTheme.Palette;
            var weak = new List<string>();
            Note("| 스킨 | 단추 글(조용/올림) | 아이콘 | 켜짐 | 보통 | 쪽 번호 | 알림 글 | 못 누름 |");
            for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
            {
                ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset });
                var row = new List<double>();
                Color fill, ink, icon, hoverFill, hoverInk;
                CButton.Tones(Kind.Quiet, false, false, true, out fill, out ink, out icon);
                CButton.Tones(Kind.Quiet, true, false, true, out hoverFill, out hoverInk, out icon);
                CButton.Tones(Kind.Quiet, false, false, true, out fill, out ink, out icon);
                double quiet = Math.Min(Contrast(ink, fill), Contrast(hoverInk, hoverFill)), mark = Contrast(icon, fill);
                CButton.Tones(Kind.On, false, false, true, out fill, out ink, out icon);
                double on = Contrast(ink, fill);
                CButton.Tones(Kind.Normal, false, false, true, out fill, out ink, out icon);
                double normal = Contrast(ink, fill);
                double page = Contrast(ExplorerTheme.Text, ExplorerTheme.Toolbar), muted = Contrast(ExplorerTheme.MutedText, ExplorerTheme.Toolbar);
                CButton.Tones(Kind.Quiet, false, false, false, out fill, out ink, out icon);
                double off = Contrast(ink, fill);
                Note("| " + SkinSettings.Presets[preset] + " | " + quiet.ToString("0.0") + " | " + mark.ToString("0.0") + " | " + on.ToString("0.0") + " | " + normal.ToString("0.0")
                    + " | " + page.ToString("0.0") + " | " + muted.ToString("0.0") + " | " + off.ToString("0.0") + " |");
                if (Math.Min(Math.Min(quiet, on), Math.Min(normal, Math.Min(page, muted))) < 4.5 || mark < 3) weak.Add(SkinSettings.Presets[preset]);
            }
            ExplorerTheme.Palette = saved;
            Check("스킨 10개: 단추·안내 글 대비 4.5 이상, 아이콘 3 이상", weak.Count == 0, String.Join(", ", weak.ToArray()));

            // 2) 왼쪽 목록 아래 미리보기: 경계선 끌어서 높이 바꾸기 → 다시 켜도 유지
            string folder = Path.Combine(work, "높이");
            Directory.CreateDirectory(folder);
            using (var bmp = new Bitmap(300, 420)) { using (var g = Graphics.FromImage(bmp)) g.Clear(Color.SteelBlue); bmp.Save(Path.Combine(folder, "세로 사진.png")); }
            Session("layout=1", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder);
            using (var form = Open())
            {
                var split = (Splitter)Field(form, "previewSideSplit");
                var panel = (PreviewPanel)Field(form, "preview");
                form.TestPane(0).Current.TestRows.TestPick("세로 사진");
                Pump(1500);
                var picture = (Control)Field(panel, "picture");
                int before = panel.Height, drawnBefore = picture.Height;
                Check("경계선이 보이고 위아래 화살표 커서", split.Visible && split.Cursor == Cursors.HSplit, split.Visible + " · " + split.Cursor);
                split.SplitPosition = 400;
                Pump(500);
                Check("경계선을 옮기면 높이가 바뀌고 그림 자리도 커짐", panel.Height == 400 && picture.Height > drawnBefore + 100, before + " → " + panel.Height + " · 그림 자리 " + drawnBefore + " → " + picture.Height);
                Shot(form, "side_height_400");
                form.Height = 380;
                Pump(500);
                var tree = (Control)Field(form, "tree");
                Check("창이 낮아지면 폴더 목록이 남게 줄어듦", panel.Height < 400 && tree.Height >= 80, "미리보기 " + panel.Height + " · 목록 " + tree.Height);
                form.Height = 720;
                Pump(500);
                Check("창이 다시 커지면 원래 높이로", panel.Height == 400, panel.Height.ToString());
                form.Close();
            }
            using (var form = Open())
            {
                var panel = (PreviewPanel)Field(form, "preview");
                Check("다시 켜도 높이 유지", panel.Height == 400, panel.Height.ToString());
                form.Close();
            }

            // 3) 왼쪽 목록 오른쪽 클릭: 그 줄에 선택 표시, 칸은 '열기'를 눌러야 이동, 메뉴는 그 줄에 적용
            string a = Path.Combine(work, "트리 첫째"), b = Path.Combine(work, "트리 둘째");
            Directory.CreateDirectory(a);
            Directory.CreateDirectory(b);
            Store.WritePairs("favorites.txt", new List<string[]> { new[] { "첫째", a, "", "", "" }, new[] { "둘째", b, "", "", "" } });
            using (var form = Open())
            {
                var tree = (TreeView)Field(form, "tree");
                var rows = Nodes(tree.Nodes).Where(n => n.Name == "fav").ToList();
                var one = rows.First(n => String.Equals(n.Tag as string, a, StringComparison.OrdinalIgnoreCase));
                var two = rows.First(n => String.Equals(n.Tag as string, b, StringComparison.OrdinalIgnoreCase));
                tree.SelectedNode = one;
                string where = form.TestPane(0).Current.ParsingName;
                form.TestTreeMenu(two);
                Pump(400);
                Shot(form, "tree_rightclick");
                Check("오른쪽 클릭한 줄이 선택 표시", tree.SelectedNode == two, tree.SelectedNode == null ? "없음" : tree.SelectedNode.Text);
                form.lastTreeMenu.Close();
                Pump(300);
                Check("메뉴를 그냥 닫으면 선택은 남고 칸은 그대로", tree.SelectedNode == two && form.TestPane(0).Current.ParsingName == where, form.TestPane(0).Current.ParsingName);
                form.TestTreeMenu(two);
                var items = form.lastTreeMenu.Items.OfType<ToolStripMenuItem>().ToList();
                items.First(i => i.Text == "즐겨찾기에서 빼기").PerformClick();
                Pump(300);
                var left = Store.ReadPairs("favorites.txt");
                Check("'즐겨찾기에서 빼기'가 그 줄에 적용", left.Count == 1 && String.Equals(left[0][1], a, StringComparison.OrdinalIgnoreCase), String.Join(" | ", left.Select(r => r[1]).ToArray()));
                var again = Nodes(tree.Nodes).First(n => String.Equals(n.Tag as string, a, StringComparison.OrdinalIgnoreCase));
                form.TestTreeMenu(again);
                form.lastTreeMenu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "열기").PerformClick();
                Check("'열기'를 누르면 그 폴더로 이동", WaitFor(() => String.Equals(form.TestPane(0).Current.ParsingName, a, StringComparison.OrdinalIgnoreCase), 5000), form.TestPane(0).Current.ParsingName);
                form.Close();
            }
        }
    }
}
#endif
