#if KANKAN_TESTS
// 870 형식별 미리보기 점검: KANKAN_TEST_IDEAS_PART=formats870
// 시험 파일은 점검 폴더(임시)에만 만들고, 같은 파일을 로컬 · 공유 폴더(\\localhost\…) · G: 시험 폴더에서 차례로 미리본다.
// KANKAN_TEST_SAMPLES = 진짜 견본(hwp·pdf·mp4·xlsx)을 복사해 둔 임시 폴더 · KANKAN_TEST_NETDIR = 점검 폴더를 가리키는 공유 경로
// KANKAN_TEST_GDIR = G: 드라이브 안 시험용 임시 폴더(없으면 G: 칸은 '시험 안 함')
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void MakeFormatFiles(string dir)
        {
            Directory.CreateDirectory(dir);
            Func<string, string> at = n => Path.Combine(dir, n);
            string samples = Environment.GetEnvironmentVariable("KANKAN_TEST_SAMPLES") ?? "";
            foreach (string name in new[] { "real.hwp", "real.hwpx", "real.pdf", "real.mp4", "real.xlsx" })
                if (File.Exists(Path.Combine(samples, name))) File.Copy(Path.Combine(samples, name), at(name), true);
            MakeHwp(at("fake.hwp"), "ZEBRA-870 한글 본문", 1);
            MakeZip(at("doc.hwpx"), "Contents/section0.xml", HwpxSection);
            MakeZip(at("doc.docx"), "[Content_Types].xml", "<Types/>", "word/document.xml", "<w:document xmlns:w=\"w\"><w:body><w:p><w:r><w:t>ZEBRA-870 워드 본문</w:t></w:r></w:p></w:body></w:document>");
            MakeZip(at("doc.pptx"), "[Content_Types].xml", "<Types/>", "ppt/slides/slide1.xml", "<p:sld xmlns:p=\"p\" xmlns:a=\"a\"><p:cSld><p:spTree><p:sp><p:txBody><a:p><a:r><a:t>ZEBRA-870 슬라이드</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>");
            using (var bmp = new Bitmap(320, 200))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { g.Clear(Color.SteelBlue); g.FillEllipse(Brushes.Gold, 60, 40, 200, 120); }
                bmp.Save(at("pic.png"), ImageFormat.Png);
                bmp.Save(at("pic.jpg"), ImageFormat.Jpeg);
            }
            File.WriteAllText(at("note.txt"), "ZEBRA-870 글 파일\r\n둘째 줄", new UTF8Encoding(true));
            MakeZip(at("pack.zip"), "안쪽/첫.txt", "하나", "그림.png", "x", "문서.hwp", "x");
        }

        private sealed class FormatResult { public string Name; public bool Ok; public long Ms; public string What; }

        private static FormatResult PreviewOne(string path, int limitMs)
        {
            var r = new FormatResult { Name = Path.GetFileName(path) };
            using (var form = new Form())
            {
                Offscreen(form, 420, 560);
                var panel = new PreviewPanel { Dock = DockStyle.Fill };
                form.Controls.Add(panel);
                form.Show();
                var details = (Label)Field(panel, "details");
                var picture = (Control)Field(panel, "picture");
                var text = (Control)Field(panel, "text");
                var docHost = (Control)Field(panel, "docHost");
                var watch = Stopwatch.StartNew();
                panel.ShowFiles(new[] { path });
                Func<bool> settled = () => !panel.TestLoadingVisible && !details.Text.Contains("불러오는 중") && !details.Text.Contains("여는 중")
                    && (picture.Visible || text.Visible || panel.TestMediaVisible || docHost.Visible);
                bool done = WaitFor(settled, limitMs);
                r.Ms = watch.ElapsedMilliseconds;
                // 한글 쪽 그림(rhwp)이 도는 중이면 끝날 때까지 조금 더 기다려 본다(그동안 글은 이미 보임)
                if (done && (path.EndsWith(".hwp") || path.EndsWith(".hwpx")))
                    WaitFor(() => !details.Text.Contains("쪽 그림 만드는 중") && !((Control)Field(panel, "pdfNavigation")).Text.Contains("만드는 중"), 50000);
                if (done) WaitFor(() => !details.Text.Contains("내려받는 중") && !details.Text.Contains("받는 중"), 20000);
                Pump(200);
                string shown = picture.Visible ? "그림" : panel.TestZipListVisible ? "아이콘 표(" + panel.TestZipListIcons + ")" : text.Visible ? "글" : panel.TestMediaVisible ? "미디어" : docHost.Visible ? "Windows 화면" : "없음";
                string firstLines = String.Join(" / ", details.Text.Replace("\r", "").Split('\n').Skip(1).Take(2).ToArray());
                string body = text.Visible ? text.Text.Replace("\r", "").Replace("\n", " ") : "";
                if (body.Length > 60) body = body.Substring(0, 60);
                r.Ok = done;
                r.What = (done ? shown : "로딩에서 안 끝남(" + (panel.TestLoadingVisible ? "로딩 화면 그대로" : details.Text.Replace("\n", " / ")) + ")") + " · " + firstLines + (body.Length > 0 ? " · 본문: " + body : "");
                Shot(form, "fmt_" + Path.GetFileNameWithoutExtension(path) + "_" + Path.GetExtension(path).TrimStart('.') + "_" + (path.StartsWith(@"\\") ? "net" : path.Substring(0, 1)));
                panel.Dispose();
            }
            return r;
        }

        // 871: 압축 풀기 이름 겹침 — 확인 창 4가지 선택 + 항상 적용, 고른 방법대로 풀리는지(모두 점검 폴더 안에서만)
        private static void Clash871Test()
        {
            string root = Path.Combine(work, "겹침871");
            Directory.CreateDirectory(root);
            string zip = Path.Combine(root, "자료.zip");
            MakeZip(zip, "큰.bin", "새 내용", "둘.txt", "둘");
            Func<string, string> fresh = name => { string d = Path.Combine(root, name); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); File.Copy(zip, Path.Combine(d, "자료.zip")); Directory.CreateDirectory(Path.Combine(d, "자료")); File.WriteAllText(Path.Combine(d, "자료", "큰.bin"), "원래 내용"); return d; };
            int saved = ZipWork.Remembered;
            try
            {
                ZipWork.Remembered = -1;
                // ① 창: 기본 선택 = 자동 이름 바꿔 풀기 · 항상 적용 꺼짐 · '항상 건너뛰기'를 고르면 항상 적용이 켜짐
                var probe = new ZipWork.Conflicts(); probe.Add("자료.zip → 자료 (2)");
                using (var dialog = new ZipConflictDialog(probe, ""))
                {
                    Offscreen(dialog, 585, 430); dialog.Show(); Pump(200);
                    var radios = AllUnder(dialog).OfType<RadioButton>().ToList();
                    bool four = radios.Count == 4 && radios[0].Text.StartsWith("자동 이름 바꿔 풀기") && radios[1].Text.StartsWith("이번만 건너뛰기") && radios[2].Text.StartsWith("항상 건너뛰기") && radios[3].Text.StartsWith("항상 덮어쓰기");
                    bool box = AllUnder(dialog).OfType<CheckBox>().Any(c => c.Text.StartsWith("항상 적용"));
                    Check("C1 확인 창에 4가지 선택 + '항상 적용' 체크칸", four && box, String.Join(" | ", radios.Select(r => r.Text.Split('—')[0].Trim()).ToArray()));
                    Check("C2 기본 선택은 '자동 이름 바꿔 풀기', 항상 적용은 꺼짐", dialog.Choice == ZipClash.Rename && !dialog.Remember, dialog.Choice + " · " + dialog.Remember);
                    Shot(dialog, "clash871_dialog");
                    radios[2].Checked = true;
                    Check("C3 '항상 건너뛰기'를 고르면 항상 적용이 같이 켜짐", dialog.Remember, "");
                }
                Func<ZipClash, string, ZipResult> run = (choice, dir) => ZipWork.Extract(new[] { Path.Combine(dir, "자료.zip") }, dir, () => false, (a, b, c) => { }, c => { c.Choice = choice; return true; });
                string d1 = fresh("이름"); ZipResult r1 = run(ZipClash.Rename, d1);
                Check("C4 이름 바꿔 풀기 → '자료 (2)' 새 폴더 · 기존 파일 그대로", r1.Error == null && File.Exists(Path.Combine(d1, "자료 (2)", "큰.bin")) && File.ReadAllText(Path.Combine(d1, "자료", "큰.bin")) == "원래 내용", r1.Error ?? "");
                string d2 = fresh("건너뛰기"); ZipResult r2 = run(ZipClash.SkipOnce, d2);
                Check("C5 건너뛰기 → 같은 폴더에 합쳐 풀고 겹친 큰.bin은 그대로 · 둘.txt만 새로", r2.Error == null && r2.Clashed == 1 && File.ReadAllText(Path.Combine(d2, "자료", "큰.bin")) == "원래 내용" && File.Exists(Path.Combine(d2, "자료", "둘.txt")) && !Directory.Exists(Path.Combine(d2, "자료 (2)")), "겹침=" + r2.Clashed + " " + r2.Error);
                string d3 = fresh("덮어쓰기"); ZipResult r3 = run(ZipClash.Overwrite, d3);
                Check("C6 덮어쓰기 → 겹친 큰.bin이 압축 안의 것으로 바뀜", r3.Error == null && r3.Replaced == 1 && File.ReadAllText(Path.Combine(d3, "자료", "큰.bin")) == "새 내용", "덮어씀=" + r3.Replaced + " " + r3.Error);
                Check("C7 점검 폴더 밖에 임시 파일·폴더 안 남음", Directory.GetDirectories(root, "~kk*", SearchOption.AllDirectories).Length == 0, "");
                // ② 항상 적용: 기억한 방법이 있으면 창 없이 그대로
                int asked = 0;
                ZipConflictDialog.TestAnswer = d => { asked++; return DialogResult.OK; };
                ZipWork.Remembered = (int)ZipClash.Skip;
                var c8 = new ZipWork.Conflicts(); c8.Add("x");
                bool went = FileRows.ConfirmZipConflicts(null, c8, "");
                Check("C8 '항상 건너뛰기'를 기억하면 창 없이 건너뛰기", went && asked == 0 && c8.Choice == ZipClash.Skip, asked + " · " + c8.Choice);
                ZipWork.Remembered = -1;
                ZipConflictDialog.TestAnswer = d => { asked++; d.TestPick(ZipClash.Overwrite, true); return DialogResult.OK; };
                var c9 = new ZipWork.Conflicts(); c9.Add("x");
                FileRows.ConfirmZipConflicts(null, c9, "");
                Check("C9 창에서 '항상 덮어쓰기'+항상 적용 → 다음부터 기억", asked == 1 && c9.Choice == ZipClash.Overwrite && ZipWork.Remembered == (int)ZipClash.Overwrite, ZipWork.Remembered.ToString());
                // ③ 골라 풀기(압축 안 보기 창)도 같은 방법: 이름 바꿔 풀기 → '큰 (2).bin'
                string d4 = fresh("골라풀기");
                ZipWork.Remembered = -1;
                ZipConflictDialog.TestAnswer = d => DialogResult.OK;   // 기본(이름 바꿔 풀기) 그대로
                using (var window = new ZipBrowser(Path.Combine(d4, "자료.zip"), d4))
                {
                    Offscreen(window, 640, 460); window.Show();
                    WaitFor(() => window.Loaded, 5000);
                    window.StartExtract(new List<string> { "큰.bin", "둘.txt" }, Path.Combine(d4, "자료"), true);
                    WaitFor(() => !window.Extracting, 10000);
                    Pump(200);
                    Check("C10 골라 풀기도 이름 바꿔 풀기 → '큰 (2).bin' · 기존 그대로", File.Exists(Path.Combine(d4, "자료", "큰 (2).bin")) && File.ReadAllText(Path.Combine(d4, "자료", "큰.bin")) == "원래 내용", String.Join(",", Directory.GetFiles(Path.Combine(d4, "자료")).Select(Path.GetFileName).ToArray()));
                    window.Close();
                }
            }
            finally { ZipConflictDialog.TestAnswer = null; ZipWork.Remembered = saved; }
        }

        private static IEnumerable<Control> AllUnder(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (Control d in AllUnder(c)) yield return d;
            }
        }

        // 실제 칸칸 창(화면 밖)에서 공유 폴더 · G: 폴더를 열고 파일을 골라 미리보기 칸에 무엇이 나오는지
        private static void Share870Test()
        {
            string local = Path.Combine(work, "형식");
            MakeFormatFiles(local);
            var places = new List<Tuple<string, string>> { Tuple.Create("로컬", local) };
            string net = Environment.GetEnvironmentVariable("KANKAN_TEST_NETDIR");
            if (!String.IsNullOrEmpty(net)) places.Add(Tuple.Create("공유 폴더", Path.Combine(net, "형식")));
            string g = Environment.GetEnvironmentVariable("KANKAN_TEST_GDIR");
            if (!String.IsNullOrEmpty(g)) { MakeFormatFiles(g); places.Add(Tuple.Create("G:", g)); }
            foreach (var place in places)
            {
                Session("layout=1", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + place.Item2);
                using (var form = Open())
                {
                    var preview = (PreviewPanel)Get(form, "preview");
                    var pane = form.TestPane(0);
                    WaitFor(() => pane.Current != null && pane.Current.Ready, 8000);
                    Pump(1500);
                    bool rows = pane.Current.TestRows != null && pane.Current.RowsVisible;
                    Note("E2E " + place.Item1 + " · 목록=" + (rows ? "칸칸 목록" : "Windows 보기") + " · 폴더=" + pane.Current.ParsingName);
                    foreach (string name in new[] { "real.hwp", "real.pdf", "pic.png", "note.txt", "doc.docx", "pack.zip" })
                    {
                        if (!File.Exists(Path.Combine(place.Item2, name))) continue;
                        string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
                        if (rows)
                        {
                            var list = (ListView)Get(pane.Current.TestRows, "list");
                            foreach (ListViewItem item in list.Items) item.Selected = String.Equals((string)item.Tag, Path.Combine(place.Item2, name), StringComparison.OrdinalIgnoreCase);
                        }
                        else
                            typeof(BrowserHost).GetMethod("SelectInWindowsView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(pane.Current, new object[] { new[] { Path.Combine(place.Item2, name) } });
                        var details = (Label)Get(preview, "details");
                        var picture = (Control)Get(preview, "picture");
                        var text = (Control)Get(preview, "text");
                        string[] picked = pane.Current.SelectedPaths();
                        bool done = WaitFor(() => !preview.TestLoadingVisible && details.Text.Contains(name) && !details.Text.Contains("불러오는 중") && (picture.Visible || text.Visible || preview.TestMediaVisible), 20000);
                        Pump(300);
                        Pump(1500);
                        bool listShown = AllUnder(preview).Any(c => c is ListView && c.Visible);
                        string what = (listShown ? "목록칸(아이콘) · " : "") + (picture.Visible ? "그림" : text.Visible ? "글" : preview.TestMediaVisible ? "미디어" : "없음");
                        string lines = details.Text.Replace("\r", "").Replace("\n", " / ");
                        Check("E2E " + place.Item1 + " " + name + " 고르면 미리보기가 뜸", done, "고른 경로=" + String.Join(",", picked) + " · " + what + " · " + lines);
                        Shot(form, "e2e_" + stem + ext.Replace(".", "_") + "_" + (place.Item1 == "로컬" ? "local" : place.Item1 == "G:" ? "g" : "net"));
                    }
                    form.Close();
                }
            }
        }

        private static void Formats870Test()
        {
            // rhwp.exe가 칸칸 옆에 있는 설치 상태 흉내(ps1이 시험 exe 옆에 복사해 둠)
            Note("rhwp: " + (PreviewPanel.RhwpExe() != null ? "있음" : "없음"));
            string local = Path.Combine(work, "형식");
            MakeFormatFiles(local);
            var places = new List<Tuple<string, string>> { Tuple.Create("로컬", local) };
            string net = Environment.GetEnvironmentVariable("KANKAN_TEST_NETDIR");
            if (!String.IsNullOrEmpty(net)) places.Add(Tuple.Create("공유 폴더", Path.Combine(net, "형식")));
            string g = Environment.GetEnvironmentVariable("KANKAN_TEST_GDIR");
            if (!String.IsNullOrEmpty(g)) { MakeFormatFiles(g); places.Add(Tuple.Create("G:", g)); }
            // '온라인 전용' 파일(열기만 · 바꾸지 않음): 원드라이브가 꺼져 있으면 어떻게 보이는지
            string realCloud = Environment.GetEnvironmentVariable("KANKAN_TEST_REALCLOUD");
            if (!String.IsNullOrEmpty(realCloud))
                foreach (string path in realCloud.Split('|').Where(File.Exists))
                {
                    FormatResult r = PreviewOne(path, 25000);
                    Note("FMT\t온라인 전용\t" + Path.GetExtension(path) + "\t" + (r.Ok ? "됨" : "안 됨") + "\t" + r.Ms + "ms\t" + r.What);
                }
            string[] order = { "real.hwp", "real.hwpx", "fake.hwp", "doc.hwpx", "real.pdf", "doc.docx", "real.xlsx", "doc.pptx", "pic.png", "pic.jpg", "note.txt", "pack.zip", "real.mp4" };
            foreach (var place in places)
                foreach (string name in order)
                {
                    string path = Path.Combine(place.Item2, name);
                    if (!File.Exists(path)) { Note("FMT " + place.Item1 + " " + name + " · 견본 없음"); continue; }
                    FormatResult r = PreviewOne(path, 25000);
                    Note("FMT\t" + place.Item1 + "\t" + name + "\t" + (r.Ok ? "됨" : "안 됨") + "\t" + r.Ms + "ms\t" + r.What);
                    Check(place.Item1 + " " + name + " 미리보기가 로딩에서 끝남", r.Ok, r.Ms + "ms · " + r.What);
                    if (name == "real.pdf" || name == "real.hwp" || name.StartsWith("pic."))
                        Check(place.Item1 + " " + name + " 그림으로 보임", r.What.StartsWith("그림"), r.What);
                    if (name == "pack.zip")
                        Check(place.Item1 + " zip 안 목록이 아이콘 표로 보임", r.What.StartsWith("아이콘 표(") && !r.What.StartsWith("아이콘 표(0)"), r.What);
                }
        }

        // 870: 읽기가 멈춘 것처럼 오래 걸리면 불러오기 카드가 '미리보기를 열 수 없어요 — 이유'로 바뀌는지
        // (KANKAN_TEST_EXTERNAL=점검 폴더 · KANKAN_TEST_READDELAY=20000 · KANKAN_TEST_LOADWATCH=4000 로 실행)
        private static void Watch870Test()
        {
            string dir = Path.Combine(work, "멈춤");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "big.pdf");
            File.WriteAllText(path, "%PDF-1.4\n" + new string('x', 2000), Encoding.ASCII);   // PDF는 카드가 바로 뜸
            using (var form = new Form())
            {
                Offscreen(form, 420, 560);
                var panel = new PreviewPanel { Dock = DockStyle.Fill };
                form.Controls.Add(panel);
                form.Show();
                var details = (Label)Field(panel, "details");
                var overlay = Field(panel, "loadingOverlay");
                int before = PreviewPanel.LoadingWatchFired;
                var watch = Stopwatch.StartNew();
                panel.ShowFiles(new[] { path });
                bool card = WaitFor(() => panel.TestLoadingVisible, 2000);
                Check("W1 느린 읽기 중 불러오기 카드가 뜸", card, "");
                bool staged = WaitFor(() => (Field(overlay, "stageText") as string ?? "").Contains("받는 중"), 3500);
                Check("W2 1.5초 넘으면 카드에 '받는 중' 단계 글", staged, Field(overlay, "stageText") as string);
                bool fired = WaitFor(() => !panel.TestLoadingVisible && details.Text.Contains("미리보기를 열 수 없어요"), 9000);
                Check("W3 제한 시간이 지나면 카드 대신 '미리보기를 열 수 없어요 — 이유'", fired && PreviewPanel.LoadingWatchFired > before, watch.ElapsedMilliseconds + "ms · " + details.Text.Replace("\n", " / "));
                Check("W4 이유가 쉬운 말로 붙음", details.Text.Contains(" — ") && details.Text.Contains("다시 고르면"), details.Text.Replace("\n", " / "));
                Check("W5 안내 글이 보임(글색≠바탕색)", details.Visible && details.ForeColor.ToArgb() != details.BackColor.ToArgb(), "글색=" + details.ForeColor + " 바탕=" + details.BackColor);
                Shot(form, "watch870");
                panel.Dispose();
            }
            // 870: 스킨 카드 번호 딱지 — 모든 스킨 카드에 "n / 전체"가 있고, 딱지 자리에 흰 글자 점이 그려지는지
            int total = SkinSettings.Presets.Length, drawn = 0;
            for (int i = 0; i < total; i++)
                using (var card = new SkinCard(i, 56) { Size = new Size(200, 120), Font = new Font("Malgun Gothic", 9f) })
                using (var bmp = new Bitmap(200, 120))
                {
                    card.DrawToBitmap(bmp, new Rectangle(0, 0, 200, 120));
                    int white = 0, dark = 0;
                    for (int x = 120; x < 195; x++) for (int y = 9; y < 30; y++) { Color c = bmp.GetPixel(x, y); if (c.R > 230 && c.G > 230 && c.B > 230) white++; if (c.R < 90 && c.G < 90 && c.B < 90) dark++; }
                    if (card.NumberText == (i + 1) + " / " + total && white > 5 && dark > 20) drawn++;
                    else { Note("S1 " + (i + 1) + " " + SkinSettings.Presets[i] + " 흰=" + white + " 어두움=" + dark); bmp.Save(Path.Combine(work, "skin_" + (i + 1) + ".png")); }
                }
            Check("S1 스킨 카드 " + total + "개 모두 번호 딱지가 보임", drawn == total, drawn + "/" + total);
        }
    }
}
#endif
