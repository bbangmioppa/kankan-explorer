using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKan
{
    // 12/7 아이디어 4: 가리키는 곳이 없어진 바로가기(.lnk) 찾기. 목록만 보여 주고, 지우기는 확인한 뒤 휴지통.
    // 뽑힌 USB·끊긴 네트워크처럼 '지금 확인할 길이 없는 것'은 깨짐이 아니라 '확인 안 됨'(처음부터 체크 안 함).
    internal enum LinkState { Fine, Broken, Unknown }

    internal sealed class LinkResult
    {
        public string Link, Target, Why;
        public LinkState State;
    }

    internal static class BrokenLinks
    {
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int length, IntPtr findData, uint flags);
        }
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink { }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetFileAttributes(string path);

        // 점검에서 'USB를 뽑은 드라이브' 등을 흉내 내려고 바꿔 끼울 수 있게
        internal static Func<string, DriveType> DriveKind = root => new DriveInfo(root).DriveType;
        internal static string SystemRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        private const int RemoteWaitMs = 2000;

        // 바로가기에 적힌 대상만 읽는다(대상을 찾아다니거나 바로가기를 고치지 않음). 못 읽으면 null
        internal static string ReadTarget(string link)
        {
            object shell = new ShellLink();
            try
            {
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)shell).Load(link, 0);
                var path = new StringBuilder(1024);
                ((IShellLinkW)shell).GetPath(path, path.Capacity, IntPtr.Zero, 0x4);   // SLGP_RAWPATH
                return path.ToString();
            }
            catch (Exception) { return null; }
            finally { Marshal.ReleaseComObject(shell); }
        }

        internal static LinkResult Check(string link, string target, HashSet<string> deadRoots)
        {
            var result = new LinkResult { Link = link, Target = target ?? "", State = LinkState.Fine };
            if (target == null) return Unknown(result, L.T("바로가기 파일을 읽지 못했어요"));
            string path = Environment.ExpandEnvironmentVariables(target).Trim();
            // 제어판·앱·인터넷 주소처럼 파일 경로가 아닌 바로가기는 대상이 아님
            if (path.Length < 3 || path.IndexOf('%') >= 0 || !(path.StartsWith(@"\\") || (path[1] == ':' && path[2] == '\\'))) return result;
            result.Target = path;
            try
            {
                if (path.StartsWith(@"\\"))
                {
                    string[] parts = path.Substring(2).Split('\\');
                    string share = @"\\" + parts[0] + (parts.Length > 1 ? "\\" + parts[1] : "");
                    return Remote(result, path, share, deadRoots, L.T("네트워크 위치라 지금은 확인할 수 없어요"));
                }
                string root = path.Substring(0, 3);
                DriveType kind = DriveKind(root);
                if (kind == DriveType.NoRootDirectory) return Unknown(result, L.F("{0} 드라이브가 지금 없어요(USB를 뺐거나 연결 끊김)", root.Substring(0, 2)));
                if (kind != DriveType.Fixed && kind != DriveType.Ram)
                    return Remote(result, path, root, deadRoots, kind == DriveType.Network ? L.T("네트워크 드라이브라 지금은 확인할 수 없어요") : L.T("USB·CD에서 못 찾았어요(다른 것을 꽂았을 수 있어요)"));
                int error = Probe(path);
                if (error == 0) return result;
                if (error != 2 && error != 3) return Unknown(result, L.T("권한이 없거나 응답이 없어 확인 못 했어요"));
                // 64비트 설치 위치에 있는데 바로가기에는 (x86)으로 적힌 경우
                if (path.IndexOf(" (x86)\\", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    int at = path.IndexOf(" (x86)\\", StringComparison.OrdinalIgnoreCase);
                    if (Probe(path.Remove(at, 6)) == 0) return result;
                }
                if (!String.Equals(root, SystemRoot, StringComparison.OrdinalIgnoreCase))
                {
                    // 외장 하드는 '고정 드라이브'로 보이기도 함: 바로 위 폴더가 있을 때만 깨짐이라고 말한다
                    string parent = Path.GetDirectoryName(path);
                    if (parent == null || parent.Length <= 3 || Probe(parent) != 0)
                        return Unknown(result, L.T("다른 드라이브에서 못 찾았어요(외장 하드가 바뀌었을 수 있어요)"));
                }
                result.State = LinkState.Broken;
                result.Why = L.T("가리키던 파일·폴더가 없어요");
                return result;
            }
            catch (Exception ex)
            {
                if (!(ex is ArgumentException || ex is IOException || ex is NotSupportedException || ex is UnauthorizedAccessException)) throw;
                return Unknown(result, L.T("대상 이름을 읽지 못했어요"));
            }
        }

        private static LinkResult Unknown(LinkResult result, string why) { result.State = LinkState.Unknown; result.Why = why; return result; }

        private static int Probe(string path)
        {
            if (GetFileAttributes(path.Length >= 248 && !path.StartsWith(@"\\") ? @"\\?\" + path : path) != 0xFFFFFFFF) return 0;
            int error = Marshal.GetLastWin32Error();
            return error == 0 ? 2 : error;
        }

        // 끊긴 곳은 응답이 아주 늦을 수 있어 2초만 기다리고, 한 번 늦은 곳은 다시 두드리지 않는다
        private static LinkResult Remote(LinkResult result, string path, string root, HashSet<string> deadRoots, string why)
        {
            if (deadRoots.Contains(root)) return Unknown(result, why);
            bool found = false;
            var done = new ManualResetEvent(false);
            var thread = new Thread(delegate()
            {
                try { found = Probe(path) == 0; }
                catch (Exception) { }
                done.Set();
            }) { IsBackground = true };
            thread.Start();
            if (!done.WaitOne(RemoteWaitMs)) { deadRoots.Add(root); return Unknown(result, why); }
            return found ? result : Unknown(result, why);
        }
    }

    internal sealed class BrokenLinkScan
    {
        internal readonly ConcurrentQueue<LinkResult> Found = new ConcurrentQueue<LinkResult>();
        internal volatile bool Done;
        private volatile bool cancel;
        internal int Checked, FoldersFailed;
        private readonly string root;
        private readonly bool deep;

        internal BrokenLinkScan(string root, bool deep) { this.root = root; this.deep = deep; }
        internal bool Cancelled { get { return cancel; } }
        internal void Cancel() { cancel = true; }

        internal void Start()
        {
            var thread = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            thread.SetApartmentState(ApartmentState.STA);   // 바로가기 읽기(COM)
            thread.Start();
        }

        private void Work()
        {
            try
            {
                var dead = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var folders = new Queue<string>();
                folders.Enqueue(root);
                while (!cancel && folders.Count > 0)
                {
                    var links = new List<string>();
                    if (!PcFileIndex.ListFolder(folders.Dequeue(), f => { if (deep) folders.Enqueue(f); },
                        (entry, online) => { if (!online && entry.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) links.Add(entry.Path); },
                        () => cancel)) Interlocked.Increment(ref FoldersFailed);
                    foreach (string link in links)
                    {
                        if (cancel) break;
                        var result = BrokenLinks.Check(link, BrokenLinks.ReadTarget(link), dead);
                        Interlocked.Increment(ref Checked);
                        if (result.State != LinkState.Fine) Found.Enqueue(result);
                    }
                }
            }
            catch (Exception ex) { Program.Log("바로가기 찾기: " + ex.GetType().Name); }
            finally { Done = true; }
        }
    }

    internal sealed class BrokenLinkDialog : Form
    {
        private readonly Label folderLabel = new Label { UseMnemonic = false }, status = new Label { UseMnemonic = false };
        private readonly CheckBox deep = new CheckBox { Text = L.T("아래 폴더까지"), Checked = true, AutoSize = true };
        private readonly ListView list = new ListView();
        private readonly Button choose, find, stop, delete, open, close;
        private readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 100 };
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };
        private readonly Action<string> openFolder;
        private BrokenLinkScan scan;
        private string folder;
        private bool finished = true;
        private int brokenRows;   // 깨진 줄은 위에 모아 둠
        // 점검에서 확인 창 대신 답하려고(평소엔 null)
        internal static Func<string, bool> Confirm;

        internal BrokenLinkDialog(string startFolder, Action<string> openFolder)
        {
            this.openFolder = openFolder;
            folder = startFolder;
            Text = L.T("깨진 바로가기 찾기");
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = ExplorerTheme.UiFont(9.5f);
            ClientSize = new Size(900, 520);
            MinimumSize = new Size(640, 360);
            MinimizeBox = false;
            ShowInTaskbar = false;
            KeyPreview = true;

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 8, 10, 4), WrapContents = true };
            folderLabel.AutoSize = false;
            folderLabel.AutoEllipsis = true;
            folderLabel.Width = 420;
            folderLabel.Height = Font.Height + 10;
            folderLabel.TextAlign = ContentAlignment.MiddleLeft;
            choose = Button(L.T("폴더 바꾸기…"), 120, L.T("다른 폴더의 바로가기를 볼 때."));
            find = Button(L.T("찾기"), 80, L.T("고른 폴더의 바로가기를 하나씩 확인해요.\n찾기만 하고 아무것도 안 지워요."));
            stop = Button(L.T("멈추기"), 80, L.T("오래 걸릴 때. 지금까지 찾은 것은 남아요."));
            deep.Margin = new Padding(6, 6, 0, 0);
            tips.SetToolTip(deep, L.T("끄면 고른 폴더 바로 안의 바로가기만 봐요."));
            top.Controls.AddRange(new Control[] { folderLabel, choose, find, stop, deep });

            list.Dock = DockStyle.Fill;
            list.View = System.Windows.Forms.View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.HideSelection = false;
            list.ShowItemToolTips = true;
            list.Columns.Add(L.T("바로가기"), 190);
            list.Columns.Add(L.T("상태"), 250);
            list.Columns.Add(L.T("가리키던 곳"), 250);
            list.Columns.Add(L.T("바로가기가 있는 곳"), 180);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, RowCount = 2, Padding = new Padding(10, 4, 10, 8) };
            status.AutoSize = true;
            status.Margin = new Padding(0, 2, 0, 6);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
            close = Button(L.T("닫기"), 80, L.T("아무것도 지우지 않고 닫아요."));
            delete = Button(L.T("고른 것 휴지통으로…"), 170, L.T("체크한 바로가기를 지울 때.\n먼저 물어보고, 원래 파일은 안 건드려요."));
            open = Button(L.T("있는 폴더 열기"), 130, L.T("지우기 전에 어디 있는 바로가기인지 볼 때."));
            buttons.Controls.AddRange(new Control[] { close, delete, open });
            bottom.Controls.Add(status, 0, 0);
            bottom.Controls.Add(buttons, 0, 1);
            // 결과 줄이 길 때(영어 화면·창을 줄였을 때) 오른쪽이 잘리지 않고 줄을 바꿔 보이게
            bottom.Resize += delegate { status.MaximumSize = new Size(Math.Max(200, bottom.ClientSize.Width - bottom.Padding.Horizontal), 0); };

            Controls.Add(list);
            Controls.Add(top);
            Controls.Add(bottom);

            choose.Click += delegate { ChooseFolder(); };
            find.Click += delegate { Start(); };
            stop.Click += delegate { if (scan != null) scan.Cancel(); };
            delete.Click += delegate { DeleteChecked(); };
            open.Click += delegate { OpenContaining(); };
            close.Click += delegate { Close(); };
            list.ItemChecked += delegate { UpdateButtons(); };
            list.SelectedIndexChanged += delegate { UpdateButtons(); };
            list.DoubleClick += delegate { OpenContaining(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Escape) return;
                e.SuppressKeyPress = true;
                if (!finished && !scan.Cancelled) scan.Cancel(); else Close();
            };
            tick.Tick += delegate { Drain(); };
            FormClosed += delegate { if (scan != null) scan.Cancel(); tick.Dispose(); tips.Dispose(); };
            MainForm.SkinDialog(this);
            list.BackColor = ExplorerTheme.Field;
            list.ForeColor = ExplorerTheme.Text;
            ShowFolderName();
            status.Text = L.T("[찾기]를 누르면 바로가기를 확인해요. 찾기만 하고 아무것도 안 지워요.");
            UpdateButtons();
        }

        private Button Button(string text, int width, string tip)
        {
            var button = new RoundedButton { Text = text, AutoSize = true, MinimumSize = new Size(width, Math.Max(36, Font.Height + 14)), Margin = new Padding(0, 0, 8, 0),
                Kind = L.Ko(text) == "찾기" ? Kind.Primary : L.Ko(text).Contains("휴지통") ? Kind.Danger : Kind.Auto };
            if (L.Ko(text).Contains("휴지통")) button.Icon = "trash";
            tips.SetToolTip(button, tip);
            return button;
        }

        private void ShowFolderName()
        {
            folderLabel.Text = L.F("폴더: {0}", (folder ?? L.T("(먼저 골라 주세요)")));
            tips.SetToolTip(folderLabel, folder);
        }

        private void ChooseFolder()
        {
            using (var picker = new FolderBrowserDialog { Description = L.T("깨진 바로가기를 찾을 폴더"), ShowNewFolderButton = false })
            {
                if (folder != null) picker.SelectedPath = folder;
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                SetFolder(picker.SelectedPath);
            }
        }

        internal void SetFolder(string path)
        {
            if (scan != null) scan.Cancel();
            folder = path;
            ShowFolderName();
            UpdateButtons();
        }

        internal void Start()
        {
            if (folder == null) return;
            if (scan != null) scan.Cancel();
            list.Items.Clear();
            brokenRows = 0;
            scan = new BrokenLinkScan(folder, deep.Checked);
            finished = false;
            scan.Start();
            tick.Start();
            UpdateButtons();
        }

        private void Drain()
        {
            if (scan == null) return;
            bool done = scan.Done;   // 끝 표시를 먼저 읽어야 마지막 결과를 놓치지 않음
            LinkResult result;
            if (!scan.Found.IsEmpty)
            {
                list.BeginUpdate();
                for (int i = 0; i < 100 && scan.Found.TryDequeue(out result); i++) AddRow(result);
                list.EndUpdate();
            }
            int broken = brokenRows, unknown = list.Items.Count - brokenRows;
            if (done && scan.Found.IsEmpty)
            {
                finished = true;
                tick.Stop();
                status.Text = L.F("{0} · 바로가기 {1}개 확인 · 깨짐 {2} · 확인 안 됨 {3}{4}{5}{6}", (scan.Cancelled ? L.T("멈췄어요") : L.T("다 봤어요")), scan.Checked, broken, unknown, (scan.FoldersFailed > 0 ? L.F(" · 못 연 폴더 {0}", scan.FoldersFailed) : ""), (broken + unknown == 0 && !scan.Cancelled && scan.Checked > 0 ? L.T(" · 깨진 것이 없어요") : ""), (unknown > 0 ? L.T("  (확인 안 됨은 체크 안 해 뒀어요)") : ""));
                UpdateButtons();
            }
            else status.Text = L.F("확인 중… 바로가기 {0}개 · 깨짐 {1} · 확인 안 됨 {2}", scan.Checked, broken, unknown);
        }

        private void AddRow(LinkResult result)
        {
            var item = new ListViewItem(new[] { Path.GetFileNameWithoutExtension(result.Link),
                (result.State == LinkState.Broken ? L.T("깨짐 · ") : L.T("확인 안 됨 · ")) + result.Why, result.Target, Path.GetDirectoryName(result.Link) })
            {
                Tag = result,
                Checked = result.State == LinkState.Broken,
                ToolTipText = result.Why + "\n" + result.Target
            };
            if (result.State == LinkState.Unknown) item.ForeColor = ExplorerTheme.MutedText;
            // 깨진 것을 위에
            if (result.State == LinkState.Broken) list.Items.Insert(brokenRows++, item);
            else list.Items.Add(item);
        }

        private void UpdateButtons()
        {
            find.Enabled = finished && folder != null;
            stop.Enabled = !finished && scan != null && !scan.Cancelled;
            delete.Enabled = finished && list.CheckedItems.Count > 0;
            open.Enabled = list.SelectedItems.Count > 0 && openFolder != null;
        }

        internal void DeleteChecked()
        {
            if (!finished) return;
            var rows = list.CheckedItems.Cast<ListViewItem>().ToList();
            if (rows.Count == 0) return;
            // 지우기 직전에 한 번 더: 그사이 다시 생긴 것은 뺀다
            var dead = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int revived = 0;
            foreach (var row in rows.ToList())
            {
                var was = (LinkResult)row.Tag;
                if (was.State != LinkState.Broken || BrokenLinks.Check(was.Link, BrokenLinks.ReadTarget(was.Link), dead).State != LinkState.Fine) continue;
                row.Checked = false;
                rows.Remove(row);
                row.SubItems[1].Text = L.T("지금은 정상이에요");
                revived++;
            }
            if (rows.Count == 0) { status.Text = L.T("다시 확인하니 모두 정상이에요. 지운 것은 없어요."); return; }
            var paths = rows.Select(r => ((LinkResult)r.Tag).Link).ToArray();
            int unknown = rows.Count(r => ((LinkResult)r.Tag).State == LinkState.Unknown);
            bool network = paths.Any(NetworkDelete.IsNetworkPath);
            string question = L.F("바로가기 {0}개를 휴지통으로 보낼까요?\n바로가기만 지워지고, 원래 파일·폴더는 건드리지 않아요.{1}{2}{3}", paths.Length, (unknown > 0 ? L.F("\n\n⚠ '확인 안 됨' {0}개가 들어 있어요. USB·네트워크를 연결하면 멀쩡할 수 있어요.", unknown) : ""), (network ? L.T("\n\n⚠ 네트워크 폴더의 바로가기는 휴지통 없이 바로 지워질 수 있어요.") : ""), (revived > 0 ? L.F("\n\n(다시 확인하니 정상인 {0}개는 뺐어요)", revived) : ""));
            bool yes = Confirm != null ? Confirm(question)
                : MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            if (!yes) return;
            FileOps.Run(this, FileOps.Delete, paths, null, network);
            int gone = 0;
            foreach (var row in rows)
                if (!File.Exists(((LinkResult)row.Tag).Link)) { list.Items.Remove(row); gone++; }
            status.Text = gone == paths.Length ? L.F("바로가기 {0}개를 지웠어요(휴지통에서 되살릴 수 있어요).", gone)
                : L.F("{0}개를 지웠고 {1}개는 못 지웠어요(쓰는 중이거나 권한 없음).", gone, (paths.Length - gone));
            if (network && gone > 0) status.Text = status.Text.Replace("(휴지통에서 되살릴 수 있어요)", "").Replace(" (recoverable from the Recycle Bin)", "");
            UpdateButtons();
        }

        private void OpenContaining()
        {
            if (list.SelectedItems.Count == 0 || openFolder == null) return;
            openFolder(Path.GetDirectoryName(((LinkResult)list.SelectedItems[0].Tag).Link));
        }

