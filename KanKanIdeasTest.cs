#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    // 12/7 아이디어 묶음 시험(시험 빌드에만). KANKAN_TEST_IDEAS=점검폴더 + KANKAN_TEST_IDEAS_PART=bundle|content|zippeek|broken|welcome|sort
    // 숨은 데스크톱에서 창을 화면 밖에 띄우고 PrintWindow 로만 찍는다. 진짜 마우스·키보드는 안 씀.
    internal static partial class IdeasTest
    {
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        private static readonly StringBuilder log = new StringBuilder();
        private static string outFile, work;
        internal static long MaxGap;   // 화면 스레드가 한 번에 가장 오래 붙잡힌 시간(ms)

        private static void Check(string title, bool ok, string detail)
        {
            log.AppendLine((ok ? "[통과] " : "[실패] ") + title + (String.IsNullOrEmpty(detail) ? "" : " · " + detail));
            File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
        }

        private static void Note(string text)
        {
            log.AppendLine(text);
            File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
        }

        internal static long ProcessPause;   // 마지막 Ping 동안 아무 일도 안 하는 스레드까지 멈춘 최대 시간(메모리 정리·PC 사정)

        // 화면이 '얼마나 늦게 답하나': 뒤 스레드에서 10ms마다 말을 걸고 답이 올 때까지의 최대 시간.
        // (DoEvents 한 바퀴 시간은 타이머가 밀리면 여러 번의 일이 합쳐져 부풀 수 있어 같이 적는다)
        private static long Ping(Control target, Func<bool> done, int ms)
        {
            long worst = 0;
            bool stop = false;
            var pinger = new System.Threading.Thread(() =>
            {
                while (!System.Threading.Volatile.Read(ref stop))
                {
                    var one = Stopwatch.StartNew();
                    var answer = target.BeginInvoke((Action)delegate { });
                    if (!answer.AsyncWaitHandle.WaitOne(15000)) break;
                    if (!System.Threading.Volatile.Read(ref stop)) worst = Math.Max(worst, one.ElapsedMilliseconds);
                    System.Threading.Thread.Sleep(10);
                }
            }) { IsBackground = true };
            pinger.Start();
            long whole = 0;
            var idle = new System.Threading.Thread(() =>
            {
                var one = Stopwatch.StartNew();
                while (!System.Threading.Volatile.Read(ref stop))
                {
                    one.Restart();
                    System.Threading.Thread.Sleep(10);
                    whole = Math.Max(whole, one.ElapsedMilliseconds);
                }
            }) { IsBackground = true };
            idle.Start();
            var total = Stopwatch.StartNew();
            while (!done() && total.ElapsedMilliseconds < ms) Pump(20);
            System.Threading.Volatile.Write(ref stop, true);
            Pump(50);
            pinger.Join(2000);
            idle.Join(2000);
            ProcessPause = whole;
            return worst;
        }

        private static void Pump(int ms)
        {
            var total = Stopwatch.StartNew();
            var one = new Stopwatch();
            do
            {
                one.Restart();
                Application.DoEvents();
                System.Threading.Thread.Sleep(5);
                MaxGap = Math.Max(MaxGap, one.ElapsedMilliseconds);
            } while (total.ElapsedMilliseconds < ms);
        }

        // 화면 스레드에서 하는 일 하나를 재면서 실행
        private static long Timed(Action action)
        {
            var t = Stopwatch.StartNew();
            action();
            long ms = t.ElapsedMilliseconds;
            MaxGap = Math.Max(MaxGap, ms);
            return ms;
        }

        private static bool WaitFor(Func<bool> done, int ms)
        {
            var t = Stopwatch.StartNew();
            while (!done()) { if (t.ElapsedMilliseconds > ms) return false; Pump(20); }
            return true;
        }

        private static void Shot(Control form, string name)
        {
            try
            {
                string dir = Path.Combine(work, "shots");
                Directory.CreateDirectory(dir);
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    using (Graphics g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(form.Handle, dc, 2); g.ReleaseHdc(dc); }
                    bmp.Save(Path.Combine(dir, name + ".png"));
                }
            }
            catch (Exception ex) { Note("그림 저장 실패 " + name + ": " + ex.Message); }
        }

        private static void Offscreen(Form form, int w, int h)
        {
            form.ShowInTaskbar = false;
            form.StartPosition = FormStartPosition.Manual;
            form.Bounds = new Rectangle(-32000, -32000, w, h);
        }

        private static void Session(params string[] lines)
        {
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllText(Path.Combine(Store.Dir, "새소식.json"), "[]", Encoding.UTF8);
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), lines, Encoding.UTF8);
        }

        private static MainForm Open()
        {
            var form = new MainForm { TestQuiet = true };
            Offscreen(form, 1280, 720);
            form.Show();
            Pump(2000);
            MaxGap = 0;
            return form;
        }

        internal static void Run(string folder, string part)
        {
            work = Path.GetFullPath(folder);
            outFile = Path.Combine(work, "ideas_test.txt");
            if (!AppDomain.CurrentDomain.BaseDirectory.StartsWith(work, StringComparison.OrdinalIgnoreCase)) { Check("시험 exe는 점검 폴더 안에 두어야 함", false, ""); return; }
            try
            {
                Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { Check("화면 스레드 예외 없음", false, e.Exception.ToString()); };
                if (part == "bundle") Bundle();
                else if (part == "content") Content();
                else if (part == "zippeek") ZipPeekTest();
                else if (part == "broken") Broken();
                else if (part == "welcome") Welcome();
                else if (part == "sort") Sort();
                else if (part == "design") Design();
                else if (part == "look") PreviewLook();
                else if (part == "zoomlook") ZoomLook();
                else if (part == "preview2") PreviewNew();
                else if (part == "cloudauto") { CloudAuto(); CloudSetting(); }
                else if (part == "contrast") Contrasts();
                else if (part == "narrow") Narrow();
                else if (part == "timing") Timing();
                else if (part == "listfix") ListFix();
                else if (part == "redx") RedX();
                else if (part == "keep") { Kept(); BrokenSettings(); }
                else if (part == "trashbar") TrashBar();
                else if (part == "savecancel") SaveCancel();
                else if (part == "ctxmenu") CtxMenu();
                else if (part == "skintext") SkinText();
                else if (part == "skins") SkinShots();
                else if (part == "skinpick") SkinPick();
                else if (part == "newmenu") NewMenu();
                else if (part == "rightclick") { RightClick(); SideWidth(); MaximizeKept(); }
                else if (part == "desktop6") Desktop6();
                else if (part == "desktop6slow") Desktop6Slow();
                else if (part == "version") VersionShots();
                else if (part == "merge10") Merge10Test();
                else if (part == "hwp") HwpPreviewTest();
                else if (part == "tabpick") TabPickTest();
                else if (part == "places") SearchPlacesTest();
                else if (part == "layout") LayoutTest();
                else if (part == "dashperf") DashPerfTest();
                else if (part == "fxbd") FxBdTest();
                else if (part == "fx1219") Fx1219Test();
                else if (part == "bundle864") Bundle864Test();
                else if (part == "fxsink") FxSinkTest();
                else if (part == "tabclose") TabCloseTest();
                else if (part == "slide0619") Slide0619Test();
                else if (part == "hover195") Hover195Test();
                else if (part == "copyfail") CopyFailTest();
                else if (part == "pages198") Pages198Test();
                else if (part == "dasha") DashATest();
                else if (part == "formats870") Formats870Test();
                else if (part == "share870") Share870Test();
                else if (part == "watch870") Watch870Test();
                else if (part == "clash871") Clash871Test();
                else if (part == "dragmagnet") DragMagnetTest();
                else Check("모르는 시험", false, part);
            }
            catch (Exception ex) { Check("시험이 끝까지 돎", false, ex.ToString()); }
            Note("SUMMARY " + part);
        }

        // 여는 시간 재기(두 판에 같은 코드): 창 · 파일 400개 폴더 · 설정창(처음 1번 + 이어서 3번의 가운데값)
        private static void Timing()
        {
            string first = Path.Combine(work, "first"), many = Path.Combine(work, "many");
            Directory.CreateDirectory(first); Directory.CreateDirectory(many);
            for (int i = 0; i < 400; i++) File.WriteAllText(Path.Combine(many, "파일 " + i + ".txt"), "x");
            Session("layout=2", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + first, "pane1=0\t" + first);
            Action<Func<bool>> spin = done => { var w = Stopwatch.StartNew(); while (!done() && w.ElapsedMilliseconds < 20000) { Application.DoEvents(); System.Threading.Thread.Sleep(1); } };
            var t = Stopwatch.StartNew();
            using (var form = new MainForm { TestQuiet = true })
            {
                Offscreen(form, 1280, 720); form.Location = new Point(0, 0); form.Show();
                var pane = form.TestPane(0);
                spin(() => pane.Current != null && pane.Current.Ready);
                form.Update(); Application.DoEvents();
                long open = t.ElapsedMilliseconds;
                Pump(1500);
                t.Restart();
                pane.Current.Go(many);
                var listField = typeof(FileRows).GetField("list", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                spin(() => pane.Current.TestRows != null && ((ListView)listField.GetValue(pane.Current.TestRows)).Items.Count >= 400);
                Check("파일 400개가 목록에 다 뜸", t.ElapsedMilliseconds < 20000, t.ElapsedMilliseconds + "ms");
                form.Update(); Application.DoEvents();
                long folder = t.ElapsedMilliseconds;
                var settings = new List<long>();
                for (int i = 0; i < 4; i++)
                {
                    Pump(300);
                    t.Restart();
                    using (var dialog = new SettingsDialog(delegate { }))
                    {
                        dialog.ShowInTaskbar = false; dialog.StartPosition = FormStartPosition.Manual; dialog.Location = new Point(0, 0);
                        dialog.Show(form); dialog.Update(); Application.DoEvents();
                        settings.Add(t.ElapsedMilliseconds);
                        dialog.Close();
                    }
                }
                var rest = settings.Skip(1).OrderBy(v => v).ToList();
                Note("TIMING " + open + " " + folder + " " + settings[0] + " " + rest[1]);
            }
        }

        private static IEnumerable<ToolStripItem> AllItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                if (item is ToolStripSeparator) continue;
                yield return item;
                var menu = item as ToolStripMenuItem;
                if (menu != null) foreach (var sub in AllItems(menu.DropDownItems)) yield return sub;
            }
        }

        private static void Bundle()
        {
            string a = Path.Combine(work, "a"), b = Path.Combine(work, "b"), c = Path.Combine(work, "c 지울 폴더"), d = Path.Combine(work, "d");
            foreach (string p in new[] { a, b, c, d }) Directory.CreateDirectory(p);
            File.WriteAllText(Path.Combine(a, "하나.txt"), "1");
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + a, "pane1=0\t" + b);
            Store.WritePairs("favorites.txt", new List<string[]> { new[] { "그냥 즐겨찾기", d, "", "", "" } });
            MainForm.BundleConfirm = delegate { return true; };

            using (var form = Open())
            {
                form.SetActive(form.TestPane(0), false);
                var open = form.OpenFolderList();
                Check("열린 폴더 목록 = 두 칸의 폴더(보는 칸부터)", open.Count == 2 && open[0] == a && open[1] == b, String.Join(" | ", open.ToArray()));
                using (var dialog = new BundleSaveDialog(open, "묶음 1"))
                {
                    Offscreen(dialog, dialog.Width, dialog.Height);
                    dialog.Show(form); Pump(400);
                    Shot(dialog, "bundle_save");
                    dialog.Folders.SetItemChecked(1, false);
                    Check("저장 창: 체크 풀면 빠짐", dialog.Chosen.Count == 1 && dialog.Chosen[0] == a, "");
                    dialog.Close();
                }
                Check("폴더 3개를 묶음으로 저장", form.SaveBundle("월말", new[] { a, b, c }), form.TestStatus);
                var rows = Store.ReadPairs("favorites.txt");
                Check("favorites.txt에 그룹 '월말' 3줄 + 원래 줄 그대로", rows.Count == 4 && rows.Count(r => r[2] == "월말") == 3 && rows.Any(r => r[0] == "그냥 즐겨찾기" && r[2] == ""), rows.Count + "줄");
            }

            using (var form = Open())   // 껐다 켠 뒤
            {
                form.SetActive(form.TestPane(0), false);
                Check("다시 켜도 묶음이 남아 있음", FolderBundles.Paths(form.TestFavorites, "월말").Count == 3, "");
                form.TestFillFavMenu();
                var menu = form.TestFavMenu.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "폴더 묶음");
                var one = menu == null ? null : menu.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "월말  (3개)");
                Check("즐겨찾기 메뉴 > 폴더 묶음 > 월말 (3개) > 4줄", one != null && one.DropDownItems.Count == 4, one == null ? "없음" : String.Join(",", one.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text).ToArray()));
                if (menu != null)
                {
                    var noTip = AllItems(menu.DropDownItems).Where(i => i.Enabled && String.IsNullOrEmpty(i.ToolTipText)).Select(i => i.Text).ToArray();
                    Check("묶음 메뉴 모든 줄에 마우스 설명", noTip.Length == 0 && !String.IsNullOrEmpty(menu.ToolTipText), String.Join(",", noTip));
                    var save = menu.DropDownItems[0] as ToolStripMenuItem;
                    Check("줄마다 자기 설명(윗줄 설명으로 안 덮임)", save.ToolTipText != menu.ToolTipText && one.DropDownItems[0].ToolTipText != menu.ToolTipText, save.ToolTipText);
                }

                Directory.Delete(c);
                int before = form.TestPane(0).Tabs.TabCount;
                long call = Timed(delegate { form.OpenBundle("월말", false); });
                bool done = WaitFor(() => form.LastBundleNotice != null, 8000);
                Pump(800);
                var tabs = form.TestPane(0).AllPaths();
                Check("모두 열기: 있는 폴더는 지금 칸 탭으로, 지운 폴더는 건너뜀", done && tabs.Contains(a) && tabs.Contains(b) && !tabs.Contains(c), "탭 " + before + "→" + tabs.Count);
                Check("건너뛴 폴더를 알려 줌", done && form.LastBundleNotice.Contains("건너뜀 1개") && form.LastBundleNotice.Contains("c 지울 폴더"), form.LastBundleNotice);
                Shot(form, "bundle_opened");
                form.LastBundleNotice = null;
                int count = form.TestPane(0).Tabs.TabCount;
                form.OpenBundle("월말", false);
                WaitFor(() => form.LastBundleNotice != null, 8000);
                Check("다시 열어도 같은 탭을 또 만들지 않음", form.TestPane(0).Tabs.TabCount == count, count + "→" + form.TestPane(0).Tabs.TabCount);

                form.LastBundleNotice = null;
                form.OpenBundle("월말", true);
                WaitFor(() => form.LastBundleNotice != null, 8000);
                Pump(800);
                string p0 = form.TestPane(0).Current.ParsingName, p1 = form.TestPane(1).Current.ParsingName;
                Check("칸마다 나눠 열기: 1번 칸=첫 폴더, 2번 칸=둘째 폴더", String.Equals(p0, a, StringComparison.OrdinalIgnoreCase) && String.Equals(p1, b, StringComparison.OrdinalIgnoreCase), p0 + " | " + p1);

                MainForm.BundleConfirm = delegate { return false; };
                bool replaced = form.SaveBundle("월말", new[] { d });
                Check("같은 이름 저장: '아니요'면 그대로", !replaced && FolderBundles.Paths(form.TestFavorites, "월말").Count == 3, "");
                form.DeleteBundle("월말");
                Check("지우기: '아니요'면 그대로", FolderBundles.Paths(form.TestFavorites, "월말").Count == 3, "");
                MainForm.BundleConfirm = delegate { return true; };
                var keep = form.TestFavorites.First(r => FavoriteStyle.At(r, 2) == "월말" && r[1] == a);
                keep[0] = "내가 붙인 이름";
                form.SaveBundle("월말", new[] { a, d });
                Check("같은 이름 저장 '예': 내용 교체 · 남는 폴더의 이름은 그대로 · 그룹 밖 줄 그대로",
                    FolderBundles.Paths(form.TestFavorites, "월말").SequenceEqual(new[] { a, d }) && form.TestFavorites.Any(r => r[0] == "내가 붙인 이름") && form.TestFavorites.Any(r => r[0] == "그냥 즐겨찾기"), "");

                // 같은 폴더(d)가 묶음에도 있고 그룹 밖에도 있음 → 왼쪽 목록에서 한 줄만 빠져야 함
                var node = Nodes(form.TestTree.Nodes).FirstOrDefault(n => n.Name == "fav" && n.Parent != null && n.Parent.Text == "월말" && String.Equals(n.Tag as string, d, StringComparison.OrdinalIgnoreCase));
                if (node != null) form.TestTreeMenu(node);
                var remove = form.lastTreeMenu == null ? null : form.lastTreeMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "즐겨찾기에서 빼기");
                if (remove != null) { remove.PerformClick(); Pump(200); }
                if (form.lastTreeMenu != null) form.lastTreeMenu.Close();
                Check("왼쪽 목록 '즐겨찾기에서 빼기'는 그 줄만", remove != null && !FolderBundles.Paths(form.TestFavorites, "월말").Contains(d) && form.TestFavorites.Any(r => r[1] == d && FavoriteStyle.At(r, 2) == ""), node == null ? "노드 없음" : "");

                var groupNode = Nodes(form.TestTree.Nodes).FirstOrDefault(n => n.Text == "월말" && n.Parent != null && n.Parent.Text.StartsWith("★"));
                if (groupNode != null) form.TestTreeMenu(groupNode);
                var texts = form.lastTreeMenu == null ? new string[0] : form.lastTreeMenu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text).ToArray();
                Check("왼쪽 목록 묶음 줄 오른쪽 클릭에 모두 열기·이름 바꾸기", texts.Contains("이 묶음 모두 열기") && texts.Contains("묶음 이름 바꾸기…"), String.Join(",", texts));
                if (form.lastTreeMenu != null) form.lastTreeMenu.Close();

                form.RenameBundle("월말", "월말 정산");
                Check("묶음 이름 바꾸기", FolderBundles.Names(form.TestFavorites).SequenceEqual(new[] { "월말 정산" }), String.Join(",", FolderBundles.Names(form.TestFavorites).ToArray()));
                form.DeleteBundle("월말 정산");
                Check("지우기 '예': 줄만 빠지고 폴더·파일은 그대로", FolderBundles.Names(form.TestFavorites).Count == 0 && Directory.Exists(a) && Directory.Exists(b) && File.Exists(Path.Combine(a, "하나.txt")) && Store.ReadPairs("favorites.txt").Count == 1, "");
                Check("묶음 열기·저장 중 화면 멈춤 1초 미만", MaxGap < 1000, "부르기 " + call + "ms · 최대 " + MaxGap + "ms");
            }
        }

        private static IEnumerable<TreeNode> Nodes(TreeNodeCollection nodes)
        {
            foreach (TreeNode n in nodes)
            {
                yield return n;
                foreach (var c in Nodes(n.Nodes)) yield return c;
            }
        }
    }

    public partial class MainForm
    {
        internal List<string[]> TestFavorites { get { return favorites; } }
        internal ToolStripMenuItem TestFavMenu { get { return favMenu; } }
        internal TreeView TestTree { get { return tree; } }
        internal void TestFillFavMenu() { FillFavMenu(); }
        internal void TestTreeMenu(TreeNode node) { lastTreeMenu = null; ShowTreeMenu(node, new Point(20, 20)); Application.DoEvents(); }
    }
}
#endif
