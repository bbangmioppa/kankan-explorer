// '→ 옮긴 곳 열기'(12/2 아이디어 1): 파일을 옮기면 아래 알림줄·오늘 판에서 옮긴 폴더를 바로 연다.
// 마지막으로 옮긴 곳은 메모리에만 둔다(파일로 안 남김 · 칸칸을 끄면 잊음).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed class MovedInfo
    {
        public string Folder;
        public string[] Files;     // 옮겨 간 새 경로
        public DateTime When;
    }

    internal static class LastMove
    {
        internal static MovedInfo Value;
        internal static event Action<MovedInfo> Happened;   // 방금 옮겼음
        internal static event Action Forgotten;

        // 남긴 기록을 돌려준다(그 옮기기를 되돌릴 때 그 건만 지우려고).
        internal static MovedInfo Set(string folder, IEnumerable<string> files)
        {
            if (String.IsNullOrEmpty(folder)) return null;
            string[] list = files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (list.Length == 0) return null;
            var moved = new MovedInfo { Folder = folder, Files = list, When = DateTime.Now };
            Value = moved;
            if (Happened != null) Happened(moved);
            return moved;
        }

        // 그 옮기기를 되돌렸으면 잊는다. 그 뒤에 새로 옮긴 기록이면 그대로 둔다.
        internal static void Forget(MovedInfo moved)
        {
            if (moved == null || Value != moved) return;
            Value = null;
            if (Forgotten != null) Forgotten();
        }
    }

    internal sealed partial class FileRows
    {
        // 지금 목록에서 이 파일들을 골라 보여 준다(목록을 한 번 다시 읽음).
        internal void Reveal(string[] paths)
        {
            if (currentFolder == null || paths.Length == 0) return;
            filter.Text = "";
            PendingTabView = new TabViewState(paths[0], paths, 0);
            LoadFolder(currentFolder, false);
        }
    }

    public partial class BrowserHost
    {
        // 지금 보는 폴더에서 이 파일들을 고른다(칸칸 목록 · Windows 기본 보기 둘 다)
        internal bool RevealRows(string[] paths)
        {
            if (RowsVisible) { fileRows.Reveal(paths); return true; }
            if (View == null) return false;
            SelectInWindowsView(paths);
            return true;
        }
    }

    public partial class MainForm
    {
        internal bool MovedBarOn = true;
        private RoundedButton movedButton;

        private void InitMoved()
        {
            LastMove.Happened += ShowMovedBar;
            LastMove.Forgotten += MovedForgotten;
        }

        // 공통 정리(ReleaseExtras): 정적 구독을 끊고 알림줄 타이머를 내려놓는다.
        private void ReleaseMoved()
        {
            LastMove.Happened -= ShowMovedBar;
            LastMove.Forgotten -= MovedForgotten;
            FileOps.UndoAdded -= ShowUndoBar;
            FileOps.UndoChanged -= HideStaleUndoButton;
            FileOps.UndoSkipped -= ShowUndoSkipped;
            undoTimer.Stop();
            undoTimer.Dispose();
        }

        // 점검용
        internal bool TestMovedButtonShown { get { return undoBar != null && undoBar.Visible && movedButton.Visible; } }
        internal string TestBarText { get { return undoBar == null ? null : undoText.Text; } }
        internal Button TestMovedButton { get { return movedButton; } }
        internal Control TestBar { get { return undoBar; } }

        private void ShowMovedBar(MovedInfo moved)
        {
            if (IsDisposed) return;
            if (todayShown && today != null) today.Rebuild();
            if (!MovedBarOn) return;
            EnsureUndoBar();
            if (!UndoBarOn)
            {   // 되돌리기 알림줄을 꺼 둔 사람에게는 '옮긴 곳 열기'만
                foreach (Control c in undoBar.Controls) c.Visible = !(c is RoundedButton) || c.Text == "✕";
                undoText.Text = L.F("✔ {0}개를 옮겼어요 → {1}", moved.Files.Length, Places.ShortName(moved.Folder));
                PaintUndoBar();
            }
            movedButton.Visible = true;
            undoBar.Visible = true;
            undoTimer.Stop();
            undoTimer.Interval = 8000;
            undoTimer.Start();
        }

        private void MovedForgotten()
        {
            // 되돌리기 알림줄을 끈 사람의 '옮겼어요' 줄은 되돌린 뒤엔 사실이 아니니 통째로 닫음
            if (!UndoBarOn && movedButton != null && movedButton.Visible) undoBar.Visible = false;
            if (movedButton != null) movedButton.Visible = false;
            if (todayShown && today != null) today.Rebuild();
        }

        private int movedTicket;

        // 확인은 뒤에서(USB·네트워크가 느려도 화면은 바로 '확인 중'). 답이 없으면 열지 않고 안내만.
        internal void OpenMovedPlace()
        {
            MovedInfo moved = LastMove.Value;
            if (moved == null) { status.Text = L.T("  이번에 칸칸을 켠 뒤로 옮긴 파일이 아직 없어요"); return; }
            string folder = moved.Folder;
            int ticket = ++movedTicket;
            status.Text = L.T("  옮긴 곳을 확인 중이에요…");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool? there = RecentOpened.Timed<bool?>(() => Directory.Exists(folder), 1500, null);
                string[] present = there == true
                    ? RecentOpened.Timed<string[]>(() => moved.Files.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray(), 1500, null)
                    : null;
                MethodInvoker show = delegate
                {
                    if (IsDisposed || ticket != movedTicket) return;
                    if (there == false)
                    {
                        status.Text = "";
                        TodayMessage(this, L.F("옮긴 폴더가 지금은 없어요.\n지웠거나 이름을 바꿨거나, USB를 뺀 것 같아요.\n\n{0}", folder));
                        return;
                    }
                    if (present == null)
                    {
                        status.Text = "";
                        TodayMessage(this, L.F("지금은 옮긴 곳을 확인하지 못했어요(USB·네트워크가 답이 없어요).\n잠시 뒤 다시 해 보세요.\n\n{0}", folder));
                        return;
                    }
                    RevealFiles(folder, present);
                    status.Text = present.Length == 0 ? L.T("  옮긴 폴더를 열었어요. 옮긴 파일은 지금 거기에 없어요.")
                        : present.Length < moved.Files.Length ? L.F("  옮긴 {0}개 중 지금 있는 {1}개를 골라 두었어요", moved.Files.Length, present.Length)
                        : L.F("  옮긴 파일 {0}개를 골라 두었어요", present.Length);
                };
                try { if (!IsDisposed && IsHandleCreated) BeginInvoke(show); }
                catch (InvalidOperationException) { }
            });
        }

        // 폴더를 열고 파일을 골라 둔다. 지금 탭이 그 폴더면 그대로, 아니면 새 탭.
        internal void RevealFiles(string folder, string[] paths)
        {
            BrowserHost current = Active.Current;
            if (current != null && String.Equals(current.ParsingName.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                if (paths.Length == 0 || current.RevealRows(paths)) { current.FocusView(); return; }
            }
            if (paths.Length > 0) Active.NewTab(folder, true, new TabViewState(paths[0], paths, 0));
            else Active.NewTab(folder, true);
        }
    }
}
