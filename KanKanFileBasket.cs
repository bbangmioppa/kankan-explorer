using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed class FileBasket : Form
    {
        private static FileBasket window;
        private readonly ListView files = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, ShowItemToolTips = true };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 29, AutoEllipsis = true };
        private readonly Button remove = new RoundedButton { Text = L.T("목록에서 빼기"), AutoSize = true };
        private readonly Button copy = new RoundedButton { Text = L.T("모두 복사"), AutoSize = true };
        private readonly Button clear = new RoundedButton { Text = L.T("목록 비우기"), AutoSize = true };

        internal static void ShowFor(Form owner, IEnumerable<string> paths)
        {
            if (window == null || window.IsDisposed)
            {
                window = new FileBasket();
                window.Show(owner);
            }
            window.AddFiles(paths);
            if (!window.Visible) window.Show(owner);
            if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
            window.Activate();
        }

        internal FileBasket()
        {
            Text = L.T("파일 바구니");
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(680, 355);
            MinimumSize = new Size(440, 260);
            Padding = new Padding(12);
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (e.CloseReason != CloseReason.UserClosing) return;
                e.Cancel = true;
                Hide();
            };
            files.AccessibleName = Text;
            files.Columns.Add(L.T("파일 이름"), 215);
            files.Columns.Add(L.T("원본 폴더"), 420);
            files.SelectedIndexChanged += delegate { UpdateStatus(); };
            files.ItemDrag += delegate
            {
                string[] paths = ReadyPaths();
                if (paths.Length != 0) files.DoDragDrop(CreateFileDrop(paths), DragDropEffects.Copy);
            };
            files.AllowDrop = true;
            files.DragEnter += AllowFiles;
            files.DragOver += AllowFiles;
            files.DragDrop += delegate(object sender, DragEventArgs e)
            {
                if (e.Effect == DragDropEffects.Copy) AddFiles(e.Data.GetData(DataFormats.FileDrop) as string[] ?? new string[0]);
            };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, WrapContents = false };
            actions.Controls.AddRange(new Control[] { copy, remove, clear });
            copy.Click += delegate
            {
                string[] paths = ReadyPaths();
                if (paths.Length == 0) return;
                try
                {
                    Clipboard.SetDataObject(CreateFileDrop(paths), true, 5, 50);
                    status.Text = L.F("{0}개를 복사했어요. 첨부할 앱에서 붙여넣으세요.", paths.Length);
                }
                catch (ExternalException) { status.Text = L.T("클립보드를 사용할 수 없어요. 잠시 뒤 다시 눌러 주세요."); }
            };
            remove.Click += delegate
            {
                foreach (ListViewItem item in files.SelectedItems.Cast<ListViewItem>().ToArray()) files.Items.Remove(item);
                UpdateStatus();
            };
            clear.Click += delegate { files.Items.Clear(); UpdateStatus(); };
            Controls.Add(files);
            Controls.Add(status);
            Controls.Add(actions);
            MainForm.ApplySkinTo(this);
            UpdateStatus();
        }

        private static void AllowFiles(object sender, DragEventArgs e)
        {
            e.Effect = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffect & DragDropEffects.Copy) != 0
                ? DragDropEffects.Copy : DragDropEffects.None;
        }

        internal void AddFiles(IEnumerable<string> paths)
        {
            var present = new HashSet<string>(AllPaths(), StringComparer.OrdinalIgnoreCase);
            files.BeginUpdate();
            try
            {
                foreach (string path in paths)
                {
                    if (!File.Exists(path)) continue;
                    string full = Path.GetFullPath(path);
                    if (!present.Add(full)) continue;
                    string folder = Path.GetDirectoryName(full);
                    string folderName = Path.GetFileName(folder);
                    var row = new ListViewItem(Path.GetFileName(full)) { Tag = full, ToolTipText = full };
                    row.SubItems.Add(String.IsNullOrEmpty(folderName) ? folder : folderName + "  ·  " + folder);
                    files.Items.Add(row);
                }
            }
            finally { files.EndUpdate(); }
            UpdateStatus();
        }

        internal string[] AllPaths()
        {
            return files.Items.Cast<ListViewItem>().Select(row => (string)row.Tag).ToArray();
        }

        private string[] ReadyPaths()
        {
            string[] paths = AllPaths();
            int missing = paths.Count(path => !File.Exists(path));
            if (missing == 0) return paths;
            foreach (ListViewItem row in files.Items) row.Selected = !File.Exists((string)row.Tag);
            status.Text = L.F("원본을 찾을 수 없는 파일이 {0}개 있어요. 목록에서 빼거나 원래 위치를 확인해 주세요.", missing);
            return new string[0];
        }

        internal static DataObject CreateFileDrop(string[] paths)
        {
            var bag = new System.Collections.Specialized.StringCollection();
            bag.AddRange(paths);
            var data = new DataObject();
            data.SetFileDropList(bag);
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
            return data;
        }

        private void UpdateStatus()
        {
            clear.Enabled = copy.Enabled = files.Items.Count > 0;
            remove.Enabled = files.SelectedItems.Count > 0;
            status.Text = files.Items.Count == 0 ? L.T("파일을 여기로 끌거나 오른쪽 클릭 메뉴에서 담으세요.")
                : L.F("{0}개 · 첨부할 앱으로 끌거나 복사해서 붙여넣으세요.", files.Items.Count);
        }
    }
}
