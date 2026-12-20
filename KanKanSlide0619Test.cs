// 시험 전용(part=slide0619): 12/19 06시 채택 — 주소줄 새 조각 슬라이드 · 이전 폴더로 돌아가기. 숨은 화면·가짜 폴더만 · 진짜 마우스·키보드 안 씀
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void Hover195Test()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var root = Path.Combine(work, "작업 폴더");
            var child = Directory.CreateDirectory(Path.Combine(root, "받은 파일")).FullName;
            Session("layout=1", "welcome=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + child);
            using (var form = Open())
            {
                Fx.TestAllow = true;
                var pane = form.TestPane(0);
                var crumbs = pane.TestCrumbs;
                var move = typeof(BreadcrumbBar).GetMethod("OnMouseMove", flags);
                var leave = typeof(BreadcrumbBar).GetMethod("OnMouseLeave", flags);
                var complete = typeof(BreadcrumbBar).GetMethod("CompleteHoverJump", flags);
                var jump = (Timer)typeof(BreadcrumbBar).GetField("hoverJump", flags).GetValue(crumbs);
                var parent = crumbs.Items.Cast<ToolStripItem>().First(i => i.Available && (i.Tag as string) == root);
                var pos = new System.Drawing.Point(parent.Bounds.Left + 4, parent.Bounds.Top + 4);
                Action enter = () => move.Invoke(crumbs, new object[] { new MouseEventArgs(MouseButtons.None, 0, pos.X, pos.Y, 0) });
                Action finish = () => complete.Invoke(crumbs, new object[] { pos, MouseButtons.None, true });
                enter();
                Check("상위 경로에서만 280ms 대기", jump.Enabled && jump.Interval == 280, "");
                leave.Invoke(crumbs, new object[] { EventArgs.Empty });
                finish();
                Check("경로에서 벗어나면 이동 취소", pane.Current.ParsingName == child, pane.Current.ParsingName);
                enter();
                finish();
                WaitFor(() => pane.Current.ParsingName == root, 4000);
                Check("상위 경로로 한 번 이동", pane.Current.ParsingName == root && !jump.Enabled, pane.Current.ParsingName);
                Pump(600);
                var rows = FindFileRows(pane.Current);
                var active = (HashSet<string>)typeof(FileRows).GetField("sparklingRows", flags).GetValue(rows);
                var scan = Path.Combine(root, "새 스캔.pdf");
                File.WriteAllText(scan, "scan");
                WaitFor(() => active.Contains(scan), 5000);
                Check("스캔 파일 생성 뒤 새 줄이 반짝임", active.Contains(scan), "");
                Shot(form, "v1.9.5-새-파일");
                WaitFor(() => active.Count == 0, 3000);
                Check("반짝임 종료", active.Count == 0, "");
                var partial = Path.Combine(root, "download.crdownload");
                File.WriteAllText(partial, "download");
                Pump(650);
                var completeFile = Path.Combine(root, "완료된 다운로드.txt");
                File.Move(partial, completeFile);
                WaitFor(() => active.Contains(completeFile), 5000);
                Check("다운로드 이름 확정 뒤 새 줄이 반짝임", active.Contains(completeFile), "");
                var tool = FindHoverButton(form);
                typeof(HoverToolButton).GetMethod("OnMouseEnter", flags).Invoke(tool, new object[] { EventArgs.Empty });
                Pump(75);
                Check("도구 모음 버튼의 물결과 아이콘 움직임", tool.HoverProgress > 0 &&
                    ButtonHover.Lift(tool.HoverProgress) == 1 && ButtonHover.Bounce(tool.HoverProgress) > 0, "");
                Shot(form, "v1.9.5-버튼-호버");
                typeof(HoverToolButton).GetMethod("OnMouseLeave", flags).Invoke(tool, new object[] { EventArgs.Empty });
                Check("버튼에서 벗어나면 효과 종료", tool.HoverProgress < 0, "");
                form.FlashExternalChanges = false;
                WaitFor(() => active.Count == 0, 3000);
                File.WriteAllText(Path.Combine(root, "강조 끔.txt"), "quiet");
                Pump(900);
                Check("강조 설정을 끄면 반짝임 없음", active.Count == 0, "");
                using (var dialog = new ChangesDialog(form.Font, new System.Drawing.Rectangle(0, 0, 1920, 1080)))
                {
                    Offscreen(dialog, dialog.Width, dialog.Height);
                    dialog.Show();
                    Pump(150);
                    Shot(dialog, "v1.9.5-바뀐-내용");
                }
            }
        }

        private static FileRows FindFileRows(Control parent)
        {
            if (parent is FileRows) return (FileRows)parent;
            foreach (Control child in parent.Controls)
            {
                var rows = FindFileRows(child);
                if (rows != null) return rows;
            }
            return null;
        }

        private static HoverToolButton FindHoverButton(Control parent)
        {
            var strip = parent as ToolStrip;
            if (strip != null)
            {
                var button = strip.Items.OfType<HoverToolButton>().FirstOrDefault(i => i.Visible && i.Image != null);
                if (button != null) return button;
            }
            foreach (Control child in parent.Controls)
            {
                var button = FindHoverButton(child);
                if (button != null) return button;
            }
            return null;
        }

        private static ToolStripItem FindMenu(ToolStripItemCollection items, string text)
        {
            foreach (ToolStripItem it in items)
            {
                if (it.Text == text) return it;
                var mi = it as ToolStripMenuItem;
                if (mi != null) { var f = FindMenu(mi.DropDownItems, text); if (f != null) return f; }
            }
            return null;
        }

        private static void Slide0619Test()
        {
            MainForm.FxIntroEnabled = false;
            string root = Path.Combine(work, "sl_root"), a = Path.Combine(root, "가"), b = Path.Combine(a, "나"), c = Path.Combine(b, "다"), x = Path.Combine(root, "옆");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            foreach (string d in new[] { c, x }) Directory.CreateDirectory(d);
            File.WriteAllBytes(Path.Combine(root, "a.txt"), new byte[10]);

            // ── 단축키·메뉴·도움말 ──
            Check("이전 폴더 단축키 기본 Alt+Backspace", Shortcuts.Of(Shortcuts.Swap) == (Keys.Alt | Keys.Back) && Shortcuts.Text(Shortcuts.Swap) == "Alt+Backspace", Shortcuts.Text(Shortcuts.Swap));
            int dup = Shortcuts.All.Count(s => s.Keys == Shortcuts.Of(Shortcuts.Swap));
            Check("다른 단축키와 안 겹침(Ctrl+Shift+A 포함)", dup == 1 && Shortcuts.All.All(s => s.Keys != (Keys.Control | Keys.Shift | Keys.A) || s.Id != Shortcuts.Swap), "같은 키 " + dup + "개");
            Check("도움말에 항목", HelpTable.Find("이전 폴더로 돌아가기") != null, "");

            Session("layout=1", "welcome=0", "dashboard=0", "pane0=0\t" + root);
            using (var form = Open())
            {
                Fx.TestAllow = true; Fx.Off = false; Motion.TestReduced = false; Fx.Recheck();
                var pane = form.TestPane(0);
                WaitFor(() => pane.Current != null && String.Equals(pane.Current.ParsingName, root, StringComparison.OrdinalIgnoreCase), 8000);
                var crumbs = pane.TestCrumbs;
                Func<string, bool> at = p => pane.Current != null && String.Equals(pane.Current.ParsingName, p, StringComparison.OrdinalIgnoreCase);
                Pump(500);
                Check("(준비) 주소줄 보임", crumbs.Visible && at(root), "위치 " + pane.Current.ParsingName);

                var menuStrip = form.Controls.OfType<MenuStrip>().First();
                var swapItem = FindMenu(menuStrip.Items, "이전 폴더로 돌아가기");
                Check("메뉴에 '이전 폴더로 돌아가기' + 설명", swapItem != null && !String.IsNullOrEmpty(swapItem.ToolTipText), swapItem == null ? "없음" : swapItem.ToolTipText);
                Check("처음엔 돌아갈 폴더가 없음", String.IsNullOrEmpty(pane.Current.PrevFolder), "");
                form.SwapFolder();
                Check("돌아갈 곳 없으면 조용히 상태줄 안내", at(root) && form.TestStatus.Contains("이전 폴더가 아직 없어요"), "'" + form.TestStatus + "'");

                // ── 들어옴: 하위 폴더 ──
                int s0 = crumbs.SlideStarts;
                pane.Current.Go(a);
                WaitFor(() => crumbs.SlideStarts > s0, 5000);
                Check("하위 폴더로 들어가면 새 조각 슬라이드 시작(한 번)", crumbs.SlideStarts == s0 + 1 && crumbs.SlideKind == 1, "시작 " + (crumbs.SlideStarts - s0) + " · 종류 " + crumbs.SlideKind);
                Pump(40);
                string shotMid = null, shotEnd = null; bool differs = false, drew = false;
                if (crumbs.SlideRunning)
                {
                    using (var m = new System.Drawing.Bitmap(crumbs.Width, crumbs.Height))
                    {
                        crumbs.DrawToBitmap(m, new System.Drawing.Rectangle(0, 0, crumbs.Width, crumbs.Height)); drew = true;
                        Directory.CreateDirectory(Path.Combine(work, "shots")); shotMid = Path.Combine(work, "shots", "slide_mid.png"); m.Save(shotMid);
                    }
                }
                var offs = new List<int>(); offs.Add(crumbs.SlideOffset);
                for (int i = 0; i < 9 && crumbs.SlideRunning; i++) { Pump(24); if (crumbs.SlideRunning) offs.Add(crumbs.SlideOffset); }
                bool mono = true; for (int i = 1; i < offs.Count; i++) if (offs[i] > offs[i - 1]) mono = false;
                Check("들어옴: 처음 16px 근처에서 시작해 줄어듦(되튐 없음·음수 없음)", offs[0] >= 8 && offs[0] <= 16 && mono && offs.All(o => o >= 0), String.Join(",", offs.Select(o => o.ToString()).ToArray()));
                Pump(400);
                using (var m2 = new System.Drawing.Bitmap(crumbs.Width, crumbs.Height))
                {
                    crumbs.DrawToBitmap(m2, new System.Drawing.Rectangle(0, 0, crumbs.Width, crumbs.Height));
                    shotEnd = Path.Combine(work, "shots", "slide_end.png"); m2.Save(shotEnd);
                }
                if (shotMid != null) differs = new FileInfo(shotMid).Length != new FileInfo(shotEnd).Length || !File.ReadAllBytes(shotMid).SequenceEqual(File.ReadAllBytes(shotEnd));
                Check("중간에 그려 보면 끝 모습과 다름(슬라이드가 실제로 그려짐)", drew && differs, "중간 그림 " + drew);
                Check("0.4초 뒤 끝 · 시계 멈춤(CPU 0%)", !crumbs.SlideRunning && crumbs.SlideOffset == 0 && !FxRun.ClockOn, "종류 " + crumbs.SlideKind + " · 시계 " + FxRun.ClockOn);

                // ── 이전 폴더 왕복 ──
                Check("방금 있던 폴더가 기억됨", String.Equals(pane.Current.PrevFolder, root, StringComparison.OrdinalIgnoreCase), pane.Current.PrevFolder);
                Pump(300);
                bool handled = form.HandleExtraKey(Keys.Alt | Keys.Back);
                WaitFor(() => at(root), 5000);
                Check("Alt+Backspace → 방금 있던 폴더로", handled && at(root), "위치 " + pane.Current.ParsingName);
                Pump(300);
                form.SwapFolder(); WaitFor(() => at(a), 5000);
                Check("한 번 더 → 다시 지금 폴더로(왕복)", at(a), "위치 " + pane.Current.ParsingName);
                Pump(500);

                // ── 나감: 위 폴더 ──
                Pump(300);
                pane.Current.Go(b); WaitFor(() => at(b), 5000); Pump(400);
                int s1 = crumbs.SlideStarts;
                pane.Current.Up();
                WaitFor(() => crumbs.SlideStarts > s1, 5000);
                Check("위 폴더로 나가면 끝 조각이 사라지는 슬라이드", crumbs.SlideStarts == s1 + 1 && crumbs.SlideKind == 2, "시작 " + (crumbs.SlideStarts - s1) + " · 종류 " + crumbs.SlideKind);
                var offs2 = new List<int>(); offs2.Add(crumbs.SlideOffset);
                for (int i = 0; i < 8 && crumbs.SlideRunning; i++) { Pump(24); if (crumbs.SlideRunning) offs2.Add(crumbs.SlideOffset); }
                bool mono2 = true; for (int i = 1; i < offs2.Count; i++) if (offs2[i] > offs2[i - 1]) mono2 = false;
                Check("나감: 왼쪽으로 12px 안쪽에서 움직임(ease-in·되튐 없음)", mono2 && offs2.All(o => o <= 0 && o >= -12) && offs2[0] == 0, String.Join(",", offs2.Select(o => o.ToString()).ToArray()));
                Pump(400);
                Check("나감도 끝나면 시계 멈춤", !crumbs.SlideRunning && !FxRun.ClockOn, "");

                // ── 빠른 연속 이동: 앞 동작은 바로 끝 ──
                Pump(300);
                int s2 = crumbs.SlideStarts;
                pane.Current.Go(b); WaitFor(() => crumbs.SlideStarts > s2, 5000);
                Pump(40);
                pane.Current.Go(c); WaitFor(() => crumbs.SlideStarts > s2 + 1, 5000);
                Check("빨리 연달아 가면 앞 동작을 끝내고 새로 시작(동시에 하나만)", crumbs.SlideStarts == s2 + 2 && crumbs.SlideKind == 1, "시작 " + (crumbs.SlideStarts - s2));
                Pump(400);
                Check("연속 이동 뒤에도 깨끗이 끝남", !crumbs.SlideRunning && !FxRun.ClockOn, "");

                // ── 주소 직접 입력: 효과 없음 ──
                Pump(300);
                int s3 = crumbs.SlideStarts;
                crumbs.SkipSlide();
                pane.Current.Go(x); WaitFor(() => at(x), 5000); Pump(300);
                Check("주소를 직접 써서 이동하면 슬라이드 없음", crumbs.SlideStarts == s3 && !crumbs.SlideRunning, "시작 " + (crumbs.SlideStarts - s3));

                // ── 지워진 폴더: 조용히 무시 ──
                pane.Current.Go(root); WaitFor(() => at(root), 5000); Pump(300);
                pane.Current.Go(a); WaitFor(() => at(a), 5000); Pump(300);
                string gone = Path.Combine(root, "곧지움"); Directory.CreateDirectory(gone);
                pane.Current.Go(gone); WaitFor(() => at(gone), 5000); Pump(300);
                pane.Current.Go(a); WaitFor(() => at(a), 5000); Pump(300);
                Directory.Delete(gone);
                form.SwapFolder(); Pump(500);
                Check("이전 폴더가 지워졌으면 이동 안 하고 상태줄에 짧게 알림", at(a) && form.TestStatus.Contains("없어졌거나 지워졌어요"), "위치 " + pane.Current.ParsingName + " · '" + form.TestStatus + "'");
                Check("지워진 폴더 기억은 버림", String.IsNullOrEmpty(pane.Current.PrevFolder), "");

                // ── 움직임 끄기 ──
                Fx.TestAllow = false; Fx.Recheck();
                int s4 = crumbs.SlideStarts;
                pane.Current.Go(b); WaitFor(() => at(b), 5000); Pump(300);
                Check("움직임 효과를 끄면 슬라이드 없음", !crumbs.SlideRunning && crumbs.SlideOffset == 0, "시작 " + (crumbs.SlideStarts - s4));
                Fx.TestAllow = null; Fx.Recheck();
            }
        }
    }
}
#endif
