using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.3 조사에서 나온 작은 불편들. 본체 함수를 바꿔 끼우며, 하나가 안 맞아도 나머지는 그대로 듣는다.
    static class Rest
    {
        static Type ops, lang, pdf, photo, empties;
        public static void Install()
        {
            ops = Live.Kind("FileOps"); lang = Live.Kind("L");
            View.Try("이름 찾기", LooseNames.Install);
            View.Try("정렬", SortFix.Install); View.Try("이름 바꾸기 더", RenameMore.Install);
            View.Try("휴지통 되돌리기", () => SafeSave.Swap(Live.Kind("RecycleBin"), "Restore", typeof(Rest), "Restore"));
            View.Try("복사 실패 알림", () => SafeSave.Swap(Live.Kind("FileRows"), "PutOnClipboard", typeof(Rest), "Clip"));
            View.Try("사진 정리 기록", () => SafeSave.Swap(Live.Kind("PhotoDate"), "Execute", typeof(Rest), "Photos"));
            View.Try("긴 작업", () =>
            {
                pdf = Live.Kind("PdfMerge"); photo = Live.Kind("PhotoDiet"); empties = Live.Kind("EmptyFolders"); var tools = Live.Kind("Bundle864");
                foreach (var t in new[] { pdf, photo, empties, Live.Kind("PickDialog"), Live.Kind("RoundedButton"), Live.Kind("ProtectedFolders"), Live.Kind("NewFile") }) if (t == null) throw new Exception("본체 짜임이 달라요");
                SafeSave.Swap(tools, "CleanEmptyFolders", typeof(Rest), "Empty"); SafeSave.Swap(tools, "MergePdf", typeof(Rest), "Merge"); SafeSave.Swap(tools, "ShrinkPhotos", typeof(Rest), "Shrink");
                SafeSave.Swap(Live.Kind("FolderSync"), "Copy", typeof(Rest), "Sync");
            });
            View.Try("왼쪽 즐겨찾기", Favorites);
            View.Try("도움말 글", Help);
        }
        static string T(string s) { return (string)View.Call(lang, "T", s); }
        static string F(string s, params object[] a) { return string.Format(T(s), a); }
        static void Say(IWin32Window owner, string title, string text) { MessageBox.Show(owner, text, title, MessageBoxButtons.OK, MessageBoxIcon.Information); }

        // ── 복사·잘라내기: 다른 프로그램이 클립보드를 잡고 있어 실패하면 알리고, 흐린 '잘라낸' 표시도 푼다 ──
        public static bool TestClipFail;
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Clip(string[] paths, bool cut)
        {
            if (paths.Length == 0) return; var rows = Live.Kind("FileRows"); View.Call(rows, "SetCut", (object)(cut ? paths : null));
            var files = new System.Collections.Specialized.StringCollection(); files.AddRange(paths); var data = new DataObject(); data.SetFileDropList(files);
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
            try { if (TestClipFail) throw new System.Runtime.InteropServices.ExternalException("시험"); Clipboard.SetDataObject(data, true); }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                View.Call(rows, "SetCut", new object[] { null });
                View.Call(View.Main, "ShowUndoSkipped", (cut ? "잘라내기" : "복사") + "를 못 했어요. 다른 프로그램이 복사 기능을 쓰는 중이에요. 잠시 뒤 다시 눌러 주세요.", false);
            }
        }

        // ── 휴지통에서 되돌리기: 휴지통 전체를 훑지 않고, 확장자가 같은 것을 최근에 지운 것부터 열어 찾는다. 못 찾은 것만 예전처럼 훑는다 ──
        public static int TestRead, TestSlow;
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Restore(List<string> originals)
        {
            var type = Type.GetTypeFromProgID("Shell.Application"); if (type == null) return false;
            var bin = Live.Kind("RecycleBin"); object shell = Activator.CreateInstance(type); TestRead = TestSlow = 0;
            try
            {
                object folder = Com(shell, "NameSpace", 10); var want = new HashSet<string>(originals, StringComparer.OrdinalIgnoreCase); var picks = new List<object>(); var quick = Quick(bin, want);
                View.Try("펼침 효과", () => View.Call(Live.Kind("FxReveal"), "Note", originals));
                if (quick.Count > 0 && Undelete(quick.Values.ToArray())) want.ExceptWith(quick.Keys);
                if (want.Count > 0)
                {
                    object items = Com(folder, "Items"); int count = (int)ComGet(items, "Count"); var newest = new Dictionary<string, KeyValuePair<DateTime, object>>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < count; i++)
                    {
                        object item = Com(items, "Item", i); var a = new object[] { ComGet(item, "Path") as string, null }; TestSlow++;
                        string original = (string)bin.GetMethod("OriginalPath", View.All).Invoke(null, a); if (original == null || !want.Contains(original)) continue;
                        KeyValuePair<DateTime, object> seen; if (!newest.TryGetValue(original, out seen) || seen.Key < (DateTime)a[1]) newest[original] = new KeyValuePair<DateTime, object>((DateTime)a[1], item);
                    }
                    picks.AddRange(newest.Values.Select(v => v.Value));
                }
                foreach (var item in picks) Com(item, "InvokeVerb", "undelete");
                for (int wait = 0; wait < 20; wait++) { if (originals.All(p => File.Exists(p) || Directory.Exists(p))) return true; Thread.Sleep(100); }
                return false;
            }
            finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(shell); }
        }
        static object Com(object o, string name, params object[] a) { return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, a); }
        static object ComGet(object o, string name) { return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null); }
        // 휴지통 폴더의 '복원'을 바로 부른다. Verb 로 부르면 오른쪽 클릭 메뉴 프로그램(압축 등)을 하나마다 모두 불러와 몇 초씩 걸린다
        [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMenu { [PreserveSig] int QueryContextMenu(IntPtr m, uint i, uint a, uint b, uint f); [PreserveSig] int InvokeCommand(ref Command c); }
        [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IItems { [PreserveSig] int BindToHandler(IntPtr b, ref Guid h, ref Guid i, out IntPtr o); }
        [StructLayout(LayoutKind.Sequential)] struct Command { public int Size, Mask; public IntPtr Hwnd, Verb, Par, Dir; public int Show, Hot; public IntPtr Icon; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string n, IntPtr b, out IntPtr id, uint a, out uint o);
        [DllImport("shell32.dll")] static extern int SHCreateShellItemArrayFromIDLists(uint n, IntPtr[] ids, out IItems items);
        static bool Undelete(string[] files)
        {
            var ids = new List<IntPtr>(); IntPtr menu = IntPtr.Zero, verb = IntPtr.Zero; object obj = null; IItems items = null;
            try
            {
                foreach (string f in files) { IntPtr id; uint o; if (SHParseDisplayName(@"::{645FF040-5081-101B-9F08-00AA002F954E}\" + f, IntPtr.Zero, out id, 0, out o) != 0) return false; ids.Add(id); }
                if (SHCreateShellItemArrayFromIDLists((uint)ids.Count, ids.ToArray(), out items) != 0) return false; Guid how = new Guid("3981e225-f559-11d3-8e3a-00c04f6837d5"), kind = typeof(IMenu).GUID;
                if (items.BindToHandler(IntPtr.Zero, ref how, ref kind, out menu) != 0) return false; obj = Marshal.GetObjectForIUnknown(menu); verb = Marshal.StringToHGlobalAnsi("undelete");
                var c = new Command { Size = Marshal.SizeOf(typeof(Command)), Hwnd = View.Main.Handle, Verb = verb, Show = 1 }; return ((IMenu)obj).InvokeCommand(ref c) == 0;
            }
            catch (Exception e) { View.Log("휴지통 되돌리기(예전 방법으로 함): " + e.Message); return false; }
            finally { foreach (var id in ids) Marshal.FreeCoTaskMem(id); if (menu != IntPtr.Zero) Marshal.Release(menu); if (verb != IntPtr.Zero) Marshal.FreeHGlobal(verb); if (obj != null) Marshal.ReleaseComObject(obj); if (items != null) Marshal.ReleaseComObject(items); }
        }
        // 원래 경로 → 휴지통 안의 $R 파일
        static Dictionary<string, string> Quick(Type bin, HashSet<string> want)
        {
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); string me = WindowsIdentity.GetCurrent().User.Value;
            foreach (var drive in want.GroupBy(p => Path.GetPathRoot(p), StringComparer.OrdinalIgnoreCase))
                try
                {
                    string dir = Path.Combine(drive.Key, "$Recycle.Bin", me); if (drive.Key.StartsWith(@"\\") || !Directory.Exists(dir)) continue;
                    foreach (var kind in drive.GroupBy(p => Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
                    {
                        int left = kind.Count();
                        foreach (var f in new DirectoryInfo(dir).EnumerateFiles("$I*").Where(f => string.Equals(f.Extension, kind.Key, StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.LastWriteTimeUtc))
                        {
                            string there = Path.Combine(dir, "$R" + f.Name.Substring(2)); TestRead++; string original = (string)bin.GetMethod("OriginalPath", View.All).Invoke(null, new object[] { there, null });
                            if (original == null || found.ContainsKey(original) || !kind.Contains(original, StringComparer.OrdinalIgnoreCase) || !File.Exists(there) && !Directory.Exists(there)) continue;
                            found[original] = there; if (--left == 0) break;
                        }
                    }
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            return found;
        }

        // ── 사진 날짜 정리: 한 장 옮길 때마다 되돌리기 기록을 바로 적는다(전에는 20장마다) ──
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string Photos(object plans, string root, out int moved, out int failed)
        {
            moved = 0; failed = 0; var kind = Live.Kind("PhotoDate"); string log = Path.Combine((string)View.Get(kind, "LogDir"), DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".tsv");
            using (var file = new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough))
            {
                Action<string> add = line => { var b = Encoding.UTF8.GetBytes(line + "\r\n"); file.Write(b, 0, b.Length); file.Flush(true); };
                file.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3); add("ROOT\t" + root);
                foreach (object p in (IEnumerable)plans)
                {
                    if ((bool)View.Get(p, "Skip")) continue; string old = (string)View.Get(p, "Old"), to = (string)View.Get(p, "NewPath");
                    try
                    {
                        string dir = Path.GetDirectoryName(to); if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); add("MKDIR\t" + dir); }
                        if (File.Exists(to)) { failed++; continue; }
                        long mark = file.Position; add("MOVE\t" + old + "\t" + to);                                     // 옮기기 바로 앞에 적어 두면 언제 꺼져도 되돌릴 수 있다
                        try { File.Move(old, to); } catch (Exception) { file.SetLength(mark); file.Position = mark; throw; }
                        moved++;
                    }
                    catch (Exception ex) { failed++; View.Log("사진 날짜 정리: " + ex.Message); }
                }
            }
            return log;
        }

        // ── 긴 작업: 뒤에서 하고, 오래 걸리면 진행 창과 [취소]를 보여 준다 ──
        sealed class Stop : Exception { }
        sealed class Job
        {
            public volatile bool Cancel; public volatile string Text = ""; public volatile int Done, All;
            public void Step(int done, int all, string text) { Done = done; All = all; Text = text; if (Cancel) throw new Stop(); }
        }
        public static int TestSlowStep;      // 시험: 하나마다 이만큼 쉼
        // 끝나면 true, 취소하면 false. 하다가 난 오류는 그대로 던진다
        static bool Work(IWin32Window owner, string title, string text, Action<Job> work)
        {
            var job = new Job { Text = text }; Exception bad = null; var end = new ManualResetEvent(false);
            var t = new Thread(() => { try { work(job); } catch (Exception e) { bad = e; } finally { end.Set(); } }) { IsBackground = true, Name = "KanKanView.work" }; t.SetApartmentState(ApartmentState.STA); t.Start();
            if (!end.WaitOne(400))
                using (var f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ShowIcon = false, StartPosition = FormStartPosition.CenterParent, Font = Theme.Ui(9.5f, FontStyle.Regular) })
                using (var tick = new System.Windows.Forms.Timer { Interval = 100 })
                {
                    float z = Theme.Dpi; f.ClientSize = new Size((int)(420 * z), (int)(126 * z));
                    var label = new Label { Text = text, AutoEllipsis = true, UseMnemonic = false, Location = new Point((int)(16 * z), (int)(14 * z)), Size = new Size((int)(388 * z), (int)(24 * z)) };
                    var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Location = new Point((int)(16 * z), (int)(44 * z)), Size = new Size((int)(388 * z), (int)(14 * z)) };
                    var no = (Button)Activator.CreateInstance(Live.Kind("RoundedButton"), true); no.Text = T("취소"); no.Size = new Size((int)(96 * z), (int)(34 * z)); no.Location = new Point((int)(308 * z), (int)(76 * z));
                    f.Controls.AddRange(new Control[] { label, bar, no }); View.Call(Live.Kind("MainForm"), "ApplySkinTo", f);
                    no.Click += (s, e) => { job.Cancel = true; no.Enabled = false; label.Text = "멈추는 중… 하던 것 하나만 끝낼게요."; };
                    f.FormClosing += (s, e) => { if (!end.WaitOne(0)) { e.Cancel = true; if (!job.Cancel) no.PerformClick(); } };
                    tick.Tick += (s, e) =>
                    {
                        if (end.WaitOne(0)) { tick.Stop(); f.Close(); return; } if (job.Cancel) return;
                        label.Text = job.Text; int all = job.All; if (all > 0) { bar.Style = ProgressBarStyle.Continuous; bar.Maximum = all; bar.Value = Math.Max(0, Math.Min(all, job.Done)); }
                    };
                    tick.Start(); f.ShowDialog(owner);
                }
            end.WaitOne(); if (bad is Stop) return false; if (bad != null) throw bad is TargetInvocationException && bad.InnerException != null ? bad.InnerException : bad; return true;
        }
        static Form Pick(string title, string explain, string ok, params string[] columns) { return (Form)Activator.CreateInstance(Live.Kind("PickDialog"), View.All, null, new object[] { title, explain, ok, columns }, null); }
        static void Row(Form dlg, object tag, params string[] cells) { ((ListView)View.Get(dlg, "List")).Items.Add(new ListViewItem(cells) { Tag = tag, Checked = true, ToolTipText = cells[0] }); }
        static List<string> Picked(Form dlg) { return ((ListView)View.Get(dlg, "List")).Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (string)i.Tag).ToList(); }
        static bool Ask(Form dlg, IWin32Window owner) { return dlg.ShowDialog(owner) == DialogResult.OK; }
        static void Colors(Control c) { c.BackColor = Theme.Field; c.ForeColor = Theme.Text; }
        static string Size_(long bytes) { return bytes >= 1024 * 1024 ? (bytes / 1048576.0).ToString("0.0") + "MB" : Math.Max(1, bytes / 1024).ToString("N0") + "KB"; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Empty(IWin32Window owner, string folder)
        {
            string title = T("빈 폴더 청소"); if (!(bool)View.Call(Live.Kind("Bundle864"), "Usable", owner, folder, title)) return;
            if ((bool)View.Call(ops, "NoRecycleBin", folder)) { Say(owner, title, T("USB·네트워크처럼 휴지통이 없는 곳에서는 지우지 않아요.")); return; }
            var until = DateTime.UtcNow.AddSeconds(20); var empty = new List<string>(); bool partial = false;
            if (!Work(owner, title, "빈 폴더를 찾는 중…", job =>
            {
                Func<bool> stop = () => { if (TestSlowStep > 0) Thread.Sleep(TestSlowStep); return job.Cancel || DateTime.UtcNow > until; };
                empty = (List<string>)View.Call(empties, "Find", folder, stop); partial = DateTime.UtcNow > until; if (job.Cancel) throw new Stop();
            })) return;
            if (empty.Count == 0) { Say(owner, title, partial ? T("20초 안에 빈 폴더를 찾지 못했어요. 더 작은 폴더에서 눌러 주세요.") : T("이 폴더 아래에 빈 폴더가 없어요.")); return; }
            using (var dlg = Pick(title, T("안에 파일이 하나도 없는 폴더예요. 체크한 것을 휴지통으로 보내요(휴지통에서 되살릴 수 있고, Ctrl+Z 도 돼요).") + (partial ? T("\n폴더가 많아 20초까지만 찾았어요.") : ""), T("휴지통으로 보내기"), T("빈 폴더")))
            {
                string root = folder.TrimEnd('\\') + "\\"; foreach (string p in empty) Row(dlg, p, p.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? p.Substring(root.Length) : p);
                if (!Ask(dlg, owner)) return; string[] go = Picked(dlg).Where(p => (bool)View.Call(empties, "StillEmpty", p)).ToArray();
                if (go.Length > 0) View.Call(ops, "Run", owner, 3u, go, null, false, true);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Merge(IWin32Window owner, string[] paths, string folder)
        {
            string title = T("PDF 합치기 · 쪽 빼기"); var doc = pdf.GetNestedType("Document", View.All); var docs = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!Work(owner, title, "PDF를 읽는 중…", job => { for (int i = 0; i < paths.Length; i++) { job.Step(i, paths.Length, "PDF를 읽는 중… " + Path.GetFileName(paths[i])); if (TestSlowStep > 0) Thread.Sleep(TestSlowStep); docs[paths[i]] = View.Call(doc, "Open", paths[i]); } })) return;
            }
            catch (Exception ex) { Say(owner, title, Why(ex)); return; }
            using (var dlg = Pick(title, T("위에서부터 순서대로 하나로 합쳐 새 PDF를 만들어요. 원본은 그대로예요.\n파일을 고르고 [▲ 위로]·[▼ 아래로]로 순서를 바꾸고, 뺄 쪽은 아래 칸에 2,4-6 처럼 적어요. 책갈피·입력 칸 기능은 빠질 수 있어요."), T("새 PDF 만들기"), T("파일"), T("쪽 수"), T("뺄 쪽")))
            {
                var list = (ListView)View.Get(dlg, "List"); foreach (string p in paths.OrderBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase)) Row(dlg, p, Path.GetFileName(p), View.Get(docs[p], "PageCount").ToString(), "");
                Button up = Small(T("▲ 위로")), down = Small(T("▼ 아래로")); var label = new Label { Text = T("고른 파일에서 뺄 쪽:"), AutoSize = true, Margin = new Padding(12, 9, 4, 0) };
                var box = new TextBox { Width = 160, Margin = new Padding(0, 6, 0, 0) }; Colors(box); ((ToolTip)View.Get(dlg, "Tips")).SetToolTip(box, T("예: 1 → 첫 쪽 빼기 · 2,4-6 → 2쪽과 4~6쪽 빼기"));
                Func<ListViewItem> now = () => list.SelectedItems.Count == 1 ? list.SelectedItems[0] : null;
                Action<int> shift = by => { var i = now(); if (i == null) return; int to = i.Index + by; if (to < 0 || to >= list.Items.Count) return; list.Items.Remove(i); list.Items.Insert(to, i); i.Selected = true; };
                up.Click += (s, e) => shift(-1); down.Click += (s, e) => shift(1); list.MultiSelect = false;
                list.SelectedIndexChanged += (s, e) => { var i = now(); box.Text = i == null ? "" : i.SubItems[2].Text; }; box.TextChanged += (s, e) => { var i = now(); if (i != null) i.SubItems[2].Text = box.Text; };
                ((Control)View.Get(dlg, "Extra")).Controls.AddRange(new Control[] { up, down, label, box }); list.Items[0].Selected = true;
                var pair = typeof(KeyValuePair<,>).MakeGenericType(doc, typeof(int[]));
                while (Ask(dlg, owner))
                {
                    var picks = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(pair)); string wrong = null, first = null; int count = 0;
                    foreach (ListViewItem i in list.Items)
                    {
                        if (!i.Checked) continue; object d = docs[(string)i.Tag]; int pages = (int)View.Get(d, "PageCount"); var drop = (HashSet<int>)View.Call(pdf, "ParsePages", i.SubItems[2].Text, pages); if (drop == null) { wrong = i.Text; break; }
                        var keep = Enumerable.Range(0, pages).Where(n => !drop.Contains(n + 1)).ToArray(); count += keep.Length; first = first ?? (string)i.Tag; picks.Add(Activator.CreateInstance(pair, d, keep));
                    }
                    if (wrong != null) { Say(owner, title, F("「{0}」의 뺄 쪽을 다시 적어 주세요. 예: 2,4-6 (있는 쪽 번호만)", wrong)); continue; }
                    try
                    {
                        string path = null;
                        bool done = Work(owner, title, "PDF " + count + "쪽을 만드는 중…", job =>
                        {
                            if (TestSlowStep > 0) Thread.Sleep(TestSlowStep); var made = (byte[])View.Call(pdf, "Build", picks); if (job.Cancel) throw new Stop();
                            if ((int)View.Get(View.Call(doc, "Parse", made, "merged"), "PageCount") != count) throw new InvalidDataException(T("만든 PDF를 다시 읽어 보니 쪽 수가 달라 저장하지 않았어요."));
                            if (job.Cancel) throw new Stop(); path = (string)View.Call(Live.Kind("NewFile"), "Write", folder, Path.GetFileNameWithoutExtension(first) + (picks.Count > 1 ? "_합침" : "_쪽뺌"), ".pdf", made);      // 이름은 체크한 것 가운데 맨 위 파일에서
                        });
                        if (!done) continue; View.Call(Live.Kind("Fx"), "Notify", F("✓ PDF {0}쪽 만듦: {1}", count, Path.GetFileName(path))); return;
                    }
                    catch (Exception ex) { Say(owner, title, Why(ex)); }      // 창을 닫지 않아 정해 둔 순서와 뺄 쪽이 남는다
                }
            }
        }
        static string Why(Exception e) { while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException; return e.Message; }
        static Button Small(string text) { var b = (Button)Activator.CreateInstance(Live.Kind("RoundedButton"), true); b.Text = text; b.AutoSize = true; b.MinimumSize = new Size(80, 32); b.GetType().GetProperty("Kind", View.All).SetValue(b, Enum.Parse(Live.Kind("Kind"), "Normal"), null); return b; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Shrink(IWin32Window owner, string[] paths)
        {
            string title = T("사진 용량 줄이기");
            using (var dlg = Pick(title, T("메일·메신저에 붙이기 좋게 '이름_작게.jpg'를 새로 만들어요. 원본은 그대로예요.\n줄여도 안 작아지는 사진은 만들지 않아요. 투명한 부분은 흰색이 돼요."), T("작은 사본 만들기"), T("사진"), T("지금 크기")))
            {
                foreach (string p in paths) Row(dlg, p, Path.GetFileName(p), Size_(new FileInfo(p).Length));
                var label = new Label { Text = T("크기:"), AutoSize = true, Margin = new Padding(0, 9, 4, 0) }; var size = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Margin = new Padding(0, 5, 0, 0) };
                size.Items.AddRange(new object[] { T("보통 (긴 쪽 1920 · 메일·메신저)"), T("크게 (긴 쪽 2560 · 확대해서 볼 때)"), T("아주 작게 (긴 쪽 1280)") }); size.SelectedIndex = 0; Colors(size);
                ((Control)View.Get(dlg, "Extra")).Controls.AddRange(new Control[] { label, size }); if (!Ask(dlg, owner)) return;
                int side = size.SelectedIndex == 1 ? 2560 : size.SelectedIndex == 2 ? 1280 : 1920; long quality = size.SelectedIndex == 2 ? 75 : 82; int made = 0, same = 0, failed = 0; long before = 0, after = 0; var go = Picked(dlg);
                bool all = Work(owner, title, "사진을 줄이는 중…", job =>
                {
                    for (int i = 0; i < go.Count; i++)
                    {
                        job.Step(i, go.Count, "사진을 줄이는 중… " + (i + 1) + " / " + go.Count + " · " + Path.GetFileName(go[i])); Thread.Sleep(Math.Max(60, TestSlowStep)); // GDI+ 는 한 번에 한 스레드만 그린다: 사진 사이에 화면이 그릴 틈을 준다
                        try { var to = (string)View.Call(photo, "Shrink", go[i], side, quality); if (to == null) { same++; continue; } made++; before += new FileInfo(go[i]).Length; after += new FileInfo(to).Length; }
                        catch (Exception ex) { failed++; View.Log("사진 줄이기: " + Why(ex)); }
                    }
                });
                string text = made > 0 ? F("작은 사본 {0}개를 만들었어요: {1} → {2}", made, Size_(before), Size_(after)) : T("만든 사본이 없어요.");
                if (same > 0) text += "\n" + F("{0}개는 이미 작아서 건너뛰었어요.", same); if (failed > 0) text += "\n" + F("{0}개는 읽거나 저장하지 못했어요.", failed); if (!all) text += "\n취소해서 나머지 " + (go.Count - made - same - failed) + "개는 하지 않았어요.";
                Say(owner, title, text);
            }
        }

        // FolderSync.Copy 자리: 덮어쓰기 전 파일을 '_이전버전'에 남기는 것까지 그대로. 취소하면 남은 것은 '못 한 것'에 들어간다
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Sync(string from, string to, IEnumerable<string> names, List<string> failed)
        {
            if ((bool)View.Call(Live.Kind("ProtectedFolders"), "IsBlocked", to)) throw new IOException(T("받는 폴더가 보호 폴더라 복사하지 않았어요."));
            int done = 0, at = 0; var all = names.ToList(); string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), keep = Path.Combine(to, (string)View.Get(Live.Kind("OldVersions"), "Folder"));
            if (!Work(Form.ActiveForm ?? View.Main, T("바뀐 파일만 복사"), "복사하는 중…", job =>
            {
                for (; at < all.Count; at++)
                {
                    string name = all[at], source = Path.Combine(from, name), target = Path.Combine(to, name), temp = target + ".kankan-copy"; job.Step(at, all.Count, "복사하는 중… " + (at + 1) + " / " + all.Count + " · " + name); if (TestSlowStep > 0) Thread.Sleep(TestSlowStep);
                    try
                    {
                        File.Copy(source, temp, false);
                        try { if (File.Exists(target)) { Directory.CreateDirectory(keep); File.Replace(temp, target, Path.Combine(keep, Path.GetFileNameWithoutExtension(name) + "_" + stamp + Path.GetExtension(name))); } else File.Move(temp, target); }
                        finally { if (File.Exists(temp)) File.Delete(temp); }      // 방금 만든 임시 복사본만
                        done++;
                    }
                    catch (IOException ex) { View.Log("바뀐 파일 복사: " + ex.Message); failed.Add(name); }
                    catch (UnauthorizedAccessException ex) { View.Log("바뀐 파일 복사: " + ex.Message); failed.Add(name); }
                }
            })) failed.AddRange(all.Skip(at));
            return done;
        }

        // ── 이름 바꾸기 창: 불러오지 않은 프리셋이 고른 것처럼 보이지 않게 비워 둔다 ──
        static readonly ConditionalWeakTable<Form, object> seen = new ConditionalWeakTable<Form, object>();
        internal static void Presets(Form f)
        {
            object was; if (seen.TryGetValue(f, out was)) return; seen.Add(f, f); Blank(f); var del = (Button)View.Get(f, "btnPresetDel"); var box = (ComboBox)View.Get(f, "cbPreset"); int count = box.Items.Count;
            del.MouseDown += (s, e) => count = box.Items.Count; del.Enter += (s, e) => count = box.Items.Count; del.Click += (s, e) => { if (box.Items.Count < count || !(bool)View.Call(f, "HasPresets")) Blank(f); count = box.Items.Count; };
        }
        static void Blank(Form f)
        {
            if (!(bool)View.Call(f, "HasPresets")) return; var box = (ComboBox)View.Get(f, "cbPreset"); bool was = (bool)View.Get(f, "updatingPresets"); View.Set(f, "updatingPresets", true);
            try { box.SelectedIndex = -1; } finally { View.Set(f, "updatingPresets", was); }
        }

        // ── 왼쪽 즐겨찾기: 묶음에도 든 폴더가 두 번 보이지 않게(목록에서만 하나로. 저장된 즐겨찾기는 그대로) ──
        static void Favorites()
        {
            Action<Control> hook = null; int tries = 0; var wait = new System.Windows.Forms.Timer { Interval = 500 };
            hook = nav => nav.Invalidated += (s, e) => View.Try("즐겨찾기 두 번", () =>
            {
                object snap = View.Get(nav, "fillSnap"); var rows = (IList)View.Get(nav, "rows");
                if (!(bool)View.Call(snap, "Update", View.Main, View.Get(nav, "Here"), View.Get(nav, "drives")) && rows.Count > 0) return; View.Call(nav, "Fill"); Once(rows);
            });
            wait.Tick += (s, e) => { var nav = Dress.All(View.Main).FirstOrDefault(c => c.GetType().Name == "DashNav"); if (nav == null && ++tries < 40) return; wait.Stop(); wait.Dispose(); if (nav != null) { hook(nav); View.Set(View.Get(nav, "fillSnap"), "Taken", false); nav.Invalidate(); } }; wait.Start();
        }
        public static void Once(IList rows)
        {
            var had = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool fav = false;
            for (int i = 0; i < rows.Count; i++)
            {
                if ((bool)View.Get(rows[i], "Header")) { if (fav) return; fav = (string)View.Get(rows[i], "Text") == T("즐겨찾기"); continue; } if (!fav) continue;
                string p = View.Get(rows[i], "Path") as string; if (p != null && !had.Add(p.TrimEnd('\\'))) rows.RemoveAt(i--);
            }
        }

        // ── F1 도움말: Ctrl+Z 설명을 지금 동작대로 ──
        static void Help()
        {
            if ((bool)View.Get(lang, "English")) return;
            foreach (var e in (IEnumerable)View.Get(Live.Kind("HelpTable"), "All"))
                foreach (var f in e.GetType().GetFields(View.All).Where(f => f.FieldType == typeof(string) && !f.IsStatic))
                {
                    string s = f.GetValue(e) as string; if (s == null || !s.Contains("Ctrl+Z")) continue;
                    f.SetValue(e, s.Replace("Ctrl+Z는 도착 칸에 그 작업의 되돌리기 안내가 보일 때 쓸 수 있어요.", "안내가 사라진 뒤에도 파일 목록에서 Ctrl+Z를 누르면 돼요. 1분이 넘은 일은 무엇을 되돌릴지 먼저 물어요.").Replace("도착 칸에 Ctrl+Z 안내가 보일 때는 그 칸에서 단축키를 쓸 수 있어요.", "알림이 사라진 뒤에도 파일 목록에서 Ctrl+Z를 누르면 돼요."));
                }
        }
    }

    // 맥·아이폰에서 온 이름(ㅎㅗㅣ처럼 자소가 풀린 한글)도 찾는다
    static class LooseNames
    {
        interface IFind { int Find(object items, string term, object pass, int limit, Func<bool> cancelled, object matches); }
        sealed class Finder<T> : IFind
        {
            readonly Func<T, string> name;
            public Finder() { var p = Expression.Parameter(typeof(T), "x"); name = Expression.Lambda<Func<T, string>>(Expression.Field(p, "Name"), p).Compile(); }
            public int Find(object list, string term, object filter, int limit, Func<bool> cancelled, object found)
            {
                var items = (T[])list; var pass = (Func<T, bool>)filter; var matches = (List<T>)found; int len = items.Length; if (len == 0) return 0; term = Whole(term);
                int chunks = len < 4096 ? 1 : Math.Min(Math.Max(2, Environment.ProcessorCount * 2), (len + 4095) / 4096), size = (len + chunks - 1) / chunks; var hits = new List<T>[chunks]; var counts = new int[chunks]; var order = limit < 5000 ? null : SortFix.SearchOrder<T>();
                Action<int> part = c =>
                {
                    var best = order == null ? null : new SortFix.Best<T>(order, limit); var mine = hits[c] = best == null ? new List<T>() : best.Items; int n = 0;
                    for (int i = c * size, end = Math.Min(len, i + size); i < end; i++)
                    {
                        if ((i & 511) == 0 && cancelled()) break; T item = items[i]; if (term.Length > 0 && !Has(name(item), term)) continue; if (pass != null && !pass(item)) continue; n++; if (best != null) best.Add(item); else if (mine.Count < limit) mine.Add(item);
                    }
                    counts[c] = n;
                };
                if (chunks == 1) part(0); else Parallel.For(0, chunks, part);
                if (order != null && counts.Sum() > limit) { var top = new SortFix.Best<T>(order, limit); foreach (var h in hits) if (h != null) foreach (var m in h) top.Add(m); top.Trim(); matches.AddRange(top.Items.Take(limit)); return counts.Sum(); }
                foreach (var h in hits) if (h != null) foreach (var m in h) { if (matches.Count >= limit) break; matches.Add(m); }
                return counts.Sum();
            }
        }
        static IFind finder; static FieldInfo raw; static readonly Dictionary<Control, KeyValuePair<object, int>> fixedLists = new Dictionary<Control, KeyValuePair<object, int>>();

        public static void Install()
        {
            finder = (IFind)Activator.CreateInstance(typeof(Finder<>).MakeGenericType(Live.Kind("SearchEntry")), true); SafeSave.Swap(Live.Kind("NameSearch"), "Find", typeof(LooseNames), "Find");
            raw = typeof(FileInfo).GetField("_name", BindingFlags.NonPublic | BindingFlags.Instance); if (raw == null) throw new Exception("목록 이름 자리를 못 찾음");
            Live.RowsCame += r => { r.Filter.TextChanged += (s, e) => View.Try("목록 이름 찾기", () => Fix(r)); r.Box.Disposed += (s, e) => fixedLists.Remove(r.Box); };
            var t = new System.Windows.Forms.Timer { Interval = 300 }; t.Tick += (s, e) => { foreach (var r in Live.All.ToList()) if (r.Filter.TextLength > 0) View.Try("목록 이름 찾기", () => Fix(r)); }; t.Start();
        }
        static bool Loose(string s) { for (int i = 0; i < s.Length; i++) { char c = s[i]; if (c >= 0x300 && (c <= 0x36F || c >= 0x1100 && c <= 0x11FF)) return true; } return false; }
        static string Whole(string s) { try { return s.Normalize(); } catch (ArgumentException) { return s; } }
        static bool Has(string name, string term) { return name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 || Loose(name) && Whole(name).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Find(object items, string term, object pass, int limit, Func<bool> cancelled, object matches) { return finder.Find(items, term, pass, limit, cancelled, matches); }

        // 목록 거르기: 거르는 동안 화면에 쓰는 이름만 모아 쓴 글자로 바꾼다(경로와 실제 파일 이름은 그대로)
        static void Fix(Live.Rows r)
        {
            if (r.Filter.Text.Trim().Length == 0 || r.Box.IsDisposed) return; var list = (IList)View.Get(r.Box, "entries"); KeyValuePair<object, int> was;
            if (fixedLists.TryGetValue(r.Box, out was) && ReferenceEquals(was.Key, list) && was.Value == list.Count) return; fixedLists[r.Box] = new KeyValuePair<object, int>(list, list.Count); bool any = false;
            foreach (var e in list) { var f = e as FileInfo; if (f == null || !Loose(f.Name)) continue; raw.SetValue(f, Whole(f.Name)); any = true; }
            if (any) View.Call(r.Box, "RenderRows");
        }
    }
}
