// 12/8 오른쪽 클릭·압축 시험(시험 빌드에만). KANKAN_TEST_IDEAS_PART=ctxmenu · 가짜 파일만 · 클립보드·진짜 입력 안 씀
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static string[] Temps(string folder) { return Directory.GetFileSystemEntries(folder, "~kk*"); }

        private static void CtxZip(string path, params string[] names)
        {
            using (var archive = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
                foreach (string name in names)
                    using (var writer = new StreamWriter(archive.CreateEntry(name).Open())) writer.Write("내용:" + name);
        }

        private static ZipResult Pack(string[] sources, string folder) { return ZipWork.Compress(sources, folder, () => false, (a, b, c) => { }); }
        private static ZipResult Unpack(string zip, string folder) { return ZipWork.Extract(new[] { zip }, folder, () => false, (a, b, c) => { }); }

        private static void FileBasketAndConflicts()
        {
            string root = Path.Combine(work, "파일 바구니 시험");
            string first = Path.Combine(root, "설계"), second = Path.Combine(root, "견적");
            Directory.CreateDirectory(first);
            Directory.CreateDirectory(second);
            string a = Path.Combine(first, "보고서.txt"), b = Path.Combine(second, "보고서.txt");
            File.WriteAllText(a, "첫 번째 원본");
            File.WriteAllText(b, "두 번째 원본");
            using (var basket = new FileBasket())
            {
                basket.AddFiles(new[] { a, first });
                basket.AddFiles(new[] { a, b });
                string[] paths = basket.AllPaths();
                var drop = FileBasket.CreateFileDrop(paths);
                Check("바구니: 다른 폴더·같은 이름 모두 담고 같은 경로와 폴더는 제외",
                    paths.SequenceEqual(new[] { a, b }) && drop.GetFileDropList().Cast<string>().SequenceEqual(paths), "");
                Check("바구니: 복사 효과만 지정하고 원본 유지",
                    ((MemoryStream)drop.GetData("Preferred DropEffect")).ToArray()[0] == 1 &&
                    File.ReadAllText(a) == "첫 번째 원본" && File.ReadAllText(b) == "두 번째 원본", "");
                basket.Location = new Point(-2000, -2000);
                basket.StartPosition = FormStartPosition.Manual;
                basket.Show();
                Pump(200);
                Shot(basket, "file_basket");
            }

            string zip = Path.Combine(root, "자료.zip");
            CtxZip(zip, "same.txt", "SAME.txt", "ok.txt", "same.txt/sub.txt");
            string existing = Path.Combine(root, "자료");
            File.WriteAllText(existing, "기존 항목");
            ZipWork.Conflicts seen = null;
            var declined = ZipWork.Extract(new[] { zip }, root, () => false, (x, y, z) => { },
                conflicts => { seen = conflicts; return false; });
            Check("압축 충돌: 목적지와 압축 내부 충돌을 풀기 전에 알리고 취소하면 쓰지 않음",
                seen != null && seen.Count == 3 && declined.Cancelled && declined.Made.Count == 0 &&
                !Directory.Exists(Path.Combine(root, "자료 (2)")) && File.ReadAllText(existing) == "기존 항목", "");
            if (seen != null)
            {
                using (var dialog = new ZipConflictDialog(seen, "겹친 항목은 새 이름으로 풀거나 건너뛰어요."))
                {
                    dialog.Location = new Point(-2000, -2000);
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Show();
                    Pump(150);
                    Shot(dialog, "zip_conflicts");
                }
            }
            var accepted = ZipWork.Extract(new[] { zip }, root, () => false, (x, y, z) => { }, conflicts => true);
            Check("압축 충돌: 계속하면 (2) 폴더와 파일이 생기고 기존 항목 유지",
                accepted.Error == null && accepted.Made.Count == 1 && File.ReadAllText(existing) == "기존 항목" &&
                File.Exists(Path.Combine(root, "자료 (2)", "SAME (2).txt")), accepted.Error ?? "");
            File.WriteAllText(Path.Combine(second, "same.txt"), "선택 풀기 기존 파일");
            using (var browser = new ZipBrowser(zip, root))
            {
                int skipped;
                string error;
                string[] made = browser.ExtractTo(new List<string> { "same.txt", "ok.txt", "same.txt/" }, second, false, out skipped, out error);
                Check("골라서 풀기: 기존 파일, 대소문자 중복, 파일 아래 폴더를 건너뜀",
                    error == null && skipped == 3 && made.SequenceEqual(new[] { Path.Combine(second, "ok.txt") }) &&
                    File.ReadAllText(Path.Combine(second, "same.txt")) == "선택 풀기 기존 파일", error ?? "");
            }
        }

        private static void ZipLogic()
        {
            FileBasketAndConflicts();
            string src = Path.Combine(work, "원본"), data = Path.Combine(src, "자료 & 도면");
            Directory.CreateDirectory(Path.Combine(data, "하위")); Directory.CreateDirectory(Path.Combine(data, "빈 폴더"));
            string memo = Path.Combine(src, "보고서.txt");
            File.WriteAllText(memo, "한글 내용 123");
            File.WriteAllText(Path.Combine(data, "하위", "도면.txt"), "도면");
            File.SetLastWriteTime(memo, new DateTime(2025, 3, 4, 5, 6, 8));

            ZipResult one = Pack(new[] { memo }, src);
            Check("파일 하나 압축 → 이름.zip", one.Error == null && one.Made.Count == 1 && Path.GetFileName(one.Made[0]) == "보고서.zip" && Temps(src).Length == 0, one.Error ?? one.Made.FirstOrDefault());
            byte[] before = File.ReadAllBytes(one.Made[0]);
            ZipResult two = Pack(new[] { memo }, src);
            Check("같은 이름이 있으면 (2) · 먼저 것은 그대로", two.Made.Count == 1 && Path.GetFileName(two.Made[0]) == "보고서 (2).zip" && File.ReadAllBytes(one.Made[0]).SequenceEqual(before), two.Made.FirstOrDefault());
            ZipResult many = Pack(new[] { memo, data }, src);
            ZipListing listing = ZipPeek.Read(many.Made[0], null);
            string names = String.Join(" | ", listing.Entries.Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal));
            Check("여러 개 → 지금 폴더 이름.zip · 한글 이름·하위·빈 폴더 담김", Path.GetFileName(many.Made[0]) == "원본.zip" && listing.Entries.Any(e => e.Name == "자료 & 도면/하위/도면.txt") && listing.Entries.Any(e => e.Name == "자료 & 도면/빈 폴더/") && listing.Entries.Any(e => e.Name == "보고서.txt"), names);

            ZipResult open = Unpack(many.Made[0], src);
            string made = open.Made.FirstOrDefault() ?? "";
            Check("압축 풀기 → 압축 이름의 새 폴더", open.Error == null && Path.GetFileName(made) == "원본", open.Error ?? made);
            Check("푼 내용·날짜가 원본과 같음", File.ReadAllText(Path.Combine(made, "보고서.txt")) == "한글 내용 123" && File.ReadAllText(Path.Combine(made, "자료 & 도면", "하위", "도면.txt")) == "도면" && Directory.Exists(Path.Combine(made, "자료 & 도면", "빈 폴더")) && Math.Abs((File.GetLastWriteTime(Path.Combine(made, "보고서.txt")) - new DateTime(2025, 3, 4, 5, 6, 8)).TotalSeconds) <= 2, "");
            File.WriteAllText(Path.Combine(made, "보고서.txt"), "내가 고친 것");
            ZipResult again = Unpack(many.Made[0], src);
            Check("한 번 더 풀면 다른 새 폴더 · 고친 파일 안 덮음", again.Made.Count == 1 && again.Made[0] != made && File.ReadAllText(Path.Combine(made, "보고서.txt")) == "내가 고친 것" && Temps(src).Length == 0, again.Made.FirstOrDefault());

            // zip slip
            string trap = Path.Combine(work, "함정", "안"); Directory.CreateDirectory(trap);
            string evil = Path.Combine(trap, "evil.zip");
            CtxZip(evil, "../밖1.txt", "..\\밖2.txt", "a/../../밖3.txt", "/밖4.txt", "C:/밖5.txt", "\\\\server\\share\\밖6.txt", ".. /밖7.txt", "NUL", "con.txt", "ok.txt:숨은", "ok.txt", "ok.txt", "정상/..파일.txt");
            ZipResult slip = Unpack(evil, trap);
            string into = slip.Made.FirstOrDefault() ?? "";
            string[] all = Directory.GetFiles(Path.Combine(work, "함정"), "*", SearchOption.AllDirectories).Select(f => f.Substring(Path.Combine(work, "함정").Length + 1)).OrderBy(f => f, StringComparer.Ordinal).ToArray();
            Check("zip slip: 폴더 밖·장치 이름 10개 안 풂 · 정상 것만", slip.Error == null && slip.Skipped == 10 && all.Length == 4 && all.All(f => f == "안\\evil.zip" || f.StartsWith("안\\evil\\")) && !File.Exists("C:\\밖5.txt"), "건너뜀=" + slip.Skipped + " · " + String.Join(" | ", all) + " " + slip.Error);
            Check("압축 안의 같은 이름 두 개 → (2)", File.Exists(Path.Combine(into, "ok.txt")) && File.Exists(Path.Combine(into, "ok (2).txt")), "");

            // 취소
            string stopDir = Path.Combine(work, "취소"); Directory.CreateDirectory(stopDir);
            string big = Path.Combine(stopDir, "큰것.bin"); File.WriteAllBytes(big, new byte[3 * 1024 * 1024]);
            bool stop = false;
            ZipResult c = ZipWork.Compress(new[] { big }, stopDir, () => stop, (a, b, n) => { if (a > 0) stop = true; });
            Check("압축 중 취소 → zip·임시 파일 안 남음", c.Cancelled && c.Made.Count == 0 && Directory.GetFiles(stopDir).Length == 1 && Temps(stopDir).Length == 0, "남은 것=" + Directory.GetFileSystemEntries(stopDir).Length);
            string bigZip = Pack(new[] { big }, stopDir).Made[0];
            stop = false;
            ZipResult x = ZipWork.Extract(new[] { bigZip }, stopDir, () => stop, (a, b, n) => { if (a > 0) stop = true; });
            Check("풀기 중 취소 → 새 폴더·임시 폴더 안 남음", x.Cancelled && x.Made.Count == 0 && Directory.GetDirectories(stopDir).Length == 0, "폴더=" + Directory.GetDirectories(stopDir).Length);

            // 잠긴 파일 · 깨진 zip · 암호
            using (new FileStream(big, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                int had = Directory.GetFiles(stopDir).Length;
                ZipResult locked = Pack(new[] { big }, stopDir);
                Check("다른 프로그램이 잠근 파일 → 만들지 않고 이유 알림", locked.Error != null && locked.Made.Count == 0 && Directory.GetFiles(stopDir).Length == had && Temps(stopDir).Length == 0, (locked.Error ?? "").Replace("\n", " "));
            }
            string broken = Path.Combine(stopDir, "깨짐.zip"); File.WriteAllText(broken, "PK 아님");
            ZipResult br = Unpack(broken, stopDir);
            Check("깨진 zip → 안내만, 폴더 안 생김", br.Error != null && br.Made.Count == 0 && Directory.GetDirectories(stopDir).Length == 0, (br.Error ?? "").Replace("\n", " "));
            string secret = Path.Combine(stopDir, "암호.zip"); CtxZip(secret, "a.txt");
            byte[] raw = File.ReadAllBytes(secret);
            for (int i = 0; i + 10 < raw.Length; i++)
                if (raw[i] == 'P' && raw[i + 1] == 'K' && raw[i + 2] == 1 && raw[i + 3] == 2) raw[i + 8] |= 1;
            File.WriteAllBytes(secret, raw);
            ZipResult en = Unpack(secret, stopDir);
            Check("암호 압축 → 안 풀고 알림", en.Error != null && en.Error.Contains("암호") && Directory.GetDirectories(stopDir).Length == 0, (en.Error ?? "").Replace("\n", " "));

            // 받은 파일 표시 이어 주기
            string web = Pack(new[] { memo }, stopDir).Made[0];
            DownloadSelfTest.Mark(web, DownloadSelfTest.WebZone);
            ZipResult w = Unpack(web, stopDir);
            string zone = w.Made.Count == 1 ? RecentDownload.ReadZone(Path.Combine(w.Made[0], "보고서.txt")) : null;
            Check("인터넷에서 받은 zip → 푼 파일에도 받은 표시(ZoneId=3)", zone != null && zone.Contains("ZoneId=3"), (zone ?? "표시 없음").Replace("\r\n", " "));

            // 정션(바로 연결 폴더)은 따라가지 않음
            string loop = Path.Combine(work, "연결"); Directory.CreateDirectory(Path.Combine(loop, "진짜"));
            File.WriteAllText(Path.Combine(loop, "진짜", "f.txt"), "x");
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + Path.Combine(loop, "진짜", "도돌이") + "\" \"" + loop + "\"") { CreateNoWindow = true, UseShellExecute = false })) p.WaitForExit(10000);
            ZipResult j = Pack(new[] { Path.Combine(loop, "진짜") }, loop);
            Check("정션은 안 따라감(끝없이 도는 것 방지)", j.Error == null && j.Links == 1 && ZipPeek.Read(j.Made[0], null).Files == 1, "링크=" + j.Links + " " + j.Error);
            Directory.Delete(Path.Combine(loop, "진짜", "도돌이"));
        }

        private static string Visible(ContextMenuStrip menu)
        {
            var parts = new List<string>();
            foreach (ToolStripItem i in menu.Items) if (i.Available) parts.Add(i is ToolStripSeparator ? "|" : i.Text + (i.Enabled ? "" : "(흐림)"));
            return String.Join(" / ", parts);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EndMenu();

        private static void CtxMenu()
        {
            ZipLogic();
            string folder = Path.Combine(work, "메뉴"), other = Path.Combine(work, "옆");
            Directory.CreateDirectory(Path.Combine(folder, "가폴더")); Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(folder, "나메모.txt"), "x");
            File.WriteAllText(Path.Combine(folder, "다메모.txt"), "y");
            CtxZip(Path.Combine(folder, "라압축.zip"), "a.txt");
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder, "pane1=0\t" + other);
            using (var form = Open())
            {
                var rows = form.TestPane(0).Current.TestRows;
                var list = (ListView)typeof(FileRows).GetField("list", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(rows);
                WaitFor(() => list.Items.Count == 4, 8000);
                ContextMenuStrip menu = rows.TestMenu;
                Action<Func<ListViewItem, bool>> open = which =>
                {
                    foreach (ListViewItem i in list.Items) i.Selected = which(i);
                    menu.Show(new Point(40, 40)); Pump(150);
                };
                var cases = new[] {
                    new KeyValuePair<string, Func<ListViewItem, bool>>("파일", i => i.Text.StartsWith("나")),
                    new KeyValuePair<string, Func<ListViewItem, bool>>("폴더", i => i.Text.StartsWith("가")),
                    new KeyValuePair<string, Func<ListViewItem, bool>>("빈곳", i => false),
                    new KeyValuePair<string, Func<ListViewItem, bool>>("여러개", i => i.Text.Contains("메모")),
                    new KeyValuePair<string, Func<ListViewItem, bool>>("zip", i => i.Text.StartsWith("라")) };
                var seen = new Dictionary<string, string>();
                foreach (var one in cases)
                {
                    foreach (ListViewItem i in list.Items) i.Selected = one.Value(i);
                    Pump(100);
                    var t = Stopwatch.StartNew();
                    menu.Show(new Point(40, 40));
                    long ms = t.ElapsedMilliseconds;
                    Pump(150);
                    seen[one.Key] = Visible(menu);
                    Note("메뉴[" + one.Key + "] " + ms + "ms · " + seen[one.Key]);
                    var shownItems = menu.Items.Cast<ToolStripItem>().Where(i => i.Available).ToList();
                    bool tidy = !(shownItems.First() is ToolStripSeparator) && !(shownItems.Last() is ToolStripSeparator) && !shownItems.Skip(1).Where((i, n) => i is ToolStripSeparator && shownItems[n] is ToolStripSeparator).Any();
                    Check(one.Key + ": 구분선이 겹치거나 끝에 남지 않음", tidy, "");
                    string[] noTip = shownItems.Where(i => !(i is ToolStripSeparator) && String.IsNullOrEmpty(i.ToolTipText)).Select(i => i.Text).ToArray();
                    Check(one.Key + ": 모든 항목에 마우스 올림 설명", noTip.Length == 0, String.Join(", ", noTip));
                    Shot(menu, "ctx_" + one.Key);
                    menu.Close();
                }
                Func<string, string[], bool> order = (kind, wanted) =>
                {
                    int at = -1;
                    foreach (string w2 in wanted) { int next = seen[kind].IndexOf(w2, StringComparison.Ordinal); if (next <= at) return false; at = next; }
                    return true;
                };
                Check("파일 순서: 열기 → 잘라내기·복사·붙여넣기·경로 → 압축 → 이름·삭제 → 새로 만들기 → 속성 → Windows", order("파일", new[] { "열기", "다른 프로그램으로 열기", "|", "잘라내기", "복사 (Ctrl+C)", "붙여넣기", "경로·이름 복사", "압축하기", "이름 바꾸기", "휴지통", "새로 만들기", "속성", "Windows 메뉴" }), seen["파일"]);
                Check("폴더 순서: 열기 → 새 탭 → 터미널 → … → 즐겨찾기 → 속성", order("폴더", new[] { "열기", "폴더를 새 탭", "터미널", "잘라내기", "압축하기", "이름 바꾸기", "새로 만들기", "즐겨찾기에 추가", "속성" }), seen["폴더"]);
                Check("빈 곳: 쓸 수 없는 항목(열기·잘라내기·압축·삭제)은 숨김", !seen["빈곳"].Split(new[] { " / " }, StringSplitOptions.None).Any(p2 => p2.StartsWith("열기") || p2.StartsWith("잘라내기") || p2.StartsWith("압축") || p2.StartsWith("휴지통") || p2.StartsWith("이름")) && order("빈곳", new[] { "터미널", "붙여넣기", "경로·이름 복사", "새로 만들기", "새로 고침", "속성", "Windows 메뉴" }), seen["빈곳"]);
                Check("여러 개: 압축하기·이름 한꺼번에 · 하나짜리 항목 숨김", seen["여러개"].Contains("압축하기") && seen["여러개"].Contains("이름 한꺼번에") && !seen["여러개"].Contains("이름 바꾸기 (F2)") && !seen["여러개"].Contains("다른 프로그램") && !seen["여러개"].Contains("압축 풀기"), seen["여러개"]);
                Check("파일 바구니: 파일 메뉴에서 담기, 빈 곳에서도 다시 열기",
                    seen["파일"].Contains("파일 바구니에 담기") && !seen["폴더"].Contains("파일 바구니에 담기") &&
                    seen["빈곳"].Contains("파일 바구니 열기") && !seen["빈곳"].Contains("파일 바구니에 담기"), "");
                Check("zip: 압축 풀기·내용 보기 있음 / 보통 파일엔 없음", order("zip", new[] { "압축하기", "압축 풀기", "압축 파일 내용 보기" }) && !seen["파일"].Contains("압축 풀기"), seen["zip"]);
                Check("'다른 칸으로 복사'·'다른 칸으로 이동' 두 항목이 메뉴에 없음", !menu.Items.Cast<ToolStripItem>().Any(i => i.Text.StartsWith("다른 칸으로") || (i.Name ?? "").StartsWith("다른 칸으로")) && !seen.Values.Any(v => v.Contains("다른 칸으로")), "");
                var create = (ToolStripMenuItem)menu.Items.Cast<ToolStripItem>().First(i => i.Name == "새로 만들기");
                Check("새로 만들기에 '폴더'가 맨 위", create.DropDownItems[0].Text == "폴더" && create.DropDownItems.Count == 4, String.Join(", ", create.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text)));
                var item = new Func<string, ToolStripItem>(name => menu.Items.Cast<ToolStripItem>().First(i => i.Name == name));
                var notices = new List<string>();
                var realNotice = FileRows.ZipNotice;
                FileRows.ZipNotice = (o, text, title) => notices.Add(title + ": " + text);

                // 메뉴로 압축 → 풀기
                open(i => i.Text.StartsWith("나")); item("압축하기 (zip)").PerformClick(); menu.Close();
                bool packed = WaitFor(() => rows.LastZipJob.Result != null, 10000);
                Check("메뉴 '압축하기' 누르면 zip 생김", packed && File.Exists(Path.Combine(folder, "나메모.zip")) && notices.Count == 0, String.Join(" ", notices));
                WaitFor(() => list.Items.Count == 5, 5000);
                open(i => i.Text.StartsWith("나메모") && ((string)i.Tag).EndsWith(".zip")); item("압축 풀기 (새 폴더에)").PerformClick(); menu.Close();
                bool unpacked = WaitFor(() => rows.LastZipJob.Result != null, 10000);
                Check("메뉴 '압축 풀기' 누르면 새 폴더에 풂", unpacked && File.Exists(Path.Combine(folder, "나메모", "나메모.txt")) && notices.Count == 0, String.Join(" ", notices));

                // 큰 압축: 화면 안 멈춤 · 진행 창 · 취소
                string big = Path.Combine(folder, "큰파일.bin");
                var bytes = new byte[40 * 1024 * 1024]; new Random(1).NextBytes(bytes); File.WriteAllBytes(big, bytes);
                WaitFor(() => list.Items.Cast<ListViewItem>().Any(i => i.Text.StartsWith("큰파일")), 8000);
                var realHook = SlowTest.Hook;
                SlowTest.Hook = (stage, p) => { if (stage == "zip") System.Threading.Thread.Sleep(30); };
                open(i => i.Text.StartsWith("큰파일")); item("압축하기 (zip)").PerformClick(); menu.Close();
                ZipProgressForm job = rows.LastZipJob;
                bool appeared = WaitFor(() => job.Visible, 3000);
                long worst = Ping(form, () => job.Result != null, 1500);
                Check("큰 압축: 진행 창이 뜨고 화면이 안 멈춤(답 늦음 300ms 미만)", appeared && job.Result == null && worst < 300, "보임=" + appeared + " · " + worst + "ms");
                Shot(job, "ctx_progress");
                job.Controls.OfType<RoundedButton>().First().PerformClick();
                bool stopped = WaitFor(() => job.Result != null, 8000);
                SlowTest.Hook = realHook;
                Pump(300);
                Check("진행 창 [취소] → zip·임시 파일 안 남음", stopped && job.Result.Cancelled && !File.Exists(Path.Combine(folder, "큰파일.zip")) && Temps(folder).Length == 0, "");
                FileRows.ZipNotice = realNotice;

                // 바로 가기 · 터미널
                string link = ShellExtras.CreateShortcut(Path.Combine(folder, "나메모.txt"), folder);
                string link2 = ShellExtras.CreateShortcut(Path.Combine(folder, "나메모.txt"), folder);
                Check("바로 가기 만들기: 대상이 맞고 두 번째는 (2)", String.Equals(BrokenLinks.ReadTarget(link), Path.Combine(folder, "나메모.txt"), StringComparison.OrdinalIgnoreCase) && link2.EndsWith("(2).lnk"), Path.GetFileName(link) + " → " + BrokenLinks.ReadTarget(link));
                var started = new List<ProcessStartInfo>();
                var realLaunch = ShellExtras.Launch;
                ShellExtras.Launch = i => started.Add(i);
                open(i => i.Text.StartsWith("가")); item("터미널에서 열기").PerformClick(); menu.Close();
                ShellExtras.Launch = realLaunch;
                Check("터미널에서 열기: 그 폴더를 '시작 폴더'로, 명령줄 글 없음(실제 실행은 안 함)", started.Count == 1 && started[0].WorkingDirectory == Path.Combine(folder, "가폴더") && started[0].Arguments == "" && Path.IsPathRooted(started[0].FileName), started.Count == 1 ? started[0].FileName : "0번");

                // Windows 메뉴: 만들기만(띄우지 않음) + 'link' 실행
                string a = Path.Combine(folder, "다메모.txt");
                foreach (var one in new[] { new KeyValuePair<string, string[]>("파일", new[] { a }), new KeyValuePair<string, string[]>("여러 개", new[] { a, Path.Combine(folder, "나메모.txt") }), new KeyValuePair<string, string[]>("빈 곳", new string[0]) })
                    using (ShellMenu shell = ShellMenu.Create(form.Handle, one.Value, folder))
                        Check("Windows 메뉴 만들기(" + one.Key + ")", shell != null && shell.Count > 0, shell == null ? "못 만듦" : shell.Count + "줄");
                int links = Directory.GetFiles(folder, "*.lnk").Length;
                using (ShellMenu shell = ShellMenu.Create(form.Handle, new[] { a }, folder))
                    if (shell != null) shell.TestVerb(form.Handle, "link", folder);
                Check("Windows 메뉴의 실행이 실제로 동작('바로 가기 만들기')", WaitFor(() => Directory.GetFiles(folder, "*.lnk").Length == links + 1, 5000), (Directory.GetFiles(folder, "*.lnk").Length - links) + "개 생김");
                // 실제로 띄웠다가 0.8초 뒤 닫기(숨은 화면): 창에 걸어 둔 알림 연결이 풀리고 칸칸이 계속 움직이는지
                using (ShellMenu shell = ShellMenu.Create(form.Handle, new[] { a }, folder))
                {
                    var closer = new Timer { Interval = 800 };
                    closer.Tick += delegate { closer.Stop(); EndMenu(); };
                    closer.Start();
                    var t2 = Stopwatch.StartNew();
                    shell.Show(form, new Point(50, 50), folder);
                    closer.Dispose();
                    long shownMs = t2.ElapsedMilliseconds;
                    bool answered = false;
                    form.BeginInvoke((MethodInvoker)delegate { answered = true; });
                    Check("Windows 메뉴를 띄웠다 닫아도 칸칸이 계속 움직임", WaitFor(() => answered, 3000), "떠 있던 시간 " + shownMs + "ms");
                }
                form.Close();
            }
            // 스킨마다 글자가 보이는지(메뉴를 실제로 그려서 대비)
            SkinPalette saved = ExplorerTheme.Palette;
            ToolStripRenderer keep = ToolStripManager.Renderer;
            var weak = new List<string>();
            double worstAll = 99;
            for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
            {
                ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset });
                ToolStripManager.Renderer = new ExplorerMenuRenderer();
                using (var menu = MainForm.CreateSkinMenu())
                {
                    foreach (string text in new[] { "터미널에서 열기", "압축하기 (zip)", "압축 풀기 (새 폴더에)", "바로 가기 만들기", "즐겨찾기에 추가", "Windows 메뉴 더 보기…" }) menu.Items.Add(text);
                    menu.Show(new Point(40, 40)); Application.DoEvents();
                    foreach (ToolStripItem i in menu.Items)
                    {
                        double c = DrawnContrast(menu, i);
                        worstAll = Math.Min(worstAll, c);
                        if (c < 4.5) weak.Add(SkinSettings.Presets[preset] + " " + i.Text + " " + c.ToString("0.0"));
                    }
                    if (preset == 0 || SkinSettings.Presets[preset].Contains("밤") || SkinSettings.Presets[preset].Contains("다크")) Shot(menu, "ctx_skin_" + preset);
                    menu.Close();
                }
            }
            ExplorerTheme.Palette = saved; ToolStripManager.Renderer = keep;
            Check("스킨 " + SkinSettings.Presets.Length + "개 모두 새 항목 글자가 보임(대비 4.5 이상)", weak.Count == 0, "가장 낮음 " + worstAll.ToString("0.0") + (weak.Count > 0 ? " · " + String.Join(" / ", weak.Take(6)) : ""));
        }
    }
}
#endif
