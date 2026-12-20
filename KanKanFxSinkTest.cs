// 시험 전용(part=fxsink): 12/19 항목 822 — 파일을 폴더 줄에 이동으로 놓으면 아이콘이 쏙 들어가는 효과. 숨은 화면·가짜 폴더만 · 진짜 마우스·키보드 안 씀(효과 창은 화면에 안 띄움)
#if KANKAN_TESTS
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void FxSinkTest()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic;
            MainForm.FxIntroEnabled = false;
            FileOps.TestMoveFlags = 0x4 | 0x10 | 0x400;
            FxSink.Headless = true;
            string a = Path.Combine(work, "fxsink_a");
            if (Directory.Exists(a)) Directory.Delete(a, true);
            Directory.CreateDirectory(Path.Combine(a, "dest"));
            for (int i = 1; i <= 6; i++) File.WriteAllBytes(Path.Combine(a, "파일" + i + ".txt"), new byte[100]);
            Session("layout=1", "welcome=0", "dashboard=0", "pane0=0\t" + a);
            using (var form = Open())
            {
                Fx.TestAllow = true; Fx.Off = false; Motion.TestReduced = false; Fx.Recheck(); FxBd.FlyOn = true;
                var pane0 = form.TestPane(0);
                WaitFor(() => pane0.Current != null && pane0.Current.TestRows != null && pane0.Current.TestRows.TestShownRows >= 7, 8000);
                var rows = pane0.Current.TestRows; var list = rows.TestList;
                Check("(준비) 줄 7개(폴더 1 + 파일 6)", rows.TestShownRows == 7, "줄 " + rows.TestShownRows);
                ListViewItem destItem = null, blankFile = null;
                foreach (ListViewItem it in list.Items) { if (Directory.Exists((string)it.Tag)) destItem = it; else if (blankFile == null) blankFile = it; }
                Check("(준비) 받을 폴더 줄 있음", destItem != null, "");
                Rectangle rr = destItem.Bounds; Point onDest = list.PointToScreen(new Point(rr.Left + 30, rr.Top + rr.Height / 2));
                Rectangle ic = destItem.GetBounds(ItemBoundsPortion.Icon);
                Check("(준비) 폴더 아이콘 자리가 잡힘", ic.Width >= 4 && ic.Height >= 4, ic.ToString());

                const DragDropEffects all = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
                MethodInfo dragDrop = typeof(Control).GetMethod("OnDragDrop", inner);
                Func<string[], Point, int, int> drop = (names, at, keys) =>
                {
                    string[] paths = new string[names.Length];
                    for (int i = 0; i < names.Length; i++) paths[i] = Path.Combine(a, names[i]);
                    var args = new DragEventArgs(new DataObject(DataFormats.FileDrop, paths), keys, at.X, at.Y, all, DragDropEffects.None);
                    dragDrop.Invoke(list, new object[] { args });
                    return 0;
                };

                // 1) 끌기 취소(놓기 없음) → 아무것도 안 움직임
                FxSink.ResetStats(); Pump(300);
                Check("끌기를 취소하면(놓기 없음) 효과 없음", FxSink.Plays == 0 && !FxSink.Active, "시작 " + FxSink.Plays);

                // 2) 폴더 줄에 이동으로 한 개 놓기
                drop(new[] { "파일1.txt" }, onDest, 0);
                Check("폴더 줄에 이동으로 놓으면 효과 시작(1회)", FxSink.Plays == 1 && FxSink.Active, "시작 " + FxSink.Plays);
                Check("한 개면 '+N' 배지 없음", FxSink.LastBadge == "", "'" + FxSink.LastBadge + "'");
                Pump(120);
                Check("움직이는 중: 크기가 100%보다 작아지고 투명해짐(진행)", FxSink.GhostFrames > 1 && FxSink.LastScale < 1 && FxSink.LastOpacity < 1, "크기 " + FxSink.LastScale.ToString("0.00") + " · 불투명 " + FxSink.LastOpacity.ToString("0.00"));
                WaitFor(() => FxSink.GhostDone == 1, 2000);
                Check("0.2초 끝: 크기 20%·투명도 0 · 1단계 끝", FxSink.GhostDone == 1 && Math.Abs(FxSink.LastScale - 0.2) < 0.001 && FxSink.LastOpacity == 0, "크기 " + FxSink.LastScale + " · 불투명 " + FxSink.LastOpacity);
                WaitFor(() => FxSink.PulseDone == 1 && FxSink.TintDone == 1, 2000);
                Check("끝나면 폴더 아이콘이 108%까지 커졌다 돌아옴(0.12초)", FxSink.PulseDone == 1 && FxSink.MaxPulse > 1.05 && FxSink.MaxPulse <= 1.081, "최대 " + FxSink.MaxPulse.ToString("0.000"));
                Check("줄 배경은 강조색 18%에서 시작해 사라짐(0.3초)", FxSink.TintDone == 1 && Math.Abs(FxSink.MaxTint - 0.18) < 0.001, "최대 " + FxSink.MaxTint.ToString("0.000"));
                WaitFor(() => !FxRun.ClockOn, 2000);
                Check("다 끝나면 움직임 시계 멈춤(CPU 0%)", !FxSink.Active && !FxRun.ClockOn, "움직임 " + FxSink.Active + " · 시계 " + FxRun.ClockOn);
                WaitFor(() => File.Exists(Path.Combine(a, "dest", "파일1.txt")), 5000);
                Check("실제 이동 결과는 그대로(파일이 폴더 안으로 감)", File.Exists(Path.Combine(a, "dest", "파일1.txt")) && !File.Exists(Path.Combine(a, "파일1.txt")), "");

                // 3) 여러 개 → 맨 위만 움직이고 +N 배지
                FxSink.ResetStats();
                drop(new[] { "파일2.txt", "파일3.txt", "파일4.txt" }, onDest, 0);
                Check("3개를 놓으면 효과는 한 번만 · 배지 '+2'", FxSink.Plays == 1 && FxSink.LastBadge == "+2", "시작 " + FxSink.Plays + " · 배지 '" + FxSink.LastBadge + "'");
                WaitFor(() => FxSink.TintDone == 1 && FxSink.PulseDone == 1, 2000);
                WaitFor(() => File.Exists(Path.Combine(a, "dest", "파일4.txt")), 5000);
                Check("3개 모두 실제로 이동됨", File.Exists(Path.Combine(a, "dest", "파일2.txt")) && File.Exists(Path.Combine(a, "dest", "파일3.txt")) && File.Exists(Path.Combine(a, "dest", "파일4.txt")), "");

                // 4) 복사(Ctrl) · 폴더 줄이 아닌 곳 · 효과 끔 → 효과 없음
                FxSink.ResetStats();
                drop(new[] { "파일5.txt" }, onDest, 8);
                Pump(100);
                Check("Ctrl(복사)로 놓으면 효과 없음", FxSink.Plays == 0, "시작 " + FxSink.Plays);
                FxBd.FlyOn = false;
                drop(new[] { "파일6.txt" }, onDest, 0);
                Check("움직임 효과를 끄면(꼬리표 스위치) 효과 없음", FxSink.Plays == 0, "시작 " + FxSink.Plays);
                FxBd.FlyOn = true; Fx.TestAllow = false; Fx.Recheck();
                WaitFor(() => File.Exists(Path.Combine(a, "dest", "파일6.txt")), 5000);
                Check("효과가 꺼져도 이동은 그대로 됨", File.Exists(Path.Combine(a, "dest", "파일6.txt")), "");
                Fx.TestAllow = null; Fx.Recheck(); FxSink.Stop();
            }
            FxSink.Headless = false;
            FileOps.TestMoveFlags = 0;
        }
    }
}
#endif
