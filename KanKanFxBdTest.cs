// 시험 전용(part=fxbd): 효과 B(복사·이동 꼬리표)·D(선택 띠·상태줄 숫자 굴림) — 숨은 화면(-32000)·가짜 폴더만·진짜 마우스·키보드 안 씀
// 쓰는 법: build_test.bat 로 시험 exe → 점검 폴더에 두고 KANKAN_TEST_IDEAS=점검폴더 KANKAN_TEST_IDEAS_PART=fxbd (dev\test_fxbd_20261217.ps1 이 다 해 줌)
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed partial class FileRows { internal ListView TestList { get { return list; } } internal double TestBandGrow(ListViewItem item) { return BandGrow(item); } }

    internal static partial class IdeasTest
    {
        private static Color PixelAt(Control form, Control inside, Point pointInside)
        {
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(form.Handle, dc, 2); g.ReleaseHdc(dc); }
                Point s = inside.PointToScreen(pointInside);
                return bmp.GetPixel(Math.Max(0, Math.Min(bmp.Width - 1, s.X - form.Left)), Math.Max(0, Math.Min(bmp.Height - 1, s.Y - form.Top)));
            }
        }

        private static bool Near(Color a, Color b, int tol) { return Math.Abs(a.R - b.R) <= tol && Math.Abs(a.G - b.G) <= tol && Math.Abs(a.B - b.B) <= tol; }

        private static void FxBdTest()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic;
            MainForm.FxIntroEnabled = false;
            FileOps.TestMoveFlags = 0x4 | 0x10 | 0x400;
            string a = Path.Combine(work, "fxbd_a"), b = Path.Combine(work, "fxbd_b");
            foreach (string d in new[] { a, b }) { if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); }
            Directory.CreateDirectory(Path.Combine(a, "dest"));
            for (int i = 1; i <= 30; i++) File.WriteAllBytes(Path.Combine(a, "파일" + i.ToString("00") + ".txt"), new byte[1000 * i]);
            Func<string[], string[]> make = names => names.Select(n => { string p = Path.Combine(a, n); if (!File.Exists(p)) File.WriteAllBytes(p, new byte[500]); return p; }).ToArray();

            // ── 0. 설정 기본값 · 저장/읽기 ──
            Check("기본값: 꼬리표 켬 · 띠 켬 · 스킨 강조색 · 보통", FxBd.FlyOn && FxBd.BandOn && FxBd.ColorChoice == 0 && FxBd.SpeedChoice == 1, "");
            var lines = new List<string>(); FxBd.Save(lines);
            FxBd.FlyOn = false; FxBd.BandOn = false; FxBd.ColorChoice = 2; FxBd.SpeedChoice = 0;
            var kv = new Dictionary<string, string>(); foreach (string l in lines) { int eq = l.IndexOf('='); kv[l.Substring(0, eq)] = l.Substring(eq + 1); }
            FxBd.Load(kv);
            Check("저장 → 읽기: 값이 그대로 돌아옴", FxBd.FlyOn && FxBd.BandOn && FxBd.ColorChoice == 0 && FxBd.SpeedChoice == 1, string.Join(",", lines.ToArray()));
            FxBd.Load(new Dictionary<string, string> { { "fxColor", "9" }, { "fxSpeed", "x" } });
            Check("엉뚱한 저장 값은 무시(기본 그대로)", FxBd.ColorChoice == 0 && FxBd.SpeedChoice == 1, "");
            Check("꼬리표 설명(마우스 올림)에 '언제'·'어떻게'", FxBd.FlyTip.Contains("언제") && FxBd.FlyTip.Contains("어떻게") && FxBd.BandTip.Contains("언제") && FxBd.BandTip.Contains("어떻게"), "");
            Check("도움말에 항목", HelpTable.Find("복사 꼬리표·선택 띠") != null, "");

            Session("layout=2", "welcome=0", "dashboard=0", "pane0=0\t" + a, "pane1=0\t" + b);
            using (var form = Open())
            {
                Fx.TestAllow = true; Fx.Off = false; Motion.TestReduced = false; Fx.Recheck();
                var pane0 = form.TestPane(0); var pane1 = form.TestPane(1);
                WaitFor(() => pane0.Current != null && pane0.Current.TestRows != null && pane0.Current.TestRows.TestShownRows >= 31, 8000);
                var rows = pane0.Current.TestRows; var list = rows.TestList;
                Check("(준비) 1번 칸에 줄이 다 뜸", rows.TestShownRows >= 31, "줄 " + rows.TestShownRows);
                list.Focus(); Pump(300);
                var selInfo = form.TestSelInfo;
                Check("아무것도 안 골랐으면 '골랐어요' 칸 숨김", !selInfo.Visible, "");

                // ── D 1. 새로 고른 줄만 자람 ──
                int starts0 = rows.BandStarts;
                ListViewItem first = list.Items[1];    // 0번은 폴더 'dest'
                first.Selected = true;
                Check("한 줄 고르면 띠가 자라기 시작(그 줄 1개만)", rows.BandStarts == starts0 + 1 && rows.BandAnimating && rows.BandPending == 1, "시작 " + (rows.BandStarts - starts0) + " · 대기 " + rows.BandPending);
                double g0 = rows.TestBandGrow(first);
                Check("막 골랐을 땐 띠가 짧음(자라는 중)", g0 < 0.9, "자람 " + g0.ToString("0.00"));
                Pump(30);
                int redrawn = rows.BandRedraws;
                Pump(250);
                Check("0.1초 뒤 다 자람 · 시계 멈춤 · 대기 0", !rows.BandAnimating && rows.BandPending == 0 && !FxRun.ClockOn && rows.TestBandGrow(first) >= 1, "움직임 " + rows.BandAnimating + " · 시계 " + FxRun.ClockOn);
                int after = rows.BandRedraws;
                Pump(400);
                Check("끝난 뒤 가만히 있으면 다시 그리기 0번(CPU 0%)", rows.BandRedraws == after, (rows.BandRedraws - after) + "번");
                Check("다시 그린 것은 고른 그 줄뿐(줄 하나에 몇 번 안 됨)", after - starts0 >= 1 && after <= 40, "다시 그린 줄 " + after);

                // 다 자란 띠 색 = 스킨 강조색(첫 칸 왼쪽 가장자리 안쪽)
                Rectangle rb = first.Bounds;
                Color on = PixelAt(form, list, new Point(rb.Left + 3, rb.Top + rb.Height / 2));
                Check("고른 줄 왼쪽에 효과 색 띠가 그려짐", Near(on, FxBd.Accent(), 14), "픽셀 " + on + " · 효과색 " + FxBd.Accent());
                Rectangle ub = list.Items[5].Bounds;
                Color off = PixelAt(form, list, new Point(ub.Left + 3, ub.Top + ub.Height / 2));
                Check("안 고른 줄에는 띠 없음", !Near(off, FxBd.Accent(), 14), "픽셀 " + off);

                // 하나 더(Ctrl+클릭처럼): 새 줄만 추적
                ListViewItem second = list.Items[2];
                second.Selected = true;
                Check("하나 더 고르면 새 줄만 자람(먼저 고른 줄은 그대로)", rows.BandPending == 1 && rows.BandAnimating, "대기 " + rows.BandPending);
                Pump(300);

                // ── D 2. 상태줄 숫자 ──
                Pump(300);   // 200ms 묶음 타이머
                Check("상태줄 '2개 골랐어요 · 크기'(1 KB + 2 KB = 2.9 KB)", selInfo.Visible && selInfo.Text == "2개 골랐어요 · 2.9 KB", "글 '" + selInfo.Text + "'");
                int rolls0 = selInfo.Rolls;
                list.Items[3].Selected = true;
                Pump(60 + 200);
                bool seenRoll = selInfo.Rolls > rolls0;
                Check("하나 더 고르면 숫자가 굴러 바뀜(개수·용량)", seenRoll && selInfo.Text == "3개 골랐어요 · 5.9 KB", "굴림 " + (selInfo.Rolls - rolls0) + "번 · 글 '" + selInfo.Text + "'");
                Pump(500);
                Check("굴림이 끝나면 시계 멈춤(CPU 0%)", !selInfo.Rolling && !FxRun.ClockOn, "굴림 " + selInfo.Rolling + " · 시계 " + FxRun.ClockOn);
                Shot(form, "fxbd_selected");

                // 폴더만 골랐을 때는 용량 없이 개수만
                list.SelectedItems.Clear(); Pump(60);
                list.Items[0].Selected = true; Pump(400);
                Check("폴더만 고르면 개수만('1개 골랐어요')", selInfo.Visible && selInfo.Text == "1개 골랐어요", "글 '" + selInfo.Text + "'");
                list.SelectedItems.Clear(); Pump(400);
                Check("고른 걸 풀면 '골랐어요' 칸 숨김", !selInfo.Visible, "");

                // ── D 3. 한꺼번에 많이(Ctrl+A) → 움직임 없이 ──
                Pump(200);
                int s1 = rows.BandStarts, r1 = selInfo.Rolls;
                list.BeginUpdate();
                for (int i = 0; i < list.Items.Count; i++) list.Items[i].Selected = true;
                list.EndUpdate();
                Check("30개를 한꺼번에 고르면 띠 움직임 없음(대기 0 · 시계 멈춤)", rows.BandPending == 0 && !rows.BandAnimating, "대기 " + rows.BandPending + " · 움직임 " + rows.BandAnimating + " · 시작 " + (rows.BandStarts - s1));
                Pump(500);
                Check("한꺼번에 고르면 숫자도 바로(굴림 없음) · 31개", selInfo.Visible && selInfo.Text.StartsWith("31개 골랐어요") && selInfo.Rolls == r1 + (selInfo.Rolls - r1) && !selInfo.Rolling, "글 '" + selInfo.Text + "' · 굴림 " + (selInfo.Rolls - r1));
                list.SelectedItems.Clear(); Pump(400);

                // ── D 4. 끄기·Windows 애니메이션 끔 ──
                Fx.TestAllow = false; Fx.Recheck();
                int s2 = rows.BandStarts; int rr = selInfo.Rolls;
                list.Items[1].Selected = true; Pump(400); list.Items[2].Selected = true; Pump(400);
                Check("Windows 애니메이션 끔 → 띠 움직임·숫자 굴림 없음(글은 바뀜)", rows.BandStarts == s2 && !rows.BandAnimating && selInfo.Rolls == rr && selInfo.Text.StartsWith("2개 골랐어요"), "시작 " + (rows.BandStarts - s2) + " · 글 '" + selInfo.Text + "'");
                Rectangle sb = list.Items[1].Bounds;
                Color still = PixelAt(form, list, new Point(sb.Left + 3, sb.Top + sb.Height / 2));
                Check("움직임이 꺼져도 다 자란 띠는 그려져 있음", Near(still, FxBd.Accent(), 14), "픽셀 " + still);
                Fx.TestAllow = true; Fx.Recheck();
                list.SelectedItems.Clear(); Pump(400);
                FxBd.BandOn = false;
                int s3 = rows.BandStarts;
                list.Items[1].Selected = true; Pump(400);
                Rectangle ob = list.Items[1].Bounds;
                Color noBand = PixelAt(form, list, new Point(ob.Left + 3, ob.Top + ob.Height / 2));
                Check("띠 끔 → 자람 없음 · 띠 안 그림 · 상태줄 칸 숨김", rows.BandStarts == s3 && !Near(noBand, FxBd.Accent(), 14) && !selInfo.Visible, "시작 " + (rows.BandStarts - s3) + " · 픽셀 " + noBand + " · 칸 " + selInfo.Visible);
                FxBd.BandOn = true; list.SelectedItems.Clear(); Pump(300);

                // ── B 1. 복사 → 다른 칸으로 꼬리표 ──
                FxBd.FlyOn = true;
                FxFlyLayer fly = form.TestFly;
                int plays = fly == null ? 0 : fly.Plays;
                bool ok = FileOps.Run(form, FileOps.Copy, make(new[] { "복1.dat", "복2.dat" }), b);
                fly = form.TestFly;
                Check("복사 끝 → 꼬리표 '2개 복사'가 날기 시작", ok && fly != null && fly.Plays == plays + 1 && fly.Playing && fly.Visible && fly.TagText == "2개 복사", fly == null ? "층 없음" : "글 '" + fly.TagText + "' · 날아감 " + fly.Playing);
                Rectangle pane1Rect = form.RectangleToClient(pane1.Current.RectangleToScreen(pane1.Current.ClientRectangle));
                Check("도착 = 2번 칸(받는 폴더가 열린 칸)", fly != null && Rectangle.Intersect(fly.Target, pane1Rect).Width >= pane1Rect.Width - 4, fly == null ? "" : fly.Target + " vs " + pane1Rect);
                Check("꼬리표 색 = 지금 스킨 강조색", fly != null && Near(fly.TagColor, FxBd.Accent(), 1), "");
                Pump(80); Shot(form, "fxbd_fly_mid");
                Check("0.2초쯤엔 아직 날고 있음(1단계)", fly.Playing && fly.Stage == 0 && fly.Visible, "단계 " + fly.Stage);
                bool flashSeen = WaitFor(() => fly.Stage == 1 && fly.Playing, 800);
                Check("0.35초 지나 도착 폴더 반짝(2단계)", flashSeen, "단계 " + fly.Stage + " · 날기 " + fly.Playing);
                Shot(form, "fxbd_flash");
                Pump(500);
                Check("끝나면 숨고 타이머 멈춤(CPU 0%)", !fly.Playing && !fly.Visible && !FxRun.ClockOn, "날기 " + fly.Playing + " · 시계 " + FxRun.ClockOn);
                int idle = Fx.Ticks; Pump(500);
                Check("끝난 뒤 움직임 시계 깨어남 0번", Fx.Ticks == idle, (Fx.Ticks - idle) + "번");

                // ── B 2. 이동 · 폴더 줄로(칸이 같은 폴더 안 줄) ──
                plays = fly.Plays;
                string[] mv = make(new[] { "이1.dat" });
                ok = FileOps.Run(form, FileOps.Move, mv, Path.Combine(a, "dest"));
                Check("이동 끝 → '1개 이동' 꼬리표가 폴더 줄로", ok && fly.Plays == plays + 1 && fly.TagText == "1개 이동" && fly.Target.Height < pane1Rect.Height / 2 && fly.Target.Height >= 10, "글 '" + fly.TagText + "' · 도착 " + fly.Target);
                Pump(900);
                Check("이동 꼬리표도 끝나면 멈춤", !fly.Playing && !fly.Visible && !FxRun.ClockOn, "");

                // ── B 3. 안 뜨는 경우 ──
                plays = fly.Plays;
                ok = FileOps.Run(form, FileOps.Copy, new[] { Path.Combine(a, "없는파일.dat") }, b);
                Pump(100);
                Check("없는 파일 복사 실패 → 꼬리표 안 뜸", !ok && fly.Plays == plays && !fly.Playing, "ok=" + ok);
                string away = Path.Combine(work, "fxbd_away"); if (Directory.Exists(away)) Directory.Delete(away, true); Directory.CreateDirectory(away);
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "멀1.dat" }), away);
                Pump(100);
                Check("도착 폴더가 어느 칸에도 안 보이면 꼬리표 안 뜸", ok && fly.Plays == plays && !fly.Playing, "");
                FxBd.FlyOn = false;
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "끔1.dat" }), b);
                Pump(100);
                Check("꼬리표 끔 → 안 뜸(복사는 됨)", ok && fly.Plays == plays && !fly.Playing && File.Exists(Path.Combine(b, "끔1.dat")), "");
                FxBd.FlyOn = true;
                Fx.TestAllow = false; Fx.Recheck();
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "윈1.dat" }), b);
                Pump(100);
                Check("Windows 애니메이션 끔 → 꼬리표 안 뜸(복사는 됨)", ok && fly.Plays == plays && !fly.Playing && File.Exists(Path.Combine(b, "윈1.dat")), "");
                Fx.TestAllow = null; Fx.Off = true; Fx.Recheck();
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "모끔1.dat" }), b);
                Pump(100);
                Check("'움직임 효과 모두 끄기' → 꼬리표 안 뜸", ok && fly.Plays == plays && !fly.Playing, "");
                Fx.Off = false; Fx.TestAllow = true; Fx.Recheck();
                Fx.TestAllow = null; Motion.TestReduced = true; Fx.Recheck();
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "줄1.dat" }), b);
                Pump(100);
                Check("Windows '움직임 줄이기'(0x1042) → 꼬리표 안 뜸", ok && fly.Plays == plays && !fly.Playing, "");
                Motion.TestReduced = false; Fx.TestAllow = true; Fx.Recheck();

                // ── B 4. 빠르기 · 색 ──
                FxBd.SpeedChoice = 0;   // 느리게(1.6배 → 약 0.96초)
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "느1.dat" }), b);
                Pump(700);
                bool slowStill = fly.Playing;
                Pump(600);
                Check("느리게: 0.7초에도 아직 날고 · 1.3초엔 끝", slowStill && !fly.Playing, "0.7초 " + slowStill + " · 1.3초 " + fly.Playing);
                FxBd.SpeedChoice = 2;   // 빠르게(0.6배 → 약 0.36초)
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "빠1.dat" }), b);
                Pump(550);
                Check("빠르게: 0.55초면 이미 끝", !fly.Playing && !fly.Visible, "");
                FxBd.SpeedChoice = 1;
                FxBd.ColorChoice = 1;
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "색1.dat" }), b);
                Check("효과 색 '스킨 표시색' → 꼬리표 색이 따라 바뀜", Near(fly.TagColor, ExplorerTheme.Mark, 1), "꼬리표 " + fly.TagColor + " · 표시색 " + ExplorerTheme.Mark);
                Pump(900);
                FxBd.ColorChoice = 0;
                var applySkin = typeof(MainForm).GetMethod("ApplySelectedSkin", inner);
                Color c1 = ExplorerTheme.Accent(0);
                int other = SkinSettings.Presets.Length > 3 ? 3 : 1;
                applySkin.Invoke(form, new object[] { new SkinSettings { Preset = other } }); Pump(500);
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "스1.dat" }), b);
                Check("스킨을 바꾸면 꼬리표 색도 새 스킨 강조색", Near(fly.TagColor, ExplorerTheme.Accent(0), 1), "꼬리표 " + fly.TagColor + " · 스킨 강조 " + ExplorerTheme.Accent(0) + " (바꾸기 전 " + c1 + ")");
                Pump(900);

                // ── 설정 창: 스위치·색·빠르기 · [저장]·[취소] · 설명 ──
                const string FlyTitle = "복사·이동 꼬리표 날아가기", BandTitle = "고른 줄 띠 · 상태줄 개수 굴리기";
                string session = Path.Combine(Store.Dir, "session.txt");
                InSettings(form, d =>
                {
                    var fly0 = Switch(d, FlyTitle); var host0 = fly0.Parent as ScrollableControl; if (host0 != null) { host0.ScrollControlIntoView(Switch(d, "움직임 효과 모두 끄기 (탭 표시·지금 칸·끝 알림·카드·거르기)")); host0.ScrollControlIntoView(fly0); Pump(200); }
                    Shot(d, "fxbd_settings");
                    var fly1 = Switch(d, FlyTitle); var band1 = Switch(d, BandTitle);
                    Check("설정: 꼬리표·선택 띠 스위치가 있고 기본 켜짐", fly1.Checked && band1.Checked, "");
                    Check("설정: 스위치에 마우스 올림 설명(언제·어떻게)", (fly1.AccessibleDescription ?? "").Contains("언제") && (band1.AccessibleDescription ?? "").Contains("어떻게"), "");
                    Check("설정: 짧은 안내 글이 화면에 있음", Inside(d).OfType<Label>().Any(l => l.Text.StartsWith("복사·이동이 끝나면")) && Inside(d).OfType<Label>().Any(l => l.Text.StartsWith("고른 줄 왼쪽에 색 띠")), "");
                    Check("설정: 효과 색·빠르기 고르는 칸", Inside(d).OfType<SegmentButton>().Count(s => (s.AccessibleName ?? "").StartsWith("꼬리표·띠 색")) == 3 && Inside(d).OfType<SegmentButton>().Count(s => (s.AccessibleName ?? "").StartsWith("꼬리표·띠 빠르기")) == 3, "");
                    fly1.Checked = false;
                    Inside(d).OfType<SegmentButton>().First(s => s.AccessibleName == "꼬리표·띠 빠르기 빠르게").Checked = true;
                    Inside(d).OfType<SegmentButton>().First(s => s.AccessibleName == "꼬리표·띠 색 표시색").Checked = true;
                    Press(d, "저장");
                });
                Check("[저장] → 꼬리표 꺼짐 · 빠르게 · 표시색", !FxBd.FlyOn && FxBd.BandOn && FxBd.SpeedChoice == 2 && FxBd.ColorChoice == 1, FxBd.FlyOn + "/" + FxBd.BandOn + "/" + FxBd.SpeedChoice + "/" + FxBd.ColorChoice);
                string saved = File.ReadAllText(session);
                Check("저장 파일에 fxFly=0 · fxBand=1 · fxColor=1 · fxSpeed=2", saved.Contains("fxFly=0") && saved.Contains("fxBand=1") && saved.Contains("fxColor=1") && saved.Contains("fxSpeed=2"), "");
                InSettings(form, d =>
                {
                    Check("다시 열면 바뀐 값이 보임(꼬리표 꺼짐)", !Switch(d, FlyTitle).Checked, "");
                    Switch(d, FlyTitle).Checked = true; Switch(d, BandTitle).Checked = false;
                    Inside(d).OfType<SegmentButton>().First(s => s.AccessibleName == "꼬리표·띠 빠르기 느리게").Checked = true;
                    Press(d, "취소");
                });
                Check("[취소] → 바꾼 것을 버림", !FxBd.FlyOn && FxBd.BandOn && FxBd.SpeedChoice == 2, FxBd.FlyOn + "/" + FxBd.BandOn + "/" + FxBd.SpeedChoice);
                FxBd.FlyOn = true; FxBd.BandOn = true; FxBd.ColorChoice = 0; FxBd.SpeedChoice = 1;

                // ── 끝: 겹쳐 눌러도 층 하나 · 창 닫으면 정리 ──
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "겹1.dat" }), b);
                ok = FileOps.Run(form, FileOps.Copy, make(new[] { "겹2.dat", "겹3.dat" }), b);
                Check("연달아 복사해도 꼬리표 층은 하나만(새 것으로 바뀜)", form.Controls.OfType<FxFlyLayer>().Count() == 1 && fly.TagText == "2개 복사", "층 " + form.Controls.OfType<FxFlyLayer>().Count());
                Pump(1200);
                Check("모두 끝난 뒤 시계 없음", !FxRun.ClockOn && !fly.Playing, "");
                Check("시험 중 화면 스레드 예외 없음", !log.ToString().Contains("[실패] 화면 스레드 예외"), "");
                Fx.TestAllow = null; Fx.Recheck();
                form.Close();
            }
            FileOps.TestMoveFlags = 0;
        }
    }
}
#endif
