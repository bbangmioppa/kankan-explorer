#if KANKAN_TESTS
// 12/16 한글(hwp·hwpx) 미리보기 시험: KANKAN_TEST_IDEAS_PART=hwp · 가짜 파일만 만들어 씀(실제 문서 안 엶)
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        // 본문 글(없으면 빈 문단) + 고를 수 있는 '미리보기 글' + 그림 흉내 덩어리(padMegabytes)
        private static void MakeHwpParts(string path, string text, string prvText, int padMegabytes)
        {
            IStorageWrite root, body;
            if (StgCreateDocfile(path, 0x1012, 0, out root) != 0) throw new IOException("hwp 만들기");
            var header = new byte[256];
            Encoding.ASCII.GetBytes("HWP Document File").CopyTo(header, 0);
            header[35] = 5;
            PutStream(root, "FileHeader", header);
            root.CreateStorage("BodyText", 0x1012, 0, 0, out body);
            PutStream(body, "Section0", text == null ? new byte[0] : ParaRecord(text));
            if (prvText != null) PutStream(root, "PrvText", Encoding.Unicode.GetBytes(prvText));
            if (padMegabytes > 0)
            {
                var pad = new byte[padMegabytes << 20];
                new Random(7).NextBytes(pad);
                PutStream(root, "BinData1", pad);
            }
            Marshal.ReleaseComObject(body);
            Marshal.ReleaseComObject(root);
        }

        private const string HwpxSection = "<hs:sec xmlns:hs=\"s\" xmlns:hp=\"p\"><hp:p><hp:run><hp:t>ZEBRA-774 새 한글 본문</hp:t></hp:run></hp:p></hs:sec>";

        private static void MakePadded(string path, string partName, string xml, int padMegabytes)
        {
            var pad = new byte[padMegabytes << 20];
            new Random(7).NextBytes(pad);
            using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(zip.CreateEntry(partName).Open(), new UTF8Encoding(false))) writer.Write(xml);
                using (var stream = zip.CreateEntry("BinData/image1.bmp").Open()) stream.Write(pad, 0, pad.Length);
            }
        }

        // 미리보기 읽기 함수를 그대로 부름(Windows 문서 화면은 안 열림)
        private static object ReadOnce(string path, bool slow)
        {
            return typeof(PreviewPanel).GetMethod("ReadPreview", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { path, slow, null });
        }

        private static void Expect(string title, string path, bool slow, string wanted, bool unreadable)
        {
            object data = ReadOnce(path, slow);
            string body = (string)Field(data, "Body") ?? "";
            bool locked = (bool)Field(data, "Unreadable");
            string head = body.Replace("\r\n", " / ");
            Check(title, body.Contains(wanted) && locked == unreadable, "Unreadable=" + locked + " · " + head.Substring(0, Math.Min(70, head.Length)));
        }

        private static void HwpPreviewTest()
        {
            string dir = Path.Combine(work, "한글 미리보기");
            Directory.CreateDirectory(dir);
            Func<string, string> at = name => Path.Combine(dir, name);
            MakeHwpParts(at("본문만.hwp"), "ZEBRA-774 본문입니다", null, 0);
            MakeHwp(at("압축본문.hwp"), "ZEBRA-774 압축 본문", 1);
            MakeHwpParts(at("미리보기글.hwp"), "본문 글", "PRV-TEXT 저장된 미리보기 글", 0);
            MakeHwp(at("암호.hwp"), "ZEBRA-774", 3);
            MakeHwpParts(at("빈문서.hwp"), null, null, 0);
            MakeHwpParts(at("큰문서.hwp"), "ZEBRA-774 큰 문서 본문", null, 10);
            MakeHwpParts(at("큰문서_미리보기글.hwp"), "본문 글", "PRV-TEXT 큰 문서", 10);
            MakeZip(at("새한글.hwpx"), "Contents/section0.xml", HwpxSection);
            MakePadded(at("큰한글.hwpx"), "Contents/section0.xml", HwpxSection, 10);
            MakePadded(at("이름만.hwp"), "Contents/section0.xml", HwpxSection, 10);
            MakePadded(at("큰워드.docx"), "word/document.xml", "<d><p><t>ZEBRA-774</t></p></d>", 10);

            Expect("미리보기 글이 없는 hwp → 본문 글이 보임", at("본문만.hwp"), false, "ZEBRA-774 본문입니다", false);
            Expect("압축된 본문 hwp → 본문 글이 보임", at("압축본문.hwp"), false, "ZEBRA-774 압축 본문", false);
            Expect("미리보기 글이 있는 hwp → 예전처럼 미리보기 글", at("미리보기글.hwp"), false, "PRV-TEXT", false);
            Expect("암호 hwp → 암호 안내 그대로", at("암호.hwp"), false, "암호", true);
            Expect("빈 hwp → '들어 있지 않아요' 안내 그대로", at("빈문서.hwp"), false, "들어 있지 않아요", true);
            Expect("8MB 넘는 hwp → 본문 글이 보임", at("큰문서.hwp"), false, "ZEBRA-774 큰 문서 본문", false);
            Expect("8MB 넘는 hwp(미리보기 글 있음) → 글이 보임", at("큰문서_미리보기글.hwp"), false, "PRV-TEXT", false);
            Expect("작은 hwpx → 글이 보임", at("새한글.hwpx"), false, "ZEBRA-774", false);
            Expect("8MB 넘는 hwpx → 글이 보임", at("큰한글.hwpx"), false, "ZEBRA-774", false);
            Expect("8MB 넘는, 이름만 .hwp인 hwpx → 글이 보임", at("이름만.hwp"), false, "ZEBRA-774", false);
            Expect("8MB 넘는 docx는 예전 그대로(한도 안 바꿈)", at("큰워드.docx"), false, "읽지 못했어요", true);
            Expect("느린 곳(USB·공유 폴더)의 큰 hwp는 예전 그대로", at("큰문서.hwp"), true, "읽지 못했어요", true);

            using (var form = new Form())
            {
                Offscreen(form, 300, 420);
                var panel = new PreviewPanel { Dock = DockStyle.Fill };
                form.Controls.Add(panel);
                form.Show();
                panel.ShowFiles(new[] { at("본문만.hwp") });
                var text = (RichTextBox)Field(panel, "text");
                bool shown = WaitFor(() => text.Visible && text.Text.Contains("ZEBRA-774"), 6000);
                Pump(200);
                Check("미리보기 칸에 글이 실제로 보임", shown, text.Text.Replace("\n", " / "));
                Shot(form, "hwp_preview");
            }
        }
    }
}
#endif
