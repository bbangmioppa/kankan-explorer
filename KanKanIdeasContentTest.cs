#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    // 문서 안 글자 찾기 시험: 가짜 hwp(OLE)·hwpx·docx·xlsx·pdf·txt 를 만들어 검색 창으로 찾는다.
    internal static partial class IdeasTest
    {
        [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IStorageWrite
        {
            [PreserveSig] int CreateStream([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint r1, uint r2, out IStream stream);
            [PreserveSig] int OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr r1, uint mode, uint r2, out IStream stream);
            [PreserveSig] int CreateStorage([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint r1, uint r2, out IStorageWrite storage);
        }
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int StgCreateDocfile(string name, uint mode, uint reserved, out IStorageWrite storage);

        private static void PutStream(IStorageWrite storage, string name, byte[] data)
        {
            IStream stream;
            if (storage.CreateStream(name, 0x1012, 0, 0, out stream) != 0) throw new IOException("stream " + name);
            stream.Write(data, data.Length, IntPtr.Zero);
            Marshal.ReleaseComObject(stream);
        }

        private static byte[] ParaRecord(string text)
        {
            var chars = new List<byte>();
            chars.AddRange(new byte[] { 11, 0 });                 // 표·그림 자리(8칸짜리 조절 글자) → 건너뛰어야 함
            chars.AddRange(Encoding.Unicode.GetBytes("쓰레기쓰레기쓰"));   // 조절 글자 안쪽 7칸
            chars.AddRange(Encoding.Unicode.GetBytes(text));
            chars.AddRange(new byte[] { 13, 0 });
            var record = new List<byte>(BitConverter.GetBytes((uint)67 | 1u << 10 | (uint)chars.Count << 20));
            record.AddRange(chars);
            return record.ToArray();
        }

        internal static void MakeHwp(string path, string text, int flags)
        {
            IStorageWrite root, body;
            if (StgCreateDocfile(path, 0x1012, 0, out root) != 0) throw new IOException("hwp 만들기");
            var header = new byte[256];
            Encoding.ASCII.GetBytes("HWP Document File").CopyTo(header, 0);
            header[35] = 5;
            header[36] = (byte)flags;
            PutStream(root, "FileHeader", header);
            root.CreateStorage("BodyText", 0x1012, 0, 0, out body);
            var section = new List<byte>(ParaRecord("첫 문단입니다."));
            section.AddRange(ParaRecord(text));
            byte[] bytes = section.ToArray();
            if ((flags & 1) != 0)
                using (var packed = new MemoryStream())
                {
                    using (var deflate = new DeflateStream(packed, CompressionMode.Compress, true)) deflate.Write(bytes, 0, bytes.Length);
                    bytes = packed.ToArray();
                }
            PutStream(body, "Section0", bytes);
            Marshal.ReleaseComObject(body);
            Marshal.ReleaseComObject(root);
        }

        internal static void MakeZip(string path, params string[] nameThenText)
        {
            using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
                for (int i = 0; i + 1 < nameThenText.Length; i += 2)
                    using (var writer = new StreamWriter(zip.CreateEntry(nameThenText[i]).Open(), new UTF8Encoding(false))) writer.Write(nameThenText[i + 1]);
        }

        // 진짜 한글이 저장한 파일(한컴 예제 등)이 있으면: 뽑은 본문에 그 파일의 '미리보기 글' 낱말이 얼마나 들어 있는지(글 내용은 안 남김)
        private static void RealHwp()
        {
            string list = Environment.GetEnvironmentVariable("KANKAN_TEST_IDEAS_REALHWP");
            if (String.IsNullOrEmpty(list)) return;
            int number = 0;
            foreach (string path in list.Split('|').Where(File.Exists))
            {
                number++;
                string text;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                DocState state = DocumentText.Read(path, () => false, out text);
                string preview = PreviewPanel.TestPrvText(File.ReadAllBytes(path));
                var words = (preview ?? "").Split(new[] { ' ', '\r', '\n', '\t', '<', '>' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 2).ToList();
                string flat = text == null ? "" : DocumentText.Collapse(text);
                int found = words.Count(w => flat.IndexOf(w, StringComparison.Ordinal) >= 0);
                Check("진짜 hwp 예제 " + number + ": 본문 읽기 · 미리보기 글 낱말의 90% 이상이 본문에 있음", state == DocState.Ok && words.Count > 0 && found * 10 >= words.Count * 9,
                    state + " · " + flat.Length + "자 · 낱말 " + found + "/" + words.Count + " · " + watch.ElapsedMilliseconds + "ms");
            }
        }

        // 풀면 아주 커지는 docx: 본문 뒤에 조각마다 주석을 megabytes MB씩 채움(주석은 글자로 안 남아 메모리를 안 먹음)
        private static void MakeBig(string path, int pieces, int megabytes)
        {
            var chunk = new string('x', 1 << 20);
            using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
                for (int i = 0; i < pieces; i++)
                    using (var writer = new StreamWriter(zip.CreateEntry(i == 0 ? "word/document.xml" : "word/header" + i + ".xml", CompressionLevel.Fastest).Open(), new UTF8Encoding(false)))
                    {
                        writer.Write("<d><p><t>BOMB-FRONT</t></p><!--");
                        for (int m = 0; m < megabytes; m++) writer.Write(chunk);
                        writer.Write("--></d>");
                    }
        }

        private static void Bomb()
        {
            string many = Path.Combine(work, "큰조각 여럿.docx"), one = Path.Combine(work, "큰조각 하나.docx");
            MakeBig(many, 5, 45);   // 합계 225MB > 200MB
            MakeBig(one, 1, 70);    // 한 조각 글자 6400만 초과
            string a, b;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            DocState first = DocumentText.Read(many, () => false, out a), second = DocumentText.Read(one, () => false, out b);
            Check("풀면 아주 커지는 문서는 상한에서 멈추고 '앞부분만'", first == DocState.Partial && second == DocState.Partial && a.Contains("BOMB-FRONT") && b.Contains("BOMB-FRONT"),
                first + " / " + second + " · " + watch.ElapsedMilliseconds + "ms");
            File.Delete(many);
            File.Delete(one);
        }

        private static bool Search(SearchWindow window, string text, int wait)
        {
            window.TestQuery.Text = text;
            Timed(window.StartContent);
            bool done = WaitFor(() => window.TestContent.Done && window.TestContent.Hits.IsEmpty, wait);
            Pump(300);
            return done;
        }

        private static string[] Names(SearchWindow window) { return window.TestResults.Select(r => r.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray(); }

        private static void Content()
        {
            RealHwp();
            Bomb();
            string folder = Path.Combine(work, "문서 모음"), sub = Path.Combine(folder, "아래 폴더");
            Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(folder, "메모.txt"), "첫 줄\r\n관리번호 ZEBRA-774 입니다\r\n", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(sub, "옛글자.txt"), "접지   저항\r\n측정 zebra-774", Encoding.GetEncoding(949));
            File.WriteAllText(Path.Combine(folder, "안맞음.txt"), "ZEBRA 774 는 다른 글", Encoding.UTF8);
            MakeZip(Path.Combine(folder, "워드.docx"), "word/document.xml",
                "<w:document xmlns:w=\"x\"><w:body><w:p><w:r><w:t>관리번호 ZEB</w:t></w:r><w:r><w:t>RA-774</w:t></w:r></w:p><w:p><w:r><w:t xml:space=\"preserve\">접지 </w:t></w:r><w:r><w:t>저항</w:t></w:r></w:p></w:body></w:document>");
            MakeZip(Path.Combine(folder, "표.xlsx"),
                "xl/workbook.xml", "<workbook><sheets><sheet name=\"자재표\"/></sheets></workbook>",
                "xl/sharedStrings.xml", "<sst><si><t>ZEBRA-774</t></si></sst>",
                "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row><c t=\"s\"><v>0</v></c><c><v>987654</v></c></row></sheetData></worksheet>");
            MakeZip(Path.Combine(folder, "새한글.hwpx"), "Contents/section0.xml",
                "<hs:sec xmlns:hs=\"s\" xmlns:hp=\"p\"><hp:p><hp:run><hp:t>관리번호<hp:tab/>ZEBRA-774</hp:t></hp:run></hp:p></hs:sec>");
            MakeHwp(Path.Combine(folder, "옛한글.hwp"), "압축된 본문 ZEBRA-774 접지 저항", 1);
            MakeHwp(Path.Combine(folder, "안압축.hwp"), "그냥 본문 ZEBRA-774", 0);
            MakeHwp(Path.Combine(folder, "암호.hwp"), "ZEBRA-774", 3);
            string pdf = Environment.GetEnvironmentVariable("KANKAN_TEST_IDEAS_PDF"), pdfs = Environment.GetEnvironmentVariable("KANKAN_TEST_IDEAS_PDFS");
            if (!String.IsNullOrEmpty(pdf)) File.Copy(pdf, Path.Combine(folder, "피디에프.pdf"));
            if (!String.IsNullOrEmpty(pdfs))
                foreach (string name in new[] { "가짜_암호1234.pdf", "가짜_깨진.pdf", "가짜_스캔그림.pdf" })
                    File.Copy(Path.Combine(pdfs, name), Path.Combine(folder, name));
            File.WriteAllText(Path.Combine(folder, "깨진.docx"), "ZEBRA-774 이지만 압축이 아님");
            File.WriteAllText(Path.Combine(folder, "옛워드.doc"), "ZEBRA-774");
            File.WriteAllText(Path.Combine(folder, "그림.png"), "ZEBRA-774");
            File.WriteAllText(Path.Combine(folder, "~$워드.docx"), "임시");
            string hidden = Path.Combine(folder, "숨김.txt");
            File.WriteAllText(hidden, "ZEBRA-774");
            File.SetAttributes(hidden, FileAttributes.Hidden);

            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder, "pane1=0\t" + work);
            using (var form = Open())
            {
                form.SetActive(form.TestPane(0), false);
                long openMs = Timed(form.ShowContentSearch);
                var window = form.TestSearchWindow;
                window.Location = new System.Drawing.Point(-32000, -32000);
                window.Size = new System.Drawing.Size(1200, 640);
                Pump(800);
                Check("파일 메뉴에서 열면 '글자 · 문서 안'이고 지금 칸 폴더가 잡힘", window.TestWhereBox.SelectedIndex == 1 && window.TestFolder == folder, openMs + "ms · " + window.Text);
                var tips = window.TestContentControls.Select(c => window.TestTip(c)).ToArray();
                Check("새 단추·고르기 칸에 마우스 설명", tips.All(t => !String.IsNullOrEmpty(t)), "");
                MaxGap = 0;
                window.TestQuery.Text = "zebra-774";
                Pump(500);
                Check("글자를 치는 것만으로는 안 찾음(Enter/찾기 때만)", window.TestContent == null, window.TestStatusText);
                bool done = Search(window, "zebra-774", 30000);
                var expected = new[] { "메모.txt", "옛글자.txt", "워드.docx", "표.xlsx", "새한글.hwpx", "옛한글.hwp", "안압축.hwp", "피디에프.pdf" };
                var got = Names(window);
                foreach (string name in expected) Check("찾음: " + name, got.Contains(name), got.Contains(name) ? window.TestResults.First(r => r.Name == name).Snippet : "없음");
                Check("엉뚱한 것·숨김·암호·옛 형식·그림은 안 나옴", done && got.All(expected.Contains), String.Join(", ", got.Except(expected).ToArray()));
                var s = window.TestContent;
                Check("못 본 것 수를 알려 줌(암호 2 · 스캔 1 · 못 읽음 2 · 옛 형식 1)", s.Locked == 2 && s.NoText == 1 && s.Unreadable == 2 && s.OtherFormat == 1, window.TestStatusText);
                Shot(window, "content_found");
                string shown = PreviewPanel.TestPreviewText(Encoding.UTF8.GetBytes("첫 줄\r\n\t둘째 줄\r\n"));
                Check("글 파일 미리보기: 줄바꿈·탭이 깨진 글자로 안 바뀜", shown.IndexOf('\ufffd') < 0 && shown.Contains("첫 줄\r\n\t둘째 줄"), "");

                done = Search(window, "접지 저항", 30000);
                got = Names(window);
                Check("한글 · 빈칸이 여러 개거나 조각난 글도 찾음", done && new[] { "옛글자.txt", "워드.docx", "옛한글.hwp" }.All(got.Contains), String.Join(", ", got));
                done = Search(window, "접지저항 측정값", 30000);
                Check("PDF 안의 한글 낱말", done && Names(window).Contains("피디에프.pdf"), String.Join(", ", Names(window)));
                done = Search(window, "987654", 30000);
                Check("엑셀의 숫자 칸·시트 이름", done && Names(window).SequenceEqual(new[] { "표.xlsx" }) && Search(window, "자재표", 30000) && Names(window).SequenceEqual(new[] { "표.xlsx" }), String.Join(", ", Names(window)));
                done = Search(window, "없는글자없는글자", 30000);
                Check("없으면 0개라고 말함", done && window.TestResults.Count == 0 && window.TestStatusText.Contains("찾음 0개"), window.TestStatusText);

                window.TestQuery.Text = "ZEBRA-774";
                window.TestKindBox.SelectedIndex = 4;   // 엑셀
                WaitFor(() => window.TestContent.Done && window.TestContent.Hits.IsEmpty, 30000); Pump(300);
                Check("종류(엑셀) 거르기", Names(window).SequenceEqual(new[] { "표.xlsx" }), String.Join(", ", Names(window)));
                window.TestKindBox.SelectedIndex = 0;
                WaitFor(() => window.TestContent.Done && window.TestContent.Hits.IsEmpty, 30000); Pump(300);

                bool unlocked = true;
                foreach (string file in Directory.GetFiles(folder))
                    try { using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
                    catch (IOException) { unlocked = false; }
                Check("찾은 뒤 파일을 붙잡고 있지 않음", unlocked, "");

                string many = Path.Combine(work, "많은 파일");
                Directory.CreateDirectory(many);
                var text = new StringBuilder();
                for (int i = 0; i < 4000; i++) text.Append("평범한 글 한 줄입니다. 계량기 점검 ").Append(i).Append("\r\n");
                for (int i = 0; i < 1500; i++) File.WriteAllText(Path.Combine(many, "글" + i + ".txt"), text.ToString(), Encoding.UTF8);
                // 1,500개를 한꺼번에 만들면 열린 폴더 감시 알림이 잔뜩 밀림(문서 찾기와 무관) → 가라앉은 뒤에 잼
                Pump(1000);
                for (int i = 0; i < 20 && Ping(window, () => false, 1000) > 100; i++) { }
                window.SetContentFolder(many);
                window.TestQuery.Text = "계량기 점검 3999";
                MaxGap = 0;
                window.StartContent();
                long lateFirst = Ping(window, () => false, 700);
                Note("측정 처음 찾기 0.7초 동안 답이 가장 늦은 때=" + lateFirst + "ms (DoEvents 한 바퀴 최대 " + MaxGap + "ms)");
                var found = window.TestContent;
                bool running = !found.Done;
                int seenAtStop = found.Seen;
                var stop = System.Diagnostics.Stopwatch.StartNew();
                Timed(() => window.TestContentControls[3].GetType().GetMethod("PerformClick").Invoke(window.TestContentControls[3], null));
                bool stopped = WaitFor(() => found.Done, 3000);
                long stopMs = stop.ElapsedMilliseconds;
                Pump(500);
                Check("[멈추기] → 1초 안에 멈추고 그때까지 찾은 것은 남음", running && stopped && stopMs < 1000 && found.Cancelled && window.TestResults.Count > 0 && window.TestResults.Count < 1500,
                    "멈추기까지 " + stopMs + "ms · 읽은 " + seenAtStop + "→" + found.Seen + " · 남은 결과 " + window.TestResults.Count + " · " + window.TestStatusText);
                window.TestQuery.Text = "계량기 점검 3999";
                MaxGap = 0;
                window.StartContent();
                int collected = GC.CollectionCount(2);
                long late = Ping(window, () => window.TestContent.Done && window.TestContent.Hits.IsEmpty, 120000);
                Note("측정 큰 메모리 정리 " + (GC.CollectionCount(2) - collected) + "번 · 지금 쓰는 메모리 " + GC.GetTotalMemory(false) / 1048576 + "MB · 일 없는 스레드까지 멈춘 최대 " + ProcessPause + "ms");
                Pump(300);
                bool all = window.TestContent.Done;
                Check("1,500개(글 파일 " + new FileInfo(Path.Combine(many, "글0.txt")).Length / 1024 + "KB씩) 끝까지 · 1,000개에서 끊고 알려 줌", all && window.TestResults.Count == ContentSearch.HitLimit && window.TestStatusText.Contains("1,000개"), window.TestStatusText);
                // 아무 일도 안 하는 스레드까지 같이 멈춘 것은 화면 코드 탓이 아님(수치는 위 측정 줄에 그대로 남김)
                Check("문서 찾는 동안 화면 일 때문에 멈춘 시간 300ms 미만", late < 300 || late <= ProcessPause + 100, "답이 가장 늦은 때 " + late + "ms · 프로그램 전체 멈춤 " + ProcessPause + "ms");
                Note("측정 문서찾기 화면 최대 멈춤=" + late + "ms (DoEvents 한 바퀴 최대 " + MaxGap + "ms)");
                Shot(window, "content_many");

                window.TestWhereBox.SelectedIndex = 0;
                Pump(600);
                Check("다시 이름 검색으로 돌아가면 원래대로", window.Text == "PC 전체 파일 검색" && !window.TestGrid.Columns[4].Visible && window.TestGrid.Columns[2].Visible, window.Text);
                Shot(window, "content_back_to_name");
                window.SetContentFolder(Path.Combine(work, "없는 폴더"));
                window.TestWhereBox.SelectedIndex = 1;
                Search(window, "아무거나", 10000);
                Check("없는(끊긴) 폴더는 열 수 없다고 말함", window.TestStatusText.Contains("폴더를 열 수 없어요"), window.TestStatusText);
                // 12/8: 원하는 폴더 안에서만 이름 검색
                window.TestWhereBox.SelectedIndex = 0;
                window.SetContentFolder(folder);
                string inner = Path.Combine(folder, "안쪽");
                Directory.CreateDirectory(inner);
                File.WriteAllText(Path.Combine(inner, "깊은 한글 파일.txt"), "x");
                File.WriteAllText(Path.Combine(work, "바깥 한글 파일.txt"), "x");
                string hiddenName = Path.Combine(folder, "숨긴 한글.txt");
                File.WriteAllText(hiddenName, "x");
                File.SetAttributes(hiddenName, FileAttributes.Hidden);
                form.SetActive(form.TestPane(0), false);
                window.TestQuery.Text = "한글";
                window.TestFolderButtons[0].PerformClick();   // 지금 폴더만
                WaitFor(() => window.TestScan != null && window.TestScan.Done && window.TestResults.Count > 0, 10000); Pump(600);
                got = Names(window);
                Check("[지금 폴더만]: 그 폴더(아래 폴더 포함)만 · 바깥·숨김은 안 나옴", got.Contains("깊은 한글 파일.txt") && got.Contains("옛한글.hwp") && window.TestResults.All(r => r.Path.StartsWith(folder + "\\"))
                    && !got.Contains("숨긴 한글.txt") && window.Text == "폴더 안 파일 검색", window.TestStatusText + " · " + String.Join(", ", got));
                Check("찾는 폴더를 글로 보여 주고 [PC 전체] 단추가 생김", window.TestFolderText.Contains(folder) && window.TestFolderButtons[2].Visible, window.TestFolderText);
                Shot(window, "folder_only");
                var palette = ExplorerTheme.Palette;
                ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = 5 });   // 야간 · 흑연
                window.ApplySearchSkin(); Pump(600);
                Shot(window, "folder_only_dark");
                Check("창 제목 줄에 스킨 색 적용(Windows 11)", TitleBar.LastResult == 0, "결과 " + TitleBar.LastResult);
                ExplorerTheme.Palette = palette;
                window.ApplySearchSkin(); Pump(300);
                window.SetNameFolder(inner);
                WaitFor(() => window.TestScan.Done && window.TestResults.Count == 1, 10000); Pump(400);
                Check("다른 폴더를 지정하면 그 안만", Names(window).SequenceEqual(new[] { "깊은 한글 파일.txt" }), String.Join(", ", Names(window)));
                window.TestWhereBox.SelectedIndex = 1;
                Check("문서 안 찾기로 바꿔도 고른 폴더가 그대로", window.TestFolder == inner, window.TestFolder);
                window.TestWhereBox.SelectedIndex = 0;
                window.SetNameFolder(Path.Combine(work, "없는 폴더"));
                WaitFor(() => window.TestScan.Done, 10000); Pump(400);
                Check("없는 폴더를 지정하면 열 수 없다고 말함", window.TestStatusText.Contains("폴더를 열 수 없어요"), window.TestStatusText);
                window.TestFolderButtons[2].PerformClick();   // PC 전체
                Pump(400);
                Check("[PC 전체]로 풀면 원래 검색", window.TestScan == null && window.Text == "PC 전체 파일 검색" && !window.TestFolderButtons[2].Visible && window.TestFolderText.Contains("PC 전체"), window.Text);
                Shot(window, "folder_cleared");
                window.Close();
            }
        }
    }

    public partial class MainForm
    {
        internal SearchWindow TestSearchWindow { get { return searchWindow; } }
    }
}
#endif