#if KANKAN_TESTS
        internal ListView TestList { get { return list; } }
        internal string TestStatus { get { return status.Text; } }
        internal bool TestFinished { get { return finished; } }
        internal BrokenLinkScan TestScan { get { return scan; } }
        internal Control[] TestControls { get { return new Control[] { choose, find, stop, delete, open, close, deep }; } }
        internal string TestTip(Control c) { return tips.GetToolTip(c); }
        internal bool TestDeleteEnabled { get { return delete.Enabled; } }
#endif
    }

    public partial class MainForm
    {
        internal BrokenLinkDialog NewBrokenLinkDialog()
        {
            string folder = Active.Current == null ? null : Active.Current.ParsingName;
            if (folder == null || !BrowserFolderCatch.IsFileSystemPath(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return new BrokenLinkDialog(folder, GoActive);
        }

        private BrokenLinkDialog brokenLinkWindow;

        // 창을 띄워 둔 채 칸칸을 계속 쓸 수 있게(모달 아님)
        internal void ShowBrokenLinks()
        {
            if (brokenLinkWindow == null || brokenLinkWindow.IsDisposed)
            {
                brokenLinkWindow = NewBrokenLinkDialog();
                brokenLinkWindow.Show(this);
            }
            brokenLinkWindow.Activate();
        }
    }
}
