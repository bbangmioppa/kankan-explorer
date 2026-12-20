using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    // 첫 실행 안내: 추천 설정과 그 이유를 보여 주고, 체크한 것만 '켠다'. 아무것도 끄지 않고, 안 누르면 그대로.
    internal sealed class WelcomeItem
    {
        internal readonly string Title, Reason, Tip;
        internal readonly Func<bool> IsOn;
        internal readonly Action TurnOn;

        internal WelcomeItem(string title, string reason, string tip, Func<bool> isOn, Action turnOn)
        {
            Title = title;
            Reason = reason;
            Tip = tip;
            IsOn = isOn;
            TurnOn = turnOn;
        }
    }

    internal sealed class WelcomeDialog : Form
    {
        private readonly List<WelcomeItem> items;
        private readonly List<CheckBox> boxes = new List<CheckBox>();
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };
        private readonly Button apply, skip;
        internal int Applied;

        internal WelcomeDialog(List<WelcomeItem> items, bool firstTime, Action saved)
        {
            this.items = items;
            Text = firstTime ? L.T("처음 오셨네요 · 추천 설정") : L.T("추천 설정");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;
            Font = ExplorerTheme.UiFont(9.5f);

            var heading = new Label { Text = L.T("켜 두면 편한 것들이에요. 원하는 것만 체크해요.") };
            heading.SetBounds(18, 14, 484, 24);
            Controls.Add(heading);

            var reasons = new List<Label>();
            int y = 48;
            foreach (WelcomeItem item in items)
            {
                bool on = item.IsOn();
                var box = new CheckBox { Text = item.Title + (on ? L.T("  (지금 켜져 있어요)") : ""), Checked = on || firstTime, Enabled = !on, AccessibleName = item.Title };
                box.SetBounds(18, y, 484, 24);
                var reason = new Label { Text = item.Reason, AutoEllipsis = true };
                reason.SetBounds(38, y + 25, 464, 20);
                tips.SetToolTip(box, item.Tip);
                tips.SetToolTip(reason, item.Tip);
                box.CheckedChanged += delegate { UpdateApply(); };
                boxes.Add(box);
                reasons.Add(reason);
                Controls.Add(box);
                Controls.Add(reason);
                y += 54;
            }

            var note = new Label { Text = L.T("체크 안 한 것은 그대로예요. 나중에 [도움말 → 첫 사용 안내 다시 보기]에서 열 수 있어요.") };
            note.SetBounds(18, y + 2, 484, 40);
            Controls.Add(note);
            apply = new RoundedButton { Text = L.T("고른 것 켜기"), Kind = Kind.Primary };
            apply.SetBounds(182, y + 46, 320, 36);
            skip = new RoundedButton { Text = firstTime ? L.T("건너뛰기") : L.T("닫기") };
            skip.SetBounds(18, y + 46, 156, 36);
            tips.SetToolTip(apply, L.T("체크한 설정만 켜요.\n나중에 [설정]에서 다시 바꿀 수 있어요."));
            tips.SetToolTip(skip, L.T("아무것도 바꾸지 않고 닫아요."));
            Controls.Add(apply);
            Controls.Add(skip);
            ClientSize = new Size(520, y + 96);

            apply.Click += delegate
            {
                for (int i = 0; i < items.Count; i++)
                    if (boxes[i].Enabled && boxes[i].Checked) { items[i].TurnOn(); Applied++; }
                if (Applied > 0) saved();
                Close();
            };
            skip.Click += delegate { Close(); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); } };
            Disposed += delegate { tips.Dispose(); };
            MainForm.SkinDialog(this);
            foreach (Label reason in reasons) reason.ForeColor = ExplorerTheme.MutedText;
            note.ForeColor = ExplorerTheme.MutedText;
            UpdateApply();
        }

        private void UpdateApply() { apply.Enabled = boxes.Any(b => b.Enabled && b.Checked); }

#if KANKAN_TESTS
        internal List<CheckBox> TestBoxes { get { return boxes; } }
        internal Button TestApply { get { return apply; } }
        internal Button TestSkip { get { return skip; } }
        internal string TestTip(Control c) { return tips.GetToolTip(c); }
#endif
    }

    public partial class MainForm
    {
        private bool firstRun;                // 설정·즐겨찾기·최근 기록이 하나도 없던 실행
        internal WelcomeDialog welcomeGuide;
#if KANKAN_TESTS
        internal static bool WelcomeInTests;  // 다른 시험은 빈 설정으로 시작해도 안내 창이 안 뜨게
#endif

        private bool ShouldWelcome()
        {
#if KANKAN_TESTS
            if (!WelcomeInTests) return false;
#endif
            return firstRun;
        }

        private List<WelcomeItem> WelcomeItems()
        {
            return new List<WelcomeItem>
            {
                new WelcomeItem(L.T("좌우 2칸으로 보기"), L.T("두 폴더를 나란히 열고 파일을 편하게 옮겨요."),
                    L.T("폴더에서 폴더로 파일을 옮길 일이 많을 때.\n칸 수는 위쪽 칸 단추로 언제든 바꿔요."),
                    () => layoutMode == 2, () => { ApplyLayout(2); UpdateLayoutPicker(); }),
                new WelcomeItem(L.T("파일 확장자 보이기"), L.T("이름만 보고 어떤 파일인지 구분하기 쉬워요."),
                    L.T("보고서.xlsx 와 보고서.pdf 를\n헷갈리지 않게 해 줘요."),
                    () => ShowExtensions, () => { extensionToggle.Checked = true; ApplyExtensionVisibility(); }),
                new WelcomeItem(L.T("파일 미리보기 칸 켜기"), L.T("파일을 열지 않고 사진이나 문서를 확인해요."),
                    L.T("여러 파일 중에서 찾는 것이\n어느 것인지 볼 때."),
                    () => showPreview, () => { if (!showPreview) TogglePreview(); }),
                new WelcomeItem(L.T("폴더마다 보기·정렬 기억하기"), L.T("정리해 둔 화면 모양을 다시 맞추지 않아도 돼요."),
                    L.T("사진 폴더는 크게, 서류 폴더는\n날짜순처럼 따로 쓰고 싶을 때."),
                    () => rememberFolderViews, () => SetRememberFolderViews(true)),
                new WelcomeItem(L.T("'되돌리기' 알림줄 보이기"), L.T("잘못 옮기거나 지워도 바로 되돌릴 수 있어요."),
                    L.T("옮기기·지우기 뒤 5초 동안\n되돌리기 단추가 나와요."),
                    () => UndoBarOn, () => UndoBarOn = true)
            };
        }

        internal void ShowWelcomeGuide(bool firstTime)
        {
            if (welcomeGuide != null && !welcomeGuide.IsDisposed) { welcomeGuide.Activate(); return; }
            welcomeGuide = new WelcomeDialog(WelcomeItems(), firstTime, SaveSession);
            welcomeGuide.StartPosition = FormStartPosition.Manual;   // 막지 않는 창이라 직접 가운데에
            welcomeGuide.Location = new Point(Left + (Width - welcomeGuide.Width) / 2, Top + Math.Max(0, (Height - welcomeGuide.Height) / 2));
            welcomeGuide.Show(this);
        }
    }
}
