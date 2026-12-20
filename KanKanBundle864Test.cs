#if KANKAN_TESTS
// 864 묶음 점검: KANKAN_TEST_IDEAS_PART=bundle864 · 파일은 점검 폴더 안에만 만들고, 창은 화면 밖에만 띄워요.
// KANKAN_TEST_PDFS = 진짜 PDF 견본(읽기만) 경로를 | 로 이어 붙인 것
using System;
using System.Collections.Generic;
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
        private static string Fresh864(string name)
        {
            string path = Path.Combine(work, name);
            if (Directory.Exists(path)) Directory.Delete(path, true);
            Directory.CreateDirectory(path);
            return path;
        }

        private static void Touch864(string path, string body, int minutesAgo)
        {
            File.WriteAllText(path, body, Encoding.UTF8);
            File.SetLastWriteTime(path, DateTime.Now.AddMinutes(-minutesAgo));
        }

        // 고전 xref PDF: 쪽마다 영어 낱말 하나
        private static byte[] ClassicPdf(params string[] words)
        {
            var objects = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", null, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>" };
            var kids = new StringBuilder();
            foreach (string word in words)
            {
                int page = objects.Count + 1;
                string content = "BT /F1 24 Tf 40 700 Td (" + word + ") Tj ET";
                objects.Add("<< /Type /Page /Parent 2 0 R /Contents " + (page + 1) + " 0 R >>");
                objects.Add("<< /Length " + content.Length + " >>\nstream\n" + content + "\nendstream");
                kids.Append(page + " 0 R ");
            }
            objects[1] = "<< /Type /Pages /Kids [" + kids + "] /Count " + words.Length + " /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> >>";
            var file = new StringBuilder("%PDF-1.4\n");
            var places = new List<int>();
            for (int i = 0; i < objects.Count; i++) { places.Add(file.Length); file.Append((i + 1) + " 0 obj\n" + objects[i] + "\nendobj\n"); }
            int xref = file.Length;
            file.Append("xref\n0 " + (objects.Count + 1) + "\n0000000000 65535 f \n");
            foreach (int place in places) file.Append(place.ToString("D10") + " 00000 n \n");
            file.Append("trailer\n<< /Size " + (objects.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            return Encoding.ASCII.GetBytes(file.ToString());
        }

        private static byte[] Zlib(byte[] data)
        {
            var output = new MemoryStream();
            output.WriteByte(0x78); output.WriteByte(0x9C);
            using (var z = new DeflateStream(output, CompressionMode.Compress, true)) z.Write(data, 0, data.Length);
            return output.ToArray();
        }

        // PDF 1.5 방식: 물건을 묶음(ObjStm)에 넣고 xref 도 압축(PNG 예측 12)
        private static byte[] PackedPdf(string word)
        {
            string content = "BT /F1 24 Tf 40 700 Td (" + word + ") Tj ET";
            string[] inner = { "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 5 0 R /Resources << /Font << /F1 4 0 R >> >> >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>" };
            var table = new StringBuilder();
            var body = new StringBuilder();
            for (int i = 0; i < inner.Length; i++) { table.Append((i + 1) + " " + body.Length + " "); body.Append(inner[i] + "\n"); }
            byte[] box = Zlib(Encoding.ASCII.GetBytes(table.ToString() + body));
            var file = new MemoryStream();
            Action<string> say = text => { byte[] bytes = Encoding.ASCII.GetBytes(text); file.Write(bytes, 0, bytes.Length); };
            say("%PDF-1.5\n");
            long at5 = file.Position; say("5 0 obj\n<< /Length " + content.Length + " >>\nstream\n" + content + "\nendstream\nendobj\n");
            long at6 = file.Position; say("6 0 obj\n<< /Type /ObjStm /N 4 /First " + table.Length + " /Filter /FlateDecode /Length " + box.Length + " >>\nstream\n");
            file.Write(box, 0, box.Length); say("\nendstream\nendobj\n");
            long at7 = file.Position;
            var rows = new List<long[]> { new long[] { 0, 0, 0 } };
            for (int i = 0; i < 4; i++) rows.Add(new long[] { 2, 6, i });
            rows.Add(new long[] { 1, at5, 0 }); rows.Add(new long[] { 1, at6, 0 }); rows.Add(new long[] { 1, at7, 0 });
            var plain = new MemoryStream();
            var before = new byte[7];
            foreach (long[] r in rows)
            {
                var row = new byte[] { (byte)r[0], (byte)(r[1] >> 24), (byte)(r[1] >> 16), (byte)(r[1] >> 8), (byte)r[1], (byte)(r[2] >> 8), (byte)r[2] };
                plain.WriteByte(2);
                for (int i = 0; i < 7; i++) plain.WriteByte((byte)(row[i] - before[i]));
                before = row;
            }
            byte[] packed = Zlib(plain.ToArray());
            say("7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 7 >> /Length " + packed.Length + " >>\nstream\n");
            file.Write(packed, 0, packed.Length);
            say("\nendstream\nendobj\nstartxref\n" + at7 + "\n%%EOF\n");
            return file.ToArray();
        }

        private static string PdfText(string path)
        {
            string text;
            DocState state = DocumentText.Read(path, () => false, out text);
            return state + " " + (text == null ? "" : DocumentText.Collapse(text));
        }

        private static void Bundle864Test()
        {
            MainForm.FxIntroEnabled = false;
            var said = Bundle864.TestSaid = new List<string>();
            FileOps.TestMoveFlags = 0x10 | 0x400 | 0x4;   // 확인 창·오류 창·진행 창 없음

            foreach (string name in new[] { "정리 도구", "같은 확장자 모두 고르기", "오늘 바뀐 파일 모아보기", "PDF 합치기 · 쪽 빼기", "사진 용량 줄이기", "옛 버전 파일 정리", "빈 폴더 청소", "확장자 색 표시" })
                Check("도움말: " + name, HelpTable.Find(name) != null, "");

            // ── 843 옛 버전 ──
            var stems = new[] { "보고서.hwp", "보고서_v2.hwp", "보고서 v1.3.hwp", "보고서(2).hwp", "보고서 - 복사본.hwp", "보고서_최종.hwp", "보고서_최종_진짜최종.hwp", "보고서 수정2.hwp", "보고서_초안.hwp", "보고서_20261201.hwp", "보고서 (최종).hwp" };
            var wrong = stems.Where(s => OldVersions.Stem(s) != "보고서").Select(s => s + "→" + OldVersions.Stem(s)).ToArray();
            Check("판 표시를 떼면 모두 '보고서'", wrong.Length == 0, String.Join(", ", wrong));
            var keepNames = new[] { "1월 보고서.hwp", "2월 보고서.hwp", "도면-01.pdf", "도면-02.pdf", "회의록 3.txt", "2026.xlsx", "preview.png", "final.txt" };
            var cut = keepNames.Where(s => OldVersions.Stem(s) != Path.GetFileNameWithoutExtension(s)).Select(s => s + "→" + OldVersions.Stem(s)).ToArray();
            Check("번호·날짜뿐인 보통 이름은 안 뗌", cut.Length == 0, String.Join(", ", cut));
            string v = Fresh864("b864_old");
            Touch864(Path.Combine(v, "보고서.hwp"), "1", 50);
            Touch864(Path.Combine(v, "보고서_v2.hwp"), "22", 40);
            Touch864(Path.Combine(v, "보고서_최종.hwp"), "333", 10);
            Touch864(Path.Combine(v, "보고서_최종.pdf"), "p", 5);
            Touch864(Path.Combine(v, "다른 것.txt"), "x", 5);
            Touch864(Path.Combine(v, "다른 것2.txt"), "y", 5);
            var groups = OldVersions.Find(v);
            Check("묶음 1개 · 최신(최종) 남김 · 옛것 2개", groups.Count == 1 && groups[0].Keep.Name == "보고서_최종.hwp" && groups[0].Old.Count == 2, groups.Count + "묶음");
            PickDialog.TestAnswer = d => { Offscreen(d, d.Width, d.Height); d.Show(); Pump(200); Shot(d, "b864_oldversions"); d.Hide(); return DialogResult.OK; };
            using (var host = new Form())
            {
                Offscreen(host, 300, 200); host.Show();
                Bundle864.CleanOldVersions(host, v);
                string kept = Path.Combine(v, "_이전버전");
                Check("옛 2개가 _이전버전으로", File.Exists(Path.Combine(kept, "보고서.hwp")) && File.Exists(Path.Combine(kept, "보고서_v2.hwp")) && !File.Exists(Path.Combine(v, "보고서.hwp")) && File.Exists(Path.Combine(v, "보고서_최종.hwp")), "");
                string undone = FileOps.UndoLast(host);
                Check("되돌리기(Ctrl+Z)로 제자리", File.Exists(Path.Combine(v, "보고서.hwp")) && File.Exists(Path.Combine(v, "보고서_v2.hwp")), undone);

                // ── 844 빈 폴더 ──
                string e = Fresh864("b864_empty");
                Directory.CreateDirectory(Path.Combine(e, "빈1"));
                Directory.CreateDirectory(Path.Combine(e, "겹빈", "안", "더안"));
                Directory.CreateDirectory(Path.Combine(e, "반반", "빈속"));
                File.WriteAllText(Path.Combine(e, "반반", "파일.txt"), "x");
                Directory.CreateDirectory(Path.Combine(e, "숨김"));
                File.SetAttributes(Path.Combine(e, "숨김"), FileAttributes.Directory | FileAttributes.Hidden);
                var empty = EmptyFolders.Find(e, null).Select(p => p.Substring(e.Length + 1)).ToArray();
                Check("가장 바깥 빈 폴더만 · 숨김 제외", empty.OrderBy(s => s).SequenceEqual(new[] { "겹빈", "반반\\빈속", "빈1" }.OrderBy(s => s)), String.Join(", ", empty));
                Bundle864.CleanEmptyFolders(host, e);
                Check("휴지통으로 보냄 · 파일 있는 폴더는 그대로", !Directory.Exists(Path.Combine(e, "빈1")) && !Directory.Exists(Path.Combine(e, "겹빈")) && !Directory.Exists(Path.Combine(e, "반반", "빈속")) && File.Exists(Path.Combine(e, "반반", "파일.txt")) && Directory.Exists(Path.Combine(e, "숨김")), "");
                string back = FileOps.UndoLast(host);
                Check("휴지통에서 되살리기", Directory.Exists(Path.Combine(e, "빈1")) && Directory.Exists(Path.Combine(e, "겹빈", "안", "더안")), back);

                // ── 845 PDF ──
                string pdfDir = Fresh864("b864_pdf");
                string one = Path.Combine(pdfDir, "a_고전.pdf"), two = Path.Combine(pdfDir, "b_압축.pdf");
                File.WriteAllBytes(one, ClassicPdf("APPLE", "BANANA", "CHERRY"));
                File.WriteAllBytes(two, PackedPdf("MANGO"));
                Check("고전 PDF 읽기 3쪽", PdfMerge.Document.Open(one).PageCount == 3, "");
                Check("압축 xref·묶음 PDF 읽기 1쪽", PdfMerge.Document.Open(two).PageCount == 1, "");
                var picked = PdfMerge.ParsePages("2, 4-5", 6);
                Check("뺄 쪽 읽기", picked != null && picked.OrderBy(n => n).SequenceEqual(new[] { 2, 4, 5 }) && PdfMerge.ParsePages("7", 6) == null && PdfMerge.ParsePages("가", 6) == null && PdfMerge.ParsePages("", 6).Count == 0, "");
                PickDialog.TestAnswer = d =>
                {
                    d.List.Items[0].SubItems[2].Text = "2";
                    Offscreen(d, d.Width, d.Height); d.Show(); Pump(200); Shot(d, "b864_pdf"); d.Hide();
                    return DialogResult.OK;
                };
                said.Clear();
                Bundle864.MergePdf(host, new[] { two, one }, pdfDir);
                string merged = Path.Combine(pdfDir, "a_고전_합침.pdf");
                Check("합친 파일 생김(3+1-1)", File.Exists(merged) && PdfMerge.Document.Open(merged).PageCount == 3, String.Join(" / ", said));
                if (File.Exists(merged))
                {
                    string text = PdfText(merged);
                    Check("합친 PDF 글자 확인(Windows 읽기)", text.Contains("APPLE") && !text.Contains("BANANA") && text.Contains("CHERRY") && text.Contains("MANGO") && text.IndexOf("CHERRY") < text.IndexOf("MANGO"), text);
                }
                Check("원본 PDF 그대로", PdfMerge.Document.Open(one).PageCount == 3, "");
                string bad = Path.Combine(pdfDir, "c_가짜.pdf");
                File.WriteAllText(bad, "이건 PDF가 아니에요");
                said.Clear(); Bundle864.MergePdf(host, new[] { one, bad }, pdfDir);
                Check("못 읽는 PDF는 이유 안내", said.Count == 1 && said[0].Contains("c_가짜.pdf"), String.Join(" / ", said));
                int n2 = 0;
                foreach (string real in (Environment.GetEnvironmentVariable("KANKAN_TEST_PDFS") ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    try
                    {
                        var doc = PdfMerge.Document.Open(real);
                        var bytes = PdfMerge.Build(new[] { new KeyValuePair<PdfMerge.Document, int[]>(doc, Enumerable.Range(0, doc.PageCount).ToArray()),
                            new KeyValuePair<PdfMerge.Document, int[]>(PdfMerge.Document.Open(one), new[] { 0 }) });
                        string to = Path.Combine(pdfDir, "real" + (++n2) + "_" + (doc.PageCount + 1) + ".pdf");
                        File.WriteAllBytes(to, bytes);
                        string before = PdfText(real), after = PdfText(to);
                        if (before.StartsWith("Ok ")) Check("  글자 그대로 " + Path.GetFileName(real), after.Contains(before.Substring(3)), before.Length + "자");
                        Check("진짜 PDF " + Path.GetFileName(real), PdfMerge.Document.Parse(bytes, "m").PageCount == doc.PageCount + 1, doc.PageCount + "쪽 · " + new FileInfo(real).Length / 1024 + "KB → " + bytes.Length / 1024 + "KB");
                    }
                    catch (InvalidDataException ex) { Note("진짜 PDF 거절: " + Path.GetFileName(real) + " · " + ex.Message); }
                }

                // ── 845 사진 ──
                string photoDir = Fresh864("b864_photo");
                string big = Path.Combine(photoDir, "큰사진.jpg"), tiny = Path.Combine(photoDir, "작은그림.png");
                using (var bmp = new Bitmap(3000, 2000, PixelFormat.Format24bppRgb))
                {
                    var data = bmp.LockBits(new Rectangle(0, 0, 3000, 2000), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                    var noise = new byte[data.Stride * 2000];
                    var random = new Random(1);
                    for (int i = 0; i < noise.Length; i++) noise[i] = (byte)(i / 900 % 256 / 2 + random.Next(60));
                    System.Runtime.InteropServices.Marshal.Copy(noise, 0, data.Scan0, noise.Length);
                    bmp.UnlockBits(data);
                    var turn = (PropertyItem)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PropertyItem));
                    turn.Id = 0x112; turn.Type = 3; turn.Len = 2; turn.Value = new byte[] { 6, 0 };
                    bmp.SetPropertyItem(turn);
                    bmp.Save(big, ImageFormat.Jpeg);
                }
                using (var bmp = new Bitmap(8, 8)) bmp.Save(tiny, ImageFormat.Png);
                long size = new FileInfo(big).Length;
                PickDialog.TestAnswer = d => { Offscreen(d, d.Width, d.Height); d.Show(); Pump(200); Shot(d, "b864_photo"); d.Hide(); return DialogResult.OK; };
                said.Clear();
                Bundle864.ShrinkPhotos(host, new[] { big, tiny });
                string small = Path.Combine(photoDir, "큰사진_작게.jpg");
                bool turned = false;
                if (File.Exists(small)) using (var image = Image.FromFile(small)) turned = image.Width == 1280 && image.Height == 1920;
                Check("작은 사본: 돌려서 1280×1920 · 더 작음 · 원본 그대로", turned && new FileInfo(small).Length < size && new FileInfo(big).Length == size, said.Count > 0 ? said[0].Replace("\n", " ") : "");
                Check("안 작아지는 사진은 안 만듦", !File.Exists(Path.Combine(photoDir, "작은그림_작게.jpg")), "");
                PhotoDiet.Shrink(big, 1920, 82);
                Check("같은 이름은 안 덮어씀", File.Exists(Path.Combine(photoDir, "큰사진_작게 (2).jpg")), "");

                // ── 847 바뀐 파일 복사 ──
                string x = Fresh864("b864_sync1"), y = Fresh864("b864_sync2");
                Touch864(Path.Combine(x, "새것.txt"), "new", 1);
                Touch864(Path.Combine(x, "바뀜.txt"), "new body", 1); Touch864(Path.Combine(y, "바뀜.txt"), "old", 60);
                Touch864(Path.Combine(x, "받는쪽새것.txt"), "old", 60); Touch864(Path.Combine(y, "받는쪽새것.txt"), "newer body", 1);
                Touch864(Path.Combine(x, "같음.txt"), "same", 30); File.Copy(Path.Combine(x, "같음.txt"), Path.Combine(y, "같음.txt"));
                Touch864(Path.Combine(y, "저쪽만.txt"), "y", 1);
                var plan = FolderSync.Plan(x, y);
                Check("복사할 것 3개(같은 것 제외)", plan.Count == 3 && plan.Count(i => i.TargetNewer) == 1, String.Join(", ", plan.Select(i => i.Name).ToArray()));
                PickDialog.TestAnswer = d => { Offscreen(d, d.Width, d.Height); d.Show(); Pump(200); Shot(d, "b864_sync"); d.Hide(); return DialogResult.OK; };
                said.Clear();
                Bundle864.SyncFolders(host, x, y, "1번 칸", "2번 칸");
                var old = Directory.Exists(Path.Combine(y, "_이전버전")) ? Directory.GetFiles(Path.Combine(y, "_이전버전")) : new string[0];
                Check("새것·바뀐 것만 복사 · 받는 쪽이 새것은 그대로 · 지운 것 없음", File.Exists(Path.Combine(y, "새것.txt")) && File.ReadAllText(Path.Combine(y, "바뀜.txt")) == "new body" && File.ReadAllText(Path.Combine(y, "받는쪽새것.txt")) == "newer body" && File.Exists(Path.Combine(y, "저쪽만.txt")), String.Join(" / ", said));
                Check("덮어쓰기 전 파일은 _이전버전에", old.Length == 1 && File.ReadAllText(old[0]) == "old", old.Length + "개");
                Check("임시 파일 안 남음", Directory.GetFiles(y, "*.kankan-copy").Length == 0, "");
            }
            PickDialog.TestAnswer = null;

            // ── 파일 칸: 메뉴 · 같은 확장자 · 색 표시 · 오늘 · 비교 줄 ──
            string a = Fresh864("b864_list"), b = Fresh864("b864_list2");
            foreach (string name in new[] { "가.pdf", "나.pdf", "다.xlsx", "라.hwp", "마.zip", "바.txt", "사.jpg" }) Touch864(Path.Combine(a, name), "x", 5);
            Touch864(Path.Combine(a, "어제.pdf"), "x", 60 * 26);
            Directory.CreateDirectory(Path.Combine(a, "폴더.pdf"));
            Touch864(Path.Combine(b, "가.pdf"), "yy", 600);
            Session("layout=2", "welcome=0", "dashboard=0", "preview=0", "pane0=0\t" + a, "pane1=0\t" + b);
            using (var form = Open())
            {
                var pane0 = form.TestPane(0); var pane1 = form.TestPane(1);
                WaitFor(() => pane0.Current != null && pane0.Current.TestRows != null && pane0.Current.TestRows.TestShownRows >= 9, 8000);
                var rows = pane0.Current.TestRows; var list = rows.TestList;
                Func<string, ListViewItem> row = name => list.Items.Cast<ListViewItem>().First(i => Path.GetFileName((string)i.Tag) == name);
                row("가.pdf").Selected = true; Pump(100);
                int count = rows.SelectSameExtension(); Pump(100);
                Check("같은 확장자: pdf 3개(폴더 '폴더.pdf' 제외)", count == 3 && list.SelectedItems.Count == 3 && !row("폴더.pdf").Selected, "고른 수 " + count);
                var menu = rows.TestMenu;
                menu.Show(form, new Point(100, 100)); Pump(300);
                var tidy = menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "정리 도구");
                Check("오른쪽 메뉴에 [정리 도구]", tidy != null && tidy.Available, "");
                if (tidy != null)
                {
                    var on = tidy.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Enabled).Select(i => i.Text).ToArray();
                    Check("PDF 고르면 합치기 켜짐 · 사진 줄이기는 흐림", on.Contains("PDF 합치기 · 쪽 빼기…") && !on.Contains("사진 용량 줄이기…"), String.Join(", ", on));
                    Check("항목마다 설명", tidy.DropDownItems.OfType<ToolStripMenuItem>().All(i => !String.IsNullOrEmpty(i.ToolTipText)), "");
                    tidy.ShowDropDown(); Pump(300); Shot(tidy.DropDown, "b864_menu");
                }
                menu.Close(); Pump(200);
                string word; Color color;
                Check("색 딱지 대상", ExtensionChip.Of("a.PDF", out word, out color) && word == "PDF" && ExtensionChip.Of("a.hwpx", out word, out color) && word == "HWP" && !ExtensionChip.Of("a.txt", out word, out color), "");
                list.SelectedItems.Clear(); Pump(200); Shot(form, "b864_chips");

                form.ToggleCompare(); Pump(500);
                string why = form.TestCompareBar.Active ? null : "비교가 안 켜짐";
                if (why == null)
                {
                    WaitFor(() => form.TestCompareBar.Last != null, 8000); Pump(300);
                    var button = form.TestCompareBar.SyncButton;
                    Check("비교 줄에 [바뀐 것 복사…]", button.Visible && button.Width > 0 && button.Right <= form.TestCompareBar.ClientSize.Width, button.Bounds.ToString());
                    Shot(form, "b864_compare");
                }
                else Check("비교 시작", false, why);
            }

            using (var index = new PcFileIndex(Path.Combine(work, "b864_index.bin"), new[] { a }))
            {
                var window = new SearchWindow(index, delegate { }, () => false, () => a);
                Offscreen(window, 960, 620);
                window.Show();
                window.ShowToday(a);
                Pump(2500);
                Shot(window, "b864_today");
                var names = window.TestResults.Select(r => r.Name).ToArray();
                Check("오늘 바뀐 파일만(어제 것·폴더 제외)", names.Length == 7 && !names.Contains("어제.pdf") && !names.Contains("폴더.pdf"), names.Length + "개: " + String.Join(", ", names));
                window.Close();
            }
        }
    }
}
#endif

