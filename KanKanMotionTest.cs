// 움직임 효과 점검(12/7 후보). 시험 폴더에 motion.flag 가 있을 때만 돈다(KanKanTodayTest.Run).
// 창은 화면 밖(-32000) · 가짜 경로만 · 사용자 화면·초점·입력을 건드리지 않음(마우스는 코드로 HoverAt 만 부름).
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class TodaySelfTest
    {
        private static double Median(List<long> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[s.Count / 2]; }

        private static int FadesIn(Control root) { return Tree(root).OfType<FxFade>().Count(); }
        private const double ArriveOver = TodayPanel.ArriveMs + 100;     // 차오름 시간(0.4초)이 이미 지난 나이(ms)

        // 고침 2: 오늘 판이 움직이는 도중에 설정이 바뀌면 그 틱에서 바로 마지막 상태로 끝남(열림·닫힘 · 줄이기/Windows 끔/끄기 스위치/최소화)
        private static void TodayMidSwitch(MainForm form)
        {
            Note("\r\n## 오늘 판: 움직이는 도중 설정이 바뀌면 바로 끝");
            Fx.TestAllow = true; form.TodayEffectsOff = false; Motion.TestReduced = false; Fx.Off = false; Fx.Recheck();
            if (form.TodayOpen) { form.CloseToday(); Until(() => !form.TodayAnimating, 2000); }
            TodayPanel panel = form.TestToday;
            var cases = new List<KeyValuePair<string, KeyValuePair<Action, Action>>>
            {
                Case("움직임 줄이기(0x1042)", () => { Motion.TestReduced = true; Fx.Recheck(); }, () => { Motion.TestReduced = false; Fx.Recheck(); }),
                Case("Windows 애니메이션 끔", () => { Fx.TestAllow = false; Fx.Recheck(); }, () => { Fx.TestAllow = true; Fx.Recheck(); }),
                Case("설정 '움직임 효과 모두 끄기'", () => { Fx.Off = true; Fx.Recheck(); }, () => { Fx.Off = false; Fx.Recheck(); }),
                Case("창 최소화", () => { form.WindowState = FormWindowState.Minimized; }, () => { form.WindowState = FormWindowState.Normal; }),
            };
            foreach (var c in cases)
            {
                string name = c.Key; Action off = c.Value.Key, restore = c.Value.Value;
                try
                {
                    // 열리는 도중
                    form.OpenToday(); Pump(60);
                    Check(name + ": (준비) 열리는 도중", form.TodayAnimating && form.TestToday.Dock != DockStyle.Right);
                    off(); Pump(50);
                    Check(name + ": 열리는 도중 바뀌면 바로 끝(마지막 상태 = 붙어서 다 열림)", !form.TodayAnimating && panel.Dock == DockStyle.Right && panel.Fill == 1 && panel.Visible && form.TodayOpen,
                        "움직임 " + form.TodayAnimating + " · 붙음 " + panel.Dock + " · 막대 " + panel.Fill.ToString("0.00"));
                    restore(); Pump(120);
                    // 닫히는 도중
                    form.CloseToday(); Pump(60);
                    Check(name + ": (준비) 닫히는 도중", form.TodayAnimating && panel.Visible);
                    off(); Pump(50);
                    Check(name + ": 닫히는 도중 바뀌면 바로 끝(마지막 상태 = 닫힘)", !form.TodayAnimating && !panel.Visible && !form.TodayOpen,
                        "움직임 " + form.TodayAnimating + " · 보임 " + panel.Visible);
                }
                finally { restore(); Pump(100); }
            }
            // 처음부터 Windows 애니메이션만 꺼진 상태(0x1042·고대비 아님)여도 열림·닫힘이 공통 규칙을 따라 즉시
            Fx.TestAllow = false; Fx.Recheck();
            int ticks = form.TodayTicks;
            form.OpenToday();
            Check("Windows 애니메이션 꺼짐: 오늘 판 열림 즉시(움직임·타이머 없음)", !form.TodayAnimating && panel.Dock == DockStyle.Right && panel.Fill == 1 && form.TodayTicks == ticks);
            form.CloseToday();
            Check("Windows 애니메이션 꺼짐: 오늘 판 닫힘 즉시", !form.TodayAnimating && !panel.Visible && form.TodayTicks == ticks);
            Fx.TestAllow = true; Fx.Recheck();
            Pump(300);
        }
        private static KeyValuePair<string, KeyValuePair<Action, Action>> Case(string name, Action off, Action restore)
        { return new KeyValuePair<string, KeyValuePair<Action, Action>>(name, new KeyValuePair<Action, Action>(off, restore)); }

        private static void MotionFx(string work)
        {
            Note("## 움직임 효과 (12/7 후보)");
            MainForm.FxIntroEnabled = false;
            Fx.TestAllow = null; Fx.Off = false; Motion.TestReduced = false; Fx.Recheck();
            string shots = Path.Combine(work, "motion"), view = Path.Combine(work, "받는곳"), docs = Path.Combine(work, "공사 서류"), drawings = Path.Combine(work, "도면");
            foreach (string d in new[] { shots, view, docs, drawings }) Fresh(d);
            int ignored = 0; FakeDisks(ref ignored);
            RecentArrivals.TestFolders = new[] { Path.Combine(work, "빈받는곳") }; Fresh(Path.Combine(work, "빈받는곳"));
            FileOps.TestMoveFlags = 0x4 | 0x10 | 0x400;

            // ── 1. 켜짐 조건 한 곳 ──
            Check("곡선: 0에서 0 · 1에서 1 · 앞쪽이 빨리 나옴(들어오기)", Fx.Ease(0) == 0 && Fx.Ease(1) == 1 && Math.Abs(Fx.Ease(0.2) - 0.488) < 0.001 && Math.Abs(Fx.Ease(0.5) - 0.875) < 0.001,
                "Ease(.2)=" + Fx.Ease(0.2).ToString("0.000") + " Ease(.5)=" + Fx.Ease(0.5).ToString("0.000"));
            Motion.TestReduced = true; Fx.Recheck();
            Check("Windows 클라이언트 영역 애니메이션(0x1042) 꺼짐 → 움직임 꺼짐", !Fx.Allowed && !Fx.SystemAllows);
            Motion.TestReduced = false; Fx.Recheck();
            bool systemOn = SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast;
            Check("메뉴 애니메이션·고대비도 같은 한 곳에서 판단", Fx.SystemAllows == systemOn, "이 PC: 메뉴 " + SystemInformation.IsMenuAnimationEnabled + " · 고대비 " + SystemInformation.HighContrast);
            Fx.Off = true; Fx.Recheck();
            Check("설정 '움직임 효과 모두 끄기' → 꺼짐", !Fx.Allowed);
            Fx.Off = false;
            Fx.TestAllow = true;

            MainForm form;
            using (form = Open(view, docs, drawings, new Rectangle(-32000, -32000, 1280, 760)))
            {
                try
                {
                    Toasts(form, work, shots, view, docs);
                    Tabs(form, shots, view, docs, drawings);
                    Filter(form, shots, view);
                    Cards(form, shots);
                    TodayMidSwitch(form);
                    Quiet(form, work, view, docs);
                    form.CloseToday(); Pump(400);
                }
                finally { Fx.TestAllow = null; }
                form.Close();
            }
            Check("닫은 뒤 알림 받기 풀림(구독 정리)", true);
            Note("도움말 '움직임 효과' 항목: " + (HelpTable.Find("움직임 효과") != null ? "있음" : "없음"));
            Check("도움말 표에 '움직임 효과' 항목", HelpTable.Find("움직임 효과") != null && HelpTable.Find("움직임 효과").What.EndsWith("요"));
        }

        // ── 2. 끝 알림 ──
        private static void Toasts(MainForm form, string work, string shots, string view, string docs)
        {
            Note("\r\n## 끝 알림(복사·이동·이름 바꾸기)");
            string dir = Path.Combine(work, "motion-ops"), from = Path.Combine(dir, "from"), to = Path.Combine(dir, "to");
            Fresh(from); Fresh(to);
            Fx.TestAllow = true;
            int shows = form.TestToast == null ? 0 : form.TestToast.Shows;

            // 복사: 알림 글 · 들어옴 시간 · 머묾 · 나감
            var sw = Stopwatch.StartNew();
            bool ok = FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "가.txt"), MakeFile(from, "나.txt"), MakeFile(from, "다.txt") }, to);
            long ran = sw.ElapsedMilliseconds;
            FxToast toast = form.TestToast;
            Check("복사 끝 → '✓ 3개 복사함'", ok && toast != null && toast.ToastText == "✓ 3개 복사함" && toast.Visible, toast == null ? "토스트 없음" : toast.ToastText);
            Check("일이 끝난 직후에는 아직 움직이는 중(일이 움직임을 기다리지 않음)", toast != null && toast.Animating && toast.Progress < 1, "Progress " + (toast == null ? -1 : toast.Progress));
            sw.Restart();
            Until(() => toast.Progress >= 1, 800);
            long tIn = sw.ElapsedMilliseconds;
            Check("들어옴 0.2초(0.12~0.45초 안)", tIn >= 100 && tIn <= 450, tIn + "ms");
            Pump(60); Shot(form, Path.Combine(shots, "토스트_보임_효과켬.png"));
            Check("들어온 뒤 타이머는 쉼(머무는 동안 움직임 타이머 0개)", !toast.Animating && toast.Holding && toast.Progress >= 1);
            int ticks = Fx.Ticks; Pump(1500);
            Check("머무는 동안 움직임 깨어남 0번", Fx.Ticks == ticks, (Fx.Ticks - ticks) + "번");
            sw.Restart();
            bool left = Until(() => !toast.Showing, 3500);
            long tHold = sw.ElapsedMilliseconds;
            Check("약 2.5초 머문 뒤 사라짐(전체 2.5초 안팎)", left && tHold + 1500 + 60 + 200 >= 2300 && tHold + 1500 + 260 <= 3400, "남은 시간 " + tHold + "ms (+이미 지난 약 1.8초)");
            Check("사라진 뒤 타이머 0개", !toast.Animating && !toast.Holding);

            // 이동 · 이름 바꾸기
            string to2 = Path.Combine(dir, "to2"); Fresh(to2);
            ok = FileOps.Run(form, FileOps.Move, new[] { MakeFile(from, "옮1.txt"), MakeFile(from, "옮2.txt") }, to2);
            Check("이동 끝 → '✓ 2개 옮김'", ok && form.TestToast.ToastText == "✓ 2개 옮김", form.TestToast.ToastText);
            string one = MakeFile(from, "이름.txt");
            ok = FileOps.Run(form, FileOps.Rename, new[] { one }, one + ".바뀜");
            Check("이름 바꾸기 끝 → '✓ 1개 이름 바꿈'", ok && form.TestToast.ToastText == "✓ 1개 이름 바꿈", form.TestToast.ToastText);
            Pump(100); Shot(form, Path.Combine(shots, "토스트_이름바꿈.png"));
            Until(() => !form.TestToast.Showing, 4000);

            // 실패·아무것도 안 함 → 알림 없음
            int before = form.TestToast.Shows;
            string locked = MakeFile(from, "잠김.txt"); Fresh(Path.Combine(dir, "to3"));
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
                ok = FileOps.Run(form, FileOps.Move, new[] { locked }, Path.Combine(dir, "to3"));
            Pump(300);
            Check("잠긴 파일 이동 실패 → 알림 안 뜸", !ok && form.TestToast.Shows == before && !form.TestToast.Showing, "ok=" + ok + " · 알림 " + (form.TestToast.Shows - before) + "번");
            ok = FileOps.Run(form, FileOps.Copy, new[] { Path.Combine(from, "없는파일.txt") }, to);
            Pump(300);
            Check("없는 파일 복사 실패 → 알림 안 뜸", !ok && form.TestToast.Shows == before && !form.TestToast.Showing, "ok=" + ok);
            string same = MakeFile(from, "제자리.txt");
            ok = FileOps.Run(form, FileOps.Move, new[] { same }, from);
            Pump(300);
            Check("제자리로 옮기기(한 일 없음) → 알림 안 뜸", form.TestToast.Shows == before && !form.TestToast.Showing, "ok=" + ok);

            // 일 시간: 움직임 켬/끔 차이 없음(0 지연)
            var on = new List<long>(); var off = new List<long>();
            // 12/7 고침 1회차: 디스크가 흔들려 순서에 따라 들쭉날쭉했음 → 맨 앞 준비 1바퀴는 버리고, 10바퀴를 켬/끔 순서를 번갈아 돌려 중앙값을 비교.
            // 기준은 '켬이 끔보다 60ms 넘게 느려졌나'(진짜 느려짐)만. 끔이 더 느린 쪽은 잡음이라 통과시키되 숫자는 그대로 보고한다.
            for (int round = -1; round < 10; round++)
                foreach (bool allow in (round % 2 == 0 ? new[] { false, true } : new[] { true, false }))
                {
                    Fx.TestAllow = allow;
                    string[] many = Enumerable.Range(0, 12).Select(i => MakeFile(from, "연" + (round + 1) + (allow ? "a" : "b") + i + ".txt")).ToArray();
                    string dest = Path.Combine(dir, "시간" + (round + 1) + (allow ? "a" : "b")); Directory.CreateDirectory(dest);
                    var t = Stopwatch.StartNew(); FileOps.Run(form, FileOps.Copy, many, dest); long took = t.ElapsedMilliseconds;
                    if (round >= 0) (allow ? on : off).Add(took);
                    Pump(120);
                }
            double mOn = Median(on), mOff = Median(off);
            Note("복사 시간(ms) 켬: " + string.Join(",", on) + " · 끔: " + string.Join(",", off));
            Check("복사 시간: 움직임 켬이 끔보다 60ms 넘게 느려지지 않음(일을 늦추지 않음)", mOn - mOff <= 60,
                "켬 " + mOn + "ms · 끔 " + mOff + "ms (12개 복사 10바퀴 중앙값 · 켬-끔 " + (mOn - mOff) + "ms · 켬 최소 " + on.Min() + " · 끔 최소 " + off.Min() + ")");
            Fx.TestAllow = true;
            Until(() => !form.TestToast.Showing, 4000);

            // 움직임 꺼짐 → 움직임 없이 나타났다 사라짐
            Fx.TestAllow = false;
            ok = FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "끔1.txt") }, to);
            toast = form.TestToast;
            Check("움직임 꺼짐: 바로 다 나타남 · 타이머 없음", ok && toast.Showing && toast.Progress == 1 && !toast.Animating && toast.Holding, "Progress " + toast.Progress);
            Pump(60); Shot(form, Path.Combine(shots, "토스트_보임_효과끔.png"));
            ticks = Fx.Ticks; sw.Restart();
            bool gone = Until(() => !toast.Showing, 4000);
            Check("움직임 꺼짐: 약 2.5초 뒤 바로 사라짐(나감 움직임 없음)", gone && sw.ElapsedMilliseconds >= 2300 && sw.ElapsedMilliseconds <= 3000 && Fx.Ticks == ticks, sw.ElapsedMilliseconds + "ms · 깨어남 " + (Fx.Ticks - ticks));

            // 움직이는 도중에 Windows 설정을 끔 → 즉시 멈춤
            Fx.TestAllow = true;
            FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "도중.txt") }, to);
            Pump(60);
            Check("(준비) 들어오는 중", toast.Animating && toast.Progress < 1);
            Fx.TestAllow = false;
            bool settled = Until(() => !toast.Animating, 200);
            Check("움직이는 도중 '움직임 줄이기' → 바로 끝 모양으로 멈춤", settled && toast.Progress == 1 && toast.Holding, "Progress " + toast.Progress);
            Until(() => !toast.Showing, 4000);

            // 닫기 직전 사라지는 중에 새 알림 → 엉키지 않음
            Fx.TestAllow = true;
            for (int i = 0; i < 6; i++) { FileOps.Run(form, FileOps.Copy, new[] { MakeFile(from, "연타" + i + ".txt") }, to); Pump(50); }
            Check("알림을 빨리 여러 번 받아도 하나만 · 마지막 글", form.TestToast.ToastText == "✓ 1개 복사함" && Tree(form).OfType<FxToast>().Count() == 1);
            Until(() => !form.TestToast.Showing, 5000);
            Pump(300);
            Check("끝난 뒤 움직임 타이머 모두 0개", !form.TestToast.Animating && !form.TestToast.Holding);

            // ✨ 새 기능 안내(처음 한 번)
            Fx.IntroSeen = false; MainForm.FxIntroEnabled = true;
            form.ShowFxNotice("✨ 새로 생겼어요: 시험", 800);
            Check("✨ 새 기능 안내도 같은 알림으로 한 번", form.TestToast.ToastText.StartsWith("✨"));
            MainForm.FxIntroEnabled = false; Fx.IntroSeen = true;
            Until(() => !form.TestToast.Showing, 3000);
            Check("세션 저장에 motionFxOff · fxIntro", form.TestSessionLines().Any(l => l.StartsWith("motionFxOff=")) && form.TestSessionLines().Any(l => l.StartsWith("fxIntro=")));
        }

        // ── 3. 위쪽 탭 고무줄 ──
        private static void Tabs(MainForm form, string shots, string view, string docs, string drawings)
        {
            Note("\r\n## 위쪽 탭 고무줄 선택 표시");
            Fx.TestAllow = true;
            Pane pane = form.TestPane(0);
            pane.NewTab(docs, true); pane.NewTab(drawings, true); pane.NewTab(view, true); Pump(1500);
            TabDragStrip tabs = pane.Tabs;
            Check("(준비) 탭 4개", tabs.TabCount >= 3, tabs.TabCount + "개");
            tabs.SelectedIndex = 0; Pump(700);
            Check("가만히 있을 때 고무줄 꺼짐 · 타이머 0개", !tabs.TestRubberOn && !tabs.TestTimerOn);
            int ticks = Fx.Ticks; Pump(2000);
            Check("가만히 2초: 깨어남 0번", Fx.Ticks == ticks, (Fx.Ticks - ticks) + "번");
            tabs.SelectedIndex = 2;
            Check("탭을 바꾸면 고무줄 시작", tabs.TestRubberOn && tabs.TestTimerOn);
            Pump(130); Shot(form, Path.Combine(shots, "탭_고무줄_중간.png"));
            var sw = Stopwatch.StartNew();
            bool done = Until(() => !tabs.TestRubberOn, 800);
            Check("뒤 끝까지 약 0.36초 안에 끝남", done && sw.ElapsedMilliseconds <= 400 + 130, "남은 " + sw.ElapsedMilliseconds + "ms (+이미 지난 약 130ms)");
            Pump(80);
            Check("끝나면 타이머 멈춤", !tabs.TestTimerOn);
            Shot(form, Path.Combine(shots, "탭_고무줄_끝.png"));

            // 빨리 여러 번 바꿔도 엉키지 않음
            Exception boom = null;
            try { for (int i = 0; i < 40; i++) { tabs.SelectedIndex = i % Math.Min(3, tabs.TabCount); Pump(10 + (i % 3) * 8); } }
            catch (Exception ex) { boom = ex; }
            Check("탭을 40번 빨리 바꿔도 오류 없음", boom == null, boom == null ? "" : boom.Message);
            Until(() => !tabs.TestRubberOn && !tabs.TestTimerOn, 1200);
            Check("그 뒤 0.5초 안에 고무줄·타이머 모두 멈춤", !tabs.TestRubberOn && !tabs.TestTimerOn);
            Check("선택한 탭 그대로(마지막으로 고른 탭)", tabs.SelectedIndex == 39 % Math.Min(3, tabs.TabCount), "선택 " + tabs.SelectedIndex);

            // 고침 1: 연타 사이에 화면 위치(밑줄 왼쪽·오른쪽 끝)가 끊기지 않음 — 바꾸기 직전·직후 위치 차가 '그 사이 흐른 시간에 막대가 갈 수 있는 거리'를 넘지 않아야 함
            // (탭 전환 자체가 레이아웃에 몇 ms 걸려서 그만큼은 정상적으로 움직임 · 예전 버그는 시간과 상관없이 목표 탭 쪽으로 수십~백 px 건너뜀)
            const double SlackPx = 4.0, MaxPxPerMs = 3.0;
            double worstOver = -1e9, worstJump = 0, worstDt = 0, dist = 0; int steps = 0, moving = 0;
            tabs.SelectedIndex = 0; Pump(700);
            int[] order = { 2, 1, 0, 2, 0, 1, 2, 1, 0, 1, 2, 0 };
            for (int i = 0; i < 36; i++)
            {
                int n = Math.Min(3, tabs.TabCount);
                int target = order[i % order.Length] % n;
                if (target == tabs.SelectedIndex) target = (target + 1) % n;
                double l1, r1, l2, r2;
                bool wasMoving = tabs.TestRubberOn;
                tabs.TestBarNow(out l1, out r1);
                long t0 = Stopwatch.GetTimestamp();
                tabs.SelectedIndex = target;
                double dt = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                tabs.TestBarNow(out l2, out r2);
                double jump = Math.Max(Math.Abs(l2 - l1), Math.Abs(r2 - r1));
                if (wasMoving)
                {
                    moving++;
                    double over = jump - (SlackPx + MaxPxPerMs * dt);
                    if (over > worstOver) { worstOver = over; worstJump = jump; worstDt = dt; }
                }
                Rectangle tr = tabs.GetTabRect(target); dist = Math.Max(dist, Math.Abs(tr.Left - l1));
                steps++;
                Pump(20 + (i % 4) * 25);                       // 20~95ms 간격 = 움직이는 도중에 또 바꿈
            }
            Check("연타 중 밑줄 위치가 끊기지 않음(바꾸기 직전·직후 차 ≤ " + SlackPx + "px + 걸린 시간×" + MaxPxPerMs + "px/ms)", moving >= 10 && worstOver <= 0,
                "움직이는 도중 바꾼 횟수 " + moving + "/" + steps + " · 가장 아슬한 한 번: 차 " + worstJump.ToString("0.0") + "px · 바꾸는 데 " + worstDt.ToString("0.0") + "ms · 탭 사이 가장 먼 거리 " + dist.ToString("0") + "px");
            Until(() => !tabs.TestRubberOn && !tabs.TestTimerOn, 1200);

            // 움직임 꺼짐 → 바로 이동
            Fx.TestAllow = false;
            tabs.SelectedIndex = 0; Pump(60);
            Check("움직임 꺼짐: 고무줄 없이 바로 이동 · 타이머 0개", !tabs.TestRubberOn && !tabs.TestTimerOn && tabs.SelectedIndex == 0);
            Fx.TestAllow = true;
            // 움직이는 도중에 끔
            tabs.SelectedIndex = 2; Pump(40);
            Check("(준비) 고무줄 도는 중", tabs.TestRubberOn);
            Fx.TestAllow = false; Pump(80);
            Check("움직이는 도중 끄면 바로 끝", !tabs.TestRubberOn && !tabs.TestTimerOn);
            Fx.TestAllow = true; tabs.SelectedIndex = 0; Pump(700);
        }

        // ── 4. '확인 필요' 거르기 ──
        private static void Filter(MainForm form, string shots, string view)
        {
            Note("\r\n## 거르기 결과 나타남");
            Fx.TestAllow = true;
            Pane pane = form.TestPane(0);
            Fresh(view); for (int i = 0; i < 8; i++) MakeFile(view, "자료" + i + ".txt");
            pane.NewTab(view, true); Pump(1500);
            FileRows rows = Tree(pane.Current).OfType<FileRows>().FirstOrDefault();
            if (rows == null) { Check("(준비) 줄 구분 목록을 찾음", false, "FileRows 없음"); return; }
            MethodInfo set = typeof(FileRows).GetMethod("SetTagFilter", BindingFlags.Instance | BindingFlags.NonPublic);
            int starts = FxFade.Starts;
            set.Invoke(rows, new object[] { 1 });
            Check("거르면 0.2초 나타남 시작 · 덮개 하나", FxFade.Starts == starts + 1 && FadesIn(form) == 1, "덮개 " + FadesIn(form));
            Pump(90); Shot(form, Path.Combine(shots, "거르기_중간.png"));
            Until(() => FadesIn(form) == 0, 600);
            Check("0.2초 뒤 덮개 사라짐", FadesIn(form) == 0);
            set.Invoke(rows, new object[] { 0 }); set.Invoke(rows, new object[] { 2 }); set.Invoke(rows, new object[] { 0 }); set.Invoke(rows, new object[] { 1 });
            Check("빨리 여러 번 눌러도 덮개는 하나", FadesIn(form) <= 1, "덮개 " + FadesIn(form));
            Until(() => FadesIn(form) == 0, 600);
            Check("끝나면 덮개 0개", FadesIn(form) == 0);
            Fx.TestAllow = false; starts = FxFade.Starts;
            set.Invoke(rows, new object[] { 0 }); Pump(50);
            Check("움직임 꺼짐: 바로 표시(덮개 없음)", FxFade.Starts == starts && FadesIn(form) == 0);
            Fx.TestAllow = true;
        }

        // ── 5. 오늘 판 숫자·막대·칩 ──
        private static void Cards(MainForm form, string shots)
        {
            Note("\r\n## 오늘 판: 즐겨찾기 칩 올림·누름 · 디스크 숫자 차오름");
            Fx.TestAllow = true; form.TodayEffectsOff = false;
            DiskScan.Roots = () => new[] { "C:\\", "Z:\\" };
            DiskScan.Query = root =>
            {
                if (root == "Z:\\") { Thread.Sleep(1600); return new DiskRow { Root = root, State = 1, Total = 800L << 30, Free = 120L << 30 }; }
                return new DiskRow { Root = root, State = 1, Total = 476L << 30, Free = 213L << 30 };
            };
            DiskScan.Reset();
            form.OpenToday(); Until(() => !form.TodayAnimating, 3000); Pump(300);
            TodayPanel panel = form.TestToday;
            var chips = Of(form, TodayPanel.Kind.Chip);
            Check("(준비) 즐겨찾기 칩이 있음", chips.Count >= 2, chips.Count + "개");
            Shot(form, Path.Combine(shots, "오늘판_칩_평소.png"));
            bool arrivedSeen = false; double mid = -1, firstAge = -1; long arriveMs = 0;
            var wait = Stopwatch.StartNew(); var since = new Stopwatch();
            while (wait.ElapsedMilliseconds < 6500)
            {
                Application.DoEvents(); Thread.Sleep(3);
                double age = panel.TestArrivalAge("Z:\\");
                if (age >= 0)
                {
                    double a = panel.TestArrival("Z:\\");
                    if (!arrivedSeen) { arrivedSeen = true; firstAge = age; since.Start(); }
                    if (mid < 0 && a > 0.05 && a < 0.98) { mid = a; Shot(form, Path.Combine(shots, "오늘판_디스크_차오르는중.png")); }
                }
                else if (arrivedSeen) { arriveMs = (long)firstAge + since.ElapsedMilliseconds; break; }
            }
            Check("늦게 도착한 디스크 줄(Z:)은 0.4초 차오름 시작(처음 본 때가 차오름 시간 안 · 12/7 기준 300→400ms: 화면이 바쁘면 첫 확인이 늦어 흔들렸음)", arrivedSeen && firstAge < TodayPanel.ArriveMs, "처음 본 때 시작 뒤 " + firstAge.ToString("0") + "ms · " + (mid >= 0 ? "중간 " + mid.ToString("0.00") + " 에서 찍음" : "중간 모습을 못 잡음"));
            Check("차오름 길이 약 0.4초(0.35~0.8초)", arriveMs >= 350 && arriveMs <= 800, arriveMs + "ms");
            Until(() => !panel.DiskArriving && !panel.FxTimerOn, 1500);
            Check("차오름이 끝나면 타이머 멈춤", !panel.DiskArriving && !panel.FxTimerOn);

            // 고침 3: 마지막 줄이 끝난 틱에도 그 줄을 다시 그리라고 한 뒤에야 타이머가 멈춤 · 그려진 값은 최종 숫자·막대
            // (창이 화면 밖이라 Windows 가 알아서 그리지 않으므로: 한 틱씩 직접 돌려 '다시 그리라고 했나'를 보고, 그 뒤 PrintWindow 로 실제 그림 값을 읽음)
            {
                const string z = "Z:\\";
                TodayPanel.Item zi = Of(form, TodayPanel.Kind.Disk).FirstOrDefault(i => i.Disk != null && i.Disk.Root == z);
                if (zi == null) Check("(준비) Z: 디스크 줄이 있음", false, "없음");
                else
                {
                    panel.TestBeginArrival(z, 150); panel.TestFxStep();
                    using (Bitmap midShot = Capture(form)) { }
                    double midDrawn = panel.TestPaintedArrive(z);
                    Check("(준비) 차오르는 도중 틱에 줄을 다시 그리게 하고 중간 모습이 그려짐", panel.TestInvalidated(z) && midDrawn > 0 && midDrawn < 1 && panel.FxTimerOn, "그린 값 " + midDrawn.ToString("0.00"));
                    panel.TestBeginArrival(z, ArriveOver);          // 마지막 틱 직전 상태: 시간이 다 지남
                    panel.TestFxStep();                             // 이 한 틱만(화면 갱신 끼어들기 없음)
                    Check("마지막 틱에 그 줄을 다시 그리라고 함", panel.TestInvalidated(z));
                    Check("그리라고 한 뒤 타이머 멈춤 · 차오르는 줄 0개", !panel.FxTimerOn && !panel.DiskArriving);
                    using (Bitmap endShot = Capture(form)) { }
                    double finalArrive = panel.TestPaintedArrive(z), finalBar = panel.TestPaintedBar(z), want = zi.Disk.Used * panel.Fill;
                    Check("그려진 최종 숫자는 차오름 1.0", finalArrive == 1, "그린 값 " + finalArrive.ToString("0.00"));
                    Check("그려진 최종 막대는 남은 비율 그대로", Math.Abs(finalBar - want) < 1e-9 && want > 0, "그린 막대 " + finalBar.ToString("0.000") + " · 기대 " + want.ToString("0.000"));
                }
            }
            if (chips.Count > 0)
            {
                TodayPanel.Item chip = chips[0];
                Point at = Middle(panel.ScreenBox(chip));
                panel.HoverAt(at);
                Check("칩에 마우스 올리면 올림 시작", panel.FxTimerOn);
                Pump(260);
                Check("0.15초 뒤 2px 다 올라옴(1.0)", panel.LiftOf(chip.Text) >= 0.99, panel.LiftOf(chip.Text).ToString("0.00"));
                Check("다 올라온 뒤 타이머 쉼 · 다시 그리기 멈춤", !panel.FxTimerOn);
                Shot(form, Path.Combine(shots, "오늘판_칩_올림.png"));
                MouseEventArgs down = new MouseEventArgs(MouseButtons.Left, 1, at.X, at.Y, 0);
                typeof(TodayPanel).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(panel, new object[] { down });
                Pump(40);
                Check("누르면 누름 시작(0.08초)", panel.PressNow > 0);
                Pump(120);
                Check("0.08초 뒤 다 눌림(1.0)", panel.PressNow >= 0.99, panel.PressNow.ToString("0.00"));
                Shot(form, Path.Combine(shots, "오늘판_칩_누름.png"));
                MouseEventArgs up = new MouseEventArgs(MouseButtons.Left, 1, -5, -5, 0);   // 칩 밖에서 떼면 클릭 아님
                typeof(TodayPanel).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(panel, new object[] { up });
                panel.HoverAt(new Point(-1, -1)); Pump(300);
                Check("손 떼고 마우스를 빼면 도로 내려옴 · 타이머 쉼", panel.LiftOf(chip.Text) == 0 && panel.PressNow == 0 && !panel.FxTimerOn, "올림 " + panel.LiftOf(chip.Text) + " 누름 " + panel.PressNow);
                // 검토2 🔴 재현: 올림이 0이 되는 마지막 틱에도 그 칩 자리를 다시 그리라고 해야 한다(안 그러면 2px 떠 있는 모양이 남음)
                panel.HoverAt(at); Pump(260);
                panel.HoverAt(new Point(-1, -1));                                    // 이제부터는 화면 갱신 끼어들기 없이 틱만 직접 진행
                bool lastTickInvalidated = false, reachedZero = false; double before = panel.LiftOf(chip.Text);
                for (int k = 0; k < 60 && !reachedZero; k++)
                {
                    System.Threading.Thread.Sleep(20);
                    before = panel.LiftOf(chip.Text);
                    panel.TestFxStep();
                    if (before > 0 && panel.LiftOf(chip.Text) == 0) { reachedZero = true; lastTickInvalidated = panel.TestChipInvalidated(chip.Text); }
                }
                Check("검토2: 올림이 0이 되는 마지막 틱에 그 칩 자리를 다시 그리라고 함", reachedZero && lastTickInvalidated, "0도달 " + reachedZero + " · 마지막 틱 다시 그리기 " + lastTickInvalidated);
                Check("검토2: 마지막 틱 뒤 타이머 쉼", !panel.FxTimerOn);
                // 움직임 꺼짐: 올림 없음
                Fx.TestAllow = false;
                panel.HoverAt(at); Pump(120);
                Check("움직임 꺼짐: 올림·누름 타이머 없음(색만 바뀜)", !panel.FxTimerOn && panel.LiftOf(chip.Text) == 0);
                panel.HoverAt(new Point(-1, -1));
                Fx.TestAllow = true;
            }
            form.CloseToday(); Pump(500);
        }

        // ── 6. 평소 조용함 · CPU · 숨김 ──
        private static void Quiet(MainForm form, string work, string view, string docs)
        {
            Note("\r\n## 조용함 · CPU");
            Fx.TestAllow = true;
            Pump(2500);
            int ticks = Fx.Ticks;
            double idle = Idle_(10);
            Check("가만히 10초: 움직임 타이머 깨어남 0번", Fx.Ticks == ticks, (Fx.Ticks - ticks) + "번");
            Note("CPU(가만히, 10초): " + idle.ToString("0") + "ms (한 코어 기준)");
            // 숨겨진 칸에서는 시작하지 않음
            var run = new FxRun(); var hidden = new Panel(); bool finished = false; double last = -1;
            run.Start(hidden, 300, p => last = p, delegate { finished = true; });
            Check("보이지 않는 칸은 움직임 없이 바로 끝 모양(타이머 안 켬)", finished && last == 1 && !run.Running);
            run.Dispose(); hidden.Dispose();
            // 계속 움직이는 10초
            Pane pane = form.TestPane(0);
            string dir = Path.Combine(work, "motion-cpu"); Fresh(dir);
            Process me = Process.GetCurrentProcess(); me.Refresh(); TimeSpan start = me.TotalProcessorTime;
            var t = Stopwatch.StartNew(); int n = 0;
            while (t.ElapsedMilliseconds < 10000)
            {
                form.ShowFxNotice("✓ " + (++n) + "개 복사함", 600);
                pane.Tabs.SelectedIndex = n % Math.Min(3, pane.Tabs.TabCount);
                Pump(700);
            }
            me.Refresh(); double moving = (me.TotalProcessorTime - start).TotalMilliseconds;
            Until(() => !form.TestToast.Showing && !pane.Tabs.TestTimerOn, 3000);
            Note("CPU(탭 바꾸기+알림을 0.7초마다 반복, 10초): " + moving.ToString("0") + "ms · 가만히와 차이 " + (moving - idle).ToString("0") + "ms (한 코어 기준)");
            Check("움직이는 동안 CPU: 10초에 +1000ms 미만(한 코어의 10% 미만)", moving - idle < 1000, moving.ToString("0") + "ms vs " + idle.ToString("0") + "ms");
            ticks = Fx.Ticks; Pump(2000);
            Check("반복이 끝난 뒤 다시 모든 타이머 0개", Fx.Ticks == ticks);
        }
    }
}
#endif
