using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KanKan
{
    public partial class MainForm
    {
        internal void ShowContentSearch()
        {
            string folder = Active.Current == null ? null : Active.Current.ParsingName;
            ShowPcSearch();
            searchWindow.ShowContentMode(folder);
        }
    }

    // 12/7 아이디어 2: 이름 검색 창에 '글자 · 문서 안' 방식을 더함(창·정렬·종류·바뀐 날·미리보기·복사는 그대로 씀).
    // 이름 검색과 달리 글자를 칠 때마다 찾지 않고 Enter/[찾기]로 시작 · 폴더 하나(아래 폴더 포함) · 뒤에서 · [멈추기]/Esc.
    internal sealed partial class SearchWindow
    {
        private ComboBox whereBox;
        private Label queryLabel, folderLabel;
        private FlowLayoutPanel contentBar;
        private Button folderButton, findButton, stopButton;
        private ToolTip contentTip;
        private ContentSearch content;
        private List<SearchEntry> contentHits = new List<SearchEntry>();
        private string contentFolder;
        private readonly Func<string> currentFolder;
        private bool contentDoneShown;

        private bool ContentMode { get { return whereBox != null && whereBox.SelectedIndex == 1; } }

        private void BuildContentControls(FlowLayoutPanel opts)
        {
            contentTip = new ToolTip { AutoPopDelay = 20000 };
            whereBox = OptBox(opts, "찾는 곳", new[] { "이름 · PC 전체", "글자 · 문서 안 (폴더 하나)" }, 0);
            whereBox.Width = 200;
            whereBox.SelectedIndexChanged += delegate { ApplyMode(); };
            contentTip.SetToolTip(whereBox, "파일 이름이 기억 안 나고 안에 적힌 글자만 생각날 때\n'글자 · 문서 안'을 골라요 (한글·워드·엑셀·PDF·글 파일).");

            contentBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8), Visible = false };
            folderLabel = new Label { UseMnemonic = false, AutoSize = false, AutoEllipsis = true, Width = 430, Height = Font.Height + 8, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 1, 8, 0) };
            folderButton = SmallButton("폴더 바꾸기…", "찾을 폴더를 고를 때.\n그 아래 폴더까지 훑어요.");
            findButton = SmallButton("찾기 (Enter)", "글자를 다 적은 뒤에 눌러요.\n파일은 읽기만 하고 안 바꿔요.");
            ((RoundedButton)findButton).Kind = Kind.Primary;
            stopButton = SmallButton("멈추기 (Esc)", "오래 걸리거나 이미 찾았을 때.\n지금까지 찾은 것은 남아요.");
            folderButton.Click += delegate { ChooseContentFolder(); };
            findButton.Click += delegate { StartContent(); };
            stopButton.Click += delegate { StopContent(); };
            contentBar.Controls.AddRange(new Control[] { folderLabel, folderButton, findButton, stopButton });
        }

        private Button SmallButton(string text, string tip)
        {
            var button = new RoundedButton { Text = text, AutoSize = true, Margin = new Padding(0, 0, 8, 0), MinimumSize = new Size(100, Math.Max(36, Font.Height + 12)) };
            contentTip.SetToolTip(button, tip);
            return button;
        }

        internal void ShowContentMode(string folder)
        {
            if (IsFileFolder(folder) && (content == null || content.Done)) contentFolder = folder;
            if (whereBox.SelectedIndex != 1) whereBox.SelectedIndex = 1;
            else ApplyMode();
            query.Focus();
        }

        private static bool IsFileFolder(string folder) { return !String.IsNullOrEmpty(folder) && BrowserFolderCatch.IsFileSystemPath(folder); }

        private void ApplyMode()
        {
            bool inside = ContentMode;
            if (inside && contentFolder == null && currentFolder != null)
            {
                string folder = currentFolder();
                if (IsFileFolder(folder)) contentFolder = folder;
            }
            if (!inside) StopContent();
            request++;   // 뒤에서 돌던 이름 검색 결과는 버림
            Text = inside ? "문서 안 글자 찾기" : "PC 전체 파일 검색";
            queryLabel.Text = inside ? "문서 안에서 찾을 글자 (적고 Enter)" : "파일 또는 폴더 이름";
            query.AccessibleName = queryLabel.Text;
            contentBar.Visible = inside;
            folderLabel.Text = "폴더: " + (contentFolder ?? "(먼저 골라 주세요)");
            contentTip.SetToolTip(folderLabel, contentFolder);
            grid.Columns[4].Visible = inside;
            grid.Columns[2].Visible = !inside;
            grid.Columns[1].AutoSizeMode = inside ? DataGridViewAutoSizeColumnMode.None : DataGridViewAutoSizeColumnMode.Fill;
            if (inside) grid.Columns[1].Width = 180;
            grid.Columns[4].AutoSizeMode = inside ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None;
            if (inside && Width < 1150 && WindowState == FormWindowState.Normal)
                Width = Math.Min(1150, Screen.FromControl(this).WorkingArea.Width);
            if (inside)
            {
                searched = null; searching = false; total = 0;
                foundOrder = contentHits;
                grid.RowCount = 0;
                ApplySort();
                UpdateStatus();
            }
            else ResetSearch();
            UpdateButtons();
        }

        private void ChooseContentFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "문서 안 글자를 찾을 폴더", ShowNewFolderButton = false })
            {
                if (contentFolder != null) dialog.SelectedPath = contentFolder;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SetContentFolder(dialog.SelectedPath);
            }
        }

        internal void SetContentFolder(string folder)
        {
            StopContent();
            contentFolder = folder;
            folderLabel.Text = "폴더: " + contentFolder;
            contentTip.SetToolTip(folderLabel, contentFolder);
            UpdateButtons();
            UpdateStatus();
        }

        private void UpdateButtons()
        {
            bool running = content != null && !content.Done;
            findButton.Enabled = !running && contentFolder != null;
            stopButton.Enabled = running && !content.Cancelled;
        }

        internal void StartContent()
        {
            string text = query.Text.Trim();
            if (text.Length == 0) { ShowNotice("찾을 글자를 먼저 적어 주세요"); query.Focus(); return; }
            if (contentFolder == null) { ShowNotice("찾을 폴더를 먼저 골라 주세요"); return; }
            StopContent();
            contentHits = new List<SearchEntry>();
            foundOrder = results = contentHits;
            grid.RowCount = 0;
            previewSeen = null;
            contentDoneShown = false;
            Func<SearchEntry, bool> filter = HasFilter ? MakeFilter(kindMode, periodMode) : null;
            content = new ContentSearch(contentFolder, text, filter);
            content.Start();
            UpdateButtons();
            UpdateStatus();
        }

        private void StopContent()
        {
            if (content != null && !content.Done) content.Cancel();
            UpdateButtonsIfBuilt();
        }

        private void UpdateButtonsIfBuilt() { if (findButton != null) UpdateButtons(); }

        // 100ms마다: 뒤에서 찾은 것을 화면에 옮김
        private void DrainContent()
        {
            if (content != null)
            {
                bool added = false;
                SearchEntry hit;
                for (int i = 0; i < 200 && content.Hits.TryDequeue(out hit); i++) { contentHits.Add(hit); added = true; }
                if (added)
                {
                    int top = grid.FirstDisplayedScrollingRowIndex;
                    if (sortMode == 0)
                    {
                        results = contentHits;
                        grid.RowCount = results.Count;
                        grid.Invalidate();
                    }
                    else
                    {
                        foundOrder = contentHits;
                        ApplySort();
                        if (top > 0 && top < grid.RowCount) grid.FirstDisplayedScrollingRowIndex = top;
                    }
                }
                if (content.Done && !contentDoneShown && content.Hits.IsEmpty) { contentDoneShown = true; UpdateButtons(); }
            }
            UpdateStatus();
        }

        private void UpdateContentStatus()
        {
            bool running = content != null && !content.Done;
            progress.Visible = running;
            if (running) progress.Invalidate();
            string message;
            if (content == null) message = "고른 폴더와 그 아래 폴더의 문서를 읽어요 · 글자를 적고 Enter";
            else if (running)
                message = String.Format("{0} · 찾음 {1:N0}개 · 문서 {2:N0}개 읽음 · {3}", content.Cancelled ? "멈추는 중" : "찾는 중", content.Found, content.Seen,
                    Places.ShortName(content.Current));
            else if (content.FoldersFailed > 0 && content.Seen == 0 && content.Found == 0 && content.OtherFormat == 0 && content.Online == 0)
                message = "폴더를 열 수 없어요. 연결이 끊겼거나 권한이 없는지 확인해 주세요.";
            else
            {
                message = String.Format("{0} · 찾음 {1:N0}개 · 문서 {2:N0}개 읽음", content.Cancelled ? "멈췄어요" : content.Found >= ContentSearch.HitLimit ? "1,000개에서 멈췄어요(글자를 더 적어 좁혀요)" : "다 찾았어요",
                    content.Found, content.Seen);
                string skipped = content.Skipped();
                if (skipped.Length > 0) message += " · 못 본 것: " + skipped;
            }
            if (notice != null && DateTime.UtcNow < noticeUntil) message = notice + " · " + message;
            status.Text = message;
        }

#if KANKAN_TESTS
        internal TextBox TestQuery { get { return query; } }
        internal DataGridView TestGrid { get { return grid; } }
        internal ContentSearch TestContent { get { return content; } }
        internal string TestStatusText { get { return status.Text; } }
        internal List<SearchEntry> TestResults { get { return results; } }
        internal ComboBox TestKindBox { get { return kindBox; } }
        internal ComboBox TestWhereBox { get { return whereBox; } }
        internal string TestFolder { get { return contentFolder; } }
        internal Control[] TestContentControls { get { return new Control[] { whereBox, folderButton, findButton, stopButton }; } }
        internal string TestTip(Control c) { return contentTip.GetToolTip(c); }
#endif
    }
}
