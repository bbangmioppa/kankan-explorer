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
        private Button hereButton, folderButton, allButton, findButton, stopButton;
        internal Button PlacesButton;   // v1.5.0 고정·제외 폴더 설정
        private string nameFolder;   // 이름 검색을 이 폴더 안으로만(null = PC 전체) · 창을 닫으면 잊음
        private FolderScan scan;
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
            whereBox = OptBox(opts, L.T("찾기"), new[] { L.T("파일 이름"), L.T("문서 안 글자") }, 0);
            whereBox.SelectedIndexChanged += delegate { ApplyMode(); };
            contentTip.SetToolTip(whereBox, L.T("파일 이름이 기억 안 나고 안에 적힌 글자만 생각날 때\n'문서 안 글자'를 골라요 (한글·워드·엑셀·PDF·글 파일)."));

            contentBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
            folderLabel = new PathLabel { UseMnemonic = false, AutoSize = false, Width = 380, Height = Math.Max(36, Font.Height + 12), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 8, 0), Text = L.T("찾는 폴더: PC 전체") };
            hereButton = SmallButton(L.T("지금 폴더만"), L.T("칸에서 보고 있는 폴더 안에서만 찾을 때.\n그 아래 폴더까지 훑어요."));
            folderButton = SmallButton(L.T("폴더 고르기…"), L.T("원하는 폴더를 골라 그 안에서만 찾을 때.\n그 아래 폴더까지 훑어요."));
            allButton = SmallButton(L.T("PC 전체"), L.T("폴더 지정을 풀고 다시 PC 전체에서 찾을 때."));
            allButton.Visible = false;
            PlacesButton = SmallButton(L.T("고정·제외 폴더…"), L.T("늘 같은 폴더에서만 찾고 싶을 때(고정), 결과에 안 나오게 할 폴더가 있을 때(제외) 눌러요.\n[저장]해야 바뀌고 다음에 켜도 그대로예요."));
            PlacesButton.Click += delegate { OpenPlaces(); };

            findButton = SmallButton(L.T("찾기 (Enter)"), L.T("글자를 다 적은 뒤에 눌러요.\n파일은 읽기만 하고 안 바꿔요."));
            ((RoundedButton)findButton).Kind = Kind.Primary;
            stopButton = SmallButton(L.T("멈추기 (Esc)"), L.T("오래 걸리거나 이미 찾았을 때.\n지금까지 찾은 것은 남아요."));
            findButton.Visible = stopButton.Visible = false;
            hereButton.Click += delegate
            {
                string folder = currentFolder == null ? null : currentFolder();
                if (IsFileFolder(folder)) PickFolder(folder);
                else ShowNotice(L.T("지금 칸은 일반 폴더가 아니에요. '폴더 고르기…'를 눌러 주세요"));
            };
            allButton.Click += delegate { SetNameFolder(null); };
            folderButton.Click += delegate { ChooseContentFolder(); };
            findButton.Click += delegate { StartContent(); };
            stopButton.Click += delegate { StopContent(); };
            contentBar.Controls.AddRange(new Control[] { folderLabel, hereButton, folderButton, allButton, PlacesButton, findButton, stopButton });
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
            if (inside && nameFolder != null) contentFolder = nameFolder;   // 고른 폴더는 두 방식이 같이 씀
            if (inside) SetScan(null);
            else if (nameFolder != null && scan == null) SetScan(nameFolder);
            Text = inside ? L.T("문서 안 글자 찾기") : nameFolder != null ? L.T("폴더 안 파일 검색") : L.T("PC 전체 파일 검색");
            queryLabel.Text = inside ? L.T("문서 안에서 찾을 글자 (적고 Enter)") : L.T("파일 또는 폴더 이름");
            query.AccessibleName = queryLabel.Text;
            findButton.Visible = stopButton.Visible = inside;
            ShowFolderLabel();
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

        private void ShowFolderLabel()
        {
            bool inside = ContentMode;
            string folder = inside ? contentFolder : nameFolder;
            string text = L.F("찾는 폴더: {0}", (folder ?? (inside ? L.T("(먼저 골라 주세요)") : L.T("PC 전체"))));
            bool pinned = folder != null && folder.Equals(SearchPlaces.Fixed, StringComparison.OrdinalIgnoreCase);
            if (pinned) text = L.T("📌 고정 · ") + text;
            int skipped = SearchPlaces.Excluded.Length;
            if (skipped > 0) text += L.F(" · 제외 {0}곳", skipped);
            folderLabel.Text = text;
            folderLabel.ForeColor = pinned ? ExplorerTheme.Accent(0) : ForeColor;
            contentTip.SetToolTip(folderLabel, (folder ?? L.T("PC 전체")) +
                (pinned ? "\n" + L.T("색 글씨 = 고정 폴더예요. 찾기 창을 열 때마다 여기서 찾아요.") : "") +
                (skipped > 0 ? "\n" + L.T("제외 폴더는 건너뛰어요:") + "\n" + String.Join("\n", SearchPlaces.Excluded) : ""));
            allButton.Visible = !inside && nameFolder != null;
        }

        // v1.5.0: 저장된 고정 폴더가 있으면 창을 열 때 그 안에서 찾음(없어졌으면 PC 전체 + 알림)
        private void OpenFixedFolder()
        {
            string fix = SearchPlaces.Fixed;
            if (fix == null) { ShowFolderLabel(); return; }
            if (Directory.Exists(fix)) SetNameFolder(fix);
            else { ShowFolderLabel(); ShowNotice(L.T("고정 폴더를 찾을 수 없어 PC 전체에서 찾아요 (USB·네트워크가 빠졌는지 확인)")); }
        }

        // v1.5.0: 고정·제외 폴더 창 · [저장]했을 때만 바로 다시 찾음
        internal SearchPlacesDialog PlacesDialogForTest;
        internal void OpenPlaces()
        {
            string now = ContentMode ? contentFolder : nameFolder;
            if (now == null && currentFolder != null) { string f = currentFolder(); if (IsFileFolder(f)) now = f; }
            string before = SearchPlaces.Fixed;
            using (var dialog = new SearchPlacesDialog(Font, now))
            {
                PlacesDialogForTest = dialog;
                DialogResult result = dialog.ShowDialog(this);
                PlacesDialogForTest = null;
                if (result != DialogResult.OK) return;
            }
            ApplyPlaces(before);
        }

        internal void ApplyPlaces(string fixedBefore)
        {
            string fix = SearchPlaces.Fixed;
            bool changedFixed = !String.Equals(fix, fixedBefore, StringComparison.OrdinalIgnoreCase);
            if (changedFixed && !ContentMode) { if (fix != null && Directory.Exists(fix)) SetNameFolder(fix); else if (fix == null && String.Equals(nameFolder, fixedBefore, StringComparison.OrdinalIgnoreCase)) SetNameFolder(null); }
            else if (changedFixed && fix != null && Directory.Exists(fix)) { nameFolder = fix; SetContentFolder(fix); }
            if (!ContentMode && nameFolder != null && scan != null && String.Equals(scan.Folder, nameFolder, StringComparison.OrdinalIgnoreCase)) SetScan(nameFolder);   // 제외 목록이 바뀌었을 수 있어 다시 훑음
            ShowFolderLabel();
            if (!ContentMode) ResetSearch();
            ShowNotice(L.T("찾기 설정을 저장했어요"));
        }

        // '지금 폴더만'·'폴더 고르기'로 정한 폴더를 지금 방식에 맞게 씀
        private void PickFolder(string folder)
        {
            if (ContentMode) { nameFolder = nameFolder == null ? null : folder; SetContentFolder(folder); }
            else SetNameFolder(folder);
        }

        internal void ShowToday(string folder)
        {
            if (whereBox.SelectedIndex != 0) whereBox.SelectedIndex = 0;
            query.Text = "";
            SetNameFolder(IsFileFolder(folder) && Directory.Exists(folder) ? folder : null);
            kindBox.SelectedIndex = 2;     // 파일만
            periodBox.SelectedIndex = 1;   // 오늘
            sortBox.SelectedIndex = 3;     // 날짜 최신 먼저
            FilterChanged();
        }

        internal void SetNameFolder(string folder)
        {
            nameFolder = folder;
            SetScan(folder);
            Text = folder != null ? L.T("폴더 안 파일 검색") : L.T("PC 전체 파일 검색");
            ShowFolderLabel();
            ResetSearch();
            query.Focus();
        }

        private void SetScan(string folder)
        {
            if (scan != null) scan.Cancel();
            scan = folder == null ? null : new FolderScan(folder);
        }

        // 다른 창에서 파일을 바꾸고 돌아오면 다시 훑음
        private void RescanIfOld()
        {
            if (ContentMode || scan == null || !scan.Done || (DateTime.UtcNow - scan.Finished).TotalSeconds < 30) return;
            SetScan(nameFolder);
            ResetSearch();
        }

        private string ScanStatus(string message)
        {
            if (!scan.Done) return string.Format(L.T("폴더 훑는 중 · {0:N0}개 확인 · {1}"), scan.Seen, message);
            if (scan.Seen == 0 && scan.Failed > 0) return L.T("폴더를 열 수 없어요. 연결이 끊겼거나 권한이 없는지 확인해 주세요.");
            if (scan.Seen >= FolderScan.Limit) message += L.F(" · 파일이 너무 많아 {0}개까지만 봤어요", FolderScan.Limit.ToString("N0"));
            else if (scan.Failed > 0) message += string.Format(L.T(" · 못 연 곳 {0:N0}"), scan.Failed);
            return L.F("이 폴더 안 · {0}", message);
        }

        private void ChooseContentFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = L.T("이 안에서만 찾을 폴더"), ShowNewFolderButton = false })
            {
                string start = ContentMode ? contentFolder : nameFolder ?? (currentFolder == null ? null : currentFolder());
                if (IsFileFolder(start)) dialog.SelectedPath = start;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                PickFolder(dialog.SelectedPath);
            }
        }

        internal void SetContentFolder(string folder)
        {
            StopContent();
            contentFolder = folder;
            ShowFolderLabel();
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
            if (text.Length == 0) { ShowNotice(L.T("찾을 글자를 먼저 적어 주세요")); query.Focus(); return; }
            if (contentFolder == null) { ShowNotice(L.T("찾을 폴더를 먼저 골라 주세요")); return; }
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
            if (content == null) message = L.T("고른 폴더와 그 아래 폴더의 문서를 읽어요 · 글자를 적고 Enter");
            else if (running)
                message = String.Format(L.T("{0} · 찾음 {1:N0}개 · 문서 {2:N0}개 읽음 · {3}"), content.Cancelled ? L.T("멈추는 중") : L.T("찾는 중"), content.Found, content.Seen,
                    Places.ShortName(content.Current));
            else if (content.FoldersFailed > 0 && content.Seen == 0 && content.Found == 0 && content.OtherFormat == 0 && content.Online == 0)
                message = L.T("폴더를 열 수 없어요. 연결이 끊겼거나 권한이 없는지 확인해 주세요.");
            else
            {
                message = String.Format(L.T("{0} · 찾음 {1:N0}개 · 문서 {2:N0}개 읽음"), content.Cancelled ? L.T("멈췄어요") : content.Found >= ContentSearch.HitLimit ? L.T("1,000개에서 멈췄어요(글자를 더 적어 좁혀요)") : L.T("다 찾았어요"),
                    content.Found, content.Seen);
                string skipped = content.Skipped();
                if (skipped.Length > 0) message += L.F(" · 못 본 것: {0}", skipped);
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
        internal FolderScan TestScan { get { return scan; } }
        internal Button[] TestFolderButtons { get { return new[] { hereButton, folderButton, allButton }; } }
        internal string TestFolderText { get { return folderLabel.Text; } }
        internal string TestFolder { get { return contentFolder; } }
        internal Control[] TestContentControls { get { return new Control[] { whereBox, folderButton, findButton, stopButton }; } }
        internal string TestTip(Control c) { return contentTip.GetToolTip(c); }
#endif
    }
}
