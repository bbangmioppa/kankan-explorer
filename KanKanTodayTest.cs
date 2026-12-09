// '오늘 판' · '옮긴 곳 열기' · 글꼴 미리보기 · 타일 겹침 점검(12/3). KANKAN_TEST_TODAY=<시험 exe가 든 빈 폴더> 일 때만 돈다.
// 창은 화면 밖. 다른 프로그램을 띄우거나 클립보드를 건드리지 않게 열기·복사·알림창은 가짜로 바꿔 끼운다.
#if KANKAN_TESTS   // 시험 빌드(build_test.bat)에만 들어감. 배포 build.bat 에는 이 파일이 없음.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KanKan
{
    internal static partial class TodaySelfTest
    {
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

        private static StringBuilder log;
        private static string outFile;
        private static int fails, count;
        private static readonly List<string> messages = new List<string>(), launched = new List<string>(), copies = new List<string>();
        private static int launchResult;

        private static void Check(string title, bool ok, string detail = "")
        {
            count++; if (!ok) fails++;
            log.AppendLine((ok ? "[통과] " : "[실패] ") + title + (detail.Length > 0 ? " · " + detail : ""));
            File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
        }

        private static void Note(string text) { log.AppendLine(text); File.WriteAllText(outFile, log.ToString(), Encoding.UTF8); }

        private static void Pump(int ms)
        {
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); }
        }

        private static bool Until(Func<bool> done, int ms)
        {
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); if (done()) return true; Thread.Sleep(10); }
            return done();
        }

        // 고침2(재검토 🔴): PrintWindow가 실패하거나 빈(투명) 그림을 주면 그 그림으로 대비를 재서 '1.00'이 나오던 문제.
        //   결과를 확인하고, 비었으면 창을 다시 칠한 뒤 여러 번(PW_RENDERFULLCONTENT → 기본 → 클라이언트만) 다시 찍는다. 끝내 비면 LastCaptureBlank=true.
        internal static bool LastCaptureBlank;
        internal static int LastCaptureTries;

        private static bool LooksBlank(Bitmap b)
        {
            int seen = 0, first = 0; bool varied = false;
            for (int y = 0; y < b.Height; y += 10)
                for (int x = 0; x < b.Width; x += 10)
                {
                    Color c = b.GetPixel(x, y);
                    if (c.A == 0) continue;   // 아무것도 안 칠해진 점
                    int v = c.ToArgb();
                    if (seen++ == 0) first = v; else if (v != first) varied = true;
                }
            return seen == 0 || !varied;
        }

        private static Bitmap Capture(Form form)
        {
            uint[] modes = { 2, 2, 0, 1, 3 };
            Bitmap bmp = null;
            LastCaptureBlank = true;
            for (int i = 0; i < modes.Length; i++)
            {
                LastCaptureTries = i + 1;
                if (i > 0) { try { form.Invalidate(true); form.Update(); form.Refresh(); } catch (Exception) { } Pump(400); }
                if (bmp != null) bmp.Dispose();
                bmp = new Bitmap(form.Width, form.Height);
                bool ok;
                using (Graphics g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); ok = PrintWindow(form.Handle, dc, modes[i]); g.ReleaseHdc(dc); }
                if (ok && !LooksBlank(bmp)) { LastCaptureBlank = false; break; }
            }
            return bmp;
        }

        private static void Paint(Control c) { using (var b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height))) c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); }

        private static void Shot(Form form, string path) { using (Bitmap b = Capture(form)) b.Save(path); }

        private static IEnumerable<Control> Tree(Control c) { return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Tree(x))); }

        private static IEnumerable<ToolStripMenuItem> Menus(ToolStripItemCollection items)
        {
            foreach (ToolStripMenuItem item in items.OfType<ToolStripMenuItem>())
            {
                yield return item;
                foreach (ToolStripMenuItem child in Menus(item.DropDownItems)) yield return child;
            }
        }

        private static List<TodayPanel.Item> Of(MainForm form, TodayPanel.Kind kind) { return form.TestToday.Items.Where(i => i.Kind == kind).ToList(); }

        private static Point Middle(Rectangle r) { return new Point(r.Left + r.Width / 2, r.Top + r.Height / 2); }

        private static string MakeFile(string folder, string name)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, "시험");
            return path;
        }

        private static string Download(string folder, string name, double minutesAgo)
        {
            string path = MakeFile(folder, name);
            DownloadSelfTest.Mark(path, DownloadSelfTest.WebZone);
            if (minutesAgo > 0) DownloadSelfTest.Times(path, DateTime.UtcNow.AddMinutes(-minutesAgo));
            return path;
        }

        // 시험 폴더만 지운다: 점검 폴더(work) 안 + 이번 시험이 만든 폴더 또는 빈 폴더. 그 밖에 내용이 있으면 거부.
        private static string sandbox;
        private static readonly HashSet<string> madeHere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int dataRound;

        private static bool Inside(string path, string root)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\') + "\\", top = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            return full.StartsWith(top, StringComparison.OrdinalIgnoreCase) && full.Length > top.Length;
        }

        private static void Fresh(string folder)
        {
            if (sandbox == null || !Inside(folder, sandbox)) throw new InvalidOperationException("시험 폴더 밖은 지우지 않아요: " + folder);
            if (Directory.Exists(folder))
            {
                if (!madeHere.Contains(Path.GetFullPath(folder)) && Directory.EnumerateFileSystemEntries(folder).Any())
                    throw new InvalidOperationException("이번 시험이 만들지 않은, 내용 있는 폴더라 지우지 않아요: " + folder);
                Directory.Delete(folder, true);
            }
            Directory.CreateDirectory(folder);
            madeHere.Add(Path.GetFullPath(folder));
        }

        // 설정·기록은 매번 새로 만든 빈 폴더에(진짜 data 폴더는 안 씀 · 지우지도 않음)
        private static void NewData()
        {
            string dir = Path.Combine(sandbox, "data-" + (++dataRound) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            if (Directory.Exists(dir)) throw new InvalidOperationException("시험 data 폴더가 이미 있어요: " + dir);
            Directory.CreateDirectory(dir);
            Store.TestDir = dir;
        }

        private static MainForm Open(string view, string favoritesA, string favoritesB, Rectangle bounds)
        {
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllText(Path.Combine(Store.Dir, "새소식.json"), "[]", Encoding.UTF8);
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), new[] { "layout=1", "welcome=0", "preview=0", "dashboard=0",
                "browserFolderCatch=0", "pane0=0\t" + view }, Encoding.UTF8);
            File.WriteAllLines(Path.Combine(Store.Dir, "favorites.txt"), new[] { "공사 서류\t" + favoritesA, "도면\t" + favoritesB, "받은 파일\t" + view }, Encoding.UTF8);
            var form = new MainForm();
            form.TestQuiet = true; form.ShowInTaskbar = false;
            form.StartPosition = FormStartPosition.Manual; form.Bounds = bounds;
            form.Show(); Pump(1500);
            return form;
        }

        private static void Fakes()
        {
            MainForm.TodayMessage = (owner, text) => messages.Add(text);
            FileLauncher.Runner = (path, hwnd) => { lock (launched) launched.Add(path); return launchResult; };
            FontPreviewForm.CopyText = text => copies.Add(text);
        }

        private static void FakeDisks(ref int hungAsked)
        {
            int[] asked = { 0 };
            DiskScan.Roots = () => new[] { "C:\\", "D:\\", "N:\\", "X:\\" };
            DiskScan.Query = root =>
            {
                if (root == "C:\\") return new DiskRow { Root = root, State = 1, Total = 476L << 30, Free = 213L << 30 };
                if (root == "D:\\") return new DiskRow { Root = root, State = 1, Total = 931L << 30, Free = 31L << 30 };
                if (root == "N:\\") return new DiskRow { Root = root, State = 2 };
                Interlocked.Increment(ref asked[0]); hungCalls = asked[0];
                Thread.Sleep(600000);                                   // 답 없는(끊긴) 드라이브 흉내
                return new DiskRow { Root = root, State = 3 };
            };
            DiskScan.Reset();
        }

        private static volatile int hungCalls;

        internal static void Run(string work)
        {
            log = new StringBuilder(); fails = count = 0;
            outFile = Path.Combine(work, "today_test.txt");
            if (!AppDomain.CurrentDomain.BaseDirectory.StartsWith(Path.GetFullPath(work), StringComparison.OrdinalIgnoreCase))
            { Check("시험 exe는 점검 폴더 안에 두어야 함", false); return; }
            // 점검 폴더는 임시 폴더 아래의 새 폴더여야 한다(exe·표시 파일 말고 다른 내용이 있으면 거부)
            string temp = Path.GetFullPath(Path.GetTempPath());
            string[] extra = Directory.EnumerateFileSystemEntries(work).Where(x => !x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !x.EndsWith(".flag", StringComparison.OrdinalIgnoreCase)
                && !String.Equals(x, outFile, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (!Inside(work, temp) || extra.Length > 0)
            { Check("점검 폴더는 임시 폴더 아래 새 폴더(exe만 있음)", false, extra.Length + "개 더 있음"); return; }
            sandbox = Path.GetFullPath(work);
            NewData();
            Check("시험 data 는 새 임시 폴더(진짜 data 아님)", Store.Dir.StartsWith(sandbox, StringComparison.OrdinalIgnoreCase) && !Directory.EnumerateFileSystemEntries(Store.Dir).Any(), Store.Dir.Substring(sandbox.Length));
            Fakes();
            if (SlowTest.LocalDrivesOnly)
            {
                string root = Path.GetPathRoot(work);
                DiskScan.Roots = () => new[] { root };
                DiskScan.Query = path => new DiskRow { Root = path, State = 1, Total = 512L << 30, Free = 256L << 30 };
            }
            try
            {
                if (File.Exists(Path.Combine(work, "keys.flag"))) { outFile = Path.Combine(work, "keys_test.txt"); Keys_(work); }
                else if (File.Exists(Path.Combine(work, "shortcut-logic.flag")))
                {
                    string view = Path.Combine(work, "shortcut-view");
                    Fresh(view);
                    using (var form = Open(view, view, view, new Rectangle(-32000, -32000, 1280, 760)))
                    {
                        Keys(form);
                        Rebind(form, view);
                        form.Close();
                    }
                }
                else if (File.Exists(Path.Combine(work, "motion.flag"))) { outFile = Path.Combine(work, "motion_test.txt"); MotionFx(work); }
                else if (File.Exists(Path.Combine(work, "tiles.flag"))) { outFile = Path.Combine(work, "tiles_test.txt"); Tiles(work); }
                else if (File.Exists(Path.Combine(work, "undo.flag")))
                {
                    string dir = Path.Combine(work, "undo-view"); Fresh(dir);
                    using (var form = Open(dir, dir, dir, new Rectangle(-32000, -32000, 1280, 760)))
                    {
                        CopyUndoSafety(form, work);
                        MoveRenameUndoSafety(form, work);
                    }
                }
                else if (File.Exists(Path.Combine(work, "speed.flag"))) { outFile = Path.Combine(work, "speed.txt"); Speed(work); }
                else if (File.Exists(Path.Combine(work, "tree.flag"))) { outFile = Path.Combine(work, "tree_test.txt"); string s2 = Path.Combine(work, "today"); Fresh(s2); TreeInk(work, s2); Note("점검 " + count + "개 · " + (fails == 0 ? "모두 통과" : "실패 " + fails + "건")); return; }
                else All(work);
            }
            catch (Exception ex) { Check("시험이 중간에 멈추지 않음", false, ex.ToString()); }
            Note("점검 " + count + "개 · " + (fails == 0 ? "모두 통과" : "실패 " + fails + "건"));
        }

        private static void All(string work)
        {
            string shots = Path.Combine(work, "today"), fontShots = Path.Combine(work, "font");
            string view = Path.Combine(work, "받는곳"), docs = Path.Combine(work, "공사 서류"), drawings = Path.Combine(work, "도면"), empty = Path.Combine(work, "빈받는곳");
            foreach (string d in new[] { shots, fontShots, view, docs, drawings, empty }) Fresh(d);
            int ignored = 0;
            FakeDisks(ref ignored);
            RecentArrivals.TestFolders = new[] { empty };
            Motion.TestReduced = false;

            MainForm kept;
            using (var form = Open(view, docs, drawings, new Rectangle(-32000, -32000, 1280, 760)))
            {
                kept = form;
                Keys(form);
                Rebind(form, shots);
                Recent(form, docs);
                Guards(form, docs);
                Coalesce(form, empty);
                Slide(form, shots);
                Arrived(form, view, empty);
                Disks(form, shots);
                Effects(form);
                Idle(form, empty);
                Skins(form, view, docs, drawings, shots);
                form.CloseToday(); Pump(500);
                Moved(form, work, shots);
                Fonts(form, work, fontShots);
                Round2(form, work);
                Round3(form, work);
                Round4(form, work);
                CopyUndoSafety(form, work);
                MoveRenameUndoSafety(form, work);
                form.Close();
            }
            Check("닫기·Dispose 정리 한 길(구독·타이머 내려놓음)", kept.TestExtrasReleased);
            Contrast(work);
            Note("\r\n## 덤: 타일 보기 글 겹침");
            Tiles(work);
            TreeInk(work, shots);
        }

        // ── 1. 단축키 ──
        private static void Keys(MainForm form)
        {
            Note("\r\n## 단축키");
            var menu = Tree(form).OfType<MenuStrip>().First();
            var shown = Menus(menu.Items).Where(i => !String.IsNullOrEmpty(i.ShortcutKeyDisplayString)).Select(i => i.ShortcutKeyDisplayString + " " + i.Text).ToList();
            foreach (string key in new[] { "F12", "Ctrl+Shift+R", "Ctrl+Shift+G", "Ctrl+Shift+O" })
            {
                var uses = shown.Where(s => s.StartsWith(key + " ")).ToList();
                var table = HelpTable.All.Where(e => e.Keys.Split(new[] { " · ", ", ", " / " }, StringSplitOptions.None).Any(k => k.Trim() == key)).Select(e => e.Name).ToList();
                bool free = key == "Ctrl+Shift+O" ? uses.Count == 0 && table.Count == 0 : uses.Count == 1 && table.Count == 1;
                Check("겹침 검사 " + key, free, "메뉴: " + String.Join(", ", uses.ToArray()) + " · 설명표: " + String.Join(", ", table.ToArray()));
            }
            Check("F2(이름 바꾸기)는 오늘 판에 안 씀", MainForm.TodayKeys(0) != System.Windows.Forms.Keys.F2 && MainForm.TodayKeys(1) != System.Windows.Forms.Keys.F2);
            Motion.TestReduced = true;
            form.HandleExtraKey(System.Windows.Forms.Keys.F12); bool opened = form.TodayOpen;
            form.HandleExtraKey(System.Windows.Forms.Keys.F12);
            Check("F12 로 열고 닫기", opened && !form.TodayOpen);
            var combo = System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift | System.Windows.Forms.Keys.O;
            Check("기본(F12)일 때 Ctrl+Shift+O 는 아무 일 없음", !form.HandleExtraKey(combo) && !form.TodayOpen);
            form.SetTodayKey(1);
            bool f12 = form.HandleExtraKey(System.Windows.Forms.Keys.F12);
            bool alt = form.HandleExtraKey(combo); opened = form.TodayOpen; form.HandleExtraKey(combo);
            Check("대안 키로 바꾸면 Ctrl+Shift+O 만 됨", !f12 && alt && opened && !form.TodayOpen);
            Check("바꾼 키가 설정에 저장됨", form.TestSessionLines().Contains("todayKey=1"));
            form.SetTodayKey(2);
            Check("'단축키 없음'이면 두 키 다 안 먹음", !form.HandleExtraKey(System.Windows.Forms.Keys.F12) && !form.HandleExtraKey(combo) && !form.TodayOpen);
            form.SetTodayKey(0);
            Motion.TestReduced = false;
        }

        // ── 1-2. 단축키 보이기·바꾸기 ──
        private static void Rebind(MainForm form, string shots)
        {
            Note("\r\n## 단축키 바꾸기");
            Shortcuts.ResetAll(); form.ShortcutsChanged();
            var c = System.Windows.Forms.Keys.Control; var s = System.Windows.Forms.Keys.Shift; var a = System.Windows.Forms.Keys.Alt;
            var bad = Shortcuts.All.Where(x => Shortcuts.Check(x.Default, x.Id) != null).Select(x => x.Name).ToArray();
            Check("기본 단축키 7개는 서로 안 겹치고 막힌 키가 아님", Shortcuts.All.Count == 7 && bad.Length == 0, String.Join(",", bad));
            var blocked = new[] { c | System.Windows.Forms.Keys.C, c | System.Windows.Forms.Keys.V, c | System.Windows.Forms.Keys.X, c | System.Windows.Forms.Keys.Z, c | System.Windows.Forms.Keys.A,
                c | System.Windows.Forms.Keys.W, c | System.Windows.Forms.Keys.D, c | System.Windows.Forms.Keys.D1, c | System.Windows.Forms.Keys.Tab, c | System.Windows.Forms.Keys.Escape, c | s | System.Windows.Forms.Keys.Escape,
                a | System.Windows.Forms.Keys.F4, a | System.Windows.Forms.Keys.Tab, a | System.Windows.Forms.Keys.F, a | System.Windows.Forms.Keys.Left, c | a | System.Windows.Forms.Keys.Delete, c | s | System.Windows.Forms.Keys.N,
                System.Windows.Forms.Keys.F1, System.Windows.Forms.Keys.F2, System.Windows.Forms.Keys.F5, System.Windows.Forms.Keys.F9, System.Windows.Forms.Keys.F10, System.Windows.Forms.Keys.Delete, System.Windows.Forms.Keys.Enter,
                System.Windows.Forms.Keys.Escape, System.Windows.Forms.Keys.Space, System.Windows.Forms.Keys.A, s | System.Windows.Forms.Keys.A, System.Windows.Forms.Keys.D3, System.Windows.Forms.Keys.LWin,
                c | System.Windows.Forms.Keys.ControlKey, c | s | System.Windows.Forms.Keys.ShiftKey, s | System.Windows.Forms.Keys.Insert, c | System.Windows.Forms.Keys.Home };
            var leaked = blocked.Where(k => Shortcuts.Check(k, Shortcuts.Today) == null).Select(k => k.ToString()).ToArray();
            Check("Windows·필수 키 " + blocked.Length + "개 막힘(이유를 알려 줌)", leaked.Length == 0, String.Join(" / ", leaked));
            var allowed = new[] { System.Windows.Forms.Keys.F3, System.Windows.Forms.Keys.F11, System.Windows.Forms.Keys.F12, c | s | System.Windows.Forms.Keys.O, c | a | System.Windows.Forms.Keys.H, c | System.Windows.Forms.Keys.G, c | System.Windows.Forms.Keys.F7, System.Windows.Forms.Keys.None };
            var refused = allowed.Where(k => Shortcuts.Check(k, Shortcuts.Today) != null).Select(k => k + " " + Shortcuts.Check(k, Shortcuts.Today)).ToArray();
            Check("쓸 수 있는 키는 받음", refused.Length == 0, String.Join(" / ", refused));
            string reason = Shortcuts.Set(Shortcuts.Font, c | s | System.Windows.Forms.Keys.R);
            Check("겹치면 누가 쓰는지 알려 주고 안 바꿈", reason != null && reason.Contains("방금 연 파일 다시 열기") && Shortcuts.Text(Shortcuts.Font) == "Ctrl+Shift+G", reason ?? "(null)");

            var menu = Tree(form).OfType<MenuStrip>().First();
            Func<string, string> shownKey = name => String.Join("|", Menus(menu.Items).Where(i => i.Text.StartsWith(name)).Select(i => i.ShortcutKeyDisplayString ?? "").ToArray());
            Func<string, ToolStripButton> button = name => Tree(form).OfType<ToolStrip>().SelectMany(t => t.Items.OfType<ToolStripButton>()).First(b => b.Text.StartsWith(name));
            Check("메뉴 옆에 지금 단축키(오늘 판·다시 열기·글꼴·비교·검색·경로·탭)", shownKey("오늘 판") == "F12" && shownKey("방금 연 파일") == "Ctrl+Shift+R" && shownKey("글꼴 크게") == "Ctrl+Shift+G"
                && shownKey("두 폴더 비교") == "Ctrl+Shift+D" && shownKey("PC 전체에서") == "Ctrl+Shift+F" && shownKey("폴더 경로 복사") == "Ctrl+Shift+C" && shownKey("닫은 탭") == "Ctrl+Shift+T");
            var viewMenu = menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith("보기"));
            bool send = form.SendWithF5F6;
            form.SendWithF5F6 = true; viewMenu.ShowDropDown(); string withSend = shownKey("목록 새로 고침"); viewMenu.HideDropDown();
            form.SendWithF5F6 = false; viewMenu.ShowDropDown(); string without = shownKey("목록 새로 고침"); viewMenu.HideDropDown();
            form.SendWithF5F6 = send;
            Check("F5 메뉴 표시: 옆 칸 복사 설정이면 조건을 적음", withSend == "F5 (고른 게 없을 때)" && without == "F5", withSend + " / " + without);
            Check("윗줄 버튼 옆·툴팁에 단축키", button("오늘 판").Text == "오늘 판 (F12)" && button("오늘 판").ToolTipText.EndsWith("· F12") && button("전체 검색").ToolTipText.EndsWith("· Ctrl+Shift+F"), button("오늘 판").Text);

            Motion.TestReduced = true;
            Shortcuts.Set(Shortcuts.Today, System.Windows.Forms.Keys.F3); Shortcuts.Set(Shortcuts.Reopen, System.Windows.Forms.Keys.F11);
            Shortcuts.Set(Shortcuts.Search, c | a | System.Windows.Forms.Keys.S); Shortcuts.Set(Shortcuts.Compare, c | a | System.Windows.Forms.Keys.B);
            form.ShortcutsChanged();
            bool oldKey = form.HandleExtraKey(System.Windows.Forms.Keys.F12);
            bool newKey = form.HandleExtraKey(System.Windows.Forms.Keys.F3); Pump(600);
            Check("바꾼 키로 열림 · 옛 키는 안 먹음", !oldKey && newKey && form.TodayOpen);
            var head = Of(form, TodayPanel.Kind.Section).FirstOrDefault(i => i.Text == "방금 연 파일");
            var close = Of(form, TodayPanel.Kind.Close).First();
            Check("오늘 판 안 표시도 바로 바뀜", form.TodayKeyHint == "F3로 열고 닫기" && close.Tip.EndsWith("(F3)") && head != null && head.Right == "F11", form.TodayKeyHint + " / " + (head == null ? "" : head.Right));
            Check("메뉴·버튼·툴팁·사용법이 바로 바뀜", shownKey("오늘 판") == "F3" && shownKey("방금 연 파일") == "F11" && shownKey("PC 전체에서") == "Ctrl+Alt+S" && button("오늘 판").Text == "오늘 판 (F3)"
                && button("오늘 판").ToolTipText.EndsWith("· F3") && button("전체 검색").ToolTipText.EndsWith("· Ctrl+Alt+S")
                && Menus(menu.Items).First(i => i.Text == "오늘 판").ToolTipText.EndsWith("· F3") && HelpTable.Find("오늘 판").Keys == "F3" && HelpTable.Find("오늘 판").How.Contains("F3나 ✕"), HelpTable.Find("오늘 판").How);
            Shot(form, Path.Combine(shots, "keys_changed_today.png"));
            form.HandleExtraKey(System.Windows.Forms.Keys.F3); Pump(600);
            form.ApplyLayout(2); Pump(800); form.TestPane(1).NewTab(Path.GetDirectoryName(shots), true); Pump(1200); form.SetActive(form.TestPane(0), false);
            bool compareOld = form.HandleExtraKey(c | s | System.Windows.Forms.Keys.D);
            bool compareNew = form.HandleExtraKey(c | a | System.Windows.Forms.Keys.B); Pump(800); bool comparing = form.TestCompareBar.Active;
            form.HandleExtraKey(c | a | System.Windows.Forms.Keys.B); Pump(500);
            int panesNow = form.PaneCount;
            form.TestPane(1).CloseTab(form.TestPane(1).Tabs.SelectedIndex); form.ApplyLayout(1); Pump(800);
            Check("두 폴더 비교도 바꾼 키로 켜고 끔", !compareOld && compareNew && comparing && !form.TestCompareBar.Active, compareOld + " " + compareNew + " " + comparing + " " + form.TestCompareBar.Active + " · " + form.TestStatus + " · 칸 " + panesNow);
            form.TestSkinScript("1:3"); Pump(1200);
            Check("스킨을 바꿔도 오늘 판 버튼 그림 유지", button("오늘 판").Image != null);

            var lines = form.TestSessionLines();
            Check("바꾼 키가 설정에 저장됨", lines.Contains("keys.today=" + (int)System.Windows.Forms.Keys.F3) && lines.Contains("keys.reopen=" + (int)System.Windows.Forms.Keys.F11) && !lines.Any(l => l.StartsWith("keys.font=")));
            var saved = lines.Where(l => l.StartsWith("keys.") || l.StartsWith("todayKey=")).ToDictionary(l => l.Split('=')[0], l => l.Split('=')[1]);
            Shortcuts.ResetAll(); Shortcuts.Load(saved);
            Check("다시 읽으면 그대로", Shortcuts.Text(Shortcuts.Today) == "F3" && Shortcuts.Text(Shortcuts.Reopen) == "F11" && Shortcuts.Text(Shortcuts.Compare) == "Ctrl+Alt+B");
            Shortcuts.Load(new Dictionary<string, string> { { "todayKey", "1" } }); bool old1 = Shortcuts.Text(Shortcuts.Today) == "Ctrl+Shift+O";
            Shortcuts.Load(new Dictionary<string, string> { { "todayKey", "2" } }); bool old2 = Shortcuts.Text(Shortcuts.Today) == "";
            Check("옛 설정(todayKey)도 읽음", old1 && old2);
            Shortcuts.Load(new Dictionary<string, string> { { "keys.font", ((int)(c | System.Windows.Forms.Keys.C)).ToString() }, { "keys.compare", ((int)(c | s | System.Windows.Forms.Keys.R)).ToString() }, { "keys.search", "abc" } });
            var used = Shortcuts.All.Where(x => x.Keys != System.Windows.Forms.Keys.None).Select(x => x.Keys).ToList();
            Check("망가진 설정(막힌 키·겹침)은 버리고 기본값", Shortcuts.Text(Shortcuts.Font) == "Ctrl+Shift+G" && Shortcuts.Text(Shortcuts.Compare) == "Ctrl+Shift+D" && used.Distinct().Count() == used.Count);
            Shortcuts.Load(new Dictionary<string, string> { { "keys.font", ((int)(c | s | System.Windows.Forms.Keys.R)).ToString() }, { "keys.reopen", ((int)(c | s | System.Windows.Forms.Keys.G)).ToString() } });
            Check("서로 맞바꾼 키도 읽힘", Shortcuts.Text(Shortcuts.Font) == "Ctrl+Shift+R" && Shortcuts.Text(Shortcuts.Reopen) == "Ctrl+Shift+G");
            Shortcuts.ResetAll(); Shortcuts.Set(Shortcuts.Today, System.Windows.Forms.Keys.F3); Shortcuts.Set(Shortcuts.Font, System.Windows.Forms.Keys.F12);
            Check("기본값 되돌리기: 그 키를 남이 쓰면 알려 줌", Shortcuts.Reset(Shortcuts.Today) != null && Shortcuts.Text(Shortcuts.Today) == "F3");
            Shortcuts.ResetAll(); form.ShortcutsChanged();
            Check("모두 기본값으로", shownKey("오늘 판") == "F12" && button("오늘 판").Text == "오늘 판 (F12)" && !form.TestSessionLines().Any(l => l.StartsWith("keys.")));
            Shortcuts.Set(Shortcuts.Today, System.Windows.Forms.Keys.None); form.ShortcutsChanged();
            Check("'단축키 없음'이면 글도 안 보임", shownKey("오늘 판") == "" && button("오늘 판").Text == "오늘 판" && button("오늘 판").ToolTipText.EndsWith("일을 이어서 할 때") && !HelpTable.Find("오늘 판").How.Contains("{") && HelpTable.Find("오늘 판").How.Contains("✕로 닫아요"));
            Shortcuts.ResetAll(); form.ShortcutsChanged();

            foreach (var tone in new[] { new[] { "3", "dark" }, new[] { "0", "light" } })
            {
                form.TestSkinScript("1:" + tone[0]); Pump(1200);
                using (var dialog = new ShortcutDialog(() => form.ShortcutsChanged()))
                using (var capture = new KeyCaptureDialog(Shortcuts.Today))
                {
                    dialog.StartPosition = capture.StartPosition = FormStartPosition.Manual;
                    dialog.Location = capture.Location = new Point(-32000, -32000);
                    dialog.Show(); Pump(500);
                    bool conflict = !dialog.Apply(Shortcuts.Font, System.Windows.Forms.Keys.F12) && dialog.Result.Text.Contains("오늘 판");
                    bool changed = dialog.Apply(Shortcuts.Font, System.Windows.Forms.Keys.F11) && dialog.KeyLabels[Shortcuts.Font].Text == "F11" && shownKey("글꼴 크게") == "F11";
                    dialog.Apply(Shortcuts.Font, System.Windows.Forms.Keys.F12);
                    Shot(dialog, Path.Combine(shots, "keys_dialog_" + tone[1] + ".png"));
                    Check("바꾸기 창: 겹침 알림·바로 반영(" + tone[1] + ")", conflict && changed, dialog.Result.Text);
                    dialog.Apply(Shortcuts.Font, c | s | System.Windows.Forms.Keys.G);
                    capture.Show(); Pump(300);
                    bool no = !capture.Take(c | System.Windows.Forms.Keys.V) && capture.Message.Text.Contains("붙여넣기") && !capture.Take(c | System.Windows.Forms.Keys.ControlKey);
                    capture.Refresh(); Shot(capture, Path.Combine(shots, "keys_capture_" + tone[1] + ".png"));
                    var low = Tree(dialog).Concat(Tree(capture)).OfType<Label>().Concat<Control>(Tree(dialog).OfType<Button>()).Concat(Tree(capture).OfType<Button>())
                        .Where(x => ExplorerTheme.Contrast(x.ForeColor, x.BackColor) < 4.5).Select(x => x.Text + " " + ExplorerTheme.Contrast(x.ForeColor, x.BackColor).ToString("0.00")).ToArray();
                    Check("단축키 창 글 대비 4.5:1 이상(" + tone[1] + ")", low.Length == 0, String.Join(" / ", low));
                    bool yes = capture.Take(System.Windows.Forms.Keys.F3) && capture.Chosen == System.Windows.Forms.Keys.F3;
                    Check("새 키 누르기: 막힌 키는 이유를 보이고 기다림(" + tone[1] + ")", no && yes);
                }
            }

            // 설정 창 → '단축키 바꾸기' → 바꾸면 설정 줄 글도 갱신 → 부문 기본값
            var askWas = SaveAsk.Answer; SaveAsk.Answer = owner => DialogResult.Yes;   // 12/8: 닫을 때 '저장'이라고 답함
            string before = null, after = null, restored = null, searchRow = null; bool opened = false;
            var inner = new System.Windows.Forms.Timer { Interval = 400 };
            inner.Tick += delegate
            {
                var dialog = Application.OpenForms.OfType<ShortcutDialog>().FirstOrDefault();
                if (dialog == null) return;
                inner.Stop(); opened = true; dialog.Apply(Shortcuts.Today, System.Windows.Forms.Keys.F3); dialog.Apply(Shortcuts.Search, System.Windows.Forms.Keys.F11); dialog.Close();
            };
            var outer = new System.Windows.Forms.Timer { Interval = 600 };
            outer.Tick += delegate
            {
                outer.Stop();
                var settings = Application.OpenForms.OfType<SettingsDialog>().FirstOrDefault();
                if (settings == null) return;
                try
                {
                    var row = Tree(settings).OfType<Button>().First(b => b.Text.StartsWith("단축키 바꾸기"));
                    before = row.Text; inner.Start(); row.PerformClick(); after = row.Text;
                    settings.SelectGroup(SettingsGroup.Search);
                    searchRow = Tree(settings).OfType<Button>().First(b => b.Text.StartsWith("PC 전체에서 파일 검색")).Text;
                    settings.SelectGroup(SettingsGroup.Appearance);
                    Shot(settings, Path.Combine(shots, "keys_settings.png"));
                    Tree(settings).OfType<Button>().First(b => b.Text == "기본값으로 되돌리기").PerformClick();
                    restored = row.Text;
                }
                finally { inner.Stop(); settings.Close(); }
            };
            outer.Start(); form.ShowSettings(SettingsGroup.Appearance); outer.Dispose(); inner.Dispose();
            Check("설정에서 바꾸면 설정 줄 글도 바로 갱신", opened && before != null && before.EndsWith("오늘 판 F12") && after.EndsWith("오늘 판 F3") && searchRow.EndsWith("F11"), before + " → " + after + " / " + searchRow);
            Check("보기·스킨 기본값 되돌리기 = 오늘 판 키 F12", restored != null && restored.EndsWith("오늘 판 F12"), restored ?? "(null)");

            // F12를 다른 기능에 준 상태에서 '기본값으로 되돌리기' → 말없이 넘어가지 않고 까닭을 알림
            Shortcuts.ResetAll(); Shortcuts.Set(Shortcuts.Today, System.Windows.Forms.Keys.F3); Shortcuts.Set(Shortcuts.Font, System.Windows.Forms.Keys.F12); form.ShortcutsChanged();
            string warned = null, kept = null, cleared = null, plain = null;
            var again = new System.Windows.Forms.Timer { Interval = 600 };
            again.Tick += delegate
            {
                again.Stop();
                var settings = Application.OpenForms.OfType<SettingsDialog>().FirstOrDefault();
                if (settings == null) return;
                try
                {
                    var row = Tree(settings).OfType<Button>().First(b => b.Text.StartsWith("단축키 바꾸기"));
                    var reset = Tree(settings).OfType<Button>().First(b => b.Text == "기본값으로 되돌리기");
                    reset.PerformClick(); Pump(300);
                    var label = Tree(settings).OfType<Label>().FirstOrDefault(l => l.Text.StartsWith("⚠ 오늘 판 키"));
                    warned = label == null ? "" : label.Text; kept = row.Text;
                    if (label != null) using (var g = label.CreateGraphics())
                        warned += TextRenderer.MeasureText(g, label.Text, label.Font, new Size(label.Width, 1000), TextFormatFlags.WordBreak).Height <= label.Height ? "" : " [글 잘림]";
                    if (label != null && !label.Parent.ClientRectangle.Contains(label.Bounds)) warned += " [화면 밖]";
                    Shot(settings, Path.Combine(shots, "keys_reset_blocked.png"));
                    Shortcuts.Reset(Shortcuts.Font); reset.PerformClick(); Pump(300);
                    cleared = row.Text; plain = Tree(settings).OfType<Label>().Any(l => l.Text.StartsWith("⚠ 오늘 판 키")) ? "경고 남음" : "경고 없음";
                }
                finally { settings.Close(); }
            };
            again.Start(); form.ShowSettings(SettingsGroup.Appearance); again.Dispose();
            Check("되돌리기가 막히면 까닭이 바로 보임(글 안 잘림·스크롤 안 해도)", warned != null && warned.Contains("글꼴") && !warned.Contains("[글 잘림]") && !warned.Contains("[화면 밖]") && kept.EndsWith("오늘 판 F3"), (warned ?? "(null)") + " / " + kept);
            Check("막은 키가 풀리면 되돌아가고 경고도 사라짐", cleared != null && cleared.EndsWith("오늘 판 F12") && plain == "경고 없음", cleared + " / " + plain);
            SaveAsk.Answer = askWas;
            Shortcuts.ResetAll(); form.ShortcutsChanged(); form.TestSkinScript("1:0"); Pump(800);
            Motion.TestReduced = false;
        }

        // ── 어두운 스킨의 왼쪽 목록: 화면에 실제로 칠해진 점으로 대비를 잰다 ──
        private static void TreeInk(string work, string shots)
        {
            Note("\r\n## 왼쪽 목록 글자 대비(화면 점)");
            NewData();
            string top = Path.Combine(work, "즐겨찾기시험");
            Fresh(top);
            foreach (string d in new[] { "현장 사진", "견적서", "회의 자료" }) Directory.CreateDirectory(Path.Combine(top, d, "2026"));
            var bounds = new Rectangle(-32000, -32000, 1280, 900);
            Action favoritesFile = () => File.WriteAllLines(Path.Combine(Store.Dir, "favorites.txt"), new[] { "공사 서류\t" + top, "빨강	" + top + "		1", "주황	" + top + "		2", "초록	" + top + "		3", "파랑	" + top + "		4", "회색	" + top + "	묶음	5" }, Encoding.UTF8);
            foreach (var tone in new[] { new[] { "3", "dark" }, new[] { "0", "light" }, new[] { "4", "forest" } })
            {
                // 스킨을 저장해 두고 켜서 '처음부터 그 스킨'인 화면을 본다
                Directory.CreateDirectory(Store.Dir);
                File.WriteAllText(Path.Combine(Store.Dir, "새소식.json"), "[]", Encoding.UTF8);
                File.WriteAllLines(Path.Combine(Store.Dir, "appearance.txt"), new[] { "preset=" + tone[0] }, Encoding.UTF8);
                File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), new[] { "layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0	" + top }, Encoding.UTF8);
                favoritesFile();
                using (var form = new MainForm())
                {
                    form.TestQuiet = true; form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Bounds = bounds;
                    form.Show(); Pump(1500);
                    TreeView tree = Tree(form).OfType<TreeView>().First();
                    TreeNode fav = tree.Nodes.Cast<TreeNode>().First(n => n.Text.Contains("즐겨찾기"));
                    foreach (TreeNode n in fav.Nodes) { n.Expand(); foreach (TreeNode child in n.Nodes) child.Expand(); if (n.Nodes.Count > 0 && n.Name != "fav") foreach (TreeNode child in n.Nodes) { child.Expand(); } break; }
                    TreeNode group = fav.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Text.Contains("묶음"));
                    if (group != null) group.Expand();
                    Pump(600);
                    foreach (string state in new[] { "", "selected" })
                    {
                        tree.SelectedNode = state.Length == 0 ? null : fav.Nodes[0].Nodes[0];
                        tree.TopNode = tree.Nodes[0]; Pump(500);
                        var low = new List<string>(); int measured = 0; double worst = 99, faint = 99; bool blankShot = false; int shotTries = 0;
                        using (Bitmap all = Capture(form))
                        {
                            blankShot = LastCaptureBlank; shotTries = LastCaptureTries;
                            Point origin = tree.PointToScreen(Point.Empty); origin.Offset(-form.Left, -form.Top);
                            for (TreeNode n = tree.Nodes[0]; n != null; n = n.NextVisibleNode)
                            {
                                Rectangle r = n.Bounds; r.Intersect(tree.ClientRectangle);
                                if (r.Width < 8 || r.Height < 10) continue;
                                r.Offset(origin);
                                Color back; double painted = InkContrast(all, r, out back); measured++; faint = Math.Min(faint, painted);
                                // 글자색(지정값)과 실제 칠해진 바탕의 대비 · 선택 줄은 Windows 가 색을 바꿔 칠하므로 칠해진 점으로
                                Color ink = n.ForeColor.IsEmpty ? tree.ForeColor : n.ForeColor;
                                double ratio = n == tree.SelectedNode ? painted : ExplorerTheme.Contrast(ink, back); worst = Math.Min(worst, ratio);
                                if (ratio < 4.5 || painted < 2.5) low.Add(n.Text + " " + ratio.ToString("0.00") + "/" + painted.ToString("0.00"));
                            }
                            all.Save(Path.Combine(shots, "tree_" + tone[1] + (state.Length == 0 ? "" : "_selected") + ".png"));
                        }
                        Check("왼쪽 목록 모든 줄 대비 4.5:1 이상(" + tone[1] + "로 켬" + (state.Length == 0 ? "" : " · 하위 폴더 고름") + ")", !blankShot && measured >= 10 && low.Count == 0, measured + "줄 · 글자색 대비 가장 낮음 " + worst.ToString("0.00") + " · 화면 점으로 잰 최저 " + faint.ToString("0.00") + "(가는 글자는 낮게 나옴)" + (low.Count > 0 ? " · 미달 " + String.Join(", ", low.ToArray()) : "") + " · 캡처 " + (blankShot ? "비었음(대비를 잴 수 없음)" : "정상") + "·" + shotTries + "번째 시도");
                    }
                    form.TestSkinScript("1:0"); Pump(900);
                    form.Close();
                }
                NewData();
            }
        }

        // 네모 안에서 가장 많은 색 = 바탕, 바탕과 대비가 가장 큰 점(3점 이상 나온 색) = 글자
        private static double InkContrast(Bitmap b, Rectangle r, out Color back)
        {
            back = Color.Black;
            var seen = new Dictionary<int, int>();
            for (int y = Math.Max(0, r.Top); y < Math.Min(b.Height, r.Bottom); y++)
                for (int x = Math.Max(0, r.Left); x < Math.Min(b.Width, r.Right); x++)
                {
                    int p = b.GetPixel(x, y).ToArgb(); int c; seen.TryGetValue(p, out c); seen[p] = c + 1;
                }
            if (seen.Count < 2) return 1;
            Color ground = Color.FromArgb(seen.OrderByDescending(x => x.Value).First().Key); back = ground;
            var inks = seen.Where(x => x.Value >= 3).Select(x => ExplorerTheme.Contrast(Color.FromArgb(x.Key), ground)).ToList();
            return inks.Count == 0 ? 1 : inks.Max();
        }

        // ── 2. 방금 연 파일 ──
        private static void Recent(MainForm form, string docs)
        {
            Note("\r\n## 방금 연 파일 다시 열기");
            RecentOpened.Clear();
            var made = Enumerable.Range(1, 12).Select(i => MakeFile(docs, "서류" + i.ToString("00") + ".xlsx")).ToList();
            for (int i = 0; i < made.Count; i++) RecentOpened.Add(made[i], DateTime.UtcNow.AddMinutes(i - 20));
            var list = RecentOpened.List();
            Check("개수 제한 10개 · 최근이 위", list.Count == 10 && list[0].Path == made[11] && list[9].Path == made[2], list.Count + "개");
            RecentOpened.Add(made[5]);
            list = RecentOpened.List();
            Check("다시 연 파일은 맨 위로(두 줄 안 됨)", list.Count == 10 && list[0].Path == made[5] && list.Count(f => f.Path == made[5]) == 1);
            Check("기록 파일은 exe 옆 data 폴더", File.Exists(Path.Combine(Store.Dir, "recent-files.txt")));

            RecentOpened.Clear(); launched.Clear(); launchResult = 0;
            string real = MakeFile(docs, "연것.txt");
            FileLauncher.Open(form, real);
            Check("칸칸에서 열면 기록됨", Until(() => RecentOpened.List().Any(f => f.Path == real), 3000) && launched.Contains(real));
            RecentOpened.Clear(); launchResult = 1223;
            FileLauncher.Open(form, real); Pump(700);
            Check("사람이 취소한 열기는 안 적음", RecentOpened.List().Count == 0);
            launchResult = 0;
            FileLauncher.Open(form, docs); Pump(700);
            Check("폴더는 안 적음", RecentOpened.List().Count == 0);
            // 파일 목록에서 더블클릭(Enter)과 같은 길
            form.TestPane(0).NewTab(docs, true); Pump(1500);
            FileRows rows = Tree(form.TestPane(0).Current).OfType<FileRows>().First();
            ListView view = Tree(rows).OfType<ListView>().First();
            foreach (ListViewItem i in view.Items) i.Selected = (string)i.Tag == made[0];
            Pump(200); launched.Clear();
            typeof(FileRows).GetMethod("OpenSelected", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(rows, new object[] { false });
            Check("파일 목록에서 연 것도 기록", Until(() => RecentOpened.List().Any(f => f.Path == made[0]), 3000), String.Join(",", launched.Select(Path.GetFileName).ToArray()));

            var menu = new ContextMenuStrip();
            form.FillReopenMenu(menu.Items);
            Check("메뉴: 목록 + '이 기록 지우기'", menu.Items.OfType<ToolStripMenuItem>().First().Text.Contains("서류01.xlsx") && menu.Items.OfType<ToolStripMenuItem>().Last().Text == "이 기록 지우기");
            launched.Clear(); messages.Clear();
            menu.Items.OfType<ToolStripMenuItem>().First().PerformClick();
            Check("메뉴에서 고르면 다시 열림", Until(() => launched.Contains(made[0]), 3000) && messages.Count == 0);

            File.Delete(made[0]); launched.Clear(); messages.Clear();
            Motion.TestReduced = true; form.OpenToday(); Pump(1200);
            TodayPanel.Item gone = Of(form, TodayPanel.Kind.File).FirstOrDefault(i => i.Text == "서류01.xlsx");
            Check("없어진 파일은 '없어졌어요' 표시", gone != null && gone.Missing && gone.Sub.StartsWith("없어졌어요"), gone == null ? "줄 없음" : gone.Sub);
            if (gone != null) form.TestToday.ClickAt(Middle(form.TestToday.ScreenButton(gone)));
            Pump(800);
            Check("없는 파일 '다시 열기' → 쉬운 안내 + 목록에서 뺌 · 실행 안 함", messages.Count == 1 && messages[0].Contains("지금은 없어요") && launched.Count == 0 && !RecentOpened.List().Any(f => f.Path == made[0]));

            RecentOpened.Add(real); Pump(700);
            TodayPanel.Item row = Of(form, TodayPanel.Kind.File).First(i => i.Text == "연것.txt");
            launched.Clear();
            form.TestToday.ClickAt(Middle(form.TestToday.ScreenButton(row)));
            Check("패널 '다시 열기' 버튼", Until(() => launched.Contains(real), 3000));
            Pump(500);
            row = Of(form, TodayPanel.Kind.File).First(i => i.Text == "연것.txt");
            form.TestPane(0).NewTab(Path.GetDirectoryName(docs), true); Pump(1000);
            form.TestToday.ClickAt(new Point(form.TestToday.ScreenBox(row).Left + 12, Middle(form.TestToday.ScreenBox(row)).Y)); Pump(1500);
            Check("패널 줄을 누르면 파일 위치로 + 선택", form.TestPane(0).Current.ParsingName.TrimEnd('\\') == docs && form.TestPane(0).Current.SelectedPaths().SequenceEqual(new[] { real }),
                form.TestPane(0).Current.ParsingName + " / " + String.Join(",", form.TestPane(0).Current.SelectedPaths().Select(Path.GetFileName).ToArray()));

            RecentOpened.SetEnabled(false); Pump(500);
            Check("끄기: 기록 파일까지 지움", RecentOpened.List().Count == 0 && Directory.GetFiles(Store.Dir, "recent-files*").Length == 0);
            RecentOpened.Add(real);
            Check("끄기: 새로 열어도 안 적음", Directory.GetFiles(Store.Dir, "recent-files*").Length == 0);
            form.FillReopenMenu(menu.Items);
            Check("끄기: 메뉴·패널에 꺼 둠 안내", !menu.Items[0].Enabled && menu.Items[0].Text.Contains("꺼 두었어요") && Of(form, TodayPanel.Kind.Note).Any(i => i.Text.StartsWith("기록을 꺼")));
            Check("끄기가 설정에 저장됨", form.TestSessionLines().Contains("recentOpen=0"));
            RecentOpened.SetEnabled(true); RecentOpened.Add(real); RecentOpened.Clear(); Pump(300);
            Check("지우기", RecentOpened.List().Count == 0 && Directory.GetFiles(Store.Dir, "recent-files*").Length == 0);
            menu.Dispose();
            form.CloseToday(); Motion.TestReduced = false; Pump(300);
        }

        // ── 다시 열기 안전(12/3 검토1 🔴1) · 기록 끄기 경합(🟡) ──
        private static void Guards(MainForm form, string docs)
        {
            Note("\r\n## 다시 열기 안전 · 기록 끄기 경합");
            string store = Path.Combine(Store.Dir, "recent-files.txt");
            RecentOpened.Clear(); launched.Clear(); messages.Clear(); launchResult = 0;
            string legit = MakeFile(docs, "정상문서.xlsx");
            string[] risky = { MakeFile(docs, "위험.exe"), MakeFile(docs, "바로가기.lnk"), MakeFile(docs, "스크립트.bat"), MakeFile(docs, "스크립트.ps1"), MakeFile(docs, "웹.url"), MakeFile(docs, "설치.msi") };
            long now = DateTime.UtcNow.Ticks;
            var lines = new List<string>();
            foreach (string r in risky) lines.Add("2\t" + now + "\t0\t" + now + "\t\t" + r);   // 손으로 만든 '확인된 척' 줄
            lines.Add((now - 1000) + "\t" + legit);                                             // 옛 줄(경로만)
            lines.Add("2\t" + now + "\t0\t" + now + "\t\t\\\\?\\" + legit);                     // 장치 경로
            lines.Add("2\t" + now + "\t0\t" + now + "\t\t\\\\.\\pipe\\kankan");
            lines.Add("2\t" + now + "\t0\t" + now + "\t\t" + legit + ":숨은흐름");               // ADS
            lines.Add("2\t" + now + "\t0\t" + now + "\t\t" + docs + "\\..\\" + Path.GetFileName(docs) + "\\정상문서.xlsx");
            lines.Add("2\t" + now + "\t0\t" + now + "\t\t상대경로.xlsx");
            File.WriteAllLines(store, lines.ToArray(), new UTF8Encoding(false));
            var list = RecentOpened.List();
            Check("위조 기록: 장치·숨은흐름·..·상대 경로는 아예 버림", list.Count == risky.Length + 1, list.Count + "개: " + String.Join(" | ", list.Select(f => f.Path).ToArray()));
            Check("위조 기록: 실행·바로가기·스크립트·설치·웹 = 위치만", list.Where(f => risky.Contains(f.Path)).All(f => !f.CanReopen) && list.Count(f => risky.Contains(f.Path)) == risky.Length);
            OpenedFile old = list.FirstOrDefault(f => f.Path == legit);
            Check("옛 기록(경로만) = 위치만", old != null && old.Stamp == null && !old.CanReopen);
            foreach (OpenedFile f in list) { form.ReopenFile(f); Pump(150); }
            Pump(1200);
            Check("위조·옛 기록 '다시 열기' → 하나도 실행 안 함", launched.Count == 0, String.Join(",", launched.Select(Path.GetFileName).ToArray()));
            Check("그 대신 있는 곳을 보여 줌", form.TestPane(0).Current.ParsingName.TrimEnd('\\') == docs, form.TestPane(0).Current.ParsingName + " · " + form.TestStatus);
            var menu = new ContextMenuStrip();
            form.FillReopenMenu(menu.Items);
            Check("메뉴에 '(위치만)' 표시", menu.Items.OfType<ToolStripMenuItem>().Count(i => i.Text.EndsWith("(위치만)")) == risky.Length + 1);

            // 기록한 뒤 바뀐 파일
            RecentOpened.Clear(); launched.Clear(); messages.Clear();
            string doc = MakeFile(docs, "바뀔문서.docx");
            RecentOpened.Add(doc);
            OpenedFile rec = RecentOpened.List().First();
            Check("새 기록에는 크기·고친 시각·파일 번호", rec.CanReopen && rec.Stamp != null && rec.Stamp.HasId, rec.Stamp == null ? "없음" : rec.Stamp.Id);
            form.ReopenFile(rec);
            Check("그대로면 다시 열림", Until(() => launched.Contains(doc), 3000));
            launched.Clear();
            File.AppendAllText(doc, "고침");
            form.ReopenFile(rec); Pump(1200);
            Check("바뀐 파일 → 열지 않고 안내 + 위치", launched.Count == 0 && messages.Count == 1 && messages[0].Contains("바뀌었어요"), messages.Count > 0 ? messages[0].Split('\n')[0] : form.TestStatus);
            launched.Clear(); messages.Clear();
            string twin = doc + ".new"; File.WriteAllText(twin, File.ReadAllText(doc)); File.SetLastWriteTimeUtc(twin, File.GetLastWriteTimeUtc(doc));
            RecentOpened.Add(doc); rec = RecentOpened.List().First();
            File.Delete(doc); File.Move(twin, doc); File.SetLastWriteTimeUtc(doc, new DateTime(rec.Stamp.Written, DateTimeKind.Utc));
            form.ReopenFile(rec); Pump(1200);
            Check("크기·시각이 같아도 다른 파일(바꿔치기) → 열지 않음", launched.Count == 0 && messages.Count == 1 && messages[0].Contains("바뀌었어요"), messages.Count > 0 ? messages[0].Split('\n')[0] : form.TestStatus);

            // 답이 없는 드라이브(시간 초과)
            launched.Clear(); messages.Clear();
            RecentOpened.Add(doc); rec = RecentOpened.List().First();
            Func<string, RecentOpened.HeldFile> realHolder = RecentOpened.Holder;
            int keep = MainForm.ReopenCheckMs;
            RecentOpened.Holder = p => { Thread.Sleep(1500); return realHolder(p); };
            MainForm.ReopenCheckMs = 300;
            var clock = Stopwatch.StartNew();
            form.ReopenFile(rec);
            Check("확인 중에도 화면은 바로 '확인 중'", form.TestStatus.Contains("확인 중"), form.TestStatus);
            bool told = Until(() => messages.Count > 0, 3000);
            Check("시간 초과 → 열지 않고 안내(0.3초 한도)", told && launched.Count == 0 && messages[0].Contains("확인하지 못했어요") && clock.ElapsedMilliseconds < 2500, clock.ElapsedMilliseconds + "ms · " + (messages.Count > 0 ? messages[0].Split('\n')[0] : ""));
            Pump(2200);
            Check("시간 초과 뒤 늦게 끝난 확인은 열지 않음", launched.Count == 0, launched.Count + "번");
            RecentOpened.Holder = realHolder; MainForm.ReopenCheckMs = keep;

            // 지우기·끄기 경합: 지우는 중에 시작한 늦은 기록은 파일을 다시 만들지 않음
            RecentOpened.Clear();
            RecentOpened.Add(doc);
            int ticket = RecentOpened.Generation;
            Thread late = null;
            RecentOpened.TestInsideLock = () =>
            {
                late = new Thread(() => RecentOpened.Record(doc, ticket)) { IsBackground = true };
                late.Start(); Thread.Sleep(300);
            };
            bool cleared = RecentOpened.Clear();
            RecentOpened.TestInsideLock = null;
            if (late != null) late.Join(3000);
            Check("지우는 동안 끝난 늦은 기록 → 파일 안 생김", cleared && late != null && !File.Exists(store) && RecentOpened.List().Count == 0);
            RecentOpened.Record(doc, ticket);
            Check("지우기 전에 시작한 열기의 기록 → 안 적음", !File.Exists(store));
            RecentOpened.Add(doc);
            ticket = RecentOpened.Generation; late = null;
            RecentOpened.TestInsideLock = () =>
            {
                late = new Thread(() => RecentOpened.Record(doc, ticket)) { IsBackground = true };
                late.Start(); Thread.Sleep(300);
            };
            RecentOpened.SetEnabled(false);
            RecentOpened.TestInsideLock = null;
            if (late != null) late.Join(3000);
            Check("끄는 동안 끝난 늦은 기록 → 파일 안 생김", late != null && !File.Exists(store));
            RecentOpened.SetEnabled(true);

            // 못 지웠으면 메뉴·결과로 알려 줌
            RecentOpened.Add(doc);
            bool result;
            using (new FileStream(store, FileMode.Open, FileAccess.Read, FileShare.Read)) result = RecentOpened.Clear();
            form.FillReopenMenu(menu.Items);
            Check("못 지우면 false + 메뉴에 ⚠", !result && RecentOpened.LastEraseFailed && menu.Items.OfType<ToolStripMenuItem>().Any(i => i.Text.Contains("다 지우지 못했어요")));
            Check("다시 지우면 성공 · 경고 사라짐", RecentOpened.Clear() && !RecentOpened.LastEraseFailed && !File.Exists(store));
            menu.Dispose();
            foreach (string r in risky) File.Delete(r);
            launched.Clear(); messages.Clear();
        }

        // ── 받은 파일 조회 겹침 막기(🟡) ──
        private static void Coalesce(MainForm form, string empty)
        {
            Note("\r\n## 받은 파일 조회 겹침 막기");
            Func<string, List<Arrival>> realScan = RecentArrivals.ScanOne;
            int keepMs = MainForm.ArrivalFolderMs, running = 0, most = 0, calls = 0;
            RecentArrivals.ScanOne = folder =>
            {
                Interlocked.Increment(ref calls);
                int n = Interlocked.Increment(ref running);
                lock (messages) most = Math.Max(most, n);
                Thread.Sleep(1500);
                Interlocked.Decrement(ref running);
                return realScan(folder);
            };
            MainForm.ArrivalFolderMs = 300;
            Motion.TestReduced = true; form.OpenToday(); Pump(200);
            int before = form.TodayArrivalScans;
            long slowest = 0;
            for (int i = 0; i < 8; i++) { var sw = Stopwatch.StartNew(); form.RefreshToday(); slowest = Math.Max(slowest, sw.ElapsedMilliseconds); Pump(30); }
            int burst = Thread.VolatileRead(ref calls);
            Pump(4000);
            int started = form.TodayArrivalScans - before;
            Check("새로 고침 8번 → 조회는 겹치지 않음(동시에 폴더당 1개)", most <= 1, "동시 " + most);
            Check("연달아 8번 → 느린 폴더를 실제로 읽은 건 2번 이하", burst >= 1 && burst <= 2, "읽기 " + burst + "번 · 조회 시작 " + started + "번(읽는 중인 폴더는 같이 기다림)");
            Check("느린 폴더가 있어도 새로 고침은 바로 돌아옴(200ms 안)", slowest < 200, slowest + "ms");
            RecentArrivals.ScanOne = realScan; MainForm.ArrivalFolderMs = keepMs;
            form.CloseToday(); Motion.TestReduced = false; Pump(300);
        }

        // ── 3. 열고 닫기·미끄러짐 ──
        private static void Slide(MainForm form, string shots)
        {
            Note("\r\n## 열기·닫기·효과");
            var content = (Control)typeof(MainForm).GetField("content", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
            int wide = content.Width;
            int before = form.TodayTicks;
            var t = Stopwatch.StartNew();
            form.OpenToday();
            Check("효과 켜짐: 열면 움직이기 시작 · 칸은 아직 그대로", form.TodayAnimating && content.Width == wide);
            Until(() => !form.TodayAnimating, 3000);
            long took = t.ElapsedMilliseconds;
            Check("0.25초 미끄러짐 + 막대 0.4초 뒤 멈춤", !form.TodayAnimating && took >= 600 && took < 1500, took + "ms · 타이머 " + (form.TodayTicks - before) + "번");
            Check("다 나오면 오른쪽에 붙고 칸이 줄어듦", form.TestToday.Visible && form.TestToday.Dock == DockStyle.Right && content.Width <= wide - form.TestToday.Width + 2 && form.TestToday.Fill == 1,
                "패널 " + form.TestToday.Width + "px · 칸 " + wide + "→" + content.Width);
            form.CloseToday();
            Check("닫으면 바로 빠져나가기 시작 · 그동안 칸은 안 다시 짬", form.TodayAnimating && content.Width < wide);
            Until(() => !form.TodayAnimating, 2000);
            Check("닫힘", !form.TodayOpen && !form.TestToday.Visible && content.Width == wide && form.TodayWatcherCount == 0);
            form.OpenToday(); Pump(80); form.CloseToday(); Pump(60); form.OpenToday(); Until(() => !form.TodayAnimating, 3000);
            Check("빨리 열었다 닫았다 열어도 열린 채로 끝남", form.TodayOpen && form.TestToday.Visible && form.TestToday.Dock == DockStyle.Right);
            int narrow = content.Width, controls = form.Controls.Count;
            form.CloseToday(); Pump(60); form.OpenToday(); Pump(60);
            Check("닫다가 다시 열면 칸은 한 번도 안 흔들림", content.Width == narrow);
            Until(() => !form.TodayAnimating, 3000);
            Check("다시 열린 뒤 자리 판이 남지 않음", content.Width == narrow && form.Controls.Count == controls && form.TestToday.Dock == DockStyle.Right);
            form.CloseToday(); Pump(60); Motion.TestReduced = true; form.OpenToday(); form.CloseToday();
            Check("닫는 중에 효과를 꺼도 칸이 원래 너비로", content.Width == wide && !form.TestToday.Visible);
            Motion.TestReduced = false; Pump(600);

            foreach (string n in new[] { "2026 상반기 견적서.xlsx", "분수 배관 도면.pdf", "회의 메모.hwp" })
                RecentOpened.Add(MakeFile(Path.Combine(Path.GetDirectoryName(shots), "공사 서류"), n));
            // 열리는 모습 프레임(시간을 직접 지정)
            form.OpenToday();
            form.TodayFrame(45); Shot(form, Path.Combine(shots, "open_1_45ms.png"));
            int x1 = form.TestToday.Left;
            form.TodayFrame(130); Shot(form, Path.Combine(shots, "open_2_130ms.png"));
            int x2 = form.TestToday.Left;
            form.TodayFrame(420); double fill = form.TestToday.Fill; Shot(form, Path.Combine(shots, "open_3_420ms.png"));
            form.TodayFrame(900); Shot(form, Path.Combine(shots, "open_4_done.png"));
            Check("프레임: 왼쪽으로 밀려 나오고 막대가 차오름", x2 < x1 && fill > 0 && fill < 1 && form.TestToday.Fill == 1, "x " + x1 + "→" + x2 + " · 420ms 막대 " + (int)(fill * 100) + "%");
            form.CloseToday(); Pump(600);
            // 기록 파일이 있는 드라이브가 느려도 여는 순간은 안 멈춤(12/3 버벅임)
            RecentOpened.TestReadDelay = 1500;
            var wait = Stopwatch.StartNew(); form.OpenToday(); long pressed = wait.ElapsedMilliseconds;
            Check("기록 읽기가 1.5초 걸려도 여는 순간은 안 멈춤", pressed < 700, pressed + "ms");
            Check("읽기가 끝나면 방금 연 파일이 채워짐", Until(() => form.TestToday.Opened.Any(f => f.Path.EndsWith("회의 메모.hwp")) && form.TestToday.OpenedRead, 6000));
            RecentOpened.TestReadDelay = 0; Pump(1800); form.CloseToday(); Pump(600);
            // 느린 읽기가 잠금을 잡고 있어도 화면 담당이 묻는 두 값은 바로 돌아옴(검토 12/3)
            RecentOpened.TestReadDelay = 3000;
            var reader = new System.Threading.Thread(() => RecentOpened.List()) { IsBackground = true };
            reader.Start(); System.Threading.Thread.Sleep(200);
            var ask = Stopwatch.StartNew(); bool on = RecentOpened.Enabled; int turn = RecentOpened.Generation; long asked = ask.ElapsedMilliseconds;
            bool still = reader.IsAlive;
            reader.Join(); RecentOpened.TestReadDelay = 0;
            Check("기록을 읽는 동안에도 켜짐·순번 확인은 바로(200ms 안)", still && on && turn >= 0 && asked < 200, asked + "ms");
        }

        // ── 4. 최근 30분에 받은 파일 ──
        private static void Arrived(MainForm form, string view, string empty)
        {
            Note("\r\n## 최근 30분에 받은 파일");
            RecentArrivals.TestFolders = new[] { view };
            string old = Download(view, "어제받은것.pdf", 31);
            string nearly = Download(view, "29분전.zip", 29);
            string source = Download(Path.Combine(view, "원본"), "원본.zip", 11);
            string copied = Path.Combine(view, "복사한것.zip"); File.Copy(source, copied);
            MakeFile(view, "내가만든.txt");
            string hidden = Download(view, "숨김.zip", 0); File.SetAttributes(hidden, FileAttributes.Hidden);
            string got = Download(view, "방금받은도면.dwg", 0);
            string ending = Download(view, "곧풀림.xlsx", 30 - 14 / 60.0);
            var names = RecentArrivals.Scan(new[] { view }).Select(a => Path.GetFileName(a.Path)).ToArray();
            Check("목록: 받은 것만 · 새것이 위(31분·복사·직접 만듦·숨김 제외)", names.SequenceEqual(new[] { "방금받은도면.dwg", "곧풀림.xlsx", "29분전.zip" })
                || names.OrderBy(n => n).SequenceEqual(new[] { "29분전.zip", "곧풀림.xlsx", "방금받은도면.dwg" }) && names[0] == "방금받은도면.dwg", String.Join(", ", names));
            RecentDownload.SetEnabled(false);
            Check("'받은 파일 색칠'을 꺼도 목록은 나옴", RecentArrivals.Scan(new[] { view }).Count == 3);
            RecentDownload.SetEnabled(true);
            Motion.TestReduced = true;
            form.OpenToday();
            Check("패널에 받은 파일 3줄", Until(() => Of(form, TodayPanel.Kind.Arrived).Count == 3, 4000), Of(form, TodayPanel.Kind.Arrived).Count + "줄");
            int animation; int live = form.TodayLiveTimers(out animation);
            Check("목록이 있을 때: 움직임 타이머 0 · 30분 지남 알람 1개(그때 한 번)", animation == 0 && live == 1, "켜진 것 " + live);
            Check("곧 풀릴 줄은 30분이 되면 저절로 빠짐", Until(() => !Of(form, TodayPanel.Kind.Arrived).Any(i => i.Text == "곧풀림.xlsx"), 20000));
            Download(view, "보는중도착.hwp", 0);
            Check("열어 둔 동안 새로 받으면 나타남", Until(() => Of(form, TodayPanel.Kind.Arrived).Any(i => i.Text == "보는중도착.hwp"), 5000));
            form.TestPane(0).NewTab(empty, true); Pump(1000);
            TodayPanel.Item row = Of(form, TodayPanel.Kind.Arrived).First(i => i.Text == "방금받은도면.dwg");
            form.TestToday.ClickAt(Middle(form.TestToday.ScreenBox(row))); Pump(1800);
            Check("누르면 그 파일 위치로 + 선택", form.TestPane(0).Current.ParsingName.TrimEnd('\\') == view && form.TestPane(0).Current.SelectedPaths().SequenceEqual(new[] { got }),
                String.Join(",", form.TestPane(0).Current.SelectedPaths().Select(Path.GetFileName).ToArray()));
            File.Delete(got); Pump(1800);
            Check("지운 파일은 목록에서 빠짐", !Of(form, TodayPanel.Kind.Arrived).Any(i => i.Text == "방금받은도면.dwg"));
            form.CloseToday(); Motion.TestReduced = false;
            RecentArrivals.TestFolders = new[] { empty };
            var defaults = RecentArrivals.TestFolders; RecentArrivals.TestFolders = null;
            var real = RecentArrivals.Folders(new[] { @"\\server\share", "::{GUID}" });
            Check("살피는 폴더: Windows 표준 폴더만(네트워크·가상 폴더 제외)", real.Count == 3 && real.All(f => f.Length > 2 && f[1] == ':'), real.Count + "곳");
            RecentArrivals.TestFolders = defaults;
        }

        // ── 5. 디스크 막대 ──
        private static void Disks(MainForm form, string shots)
        {
            Note("\r\n## 디스크 막대");
            DiskScan.Reset(); hungCalls = 0;
            int dummy = 0; FakeDisks(ref dummy);
            Motion.TestReduced = true;
            var t = Stopwatch.StartNew();
            form.OpenToday();
            long open = t.ElapsedMilliseconds;
            Check("답 없는 드라이브가 있어도 바로 열림", open < 400, open + "ms");
            Pump(800);
            var rows = Of(form, TodayPanel.Kind.Disk).ToDictionary(i => i.Text, i => i);
            Check("드라이브별 줄", rows.Keys.OrderBy(k => k).SequenceEqual(new[] { "C:", "D:", "N:", "X:" }), String.Join(" ", rows.Keys.ToArray()));
            Check("남은 공간 글", rows["C:"].Right == "213 GB 남음", rows["C:"].Right);
            Check("10% 아래면 '부족'", rows["D:"].Right.StartsWith("부족 · "), rows["D:"].Right);
            Check("네트워크 드라이브는 재지 않음 · 누르기 없음", rows["N:"].Right.StartsWith("네트워크") && rows["N:"].Click == null, rows["N:"].Right);
            Check("끊긴 드라이브는 '확인 중' · 누르기 없음", rows["X:"].Right.StartsWith("확인 중") && rows["X:"].Click == null, rows["X:"].Right);
            form.RefreshToday(); form.RefreshToday(); Pump(500);
            Check("답 없는 드라이브는 다시 묻지 않음(스레드 안 쌓임)", hungCalls == 1, hungCalls + "번");
            var gap = Stopwatch.StartNew(); long worst = 0, last = 0;
            while (gap.ElapsedMilliseconds < 2000) { Application.DoEvents(); Thread.Sleep(5); long now = gap.ElapsedMilliseconds; worst = Math.Max(worst, now - last); last = now; }
            Check("화면 멈춤 없음", worst < 200, "최대 간격 " + worst + "ms");
            rows = Of(form, TodayPanel.Kind.Disk).ToDictionary(i => i.Text, i => i);
            var dirty = new List<Rectangle>();
            InvalidateEventHandler seen = (s, a) => dirty.Add(a.InvalidRect);
            Rectangle box = form.TestToday.ScreenBox(rows["D:"]);
            var plain = new Bitmap(form.TestToday.Width, form.TestToday.Height); var lit = new Bitmap(form.TestToday.Width, form.TestToday.Height);
            form.TestToday.DrawToBitmap(plain, new Rectangle(Point.Empty, plain.Size));
            form.TestToday.Invalidated += seen;
            form.TestToday.HoverAt(Middle(box)); Pump(200);
            form.TestToday.Invalidated -= seen;
            form.TestToday.DrawToBitmap(lit, new Rectangle(Point.Empty, lit.Size));
            string tip = form.Tip.GetToolTip(form.TestToday);
            Check("마우스를 올리면 그 줄만 다시 그리고 설명이 뜸", dirty.Count == 1 && dirty[0].Height <= box.Height + 4 && plain.GetPixel(box.Left + 3, Middle(box).Y) != lit.GetPixel(box.Left + 3, Middle(box).Y)
                && tip.Contains("D: 전체 931 GB 중 31 GB 남음"), "다시 그릴 곳 " + String.Join(",", dirty.Select(d => d.Width + "x" + d.Height).ToArray()) + " · " + tip.Replace("\n", " / "));
            plain.Dispose(); lit.Dispose();
            Shot(form, Path.Combine(shots, "disk_hover.png"));
            form.TestToday.HoverAt(new Point(-1, -1));
            foreach (TodayPanel.Item item in form.TestToday.Items.Where(i => i.Kind == TodayPanel.Kind.Section))
                Check("칸 설명(언제) · " + item.Text, !String.IsNullOrEmpty(item.Tip) && item.Tip.EndsWith("써요"), item.Tip);
            form.CloseToday();
            // 진짜 드라이브 읽기: 시스템 드라이브와 없는 드라이브 글자
            var query = (Func<string, DiskRow>)Delegate.CreateDelegate(typeof(Func<string, DiskRow>), typeof(DiskScan).GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static));
            DiskRow c = query(Path.GetPathRoot(Environment.SystemDirectory));
            Check("실제 시스템 드라이브 읽기", c.State == 1 && c.Total > 0 && c.Free <= c.Total, c.Letter + " " + c.Right);
            string unused = "ZYXWVUTSRQ".Select(l => l + ":\\").First(r => !Directory.Exists(r));
            DiskRow none = query(unused);
            Check("없는 드라이브 글자는 줄을 안 보임", none.State == 4, unused + " 상태 " + none.State);
            Motion.TestReduced = false;
        }

        // ── 6. 효과 끄기 · 애니메이션 줄이기 ──
        private static void Effects(MainForm form)
        {
            Note("\r\n## 효과 끄기 · Windows 애니메이션 줄이기");
            foreach (int mode in new[] { 0, 1 })
            {
                string name = mode == 0 ? "설정 '효과 끄기'" : "Windows 애니메이션 줄이기";
                form.TodayEffectsOff = mode == 0; Motion.TestReduced = mode == 1;
                int ticks = form.TodayTicks;
                form.OpenToday();
                Check(name + ": 열 때 즉시", !form.TodayAnimating && form.TestToday.Visible && form.TestToday.Dock == DockStyle.Right && form.TestToday.Fill == 1 && form.TodayTicks == ticks);
                Pump(300); form.CloseToday();
                Check(name + ": 닫을 때 즉시", !form.TodayAnimating && !form.TestToday.Visible);
            }
            Check("효과 끄기가 설정에 저장됨", form.TestSessionLines().Contains("todayFxOff=0"));
            form.TodayEffectsOff = false; Motion.TestReduced = null;
            bool windows = Motion.Reduced;
            Note("이 PC의 Windows 애니메이션 줄이기: " + (windows ? "켜짐" : "꺼짐"));
            Motion.TestReduced = false;
        }

        private static double Idle_(int seconds)
        {
            Process me = Process.GetCurrentProcess();
            me.Refresh(); TimeSpan start = me.TotalProcessorTime;
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < seconds * 1000) { Application.DoEvents(); Thread.Sleep(50); }
            me.Refresh();
            return (me.TotalProcessorTime - start).TotalMilliseconds;
        }

        // ── 7. 평소 CPU ──
        private static void Idle(MainForm form, string empty)
        {
            Note("\r\n## 평소 CPU (패널을 열어 둔 채 30초)");
            RecentArrivals.TestFolders = new[] { empty };
            Pump(3000);
            double closed = Idle_(30);
            form.OpenToday(); Until(() => !form.TodayAnimating, 3000); Pump(2500);
            int ticks = form.TodayTicks, paints = 0, animation;
            InvalidateEventHandler seen = (s, a) => paints++;
            form.TestToday.Invalidated += seen;
            double open = Idle_(30);
            form.TestToday.Invalidated -= seen;
            int live = form.TodayLiveTimers(out animation);
            Check("30초 동안 패널 타이머 깨어남 0번 · 켜진 타이머 0개", form.TodayTicks == ticks && live == 0, "깨어남 " + (form.TodayTicks - ticks) + " · 켜짐 " + live);
            Check("30초 동안 다시 그리기 요청 0번", paints == 0, paints + "번");
            Check("CPU: 닫아 둔 때와 차이 없음(30초에 +150ms 미만)", open - closed < 150, "패널 닫음 " + closed.ToString("0") + "ms / 열림 " + open.ToString("0") + "ms (둘 다 30초, 한 코어 기준)");
            form.CloseToday(); Pump(600);
        }

        // ── 8. 스킨 3종 그림 ──
        private static void Skins(MainForm form, string view, string docs, string drawings, string shots)
        {
            RecentOpened.Clear();
            int i = 0;
            foreach (string n in new[] { "회의 메모.hwp", "분수 배관 도면.pdf", "2026 상반기 견적서.xlsx" }) RecentOpened.Add(MakeFile(docs, n), DateTime.UtcNow.AddMinutes(-40 + 12 * i++));
            Fresh(view);
            Download(view, "자재 단가표.xlsx", 12); Download(view, "시방서 개정본.pdf", 3);
            RecentArrivals.TestFolders = new[] { view };
            DiskScan.Reset();
            DiskScan.Roots = () => new[] { "C:\\", "D:\\", "N:\\" };
            LastMove.Set(drawings, new[] { MakeFile(drawings, "배치도.dwg"), MakeFile(drawings, "계통도.dwg") });
            if (form.TestBar != null) form.TestBar.Visible = false;
            form.TestPane(0).NewTab(view, true); Pump(1000);
            Motion.TestReduced = true;
            form.OpenToday(); Pump(1500);
            foreach (var shot in new[] { new[] { "0", "light" }, new[] { "3", "dark" }, new[] { "4", "forest" } })
            {
                form.TestSkinScript("1:" + shot[0]); Pump(1500);
                var favRows = new List<TreeNode>();
                Action<TreeNodeCollection> walk = null;
                walk = nodes => { foreach (TreeNode node in nodes) { if (node.Name == "fav") favRows.Add(node); walk(node.Nodes); } };
                foreach (TreeView tv in Tree(form).OfType<TreeView>()) walk(tv.Nodes);
                double worst = favRows.Count == 0 ? 0 : favRows.Min(r => ExplorerTheme.Contrast(r.ForeColor, ExplorerTheme.SidebarBackground));
                Check("즐겨찾기 줄 글자 4.5:1 이상(" + shot[1] + " 스킨으로 바꾼 뒤)", favRows.Count > 0 && worst >= 4.5, favRows.Count + "줄 · 가장 낮은 대비 " + worst.ToString("0.00"));
                form.TestToday.HoverAt(Middle(form.TestToday.ScreenBox(Of(form, TodayPanel.Kind.File)[1]))); Pump(300);
                Shot(form, Path.Combine(shots, "today_" + shot[1] + ".png"));
                form.TestToday.HoverAt(new Point(-1, -1));
            }
            form.TestSkinScript("1:0"); Pump(1200);
            // 높이 760 창: 디스크 마지막 줄은 스크롤하면 다 보임(디자인 ③)
            form.TestToday.ScrollBy(10000); Pump(300);
            TodayPanel.Item lastDisk = Of(form, TodayPanel.Kind.Disk).LastOrDefault();
            Rectangle diskBox = lastDisk == null ? Rectangle.Empty : form.TestToday.ScreenBox(lastDisk);
            Check("창 높이 760: 스크롤하면 디스크 마지막 줄까지 다 보임", lastDisk != null && diskBox.Top >= 0 && diskBox.Bottom <= form.TestToday.Height,
                "창 " + form.Height + " · 패널 " + form.TestToday.Height + " · 내용 " + form.TestToday.ContentHeight + " · 마지막 줄 " + diskBox);
            Shot(form, Path.Combine(shots, "today_760_scrolled.png"));
            form.TestToday.ScrollBy(-10000); Pump(200);
            Check("'방금 옮긴 곳' 한 줄", Of(form, TodayPanel.Kind.Moved).Count == 1 && Of(form, TodayPanel.Kind.Moved)[0].Sub.StartsWith("2개"));
            Check("즐겨찾기는 칸칸 즐겨찾기 그대로", Of(form, TodayPanel.Kind.Chip).Select(c => c.Text).SequenceEqual(new[] { "공사 서류", "도면", "받은 파일" }));
            TodayPanel.Item chip = Of(form, TodayPanel.Kind.Chip)[1];
            form.TestToday.ClickAt(Middle(form.TestToday.ScreenBox(chip))); Pump(1200);
            Check("즐겨찾기를 누르면 그 폴더로", form.TestPane(0).Current.ParsingName.TrimEnd('\\') == drawings, form.TestPane(0).Current.ParsingName);
            Rectangle was = form.Bounds;
            form.Bounds = new Rectangle(-32000, -32000, 900, 460); Pump(800);
            Check("창이 작으면 패널 안에서 스크롤", form.TestToday.ContentHeight > form.TestToday.Height, "내용 " + form.TestToday.ContentHeight + " / 패널 " + form.TestToday.Height);
            form.TestToday.ScrollBy(10000); Pump(200);
            Check("스크롤해도 닫기 버튼은 위에 그대로", form.TestToday.ScrollOffset > 0 && form.TestToday.ScreenBox(Of(form, TodayPanel.Kind.Close)[0]).Top < 30);
            Shot(form, Path.Combine(shots, "today_small_scrolled.png"));
            form.TestToday.ClickAt(Middle(form.TestToday.ScreenBox(Of(form, TodayPanel.Kind.Close)[0]))); Pump(300);
            Check("✕ 로 닫기", !form.TodayOpen);
            form.Bounds = was; Pump(500);
            form.Bounds = new Rectangle(-32000, -32000, 900, 460); form.OpenToday(); Pump(500); form.TestToday.ScrollBy(10000); form.CloseToday(); Pump(200); form.OpenToday(); Pump(500);
            Check("스크롤해 두고 닫아도 다시 열면 맨 위부터", form.TestToday.ScrollOffset == 0);
            form.CloseToday(); form.Bounds = was; Pump(500);
            Motion.TestReduced = false;
        }

        // ── 9. → 옮긴 곳 열기 ──
        private static void Moved(MainForm form, string work, string shots)
        {
            Note("\r\n## → 옮긴 곳 열기");
            const uint Quiet = 0x4 | 0x10 | 0x400, RenameOnClash = 0x8;   // 창 없이 · 덮어쓰기 안 물음 · 오류 창 없음
            FileOps.TestMoveFlags = Quiet;
            string from = Path.Combine(work, "mv_from"), to = Path.Combine(work, "옮김대상표시"), to2 = Path.Combine(work, "mv_to2");
            Fresh(from); Fresh(to); Fresh(to2);
            string a = MakeFile(from, "가.txt"), b = MakeFile(from, "나.txt"), c = MakeFile(from, "다.txt"), d = MakeFile(from, "라.txt");
            MakeFile(to, "원래있던것.txt");
            LastMove.Value = null;
            form.TestPane(0).NewTab(from, true); Pump(1200);
            FileOps.Run(form, FileOps.Copy, new[] { d }, to2); Pump(500);
            Check("복사는 '옮긴 곳'이 아님", LastMove.Value == null);
            FileOps.Run(form, FileOps.Move, new[] { a, b }, to); Pump(800);
            MovedInfo m = LastMove.Value;
            string[] written = Directory.GetFiles(Store.Dir, "*", SearchOption.AllDirectories).Where(x => File.ReadAllText(x, Encoding.UTF8).Contains("옮김대상표시")).Select(Path.GetFileName).ToArray();
            Check("옮긴 곳은 파일로 남기지 않음(메모리에만 · 그 폴더를 열기 전)", written.Length == 0, String.Join(",", written));
            Check("옮기면 기억(대상 폴더·파일)", m != null && m.Folder == to && m.Files.Select(Path.GetFileName).OrderBy(x => x).SequenceEqual(new[] { "가.txt", "나.txt" }),
                m == null ? "없음" : String.Join(",", m.Files.Select(Path.GetFileName).ToArray()));
            Check("알림줄에 '→ 옮긴 곳 열기'", form.TestMovedButtonShown, form.TestBarText ?? "");
            Check("버튼 풍선(언제)", form.Tip.GetToolTip(form.TestMovedButton).Contains("잘 갔는지 볼 때"), form.Tip.GetToolTip(form.TestMovedButton).Replace("\n", " / "));
            Shot(form, Path.Combine(shots, "moved_bar.png"));
            int tabs = form.TestPane(0).Tabs.TabCount;
            form.TestMovedButton.PerformClick(); Pump(1800);
            string[] picked = form.TestPane(0).Current.SelectedPaths().Select(Path.GetFileName).OrderBy(x => x).ToArray();
            Check("누르면 새 탭으로 그 폴더", form.TestPane(0).Current.ParsingName.TrimEnd('\\') == to && form.TestPane(0).Tabs.TabCount == tabs + 1, form.TestPane(0).Current.ParsingName);
            Check("옮긴 파일만 골라 둠", picked.SequenceEqual(new[] { "가.txt", "나.txt" }), String.Join(",", picked));
            Shot(form, Path.Combine(shots, "moved_opened.png"));
            foreach (ListViewItem i in Tree(form.TestPane(0).Current).OfType<ListView>().First().Items) i.Selected = false;
            form.OpenMovedPlace(); Pump(1500);
            Check("이미 그 폴더면 새 탭 없이 다시 골라 둠", form.TestPane(0).Tabs.TabCount == tabs + 1 && form.TestPane(0).Current.SelectedPaths().Length == 2);

            Motion.TestReduced = true;
            FileOps.Run(form, FileOps.Move, new[] { c }, to2); Pump(800);
            form.OpenToday(); Pump(500);
            Check("여러 번 옮기면 마지막 대상", LastMove.Value.Folder == to2 && Of(form, TodayPanel.Kind.Moved)[0].Text == Places.ShortName(to2));
            TodayPanel.Item line = Of(form, TodayPanel.Kind.Moved)[0];
            form.TestToday.ClickAt(Middle(form.TestToday.ScreenButton(line))); Pump(1800);
            Check("오늘 판 '열기' → 폴더 + 선택", form.TestPane(0).Current.ParsingName.TrimEnd('\\') == to2 && form.TestPane(0).Current.SelectedPaths().Select(Path.GetFileName).SequenceEqual(new[] { "다.txt" }),
                form.TestPane(0).Current.ParsingName + " / 고른 것: " + String.Join(",", form.TestPane(0).Current.SelectedPaths().Select(Path.GetFileName).ToArray())
                + " / 줄 " + line.Text + " 버튼 " + form.TestToday.ScreenButton(line) + " 패널 " + form.TestToday.Size + " / 알림 " + String.Join("|", messages.ToArray()));

            string undone = FileOps.UndoLast(form); Pump(800);
            Check("되돌리면 잊고 버튼·줄도 사라짐", LastMove.Value == null && File.Exists(c) && !form.TestMovedButtonShown && Of(form, TodayPanel.Kind.Moved).Count == 0, undone);
            messages.Clear(); form.OpenMovedPlace();
            Check("옮긴 게 없으면 아무 창도 안 뜸", messages.Count == 0);
            form.CloseToday(); Motion.TestReduced = false;

            string e = MakeFile(from, "마.txt"), temp = Path.Combine(work, "mv_temp"); Fresh(temp);
            FileOps.Run(form, FileOps.Move, new[] { e }, temp); Pump(500);
            form.TestPane(0).NewTab(from, true); Pump(800);
            File.Delete(Path.Combine(temp, "마.txt"));
            form.OpenMovedPlace(); Pump(1200);
            Check("파일은 사라지고 폴더만 있으면 폴더를 열고 알림", form.TestPane(0).Current.ParsingName.TrimEnd('\\') == temp && messages.Count == 0);
            form.TestPane(0).NewTab(from, true); Pump(800);
            Directory.Delete(temp, true); Pump(800);
            tabs = form.TestPane(0).Tabs.TabCount; messages.Clear();
            form.OpenMovedPlace(); Pump(800);
            Check("대상 폴더가 사라졌으면 쉬운 안내 · 탭 그대로", messages.Count == 1 && messages[0].Contains("지금은 없어요") && form.TestPane(0).Tabs.TabCount == tabs, messages.Count > 0 ? messages[0].Split('\n')[0] : "");

            form.UndoBarOn = false;
            FileOps.Run(form, FileOps.Move, new[] { c }, to2); Pump(800);
            Check("되돌리기 알림줄을 꺼 둬도 옮긴 곳 버튼은 나옴", form.TestMovedButtonShown && form.TestBarText.Contains("옮겼어요"), form.TestBarText);
            var shownButtons = form.TestBar.Controls.OfType<Button>().Where(x => x.Visible).Select(x => x.Text).OrderBy(x => x).ToArray();
            Check("그때 '되돌리기' 버튼은 숨김", !shownButtons.Any(x => x.Contains("되돌리기")), String.Join(",", shownButtons));
            Check("8초 뒤 알림줄 사라짐", Until(() => !form.TestBar.Visible, 10000));
            form.UndoBarOn = true; form.MovedBarOn = false;
            FileOps.Run(form, FileOps.Move, new[] { Path.Combine(to2, "다.txt") }, from); Pump(800);
            Check("설정에서 끄면 버튼 안 뜸(기억은 함)", !form.TestMovedButtonShown && LastMove.Value.Folder == from);
            Check("끄기가 설정에 저장됨", form.TestSessionLines().Contains("movedBar=0"));
            form.MovedBarOn = true;

            // 옮기는 동안 다른 프로그램이 같은 폴더에 만든 파일은 '옮긴 것'에 넣지 않음(12/3 검토1)
            string from3 = Path.Combine(work, "mv_from3"), to3 = Path.Combine(work, "mv_to3"); Fresh(from3); Fresh(to3);
            string[] three = { MakeFile(from3, "하나.txt"), MakeFile(from3, "둘.txt") };
            string stranger = Path.Combine(to3, "끼어든것.txt");
            using (var spy = new FileSystemWatcher(to3) { NotifyFilter = NotifyFilters.FileName })
            {
                spy.Created += (s, ev) => { if (ev.Name != "끼어든것.txt") try { File.WriteAllText(stranger, "x"); } catch (IOException) { } };
                spy.EnableRaisingEvents = true;
                FileOps.Run(form, FileOps.Move, three, to3); Pump(800);
            }
            m = LastMove.Value;
            Check("끼어든 파일은 '옮긴 곳'에서 뺌", File.Exists(stranger) && m != null && m.Folder == to3 && m.Files.Select(Path.GetFileName).OrderBy(x => x).SequenceEqual(new[] { "둘.txt", "하나.txt" }),
                (File.Exists(stranger) ? "끼어듦 O" : "끼어듦 X(시험 불성립)") + " / " + (m == null ? "없음" : String.Join(",", m.Files.Select(Path.GetFileName).ToArray())));

            // 12/3 검토2: Windows 가 알려 준 성공·도착 경로만
            string from4 = Path.Combine(work, "mv_from4"), to4 = Path.Combine(work, "mv_to4"); Fresh(from4); Fresh(to4);
            string same = MakeFile(from4, "같은.txt"), there = Path.Combine(to4, "같은.txt");
            File.WriteAllText(same, "옮길 것"); File.WriteAllText(there, "원래 있던 것");
            LastMove.Value = null; FileOps.TestMoveFlags = Quiet | RenameOnClash;
            FileOps.Run(form, FileOps.Move, new[] { same }, to4); Pump(800);
            FileOps.TestMoveFlags = Quiet; m = LastMove.Value;
            Check("이름이 겹쳐 바뀌면 → 바뀐 새 이름을 기억(원래 있던 파일 아님)", m != null && m.Files.Length == 1 && m.Files[0] != there && File.ReadAllText(m.Files[0]) == "옮길 것" && File.ReadAllText(there) == "원래 있던 것",
                m == null ? "없음" : String.Join(",", m.Files.Select(Path.GetFileName).ToArray()));
            undone = FileOps.UndoLast(form); Pump(800);
            Check("그 되돌리기 → 옮긴 것만 제 이름으로", File.Exists(same) && File.ReadAllText(same) == "옮길 것" && File.ReadAllText(there) == "원래 있던 것" && Directory.GetFiles(to4).Length == 1, undone);

            string pack = Path.Combine(from4, "묶음"); Directory.CreateDirectory(pack); MakeFile(pack, "새것.txt");
            Directory.CreateDirectory(Path.Combine(to4, "묶음")); MakeFile(Path.Combine(to4, "묶음"), "원래.txt");
            LastMove.Value = null;
            FileOps.Run(form, FileOps.Move, new[] { pack }, to4); Pump(800);
            Check("원래 있던 폴더에 합쳐지면 → 그 폴더는 되돌리기·옮긴 곳에 안 넣음", LastMove.Value == null && File.Exists(Path.Combine(to4, "묶음", "새것.txt")) && File.Exists(Path.Combine(to4, "묶음", "원래.txt")),
                LastMove.Value == null ? "기록 없음" : String.Join(",", LastMove.Value.Files));

            string freed = MakeFile(from4, "풀린.txt"), stuck = MakeFile(from4, "잠긴.txt");
            LastMove.Value = null;
            using (new FileStream(stuck, FileMode.Open, FileAccess.Read, FileShare.None)) { FileOps.Run(form, FileOps.Move, new[] { freed, stuck }, to4); Pump(800); }
            m = LastMove.Value;
            Check("일부 실패 → 성공한 것만", File.Exists(stuck) && m != null && m.Files.Select(Path.GetFileName).SequenceEqual(new[] { "풀린.txt" }), m == null ? "없음" : String.Join(",", m.Files.Select(Path.GetFileName).ToArray()));

            MovedInfo first = LastMove.Set(to4, new[] { there }), later = LastMove.Set(to4, new[] { Path.Combine(to4, "풀린.txt") });
            LastMove.Forget(first);
            bool kept = LastMove.Value == later;
            LastMove.Forget(later);
            Check("옛 옮기기를 되돌려도 같은 폴더의 새 기록은 남음", kept && LastMove.Value == null);
            FileOps.TestMoveFlags = 0;
        }

        // ── 12/3 검토2: 파일 번호 · 붙잡기 · 지우기 오류 · 늦은 결과 · 감시 정리 · 글꼴 ──
        private static void Round2(MainForm form, string work)
        {
            Note("\r\n## 검토2: 파일 번호 · 붙잡기 · 지우기 · 늦은 결과 · 감시 정리 · 글꼴");
            string dir = Path.Combine(work, "검토2"); Fresh(dir);
            launched.Clear(); messages.Clear(); launchResult = 0; RecentOpened.Clear();

            string doc = MakeFile(dir, "번호.xlsx");
            FileStamp one = RecentOpened.ReadStamp(doc), two = RecentOpened.ReadStamp(doc);
            Check("같은 파일 두 번 읽기 → 번호 같고 0 아님", one != null && one.HasId && one.Same(two), one == null ? "없음" : one.Id);
            Check("크기·고친 시각이 Windows 값과 같음(구조 자리 확인)", one.Size == new FileInfo(doc).Length && one.Written == File.GetLastWriteTimeUtc(doc).Ticks, one.Size + " / " + new FileInfo(doc).Length);
            string said = Run("fsutil.exe", "file queryfileid \"" + doc + "\"");
            var hex = System.Text.RegularExpressions.Regex.Match(said, "0x([0-9a-fA-F]{16,32})");
            if (hex.Success) Check("파일 번호가 fsutil 값과 같음", hex.Groups[1].Value.ToUpperInvariant().EndsWith(one.Id.Substring(9)), hex.Value + " ↔ " + one.Id);
            else Note("- fsutil 파일 번호 대조: 확인 안 됨(" + said.Trim() + ")");
            string other = Path.Combine(dir, "새것.tmp"); File.Copy(doc, other); File.SetLastWriteTimeUtc(other, File.GetLastWriteTimeUtc(doc));
            File.Delete(doc); File.Move(other, doc);
            FileStamp swapped = RecentOpened.ReadStamp(doc);
            Check("교체한 파일(크기·시각 같음) → 불일치", swapped.HasId && swapped.Size == one.Size && swapped.Written == one.Written && swapped.Id != one.Id && !one.Same(swapped), one.Id + " → " + swapped.Id);

            RecentOpened.Add(doc);
            OpenedFile rec = RecentOpened.List().First();
            var blank = new OpenedFile { Path = rec.Path, When = rec.When, Stamp = new FileStamp { Size = rec.Stamp.Size, Written = rec.Stamp.Written } };
            var zero = new OpenedFile { Path = rec.Path, When = rec.When, Stamp = new FileStamp { Size = rec.Stamp.Size, Written = rec.Stamp.Written, Id = rec.Stamp.Id.Substring(0, 9) + "0000000000000000" } };
            form.ReopenFile(blank); Pump(700); form.ReopenFile(zero); Pump(700);
            Check("기록의 번호가 빈칸·0 → 절대 안 엶", !blank.CanReopen && !zero.CanReopen && launched.Count == 0);
            Func<string, RecentOpened.HeldFile> realHolder = RecentOpened.Holder;
            RecentOpened.Holder = p => { var h = realHolder(p); h.Stamp.Id = ""; return h; };
            messages.Clear(); form.ReopenFile(rec); Pump(1200);
            RecentOpened.Holder = realHolder;
            Check("지금 파일 번호를 못 읽으면 → 안 열고 안내", launched.Count == 0 && messages.Count == 1, messages.Count > 0 ? messages[0].Split('\n')[0] : form.TestStatus);

            Func<string, IntPtr, int> fake = FileLauncher.Runner;
            string got = null;
            FileLauncher.Runner = (p, hwnd) =>
            {
                var through = new List<string>();
                try { File.Delete(p); through.Add("지워짐"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                try { File.Move(p, p + ".x"); through.Add("이름 바뀜"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                try { File.WriteAllText(p, "바꿔치기"); through.Add("고쳐짐"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                try { using (new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { } } catch (IOException) { through.Add("읽기가 막힘"); }
                got = String.Join(",", through.ToArray());
                lock (launched) launched.Add(p);
                return 0;
            };
            messages.Clear(); form.ReopenFile(rec);
            Until(() => got != null, 3000); Pump(500);
            FileLauncher.Runner = fake;
            Check("Windows 에 넘기는 동안 지우기·이름 바꾸기·고치기 막힘(읽기는 됨)", got == "" && launched.Count == 1, got ?? "넘기지 않음 · " + String.Join("|", messages.ToArray()));
            bool released = true;
            try { File.Move(doc, doc + ".y"); File.Move(doc + ".y", doc); } catch (IOException) { released = false; }
            Check("넘긴 뒤에는 바로 놓음", released);

            launched.Clear(); messages.Clear(); RecentOpened.Add(doc); rec = RecentOpened.List().First();
            using (new FileStream(doc, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { form.ReopenFile(rec); Pump(1500); }
            Check("다른 프로그램이 쓰는 중(못 붙잡음) → 안 열고 위치만", launched.Count == 0 && messages.Count == 1, messages.Count > 0 ? messages[0].Split('\n')[0] : form.TestStatus);

            RecentOpened.Clear(); messages.Clear();
            string store = Path.Combine(Store.Dir, "recent-files.txt");
            Directory.CreateDirectory(store);
            bool erased = RecentOpened.Clear();
            var menu = new ContextMenuStrip(); form.FillReopenMenu(menu.Items);
            Check("지우기 실패 → false + 실제 이유가 메뉴에", !erased && RecentOpened.LastEraseError.Length > 0 && menu.Items.OfType<ToolStripMenuItem>().Any(i => i.Text.StartsWith("이유: ")), RecentOpened.LastEraseError);
            Directory.Delete(store);
            Check("원인이 없어지면 다시 지우기 성공", RecentOpened.Clear() && !RecentOpened.LastEraseFailed);
            menu.Dispose();

            // 시간 한도를 넘긴 폴더
            string slow = Path.Combine(dir, "느린받는곳"); Fresh(slow);
            string arrived = MakeFile(slow, "늦게온파일.pdf");
            Func<string, List<Arrival>> realScan = RecentArrivals.ScanOne;
            string[] keepFolders = RecentArrivals.TestFolders;
            int keepMs = MainForm.ArrivalFolderMs;
            RecentArrivals.TestFolders = new[] { slow };
            RecentArrivals.ScanOne = f => { Thread.Sleep(1500); return new List<Arrival> { new Arrival { Path = arrived, Created = DateTime.Now, Until = DateTime.UtcNow.AddMinutes(20) } }; };
            MainForm.ArrivalFolderMs = 300; Motion.TestReduced = true; form.OpenToday(); Pump(700);
            int scans = form.TodayArrivalScans;
            bool early = Of(form, TodayPanel.Kind.Arrived).Count == 0;
            bool came = Until(() => Of(form, TodayPanel.Kind.Arrived).Any(i => i.Text == "늦게온파일.pdf"), 4000);
            Check("시간 한도를 넘긴 폴더의 늦은 결과도 새로 조회하지 않고 지금 목록에", early && came && form.TodayArrivalScans == scans, "처음 " + (early ? "없음" : "있음") + " → " + (came ? "나타남" : "안 나타남"));
            form.RefreshToday(); Pump(700);
            Check("다시 읽는 동안에도 앞 결과는 남음", Of(form, TodayPanel.Kind.Arrived).Any(i => i.Text == "늦게온파일.pdf"));
            Pump(1500);
            var many = Enumerable.Range(0, 20).Select(i => Path.Combine(slow, "칸" + i)).ToList();
            int busy = 0, most = 0; object count = new object();
            RecentArrivals.ScanOne = f => { lock (count) most = Math.Max(most, ++busy); Thread.Sleep(200); lock (count) busy--; return new List<Arrival>(); };
            var waiting = new List<string>();
            RecentArrivals.ScanEach(many, 50, waiting);
            Thread.Sleep(1200);
            Check("느린 폴더가 많아도 동시에 읽는 수 상한", most <= RecentArrivals.MaxScans && waiting.Count == 20, "동시 최대 " + most + " · 늦음 " + waiting.Count);
            RecentArrivals.ScanOne = realScan; RecentArrivals.TestFolders = keepFolders; MainForm.ArrivalFolderMs = keepMs;
            form.CloseToday(); Motion.TestReduced = false; Pump(300);

            // 연결 중인 감시
            Func<string, Action, FileSystemWatcher> realConnect = FolderWatch.Connect;
            int connects = 0, disposed = 0;
            FolderWatch.Connect = (f, changed) =>
            {
                Interlocked.Increment(ref connects); Thread.Sleep(400);
                var made = new FileSystemWatcher(f);
                made.Disposed += (s, e) => Interlocked.Increment(ref disposed);
                return made;
            };
            var watch = new FolderWatch(() => { });
            watch.Want(new[] { dir }); watch.Want(new[] { dir }); watch.Want(new[] { dir }); Pump(900);
            Check("연결 중 같은 폴더를 또 부탁해도 한 번만", connects == 1 && watch.Count == 1, "연결 " + connects + " · 감시 " + watch.Count);
            watch.Want(new string[0]);
            Check("필요 없어지면 치움", watch.Count == 0 && disposed == 1, "치움 " + disposed);
            watch.Want(new[] { dir }); watch.Want(new string[0]); Pump(900);
            Check("연결 중에 필요 없어짐 → 끝나는 대로 치움", watch.Count == 0 && disposed == 2, "치움 " + disposed);
            watch.Want(new[] { dir }); watch.Dispose(); Pump(900);
            Check("연결 중에 닫힘 → 끝나는 대로 치움", watch.Count == 0 && disposed == 3, "치움 " + disposed);
            FolderWatch.Connect = realConnect;

            // 글꼴: 읽기 예약 합계 · 체크섬
            form.ShowFontPreview(null);
            FontPreviewForm w = form.TestFontWindow;
            Until(() => w.Loading == 0, 8000);
            var big = Enumerable.Range(1, 3).Select(i => Path.Combine(dir, "큰것" + i + ".ttf")).ToList();
            foreach (string path in big) using (var stream = File.Create(path)) stream.SetLength(60L * 1048576);
            foreach (string path in big) w.AddFile(path);
            Thread.Sleep(2500);                       // 화면에 결과를 안 넘긴 채: 읽기 예약이 그대로 남아 있음
            long reading = w.ReadingBytes;
            Check("고른 파일 읽기 예약 합계 128MB 이하(60MB×3 → 둘만)", reading == 120L * 1048576, Mb(reading) + "MB");
            Until(() => w.Loading == 0, 8000); Pump(300);
            Check("읽기가 끝나면 예약을 돌려줌", w.ReadingBytes == 0 && w.Files.Count == 0, Mb(w.ReadingBytes) + "MB · " + w.Status.Text);
            w.Close(); Pump(300);
            foreach (string path in big) File.Delete(path);
            byte[] renamed = FontTables.Renamed(File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Fonts\arial.ttf")), "KanKanSum");
            Check("이름 바꾼 사본의 파일 전체 체크섬이 규격값", FontTables.Sum(renamed) == 0xB1B0AFBAu, "0x" + FontTables.Sum(renamed).ToString("X8"));
            launched.Clear(); messages.Clear();
        }

        // ── 12/3 검토3: 애매하면 안 하기(고정 디스크만 열기 · 목록을 다 못 읽으면 되돌리기 없음) ──
        private static void Round3(MainForm form, string work)
        {
            Note("\r\n## 검토3: 이 PC 고정 디스크만 열기 · 불완전한 목록이면 되돌리기 없음");
            string dir = Path.Combine(work, "검토3"); Fresh(dir);
            launched.Clear(); messages.Clear(); launchResult = 0; RecentOpened.Clear();
            string doc = MakeFile(dir, "자리.xlsx");
            RecentOpened.Add(doc);
            OpenedFile rec = RecentOpened.List().First();
            Check("임시 폴더(고정 디스크)는 열 수 있는 곳", RecentOpened.FixedDisk(doc));

            Func<string, RecentOpened.HeldFile> realHolder = RecentOpened.Holder;
            Func<string, bool> realDisk = RecentOpened.FixedDisk;
            int held = 0;
            RecentOpened.Holder = p => { Interlocked.Increment(ref held); return realHolder(p); };
            var share = new OpenedFile { Path = @"\\127.0.0.1\없는공유\자리.xlsx", When = rec.When, Stamp = rec.Stamp };
            form.ReopenFile(share); Pump(1500);
            Check("네트워크(UNC) 기록 → 위치만 · 파일을 붙잡지도 않음", !share.CanReopen && launched.Count == 0 && held == 0, form.TestStatus);
            messages.Clear();
            RecentOpened.FixedDisk = p => false;
            form.ReopenFile(rec);
            bool shown = Until(() => form.TestStatus.Contains("바로 열지 않아요"), 3000);
            Check("연결 드라이브·USB(고정 디스크 아님) → 안 열고 위치만", shown && launched.Count == 0 && held == 0, form.TestStatus);
            RecentOpened.FixedDisk = realDisk;
            File.SetAttributes(doc, File.GetAttributes(doc) | FileAttributes.Offline);
            form.TestPane(0).NewTab(work, true); Pump(800);
            form.ReopenFile(rec);
            shown = Until(() => form.TestStatus.Contains("바로 열지 않아요"), 3000);
            Check("온라인 전용(오프라인 표시) → 안 열고 위치만", shown && launched.Count == 0 && held == 0, form.TestStatus);
            File.SetAttributes(doc, FileAttributes.Normal);
            RecentOpened.Holder = realHolder;

            string link = Path.Combine(dir, "연결");
            string real = Path.Combine(dir, "진짜"); Directory.CreateDirectory(real); MakeFile(real, "안.xlsx");
            string made = Run("cmd.exe", "/c mklink /J \"" + link + "\" \"" + real + "\"");
            if (Directory.Exists(link))
            {
                RecentOpened.Add(Path.Combine(link, "안.xlsx"));
                messages.Clear(); form.ReopenFile(RecentOpened.List().First()); Pump(1500);
                Check("연결 폴더(정션)를 거치는 경로 → 안 엶", launched.Count == 0 && messages.Count == 1, messages.Count > 0 ? messages[0].Split('\n')[0] : form.TestStatus);
                Directory.Delete(link);   // 연결만 지움
            }
            else Note("- 정션 시험: 확인 안 됨(" + made.Trim() + ")");

            messages.Clear(); RecentOpened.Add(doc); rec = RecentOpened.List().First();
            launchResult = 1223; form.ReopenFile(rec);
            shown = Until(() => form.TestStatus.Contains("취소"), 3000);
            Check("사람이 취소하면 '다시 열었어요'가 아님", shown && !form.TestStatus.Contains("다시 열었어요"), form.TestStatus);
            launchResult = 0; launched.Clear();
            Check("전부 f 인 번호(소문자)도 번호 아님", !new FileStamp { Id = "0000ABCD:ffffffffffffffff" }.HasId);

            // 목록을 다 못 읽는 대상 폴더
            string from = Path.Combine(dir, "from"), to = Path.Combine(dir, "to"); Fresh(from); Fresh(to);
            FileOps.TestMoveFlags = 0x4 | 0x10 | 0x400;
            string first = MakeFile(from, "먼저.txt");
            FileOps.Run(form, FileOps.Move, new[] { first }, to); Pump(500);
            string label = FileOps.UndoLabel;
            Func<string, IEnumerable<string>> realEntries = FileOps.Entries;
            string pack = Path.Combine(from, "묶음"); Directory.CreateDirectory(pack); MakeFile(pack, "새것.txt");
            string already = Path.Combine(to, "묶음"); Directory.CreateDirectory(already); MakeFile(already, "원래.txt");
            FileOps.Entries = f => CutShort(realEntries(f).Where(x => x != already));   // 원래 폴더가 빠진 채 중간에 끊김
            LastMove.Value = null;
            FileOps.Run(form, FileOps.Move, new[] { pack }, to); Pump(500);
            Check("목록이 중간에 끊기면 → 합쳐진 폴더를 되돌리기에 안 넣음", FileOps.UndoLabel == label && File.Exists(Path.Combine(already, "원래.txt")) && File.Exists(Path.Combine(already, "새것.txt")), FileOps.UndoLabel);
            var buttons = form.TestBar.Controls.OfType<Button>().Where(x => x.Visible).Select(x => x.Text).ToArray();
            Check("알림줄: 되돌리기 못 남김을 알리고 '되돌리기' 버튼 없음", form.TestBar.Visible && form.TestBarText.Contains("되돌리기를 남기지 않았어요") && !buttons.Contains("되돌리기") && form.TestMovedButtonShown, form.TestBarText + " / " + String.Join(",", buttons));
            FileOps.Entries = f => { throw new UnauthorizedAccessException("시험"); };
            string plain = MakeFile(from, "그냥.txt");
            FileOps.Run(form, FileOps.Move, new[] { plain }, to); Pump(500);
            Check("목록을 아예 못 읽어도 → 옮기기는 되고 되돌리기에는 안 넣음", File.Exists(Path.Combine(to, "그냥.txt")) && FileOps.UndoLabel == label, FileOps.UndoLabel);
            int calls = 0;
            string copied = MakeFile(from, "복사.txt");
            FileOps.Entries = f => ++calls == 1 ? CutShort(realEntries(f).Take(0)) : realEntries(f);
            FileOps.Run(form, FileOps.Copy, new[] { copied }, to); Pump(500);
            Check("복사 전 목록이 끊기면 → 원래 있던 파일을 지우는 되돌리기를 안 만듦", File.Exists(Path.Combine(to, "복사.txt")) && FileOps.UndoLabel == label && !form.TestMovedButtonShown, FileOps.UndoLabel);
            calls = 0;
            string copied2 = MakeFile(from, "복사2.txt");
            FileOps.Entries = f => ++calls == 2 ? CutShort(realEntries(f)) : realEntries(f);
            FileOps.Run(form, FileOps.Copy, new[] { copied2 }, to); Pump(500);
            Check("복사 뒤 목록이 끊겨도 → 되돌리기 없음", File.Exists(Path.Combine(to, "복사2.txt")) && FileOps.UndoLabel == label, FileOps.UndoLabel);
            FileOps.Entries = realEntries;
            string normal = MakeFile(from, "정상.txt");
            FileOps.Run(form, FileOps.Move, new[] { normal }, to); Pump(500);
            buttons = form.TestBar.Controls.OfType<Button>().Where(x => x.Visible).Select(x => x.Text).ToArray();
            Check("목록이 완전하면 되돌리기가 다시 됨(버튼도 돌아옴)", buttons.Contains("되돌리기") && FileOps.UndoLabel == "1개 이동", String.Join(",", buttons));
            FileOps.UndoLast(form); Pump(500);
            Check("그 되돌리기 → 제자리", File.Exists(normal) && !File.Exists(Path.Combine(to, "정상.txt")));
            FileOps.TestMoveFlags = 0;

            // 읽는 도중에 다시 부르면 끝난 뒤 한 번 더
            Func<string, List<Arrival>> realScan = RecentArrivals.ScanOne;
            int reads = 0;
            RecentArrivals.ScanOne = f =>
            {
                int n = Interlocked.Increment(ref reads); Thread.Sleep(400);
                return n == 1 ? new List<Arrival>() : new List<Arrival> { new Arrival { Path = doc, Created = DateTime.Now, Until = DateTime.UtcNow.AddMinutes(20) } };
            };
            var told = new List<int>();
            Action<string, List<Arrival>> tell = (f, found) => { lock (told) told.Add(found.Count); };
            RecentArrivals.ScanEach(new[] { dir }, 50, new List<string>(), tell);
            RecentArrivals.ScanEach(new[] { dir }, 50, new List<string>(), tell);
            Thread.Sleep(1300);
            Check("읽는 도중의 새 조회 → 앞 결과 뒤에 한 번 더 읽어 새 파일을 알림", reads == 2 && told.SequenceEqual(new[] { 0, 1 }), "읽기 " + reads + " · 알림 " + String.Join(",", told));
            RecentArrivals.ScanOne = realScan;

            // 감시 연결 상한
            Func<string, Action, FileSystemWatcher> realConnect = FolderWatch.Connect;
            int connects = 0;
            FolderWatch.Connect = (f, changed) => { Interlocked.Increment(ref connects); Thread.Sleep(500); return null; };
            var one = new FolderWatch(() => { }); var two = new FolderWatch(() => { });
            one.Want(Enumerable.Range(0, 12).Select(i => "가" + i)); two.Want(Enumerable.Range(0, 12).Select(i => "나" + i));
            Thread.Sleep(200);
            int together = connects;
            Thread.Sleep(600); one.Want(new[] { "다" }); Thread.Sleep(700);
            Check("감시 연결 대기는 합쳐 " + FolderWatch.MaxConnecting + "개까지 · 끝나면 다시 받음", together == FolderWatch.MaxConnecting && connects == together + 1, "동시 " + together + " · 모두 " + connects);
            one.Dispose(); two.Dispose();
            FolderWatch.Connect = realConnect;
            launched.Clear(); messages.Clear(); RecentOpened.Clear();
        }

        // ── 12/3 검토4: NTFS 만 바로 열기 · 이동 뒤 목록도 완전해야 되돌리기 · Ctrl+Z 안내 = 실제 등록 · 복사 되돌리기 = Windows 가 알려 준 것만 ──
        private static void Round4(MainForm form, string work)
        {
            Note("\r\n## 검토4: NTFS 만 · 이동 뒤 목록 실패 · Ctrl+Z 안내 · 복사 되돌리기 범위");
            Check("바로 여는 파일 시스템은 NTFS 뿐", RecentOpened.TrustedFormat("NTFS") && !new[] { "ReFS", "FAT32", "exFAT", "FAT", "CDFS", "UDF", "" }.Any(RecentOpened.TrustedFormat));

            string dir = Path.Combine(work, "검토4"), from = Path.Combine(dir, "from"), to = Path.Combine(dir, "to"); Fresh(dir); Fresh(from); Fresh(to);
            FileOps.TestMoveFlags = 0x4 | 0x10 | 0x400;
            Func<string, IEnumerable<string>> realEntries = FileOps.Entries;
            FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "기준1.txt"), MakeFile(from, "기준2.txt") }, to); Pump(500);
            Check("보통 복사 → Windows 가 알려 준 2개가 되돌리기에", FileOps.UndoLabel == "2개 복사" && Names(FileOps.ArrivedPaths) == "기준1.txt,기준2.txt" && FileOps.ArrivedUndoable, FileOps.UndoLabel + " / " + Names(FileOps.ArrivedPaths));
            string label = FileOps.UndoLabel;

            foreach (bool denied in new[] { false, true })
            {
                int calls = 0;
                FileOps.Entries = f => { if (++calls != 2) return realEntries(f); if (denied) throw new UnauthorizedAccessException("시험"); return CutShort(realEntries(f)); };
                string name = denied ? "뒤막힘.txt" : "뒤끊김.txt";
                LastMove.Value = null;
                FileOps.Run(form, FileOps.Move, new[] { MakeFile(from, name) }, to); Pump(300);
                var buttons = form.TestBar.Controls.OfType<Button>().Where(x => x.Visible).Select(x => x.Text).ToArray();
                Check("이동 뒤 목록 " + (denied ? "읽기 실패" : "중간 끊김") + " → 옮기기는 되고 되돌리기에 안 넣음", calls == 2 && File.Exists(Path.Combine(to, name)) && FileOps.UndoLabel == label && !FileOps.ArrivedUndoable, "목록 " + calls + "번 · " + FileOps.UndoLabel);
                Check("그때 알림줄: 못 남김 안내 · '되돌리기' 없음 · '옮긴 곳 열기' 있음", form.TestBarText.Contains("되돌리기를 남기지 않았어요") && !buttons.Contains("되돌리기") && form.TestMovedButtonShown, form.TestBarText + " / " + String.Join(",", buttons));
                FileOps.Entries = realEntries;
                form.TestPane(0).NewTab(to, true); Pump(1200);
                string hint = ArrivalHint(form.TestPane(0).Current);
                Check("그때 도착한 칸 안내에 Ctrl+Z 없음", hint.Contains("옮겨 왔어요") && !hint.Contains("Ctrl+Z"), hint);
                form.TestPane(0).NewTab(from, true); Pump(500);
            }

            string ok = MakeFile(from, "정상이동.txt");
            FileOps.Run(form, FileOps.Move, new[] { ok }, to); Pump(300);
            form.TestPane(0).NewTab(to, true); Pump(1200);
            string good = ArrivalHint(form.TestPane(0).Current);
            Check("되돌리기를 남긴 이동 → 안내에 Ctrl+Z", good.Contains("1개를 옮겨 왔어요") && good.Contains("되돌리기 Ctrl+Z"), good);
            FileOps.UndoLast(form); Pump(500);
            Check("되돌린 뒤에는 그 도착에 Ctrl+Z 안내 안 함", File.Exists(ok) && !FileOps.ArrivedUndoable && FileOps.UndoLabel == label, FileOps.UndoLabel);

            // 복사하는 동안 다른 프로그램이 같은 폴더에 만든 파일
            int n = 0;
            FileOps.Entries = f => { if (++n == 2) MakeFile(to, "남의것.txt"); return realEntries(f); };
            FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "내복사.txt") }, to); Pump(300);
            FileOps.Entries = realEntries;
            Check("끼어든 남의 파일은 복사 되돌리기에서 뺌", File.Exists(Path.Combine(to, "남의것.txt")) && FileOps.UndoLabel == "1개 복사" && Names(FileOps.ArrivedPaths) == "내복사.txt", FileOps.UndoLabel + " / " + Names(FileOps.ArrivedPaths));
            label = FileOps.UndoLabel;
            HashSet<string> kept = FileOps.ArrivedPaths;

            MakeFile(to, "덮기.txt"); string over = MakeFile(from, "덮기.txt"); File.WriteAllText(over, "새 내용");
            FileOps.Run(form, FileOps.Copy, new[] { over }, to); Pump(300);
            Check("덮어쓴 복사 → 되돌리기 없음 · 알려 줌", File.ReadAllText(Path.Combine(to, "덮기.txt")) == "새 내용" && FileOps.ArrivedPaths == kept && form.TestBarText.Contains("되돌리기를 남기지 않았어요") && form.TestBarText.Contains("복사"), form.TestBarText);
            string pack = Path.Combine(from, "합침"); MakeFile(pack, "새.txt"); MakeFile(Path.Combine(to, "합침"), "원래.txt");
            FileOps.Run(form, FileOps.Copy, new[] { pack }, to); Pump(300);
            Check("합쳐진 폴더 복사 → 되돌리기 없음", File.Exists(Path.Combine(to, "합침", "새.txt")) && File.Exists(Path.Combine(to, "합침", "원래.txt")) && FileOps.ArrivedPaths == kept, Names(FileOps.ArrivedPaths));

            string fresh = Path.Combine(from, "새폴더"); MakeFile(fresh, "안.txt");
            MakeFile(to, "섞덮.txt");
            FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "섞덮.txt"), MakeFile(from, "섞새.txt"), fresh }, to); Pump(300);
            Check("섞인 묶음 → 되돌리기는 새 파일만, 도착 선택에는 폴더도 포함", FileOps.UndoLabel == "1개 복사" && Names(FileOps.ArrivedPaths) == "새폴더,섞새.txt", FileOps.UndoLabel + " / " + Names(FileOps.ArrivedPaths));

            string same = MakeFile(from, "같은곳.txt");
            FileOps.Run(form, FileOps.Copy, new[] { same }, from); Pump(300);
            Check("같은 폴더에 복사 → 복사본이 생기고 그것만 되돌리기에", FileOps.UndoLabel == "1개 복사" && FileOps.ArrivedPaths.Count == 1 && !FileOps.ArrivedPaths.Contains(same) && File.Exists(FileOps.ArrivedPaths.First()) && File.Exists(same), Names(FileOps.ArrivedPaths));
            FileOps.TestMoveFlags = 0; launched.Clear(); messages.Clear();
        }

        private static void CopyUndoSafety(MainForm form, string work)
        {
            Note("\r\n## 복사 되돌리기와 옮기기 알림");
            string dir = Path.Combine(work, "undo-safety"), from = Path.Combine(dir, "from"), to = Path.Combine(dir, "to");
            Fresh(from); Fresh(to);
            FileOps.TestMoveFlags = 0x4 | 0x10 | 0x400;
            try
            {
                string moving = MakeFile(from, "이동.txt");
                long moveId = 0;
                Action<string, long> captureId = (label, id) => moveId = id;
                FileOps.UndoAdded += captureId;
                try { FileOps.Run(form, FileOps.Move, new[] { moving }, to); }
                finally { FileOps.UndoAdded -= captureId; }
                Button undoButton = form.TestBar.Controls.OfType<Button>().Single(b => b.Text == "되돌리기");
                Check("이동 알림에 해당 작업의 되돌리기 표시", undoButton.Visible);

                string afterMove = MakeFile(from, "뒤에복사.txt"), afterCopy = Path.Combine(to, "뒤에복사.txt");
                FileOps.Run(form, FileOps.Copy, new[] { afterMove }, to);
                Check("이동 뒤 새 복사가 쌓이면 이전 되돌리기 버튼과 안내 숨김", !undoButton.Visible && !form.TestBarText.Contains("Ctrl+Z") && form.TestMovedButtonShown, form.TestBarText);
                undoButton.PerformClick(); Pump(150);
                string moveDest = Path.Combine(to, "이동.txt");
                Check("오래된 알림 버튼은 복사도 이동도 되돌리지 않음", File.Exists(afterCopy) && File.Exists(moveDest) && !File.Exists(moving));
                string stale = FileOps.UndoLast(form, moveId);
                Check("이전 이동 번호로 요청해도 새 복사를 되돌리지 않음", moveId != 0 && stale.Contains("되돌릴 수 없어요") && File.Exists(afterCopy) && FileOps.UndoLabel == "1개 복사", stale);

                FileOps.Run(form, FileOps.Move, new[] { MakeFile(from, "다음이동.txt") }, to);
                Check("새 알림에는 새 이동의 되돌리기 표시", undoButton.Visible);
                undoButton.PerformClick(); Pump(150);
                Check("현재 알림 버튼은 자기 이동만 되돌림", File.Exists(Path.Combine(from, "다음이동.txt")) && File.Exists(moveDest));

                string folder = Path.Combine(from, "복사폴더"), destFolder = Path.Combine(to, "복사폴더");
                MakeFile(folder, "원본안.txt");
                string prior = FileOps.UndoLabel;
                FileOps.Run(form, FileOps.Copy, new[] { folder }, to);
                Check("폴더만 복사하면 등록하지 않고 안내", FileOps.UndoLabel == prior && !FileOps.ArrivedUndoable && form.TestBarText.Contains("폴더"), form.TestBarText);

                string same = Path.Combine(to, "그대로.txt"), resized = Path.Combine(to, "크기.txt");
                string retimed = Path.Combine(to, "시각.txt"), replaced = Path.Combine(to, "교체.txt");
                string mix = Path.Combine(from, "같이복사한폴더"), mixDest = Path.Combine(to, "같이복사한폴더");
                MakeFile(mix, "원본안.txt");
                FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "그대로.txt"), MakeFile(from, "크기.txt"),
                    MakeFile(from, "시각.txt"), MakeFile(from, "교체.txt"), mix }, to);
                Check("폴더와 파일을 같이 복사하면 최근 복사에서 뺀 항목과 등록한 수를 안내", FileOps.UndoLabel == "4개 복사" && form.TestBarText.Contains("폴더") && form.TestBarText.Contains("파일 4개를 되돌리기에 추가") && !form.TestBarText.Contains("Ctrl+Z"), form.TestBarText);
                string added = MakeFile(mixDest, "추가한사용자파일.txt");
                DateTime sizeTime = File.GetLastWriteTimeUtc(resized);
                File.AppendAllText(resized, "크기 변경");
                File.SetLastWriteTimeUtc(resized, sizeTime);
                File.SetLastWriteTimeUtc(retimed, File.GetLastWriteTimeUtc(retimed).AddMinutes(-5));
                DateTime replacedTime = File.GetLastWriteTimeUtc(replaced);
                string saved = Path.Combine(dir, "원래복사본.txt");
                File.Move(replaced, saved);
                File.Copy(saved, replaced);
                File.SetLastWriteTimeUtc(replaced, replacedTime);

                string undone = FileOps.UndoLast(form);
                Check("복사 뒤 폴더에 추가한 파일 보존", File.Exists(added) && File.Exists(Path.Combine(mixDest, "원본안.txt")));
                Check("수정 시각·크기·파일 번호가 바뀐 복사본 보존", File.Exists(retimed) && File.Exists(resized) && File.Exists(replaced));
                Check("바뀌지 않은 복사본만 휴지통으로 보내고 건너뛴 수 안내", !File.Exists(same) && undone.Contains("3개") && undone.Contains("건너"), undone);
                Check("휴지통에서 시험 복사본을 복원할 수 있음", !File.Exists(same) && RecycleBin.Restore(new List<string> { same }) && File.ReadAllText(same) == "시험");
            }
            finally { FileOps.TestMoveFlags = 0; }
        }


