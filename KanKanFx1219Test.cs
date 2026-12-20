// 시험 전용(part=fx1219): 12/19 05시 채택 — 안 보이는 탭 감시 쉬기 · 선택 뒤집기 · 되돌린 줄 펼침 효과. 숨은 화면·가짜 폴더만 · 진짜 마우스·키보드 안 씀
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed partial class FileRows
    {
        internal bool TestWatchPaused { get { return watchPaused; } }
        internal bool TestInvert() { return InvertSelection(); }
        internal void TestApplyOrder(ListOrder order) { ApplyOrder(order); }
    }

    internal static partial class IdeasTest
    {
        private static void Fx1219Test()
        {
            MainForm.FxIntroEnabled = false;
            string a = Path.Combine(work, "fx1219_a"), empty = Path.Combine(work, "fx1219_empty");
            foreach (string d in new[] { a, empty }) { if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); }
            for (int i = 1; i <= 12; i++) File.WriteAllBytes(Path.Combine(a, "파일" + i.ToString("00") + ".txt"), new byte[100 * i]);

            Check("선택 뒤집기 단축키 기본 Ctrl+Shift+I", Shortcuts.Of(Shortcuts.Invert) == (Keys.Control | Keys.Shift | Keys.I) && Shortcuts.Text(Shortcuts.Invert) == "Ctrl+Shift+I", Shortcuts.Text(Shortcuts.Invert));
            int dup = Shortcuts.All.Count(s => s.Keys == Shortcuts.Of(Shortcuts.Invert));
            Check("다른 단축키와 안 겹침", dup == 1, "같은 키 " + dup + "개");
            Check("도움말에 항목", HelpTable.Find("선택 뒤집기") != null, "");

            Session("layout=2", "welcome=0", "dashboard=0", "pane0=0\t" + a, "pane1=0\t" + empty);
            using (var form = Open())
            {
                Fx.TestAllow = true; Fx.Off = false; Motion.TestReduced = false; Fx.Recheck();
                var pane0 = form.TestPane(0); var pane1 = form.TestPane(1);
                WaitFor(() => pane0.Current != null && pane0.Current.TestRows != null && pane0.Current.TestRows.TestShownRows >= 12, 8000);
                WaitFor(() => pane1.Current != null && pane1.Current.TestRows != null, 8000);
                var rows = pane0.Current.TestRows; var list = rows.TestList;
                Check("(준비) 줄 12개", rows.TestShownRows == 12, "줄 " + rows.TestShownRows);

                // ── 항목 5: 선택 뒤집기 ──
                list.Items[0].Selected = true; list.Items[1].Selected = true; Pump(100);
                bool did = rows.TestInvert(); Pump(100);
                Check("뒤집기: 2개 골랐던 걸 뒤집으면 10개", did && list.SelectedIndices.Count == 10 && !list.Items[0].Selected && !list.Items[1].Selected && list.Items[2].Selected, "고른 줄 " + list.SelectedIndices.Count);
                rows.TestInvert(); Pump(100);
                Check("한 번 더 뒤집으면 처음 그대로(2개)", list.SelectedIndices.Count == 2 && list.Items[0].Selected && list.Items[1].Selected, "고른 줄 " + list.SelectedIndices.Count);
                list.SelectedItems.Clear(); Pump(50);
                rows.TestInvert(); Pump(100);
                Check("아무것도 안 골랐으면 전부 고름", list.SelectedIndices.Count == 12, "고른 줄 " + list.SelectedIndices.Count);
                Pump(400);
                var info = form.TestSelInfo;
                Check("상태줄 '12개 골랐어요' 바로 갱신", info.Visible && info.Text.StartsWith("12개 골랐어요"), "글 '" + info.Text + "'");
                rows.TestInvert(); Pump(400);
                Check("전부 골랐다 뒤집으면 0개 · 상태줄 숨김", list.SelectedIndices.Count == 0 && !info.Visible, "고른 줄 " + list.SelectedIndices.Count);
                var rows1 = pane1.Current.TestRows;
                Check("빈 폴더에서는 뒤집기 안 됨(비활성)", rows1 != null && !rows1.HasRows && !rows1.TestInvert(), "");

                // ── 항목 3: 안 보이는 탭 감시 쉬기 ──
                Check("보이는 탭은 감시 중", !rows.TestWatchPaused, "");
                Pump(300);
                rows.Visible = false; Pump(50);
                Check("안 보이는 탭이면 감시 멈춤", rows.TestWatchPaused, "");
                File.WriteAllBytes(Path.Combine(a, "새파일.txt"), new byte[10]);
                Pump(1500);
                Check("멈춘 동안은 목록이 안 바뀜(새 파일 없음)", rows.TestShownRows == 12, "줄 " + rows.TestShownRows);
                rows.Visible = true;
                WaitFor(() => rows.TestShownRows == 13, 4000);
                Check("다시 보이면 한 번 새로 고쳐서 새 파일이 보임", !rows.TestWatchPaused && rows.TestShownRows == 13, "줄 " + rows.TestShownRows);
                File.WriteAllBytes(Path.Combine(a, "새파일2.txt"), new byte[10]);
                WaitFor(() => rows.TestShownRows == 14, 4000);
                Check("다시 보인 뒤에는 감시가 돌아와 바로 반영", rows.TestShownRows == 14, "줄 " + rows.TestShownRows);

                // ── 항목 9: 되돌린 줄 펼침 효과 ──
                string r1 = Path.Combine(a, "파일03.txt"), r2 = Path.Combine(a, "파일04.txt");
                int starts0 = rows.RevealStarts;
                FxReveal.Note(new[] { r1, r2 });
                rows.LoadFolder(a, false);
                WaitFor(() => rows.RevealStarts > starts0, 4000);
                Check("되돌린 2줄에 펼침 효과 시작(한 번)", rows.RevealStarts == starts0 + 1 && rows.RevealAnimating && rows.RevealPending == 2, "시작 " + (rows.RevealStarts - starts0) + " · 대기 " + rows.RevealPending);
                Pump(300);
                Check("0.3초쯤엔 아직 배경이 남는 중(효과 진행)", rows.RevealAnimating, "");
                Pump(1500);
                Check("1.5초 뒤 끝 · 시계 멈춤(CPU 0%)", !rows.RevealAnimating && rows.RevealPending == 0 && !FxRun.ClockOn, "움직임 " + rows.RevealAnimating + " · 시계 " + FxRun.ClockOn);
                int starts1 = rows.RevealStarts;
                rows.LoadFolder(a, false); Pump(800);
                Check("같은 줄은 두 번 펼치지 않음", rows.RevealStarts == starts1, "");
                var many = new List<string>(); for (int i = 1; i <= 11; i++) many.Add(Path.Combine(a, "파일" + i.ToString("00") + ".txt"));
                FxReveal.Note(many); rows.LoadFolder(a, false); Pump(600);
                Check("11줄 넘게 되돌리면 효과 없이 바로 나타남", rows.RevealStarts == starts1 && !rows.RevealAnimating, "시작 " + (rows.RevealStarts - starts1));
                FxReveal.Forget();
                Fx.TestAllow = false; Fx.Recheck();
                FxReveal.Note(new[] { r1 }); rows.LoadFolder(a, false); Pump(600);
                Check("움직임 효과를 끄면 효과 없음", rows.RevealStarts == starts1 && !rows.RevealAnimating, "");
                Fx.TestAllow = true; Fx.Recheck(); FxReveal.Forget();

                // ── 13시 #5: 정렬 변경 시 목록 차르르 다시 깔기 ──
                FileRows.SortCascadeOn = true;
                list.SelectedItems.Clear();
                list.Items[2].Selected = true;
                string keepSel = list.Items[2].Tag as string;
                int sc0 = rows.SortCascadeStarts;
                rows.TestApplyOrder(new ListOrder(0, true));
                Check("정렬 바꾸면 차르르 효과 시작(보이는 줄만)", rows.SortCascadeStarts == sc0 + 1 && rows.SortCascadeAnimating && rows.SortCascadeRows > 0, "시작 " + (rows.SortCascadeStarts - sc0) + " · 줄 " + rows.SortCascadeRows);
                Check("정렬 뒤에도 고른 줄 유지", rows.SelectedPaths().Length == 1 && String.Equals(rows.SelectedPaths()[0], keepSel, StringComparison.OrdinalIgnoreCase), String.Join(",", rows.SelectedPaths()));
                Pump(350);
                Check("0.2초 뒤 정렬 효과 끝 · 시계 멈춤", !rows.SortCascadeAnimating && rows.SortCascadeRows == 0 && !FxRun.ClockOn, "움직임 " + rows.SortCascadeAnimating + " · 시계 " + FxRun.ClockOn);
                int sc1 = rows.SortCascadeStarts;
                FileRows.SortCascadeOn = false;
                rows.TestApplyOrder(new ListOrder(0, false)); Pump(100);
                Check("정렬 효과 스위치 끄면 즉시 정렬", rows.SortCascadeStarts == sc1 && !rows.SortCascadeAnimating, "");
                FileRows.SortCascadeOn = true;
                Fx.TestAllow = false; Fx.Recheck();
                rows.TestApplyOrder(new ListOrder(1, true)); Pump(100);
                Check("움직임 효과 끄면 정렬 효과 없음", rows.SortCascadeStarts == sc1 && !rows.SortCascadeAnimating, "");
                Fx.TestAllow = null; Fx.Recheck();

                // ── 14시 #3: 오래 안 본 탭 목록 비우기(재우기) → 돌아오면 다시 채우기 ──
                list.SelectedItems.Clear();
                list.Items[1].Selected = true;
                string sleepSel = list.Items[1].Tag as string;
                rows.Visible = false; Pump(50);
                Check("10분 전에는 탭 안 재움", !rows.SleepIfIdle(DateTime.UtcNow.AddMinutes(5)) && !rows.IsSlept && rows.TestShownRows > 0, "줄 " + rows.TestShownRows);
                bool didSleep = rows.SleepIfIdle(DateTime.UtcNow.AddMinutes(11));
                Check("10분 넘게 안 본 탭은 목록 비움(재우기)", didSleep && rows.IsSlept && rows.TestShownRows == 0, "줄 " + rows.TestShownRows);
                TabViewState savedView = rows.CaptureTabView();
                Check("재운 상태에서도 세션 저장용 선택 정보 유지", savedView != null && savedView.Selection.Length == 1 && String.Equals(savedView.Selection[0], sleepSel, StringComparison.OrdinalIgnoreCase), "");
                rows.Visible = true;
                WaitFor(() => !rows.IsSlept && rows.TestShownRows >= 14, 4000);
                Check("재운 탭을 다시 누르면 목록 다시 채우고 선택 복원", !rows.IsSlept && rows.TestShownRows >= 14 && rows.SelectedPaths().Length == 1 && String.Equals(rows.SelectedPaths()[0], sleepSel, StringComparison.OrdinalIgnoreCase), "줄 " + rows.TestShownRows);

                // ── v1.9.7 검증: 빼기 3종 · 미리보기 자리 · 로딩 카드 · 미디어 · 2,000파일 부드러운 휠 ──
                Check("v1.9.7 F5/F6 복사·이동 비활성 · 한국어 전용", !form.SendWithF5F6 && form.RefreshKeyText == "F5" && !L.English && L.Setting == "ko", "");
                bool hasTagBar = rows.Controls.Cast<Control>().Any(c => (c.AccessibleName ?? "").Contains("색 태그"));
                Check("v1.9.7 상단 색 태그 칩 바 제거됨", !hasTagBar, "");
                rows.TestMenu.Show(rows, new System.Drawing.Point(-30000, -30000)); Pump(60);
                bool hasTagMenu = rows.TestMenu.Items.Cast<ToolStripItem>().Any(i => (i.Text ?? "").Contains("색 태그"));
                bool hasMemoMenu = rows.TestMenu.Items.Cast<ToolStripItem>().Any(i => (i.Text ?? "").Contains("메모"));
                rows.TestMenu.Close();
                Check("v1.9.7 오른쪽 메뉴 색 태그 제거 · 파일 메모 유지", !hasTagMenu && hasMemoMenu, "");

                // 미리보기 위치 전환(왼쪽·오른쪽·아래·따로 창) + 화면 배치 [취소]/[저장]
                form.ApplyScreenLayout(new ScreenLayoutState { Preview = "left", Tree = "show", Func = "bottom", Status = "show", Icons = "text" }, false); Pump(150);
                Check("v1.9.7 미리보기 왼쪽 자리 전환", form.CurrentScreenLayout().Preview == "left", form.CurrentScreenLayout().Preview);
                form.ApplyScreenLayout(new ScreenLayoutState { Preview = "bottom", Tree = "show", Func = "bottom", Status = "show", Icons = "text" }, false); Pump(150);
                Check("v1.9.7 미리보기 아래 자리 전환", form.CurrentScreenLayout().Preview == "bottom", form.CurrentScreenLayout().Preview);
                form.ApplyScreenLayout(new ScreenLayoutState { Preview = "float", Tree = "show", Func = "bottom", Status = "show", Icons = "text" }, false); Pump(150);
                Check("v1.9.7 미리보기 따로 창 전환", form.CurrentScreenLayout().Preview == "float", form.CurrentScreenLayout().Preview);
                form.ApplyScreenLayout(new ScreenLayoutState { Preview = "right", Tree = "show", Func = "bottom", Status = "show", Icons = "text" }, false); Pump(150);
                Check("v1.9.7 미리보기 오른쪽 복귀", form.CurrentScreenLayout().Preview == "right", form.CurrentScreenLayout().Preview);

                // 미리보기 로딩 카드·미디어·미지원 안내 검증
                var pvField = typeof(MainForm).GetField("preview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var pv = pvField.GetValue(form) as PreviewPanel;
                var ptField = typeof(MainForm).GetField("previewTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var ptimer = ptField.GetValue(form) as Timer;
                if (ptimer != null) ptimer.Stop();
                if (!pv.Visible) { typeof(MainForm).GetMethod("TogglePreview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(form, null); if (ptimer != null) ptimer.Stop(); Pump(150); }
                string wavPath = Path.Combine(a, "sample_tone.wav");
                using (var fs = File.Create(wavPath))
                using (var bw = new BinaryWriter(fs))
                {
                    int samples = 8000;
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + samples * 2);
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); bw.Write(16);
                    bw.Write((short)1); bw.Write((short)1); bw.Write(8000); bw.Write(16000); bw.Write((short)2); bw.Write((short)16);
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("data")); bw.Write(samples * 2);
                    for (int i = 0; i < samples; i++) bw.Write((short)(Math.Sin(2 * Math.PI * 440 * i / 8000.0) * 6000));
                }
                string fake7z = Path.Combine(a, "archive.7z");
                File.WriteAllBytes(fake7z, new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0x00, 0x04 });
                pv.ShowFiles(new[] { wavPath });
                WaitFor(() => pv.TestMediaVisible, 4000);
                Check("v1.9.7 오디오(.wav) 내장 미디어 미리보기 표시", pv.TestMediaVisible, "");
                pv.ShowFiles(new[] { fake7z });
                WaitFor(() => !pv.TestMediaVisible && !pv.TestLoadingVisible, 4000);
                Pump(200);
                bool cleanUnsupported = !pv.TestMediaVisible;
                Check("v1.9.7 미지원(.7z) 전환 시 미디어 즉시 정지·해제", cleanUnsupported, "");
                // 로딩 카드 표시(둥근 링 + 예상 시간 + 짧은 팁) 및 즉시 취소 확인
                string bigDoc = Path.Combine(a, "big_test.xlsx");
                File.WriteAllBytes(bigDoc, new byte[2048]);
                pv.ShowFiles(new[] { bigDoc });
                bool sawLoad = pv.TestLoadingVisible;
                var ovField = typeof(PreviewPanel).GetField("loadingOverlay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var ov = ovField.GetValue(pv) as PreviewLoadingOverlay;
                bool hasEtaAndTip = ov != null && ov.TestEtaText.StartsWith("예상 약 ") && ov.TestTipText.StartsWith("팁:");
                pv.CancelLoading();
                Check("v1.9.7 엑셀 로딩 카드(둥근 링·예상시간·팁) 표시 및 [그만 보기] 취소", sawLoad && hasEtaAndTip && !pv.TestLoadingVisible, "표시=" + sawLoad + " · " + (ov == null ? "" : ov.TestEtaText));

                // 부드러운 휠 스크롤: 2,000파일 폴더 성능 및 즉시 정지 검증
                string bigDir = Path.Combine(work, "fx1219_big2000");
                if (Directory.Exists(bigDir)) Directory.Delete(bigDir, true);
                Directory.CreateDirectory(bigDir);
                for (int i = 0; i < 2000; i++) File.WriteAllBytes(Path.Combine(bigDir, "item_" + i.ToString("0000") + ".txt"), new byte[4]);
                rows.LoadFolder(bigDir, true);
                WaitFor(() => rows.TestShownRows >= 2000, 12000);
                var skinList = list as SkinFileList;
                SkinFileList.SmoothScrollOn = true; Motion.TestReduced = false;
                int top0 = skinList.TopRow;
                int ticks0 = skinList.TestSmoothTicks;
                MaxGap = 0;
                skinList.SmoothWheel(-240);
                Pump(300);
                int top1 = skinList.TopRow;
                int ticks1 = skinList.TestSmoothTicks;
                Check("v1.9.7 2,000파일 부드러운 휠 스크롤 동작·빠른 정착·무버벅임", top1 > top0 && ticks1 > ticks0 && !skinList.TestSmoothActive && MaxGap < 250, "줄 " + top0 + "→" + top1 + " · 틱 " + (ticks1 - ticks0) + " · 최대지연 " + MaxGap + "ms");
                SkinFileList.SmoothScrollOn = false;
                int top2 = skinList.TopRow;
                skinList.SmoothWheel(-120);
                Check("v1.9.7 부드러운 휠 끄면 즉시 이동·타이머 미가동", skinList.TopRow > top2 && !skinList.TestSmoothActive, "줄 " + top2 + "→" + skinList.TopRow);
                SkinFileList.SmoothScrollOn = true;
            }
        }
    }
}
#endif
