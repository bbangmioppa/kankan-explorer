// 시험 전용(part=copyfail): 복사 실패 때 '이유 한 줄'(item 712) — 숨은 화면·가짜 폴더만·진짜 마우스·키보드 안 씀
// 쓰는 법: tests\run_copyfail_test.ps1 이 시험 exe를 만들어 돌린다. (KANKAN_TEST_IDEAS_PART=copyfail)
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void CopyFailTest()
        {
            FileOps.TestMoveFlags = 0x4 | 0x10 | 0x400;   // 진행 창·확인·오류 창 끔
            string src = Path.Combine(work, "cf_src"), dst = Path.Combine(work, "cf_dst");
            foreach (string d in new[] { src, dst })
            {
                if (Directory.Exists(d))   // 긴 경로 폴더는 .NET 이 못 지워서 cmd 로 지움(시험 폴더 안에서만)
                    using (var rd = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c rd /s /q \"\\\\?\\" + d + "\"") { CreateNoWindow = true, UseShellExecute = false })) rd.WaitForExit(60000);
                Directory.CreateDirectory(d);
            }
            Session("layout=1", "welcome=0", "dashboard=0", "preview=0", "pane0=0\t" + src);
            using (var form = Open())
            {
                string good = Path.Combine(src, "좋은파일.txt"); File.WriteAllText(good, "ok");
                string lockedFile = Path.Combine(src, "잠긴파일.txt"); File.WriteAllText(lockedFile, "lock");
                string longName = new string('길', 120) + ".txt"; string longFile = Path.Combine(src, longName);
                try { File.WriteAllText(longFile, "long"); } catch (Exception ex) { Note("긴 이름 파일을 못 만듦: " + ex.Message); }
                string deep = dst; while (deep.Length < 240) { deep = Path.Combine(deep, "깊은폴더"); }
                Directory.CreateDirectory(deep);

                // 1. 성공: 알림줄에 아무것도 안 뜸
                FileOps.Run(form, FileOps.Copy, new[] { good }, dst); Pump(300);
                string bar = form.TestBarText;
                Check("성공 복사 → 실패 안내가 안 뜸", File.Exists(Path.Combine(dst, "좋은파일.txt")) && (bar == null || !bar.Contains("복사하지 못한")), "바 글 '" + bar + "'");

                // 2. 잠긴 파일
                bool ok;
                using (var hold = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    ok = FileOps.Run(form, FileOps.Copy, new[] { lockedFile }, dst); Pump(300);
                }
                bar = form.TestBarText;
                Note("잠김 → ok=" + ok + " · 바: " + bar);
                Check("잠긴 파일 복사 실패 → '다른 프로그램이 쓰고 있어요'", !ok && bar != null && bar.Contains("다른 프로그램이 쓰고 있어요") && bar.Contains("잠긴파일"), "바 글 '" + bar + "'");

                // 3. 너무 긴 경로: 긴 경로를 허용한 PC에서는 Windows가 그냥 복사해 버려 진짜 실패를 만들 수 없음 → 그때는 번호·길이로만 확인
                if (File.Exists(longFile))
                {
                    ok = FileOps.Run(form, FileOps.Copy, new[] { longFile }, deep); Pump(300);
                    bar = form.TestBarText;
                    Note("긴 경로 진짜 복사 → ok=" + ok + " · 합친 길이=" + Path.Combine(deep, longName).Length + " · 바: " + bar);
                    if (!ok) Check("긴 경로 복사 실패 → '경로가 너무 길어요'", bar != null && bar.Contains("경로가 너무 길어요"), "바 글 '" + bar + "'");
                    else Note("(이 PC는 긴 경로 복사가 돼서 진짜 실패는 못 만듦 → 아래 번호·길이 확인으로 대신)");
                }
                string tooLong = FileOps.CopyFailNote(new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>(longFile, unchecked((int)0x800700CE)) }, deep);
                string tooLong2 = FileOps.CopyFailNote(new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>(longFile, unchecked((int)0x80004005)) }, deep);
                Check("경로 너무 김 번호(0x800700CE) → '경로가 너무 길어요'", tooLong != null && tooLong.Contains("경로가 너무 길어요"), tooLong);
                Check("번호를 몰라도 합친 길이가 260 넘으면 → '경로가 너무 길어요'", tooLong2 != null && tooLong2.Contains("경로가 너무 길어요"), tooLong2);

                // 4. 이유 분류(번호를 직접 넣어 봄): 용량 · 그 밖
                Func<int, string> note = hr => FileOps.CopyFailNote(new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>(good, hr) }, Path.Combine(work, "없는폴더"));
                string full = note(unchecked((int)0x80070070)), other = note(unchecked((int)0x80070005)), cancel = FileOps.CopyFailNote(new List<KeyValuePair<string, int>>(), dst);
                Check("용량 부족 번호 → '빈 공간이 모자라요'", full != null && full.Contains("빈 공간이 모자라요"), full);
                Check("그 밖의 오류 → 원래 메시지 앞부분", other != null && other.Contains("그 밖의 오류:") && other.Length > 30, other);
                Check("실패가 없으면 null(화면 그대로)", cancel == null, "");
                string many = FileOps.CopyFailNote(new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>(good, unchecked((int)0x80070070)), new KeyValuePair<string, int>(good, unchecked((int)0x80070005)) }, dst);
                Check("이유가 여러 가지면 첫 이유 + 안내", many != null && many.Contains("2개") && many.Contains("다른 이유"), many);
            }
        }
    }
}
#endif
