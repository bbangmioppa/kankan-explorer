#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKan
{
    // 12/8 데스크톱 수정분 6가지 시험. KANKAN_TEST_IDEAS=점검폴더 + KANKAN_TEST_IDEAS_PART=desktop6 | desktop6slow(KANKAN_TEST_DRIVEDELAY 와 함께)
    // KANKAN_TEST_D6_LETTER = 시험 스크립트가 \\localhost\Users 를 잠깐 연결해 둔 드라이브 문자(없으면 그 부분은 건너뜀)
    internal static partial class IdeasTest
    {
        [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
        [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

        private const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const string Share = @"\\localhost\Users";

        private static object D6Get(object target, string name) { return target.GetType().GetField(name, Inner).GetValue(target); }

        private static IEnumerable<Control> Walk(Control root)
        {
            foreach (Control child in root.Controls) { yield return child; foreach (Control deep in Walk(child)) yield return deep; }
        }

        private static string Print(Image image)
        {
            using (var bmp = new Bitmap(image, 16, 16))
            {
                long sum = 0;
                for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) sum = unchecked(sum * 31 + bmp.GetPixel(x, y).ToArgb());
                return sum.ToString("x");
            }
        }

        private static ListViewItem[] DriveItems(Pane pane)
        {
            var rows = D6Get(pane.Current, "driveRows") as ListView;
            return rows == null ? new ListViewItem[0] : rows.Items.Cast<ListViewItem>().ToArray();
        }

        private static bool Shows(Pane pane, string path)
        {
            return pane.Current != null && pane.Current.Ready && String.Equals(pane.Current.ParsingName.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        private static void Desktop6Mapping()
        {
            var maps = new[] {
                new KeyValuePair<string, string>("Y:", @"\\srv\share"),
                new KeyValuePair<string, string>("Z:", @"\\srv\share\team"),
                new KeyValuePair<string, string>("X:", @"\\192.168.0.5\pub\") };
            string[][] cases = {
                new[] { @"\\srv\share", @"Y:\" }, new[] { @"\\srv\share\", @"Y:\" }, new[] { @"\\SRV\Share\a b\c", @"Y:\a b\c" },
                new[] { @"\\srv\share\team\x", @"Z:\x" }, new[] { @"\\srv\share2\x", @"\\srv\share2\x" }, new[] { @"\\srv", @"\\srv" },
                new[] { @"\\192.168.0.5\pub\자료", @"X:\자료" }, new[] { @"C:\Windows", @"C:\Windows" } };
            var bad = new List<string>();
            foreach (string[] c in cases)
            {
                string got = SlowPath.ToMappedDrive(c[0], maps);
                if (got != c[1]) bad.Add(c[0] + " → " + got + " (기대 " + c[1] + ")");
            }
            Check("1) 공유 경로 → 연결 드라이브 문자 바꾸기 " + cases.Length + "가지", bad.Count == 0, String.Join(" / ", bad.ToArray()));
        }

        private static void Desktop6()
        {
            string home = Path.Combine(work, "home"), sub = Path.Combine(home, "폴더A");
            Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(sub, "안.txt"), "x");
            File.WriteAllText(Path.Combine(home, "글.txt"), "미리보기 글자 확인");
            Session("layout=2", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + home, "pane1=0\t" + home);
            string letter = Environment.GetEnvironmentVariable("KANKAN_TEST_D6_LETTER");
            Desktop6Mapping();

            // 서버 끊김: 확인 시간
            const string dead = @"\\10.255.255.1\x";
            int kind = -9; long probeMs = 0;
            var probe = new System.Threading.Thread(() => { var t = Stopwatch.StartNew(); kind = PreviewPanel.DriveProbe.KindWait(SlowPath.RootOf(dead)); probeMs = t.ElapsedMilliseconds; }) { IsBackground = true };
            probe.Start(); probe.Join(20000);
            Check("서버 끊김: 응답 없는 \\\\ 경로 확인은 1.5초에 포기(값 0 = Windows 화면)", kind == 0 && probeMs >= 1300 && probeMs < 2500, "결과=" + kind + " · " + probeMs + "ms");

            // 용량 2초 제한: 용량 읽기를 6초 걸리게 만든 뒤 내 PC
            SlowTest.Hook = (stage, path) => { if (stage == "space") System.Threading.Thread.Sleep(6000); };
            using (var form = Open())
            {
                var pane = form.TestPane(0);
                form.SetActive(pane, false);
                WaitFor(() => pane.Current != null && pane.Current.Ready, 15000);
                var watch = Stopwatch.StartNew();
                pane.Current.Go(Places.ThisPC);
                long gap = Ping(form, () => DriveItems(pane).Length > 0 && DriveItems(pane).All(i => i.SubItems[2].Text == "용량을 읽지 못했어요"), 5000);
                long took = watch.ElapsedMilliseconds;
                var items = DriveItems(pane);
                Check("3) 용량을 2초 안에 못 읽으면 '용량을 읽지 못했어요'", items.Length > 0 && items.All(i => i.SubItems[2].Text == "용량을 읽지 못했어요") && took < 4500, items.Length + "줄 · " + took + "ms");
                Check("3) 용량을 기다리는 동안 화면이 안 멈춤", gap < 700, "가장 늦은 답 " + gap + "ms (PC 멈춤 " + ProcessPause + "ms)");
                SlowTest.Hook = null;
                Pump(5000);   // 붙잡아 둔 읽기가 끝나게

                // 내 PC 정상 값
                var before = DriveItems(pane)[0];
                var driveList = (DriveRows)D6Get(pane.Current, "driveRows");
                driveList.BeginInvoke((MethodInvoker)driveList.Reload);   // 화면 루프 안에서 불러야 await 뒤도 화면 스레드
                WaitFor(() => DriveItems(pane).Length > 0 && DriveItems(pane)[0] != before && DriveItems(pane).All(i => i.SubItems[2].Text != "용량을 읽는 중…"), 6000);
                Pump(300);
                items = DriveItems(pane);
                foreach (var i in items) Note("   내 PC 줄: " + i.Text + " | " + i.SubItems[1].Text + " | " + i.SubItems[2].Text);
                Check("2) 내 PC 탭 위치 = 내 PC (PC 그림 조건)", String.Equals(pane.Current.ParsingName, Places.ThisPC, StringComparison.OrdinalIgnoreCase), pane.Current.ParsingName);
                string folderPicture = Print(FolderIcons.For(home)), pcPicture = Print(FolderIcons.For(Places.ThisPC)), diskPicture = Print(FolderIcons.For(@"C:\"));
                Check("2) 탭 그림: 내 PC·C: 는 보통 폴더와 다른 그림", pcPicture != folderPicture && diskPicture != folderPicture && pcPicture != diskPicture, "");
                Check("3) C: 줄 = 큰 그림·종류·'남음 / 전체 (%)'", items.Any(i => (string)i.Tag == @"C:\" && i.SubItems[1].Tag is Bitmap && i.SubItems[2].Text.Contains("남음 / 전체") && i.SubItems[2].Tag is double), "");

                // 공유 폴더(연결된 문자 없음/있음)
                long shareGap;
                var timer = Stopwatch.StartNew();
                pane.Current.Go(Share);
                string expect = String.IsNullOrEmpty(letter) ? Share : letter + "\\";
                shareGap = Ping(form, () => Shows(pane, expect) && pane.Current.RowsVisible, 10000);
                Check(String.IsNullOrEmpty(letter) ? "1) \\\\ 공유 폴더가 칸칸 화면으로 열림" : "1) 연결된 문자가 있는 \\\\ 경로는 " + letter + " 로 바꿔 칸칸 화면으로 열림",
                    Shows(pane, expect) && pane.Current.RowsVisible, pane.Current.ParsingName + " · 칸칸 화면=" + pane.Current.RowsVisible + " · " + timer.ElapsedMilliseconds + "ms · 가장 늦은 답 " + shareGap + "ms");
                string deep = @"\\localhost\C$" + home.Substring(2);
                if (Directory.Exists(deep))
                {
                    pane.Current.Go(deep);
                    WaitFor(() => Shows(pane, deep) && pane.Current.RowsVisible && pane.Current.TestRows.TestShown.Contains("폴더A"), 10000);
                    Check("1) \\\\ 공유 안 폴더의 목록이 칸칸 화면에 뜸", pane.Current.RowsVisible && pane.Current.TestRows.TestShown.Contains("폴더A"), pane.Current.ParsingName + " · " + (pane.Current.TestRows == null ? "-" : pane.Current.TestRows.TestShown));
                    Shot(form, "share_folder");
                }
                else Note("   \\\\localhost\\C$ 를 못 열어 공유 안 폴더 확인은 건너뜀");

                if (!String.IsNullOrEmpty(letter))
                {
                    string root = letter + "\\";
                    pane.Current.Go(Places.ThisPC);
                    WaitFor(() => DriveItems(pane).Any(i => (string)i.Tag == root && i.SubItems[2].Text != "용량을 읽는 중…"), 8000);
                    var rowsTimer = Stopwatch.StartNew();
                    bool onScreen = WaitFor(() => driveList.Visible && Shows(pane, Places.ThisPC) && !pane.Current.RowsVisible, 8000);
                    Check("3) 공유 폴더에서 내 PC 로 돌아오면 드라이브 목록이 화면에 보임", onScreen, "드라이브 목록 보임=" + driveList.Visible + " · 파일 목록 보임=" + pane.Current.RowsVisible + " · " + rowsTimer.ElapsedMilliseconds + "ms · " + pane.Current.ParsingName);
                    Pump(500);
                    var net = DriveItems(pane).FirstOrDefault(i => (string)i.Tag == root);
                    Check("3) 네트워크 드라이브 줄: 종류·용량", net != null && net.SubItems[1].Text == "네트워크 드라이브" && net.SubItems[2].Text.Contains("남음"), net == null ? "줄 없음" : net.Text + " | " + net.SubItems[1].Text + " | " + net.SubItems[2].Text);
                    Check("2) 네트워크 드라이브 탭 그림 = 폴더·C: 와 다름", Print(FolderIcons.For(root)) != folderPicture && Print(FolderIcons.For(root)) != diskPicture, "");
                    Shot(form, "pc_with_network");
                    pane.NewTab(root, true);
                    WaitFor(() => Shows(pane, root), 8000);
                    Pump(500);
                    Shot(form, "tabs_icons");
                }

                // 서버 끊김: 칸에서 열기
                pane.Current.Go(home);
                WaitFor(() => Shows(pane, home), 8000);
                long call = Timed(() => pane.Current.Go(dead + @"\y"));
                long deadGap = Ping(form, () => false, 6000);
                Check("서버 끊김: 응답 없는 경로를 열어도 화면이 안 멈춤(6초)", call < 700 && deadGap < 700, "열기 호출 " + call + "ms · 가장 늦은 답 " + deadGap + "ms · 지금 위치 " + pane.Current.ParsingName + " · 안내: " + form.TestStatus);
                Shot(form, "dead_server");
                timer.Restart();
                pane.Current.Go(sub);
                bool back = WaitFor(() => Shows(pane, sub) && pane.Current.RowsVisible, 10000);
                Check("서버 끊김 뒤 보통 폴더로 바로 이동됨", back, timer.ElapsedMilliseconds + "ms · " + pane.Current.ParsingName);

                // 5) 폴더 → 빈 미리보기
                pane.Current.Go(home);
                WaitFor(() => Shows(pane, home) && pane.Current.TestRows.TestShown.Contains("폴더A"), 8000);
                var panel = Walk(form).OfType<PreviewPanel>().FirstOrDefault(p => p.Visible);
                Check("5) 미리보기 칸을 찾음", panel != null, "");
                if (panel != null)
                {
                    bool kept = PreviewPanel.ShowInfo;
                    foreach (bool info in new[] { false, true })
                    {
                        PreviewPanel.ShowInfo = info;
                        panel.BeginInvoke((MethodInvoker)panel.Reload);
                        Pump(300);
                        pane.Current.TestRows.TestPick("글");
                        WaitFor(() => Walk(panel).Any(c => c.Visible), 5000);
                        Pump(1200);
                        bool fileShown = !(bool)D6Get(panel, "blank") && Walk(panel).Any(c => c.Visible);
                        pane.Current.TestRows.TestPick("폴더A");
                        Pump(1500);
                        var left = Walk(panel).Where(c => c.Visible && c.Width > 0 && c.Height > 0).Select(c => c.GetType().Name + ":" + c.Text).ToArray();
                        Check("5) 정보 보이기 " + (info ? "켬" : "끔") + ": 파일은 보이고 폴더는 완전히 빔", fileShown && (bool)D6Get(panel, "blank") && left.Length == 0, "파일 보임=" + fileShown + " · 폴더 뒤 남은 것: " + String.Join(", ", left));
                        Shot(form, "preview_folder_info" + (info ? "on" : "off"));
                    }
                    PreviewPanel.ShowInfo = kept;
                }

                // 4)·6) 나무 그림·크기
                var tree = (TreeView)D6Get(form, "tree");
                Check("4)·6) 나무가 보임 · 맑은 고딕", tree.Visible && tree.Font.Name.Contains("맑은"), tree.Font.Name + " " + tree.Font.Size);
                var all = new List<TreeNode>();
                Action<TreeNodeCollection> collect = null;
                collect = nodes => { foreach (TreeNode n in nodes) { all.Add(n); collect(n.Nodes); } };
                collect(tree.Nodes);
                var pictures = all.Where(n => n.ImageKey.Length > 0 && tree.ImageList.Images.ContainsKey(n.ImageKey))
                    .Select(n => n.Text + "=" + Print(tree.ImageList.Images[n.ImageKey])).ToArray();
                Note("   나무 줄(그림): " + String.Join(" · ", pictures));
                Check("4) 나무 그림이 여러 가지(PC·드라이브·다운로드 등)", pictures.Select(p => p.Substring(p.LastIndexOf('=') + 1)).Distinct().Count() >= 5, pictures.Select(p => p.Substring(p.LastIndexOf('=') + 1)).Distinct().Count() + "가지");

                var pcNode = all.FirstOrDefault(n => n.Text == "내 PC");
                if (pcNode != null) { pcNode.Expand(); Pump(800); }
                var openKeys = typeof(MainForm).GetMethod("OpenTreeKeys", Inner);
                Func<string> openNow = () => String.Join(" , ", ((List<string>)openKeys.Invoke(form, null)).ToArray());
                string openBefore = openNow();
                bool opened = pcNode != null && pcNode.IsExpanded;
                var zoomField = typeof(MainForm).GetField("treeZoom", Inner);
                Func<float> zoom = () => (float)zoomField.GetValue(form);
                Func<int, bool, Point, bool> wheel = (delta, ctrl, at) =>
                {
                    var m = Message.Create(tree.Handle, 0x020A, new IntPtr(((long)delta << 16) | (ctrl ? 8L : 0L)), new IntPtr((at.Y << 16) | (at.X & 0xFFFF)));
                    return form.PreFilterMessage(ref m);
                };
                Point middle = tree.RectangleToScreen(tree.ClientRectangle).Location;
                middle.Offset(tree.ClientSize.Width / 2, tree.ClientSize.Height / 2);
                IntPtr treeHandle = tree.Handle;
                int height = tree.ItemHeight; float size = tree.Font.Size; int side = tree.ImageList.ImageSize.Width;
                bool plain = wheel(120, false, middle), outside = wheel(120, true, new Point(middle.X + 600, middle.Y));
                Check("6) Ctrl 없는 휠·나무 밖 Ctrl+휠은 그대로 둠", !plain && !outside && zoom() == 1f, "배율 " + zoom());
                bool ate = wheel(120, true, middle) & wheel(120, true, middle) & wheel(120, true, middle);
                Pump(300);
                Check("6) 나무 위 Ctrl+휠 3번 = 글자·줄 간격·그림 같이 커짐", ate && Math.Abs(zoom() - 1.3f) < .01f && tree.ItemHeight > height && tree.Font.Size > size && tree.ImageList.ImageSize.Width > side,
                    "배율 " + zoom() + " · 줄 " + height + "→" + tree.ItemHeight + " · 글자 " + size + "→" + tree.Font.Size + " · 그림 " + side + "→" + tree.ImageList.ImageSize.Width);
                Check("6) 크기를 바꿔도 펼친 폴더 유지", opened && openNow() == openBefore,
                    "처음 펼침=" + opened + " · 전: " + openBefore + " · 후: " + openNow() + " · 내 PC 줄이 아직 나무에 있음=" + (pcNode != null && pcNode.TreeView != null));
                Shot(form, "tree_zoom130");

                tree.Focus(); Pump(200);
                byte[] keys = new byte[256], keep = new byte[256];
                GetKeyboardState(keep); Array.Copy(keep, keys, 256);
                keys[0x11] = 0x80; SetKeyboardState(keys);   // 이 시험 스레드 안에서만 Ctrl 눌림
                var down = Message.Create(tree.Handle, 0x100, new IntPtr((int)Keys.D0), IntPtr.Zero);
                bool whole = form.PreFilterMessage(ref down);
                bool direct = whole || (bool)typeof(MainForm).GetMethod("TreeZoomKey", Inner).Invoke(form, new object[] { Keys.D0, Keys.Control });
                SetKeyboardState(keep);
                Check("6) Ctrl+0 = 원래 크기", direct && zoom() == 1f && tree.ItemHeight == height, (whole ? "전체 키 길" : "나무 키 함수") + " · 배율 " + zoom() + " · 초점=" + tree.Focused);

                form.SetTreeZoom(5f); float top = zoom(); form.SetTreeZoom(.1f); float low = zoom();
                Check("6) 크기 한계 80%~200%", top == 2f && Math.Abs(low - .8f) < .001f, top + " / " + low);
                var lost = new List<string>();
                for (int step = 8; step <= 20; step++)
                {
                    form.SetTreeZoom(step / 10f);
                    if (openNow() != openBefore || tree.Handle != treeHandle) lost.Add(step * 10 + "%(줄 " + tree.ItemHeight + ")");
                }
                Check("6) 80%~200% 모든 크기에서 펼친 폴더 유지", lost.Count == 0, String.Join(" ", lost.ToArray()));
                form.SetTreeZoom(1f);

                // 스킨 10종
                var skinField = typeof(MainForm).GetField("skin", Inner);
                var applySkin = typeof(MainForm).GetMethod("ApplySelectedSkin", Inner);   // 설정에서 고를 때와 같은 길(저장은 안 함)
                object oldSkin = skinField.GetValue(form);
                pane.Current.Go(Places.ThisPC);
                WaitFor(() => DriveItems(pane).Length > 0 && DriveItems(pane).All(i => i.SubItems[2].Text != "용량을 읽는 중…"), 8000);
                items = DriveItems(pane);
                if (items.Length > 1) items[items.Length - 1].SubItems[2].Tag = .95;   // 빨강 막대 확인용 가짜 값(그림에만)
                if (pcNode != null) pcNode.Expand();
                var looks = new List<string>();
                for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                {
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = preset } });
                    items[0].Selected = true;
                    Pump(700);
                    Shot(form, "skin_" + preset);
                    var pal = ExplorerTheme.Palette; looks.Add(String.Join("/", new[] { pal.Surface, pal.Toolbar, pal.Text, pal.Muted, pal.Divider, pal.Hover, pal.Banner, pal.Tab, pal.Accent, pal.Field }.Select(c => c.ToArgb().ToString("x8")).ToArray()));
                }
                Check("스킨마다 색이 실제로 바뀜(겹치는 것 없음)", looks.Distinct().Count() == SkinSettings.Presets.Length, looks.Distinct().Count() + "가지 · "+ String.Join(" ", SkinSettings.Presets.Select((n, i) => n + "=" + looks[i].Substring(0, 17)).ToArray()));
                Check("스킨 " + SkinSettings.Presets.Length + "종 그림 저장 · 나무 글꼴 그대로", tree.Font.Name.Contains("맑은") && DriveItems(pane).Length > 0, tree.Font.Name);
                applySkin.Invoke(form, new object[] { oldSkin });

                // 좁은 칸: 이름 아래 막대
                form.Width = 900; Pump(800); Shot(form, "pc_narrow"); form.Width = 1280;

                // 넓은 칸(1칸): 이름 · 종류 · 막대가 한 줄
                form.ApplyLayout(1);
                form.SetActive(form.TestPane(0), false);
                form.TestPane(0).Current.Go(Places.ThisPC);
                var wideList = (DriveRows)D6Get(form.TestPane(0).Current, "driveRows");
                WaitFor(() => wideList != null && wideList.Visible && wideList.Items.Count > 0 && wideList.Items.Cast<ListViewItem>().All(i => i.SubItems[2].Text != "용량을 읽는 중…"), 8000);
                Pump(700);
                Check("3) 1칸(넓게)에서 내 PC 드라이브 목록이 보임", wideList != null && wideList.Visible && wideList.Width > 800, "목록 너비 " + (wideList == null ? 0 : wideList.Width));
                Shot(form, "pc_wide");
                form.ApplyLayout(2);

                form.SetTreeZoom(1.4f);
                Pump(300);
                form.Close();
                Pump(500);
            }
            string saved = File.ReadAllText(Path.Combine(Store.Dir, "session.txt"));
            Check("6) 끄면 크기를 저장", saved.Contains("treeZoom=1.4"), "");
            using (var form = Open())
            {
                var tree = (TreeView)D6Get(form, "tree");
                float again = (float)typeof(MainForm).GetField("treeZoom", Inner).GetValue(form);
                Check("6) 다시 켜도 크기 유지", Math.Abs(again - 1.4f) < .01f && tree.ItemHeight == 34 && tree.ImageList.ImageSize.Width == 22, "배율 " + again + " · 줄 " + tree.ItemHeight + " · 그림 " + tree.ImageList.ImageSize.Width);
                Shot(form, "tree_restart");
                form.Close();
                Pump(500);
            }
        }

        // 느린 공유: KANKAN_TEST_DRIVEDELAY=4000 (C: 만 빼고 확인이 4초 걸림) → Windows 기본 화면
        private static void Desktop6Slow()
        {
            string home = Path.Combine(work, "home");
            Directory.CreateDirectory(home);
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + home, "pane1=0\t" + home);
            using (var form = Open())
            {
                var pane = form.TestPane(0);
                form.SetActive(pane, false);
                WaitFor(() => pane.Current != null && pane.Current.Ready, 15000);
                var timer = Stopwatch.StartNew();
                pane.Current.Go(Share);
                long gap = Ping(form, () => Shows(pane, Share), 12000);
                Check("1) 1.5초 안에 답 없는 공유는 지금처럼 Windows 기본 화면", Shows(pane, Share) && !pane.Current.RowsVisible, pane.Current.ParsingName + " · 칸칸 화면=" + pane.Current.RowsVisible + " · " + timer.ElapsedMilliseconds + "ms");
                Check("1) 느린 공유를 여는 동안 화면이 안 멈춤", gap < 700, "가장 늦은 답 " + gap + "ms (PC 멈춤 " + ProcessPause + "ms)");
                Shot(form, "slow_share");
                // 이 창은 닫지 않고 끝내요. Windows 기본 화면으로 \ 공유를 띄운 채 닫으면 숨은 바탕화면에서
                // IExplorerBrowser.Destroy 가 돌아오지 않아요(고치기 전 소스도 같음 → 이번 6가지와 따로 볼 일).
                Note("SUMMARY desktop6slow");
                Environment.Exit(0);
            }
        }
    }
}
#endif
