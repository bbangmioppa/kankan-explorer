#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKan
{
    // 깨진 바로가기 시험: 점검 폴더 안에 진짜 .lnk 를 만들고(대상 있음/없음/없는 드라이브/네트워크/USB 흉내) 확인
    internal static partial class IdeasTest
    {
        private static void MakeLink(string link, string target)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut = shell.CreateShortcut(link);
            shortcut.TargetPath = target;
            shortcut.Save();
        }

        private static void Broken()
        {
            string folder = Path.Combine(work, "바로가기 모음"), sub = Path.Combine(folder, "아래"), targets = Path.Combine(work, "대상");
            Directory.CreateDirectory(sub);
            Directory.CreateDirectory(targets);
            string alive = Path.Combine(targets, "있는파일.txt");
            File.WriteAllText(alive, "x");
            MakeLink(Path.Combine(folder, "정상파일.lnk"), alive);
            MakeLink(Path.Combine(folder, "정상폴더.lnk"), targets);
            MakeLink(Path.Combine(folder, "지운파일.lnk"), Path.Combine(targets, "없는파일.xlsx"));
            MakeLink(Path.Combine(sub, "지운폴더.lnk"), Path.Combine(targets, "없는폴더"));
            // 없는 드라이브 글자 하나 고르기
            char missing = "QRSTUVWXYZ".First(c => new DriveInfo(c + ":\\").DriveType == DriveType.NoRootDirectory);
            MakeLink(Path.Combine(folder, "뽑힌USB.lnk"), missing + @":\공사\도면.dwg");
            MakeLink(Path.Combine(folder, "네트워크.lnk"), @"\\kankan-no-such-server\share\보고서.hwp");
            File.WriteAllText(Path.Combine(folder, "깨진바로가기파일.lnk"), "lnk가 아닌 글");
            string hidden = Path.Combine(folder, "숨김.lnk");
            MakeLink(hidden, Path.Combine(targets, "없는것"));
            File.SetAttributes(hidden, FileAttributes.Hidden);

            // 판단 규칙(드라이브 종류를 흉내 냄)
            var dead = new HashSet<string>();
            Func<string, LinkResult> judge = target => BrokenLinks.Check("x.lnk", target, dead);
            var real = BrokenLinks.DriveKind;
            BrokenLinks.DriveKind = root => DriveType.Removable;
            Check("USB(이동식)에서 못 찾으면 '확인 안 됨'", judge(Path.Combine(targets, "없는파일.xlsx")).State == LinkState.Unknown, "");
            Check("USB에 있으면 정상", judge(alive).State == LinkState.Fine, "");
            BrokenLinks.DriveKind = root => DriveType.Network;
            Check("네트워크 드라이브에서 못 찾으면 '확인 안 됨'", judge(Path.Combine(targets, "없는파일.xlsx")).State == LinkState.Unknown, "");
            BrokenLinks.DriveKind = root => DriveType.NoRootDirectory;
            Check("드라이브가 아예 없으면 '확인 안 됨'", judge(alive).State == LinkState.Unknown, judge(alive).Why);
            BrokenLinks.DriveKind = root => DriveType.Fixed;
            string system = BrokenLinks.SystemRoot;
            BrokenLinks.SystemRoot = "?:\\";   // 시험 폴더가 있는 드라이브를 '다른 고정 드라이브'로 취급
            Check("다른 고정 드라이브: 위 폴더가 있으면 깨짐", judge(Path.Combine(targets, "없는파일.xlsx")).State == LinkState.Broken, "");
            Check("다른 고정 드라이브: 위 폴더까지 없으면 확인 안 됨(외장 하드 교체)", judge(Path.Combine(targets, "없는폴더", "a.txt")).State == LinkState.Unknown, "");
            BrokenLinks.SystemRoot = system;
            BrokenLinks.DriveKind = real;
            Check("제어판 같은 파일 아닌 바로가기·빈 값은 대상 아님", judge("").State == LinkState.Fine && judge("::{26EE0668-A00A-44D7-9371-BEB064C98683}").State == LinkState.Fine, "");

            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder);
            var asked = new List<string>();
            bool answer = false;
            BrokenLinkDialog.Confirm = q => { asked.Add(q); return answer; };
            using (var form = Open())
            using (var dialog = form.NewBrokenLinkDialog())
            {
                Offscreen(dialog, 920, 560);
                dialog.Show(form); Pump(500);
                Check("처음 폴더 = 지금 칸 폴더 · 모든 단추에 마우스 설명 · 열자마자 훑지 않음", dialog.TestScan == null && dialog.TestControls.All(c => !String.IsNullOrEmpty(dialog.TestTip(c))), dialog.TestStatus);
                MaxGap = 0;
                Timed(dialog.Start);
                bool done = WaitFor(() => dialog.TestFinished, 30000);
                Pump(300);
                var rows = dialog.TestList.Items.Cast<ListViewItem>().ToList();
                Func<string, ListViewItem> row = n => rows.FirstOrDefault(r => r.Text == n);
                var names = rows.Select(r => r.Text).ToArray();
                Check("깨짐 2개(파일·아래 폴더의 폴더) 찾음 · 기본 체크", done && row("지운파일") != null && row("지운폴더") != null && row("지운파일").Checked && row("지운폴더").Checked, dialog.TestStatus);
                Check("없는 드라이브·네트워크·못 읽는 바로가기는 '확인 안 됨' · 체크 안 함", new[] { "뽑힌USB", "네트워크", "깨진바로가기파일" }.All(n => row(n) != null && !row(n).Checked && row(n).SubItems[1].Text.StartsWith("확인 안 됨")),
                    String.Join(" | ", rows.Select(r => r.Text + "=" + r.SubItems[1].Text).ToArray()));
                Check("정상 바로가기·숨김은 목록에 없음", rows.Count == 5 && !names.Contains("정상파일") && !names.Contains("정상폴더") && !names.Contains("숨김"), String.Join(",", names));
                Check("깨진 것이 위에", rows.Take(2).All(r => r.Checked) && rows.Skip(2).All(r => !r.Checked), "");
                Shot(dialog, "broken_found");

                dialog.DeleteChecked(); Pump(300);
                Check("'아니요'면 아무것도 안 지움", asked.Count == 1 && asked[0].Contains("2개") && asked[0].Contains("휴지통") && !asked[0].Contains("확인 안 됨") && File.Exists(Path.Combine(folder, "지운파일.lnk")), asked.LastOrDefault());
                row("뽑힌USB").Checked = true;
                dialog.DeleteChecked(); Pump(300);
                Check("'확인 안 됨'을 직접 체크하면 확인 창에 경고", asked.Count == 2 && asked[1].Contains("'확인 안 됨' 1개"), asked.LastOrDefault());
                row("뽑힌USB").Checked = false;
                File.WriteAllText(Path.Combine(targets, "없는파일.xlsx"), "다시 생김");
                answer = true;
                dialog.DeleteChecked(); Pump(1500);
                Check("그사이 다시 생긴 대상의 바로가기는 안 지움 · 나머지 깨진 것만 지움",
                    File.Exists(Path.Combine(folder, "지운파일.lnk")) && !File.Exists(Path.Combine(sub, "지운폴더.lnk")) && asked[2].Contains("1개"), dialog.TestStatus);
                Check("원래 폴더·파일·확인 안 됨 바로가기는 그대로", File.Exists(alive) && File.Exists(Path.Combine(folder, "뽑힌USB.lnk")) && File.Exists(Path.Combine(folder, "네트워크.lnk")) && Directory.Exists(targets), "");

                string many = Path.Combine(work, "많은 바로가기");
                Directory.CreateDirectory(many);
                MakeLink(Path.Combine(many, "0.lnk"), Path.Combine(targets, "없다"));
                for (int i = 1; i < 1500; i++) File.Copy(Path.Combine(many, "0.lnk"), Path.Combine(many, i + ".lnk"));
                dialog.SetFolder(many);
                MaxGap = 0;
                dialog.Start();
                Pump(150);
                var scan = dialog.TestScan;
                bool running = !scan.Done;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                scan.Cancel();
                WaitFor(() => dialog.TestFinished, 20000);
                Check("멈추기: 바로 멈추고 찾은 것은 남음", dialog.TestFinished && dialog.TestStatus.Contains("멈췄어요") && scan.Checked <= 1500, "달리는중=" + running + " · 확인 " + scan.Checked + " · " + watch.ElapsedMilliseconds + "ms");
                dialog.Start();
                long late = Ping(dialog, () => dialog.TestFinished, 120000);
                done = dialog.TestFinished;
                Pump(500);
                Check("1,500개 끝까지", done && dialog.TestList.Items.Count == 1500, dialog.TestList.Items.Count + "개 · " + dialog.TestStatus);
                Check("1,500개를 찾는 동안 화면 멈춤 300ms 미만", late < 300, "답이 가장 늦은 때 " + late + "ms");
                Note("측정 바로가기찾기 화면 최대 멈춤=" + late + "ms (DoEvents 한 바퀴 최대 " + MaxGap + "ms)");
                dialog.Close();
            }
        }
    }
}
#endif
