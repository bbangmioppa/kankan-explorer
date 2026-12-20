// v1.5.0: 파일 찾기 '고정 폴더'·'제외 폴더'와 PC 색인 파일 자리.
// 설정은 data\search-places.txt 한 곳(저장한 것만 남음 · 다음에 켜도 그대로). 업무 폴더 경로는 data 안에만 적어요.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static class SearchPlaces
    {
        internal const string FileName = "search-places.txt";
        private static volatile string fixedFolder;
        private static volatile string[] excluded = new string[0];
        private static bool loaded;

        internal static string Fixed { get { EnsureLoaded(); return fixedFolder; } }
        internal static string[] Excluded { get { EnsureLoaded(); return excluded; } }

        private static void EnsureLoaded() { if (!loaded) Load(); }

        internal static void Load()
        {
            loaded = true;
            string fix = null;
            var list = new List<string>();
            try
            {
                string path = Path.Combine(Store.Dir, FileName);
                if (File.Exists(path))
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("fixed=", StringComparison.Ordinal)) { string v = Clean(line.Substring(6)); if (v != null) fix = v; }
                        else if (line.StartsWith("exclude=", StringComparison.Ordinal)) { string v = Clean(line.Substring(8)); if (v != null && !Contains(list, v)) list.Add(v); }
                    }
            }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; }
            fixedFolder = fix;
            excluded = list.ToArray();
        }

        // 저장 실패하면 false(값은 안 바뀜)
        internal static bool Save(string fix, IList<string> exclude)
        {
            var lines = new List<string> { "# 칸칸 파일 찾기 설정 (fixed=고정 폴더 · exclude=제외 폴더)" };
            string f = Clean(fix);
            if (f != null) lines.Add("fixed=" + f);
            var list = new List<string>();
            foreach (string e in exclude) { string v = Clean(e); if (v != null && !Contains(list, v)) { list.Add(v); lines.Add("exclude=" + v); } }
            try
            {
                string path = Path.Combine(Store.Dir, FileName), temp = path + ".tmp";
                File.WriteAllLines(temp, lines.ToArray(), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; return false; }
            loaded = true;
            fixedFolder = f;
            excluded = list.ToArray();
            return true;
        }

        private static string Clean(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return null;
            path = path.Trim();
            if (path.Length > 3) path = path.TrimEnd('\\');
            return path;
        }

        private static bool Contains(List<string> list, string v) { return list.Any(x => x.Equals(v, StringComparison.OrdinalIgnoreCase)); }

        // 제외 폴더 자신이거나 그 아래에 있으면 true
        internal static bool IsExcluded(string path) { return IsUnder(path, Excluded); }

        internal static bool IsUnder(string path, string[] folders)
        {
            if (String.IsNullOrEmpty(path) || folders == null) return false;
            foreach (string f in folders)
            {
                if (path.Equals(f, StringComparison.OrdinalIgnoreCase)) return true;
                string root = f.EndsWith("\\") ? f : f + "\\";
                if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // ── 항목 631: PC 색인 파일 자리 ──
        // data 폴더가 OneDrive 안이면 색인(약 100MB)을 OneDrive 밖 LocalAppData 로 옮겨 저장(동기화로 올라가지 않게).
        // OneDrive 밖이면 예전처럼 data 안. 옛 파일은 안 지우고, 새 자리에 없을 때 처음 한 번 읽어 와요.
        internal const string IndexName = "pc-file-index.bin";

        internal static string IndexPath(out string oldPath)
        {
            string data = Store.Dir;
            oldPath = Path.Combine(data, IndexName);
            string local;
            try { local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
            catch (PlatformNotSupportedException) { local = null; }
            string moved = MovedIndexPath(data, OneDriveRoots(), local);
            return moved ?? oldPath;
        }

        internal static string[] OneDriveRoots()
        {
            var roots = new List<string>();
            foreach (string name in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            {
                string v = Environment.GetEnvironmentVariable(name);
                if (!String.IsNullOrWhiteSpace(v) && !Contains(roots, v.TrimEnd('\\'))) roots.Add(v.TrimEnd('\\'));
            }
            return roots.ToArray();
        }

        // 시험하기 쉽게 경로만 받아 계산(폴더는 만들지만 파일은 안 건드림) · 옮길 필요 없으면 null
        internal static string MovedIndexPath(string dataDir, string[] oneDriveRoots, string localAppData)
        {
            if (String.IsNullOrEmpty(localAppData) || !IsUnder(Path.GetFullPath(dataDir), oneDriveRoots)) return null;
            if (IsUnder(Path.GetFullPath(localAppData), oneDriveRoots)) return null;
            try
            {
                string dir = Path.Combine(localAppData, "KanKanExplorer", "search-index-" + Fnv(Path.GetFullPath(dataDir).ToLowerInvariant()));
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, IndexName);
            }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)) throw; return null; }
        }

        private static string Fnv(string text)
        {
            uint h = 2166136261;
            foreach (char c in text) { h ^= c; h *= 16777619; }
            return h.ToString("x8");
        }
    }

    // 고정 폴더·제외 폴더 설정 창: [저장]을 눌러야 바뀌고 [취소]는 버려요.
    internal sealed class SearchPlacesDialog : Form
    {
        private readonly Label fixedLabel = new PathLabel { UseMnemonic = false, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        internal readonly ListBox ExcludeList = new ListBox { IntegralHeight = false, HorizontalScrollbar = true };
        private readonly ToolTip tip = new ToolTip { AutoPopDelay = 20000 };
        private readonly string suggested;
        internal string FixedValue;
        private bool dirty, closingByButton;
        internal RoundedButton SaveButton, CancelButton_, UseNowButton, PickButton, ClearButton, AddButton, RemoveButton;

        internal SearchPlacesDialog(Font font, string suggestedFolder)
        {
            suggested = suggestedFolder;
            Text = L.T("파일 찾기 설정 · 고정 폴더와 제외 폴더");
            Font = font;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; ShowIcon = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(640, 560);
            MinimumSize = new Size(520, 460);
            KeyPreview = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 7 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var intro = new Label { AutoSize = true, MaximumSize = new Size(590, 0), Margin = new Padding(0, 0, 0, 10), ForeColor = ExplorerTheme.MutedText,
                Text = L.T("언제 쓰나요? 늘 같은 폴더(예: 업무 폴더)에서만 찾는다면 '고정 폴더'로 정해 두세요. 찾기 창을 열 때마다 그 안에서 찾아요.\n" +
                           "백업·임시 폴더처럼 결과에 섞이면 귀찮은 곳은 '제외 폴더'에 넣으면 찾을 때 건너뛰어요.\n" +
                           "어떻게? 바꾼 뒤 [저장]을 눌러야 적용되고, 칸칸을 다시 켜도 그대로예요. [취소]는 바꾼 것을 버려요.") };
            layout.Controls.Add(intro, 0, 0);

            layout.Controls.Add(Title(L.T("고정 폴더 (찾기 창을 열면 늘 여기서 찾아요)")), 0, 1);
            var fixedRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = new Padding(0, 2, 0, 12) };
            fixedLabel.Width = 560; fixedLabel.Height = Math.Max(30, Font.Height + 10); fixedLabel.Margin = new Padding(0, 0, 0, 6);
            fixedRow.Controls.Add(fixedLabel);
            UseNowButton = Small(L.T("지금 찾는 폴더로"), L.T("찾기 창에서 지금 고른 폴더(또는 칸에서 보던 폴더)를 고정해요."));
            PickButton = Small(L.T("폴더 고르기…"), L.T("고정할 폴더를 직접 골라요. 그 아래 폴더까지 찾아요."));
            ClearButton = Small(L.T("고정 풀기"), L.T("고정을 풀면 찾기 창이 예전처럼 PC 전체에서 찾아요."));
            UseNowButton.Enabled = !String.IsNullOrEmpty(suggested);
            UseNowButton.Click += delegate { SetFixed(suggested); };
            PickButton.Click += delegate { string f = Choose(L.T("찾기 창을 열 때마다 이 안에서 찾을 폴더"), FixedValue ?? suggested); if (f != null) SetFixed(f); };
            ClearButton.Click += delegate { SetFixed(null); };
            fixedRow.Controls.AddRange(new Control[] { UseNowButton, PickButton, ClearButton });
            layout.Controls.Add(fixedRow, 0, 2);

            layout.Controls.Add(Title(L.T("제외 폴더 (찾을 때 이 폴더와 그 아래는 건너뛰어요)")), 0, 3);
            var exRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = new Padding(0, 2, 0, 6) };
            AddButton = Small(L.T("제외 폴더 추가…"), L.T("결과에 안 나오게 할 폴더를 골라요.\n예: 백업 폴더, 예전 자료 보관 폴더"));
            RemoveButton = Small(L.T("목록에서 빼기"), L.T("고른 줄을 제외 목록에서 빼요. 진짜 폴더는 그대로예요."));
            AddButton.Click += delegate
            {
                string f = Choose(L.T("찾을 때 건너뛸 폴더"), suggested);
                if (f == null) return;
                if (!ExcludeList.Items.Cast<string>().Any(x => x.Equals(f, StringComparison.OrdinalIgnoreCase))) { ExcludeList.Items.Add(f); dirty = true; }
                ExcludeList.SelectedItem = ExcludeList.Items.Cast<string>().First(x => x.Equals(f, StringComparison.OrdinalIgnoreCase));
                UpdateButtons();
            };
            RemoveButton.Click += delegate { RemoveSelected(); };
            exRow.Controls.AddRange(new Control[] { AddButton, RemoveButton });
            layout.Controls.Add(exRow, 0, 4);
            ExcludeList.Dock = DockStyle.Fill;
            ExcludeList.Margin = new Padding(0, 0, 0, 10);
            ExcludeList.AccessibleName = L.T("제외 폴더 목록");
            ExcludeList.SelectedIndexChanged += delegate { UpdateButtons(); };
            ExcludeList.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Delete) { e.Handled = true; RemoveSelected(); } };
            tip.SetToolTip(ExcludeList, L.T("여기 적힌 폴더는 '폴더 안에서 찾기'·'PC 전체'·'문서 안 글자' 모두에서 건너뛰어요.\n줄을 고르고 Delete 키나 [목록에서 빼기]로 뺄 수 있어요."));
            layout.Controls.Add(ExcludeList, 0, 5);

            var bottom = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
            CancelButton_ = Small(L.T("취소"), L.T("바꾼 것을 버리고 닫아요. 저장된 값은 그대로예요."));
            SaveButton = Small(L.T("저장"), L.T("바꾼 것을 저장해요. 다음에 켜도 그대로예요."));
            SaveButton.Kind = Kind.Primary;
            SaveButton.Margin = new Padding(8, 0, 0, 0);
            CancelButton_.Margin = new Padding(8, 0, 0, 0);
            SaveButton.Click += delegate { if (Commit()) { closingByButton = true; DialogResult = DialogResult.OK; Close(); } };
            CancelButton_.Click += delegate { closingByButton = true; DialogResult = DialogResult.Cancel; Close(); };
            bottom.Controls.Add(CancelButton_);
            bottom.Controls.Add(SaveButton);
            layout.Controls.Add(bottom, 0, 6);
            AcceptButton = SaveButton;

            FixedValue = SearchPlaces.Fixed;
            foreach (string f in SearchPlaces.Excluded) ExcludeList.Items.Add(f);
            ShowFixed();
            UpdateButtons();
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); } };
            // 바꾼 채 X/Esc 로 닫으면 물어봄(설정창과 같은 규칙)
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (closingByButton || !dirty || Quiet) return;
                var answer = MessageBox.Show(this, L.T("바꾼 내용을 저장할까요?"), Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel) e.Cancel = true;
                else if (answer == DialogResult.Yes) { if (Commit()) DialogResult = DialogResult.OK; else e.Cancel = true; }
                else DialogResult = DialogResult.Cancel;
            };
            MainForm.ApplySkinTo(this);
            intro.ForeColor = ExplorerTheme.MutedText;
            ExcludeList.BackColor = ExplorerTheme.Field;
            ExcludeList.ForeColor = ExplorerTheme.Text;
            ShowFixed();
            FormClosed += delegate { tip.Dispose(); };
        }

        internal bool Quiet;   // 시험용: 묻는 창 안 띄움
        internal bool Dirty { get { return dirty; } }

        private Label Title(string text)
        {
            return new Label { Text = text, AutoSize = true, Font = ExplorerTheme.UiFont(10f, FontStyle.Bold), Margin = new Padding(0, 4, 0, 2) };
        }

        private RoundedButton Small(string text, string tipText)
        {
            var b = new RoundedButton { Text = text, AutoSize = true, Margin = new Padding(0, 0, 8, 0), MinimumSize = new Size(96, Math.Max(34, Font.Height + 12)) };
            tip.SetToolTip(b, tipText);
            return b;
        }

        private string Choose(string description, string start)
        {
            using (var dialog = new FolderBrowserDialog { Description = description, ShowNewFolderButton = false })
            {
                if (!String.IsNullOrEmpty(start) && Directory.Exists(start)) dialog.SelectedPath = start;
                return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
            }
        }

        internal void SetFixed(string folder)
        {
            if (String.Equals(FixedValue, folder, StringComparison.OrdinalIgnoreCase)) return;
            FixedValue = folder;
            dirty = true;
            ShowFixed();
            UpdateButtons();
        }

        internal void AddExcluded(string folder)
        {
            if (ExcludeList.Items.Cast<string>().Any(x => x.Equals(folder, StringComparison.OrdinalIgnoreCase))) return;
            ExcludeList.Items.Add(folder); dirty = true; UpdateButtons();
        }

        internal void RemoveSelected()
        {
            int i = ExcludeList.SelectedIndex;
            if (i < 0) return;
            ExcludeList.Items.RemoveAt(i);
            dirty = true;
            if (ExcludeList.Items.Count > 0) ExcludeList.SelectedIndex = Math.Min(i, ExcludeList.Items.Count - 1);
            UpdateButtons();
        }

        private void ShowFixed()
        {
            bool on = !String.IsNullOrEmpty(FixedValue);
            fixedLabel.Text = on ? L.F("📌 {0}", FixedValue) : L.T("없음 · 찾기 창은 PC 전체에서 찾아요");
            fixedLabel.ForeColor = on ? ExplorerTheme.Accent(0) : ExplorerTheme.MutedText;
            tip.SetToolTip(fixedLabel, on ? L.T("색 글씨 = 고정됨. 찾기 창을 열면 이 폴더 안에서 찾아요.") : L.T("회색 글씨 = 고정 안 함."));
        }

        private void UpdateButtons()
        {
            ClearButton.Enabled = !String.IsNullOrEmpty(FixedValue);
            RemoveButton.Enabled = ExcludeList.SelectedIndex >= 0;
        }

        internal bool Commit()
        {
            if (SearchPlaces.Save(FixedValue, ExcludeList.Items.Cast<string>().ToList())) { dirty = false; return true; }
            if (!Quiet) MessageBox.Show(this, L.T("설정을 저장하지 못했어요. data 폴더에 쓸 수 있는지 확인해 주세요."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    // 12/18 최근 검색어 기억: 검색창에 친 말을 data\recent-search.txt 에만 적어 두고(이 PC 안), 다음에 한 글자만 쳐도 목록으로 골라요.
    internal static class RecentSearch
    {
        internal const string FileName = "recent-search.txt";
        internal const int Max = 15;
        private static readonly object gate = new object();

        internal static string[] Load()
        {
            var list = new List<string>();
            try
            {
                string path = Path.Combine(Store.Dir, FileName);
                if (File.Exists(path))
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string v = Fix(raw);
                        if (v != null && !list.Any(x => x.Equals(v, StringComparison.OrdinalIgnoreCase)) && list.Count < Max) list.Add(v);
                    }
            }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; }
            return list.ToArray();
        }

        // 맨 앞에 넣고(같은 말은 한 줄로) 최대 15개만 남김 · 저장 실패해도 검색은 그대로
        internal static void Add(string text)
        {
            string v = Fix(text);
            if (v == null) return;
            lock (gate)
            {
                var list = new List<string> { v };
                foreach (string old in Load()) if (!old.Equals(v, StringComparison.OrdinalIgnoreCase) && list.Count < Max) list.Add(old);
                try
                {
                    string path = Path.Combine(Store.Dir, FileName), temp = path + ".tmp";
                    File.WriteAllLines(temp, list.ToArray(), new UTF8Encoding(false));
                    if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                }
                catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; }
            }
        }

        // 너무 짧거나 긴 말·여러 줄은 기억하지 않음
        internal static string Fix(string text)
        {
            if (text == null) return null;
            text = text.Trim();
            if (text.Length < 2 || text.Length > 100 || text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0) return null;
            return text;
        }
    }
}
