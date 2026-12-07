#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    // zip 안 목록 미리보기 시험: 보통·큰(7만 개)·암호 표시·깨진·빈·가짜 zip
    internal static partial class IdeasTest
    {
        // zip의 목차에서 해당 이름의 '암호' 표시(flag 비트 0)를 켠다(시험용: 진짜 암호화는 아니지만 읽는 쪽이 보는 값은 같음)
        private static void MarkEncrypted(string path, string name)
        {
            byte[] bytes = File.ReadAllBytes(path), wanted = Encoding.UTF8.GetBytes(name);
            for (int i = 0; i + 46 + wanted.Length <= bytes.Length; i++)
                if (bytes[i] == 'P' && bytes[i + 1] == 'K' && bytes[i + 2] == 1 && bytes[i + 3] == 2 &&
                    BitConverter.ToUInt16(bytes, i + 28) == wanted.Length && bytes.Skip(i + 46).Take(wanted.Length).SequenceEqual(wanted))
                    bytes[i + 8] |= 1;
            File.WriteAllBytes(path, bytes);
        }

        internal static void MakeBigZip(string path, int count)
        {
            using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
                for (int i = 0; i < count; i++)
                {
                    string name = i < 20000 ? "파일" + i.ToString("00000") + ".txt" : "묶음" + (i / 1000) + "/파일" + i + ".txt";
                    using (var s = zip.CreateEntry(name, CompressionLevel.NoCompression).Open()) s.WriteByte(65);
                }
        }

        private static string PreviewText(PreviewPanel panel) { return panel.TestSummary + "\n" + panel.TestBody; }

        private static string ShowZip(PreviewPanel panel, string path, Func<string, bool> ready)
        {
            Timed(() => panel.ShowFiles(new[] { path }));
            WaitFor(() => panel.TestSummary.Contains(Path.GetFileName(path)) && ready(PreviewText(panel)), 15000);
            Pump(200);
            return PreviewText(panel);
        }

        private static void ZipPeekTest()
        {
            string folder = Path.Combine(work, "압축");
            Directory.CreateDirectory(folder);
            string normal = Path.Combine(folder, "보통.zip"), locked = Path.Combine(folder, "암호.zip"), big = Path.Combine(folder, "큰.zip");
            string broken = Path.Combine(folder, "잘린.zip"), fake = Path.Combine(folder, "가짜.zip"), empty = Path.Combine(folder, "빈.zip"), zero = Path.Combine(folder, "0바이트.zip");
            MakeZip(normal, "설계/도면.dwg", "d", "설계/내역서.xlsx", "x", "읽어보기.txt", "안녕하세요");
            MakeZip(locked, "비밀/급여.xlsx", "secret", "공개.txt", "open");
            MarkEncrypted(locked, "비밀/급여.xlsx");
            MakeBigZip(big, 70000);
            byte[] whole = File.ReadAllBytes(normal);
            File.WriteAllBytes(broken, whole.Take(whole.Length - 40).ToArray());
            File.WriteAllText(fake, "이건 압축이 아니라 그냥 글이에요");
            using (new ZipArchive(File.Create(empty), ZipArchiveMode.Create)) { }
            File.WriteAllText(zero, "");

            var listing = ZipPeek.Read(normal, null);
            Check("보통 zip: 파일 3 · 폴더 1", listing.Problem == null && listing.Files == 3 && listing.Folders == 1, listing.Files + "/" + listing.Folders);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            listing = ZipPeek.Read(big, null);
            Check("7만 개 zip(zip64 목차)도 다 셈", listing.Problem == null && listing.Files == 70000 && listing.Total == 70000, listing.Files + "개 · " + watch.ElapsedMilliseconds + "ms · " + new FileInfo(big).Length / 1024 / 1024 + "MB");
            using (var archive = new ZipArchive(File.OpenRead(big), ZipArchiveMode.Read, false, Encoding.Default))
                Check("이름이 '풀기'가 쓰는 이름과 똑같음", archive.Entries.Select(e => e.FullName).Take(3000).SequenceEqual(listing.Entries.Take(3000).Select(e => e.Name)), "");

            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder);
            using (var form = Open())
            using (var host = new Form { Width = 520, Height = 620, Text = "미리보기 시험" })
            using (var panel = new PreviewPanel { Dock = DockStyle.Fill })
            {
                Offscreen(host, 520, 620);
                host.Controls.Add(panel);
                host.Show(); Pump(300);
                MaxGap = 0;
                string text = ShowZip(panel, normal, t => t.Contains("파일 3개"));
                Check("미리보기: 목록·개수·풀지 않았다는 말", text.Contains("파일 3개") && text.Contains("설계\\내역서.xlsx") && text.Contains("풀지 않았어요"), "");
                Shot(host, "zip_normal");
                text = ShowZip(panel, big, t => t.Contains("70,000"));
                Check("미리보기: 8MB 넘는/7만 개 zip도 목록(예전엔 8MB 넘으면 16진수)", text.Contains("파일 70,000개") && text.Contains("개 더"), panel.TestSummary.Replace("\n", " / "));
                Shot(host, "zip_big");
                text = ShowZip(panel, locked, t => t.Contains("암호"));
                Check("미리보기: 암호 항목 표시와 안내", text.Contains("🔒 암호가 걸린 파일 1개") && text.Contains("[암호] 비밀\\급여.xlsx") && !text.Contains("[암호] 공개.txt"), "");
                Shot(host, "zip_locked");
                text = ShowZip(panel, broken, t => t.Contains("못 읽"));
                Check("미리보기: 잘린 zip 안내", text.Contains("깨졌거나") && text.Contains("건드리지 않았어요"), panel.TestBody);
                text = ShowZip(panel, fake, t => t.Contains("못 읽"));
                Check("미리보기: 이름만 zip 안내", text.Contains("zip 형식이 아니에요"), panel.TestBody);
                text = ShowZip(panel, empty, t => t.Contains("압축"));
                Check("미리보기: 빈 zip 안내", text.Contains("비어 있는 압축"), panel.TestBody);
                text = ShowZip(panel, zero, t => t.Contains("못 읽") || t.Contains("빈 파일"));
                Check("미리보기: 0바이트 안내", text.Contains("빈 파일"), panel.TestBody);
                Check("미리보기 동안 화면 멈춤 300ms 미만", MaxGap < 300, "최대 " + MaxGap + "ms");
                Note("측정 zip미리보기 화면 최대 멈춤=" + MaxGap + "ms");
                panel.ShowFiles(new string[0]);
                bool free = true;
                Pump(500);
                foreach (string f in Directory.GetFiles(folder))
                    try { using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)) { } } catch (IOException) { free = false; }
                Check("미리보기 뒤 파일을 붙잡고 있지 않음", free && Directory.GetFileSystemEntries(folder).Length == 7, "");

                // 압축 파일 보기 창(두 번 눌렀을 때)
                MaxGap = 0;
                using (var window = new ZipBrowser(big, folder))
                {
                    Offscreen(window, 660, 500);
                    long shown = Timed(() => window.Show(form));
                    bool loaded = WaitFor(() => window.Loaded, 30000);
                    Pump(500);
                    Check("압축 보기 창: 7만 개도 창이 바로 뜨고 목록은 뒤에서(여는 데 300ms 미만)", loaded && shown < 300, "창 뜨기 " + shown + "ms · 목록 채울 때 포함 화면 최대 " + MaxGap + "ms");
                    Check("압축 보기 창: 한 폴더 5,000줄까지 + 안내", window.TestRowCount == ZipBrowser.RowLimit && window.TestHint.Contains("5,000"), window.TestRowCount + "줄 · " + window.TestHint);
                    Note("측정 압축보기창 7만개 뜨기=" + shown + "ms 화면 최대 멈춤=" + MaxGap + "ms");
                    Shot(window, "zipwindow_big");
                    window.Close();
                }
                using (var window = new ZipBrowser(locked, folder))
                {
                    Offscreen(window, 660, 500);
                    window.Show(form);
                    WaitFor(() => window.Loaded, 10000);
                    Check("압축 보기 창: 암호 안내", window.TestHint.Contains("암호가 걸린 파일 1개"), window.TestHint);
                    string target = Path.Combine(work, "풀기");
                    Directory.CreateDirectory(target);
                    int skipped; string error;
                    var done = window.ExtractTo(new List<string> { "비밀/", "공개.txt" }, target, false, out skipped, out error);
                    Check("풀기: 암호 항목은 안 만들고(깨진 파일 방지) 나머지만", error == null && done.Length == 1 && window.SkippedEncrypted == 1 && !File.Exists(Path.Combine(target, "비밀", "급여.xlsx")) && File.ReadAllText(Path.Combine(target, "공개.txt")) == "open", error ?? "");
                    Shot(window, "zipwindow_locked");
                    window.Close();
                }
                using (var window = new ZipBrowser(broken, folder))
                {
                    Offscreen(window, 660, 500);
                    window.Show(form);
                    WaitFor(() => window.Loaded, 10000);
                    Check("압축 보기 창: 깨진 zip은 창 안에 안내", window.TestRowCount == 0 && window.TestHint.Contains("깨졌거나"), window.TestHint);
                    window.Close();
                }
            }
        }
    }

    internal sealed partial class PreviewPanel
    {
        internal string TestSummary { get { return details.Text; } }
        internal string TestBody { get { return text.Text; } }
    }

    internal sealed partial class ZipBrowser
    {
        internal int TestRowCount { get { return list.Items.Count; } }
        internal string TestHint { get { return hint.Text; } }
    }
}
#endif
