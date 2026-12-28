using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.0 파일을 왼쪽 폴더 나무와 탭에도 끌어 놓는다. 끄기: dropin=0
    //  - 나무: 폴더 위에 놓으면 그 폴더로. 잠깐 머물면 하위 폴더가 펼쳐지고, 위아래 끝에서는 저절로 굴러간다.
    //  - 탭: 0.6초 머물면 그 탭이 앞으로 나와 이어서 놓을 수 있다. 탭 이름 위에 바로 놓으면 그 폴더로.
    //  - 규칙은 목록과 같다: 같은 드라이브는 옮기기, 다른 드라이브는 복사, Ctrl=복사, Shift=옮기기.
    static class DropIn
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        static TreeView tree; static TreeNode aim; static DateTime since; static bool said;
        static Control hoverPane; static TabPage hoverPage; static DateTime hoverAt; static Timer hover;

        public static void Install()
        {
            if (!Prefs.On("dropin")) return;
            tree = (TreeView)View.Get(View.Main, "tree"); tree.AllowDrop = true;
            tree.DragEnter += Over; tree.DragOver += Over; tree.DragLeave += (s, e) => { Aim(null); Say(null); };
            tree.DragDrop += (s, e) => { string[] files; string to; var what = Plan(e, Folder(tree.GetNodeAt(tree.PointToClient(new Point(e.X, e.Y)))), out files, out to); Aim(null); Say(null); Put(e, what, files, to); };
            Live.PaneCame += Tabs;
        }

        // 무엇을 할지: 못 놓으면 None
        static DragDropEffects Plan(DragEventArgs e, string folder, out string[] files, out string to)
        {
            files = null; to = folder; if (Busy) return DragDropEffects.None;      // 앞서 놓은 것이 끝나야 다음 것을 받음(칸칸의 붙여넣기 규칙)
            files = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; to = folder;
            if (files == null || files.Length == 0 || string.IsNullOrEmpty(folder) || folder.StartsWith("::")) return DragDropEffects.None;
            string dest = folder.TrimEnd('\\'); bool here = true;
            foreach (string f in files)
            {
                string c = f.TrimEnd('\\'); if (string.Equals(c, dest, StringComparison.OrdinalIgnoreCase) || (dest + "\\").StartsWith(c + "\\", StringComparison.OrdinalIgnoreCase)) return DragDropEffects.None;
                if (!string.Equals((Path.GetDirectoryName(c) ?? "").TrimEnd('\\'), dest, StringComparison.OrdinalIgnoreCase)) here = false;
            }
            bool ctrl = (e.KeyState & 8) != 0, shift = (e.KeyState & 4) != 0; if (here && !ctrl) return DragDropEffects.None;
            var want = ctrl ? DragDropEffects.Copy : shift || files.All(f => (bool)View.Call(Live.Kind("FileOps"), "SameDrive", f, folder)) ? DragDropEffects.Move : DragDropEffects.Copy;
            return (e.AllowedEffect & want) != 0 ? want : e.AllowedEffect & DragDropEffects.Copy;
        }
        // 파일 일은 칸칸의 '여기에 붙여넣기'에 맡긴다(폴더 확인·뒤에서 복사·되돌리기까지 같음). 끌던 쪽에는 '우리가 다 했다'고 알려 원본을 또 지우지 않게 한다.
        static void Put(DragEventArgs e, DragDropEffects what, string[] files, string to)
        {
            e.Effect = what == DragDropEffects.Copy ? DragDropEffects.Copy : DragDropEffects.None; if (what == DragDropEffects.None) return;
            View.Main.BeginInvoke((Action)(() => View.Try("끌어 놓기", () => View.Call(View.Main, "PasteFilesInto", files, what == DragDropEffects.Move, to, 0L))));
        }
        static bool Busy { get { return (bool)View.Get(View.Main, "treePasteBusy"); } }
        const string Wait = "  앞서 놓은 파일을 아직 옮기거나 복사하고 있어요";
        static void Say(string text) { if (text == null && !said) return; said = text != null; View.Call(View.Main, "ShowStatus", text ?? ""); }
        static string Word(DragDropEffects what, int n, string to) { string name = Path.GetFileName(to.TrimEnd('\\')); return "  " + (what == DragDropEffects.Move ? "📦 옮기기: " : "📄 복사: ") + n + "개 → '" + (name.Length == 0 ? to : name) + "' 폴더에 놓아요  (" + (what == DragDropEffects.Move ? "Ctrl 누르면 복사" : "Shift 누르면 옮기기") + ")"; }

        static string Folder(TreeNode n) { return n == null ? null : n.Tag as string; }
        static void Over(object s, DragEventArgs e)
        {
            try
            {
                var at = tree.PointToClient(new Point(e.X, e.Y)); var node = tree.GetNodeAt(at); string[] files; string to; var what = Plan(e, Folder(node), out files, out to); e.Effect = what; if (Busy) { Aim(null); Say(Wait); return; }
                if (files == null) { Aim(null); return; }
                if (node != aim) { Aim(node); since = DateTime.UtcNow; }
                if (what == DragDropEffects.None) SendMessage(tree.Handle, 0x110B, (IntPtr)8, IntPtr.Zero); else SendMessage(tree.Handle, 0x110B, (IntPtr)8, node.Handle);       // TVGN_DROPHILITE
                Say(what != DragDropEffects.None ? Word(what, files.Length, to) : node == null || (to ?? "::").StartsWith("::") ? "  폴더 위에 놓아 주세요" : "  ⛔ 여기에는 놓을 수 없어요 (같은 곳이거나 자기 안쪽 폴더)");
                double held = (DateTime.UtcNow - since).TotalMilliseconds;
                if (node != null && !node.IsExpanded && node.Nodes.Count > 0 && held > 700) { if (Ready(node)) { since = DateTime.UtcNow; node.Expand(); } }
                int edge = tree.ItemHeight; if ((at.Y < edge || at.Y > tree.ClientSize.Height - edge) && held > 150) { since = DateTime.UtcNow; SendMessage(tree.Handle, 0x115, (IntPtr)(at.Y < edge ? 0 : 1), IntPtr.Zero); }
            }
            catch (Exception ex) { e.Effect = DragDropEffects.None; View.Log("나무에 놓기: " + ex.Message); }
        }
        // 펼치기는 화면 쪽에서 폴더를 읽으므로, 끊긴 공유폴더·USB 에서 멈추지 않게 뒤에서 먼저 읽어 보고 대답이 온 곳만 펼친다
        static string asked; static volatile string answered;
        static bool Ready(TreeNode n)
        {
            if (n.Nodes[0].Tag != null) return true; string path = Folder(n); if (path == null || path.StartsWith("::")) return true;
            if (answered == path) { answered = null; asked = null; return true; } if (asked == path) return false;
            asked = path; new System.Threading.Thread(() => { try { foreach (var d in Directory.GetDirectories(path)) File.GetAttributes(d); answered = path; } catch (Exception) { } }) { IsBackground = true, Name = "KanKanView.tree" }.Start();
            return false;
        }
        static void Aim(TreeNode n) { aim = n; if (n == null && tree.IsHandleCreated) SendMessage(tree.Handle, 0x110B, (IntPtr)8, IntPtr.Zero); }

        static void Tabs(Control pane)
        {
            var tabs = (TabControl)View.Get(pane, "Tabs"); tabs.AllowDrop = true;
            DragEventHandler over = (s, e) =>
            {
                try
                {
                    if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(typeof(TabPage).FullName, false)) return;
                    var page = PageAt(tabs, e); string[] files; string to; e.Effect = Plan(e, Path_(page), out files, out to); if (Busy) { Hover(null, null); Say(Wait); return; }
                    if (page != hoverPage) { Hover(pane, page); }
                    if (page == null) return;
                    Say(e.Effect != DragDropEffects.None ? Word(e.Effect, files.Length, to) : "  잠깐 멈추면 이 탭이 열려요");
                    if (e.Effect == DragDropEffects.None && page != tabs.SelectedTab) e.Effect = e.AllowedEffect & DragDropEffects.Copy;       // 금지 표시 대신 '머물면 열림'
                }
                catch (Exception ex) { View.Log("탭에 놓기: " + ex.Message); }
            };
            tabs.DragEnter += over; tabs.DragOver += over; tabs.DragLeave += (s, e) => { Hover(null, null); Say(null); };
            tabs.DragDrop += (s, e) =>
            {
                if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(typeof(TabPage).FullName, false)) return;
                string[] files; string to; var what = Plan(e, Path_(PageAt(tabs, e)), out files, out to); Hover(null, null); Say(null); Put(e, what, files, to);
            };
        }
        static TabPage PageAt(TabControl tabs, DragEventArgs e) { var at = tabs.PointToClient(new Point(e.X, e.Y)); for (int i = 0; i < tabs.TabCount; i++) if (tabs.GetTabRect(i).Contains(at)) return tabs.TabPages[i]; return null; }
        static string Path_(TabPage page) { var host = Live.HostOf(page); return host == null ? null : View.Get(host, "ParsingName") as string; }
        static void Hover(Control pane, TabPage page)
        {
            hoverPane = pane; hoverPage = page; hoverAt = DateTime.UtcNow; if (hover == null) { hover = new Timer { Interval = 80 }; hover.Tick += (s, e) => View.Try("탭 머물기", Open); }
            if (page != null) hover.Start(); else hover.Stop();
        }
        static void Open()
        {
            if (hoverPage == null || hoverPane.IsDisposed) { hover.Stop(); return; } if ((DateTime.UtcNow - hoverAt).TotalMilliseconds < 600) return;
            hover.Stop(); var tabs = (TabControl)View.Get(hoverPane, "Tabs"); if (tabs.TabPages.Contains(hoverPage) && tabs.SelectedTab != hoverPage) tabs.SelectedTab = hoverPage;
        }

        // 시험: 진짜 마우스 없이 끌기 신호만 보낸다. 자리|파일|키상태|놓기(0/1)  자리 = tree:이름 또는 tab:칸:번째
        public static string Test(string arg)
        {
            var p = arg.Split('|'); var w = p[0].Split(new[] { ':' }, p[0].StartsWith("tree") ? 2 : 3); Control on; Point at;
            if (w[0] == "tree") { var n = All(tree.Nodes).First(x => w[1].Contains("\\") ? string.Equals(Folder(x), w[1], StringComparison.OrdinalIgnoreCase) : x.Text.Contains(w[1])); n.EnsureVisible(); on = tree; at = new Point(n.Bounds.X + 5, n.Bounds.Y + n.Bounds.Height / 2); }
            else { var t = (TabControl)View.Get(Probe.PaneAt(int.Parse(w[1])), "Tabs"); on = t; var r = t.GetTabRect(int.Parse(w[2]) - 1); at = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }
            var s = on.PointToScreen(at); var data = new DataObject(DataFormats.FileDrop, p[1].Split('*')); var e = new DragEventArgs(data, int.Parse(p[2]), s.X, s.Y, DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.None);
            typeof(Control).GetMethod(p[3] == "1" ? "OnDragDrop" : "OnDragOver", View.All).Invoke(on, new object[] { e });
            return "효과=" + e.Effect + " 안내=" + ((ToolStripItem)View.Get(View.Main, "status")).Text;
        }
        static IEnumerable<TreeNode> All(TreeNodeCollection c) { foreach (TreeNode n in c) { yield return n; foreach (var x in All(n.Nodes)) yield return x; } }
        // treex 경로: 그 폴더까지 가는 길에서 한 층만 펼친다
        public static string TestOpen(string path) { var n = All(tree.Nodes).Where(x => Folder(x) != null && Folder(x).Contains(":\\") && (path + "\\").StartsWith(Folder(x).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => Folder(x).Length).First(); n.Expand(); return Folder(n); }
        public static string TestTree(string name) { var n = All(tree.Nodes).First(x => x.Text.Contains(name)); return n.Text + " 펼침=" + n.IsExpanded + " 하위=" + n.Nodes.Count; }
    }

    // v1.26.0 갑자기 꺼져도(정전·강제 종료) 열어 둔 탭을 잃지 않게 30초마다 바뀐 것만 적어 둔다. 끄기: autokeep=0
    static class Keep
    {
        static string last; static bool busy; public static int Saves; public static double Ms;
        static string FileOf { get { return Path.Combine(View.DataDir, "session.txt"); } }
        public static void Install()
        {
            if (!Prefs.On("autokeep")) return; last = Now();
            var t = new Timer { Interval = Environment.GetEnvironmentVariable("KANKAN_VIEW_TEST") == "1" ? 3000 : 30000 };
            t.Tick += (s, e) => { if (View.Main.IsDisposed || View.Main.Disposing) { t.Stop(); return; } View.Try("탭 기록", Save); }; t.Start();
        }
        static string Now() { return string.Join("\n", ((List<string>)View.Call(View.Main, "SessionLines", true)).ToArray()); }
        static void Save()
        {
            if (View.Get(View.Main, "pendingSettings") != null || (bool)View.Get(View.Main, "loadingWorkSet")) return;
            if (busy) return; var w = System.Diagnostics.Stopwatch.StartNew(); string now = Now(); if (now == last) return;
            // 정전 때는 방금 쓴 파일이 통째로 비기도 한다. 먼저 .keep 을 디스크까지 다 내려 적은 다음에 session.txt 를 바꾼다(적는 일은 뒤에서).
            busy = true; double ms = w.Elapsed.TotalMilliseconds;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { var b = new System.Text.UTF8Encoding(false).GetBytes(now.Replace("\n", "\r\n") + "\r\n"); using (var f = new FileStream(FileOf + ".keep", FileMode.Create, FileAccess.Write, FileShare.Read)) { f.Write(b, 0, b.Length); f.Flush(true); } }
                catch (Exception e) { View.Log("탭 기록(.keep): " + e.Message); }
                try { View.Main.BeginInvoke((Action)(() => { busy = false; View.Try("탭 기록", () => Commit(ms)); })); } catch (InvalidOperationException) { }
            });
        }
        static void Commit(double ms)
        {
            if (View.Main.IsDisposed || View.Main.Disposing || View.Get(View.Main, "pendingSettings") != null || (bool)View.Get(View.Main, "loadingWorkSet")) return;
            var w = System.Diagnostics.Stopwatch.StartNew(); string now = Now(); View.Call(View.Main, "SaveSession");
            if (string.Join("\n", SafeFile.Lines(SafeFile.Read(FileOf, 0))) == now) { last = now; Saves++; }      // 못 적었으면(잠김 등) 다음 번에 다시
            Ms = ms + w.Elapsed.TotalMilliseconds;
        }
    }
}