private static void PaneUndoKey(Control pane)
        {
            ListView list = Tree(pane).OfType<ListView>().First();
            typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(list, new object[] { new KeyEventArgs(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Z) });
        }

        private static void MoveRenameUndoSafety(MainForm form, string work)
        {
            Note("\r\n## 칸별 Ctrl+Z와 이동·이름 바꾸기 되돌리기");
            string root = Path.Combine(work, "undo-move-rename");
            string from = Path.Combine(root, "from"), to = Path.Combine(root, "to"), other = Path.Combine(root, "other");
            Fresh(from); Fresh(to); Fresh(other);
            FileOps.TestMoveFlags = 0x4 | 0x400;
            try
            {
                string file = MakeFile(from, "A.txt"), moved = Path.Combine(to, "A.txt");
                FileOps.Run(form, FileOps.Move, new[] { file }, to);
                form.TestPane(0).NewTab(to, true); Pump(800);
                Control pane = form.TestPane(0).Current;
                Check("도착 칸에 이동 되돌리기 안내가 떠 있음", ArrivalHint(pane).Contains("Ctrl+Z"));
                form.TestPane(0).NewTab(other, true); Pump(500);
                PaneUndoKey(form.TestPane(0).Current);
                Check("안내 없는 칸의 Ctrl+Z는 이동을 되돌리지 않음", File.Exists(moved) && !File.Exists(file));
                if (!File.Exists(moved)) return;   // 실패한 시험이 남긴 상태로 후속 파일 시험을 계속하지 않음
                string copy = MakeFile(from, "B.txt"), copied = Path.Combine(other, "B.txt");
                FileOps.Run(form, FileOps.Copy, new[] { copy }, other);
                Check("다른 작업이 등록되는 즉시 예전 도착 칸의 Ctrl+Z 안내가 지워짐", !ArrivalHint(pane).Contains("Ctrl+Z"));
                PaneUndoKey(pane);
                Check("예전 도착 칸의 Ctrl+Z는 새 복사본을 건드리지 않음", File.Exists(moved) && File.Exists(copied) && FileOps.UndoLabel == "1개 복사");

                string normal = MakeFile(from, "복원.txt");
                FileOps.Run(form, FileOps.Move, new[] { normal }, to);
                form.TestPane(0).NewTab(to, true); Pump(800);
                PaneUndoKey(form.TestPane(0).Current);
                Check("현재 도착 칸의 Ctrl+Z는 해당 이동을 되돌림", File.Exists(normal) && !File.Exists(Path.Combine(to, "복원.txt")));

                foreach (uint kind in new[] { FileOps.Move, FileOps.Rename })
                {
                    string verb = kind == FileOps.Move ? "이동" : "이름 바꾸기";
                    foreach (string change in new[] { "정상", "교체", "크기", "시각", "원래 자리에 파일", "원래 자리에 폴더" })
                    {
                        string source = MakeFile(from, kind + "-" + change + ".txt");
                        string dest = kind == FileOps.Move ? Path.Combine(to, Path.GetFileName(source)) : source + ".renamed";
                        bool ok = FileOps.Run(form, kind, new[] { source }, kind == FileOps.Move ? to : dest);
                        long id = FileOps.ArrivedUndoId;
                        DateTime time = File.GetLastWriteTimeUtc(dest);
                        if (change == "교체")
                        {
                            string saved = Path.Combine(root, Path.GetFileName(dest) + ".original");
                            File.Move(dest, saved);
                            File.Copy(saved, dest);
                            File.SetLastWriteTimeUtc(dest, time);
                        }
                        if (change == "크기") { File.AppendAllText(dest, "추가"); File.SetLastWriteTimeUtc(dest, time); }
                        if (change == "시각") File.SetLastWriteTimeUtc(dest, time.AddMinutes(-5));
                        if (change == "원래 자리에 파일") File.WriteAllText(source, "새 파일");
                        if (change == "원래 자리에 폴더") MakeFile(source, "보존.txt");
                        string undo = FileOps.UndoLast(form, id);
                        bool preserved = change == "정상" ? File.Exists(source) && !File.Exists(dest)
                            : File.Exists(dest) && (change == "원래 자리에 파일" ? File.ReadAllText(source) == "새 파일"
                                : change == "원래 자리에 폴더" ? File.Exists(Path.Combine(source, "보존.txt")) : !File.Exists(source));
                        Check(verb + " 되돌리기 · " + change, ok && id != 0 && preserved, undo);
                    }
                }

                string prior = FileOps.UndoLabel;
                string folder = Path.Combine(from, "폴더");
                MakeFile(folder, "안.txt");
                FileOps.Run(form, FileOps.Move, new[] { folder }, to);
                string movedFolder = Path.Combine(to, "폴더");
                Check("폴더 이동은 위치만 안내", FileOps.UndoLabel == prior && !FileOps.ArrivedUndoable
                    && File.Exists(Path.Combine(movedFolder, "안.txt")) && form.TestMovedButtonShown && LastMove.Value.Files.Contains(movedFolder));
                string renamedFolder = Path.Combine(to, "새 폴더 이름");
                FileOps.Run(form, FileOps.Rename, new[] { movedFolder }, renamedFolder);
                Check("폴더 이름 바꾸기는 위치만 안내", FileOps.UndoLabel == prior && !FileOps.ArrivedUndoable
                    && File.Exists(Path.Combine(renamedFolder, "안.txt")) && form.TestMovedButtonShown && LastMove.Value.Files.Contains(renamedFolder));

                foreach (uint kind in new[] { FileOps.Move, FileOps.Rename })
                {
                    string source = MakeFile(from, "번호없음-" + kind + ".txt");
                    string dest = kind == FileOps.Move ? Path.Combine(to, Path.GetFileName(source)) : source + ".renamed";
                    FileOps.TestMissingFileIdAt = dest;
                    try
                    {
                        bool ok = FileOps.Run(form, kind, new[] { source }, kind == FileOps.Move ? to : dest);
                        Check((kind == FileOps.Move ? "이동" : "이름 바꾸기") + " 성공 뒤 파일 번호를 못 읽으면 등록하지 않음",
                            ok && File.Exists(dest) && !File.Exists(source) && FileOps.UndoLabel == prior && !FileOps.ArrivedUndoable);
                    }
                    finally { FileOps.TestMissingFileIdAt = null; }
                }

                string overwrite = MakeFile(from, "덮어쓰기.txt");
                string occupied = MakeFile(to, "덮어쓰기.txt");
                File.WriteAllText(overwrite, "옮겨온 파일");
                FileOps.TestMoveFlags |= 0x10;
                FileOps.Run(form, FileOps.Move, new[] { overwrite }, to);
                Check("덮어쓴 이동은 되돌리기에 등록하지 않음", !File.Exists(overwrite) && File.ReadAllText(occupied) == "옮겨온 파일"
                    && FileOps.UndoLabel == prior && !FileOps.ArrivedUndoable);
            }
            finally { FileOps.TestMoveFlags = 0; }
        }


        private static string Names(IEnumerable<string> paths) { return String.Join(",", paths.Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray()); }

        private static string ArrivalHint(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c is Label && c.Text.StartsWith("✔ ")) return c.Text;
                string inner = ArrivalHint(c);
                if (inner.Length > 0) return inner;
            }
            return "";
        }

        private static IEnumerable<string> CutShort(IEnumerable<string> some)
        {
            foreach (string item in some) yield return item;
            throw new IOException("읽다가 끊김(시험)");
        }

        private static string Run(string exe, string arguments)
        {
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    string text = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(5000);
                    return text;
                }
            }
            catch (Exception ex) { return ex.Message; }
        }

        private static long Mb(long bytes) { return bytes / 1048576; }

        private static string Memory(out long own)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Process me = Process.GetCurrentProcess(); me.Refresh();
            own = me.PrivateMemorySize64;
            return "전용 " + Mb(me.PrivateMemorySize64) + "MB · 작업 집합 " + Mb(me.WorkingSet64) + "MB · GDI " + GetGuiResources(me.Handle, 0) + "개";
        }

        [DllImport("user32.dll")] private static extern int GetGuiResources(IntPtr process, int flags);

        private static string FontRegistry()
        {
            var parts = new List<string>();
            foreach (RegistryKey root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                using (RegistryKey key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"))
                    parts.Add(key == null ? "-" : String.Join("|", key.GetValueNames().OrderBy(x => x).Select(n => n + "=" + key.GetValue(n)).ToArray()));
            using (var installed = new InstalledFontCollection()) parts.Add(installed.Families.Length.ToString());
            return String.Join("##", parts.ToArray());
        }

        // 글꼴 이름으로 직접 그린 그림(GDI). 같은 글꼴이면 점 하나까지 같다.
        private static Bitmap Gdi(string face)
        {
            var bmp = new Bitmap(520, 80);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                IntPtr dc = g.GetHdc();
                IntPtr font = FontNative.CreateFontW(-48, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 3, 0, face);
                IntPtr old = FontNative.SelectObject(dc, font);
                var r = new FontNative.Rect { Right = 520, Bottom = 80 };
                FontNative.DrawTextW(dc, "ABC abc 0O1lg &@", -1, ref r, 0x20 | 0x800);
                FontNative.SelectObject(dc, old); FontNative.DeleteObject(font);
                g.ReleaseHdc(dc);
            }
            return bmp;
        }

        private static Bitmap Plus(FontFamily family)
        {
            var bmp = new Bitmap(520, 80);
            using (Graphics g = Graphics.FromImage(bmp))
            using (var font = new Font(family, 40, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.Clear(Color.White); g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString("ABC abc 0O1lg", font, Brushes.Black, 0, 0);
            }
            return bmp;
        }

        private static int Different(Bitmap a, Bitmap b)
        {
            int n = 0;
            for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++) if (a.GetPixel(x, y) != b.GetPixel(x, y)) n++;
            return n;
        }

        // 파일 글꼴을 넣고 뒤 읽기가 끝날 때까지 기다림 · 그 파일이 목록에 들어갔으면 true
        private static bool AddWait(FontPreviewForm w, string path)
        {
            w.AddFile(path);
            Until(() => w.Loading == 0, 8000); Pump(150); w.Refresh();
            return w.Files.Any(f => String.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        private static int TableAt(byte[] b, string tag, out int length)
        {
            int count = (b[4] << 8) | b[5];
            for (int i = 0; i < count; i++)
            {
                int at = 12 + i * 16;
                if (Encoding.ASCII.GetString(b, at, 4) == tag)
                {
                    length = (b[at + 12] << 24) | (b[at + 13] << 16) | (b[at + 14] << 8) | b[at + 15];
                    return (b[at + 8] << 24) | (b[at + 9] << 16) | (b[at + 10] << 8) | b[at + 11];
                }
            }
            length = 0; return -1;
        }

        // 머리표·이름은 그대로, loca(글자 자리표)만 거꾸로 깨뜨린 사본
        private static string BreakLoca(string source, string path)
        {
            byte[] b = File.ReadAllBytes(source);
            int length, at = TableAt(b, "loca", out length);
            for (int i = 0; i < Math.Min(length, 64); i++) b[at + i] = (byte)(i < 4 ? 0xFF : 0x00);
            File.WriteAllBytes(path, b);
            return path;
        }

        // Arial 속에 이름표만 Konsolas 로 바꾼 사본(같은 가족 이름 시험)
        private static string SameNameFont(string path)
        {
            byte[] b = File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Fonts\arial.ttf"));
            File.WriteAllBytes(path, FontTables.Renamed(b, "Konsolas"));
            return path;
        }

        // 설치돼 있지 않은 이름의 시험 글꼴: Consolas 사본에서 이름만 Konsolas 로(점검 폴더에만)
        private static string MakeTestFont(string folder)
        {
            byte[] data = File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Fonts\consola.ttf"));
            byte[] find = Encoding.BigEndianUnicode.GetBytes("Consolas"), with = Encoding.BigEndianUnicode.GetBytes("Konsolas");
            int hits = 0;
            for (int i = 0; i + find.Length <= data.Length; i++)
            {
                int k = 0;
                while (k < find.Length && data[i + k] == find[k]) k++;
                if (k == find.Length) { Array.Copy(with, 0, data, i, with.Length); hits++; }
            }
            string path = Path.Combine(folder, "konsolas_test.ttf");
            File.WriteAllBytes(path, data);
            Note("시험 글꼴: Consolas 사본의 이름 " + hits + "곳을 Konsolas 로 바꿈");
            return path;
        }

        // ── 10. 글꼴 크게 미리보기 ──
        private static void Fonts(MainForm form, string work, string shots)
        {
            Note("\r\n## 글꼴 크게 미리보기");
            string registry = FontRegistry();
            long start, opened, scrolled, closed;
            string m0 = Memory(out start);
            var t = Stopwatch.StartNew();
            form.ShowFontPreview(null);
            FontPreviewForm w = form.TestFontWindow;
            long shownMs = t.ElapsedMilliseconds;
            w.Sample.Text = "가나다라 전기설비 설계 ABC abc 123"; w.SizeBar.Value = 36;
            Pump(800); w.Refresh();
            string m1 = Memory(out opened);
            Note("열기 " + shownMs + "ms · 설치된 글꼴 " + w.InstalledCount + "개");
            Note("메모리 열기 전: " + m0);
            Note("메모리 연 직후: " + m1);
            using (var installed = new InstalledFontCollection()) Check("설치된 글꼴이 모두 목록에", w.InstalledCount >= installed.Families.Length && w.List.Rows.Count == w.InstalledCount, w.InstalledCount + " / " + installed.Families.Length);
            Paint(w.List);                                                    // 화면 밖 창이라 직접 그리게 함
            int visible = w.List.Height / w.List.RowHeight + 2;
            Check("보이는 줄만 그림", w.List.PaintedRows > 0 && w.List.PaintedRows <= visible, "그린 줄 " + w.List.PaintedRows + " / 전체 " + w.List.Rows.Count);
            Check("글꼴 개체도 보이는 것 만큼만", w.List.CachedFonts <= visible, w.List.CachedFonts + "개");
            Check("'언제 쓰는지' 한 줄", Tree(w).OfType<Label>().Any(l => l.Text.Contains("써요")), FontPreviewForm.WhenLine);
            Shot(w, Path.Combine(shots, "font_main.png"));

            long worst = 0; var all = Stopwatch.StartNew(); int steps = 0, most = 0;
            for (int y = 0; y < w.List.ContentHeight; y += Math.Max(1, w.List.Height))
            {
                var one = Stopwatch.StartNew(); w.List.ScrollTo(y); Paint(w.List); one.Stop();
                worst = Math.Max(worst, one.ElapsedMilliseconds); steps++; most = Math.Max(most, w.List.CachedFonts);
                Application.DoEvents();
            }
            string m2 = Memory(out scrolled);
            Note("끝까지 훑기: " + steps + "화면 " + all.ElapsedMilliseconds + "ms · 한 화면 최대 " + worst + "ms");
            Note("메모리 끝까지 훑은 뒤: " + m2);
            Check("끝까지 훑어도 글꼴 개체 " + FontListView.CacheLimit + "개 이하", most <= FontListView.CacheLimit, "최대 " + most);
            Check("한 화면 그리기 0.7초 미만", worst < 700, worst + "ms");
            Check("메모리 늘어남 150MB 미만", scrolled - start < 150L * 1048576, "+" + Mb(scrolled - start) + "MB");
            for (int y = 0; y < w.List.ContentHeight; y += Math.Max(1, w.List.Height)) { w.List.ScrollTo(y); Paint(w.List); }
            long again; Note("메모리 두 번째 훑은 뒤: " + Memory(out again));
            Check("두 번 훑어도 계속 쌓이지 않음(+30MB 미만)", again - scrolled < 30L * 1048576, "+" + Mb(again - scrolled) + "MB");
            w.List.ScrollTo(0);

            foreach (int size in new[] { 12, 200 })
            {
                w.SizeBar.Value = size; Pump(300); w.Refresh();
                Check("크기 " + size + "pt", w.SizeText.Text == size + "pt" && w.List.RowHeight > size && w.List.PaintedRows > 0, "줄 높이 " + w.List.RowHeight + "px · 그린 줄 " + w.List.PaintedRows);
                Shot(w, Path.Combine(shots, "font_" + size + "pt.png"));
            }
            w.SizeBar.Value = 36;
            w.Search.Text = "맑은"; Pump(200);
            bool korean = w.List.Rows.Any(f => f.Name.Contains("맑은 고딕"));
            w.Search.Text = "malgun"; Pump(200); w.Refresh();
            Check("이름 검색(한글·영어 이름)", korean && w.List.Rows.Any(f => f.English.StartsWith("Malgun")), String.Join(", ", w.List.Rows.Select(f => f.Name).Take(4).ToArray()));
            w.Search.Text = "zzzz없는이름"; Pump(200);
            Check("없는 이름 → 안내", w.List.Rows.Count == 0 && w.List.EmptyText.Contains("없어요"));
            w.Search.Text = ""; w.StarsOnly.Checked = true; Pump(200);
            Check("즐겨찾기만: 처음엔 안내", w.List.Rows.Count == 0 && w.List.EmptyText.Contains("☆"), w.List.EmptyText);
            w.StarsOnly.Checked = false; Pump(200);
            FontEntry third = w.List.Rows[2];
            copies.Clear();
            w.List.ClickAt(Middle(w.List.StarBox(2))); Pump(100);
            Check("☆ 누르면 즐겨찾기 + 파일에 바로 저장 · 복사는 안 함", w.Settings.Stars.Contains(third.Name) && copies.Count == 0
                && File.ReadAllLines(Path.Combine(Store.Dir, "fonts.txt"), Encoding.UTF8).Contains("star=" + third.Name), third.Name);
            Rectangle row = w.List.RowBox(1);
            w.List.ClickAt(new Point(row.Width / 2, row.Top + row.Height / 2)); Pump(100); w.Refresh();
            Check("줄을 누르면 이름 복사 + '복사됨'", copies.Count == 1 && copies[0] == w.List.Rows[1].Name && w.Status.Text.Contains("복사됨") && w.List.Copied == w.List.Rows[1], w.Status.Text);
            Shot(w, Path.Combine(shots, "font_copied.png"));
            w.StarsOnly.Checked = true; Pump(200);
            Check("즐겨찾기만 보기", w.List.Rows.Count == 1 && w.List.Rows[0].Name == third.Name);
            w.StarsOnly.Checked = false;
            w.Sample.Text = "배전반 증설"; w.SizeBar.Value = 54;
            w.Close(); Pump(500);
            Check("닫으면 창을 내려놓음", form.TestFontWindow == null && w.IsDisposed);
            form.ShowFontPreview(null); w = form.TestFontWindow; Pump(500);
            Check("다시 열면 문구·크기·즐겨찾기 그대로(즐겨찾기가 위)", w.Sample.Text == "배전반 증설" && w.SizeBar.Value == 54 && w.List.Rows[0].Name == third.Name);
            w.SizeBar.Value = 48; w.Sample.Text = "ABC abc 0O1l 전기";

            // 파일 글꼴
            string file = MakeTestFont(work);
            Bitmap consolas = Gdi("Consolas"), nothing = Gdi("Konsolas");
            Check("시험 글꼴 이름은 설치돼 있지 않음", Different(consolas, nothing) > 200, "다른 점 " + Different(consolas, nothing));
            bool added = AddWait(w, file);
            FontEntry top = w.List.Rows[0];
            Check(".ttf 파일 → 설치 없이 맨 윗줄(뒤에서 읽음)", added && top.File == file && top.Name == "Konsolas" && top.Family != null, added ? top.Name : w.Status.Text);
            if (added && top.Family != null)
                using (var family = new FontFamily("Consolas"))
                using (Bitmap mine = Plus(top.Family))
                using (Bitmap real = Plus(family))
                using (var arial = new FontFamily("Arial"))
                using (Bitmap other = Plus(arial))
                    Check("파일 글꼴 모양이 진짜로 쓰임", Different(mine, real) < 40 && Different(mine, other) > 500, "원본과 다른 점 " + Different(mine, real) + " · Arial 과 " + Different(mine, other));
            Shot(w, Path.Combine(shots, "font_file.png"));
            bool free = true;
            try { File.Move(file, file + ".moved"); File.Move(file + ".moved", file); }
            catch (IOException) { free = false; }
            Check("미리보는 동안 파일을 잠그지 않음", free);
            string bad = Path.Combine(work, "깨진것.ttf"); File.WriteAllBytes(bad, Enumerable.Range(0, 4000).Select(i => (byte)(i * 31)).ToArray());
            int rowsBefore = w.List.Rows.Count;
            Check("깨진 파일 → 쉬운 안내", !AddWait(w, bad) && w.Status.Text.StartsWith("열지 못했어요") && w.List.Rows.Count == rowsBefore, w.Status.Text);
            Check("없는 파일 → 쉬운 안내", !AddWait(w, Path.Combine(work, "없음.otf")) && w.Status.Text.Contains("지금은 없어요"), w.Status.Text);
            // 겉(머리표·이름)은 멀쩡하고 속(loca)만 깨진 글꼴(12/3 검토1)
            string inside = BreakLoca(file, Path.Combine(work, "속깨진.ttf"));
            Check("속만 깨진 글꼴 → Windows 에 안 넘기고 쉬운 안내", !AddWait(w, inside) && w.Status.Text.Contains("깨져") && w.List.Rows.Count == rowsBefore, w.Status.Text);
            w.RemoveFiles(); Pump(300);
            Check("파일 글꼴 빼기", w.Files.Count == 0 && !w.List.Rows.Any(f => f.File != null));
            using (Bitmap after = Gdi("Konsolas")) Check("뺀 뒤엔 그 이름이 남지 않음", Different(after, nothing) < 5);
            // .otf 가 지나는 길(GDI)을 같은 파일로 확인 · 이 창만 쓰는 새 이름으로 등록
            LoadedFont.TestForceGdi = true;
            added = AddWait(w, file);
            top = w.List.Rows[0];
            string face1 = top.Face ?? "";
            using (Bitmap memory = Gdi(face1)) Check("GDI 길(.otf용): 설치 없이 그려짐(새 이름 " + face1 + ")", added && top.Family == null && face1.StartsWith("KanKanPreview") && top.Name == "Konsolas" && Different(memory, consolas) < 40, "Consolas 와 다른 점 " + Different(memory, consolas));
            using (Bitmap byName = Gdi("Konsolas")) Check("GDI 길: 원래 가족 이름은 시스템에 안 퍼짐", Different(byName, nothing) < 5);
            Shot(w, Path.Combine(shots, "font_file_gdi.png"));
            // 같은 가족 이름(Konsolas)인데 속은 Arial 인 파일 → 고른 그 파일 모양으로 그려져야 함
            string twin = SameNameFont(Path.Combine(work, "같은이름_arial.ttf"));
            bool twinAdded = AddWait(w, twin);
            FontEntry second = w.List.Rows.FirstOrDefault(f => f.File == twin);
            string face2 = second == null ? "" : second.Face ?? "";
            using (Bitmap one = Gdi(face1))
            using (Bitmap two = Gdi(face2))
            using (Bitmap arialReal = Gdi("Arial"))
                Check("같은 이름 글꼴 둘 → 각자 고른 파일 모양", twinAdded && second != null && second.Name == "Konsolas" && face2 != face1
                    && Different(one, consolas) < 40 && Different(two, arialReal) < 40 && Different(one, two) > 500,
                    "1번↔Consolas " + Different(one, consolas) + " · 2번↔Arial " + Different(two, arialReal) + " · 1↔2 " + Different(one, two) + " · " + w.Status.Text);
            w.RemoveFiles(); LoadedFont.TestForceGdi = false; Pump(300);
            using (Bitmap after = Gdi(face1)) using (Bitmap none = Gdi("KanKanPreviewNone")) Check("GDI 길: 뺀 뒤 내려놓음", Different(after, none) < 5, "다른 점 " + Different(after, none));
            // 여러 번 넣고 빼도 메모리가 계속 쌓이지 않음
            long own0; Memory(out own0);
            for (int round = 0; round < 6; round++) { AddWait(w, file); AddWait(w, twin); w.RemoveFiles(); Pump(50); }
            long own1; Memory(out own1);
            Check("글꼴 6번 넣고 빼도 메모리 안 쌓임(+30MB 안)", own1 - own0 < 30L * 1048576, Mb(own0) + "MB → " + Mb(own1) + "MB");
            consolas.Dispose(); nothing.Dispose();
            w.Close(); Pump(300);

            // 칸칸 파일 목록에서 .ttf 를 열면
            string fontFolder = Path.Combine(work, "글꼴폴더"); Fresh(fontFolder);
            File.Copy(file, Path.Combine(fontFolder, "받은글꼴.ttf"));
            form.TestPane(0).NewTab(fontFolder, true); Pump(1500);
            FileRows rows = Tree(form.TestPane(0).Current).OfType<FileRows>().First();
            Tree(rows).OfType<ListView>().First().Items[0].Selected = true; Pump(200);
            launched.Clear();
            typeof(FileRows).GetMethod("OpenSelected", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(rows, new object[] { false });
            Pump(800);
            w = form.TestFontWindow;
            Check("칸칸에서 .ttf 를 열면 미리보기 창(Windows 설치 화면 안 뜸)", w != null && w.List.Rows.Count > 0 && w.List.Rows[0].File != null && launched.Count == 0);
            if (w != null)
            {
                var windows = Tree(w).OfType<Button>().First(x => x.Text == "Windows로 열기");
                windows.PerformClick();
                Check("'Windows로 열기'는 예전처럼 Windows 에 넘김", Until(() => launched.Count == 1, 3000));
                foreach (var shot in new[] { new[] { "3", "dark" }, new[] { "4", "forest" } })
                {
                    form.TestSkinScript("1:" + shot[0]); Pump(1500); w.Refresh();
                    Shot(w, Path.Combine(shots, "font_" + shot[1] + ".png"));
                }
                form.TestSkinScript("1:0"); Pump(1000);
                w.Close();
            }
            Pump(800);
            string m3 = Memory(out closed);
            Note("메모리 닫은 뒤: " + m3);
            Check("글꼴 설치·삭제·레지스트리 변화 없음", FontRegistry() == registry);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TileInfo { public int Size, Mask, Flags, TileW, TileH, Lines, L, T, R, B; }
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendTile(IntPtr hwnd, int msg, IntPtr w, ref TileInfo info);

        // ── 덤: 타일 보기 글 겹침 ──
        private static void Tiles(string work)
        {
            string shots = Path.Combine(work, "tiles"), view = Path.Combine(work, "타일폴더");
            Fresh(shots); Fresh(view);
            Directory.CreateDirectory(Path.Combine(view, "자_폴더"));
            foreach (string n in new[] { "가_견적서.xlsx", "나_배관 도면.pdf", "다_이름이 아주아주 길어서 칸을 넘어가는 시방서 개정본 최종.hwp", "라_메모.txt", "마_자재.zip" }) MakeFile(view, n);
            Download(view, "바_방금받은도면.dwg", 0);
            NewData();
            RecentArrivals.TestFolders = new[] { view };
            using (var form = Open(view, view, view, new Rectangle(-32000, -32000, 1100, 620)))
            {
                form.TestPane(0).ChangeLook(FolderLook.Tiles); Pump(1500);
                TileCheck(form, "타일(처음)", Path.Combine(shots, "tiles_light.png"));
                form.TestSkinScript("1:3"); Pump(1500);
                TileCheck(form, "타일(어두운 스킨)", Path.Combine(shots, "tiles_dark.png"));
                form.TestSkinScript("1:0"); Pump(1200);
                form.TestPane(0).ChangeLook(FolderLook.Details); Pump(600); form.TestPane(0).ChangeLook(FolderLook.Tiles); Pump(1200);
                TileCheck(form, "자세히 → 타일", Path.Combine(shots, "tiles_again.png"));
                form.TestPane(0).SetListZoom(4); Pump(1200);
                TileCheck(form, "타일(글자 크게)", Path.Combine(shots, "tiles_zoom.png"));
                form.TestPane(0).SetListZoom(0); Pump(900);
                TileCheck(form, "타일(글자 원래대로)", Path.Combine(shots, "tiles_back.png"));
                foreach (var other in new[] { FolderLook.Content, FolderLook.Small, FolderLook.Medium, FolderLook.Tiles })
                {
                    form.TestPane(0).ChangeLook(other); Pump(1200);
                    TileCheck(form, "보기 바꾸기 → " + other, Path.Combine(shots, "look_" + other + ".png"));
                }
                ListView list = Tree(form.TestPane(0).Current).OfType<ListView>().First();
                list.Items[3].Selected = true; Pump(200);
                string chosen = (string)list.Items[3].Tag;
                form.TestPane(0).SetListZoom(3); Pump(900);
                Check("글자를 키워 다시 놓아도 고른 파일 그대로", form.TestPane(0).Current.SelectedPaths().SequenceEqual(new[] { chosen }));
                form.TestPane(0).SetListZoom(0); Pump(900);
                form.TestPane(0).ChangeLook(FolderLook.Content); Pump(900);
                form.Bounds = new Rectangle(-32000, -32000, 820, 620); Pump(900);
                TileCheck(form, "콘텐츠 · 창 좁히기", Path.Combine(shots, "content_narrow.png"));
                string many = Path.Combine(work, "많은파일"); Fresh(many);
                for (int i = 0; i < 1500; i++) File.WriteAllText(Path.Combine(many, "파일" + i.ToString("0000") + ".txt"), "x");
                form.TestPane(0).ChangeLook(FolderLook.Details); form.TestPane(0).NewTab(many, true); Pump(2000);
                var t = Stopwatch.StartNew(); form.TestPane(0).ChangeLook(FolderLook.Tiles); long switched = t.ElapsedMilliseconds; Pump(1500);
                t = Stopwatch.StartNew(); form.TestPane(0).SetListZoom(3); long zoomed = t.ElapsedMilliseconds; Pump(1500);
                ListView big = Tree(form.TestPane(0).Current).OfType<ListView>().First();
                Check("파일 1500개: 타일 전환·글자 키우기 1.5초 안", switched < 1500 && zoomed < 1500, "전환 " + switched + "ms · 글자 " + zoomed + "ms · " + big.Items.Count + "개");
                form.TestPane(0).SetListZoom(0); Pump(900);
                form.Close();
            }
        }

        private static void TileCheck(MainForm form, string name, string shot)
        {
            ListView list = Tree(form.TestPane(0).Current).OfType<ListView>().First();
            var boxes = list.Items.Cast<ListViewItem>().Select(i => i.Bounds).ToList();
            var info = new TileInfo(); info.Size = Marshal.SizeOf(typeof(TileInfo)); info.Mask = 1 | 2;
            SendTile(list.Handle, 0x10A3, IntPtr.Zero, ref info);
            int overlap = 0;
            for (int i = 0; i < boxes.Count; i++) for (int k = i + 1; k < boxes.Count; k++) { Rectangle x = Rectangle.Intersect(boxes[i], boxes[k]); if (x.Width > 1 && x.Height > 1) overlap++; }
            int line = list.Font.Height + 2, need = list.View == View.Tile && list.TileSize.Width == 260 ? line * 3 : 0;
            string detail = "보기 " + list.View + " · 정한 타일 " + list.TileSize.Width + "x" + list.TileSize.Height + " · Windows 타일 " + info.TileW + "x" + info.TileH
                + " · 글 한 줄 " + line + " · 줄 높이 " + (boxes.Count > 0 ? boxes[0].Height : 0) + " · 위치 " + String.Join(" ", boxes.Take(4).Select(b => b.X + "," + b.Y + "," + b.Height).ToArray()) + " · 겹침 " + overlap + "쌍";
            bool order = true;                                                 // 왼→오, 위→아래 순서 그대로
            for (int i = 1; i < boxes.Count; i++) { int dy = boxes[i].Y - boxes[i - 1].Y; if (!(dy > 4 || (Math.Abs(dy) <= 4 && boxes[i].X > boxes[i - 1].X))) order = false; }
            Check("타일 겹침 · " + name, overlap == 0 && order && (need == 0 || boxes.All(b => b.Height >= need - 4)), detail + (order ? "" : " · 순서 섞임"));
            Shot(form, shot);
        }

        // ── 11. 스킨 10종 × 바탕 11 대비 ──
        private static void Contrast(string work)
        {
            Func<Color, Color, double> r = ExplorerTheme.Contrast;
            var elements = new List<Tuple<string, double, Func<TodayColors, double>>>();
            Action<string, double, Func<TodayColors, double>> add = (n, need, f) => elements.Add(Tuple.Create(n, need, f));
            add("제목·본문 글 / 패널 바탕", 4.5, c => Math.Min(r(c.Text, c.Back), r(c.Heading, c.Back)));
            add("본문 글 / 마우스 올린 줄", 4.5, c => r(c.Text, c.Hover));
            add("작은 글 / 패널 바탕", 4.5, c => r(c.Sub, c.Back));
            add("작은 글 / 마우스 올린 줄", 4.5, c => r(c.SubOnHover, c.Hover));
            add("빨간 글(부족·없어졌어요)", 4.5, c => Math.Min(r(c.Low, c.Back), r(c.Low, c.Hover)));
            add("올린 버튼 글 / 강조색", 4.5, c => r(c.OnAccent, c.Accent));
            add("파일 종류 글자(엑셀·PDF·한글 등)", 4.5, c => new[] { ".xlsx", ".pptx", ".pdf", ".hwp", ".zip" }.Min(x => Math.Min(r(c.Kind(x, c.Back), c.Back), r(c.Kind(x, c.Hover), c.Hover))));
            add("버튼·칩·막대 틀 테두리", 3.0, c => Math.Min(r(c.Edge, c.Back), r(c.Edge, c.Hover)));
            add("강조 테두리·받은 점·폴더 그림", 3.0, c => Math.Min(r(c.Accent, c.Back), r(c.Accent, c.Hover)));
            add("디스크 막대(여유)", 3.0, c => Math.Min(r(c.BarOk, c.Track), r(c.BarOk, c.Back)));
            add("디스크 막대(부족)", 3.0, c => Math.Min(r(c.BarLow, c.Track), r(c.BarLow, c.Back)));
            Func<Color[]> fontBacks = () => new[] { ExplorerTheme.Field, ExplorerTheme.Surface, SkinPalette.Mix(ExplorerTheme.Field, ExplorerTheme.Palette.Accent, .18), SkinPalette.Mix(ExplorerTheme.Field, ExplorerTheme.Palette.Accent, .08) };
            add("글꼴 창: 이름·미리보기 글", 4.5, c => fontBacks().Min(b => r(TodayColors.Ensure(ExplorerTheme.Text, b, 4.5), b)));
            add("글꼴 창: 작은 설명 글", 4.5, c => fontBacks().Concat(new[] { ExplorerTheme.Surface }).Min(b => r(TodayColors.Ensure(ExplorerTheme.SubInk(b), b, 4.5), b)));
            add("글꼴 창: ★·고른 줄 띠", 3.0, c => fontBacks().Min(b => Math.Min(r(TodayColors.Ensure(Color.FromArgb(0xD9, 0x8E, 0x04), b, 3.0), b), r(TodayColors.Ensure(ExplorerTheme.Palette.Accent, b, 3.0), b))));

            SkinPalette keep = ExplorerTheme.Palette;
            int presets = SkinSettings.Presets.Length, backs = SkinSettings.BackgroundLabels.Length, under = 0, cells = 0;
            var min = new double[elements.Count, presets];
            for (int p = 0; p < presets; p++)
            {
                for (int e = 0; e < elements.Count; e++) min[e, p] = 99;
                for (int b = 0; b < backs; b++)
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = p, Background = b });
                    TodayColors c = TodayColors.Current();
                    for (int e = 0; e < elements.Count; e++)
                    {
                        double v = elements[e].Item3(c);
                        cells++; if (v < elements[e].Item2) under++;
                        min[e, p] = Math.Min(min[e, p], v);
                    }
                }
            }
            ExplorerTheme.Palette = keep;
            var table = new StringBuilder("# 칸칸 '오늘 판'·글꼴 미리보기 스킨 대비 (2026-12-03)\r\n\r\n");
            table.Append("- 스킨 " + presets + "종 × 바탕 설정 " + backs + "가지 = " + presets * backs + "조합을 코드의 색으로 계산. 칸의 숫자 = 그 스킨의 11가지 바탕 중 **가장 낮은 값**.\r\n");
            table.Append("- 기준: 글 4.5:1 · 막대·테두리 3:1. 모자라는 색은 글자색(흰/검) 쪽으로 당겨 맞춤. **❌ = 미달**. 전체 " + cells + "칸 중 미달 " + under + "칸.\r\n");
            table.Append("- Windows 고대비 모드는 Windows 시스템 색을 그대로 씀(계산에서 뺌).\r\n\r\n| 요소 | 기준 | " + String.Join(" | ", SkinSettings.Presets) + " |\r\n|---|---|" + String.Concat(Enumerable.Repeat("---|", presets).ToArray()) + "\r\n");
            for (int e = 0; e < elements.Count; e++)
            {
                table.Append("| " + elements[e].Item1 + " | " + elements[e].Item2.ToString("0.0"));
                for (int p = 0; p < presets; p++) table.Append(" | " + (min[e, p] < elements[e].Item2 ? "❌" : "") + min[e, p].ToString("0.00"));
                table.Append(" |\r\n");
            }
            File.WriteAllText(Path.Combine(work, "스킨대비_오늘판.md"), table.ToString(), Encoding.UTF8);
            Note("\r\n## 대비");
            Check("스킨 " + presets * backs + "조합 대비 기준 통과", under == 0, "미달 " + under + " / " + cells);
        }

        // ── 진짜 키 입력(keys.flag 가 있을 때만 · 사람이 손 뗀 때에만 돌릴 것) ──
        private static void Keys_(string work)
        {
            string view = Path.Combine(work, "keys_view"); Fresh(view);
            NewData();
            RecentArrivals.TestFolders = new[] { view };
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            using (var form = Open(view, view, view, new Rectangle(screen.Left + 40, screen.Top + 40, Math.Min(1200, screen.Width - 80), Math.Min(720, screen.Height - 80))))
            {
                string file = MakeFile(view, "키시험.txt"); RecentOpened.Add(file);
                Func<bool> front = () => { SetForegroundWindow(form.Handle); form.Activate(); Pump(500); return GetForegroundWindow() == form.Handle && Form.ActiveForm == form; };
                if (!front()) { Note("[건너뜀] 시험 창을 앞으로 가져오지 못해 키를 보내지 않음"); form.Close(); return; }
                Action<string> press = keys => { SendKeys.SendWait(keys); Pump(1400); };
                press("{F12}"); Check("진짜 F12 → 열림", form.TodayOpen);
                Shot(form, Path.Combine(work, "keys_open.png"));
                if (!front()) { Note("[건너뜀] 앞 창이 바뀌어 멈춤"); form.Close(); return; }
                press("{F12}"); Check("진짜 F12 → 닫힘", !form.TodayOpen);
                if (!front()) { Note("[건너뜀] 앞 창이 바뀌어 멈춤"); form.Close(); return; }
                launched.Clear();
                press("^+r"); Check("진짜 Ctrl+Shift+R → 목록", form.TestReopenPopup != null && form.TestReopenPopup.Visible);
                if (GetForegroundWindow() == form.Handle || form.TestReopenPopup.Visible) press("{ENTER}");
                Check("바로 Enter → 가장 최근 파일", launched.Contains(file), String.Join(",", launched.Select(Path.GetFileName).ToArray()));
                if (!front()) { Note("[건너뜀] 앞 창이 바뀌어 멈춤"); form.Close(); return; }
                form.SetTodayKey(1);
                press("^+o"); Check("진짜 Ctrl+Shift+O(대안) → 열림", form.TodayOpen);
                form.CloseToday(); Pump(500);
                if (!front()) { Note("[건너뜀] 앞 창이 바뀌어 멈춤"); form.Close(); return; }
                press("^+g"); Check("진짜 Ctrl+Shift+G → 글꼴 미리보기", form.TestFontWindow != null);
                if (form.TestFontWindow != null) form.TestFontWindow.Close();
                form.Close();
            }
        }
    }
}
#endif
