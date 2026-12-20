// 시험 전용(part=tabclose): 12/19 안건 5 — 탭 닫기 애니메이션. 숨은 창만 · 진짜 마우스·키보드 안 씀
#if KANKAN_TESTS
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void TabCloseTest()
        {
            MainForm.FxIntroEnabled = false;
            string a = Path.Combine(work, "tabclose_a");
            if (Directory.Exists(a)) Directory.Delete(a, true);
            string[] d = { Path.Combine(a, "하나"), Path.Combine(a, "둘"), Path.Combine(a, "셋"), Path.Combine(a, "넷") };
            foreach (string s in d) Directory.CreateDirectory(s);
            Session("layout=1", "welcome=0", "dashboard=0", "pane0=0\t" + a);
            using (var form = Open())
            {
                Fx.TestAllow = true; Fx.Off = false; Motion.TestReduced = false; Fx.Recheck();
                var pane = form.TestPane(0);
                Pump(300);
                foreach (string s in d) pane.NewTab(s, true);
                Pump(300);
                var tabs = pane.Tabs;
                Check("(준비) 탭 5개", tabs.TabCount == 5, "탭 " + tabs.TabCount);
                // 1) 선택된 탭 닫기 → 바로 지워지고 선택 이동, 애니메이션 시작
                int sel = tabs.SelectedIndex; Rectangle before = tabs.GetTabRect(sel);
                pane.CloseTab(sel);
                Check("탭은 바로 지워짐(개수 4)", tabs.TabCount == 4, "탭 " + tabs.TabCount);
                Check("선택 탭이 시작 시점에 바로 옮겨짐", tabs.SelectedIndex >= 0 && tabs.SelectedIndex < 4, "선택 " + tabs.SelectedIndex);
                Check("닫기 애니메이션 시작", tabs.TestClosing && tabs.TestTimerOn, "");
                Rectangle g0 = tabs.TestGhostRect(0), g75 = tabs.TestGhostRect(75), g150 = tabs.TestGhostRect(150);
                Check("폭: 현재값에서 시작", g0.Width == before.Width, g0.Width + " vs " + before.Width);
                Check("폭: 0.075초에 절반보다 많이 줄어듦(ease-out)", g75.Width < before.Width / 2 && g75.Width > 0, "폭 " + g75.Width);
                Check("폭: 0.15초에 0", g150.Width == 0, "폭 " + g150.Width);
                WaitFor(() => !tabs.TestClosing, 1500);
                Check("0.15초 뒤 끝나고 타이머 멈춤", !tabs.TestClosing && !tabs.TestTimerOn, "");
                // 2) 일괄 닫기 → 애니메이션 없음
                pane.CloseOthers(0); Pump(100);
                Check("일괄 닫기는 애니메이션 없이 즉시", tabs.TabCount == 1 && !tabs.TestClosing, "탭 " + tabs.TabCount);
                // 3) 움직임 줄이기 → 즉시
                foreach (string s in d) pane.NewTab(s, true);
                Pump(300);
                Fx.TestAllow = null; Motion.TestReduced = true; Fx.Recheck();
                pane.CloseTab(tabs.SelectedIndex);
                Check("움직임 줄이기 켜짐: 애니메이션 없이 즉시", !tabs.TestClosing && tabs.TabCount == 4, "탭 " + tabs.TabCount);
                Motion.TestReduced = false; Fx.Recheck();
                Fx.TestAllow = true; Motion.TestReduced = false; Fx.Recheck();
                // 4) 연속 닫기·그림 그리기 오류 없음
                pane.CloseTab(tabs.SelectedIndex); pane.CloseTab(tabs.SelectedIndex); Pump(60);
                tabs.Invalidate(); tabs.Update();
                Check("연속 닫기 중 그리기 오류 없음", tabs.TabCount == 2, "탭 " + tabs.TabCount);
                WaitFor(() => !tabs.TestClosing, 1500);
                Fx.TestAllow = null; Motion.TestReduced = false; Fx.Recheck();
            }
        }
    }
}
#endif
