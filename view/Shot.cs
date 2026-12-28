// 시험 훅(환경변수 KANKAN_VIEW_TEST=1 일 때만 동작). 화면 클릭 없이 칸칸 창만 찍는다.
// KANKAN_VIEW_OUT=저장 폴더, KANKAN_VIEW_STEPS="offscreen;go C:\폴더;wait 2;shot a;clickrow 시험;wait 1.5;shot b;quit"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KanKanView
{
    static class Storm
    {
        static System.Threading.Thread th; static volatile bool on; static int did, bad; static readonly Dictionary<string, int> errs = new Dictionary<string, int>();
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        static IEnumerable<Control> All(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (var x in All(k)) yield return x; } }
        public static void Begin(string arg)
        {
            var pr = arg.Split('|'); var rnd = new Random(int.Parse(pr[0])); var end = DateTime.Now.AddSeconds(int.Parse(pr[1])); var dirs = pr[2].Split('*'); did = bad = 0; errs.Clear(); on = true;
            th = new System.Threading.Thread(() =>
            {
                while (on && DateTime.Now < end)
                {
                    int k = rnd.Next(16), a = rnd.Next(1, 5), b = rnd.Next(0, 6); string d = dirs[rnd.Next(dirs.Length)]; int sz = rnd.Next(4);
                    try { View.Main.BeginInvoke((Action)(() => { did++; try { One(k, a, b, d, sz); } catch (Exception ex) { bad++; ex = ex.InnerException ?? ex; var t = k + ":" + ex.GetType().Name + " " + ex.Message; lock (errs) { int n; errs.TryGetValue(t, out n); errs[t] = n + 1; } } })); } catch { }
                    System.Threading.Thread.Sleep(rnd.Next(3) == 0 ? 0 : rnd.Next(150));
                }
                on = false;
            }) { IsBackground = true }; th.Start();
        }
        static void One(int k, int a, int b, string d, int sz)
        {
            switch (k)
            {
                case 0: case 1: case 2: Probe.Go(a, d); break;
                case 3: case 4: { var tc = (TabControl)View.Get(Probe.PaneAt(a), "Tabs"); if (b >= 1 && b <= tc.TabCount) Probe.Sel(a, b); } break;
                case 5: View.Call(View.Main, "ApplyLayout", new[] { 1, 2, 4, 4 }[sz]); break;
                case 6: Probe.Active(a); break;
                case 7: View.Main.Size = new Size(1100 + sz * 180, 760 + sz * 70); break;
                case 8: { var st = (Control)View.Get(View.Main, "preview"); PostMessage(View.Main.Handle, 0x100, (IntPtr)0x74, IntPtr.Zero); } break;
                case 9: Probe.Press(a, sz < 2 ? "뒤로" : "앞으로"); break;
                default: { var lv = All((Control)View.Get(View.Main, "Active")).OfType<ListView>().FirstOrDefault(x => x.Visible && x.Items.Count > 0); if (lv != null) { lv.Focus(); int key = sz == 0 ? 0x24 : sz == 1 ? 0x22 : 0x28; PostMessage(lv.Handle, 0x100, (IntPtr)key, (IntPtr)1); PostMessage(lv.Handle, 0x101, (IntPtr)key, (IntPtr)1); } } break;
            }
        }
        public static string End() { on = false; lock (errs) return "겹쳐 누르기 " + did + "번, 오류 " + bad + " " + string.Join(" / ", errs.Select(x => x.Value + "x " + x.Key).Take(12).ToArray()); }
    }
    static class Jank
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int f, int ms, out IntPtr r);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr h, out long c, out long e, out long k, out long u);
        static long Cpu() { long c, e, k, u; GetThreadTimes(GetCurrentThread(), out c, out e, out k, out u); return (k + u) / 10000; }
        static long cpu0;
        static volatile bool on; static string name; static double max, sum, first, all; static int over; static System.Threading.Thread th; static readonly List<int> big = new List<int>();
        public static void Begin(string n)
        {
            name = n; cpu0 = Cpu(); max = sum = all = 0; over = 0; big.Clear(); on = true; var h = View.Main.Handle; var sw = System.Diagnostics.Stopwatch.StartNew();
            th = new System.Threading.Thread(() => { while (on) { double a = sw.Elapsed.TotalMilliseconds; IntPtr r; SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0, 30000, out r); double d = sw.Elapsed.TotalMilliseconds - a; if (d > max) max = d; if (d > 1) all += d; if (d > 50) { over++; sum += d; lock (big) big.Add((int)d); } System.Threading.Thread.Sleep(5); } }) { IsBackground = true };
            th.Start();
        }
        public static string End() { on = false; lock (big) return "멈춤 [" + name + "] 최대 " + (int)max + "ms, 50ms 넘은 것 " + over + "번 합 " + (int)sum + "ms 일한시간 " + (Cpu() - cpu0) + "ms 바쁨 " + (int)all + "ms (" + string.Join(",", big.OrderByDescending(x => x).Take(6).ToArray()) + ")"; }
    }
    static class Shot
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] k);
        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] k);
        // 이 쓰레드의 키 상태에만 Ctrl·Shift 를 눌림으로(진짜 키보드는 그대로) 두고 메시지를 보낸다
        static void Hold(int vk, bool on) { var k = new byte[256]; GetKeyboardState(k); k[vk] = (byte)(on ? 0x80 : 0); SetKeyboardState(k); }
        static Strip Side(bool big) { return big ? BigWin.CurrentStrip : Strips.Of((Control)View.Get(View.Main, "preview")); }
        static string Out { get { return Environment.GetEnvironmentVariable("KANKAN_VIEW_OUT") ?? Path.Combine(View.DataDir, "viewtest"); } }

        // 폼이 아닌 창(알림 창 #32770, 펼친 목록 ComboLBox) 찍기
        delegate bool Each(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumThreadWindows(int t, Each e, IntPtr l); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rc r); [DllImport("kernel32.dll")] static extern int GetCurrentThreadId(); struct Rc { public int L, T, R, B; }
        static string Raw(string cls, string name)
        {
            string got = "없음"; EnumThreadWindows(GetCurrentThreadId(), (h, l) => { var b = new StringBuilder(64); GetClassName(h, b, 64); if (b.ToString() != cls || !IsWindowVisible(h)) return true; Rc r; GetWindowRect(h, out r); using (var bmp = new Bitmap(r.R - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(bmp)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } bmp.Save(Path.Combine(Out, name + ".png"), ImageFormat.Png); } got = (r.R - r.L) + "x" + (r.B - r.T); return true; }, IntPtr.Zero); return got;
        }
        static List<ComboBox> Combos() { return Dress.All(Application.OpenForms.Cast<Form>().Last(f => f.Visible)).OfType<ComboBox>().Where(x => x.Visible).ToList(); }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        static FileStream held;
        static Live.Rows Rows_(int pane) { var p = Probe.PaneAt(pane); var h = View.Get(p, "Current"); return Live.All.First(r => r.Host == h); }
        static void Stall(double sec)
        {
            new System.Threading.Thread(() =>
            {
                var end = DateTime.UtcNow.AddSeconds(sec); double worst = 0, sum = 0; int n = 0;
                while (DateTime.UtcNow < end) { var w = System.Diagnostics.Stopwatch.StartNew(); var e = new System.Threading.ManualResetEvent(false); View.Main.BeginInvoke((Action)(() => e.Set())); e.WaitOne(60000); double ms = w.Elapsed.TotalMilliseconds; worst = Math.Max(worst, ms); if (ms > 300) { sum += ms; n++; } System.Threading.Thread.Sleep(30); }
                Note("STALL 가장 길게 " + (int)worst + "ms · 0.3초 넘게 멈춘 것 " + n + "번 합 " + (int)sum + "ms");
            }) { IsBackground = true }.Start();
        }
        static void Prof(double sec)
        {
            var ui = System.Threading.Thread.CurrentThread; var hits = new Dictionary<string, int>(); int all = 0;
            new System.Threading.Thread(() =>
            {
                var end = DateTime.UtcNow.AddSeconds(sec);
                while (DateTime.UtcNow < end)
                {
                    System.Threading.Thread.Sleep(25); System.Diagnostics.StackTrace t = null;
#pragma warning disable 618
                    ui.Suspend(); try { t = new System.Diagnostics.StackTrace(ui, false); } catch { } finally { ui.Resume(); }
#pragma warning restore 618
                    if (t == null) continue; all++; var once = new HashSet<string>(); foreach (var f in t.GetFrames() ?? new System.Diagnostics.StackFrame[0]) { var m = f.GetMethod(); if (m != null) once.Add((m.DeclaringType == null ? "" : m.DeclaringType.FullName) + "." + m.Name); } foreach (var k in once) { int n; hits.TryGetValue(k, out n); hits[k] = n + 1; }
                }
                Note("PROF 표본 " + all + "\n   " + string.Join("\n   ", hits.OrderByDescending(h => h.Value).Take(140).Select(h => h.Value + " " + h.Key)));
            }) { IsBackground = true }.Start();
        }
        static ListView Lv(int pane) { return Rows_(pane).List; }
        public static void Run()
        {
            if (Environment.GetEnvironmentVariable("KANKAN_VIEW_TEST") != "1") return;
            Directory.CreateDirectory(Out);
            var queue = new Queue<string>((Environment.GetEnvironmentVariable("KANKAN_VIEW_STEPS") ?? "wait 3;shot main;quit").Split(';').Select(s => s.Trim()).Where(s => s.Length > 0));
            var timer = new Timer { Interval = 100 };
            DateTime until = DateTime.MinValue;
            timer.Tick += (s, e) =>
            {
                if (DateTime.Now < until) return;
                if (queue.Count == 0 && listening) { string f = Path.Combine(Out, "cmd.txt"); if (File.Exists(f)) try { var got = File.ReadAllLines(f, Encoding.UTF8); File.Delete(f); foreach (var l in got) queue.Enqueue(l); } catch (IOException) { } if (queue.Count == 0) return; }
                if (queue.Count == 0) { timer.Stop(); return; }
                string step = queue.Dequeue();
                string cmd = step.Split(' ')[0], arg = step.Length > cmd.Length ? step.Substring(cmd.Length + 1) : "";
                try
                {
                    switch (cmd)
                    {
                        case "wait": until = DateTime.Now.AddSeconds(double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture)); break;
                        case "offscreen": View.Main.WindowState = FormWindowState.Normal; View.Main.Bounds = new Rectangle(-20000, -20000, 1500, 860); break;
                        case "go": { var tab = View.Get(View.Get(View.Main, "Active"), "Current"); Note("go " + arg + " " + View.Call(tab, "Go", arg)); } break;       // GoActive 는 실패하면 알림 창이 떠서 시험을 막음
                        case "shot": Take(arg); break;
                        case "clickrow": ClickRow(arg); break;
                        // ── v1.26.0 ──
                        case "myes": foreach (var h in Shot.Boxes()) PostMessage(h, 0x111, (IntPtr)6, IntPtr.Zero); Note(step); break;      // 알림 창의 [예]
                        case "ukey": { var lv = Lv(int.Parse(arg)); lv.Focus(); Hold(0x11, true); PostMessage(lv.Handle, 0x100, (IntPtr)0x5A, (IntPtr)1); Note(step); } break;       // Ctrl+Z (다음에 release)
                        case "lsel": { var pr = arg.Split('|'); var lv = Lv(int.Parse(pr[0])); lv.SelectedIndices.Clear(); foreach (ListViewItem i in lv.Items) if (pr[1].Split('*').Contains(i.Text)) { i.Selected = true; i.Focused = true; } lv.Focus(); Note(step + " → " + lv.SelectedIndices.Count + "개"); } break;
                        case "dkey": { var lv = Lv(int.Parse(arg)); lv.Focus(); PostMessage(lv.Handle, 0x100, (IntPtr)0x2E, (IntPtr)1); Note(step); } break;
                        case "ltop": { var pr = arg.Split(' '); var lv = Lv(int.Parse(pr[0])); lv.TopItem = lv.Items[int.Parse(pr[1])]; Note(step); } break;
                        case "lfil": { var pr = arg.Split('|'); ((TextBox)View.Get(Rows_(int.Parse(pr[0])).Box, "filter")).Text = pr[1]; Note(step); } break;
                        case "hgo": { var pr = arg.Split(' '); View.Call(View.Get(Probe.PaneAt(int.Parse(pr[0])), "Current"), pr[1]); Note(step); } break;      // hgo 1 Back|Forward|Up
                        case "at": { var h = View.Get(Probe.PaneAt(int.Parse(arg)), "Current"); var lv = Lv(int.Parse(arg)); var box = View.Get(h, "fileRows"); Note("AT" + arg + " " + View.Get(box, "currentFolder") + " 맨 위=" + (lv.Items.Count == 0 || lv.TopItem == null ? "-" : lv.TopItem.Text) + " 고름=" + string.Join(",", lv.SelectedItems.Cast<ListViewItem>().Select(i => i.Text).ToArray()) + " 거르기='" + ((TextBox)View.Get(box, "filter")).Text + "' 줄=" + lv.Items.Count + " 안내=" + ((Control)View.Get(box, "hint")).Text + " 아래=" + ((ToolStripItem)View.Get(View.Main, "status")).Text + " 탭=" + ((TabControl)View.Get(Probe.PaneAt(int.Parse(arg)), "Tabs")).TabCount + " 포커스=" + lv.Focused); } break;
                        case "addr": { var pr = arg.Split('|'); var pane = Probe.PaneAt(int.Parse(pr[0])); View.Call(pane, "FocusAddress"); var a = (TextBox)View.Get(pane, "addr"); a.Focus(); a.Text = pr[1]; PostMessage(a.Handle, 0x100, (IntPtr)13, (IntPtr)1); Note(step); } break;
                        case "oldlist": Dress.TestOldList = true; Note(step); break;
                        case "stall": Stall(double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture)); break;      // 앞으로 몇 초 동안 화면이 가장 오래 멈춘 시간
                        case "prof": Prof(double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture)); break;      // 앞으로 몇 초 동안 화면 쪽이 무엇을 하느라 오래 걸리는지 표본을 뜸
                        case "pv": View.Call(View.Main, "TogglePreview"); Note(step); break;
                        case "form": Note("FORM " + FormCopy.Test(arg)); break;
                        case "deep": Note("DEEP " + Deep.Test(arg)); break;
                        case "table": Note("TABLE " + DocTable.Test(arg)); break;
                        case "tools": PaneTools.Build(Probe.PaneAt(int.Parse(arg))); { var pn = Probe.PaneAt(int.Parse(arg)); Menus.Last.Show(pn, new Point(20, 40)); } Note("TOOLS " + string.Join(" | ", Menus.Last.Items.Cast<ToolStripItem>().Select(i => (i.Enabled ? "" : "(끔)") + (((ToolStripMenuItem)i).Checked ? "✓" : "") + i.Text).ToArray())); break;
                    case "hidclick": { var q = arg.Split('|'); TabAlert.NavAt(int.Parse(q[0])).TestClick(q[1], Convert.ToInt32(q[2], 16)); } break;
                    case "last": Note("LAST " + Menus.Last.Visible + " " + string.Join(" | ", Menus.Last.Items.Cast<ToolStripItem>().Select(i => i.Text).ToArray())); break;
                    case "opwin":      // 파일 작업 창: 주인·자리·앞뒤 순서를 적고 찍는다
                    {
                        int z = 0; EnumAll((h, p) =>
                        {
                            int id; PidOf(h, out id); if (id != System.Diagnostics.Process.GetCurrentProcess().Id || !IsWindowVisible(h)) return true; z++; var k = new StringBuilder(80); GetClassName(h, k, 80); RECTX r; OpRect(h, out r);
                            Note("OPWIN 앞에서 " + z + "번째 " + k + " 주인=" + OpOwner(h, 4) + " 칸칸=" + View.Main.Handle + " 자리=" + r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T) + " 칸칸 누를 수 있음=" + View.Main.Enabled);
                            if (k.ToString() == "OperationStatusWindow" && r.R > r.L) using (var bmp = new Bitmap(r.R - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(bmp)) { var dc = g.GetHdc(); OpPrint(h, dc, 2); g.ReleaseHdc(dc); } bmp.Save(Path.Combine(Out, arg + ".png"), ImageFormat.Png); }
                            return true;
                        }, IntPtr.Zero); break;
                    }
                    case "bury": Note("BURY " + OpTop.TestBury()); break;
                    case "buried": Note("BURIED " + OpTop.TestBehind()); break;
                    case "took": Note("그림 건넴 " + Pics.Used + " TOOK " + string.Join(" · ", View.Took.ToArray())); break;
                    case "jit":
                    {
                        int me = System.Diagnostics.Process.GetCurrentProcess().Id; var cat = new System.Diagnostics.PerformanceCounterCategory(".NET CLR Jit"); string found = cat.GetInstanceNames().FirstOrDefault(n => { try { return (int)new System.Diagnostics.PerformanceCounter(".NET CLR Memory", "Process ID", n, true).RawValue == me; } catch { return false; } });
                        Note("JIT " + found + " " + string.Join(" · ", cat.GetCounters(found).Select(c => c.CounterName + "=" + c.RawValue).ToArray())); break;
                    }
                    case "coltime": Note("COLTIME " + Names.TestTime(int.Parse(arg))); break;
                    case "coldrag": { var q = arg.Split(' ').Select(int.Parse).ToArray(); Names.TestDrag(q[0], q[1], q[2]); } break;
                    case "mean": Note("MEAN " + TabAlert.TestMeaning(int.Parse(arg))); break;
                    case "tabm": PickClose.TestMouse(arg); Note("TABM " + arg + " → " + PickClose.TestTabs(arg.Split('|')[0])); break;
                    case "tabsel": { var q = arg.Split('|'); var tt = (TabControl)View.Get(Probe.PaneAt(int.Parse(q[0])), "Tabs"); tt.SelectedTab = tt.TabPages.Cast<TabPage>().First(x => x.Text.Contains(q[1])); } break;
                    case "rowbtn": Note(step + " " + Deep.TestPress(arg)); break;
                    case "tabmove": { var q = arg.Split('|'); var from = (TabControl)View.Get(Probe.PaneAt(int.Parse(q[0])), "Tabs"); View.Call(Probe.PaneAt(int.Parse(q[2])), "MoveTabHere", from.TabPages.Cast<TabPage>().First(x => x.Text.Contains(q[1])), 0); Note(step + " → " + PickClose.TestTabs(q[2])); } break;
                    case "same": Note("same " + SameName.Test(arg)); break;
                    case "pdfwin": if (arg.StartsWith("until ")) { if (BatchPdf.TestPhase() == arg.Substring(6) || BatchPdf.TestPhase() == "") { Note("pdfwin " + arg); break; } var later = queue.ToArray(); queue.Clear(); queue.Enqueue(step); foreach (var x in later) queue.Enqueue(x); until = DateTime.Now.AddMilliseconds(150); break; } Note("pdfwin " + BatchPdf.Test(arg)); break;
                    case "twins": Note("twins " + Twins.Test(arg)); break;
                    case "cover": PickClose.TestCover(int.Parse(arg)); Note(step); break;
                    case "head": Note("HEAD " + Deep.TestRow(int.Parse(arg))); break;
                    case "tabpin": PickClose.TestPin(arg); Note("TABPIN " + PickClose.TestTabs(arg.Split('|')[0])); break;
                    case "reopen": View.Call(Probe.PaneAt(int.Parse(arg)), "ReopenClosed"); Note("REOPEN " + PickClose.TestTabs(arg)); break;
                    case "tabs": Note("TABS " + PickClose.TestTabs(arg)); break;
                    case "ctrlw": Note("CTRLW " + PickClose.TestKey(int.Parse(arg)) + " → " + PickClose.TestTabs(arg)); break;
                    case "rowtip": Note("ROWTIP " + Names.TestTip(int.Parse(arg))); break;
                    case "bare": Note("BARE\r\n" + PaneTools.Bare()); break;
                    case "hidtab": Note("HIDTAB " + TabAlert.NavAt(int.Parse(arg.Split('|')[0])).TestMenu(arg.Split('|')[1])); break;
                    case "cols": Note("COLS\r\n" + Names.TestState()); break;
                    case "hub": Note("HUB " + Neighbor.Test(arg)); break;
                        case "undo": Note("UNDO " + UndoMore.TestState()); break;
                        case "unzip": { var bx = Rows_(int.Parse(arg)).Box; View.Main.BeginInvoke((Action)(() => View.Call(bx, "ExtractSelectedZips"))); Note(step + " 안전=" + SafeUnzip.Ready); } break;      // 고른 zip 을 오른쪽 클릭 '압축 풀기'와 같은 길로
                        case "unzipway": View.KK.GetType("KanKan.ZipWork").GetField("Remembered", View.All).SetValue(null, int.Parse(arg)); Note(step); break;      // 3 = 항상 덮어쓰기
                        case "unzipnote": Note("UNZIPNOTE " + View.Get(Rows_(int.Parse(arg)).Box, "notice")); break;
                        case "peekx": { var pr = arg.Split('|'); var zb = (Form)Activator.CreateInstance(View.KK.GetType("KanKan.ZipBrowser"), View.All, null, new object[] { pr[0], pr[1] }, null); zb.Show(View.Main); View.Main.BeginInvoke((Action)(() => View.Call(zb, "StartExtract", pr[2].Split('*').ToList(), pr[1], true))); Note("peekx"); } break;
                        case "peeknote": Note("PEEKNOTE " + ((Control)View.Get(Application.OpenForms.Cast<Form>().Last(x => x.GetType().Name == "ZipBrowser"), "hint")).Text); break;
                        case "undoage": UndoMore.TestAge(int.Parse(arg)); Note(step); break;
                        case "nobin": UndoMore.TestNoBin = arg == "1"; Note(step); break;
                        case "partly": UndoMore.TestPartly(arg.Split('*')); Note(step); break;
                        case "names": Note("NAMES\r\n" + Names.TestState()); break;
                        case "tip": Note("TIP " + Names.TestTip(int.Parse(arg))); break;
                        case "dock": Note("DOCK " + DockFit.TestState()); break;
                        case "dropon": Note("DROPON " + arg + " → " + DropIn.Test(arg)); break;
                        case "tree": Note("TREE " + DropIn.TestTree(arg)); break;
                        case "treex": Note("TREEX " + DropIn.TestOpen(arg)); break;
                        case "keep": Note("KEEP 저장 " + Keep.Saves + "번 " + Keep.Ms.ToString("0.0") + "ms"); break;
                        case "photo": Note("PHOTO " + Photo.Last); break;
                        case "help": View.Main.BeginInvoke((Action)(() => View.Call(View.Main, "ShowHelp"))); Note(step + " " + Notes.TestHelp()); break;
                        case "chgbtn": { var b2 = AllIn(Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "HelpDialog")).OfType<Button>().First(x => x.Text.StartsWith("바뀐 내용")); Note("단추=" + b2.Text); View.Main.BeginInvoke((Action)b2.PerformClick); } break;
                        case "chg": Note("CHG " + Notes.TestBody()); break;
                        case "kill": System.Diagnostics.Process.GetCurrentProcess().Kill(); break;
                        case "exists": Note("EXISTS " + string.Join(" ", arg.Split('*').Select(x => Path.GetFileName(x) + "=" + (File.Exists(x) || Directory.Exists(x))).ToArray())); break;
                        case "state": Note("NaturalSort=" + View.KK.GetType("KanKan.Merge10").GetField("NaturalSort", View.All).GetValue(null)); break;
                        case "unnatural": View.KK.GetType("KanKan.Merge10").GetField("NaturalSort", View.All).SetValue(null, false); try { View.Call(View.Main, "ResortForNaturalSort"); } catch { } Note("NaturalSort=false 로 바꿈"); break;
                        case "busy": { var pv = (Control)View.Get(View.Main, "preview"); var card = pv.Controls.Find("kkviewHwpLoading", false).FirstOrDefault(); Note("hwpBusyKey=" + (View.Get(pv, "hwpBusyKey") ?? "없음") + " 카드=" + (card != null && card.Visible)); } break;
                        case "pdfjam": View.KK.GetType("KanKan.PreviewPanel").GetField("pdfAbandoned", View.All).SetValue(null, int.Parse(arg)); Note("pdfAbandoned=" + arg + " (멈춘 그리기가 쌓인 상태 흉내)"); break;
                        case "pdfhold": View.KK.GetType("KanKan.PreviewPanel").GetField("pdfRendering", View.All).SetValue(null, 1); Note("pdfRendering=1 (앞 PDF가 자리를 잡은 상태 흉내)"); break;
                        case "pdfstate": { var pv = (Control)View.Get(View.Main, "preview"); var d = View.Get(pv, "direct"); Note("PDF pdfRendering=" + View.KK.GetType("KanKan.PreviewPanel").GetField("pdfRendering", View.All).GetValue(null) + " pdfAbandoned=" + View.KK.GetType("KanKan.PreviewPanel").GetField("pdfAbandoned", View.All).GetValue(null) + " pages=" + (d == null ? "-" : View.Get(d, "PdfPages")) + " busy=" + View.Get(pv, "pdfBusy") + " details=" + ((Control)View.Get(pv, "details")).Text.Replace("\n", " / ")); try { Note("auto " + PdfAuto.State()); } catch { } } break;
                        case "xstate": { var pv = (Control)View.Get(View.Main, "preview"); var d = View.Get(pv, "direct"); var im = d == null ? null : View.Get(d, "Thumb") as Image; Note("XLSX sheet=" + (d == null ? "-" : View.Get(d, "Sheet")) + " thumb=" + (im == null ? "-" : im.Width + "x" + im.Height) + " details=" + ((Control)View.Get(pv, "details")).Text.Replace("\n", " / ")); try { Note("xlsx " + XlsxStyle.LastNote); } catch { } } break;
                        case "pdfgiveup": PdfAuto.TestGiveUp(); Note("자동 다시 그리기 다 씀(시험)"); break;
                        case "cards": { var pv = (Control)View.Get(View.Main, "preview"); Control ov = null; try { ov = View.Get(pv, "loadingOverlay") as Control; } catch { } var hc = pv.Controls.Find("kkviewHwpLoading", false).FirstOrDefault(); Note("CARDS 칸칸카드=" + (ov != null && ov.Visible) + " 한글카드=" + (hc != null && hc.Visible) + " key=" + Path.GetFileName(View.Get(pv, "key") as string ?? "")); } break;
                        case "clickbig": { var pv = (Control)View.Get(View.Main, "preview"); var b = pv.Controls.Find("kkviewPdfRetry", false).FirstOrDefault(); if (b == null || !b.Visible) { Note("clickbig: 단추 안 보임"); break; } PostMessage(b.Handle, 0x201, (IntPtr)1, (IntPtr)((20 << 16) | 20)); PostMessage(b.Handle, 0x202, IntPtr.Zero, (IntPtr)((20 << 16) | 20)); Note("clickbig: 큰 [다시 시도] 누름"); } break;
                        case "sheet": case "bsheet": Note(step + " " + Side(cmd == "bsheet").Tabs.TestClick(arg)); break;      // 시트 이름 누르기(목록 = 펼치기)
                        case "nodoc": ((HashSet<string>)View.Get(View.KK.GetType("KanKan.PreviewPanel"), "WindowsDocumentTypes")).Remove(arg); Note(step); break;      // 엑셀이 없는 PC 흉내
                        case "spot": View.Call(View.Main, "PlacePreview", arg); Note(step); break;      // left right bottom sidebar
                        case "sheetwheel": Side(false).Tabs.TestWheel(int.Parse(arg)); Note(step); break;
                        case "strip": Note("STRIP " + Strips.Of((Control)View.Get(View.Main, "preview")).State()); break;
                        case "bstrip": Note("BIG " + (BigWin.Current == null ? "없음" : BigWin.TestList() + "\r\n      " + BigWin.Current.State() + "\r\n      " + BigWin.CurrentStrip.State())); break;
                        case "press": Note("press " + arg + " " + Strips.Of((Control)View.Get(View.Main, "preview")).TestPress(arg)); break;
                        case "bpress": Note("bpress " + arg + " " + BigWin.CurrentStrip.TestPress(arg)); break;
                        case "hot": Strips.Of((Control)View.Get(View.Main, "preview")).TestHot(arg); break;
                        case "edit": case "bedit": { var st = cmd == "edit" ? Strips.Of((Control)View.Get(View.Main, "preview")) : BigWin.CurrentStrip; st.BeginEdit(); var pr = arg.Split(' '); if (pr[0] != "") st.TestType(pr[0]); if (pr.Length > 1) st.TestEnd(pr[1] == "enter"); Note(cmd + " " + arg); } break;
                        case "find": case "bfind": { var st = cmd == "find" ? Strips.Of((Control)View.Get(View.Main, "preview")) : BigWin.CurrentStrip; st.Find.OpenFind(); st.Query.Text = arg; Note(cmd + " " + arg); } break;
                        case "zoom": View.Call(View.Get(View.Main, "preview"), "ZoomStep", int.Parse(arg)); break;
                        case "size": { var wh = arg.Split('x'); View.Main.Size = new Size(int.Parse(wh[0]), int.Parse(wh[1])); } break;
                        case "bsize": { var wh = arg.Split('x'); BigWin.Current.Size = new Size(int.Parse(wh[0]), int.Parse(wh[1])); } break;
                        case "key": case "bkey": { var pr = arg.Split(' '); (cmd == "key" ? Strips.Of((Control)View.Get(View.Main, "preview")) : BigWin.CurrentStrip).TestKey(pr[0], int.Parse(pr[1])); Note(step); } break;
                        case "click": case "bclick": Note(step + " " + (cmd == "click" ? Strips.Of((Control)View.Get(View.Main, "preview")) : BigWin.CurrentStrip).TestClick(arg)); break;
                        case "contrast": File.WriteAllText(Path.Combine(Out, "contrast.csv"), Strips.Of((Control)View.Get(View.Main, "preview")).TestContrast(), Encoding.UTF8); Note("contrast"); break;
                        case "filters": { var tc = typeof(Application).GetNestedType("ThreadContext", View.All); object cur = tc.GetMethod("FromCurrent", View.All).Invoke(null, null); foreach (var f in tc.GetFields(View.All)) { if (f.IsStatic) continue; object v = f.GetValue(cur); var list = v as System.Collections.IEnumerable; Note("  " + f.Name + "=" + (v == null ? "null" : list != null && !(v is string) ? string.Join(",", list.Cast<object>().Select(o => o.GetType().Name).ToArray()) : v.ToString())); } Note(new System.Diagnostics.StackTrace().ToString()); } break;
                        case "order": { var r = Rows_(int.Parse(arg)); Note("ORDER " + arg + " 단추=" + ((Control)View.Get(r.Pane, "SortButton")).Text + " 기준=" + View.Get(r.Box, "sortColumn") + ((bool)View.Get(r.Box, "descending") ? "d" : "a") + " 제목=" + string.Join("", r.List.Columns.Cast<ColumnHeader>().Select(c => c.Text).Where(x => x.IndexOf('▼') >= 0 || x.IndexOf('▲') >= 0).ToArray()) + " " + r.List.View + " | " + string.Join(" ", r.List.Items.Cast<ListViewItem>().Select(i => i.Text).ToArray())); } break;
                        case "sorthead": { var pr = arg.Split('|'); typeof(ListView).GetMethod("OnColumnClick", View.All).Invoke(Lv(int.Parse(pr[0])), new object[] { new ColumnClickEventArgs(int.Parse(pr[1])) }); Note(step); } break;
                        case "sortmenu": { var pr = arg.Split('|'); using (var menu = (ContextMenuStrip)View.Call(Rows_(int.Parse(pr[0])).Pane, "BuildSortMenu")) menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith(pr[1])).PerformClick(); Note(step); } break;
                        case "sortlook": { var pr = arg.Split('|'); View.Call(Rows_(int.Parse(pr[0])).Pane, "ChangeLook", Enum.Parse(View.KK.GetType("KanKan.FolderLook"), pr[1])); Note(step); } break;
                        case "sortfresh": View.Call(Rows_(int.Parse(arg)).Host, "RefreshView"); Note(step); break;
                        case "sortname": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().First(v => v.Visible && v.Items.Count > 0); typeof(ListView).GetMethod("OnColumnClick", View.All).Invoke(lv, new object[] { new ColumnClickEventArgs(0) }); Note("sortname"); } break;
                        case "rows": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().First(v => v.Visible && v.Items.Count > 0); Note("ROWS " + string.Join(", ", lv.Items.Cast<ListViewItem>().Select(i => i.Text).ToArray())); } break;
                        case "oldbig": { var b = (Button)View.Get(View.Get(View.Main, "preview"), "large"); View.Main.BeginInvoke((Action)(() => b.PerformClick())); Note("oldbig"); } break;
                        case "shotlast": { var f = Application.OpenForms.Cast<Form>().Last(v => v.Visible); TakeForm(f, arg); if (f != View.Main) f.Close(); } break;
                        case "bcompare": BigWin.Current.Compare(arg); Note(step); break;
                        case "bfull": BigWin.Current.TestFull(); Note(step); break;
                        case "breveal": BigWin.Current.TestReveal(arg == "1"); break;
                        case "rwheel": { var pic = (Control)View.Get(BigWin.Current.TestRight.Panel, "picture"); var at = pic.PointToScreen(new Point(pic.Width / 2, pic.Height / 2)); var pr = arg.Split(' '); PostMessage(pic.Handle, 0x20A, (IntPtr)(long)((int.Parse(pr[0]) * 120 << 16) | (pr.Length > 1 ? 8 : 0)), (IntPtr)(((at.Y & 0xFFFF) << 16) | (at.X & 0xFFFF))); Note(step); } break;
                        case "rpress": Note(step + " " + BigWin.Current.TestRight.TestPress(arg)); break;
                        case "bigclose": BigWin.Current.Close(); break;
                        case "bshot": TakeForm(BigWin.Current, arg); break;
                        case "wheel": case "bwheel":      // wheel <눈금(+위 -아래)> [ctrl]
                            {
                                var pr = arg.Split(' '); var pic = (Control)View.Get(Side(cmd == "bwheel").Panel, "picture"); var at = pic.PointToScreen(new Point(pic.Width / 2, pic.Height / 2)); int n = int.Parse(pr[0]);
                                for (int i = 0; i < Math.Abs(n); i++) PostMessage(pic.Handle, 0x20A, (IntPtr)(long)((Math.Sign(n) * 120 << 16) | (pr.Length > 1 ? 8 : 0)), (IntPtr)(((at.Y & 0xFFFF) << 16) | (at.X & 0xFFFF)));
                                Note(step);
                            } break;
                        case "ctrlf": case "bctrlf": { var p = Side(cmd == "bctrlf").Panel; p.Focus(); Hold(0x11, true); PostMessage(p.Handle, 0x100, (IntPtr)0x46, (IntPtr)1); Note(step + " 포커스=" + p.ContainsFocus); } break;
                        case "shiftenter": case "bshiftenter": Hold(0x10, true); Side(cmd[0] == 'b').TestKey("query", 13); Note(step); break;
                        case "release": Hold(0x10, false); Hold(0x11, false); break;
                        case "pick": case "bpick": { var st = Side(cmd == "bpick"); var pic = (Control)View.Get(st.Panel, "picture"); var pr = arg.Split(new[] { (char)32 }); var at = st.Freeze.TestRow(int.Parse(pr[0])); IntPtr l = (IntPtr)((at.Y << 16) | at.X); PostMessage(pic.Handle, 0x200, IntPtr.Zero, l); if (pr.Length > 1) { PostMessage(pic.Handle, 0x201, (IntPtr)1, l); PostMessage(pic.Handle, 0x202, IntPtr.Zero, l); } Note(step); } break;
                        case "freeze": case "bfreeze": Side(cmd == "bfreeze").Freeze.TestChoose(int.Parse(arg)); Note(step); break;
                        case "pan": case "bpan": { var pic = View.Get(Side(cmd == "bpan").Panel, "picture"); var pr = arg.Split(new[] { (char)32 }); View.Call(pic, "PositionImage", float.Parse(pr[0]), float.Parse(pr[1])); Note(step); } break;
                        case "bzoom": case "zoomby": { var pn = Side(cmd == "bzoom").Panel; var pc = (Control)View.Get(pn, "picture"); View.Call(pn, "ZoomBy", int.Parse(arg), pc.PointToScreen(Point.Empty)); } break;
                        case "paintms": case "bpaintms": { var pic = (Control)View.Get(Side(cmd == "bpaintms").Panel, "picture"); var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 10; i++) { pic.Invalidate(); pic.Update(); } Note("그리기 " + sw.ElapsedMilliseconds / 10.0 + "ms, 마지막 " + Freeze.Cost); } break;
                        case "memo": case "bmemo": Side(cmd == "bmemo").Marks.TestMemo(arg); Note(step); break;
                        case "savepage": case "bsavepage": { var st = Side(cmd == "bsavepage"); st.Out.SaveTo(st.Find.Page, arg); Note(step); } break;
                        case "printpdf": { var st = Side(false); var ps = new System.Drawing.Printing.PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = arg }; if (!ps.IsValid) { Note("printpdf: 프린터 없음"); break; } st.Out.PrintTo(st.Find.Page, ps); Note(step); } break;
                        case "menu": Note("MENU " + (Menus.Last == null || Menus.Last.IsDisposed ? "없음" : string.Join(" | ", Menus.Last.Items.Cast<ToolStripItem>().Select(i => (i is ToolStripMenuItem && ((ToolStripMenuItem)i).Checked ? "✓" : "") + (i.Enabled ? "" : "(끔)") + i.Text).ToArray()))); break;
                        case "menushot": using (var bmp = new Bitmap(Menus.Last.Width, Menus.Last.Height)) { Menus.Last.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size)); bmp.Save(Path.Combine(Out, arg + ".png"), ImageFormat.Png); } break;
                        case "menuclick": { var i = Menus.Last.Items.Cast<ToolStripItem>().First(x => x.Text.Contains(arg)); Note("menuclick " + i.Text); Menus.Last.Close(); View.Main.BeginInvoke((Action)i.PerformClick); } break;
                        case "settings": View.Main.BeginInvoke((Action)(() => View.Call(View.Main, "ShowSettings", Enum.Parse(View.KK.GetType("KanKan.SettingsGroup"), "Preview")))); Note(step); break;
                        case "setgroup": View.Call(Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SettingsDialog"), "SelectGroup", Enum.Parse(View.KK.GetType("KanKan.SettingsGroup"), arg)); Note(step); break;
                        case "setshow": Note("설정: " + Settings.TestShow()); break;
                        case "settoggle": Note("설정: " + Settings.TestToggle(arg)); break;
                        case "setfont": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SettingsDialog"); var q = new Queue<Control>(new[] { f }); while (q.Count > 0) { var k = q.Dequeue(); foreach (Control x in k.Controls) q.Enqueue(x); var cb = k as ComboBox; if (cb == null || cb.Items.Count < 60) continue; string was = cb.SelectedIndex + ":" + cb.Text; if (arg == "last") cb.SelectedIndex = cb.Items.Count - 1; if (arg == "drop") cb.DroppedDown = true; Note("글꼴 목록 " + cb.Items.Count + "개 · 고른 것 " + was + " → " + cb.SelectedIndex + ":" + cb.Text + " · 창 안 " + Dress.NativeCount(cb) + "개 · 끝 글자 같음=" + Dress.NativeSame(cb)); } break; }
                        case "setend": Settings.TestEnd(arg == "save"); Note(step); break;
                        case "setshot": TakeForm(Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SettingsDialog"), arg); break;
                        case "skin": View.Call(View.Main, "DashUseSkin", int.Parse(arg)); Note(step); break;
                        case "skins": File.WriteAllText(Path.Combine(Out, "skins.csv"), Skins.TestTable(), Encoding.UTF8); Note("skins"); break;
                        case "skindlg": View.Main.BeginInvoke((Action)(() => View.Call(View.Main, "ShowSkinSettings", View.Main))); Note(step); break;
                        case "skinpick": Skins.TestPick(int.Parse(arg)); Note(step); break;
                        case "dlgshot": { var pr = arg.Split(new[] { (char)32 }); TakeForm(Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == pr[0]), pr[1]); } break;
                        case "dlgclose": Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == arg).Close(); break;
                        case "undoimport": Application.OpenForms.OfType<NoteBar>().First().TestUndo(); Note(step); break;
                        case "link": Note("LINK " + FolderLink.TestState()); break;
                        case "look": Note("LOOK 스킨=" + View.Get(View.Get(View.Main, "skin"), "Preset") + " 알림=" + string.Join(" / ", Application.OpenForms.OfType<NoteBar>().Select(n => n.Controls[0].Text.Replace("\n", " + ")).ToArray())); break;
                        case "dump": Probe.Dump(arg); Note(step); break;
                        case "nav": Note("NAV " + arg + " :: " + Probe.Nav()); break;
                        case "btns": Note("단추\r\n" + Probe.Buttons()); break;
                        case "pp": Probe.Press(int.Parse(arg.Split(' ')[0]), arg.Substring(2)); Note(step); break;
                        case "px": Probe.X(int.Parse(arg.Split(' ')[0]), int.Parse(arg.Split(' ')[1])); Note(step); break;
                        case "pk": { var pr = arg.Split(' '); Probe.Key(int.Parse(pr[0]), int.Parse(pr[1]), pr.Length > 2); Note(step); } break;
                        case "pgo": Note(step + " → " + Probe.Go(int.Parse(arg.Substring(0, 1)), arg.Substring(2))); break;
                        case "pact": Probe.Active(int.Parse(arg)); Note(step); break;
                        case "ptab": Probe.Tab(int.Parse(arg.Substring(0, 1)), arg.Substring(2)); Note(step); break;
                        case "psel": Probe.Sel(int.Parse(arg.Split(' ')[0]), int.Parse(arg.Split(' ')[1])); Note(step); break;
                        case "ppin": View.Call(Probe.PaneAt(int.Parse(arg)), "SetTabPinned", 0, true); Note(step); break;
                        case "mk": System.IO.File.WriteAllText(arg, "a"); Note(step); break;
                        case "app": System.IO.File.AppendAllText(arg, "bbb"); Note(step); break;
                        case "pcmd": Note(step + " → " + Probe.Cmd(int.Parse(arg.Split((char)32)[0]), int.Parse(arg.Split((char)32)[1]))); break;
                        case "pflash": Note(step + " → " + Probe.Flash(int.Parse(arg))); break;
                        case "ptabs": Note(step + " → " + Probe.Tabs(int.Parse(arg))); break;
                        case "nf": Note("NF " + arg + "\r\n" + NewFiles.TestState()); break;
                        case "ta": Note("TA " + arg + " " + TabAlert.TestState() + "\r\n   " + RowMarks.TestState()); break;
                        case "nb": Note("NB\r\n" + NavBtns.TestState()); break;
                        case "tn": Note("TN " + arg + " → " + TabAlert.NavAt(int.Parse(arg.Split((char)32)[0])).TestPress(int.Parse(arg.Split((char)32)[1]))); break;
                        case "scr": { var q = arg.Split((char)32); string c = q[0]; if (c == "open") ScreenMenu.TestOpen(); else if (c == "close") ScreenMenu.TestClose(); else if (c == "settree") Note("SCR 설정 아래\r\n" + ScreenMenu.TestSettings()); else if (c == "bar") Note("SCR bar " + ScreenMenu.TestBar()); else if (c == "esc") Note("SCR esc → 닫힘=" + ScreenMenu.TestEsc()); else if (c == "pick") Note("SCR pick " + q[1] + " " + string.Join(" ", q.Skip(2).ToArray()) + " → " + ScreenMenu.TestPick(q[1], string.Join(" ", q.Skip(2).ToArray()))); else if (c == "shot") ScreenMenu.TestShot(Path.Combine(Out, q[1] + ".png")); else if (c == "moretree") { var mb2 = (ToolStripDropDownItem)View.Get(View.Main, "moreButton"); mb2.ShowDropDown(); Note("SCR 더보기\r\n" + ScreenMenu.TestTree(mb2.DropDownItems, "  ")); } Note("SCR " + c + " 열림=" + ScreenMenu.TestOpened + " 자동닫힘=" + ScreenMenu.TestAutoClose + " " + ScreenMenu.TestState()); } break;
                        case "more": { var mb = (ToolStripDropDownItem)View.Get(View.Main, "moreButton"); if (arg == "open") mb.ShowDropDown(); else if (arg == "close") mb.DropDown.Close(); else if (arg.StartsWith("bar ")) { var it = (ToolStripDropDownItem)mb.Owner.Items.Cast<ToolStripItem>().First(x => x.Text == arg.Substring(4)); it.ShowDropDown(); foreach (var y in it.DropDownItems.OfType<ToolStripDropDownItem>().ToList()) y.ShowDropDown(); Note("MORE " + arg + "\r\n" + MoreTree(it, "  ")); it.DropDown.Close(); } else Note("MORE\r\n" + MoreTree(mb, "  ")); } break;
                    case "mshot": { var dd = ((ToolStripDropDownItem)View.Get(View.Main, "moreButton")).DropDown; using (var bmp = new Bitmap(dd.Width, dd.Height)) { dd.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size)); bmp.Save(Path.Combine(Out, arg + ".png")); } } break;
                    case "bar": { var ts = ((ToolStripItem)View.Get(View.Main, "moreButton")).Owner; Note("BAR " + arg + " 폭" + ts.Width + " " + string.Join(" | ", ts.Items.Cast<ToolStripItem>().Where(x => x.Available).Select(x => x.Text + "@" + x.Bounds.X + "/" + x.Placement + "/" + x.Overflow + (x.Alignment == ToolStripItemAlignment.Right ? "/R" : "")).ToArray())); } break;
                    case "copyto": { var q = arg.Split((char)124); var fo = View.KK.GetType("KanKan.FileOps"); Note(step + " → " + View.Call(fo, "Run", View.Main, View.Get(fo, "Copy"), new[] { q[0] }, q[1], false, false)); } break;
                    case "freq": if (arg == "") Note("FREQ " + MoreTop.TestState()); else MoreTop.TestCount(arg.Split((char)124)[0], int.Parse(arg.Split((char)124)[1])); break;
                    case "freqclick": MoreTop.TestClick(arg); Note(step); break;
                    case "barclick": ((ToolStripItem)View.Get(View.Main, "moreButton")).Owner.Items.Cast<ToolStripItem>().First(x => x.Text == arg).PerformClick(); Note(step); break;
                    case "moreclick": ((ToolStripDropDownItem)View.Get(View.Main, "moreButton")).DropDownItems.Cast<ToolStripItem>().First(x => x.Text == arg).PerformClick(); Note(step); break;
                    case "fail": { var fo = View.KK.GetType("KanKan.FileOps"); var l = new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>(@"C:\시험\보고서.hwp", unchecked((int)Convert.ToUInt32(arg, 16))) }; string raw = (string)View.Call(fo, "CopyFailNote", l, @"D:\"); Note("FAIL " + arg + "\r\n   전: " + raw + "\r\n   후: " + CopyNote.Plain(raw)); ((Action<string, bool>)fo.GetField("UndoSkipped", View.All).GetValue(null))(raw, false); } break;
                    case "nix": Note("NIX " + NetIndex.TestState()); break;
                    case "newdir": View.Main.BeginInvoke((Action)(() => View.Call(View.Main, "NewFolderIn", arg))); Note(step); break;
                    case "mclose": foreach (var h in Shot.Boxes()) Probe.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); Note(step); break;
                    case "mtext": foreach (var h in Shot.Boxes()) Note("BOX " + Shot.Words(h)); break;
                    case "q": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SearchWindow"); f.Activate(); var qb = (Control)View.Get(f, "query"); qb.Focus(); qb.Text = arg; Note(step + " | " + ((Control)View.Get(f, "status")).Text); } break;
                    case "qkey": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SearchWindow"); View.Call(f, arg); Note(step); } break;
                    case "hb": if (arg == "on") { beatMax = 0; beatAt = DateTime.UtcNow; beat = new System.Windows.Forms.Timer { Interval = 15 }; beat.Tick += (bs, be) => { double g = (DateTime.UtcNow - beatAt).TotalMilliseconds; if (g > beatMax) beatMax = g; if (g > 250) Note("멈칫 " + (int)g + "ms"); beatAt = DateTime.UtcNow; }; beat.Start(); } else { beat.Dispose(); Note("화면 멈춤 최대 " + (int)beatMax + "ms"); } break;
                    case "ok": { var f = Application.OpenForms.Cast<Form>().Last(x => x != View.Main && x.Visible && x.AcceptButton != null); Note(step + " " + f.GetType().Name + " " + f.Text); View.Main.BeginInvoke((Action)(() => f.AcceptButton.PerformClick())); } break;
                    case "wins": EnumAll((h, p) => { int id; PidOf(h, out id); if (id == System.Diagnostics.Process.GetCurrentProcess().Id && IsWindowVisible(h)) { var k = new StringBuilder(80); GetClassName(h, k, 80); Note("WIN " + k + " " + Words(h)); } return true; }, IntPtr.Zero); break;
                    case "qtype": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SearchWindow"); var qb = (TextBox)View.Get(f, "query"); f.Activate(); qb.Focus(); qb.Text = ""; foreach (char ch in arg) PostW(qb.Handle, 0x102, (IntPtr)ch, (IntPtr)1); Note(step + " 최근 " + qb.AutoCompleteCustomSource.Count + "개: " + string.Join(",", qb.AutoCompleteCustomSource.Cast<string>().ToArray())); } break;
                    case "qstorm": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SearchWindow"); var qb = (TextBox)View.Get(f, "query"); f.Activate(); qb.Focus(); int left = int.Parse(arg); var st = new Timer { Interval = 60 }; st.Tick += (x, y) => { if (left-- <= 0) { st.Dispose(); Note("qstorm 끝"); return; } qb.Text = ""; foreach (char ch in "시험" + left) PostW(qb.Handle, 0x102, (IntPtr)ch, (IntPtr)1); View.Main.BeginInvoke((Action)(() => View.Call(f, "RememberQuery"))); }; st.Start(); Note(step); } break;
                    case "pop": Note("POP " + RecentPop.TestState()); break;
                    case "qdown": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SearchWindow"); Probe.PostMessage(((Control)View.Get(f, "query")).Handle, 0x100, (IntPtr)int.Parse(arg), IntPtr.Zero); Note(step); } break;
                    case "trace": AppDomain.CurrentDomain.FirstChanceException += (x, y) => { if (y.Exception is NullReferenceException) try { File.AppendAllText(Path.Combine(Out, "trace.txt"), y.Exception.Message + "\r\n" + Environment.StackTrace + "\r\n----\r\n"); } catch { } }; break;
                    case "here": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SearchWindow"); ((Button)View.Get(f, "hereButton")).PerformClick(); Note(step); } break;
                    case "gscroll": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SearchWindow"); var gd = (DataGridView)View.Get(f, "grid"); gd.FirstDisplayedScrollingRowIndex = Math.Min(gd.RowCount - 1, int.Parse(arg)); Note(step + " / " + gd.RowCount); } break;
                    case "fop":      // fop 종류(1이동 4이름)|원래|새자리 : 시험 폴더에서만
                    { var pr = arg.Split('|'); if (pr[1].IndexOf("KanKanTest", StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("시험 폴더가 아님"); var fo = View.KK.GetType("KanKan.FileOps"); View.Main.BeginInvoke((Action)(() => { try { Note(step + " → " + View.Call(fo, "Run", View.Main, uint.Parse(pr[0]), new[] { pr[1] }, pr[2], false, false)); } catch (Exception ex) { Note(step + " 실패 " + (ex.InnerException ?? ex).Message); } })); } break;
                    case "fundo": View.Main.BeginInvoke((Action)(() => { try { Note("되돌리기 → " + View.KK.GetType("KanKan.FileOps").GetMethod("UndoLast", View.All).Invoke(null, new object[] { View.Main, null })); } catch (Exception ex) { Note("되돌리기 실패 " + (ex.InnerException ?? ex).Message); } })); break;
                    case "mcall": { var pr = arg.Split('|'); var m = View.Main.GetType().GetMethods(View.All).First(x => x.Name == pr[0] && x.GetParameters().Length == pr.Length - 1); var ar = m.GetParameters().Select((p, i) => p.ParameterType == typeof(int) ? int.Parse(pr[i + 1]) : p.ParameterType == typeof(bool) ? pr[i + 1] == "1" : (object)pr[i + 1]).ToArray(); Note(step + " → " + m.Invoke(View.Main, ar)); } break;
                    case "storm": Storm.Begin(arg); break;      // storm 씨앗|몇초|폴더;폴더;… : 무작위로 겹쳐 누르기
                    case "stormend": Note(Storm.End()); break;
                    case "fxt": Note("움직임 " + arg + " " + Live.Kind("Fx").GetField("Ticks", View.All).GetValue(null) + " 바꿈 " + Smooth.Changed); break;      // 움직임 시계가 지금까지 돈 횟수
                    case "jank": Jank.Begin(arg); break;      // jank 이름 … jend : 그 사이 화면 쓰레드가 대답 못 한 시간(밖의 쓰레드에서 잼)
                    case "jend": Note(Jank.End()); break;
                    case "lwheel": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().First(x => x.Visible && x.Items.Count > 0 || x.Visible && x.VirtualMode); var p0 = lv.PointToScreen(new Point(40, 60)); int nn = int.Parse(arg); for (int i = 0; i < Math.Abs(nn); i++) PostMessage(lv.Handle, 0x20A, (IntPtr)(long)(Math.Sign(nn) * 120 << 16), (IntPtr)(((p0.Y & 0xFFFF) << 16) | (p0.X & 0xFFFF))); } break;
                    case "lkey": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().First(x => x.Visible && x.Items.Count > 0); lv.Focus(); PostMessage(lv.Handle, 0x100, (IntPtr)int.Parse(arg), (IntPtr)1); PostMessage(lv.Handle, 0x101, (IntPtr)int.Parse(arg), (IntPtr)1); } break;
                    case "count": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().FirstOrDefault(x => x.Visible && x.Items.Count > 0); Note("줄 수 " + (lv == null ? 0 : lv.Items.Count)); } break;
                    case "setsee": { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SettingsDialog"); foreach (var pg in ((Control[])View.Get(f, "pages")).OfType<Panel>()) { var k = pg.Controls.Cast<Control>().FirstOrDefault(x => x.Text.Contains(arg)); if (k != null) { pg.ScrollControlIntoView(k); Note(step + " " + k.GetType().Name + " " + k.Bounds + " 차례=" + pg.Controls.GetChildIndex(k) + "/" + pg.Controls.Count); } } } break;
                    case "still": TabAlert.TestStill = arg == "" ? (bool?)null : arg == "1"; Note(step); break;
                        case "rowclick": RowMarks.TestClick(int.Parse(arg.Substring(0, 1)), arg.Substring(2)); Note(step); break;
                        case "parts": Note(Dress.TestCount()); break;
                        case "dresstable": File.WriteAllText(Path.Combine(Out, "dress.csv"), Dress.TestTable(), Encoding.UTF8); Note(step); break;
                        case "app2": using (var q = new FileStream(arg.Split((char)124)[0], FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) q.Write(new byte[int.Parse(arg.Split((char)124)[1])], 0, int.Parse(arg.Split((char)124)[1])); break;
                        case "zero": File.Create(arg).Dispose(); break;
                        case "many": for (int q = 0; q < int.Parse(arg.Split((char)124)[1]); q++) File.WriteAllText(arg.Split((char)124)[0] + q + ".txt", "a"); Note(step); break;
                        case "slim": Note("SLIM " + string.Join(" / ", Application.OpenForms.Cast<Form>().SelectMany(f => Dress.All(f)).OfType<Slim>().Where(x => x.Visible).Select(x => x.TestDrag(int.Parse(arg))).ToArray())); break;
                        case "raw": Note("RAW " + arg + " " + Raw(arg.Split((char)32)[0], arg.Split((char)32)[1])); break;
                        case "drop": { var q = Combos()[int.Parse(arg)]; q.Focus(); q.DroppedDown = !q.DroppedDown; Note("DROP " + arg + " " + q.DroppedDown + " 고른 것 " + q.SelectedIndex + "/" + q.Items.Count); } break;
                        case "csel": { var q = Combos()[int.Parse(arg)]; Note("CSEL " + q.SelectedIndex + " " + q.Text + " 펼침=" + q.DroppedDown); } break;
                        case "ckey": { var q = Combos()[int.Parse(arg.Split((char)32)[0])]; int k = int.Parse(arg.Split((char)32)[1]); int was = q.SelectedIndex; q.Focus(); if (k > 255) SendMessage(q.Handle, 0x102, (IntPtr)k, IntPtr.Zero); else if (k == 1 || k == 2) SendMessage(q.Handle, 0x20A, (IntPtr)((k == 1 ? 120 : -120) << 16), IntPtr.Zero); else { PostMessage(q.Handle, 0x100, (IntPtr)k, IntPtr.Zero); } Note("CKEY " + arg + " " + was + "→" + q.SelectedIndex + " 펼침=" + q.DroppedDown); } break;
                        case "isfront": NewFiles.TestFront = arg == "1"; Note(step); break;
                        case "nfslow": NewFiles.TestSlow = arg.Split((char)124)[0]; NewFiles.TestSlowMs = int.Parse(arg.Split((char)124)[1]); Note(step); break;
                        case "nfbroken": NewFiles.TestBroken = arg == "" ? null : arg; Note(step); break;
                        case "beat": Probe.Beat(arg == "1"); break;
                        case "say": Note("알림글=" + NavSkip.LastNotice); NavSkip.LastNotice = ""; break;
                        case "op": { var q = arg.Split((char)124); Note(step + " → " + View.Call(View.KK.GetType("KanKan.FileOps"), "Run", View.Main, View.Get(View.KK.GetType("KanKan.FileOps"), q[0]), new[] { q[1] }, q[2], q[0] == "Copy" && Path.GetDirectoryName(q[1]) == q[2], false)); } break;
                        case "batch": { var q = arg.Split((char)124); var d = Application.OpenForms.Cast<Form>().First(f => f.GetType().Name == "RenameDialog"); View.Call(d, "SetForTest", q[0], q[1]); View.Call(d, "PreviewForTest"); Note(step + " → " + View.Get(d, "StatusForTest")); } break;
                        case "batchsay": { var d = Application.OpenForms.Cast<Form>().First(f => f.GetType().Name == "RenameDialog"); View.Main.BeginInvoke((Action)(() => View.Call(d, "RunForTest"))); Note(step); } break;      // 끝난 뒤 안내 창까지(batchok 로 닫음)
                        case "batchok": foreach (var h in Shot.Boxes()) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); Note(step + " 창 " + Shot.Boxes().Count() + "개"); break;
                        case "tidymenu": { var r = Rows_(int.Parse(arg)); var menu = r.List.ContextMenuStrip; menu.Show(r.List, new Point(30, 30)); var tidy = menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "정리 도구"); tidy.ShowDropDown(); Note("TIDYMENU " + string.Join(" | ", tidy.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text + (i.Enabled ? "" : "(흐림)")).ToArray()) + "\r\n   전체: " + string.Join(" | ", menu.Items.Cast<ToolStripItem>().Select(i => i.Text + (i.Available ? "" : "(숨김)")).ToArray())); menu.Close(); } break;
                        case "renmenu": { var r = Rows_(int.Parse(arg)); var menu = r.List.ContextMenuStrip; menu.Show(r.List, new Point(30, 30)); Note("RENMENU " + string.Join(" | ", menu.Items.Cast<ToolStripItem>().Where(i => i.Available).Select(i => i.Text).ToArray())); using (var b = new Bitmap(menu.Width, menu.Height)) { menu.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save(Path.Combine(Environment.GetEnvironmentVariable("KANKAN_VIEW_OUT"), "renmenu.png")); } var it = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Available && i.Text.StartsWith("이름 뒤에 사업명")); menu.Close(); if (it != null) View.Main.BeginInvoke((Action)(() => it.PerformClick())); } break;
                        case "rentail": { var d = Application.OpenForms.Cast<Form>().First(f => f.GetType().Name == "RenameDialog"); var q = arg.Split('|'); var box = ((Panel)View.Get(d, "findPanel")).Controls.OfType<TextBox>().Single(x => x != View.Get(d, "tbFind") && x != View.Get(d, "tbRepl")); Note("RENTAIL 초점=" + (d.ActiveControl == box)); box.Text = q[0]; if (q.Length > 2) { ((TextBox)View.Get(d, "tbFind")).Text = q[1]; ((TextBox)View.Get(d, "tbRepl")).Text = q[2]; } } break;
                        case "renlist": { var d = Application.OpenForms.Cast<Form>().First(f => f.GetType().Name == "RenameDialog"); Note("RENLIST " + ((Label)View.Get(d, "status")).Text.Replace("\n", " / ") + " :: " + string.Join(" ; ", ((ListView)View.Get(d, "list")).Items.Cast<ListViewItem>().Select(i => i.Text + " → " + i.SubItems[1].Text + " [" + i.SubItems[2].Text + "]").ToArray())); } break;
                        case "rengo": { var d = Application.OpenForms.Cast<Form>().First(f => f.GetType().Name == "RenameDialog"); View.Main.BeginInvoke((Action)(() => ((Button)View.Get(d, "run")).PerformClick())); Note(step); } break;
                        case "batchrun": { var d = Application.OpenForms.Cast<Form>().First(f => f.GetType().Name == "RenameDialog"); View.Set(d, "Quiet", true); View.Call(d, "RunForTest"); Note(step + " 켜짐=" + View.Get(d, "RunEnabledForTest") + " " + View.Get(d, "StatusForTest")); } break;
                        case "hold": { var h = new FileStream(arg, FileMode.CreateNew, FileAccess.Write, FileShare.None); h.Write(new byte[100], 0, 100); h.Flush(true); held = h; Note(step); } break;
                        case "unhold": held.Dispose(); Note(step); break;
                        case "mv": File.Move(arg.Split((char)124)[0], arg.Split((char)124)[1]); Note(step); break;
                        case "pref": Prefs.Put(arg.Split((char)61)[0], arg.Split((char)61)[1]); Note(step); break;
                        case "phist": { var h = View.Get(((Array)View.Get(View.Main, "panes")).GetValue(int.Parse(arg.Split((char)32)[0]) - 1), "Current"); var l = (List<string>)View.Get(h, "history"); int at = (int)View.Get(h, "historyIndex"); l.Insert(at, arg.Substring(arg.IndexOf((char)32) + 1)); View.Set(h, "historyIndex", at + 1); Note(step); } break;
                        case "pmod": Probe.ModHold(arg == "1"); Note(step); break;
                        case "pkraw": Probe.Raw(int.Parse(arg.Split((char)32)[0]), int.Parse(arg.Split((char)32)[1])); Note(step); break;
                        case "prow": Note("ROWS" + arg + " " + Probe.Rows(int.Parse(arg))); break;
                        case "open": Probe.Open(arg.Split('|')[0], arg.Split('|')[1]); Note(step); break;
                        case "forms": Note("창: " + Probe.Shots(arg)); Probe.Dump(arg); break;
                        case "closeall": Probe.CloseAll(); break;
                        case "del": Directory.Move(arg, arg + "_옮김"); Note(step); break;
                        case "lay": View.Call(View.Main, "ApplyLayout", int.Parse(arg)); Note(step); break;
                        case "listen": listening = true; break;
                        case "ask": { string got; try { got = Answer(arg); } catch (Exception ex) { got = "오류 " + ex.Message; } File.WriteAllText(Path.Combine(Out, "ans.new"), got, Encoding.UTF8); File.Move(Path.Combine(Out, "ans.new"), Path.Combine(Out, "ans.txt")); } break;
                        case "front": { var f = Application.OpenForms.Cast<Form>().Last(v => v.Visible && !(v is NoteBar)); f.TopMost = true; f.Activate(); if (f != BigWin.Current) f.TopMost = false; } break;
                        case "bt": BarTest.Run(arg); break;
                        case "quit": timer.Stop(); View.Main.Close(); break;
                    }
                }
                catch (Exception ex) { Note("step " + step + " 실패: " + ex.Message); }
            };
            timer.Start();
        }

        // 실제 마우스·키보드로 시험할 때: 바깥 시험 도구가 누를 자리와 상태를 물어봄
        static bool listening;
        static IEnumerable<ToolStripItem> Subs() { return Open(Application.OpenForms.Cast<Form>().SelectMany(f => AllIn(f)).OfType<ToolStrip>().SelectMany(t => t.Items.Cast<ToolStripItem>())).Reverse(); }
        static IEnumerable<ToolStripItem> Open(IEnumerable<ToolStripItem> items) { foreach (var i in items.OfType<ToolStripDropDownItem>().ToList()) if (i.HasDropDownItems && i.DropDown.Visible) { foreach (ToolStripItem j in i.DropDownItems) yield return j; foreach (var j in Open(i.DropDownItems.Cast<ToolStripItem>())) yield return j; } }
        static string At(Control c, Rectangle r) { r = c.RectangleToScreen(r); return r.X + "," + r.Y + "," + r.Width + "," + r.Height; }
        static string Answer(string q)
        {
            string k = q.Split((char)32)[0], a = q.Length > k.Length ? q.Substring(k.Length + 1) : ""; var side = Strips.Of((Control)View.Get(View.Main, "preview"));
            switch (k)
            {
                case "s": return side.TestAt(a);
                case "b": return BigWin.CurrentStrip.TestAt(a);
                case "r": return BigWin.Current.TestRight.TestAt(a);
                case "state": return side.State();
                case "bstate": return BigWin.Current == null ? "큰 창 없음" : BigWin.TestList() + "\n" + BigWin.Current.State() + "\n" + BigWin.CurrentStrip.State();
                case "pic": case "bpic": case "rpic": { var p = (k == "pic" ? side : k == "bpic" ? BigWin.CurrentStrip : BigWin.Current.TestRight).Panel; var c = (Control)View.Get(p, "picture"); return At(c, c.ClientRectangle); }
                case "zoom": case "bzoom": { var c = View.Get((k == "zoom" ? side : BigWin.CurrentStrip).Panel, "picture"); return View.Get(c, "zoom") + " " + View.Get(c, "offset"); }
                case "bform": return At(BigWin.Current, new Rectangle(0, -20, BigWin.Current.ClientSize.Width, 10));
                case "row": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().First(v => v.Visible && v.Items.Count > 0); var i = lv.Items.Cast<ListViewItem>().First(x => x.Text.StartsWith(a)); i.EnsureVisible(); return At(lv, new Rectangle(i.Bounds.X + 10, i.Bounds.Y, 100, i.Bounds.Height)); }
                case "rows": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().First(v => v.Visible && v.Items.Count > 0); return string.Join(", ", lv.Items.Cast<ListViewItem>().Select(i => i.Text).ToArray()); }
                case "where": return View.Get(View.Get(View.Get(View.Main, "Active"), "Current"), "Path") as string ?? "?";
                case "menu": { var i = Menus.Last.Items.Cast<ToolStripItem>().First(x => x.Text.Contains(a)); return At(Menus.Last, i.Bounds); }
                case "tool": foreach (var ts in Application.OpenForms.Cast<Form>().SelectMany(f => AllIn(f)).OfType<ToolStrip>().Where(t => t.Visible)) foreach (ToolStripItem i in ts.Items) if (i.Visible && (i.Text ?? "").Contains(a)) return At(ts, i.Bounds); return "없음";
                case "drop": foreach (var ts in Application.OpenForms.Cast<Form>().SelectMany(f => AllIn(f)).OfType<ToolStrip>()) foreach (var i in ts.Items.OfType<ToolStripDropDownItem>()) if (i.HasDropDownItems && i.DropDown.Visible) foreach (ToolStripItem j in i.DropDownItems) if ((j.Text ?? "").Contains(a)) return At(i.DropDown, j.Bounds); return "없음";
                case "ctl": foreach (var f in Application.OpenForms.Cast<Form>().Reverse()) foreach (var c in AllIn(f)) if (c.Visible && ((c.Text ?? "").Contains(a) || (c.AccessibleName ?? "").Contains(a))) return At(c, c.ClientRectangle) + "," + c.GetType().Name + "," + f.GetType().Name; return "없음";
                case "forms": return string.Join(" | ", Application.OpenForms.Cast<Form>().Where(f => f.Visible).Select(f => f.GetType().Name + " " + f.Text + " " + f.Bounds).ToArray());
                case "texts": return string.Join(" | ", AllIn(Application.OpenForms.Cast<Form>().Last(f => f.Visible)).Where(c => c.Visible && !string.IsNullOrEmpty(c.Text)).Select(c => c.GetType().Name + ":" + c.Text.Replace("\n", "/")).ToArray());
                case "tools": return string.Join(" | ", Application.OpenForms.Cast<Form>().SelectMany(f => AllIn(f)).OfType<ToolStrip>().Where(t => t.Visible).SelectMany(t => t.Items.Cast<ToolStripItem>()).Where(i => i.Visible).Select(i => i.Text).ToArray());
                case "head": { var lv = AllIn((Control)View.Get(View.Main, "Active")).OfType<ListView>().First(v => v.Visible && v.Items.Count > 0); return At(lv, new Rectangle(0, 2, lv.Columns[0].Width, 20)); }
                case "tabs": { var act = View.Get(View.Main, "Active"); return string.Join(" | ", AllIn((Control)act).Where(c => c.Visible && !(c is ListView)).Select(c => c.GetType().Name + ":" + c.Text + "/" + c.AccessibleName).Distinct().Take(60).ToArray()); }
                case "btn": foreach (var f in Application.OpenForms.Cast<Form>().Where(x => x.Visible).Reverse()) foreach (var c in AllIn(f)) if (c.Visible && c.Text == a) return At(c, c.ClientRectangle) + "," + f.GetType().Name; return "없음";
                case "sub": foreach (var j in Subs()) if ((j.Text ?? "").Replace("&", "").Contains(a)) return At(j.Owner, j.Bounds) + "," + j.Text; return "없음";
                case "subs": return string.Join(" | ", Subs().Select(j => j.Text).ToArray());
                case "menus": return Menus.Last == null || Menus.Last.IsDisposed ? "없음" : string.Join(" | ", Menus.Last.Items.Cast<ToolStripItem>().Select(i => i.Text).ToArray());
                case "drops": return string.Join(" | ", Application.OpenForms.Cast<Form>().SelectMany(f => AllIn(f)).OfType<ToolStrip>().SelectMany(t => t.Items.OfType<ToolStripDropDownItem>()).Where(i => i.HasDropDownItems && i.DropDown.Visible).SelectMany(i => i.DropDownItems.Cast<ToolStripItem>()).Select(i => i.Text).ToArray());
                case "file": return Path.GetFileName(side.File ?? "");
                case "skin": return View.Get(View.Get(View.Main, "skin"), "Preset").ToString();
                case "enabled": return View.Main.Enabled.ToString();
            }
            return "?";
        }
        static IEnumerable<Control> AllIn(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (var x in AllIn(k)) yield return x; } }

        static System.Windows.Forms.Timer beat; static double beatMax; static DateTime beatAt;
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "EnumChildWindows")] static extern bool KidsOf(IntPtr h, Each p, IntPtr l);
         [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        static List<IntPtr> Boxes() { var l = new List<IntPtr>(); EnumThreadWindows(GetCurrentThreadId(), (h, p) => { var s = new StringBuilder(50); GetClassName(h, s, 50); if (s.ToString() == "#32770") l.Add(h); return true; }, IntPtr.Zero); return l; }
        static string Words(IntPtr h) { var all = new List<string>(); KidsOf(h, (k, p) => { var s = new StringBuilder(1000); GetWindowText(k, s, 1000); all.Add(s.ToString().Replace("\r", "").Replace("\n", " / ")); return true; }, IntPtr.Zero); return string.Join(" | ", all.ToArray()); }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "EnumWindows")] static extern bool EnumAll(Each p, IntPtr l); [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern int PidOf(IntPtr h, out int id);
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool PostW(IntPtr h, int m, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct RECTX { public int L, T, R, B; }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowRect")] static extern bool OpRect(IntPtr h, out RECTX r); [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindow")] static extern IntPtr OpOwner(IntPtr h, int k); [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PrintWindow")] static extern bool OpPrint(IntPtr h, IntPtr dc, int f);
        static string MoreTree(ToolStripDropDownItem p, string pad) { return string.Join("\r\n", p.DropDownItems.Cast<ToolStripItem>().Select(i => pad + (i is ToolStripSeparator ? "----" : i.Text) + " [" + i.GetType().Name + (i.Available ? "" : " 숨김") + (i.Enabled ? "" : " 끔") + (i.Tag == null ? "" : " tag=" + i.Tag) + "]" + (i is ToolStripDropDownItem && ((ToolStripDropDownItem)i).HasDropDownItems ? "\r\n" + MoreTree((ToolStripDropDownItem)i, pad + "    ") : "")).ToArray()); }
        static void ClickRow(string prefix)
        {
            var act = (Control)View.Get(View.Main, "Active");
            ListView lv = AllIn(act).OfType<ListView>().FirstOrDefault(x => x.Visible && x.Items.Count > 0);
            if (lv == null) { Note("clickrow: 목록 없음"); return; }
            ListViewItem hit = lv.Items.Cast<ListViewItem>().FirstOrDefault(li => li.Text.StartsWith(prefix));
            if (hit == null) { Note("clickrow: 없음 " + prefix); return; }
            hit.EnsureVisible();
            var pt = new Point(hit.Bounds.X + 20, hit.Bounds.Y + hit.Bounds.Height / 2);
            PostMessage(lv.Handle, 0x201, (IntPtr)1, (IntPtr)((pt.Y << 16) | pt.X));
            PostMessage(lv.Handle, 0x202, IntPtr.Zero, (IntPtr)((pt.Y << 16) | pt.X));
            Note("clickrow " + hit.Text + " / 목록: " + string.Join(", ", lv.Items.Cast<ListViewItem>().Select(x => x.Text).ToArray()));
        }

        static void Take(string name)
        {
            TakeForm(View.Main, name);
        }
        public static void TakeAny(Form f, string name) { TakeForm(f, name); }
        static void TakeForm(Form f, string name)
        {
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                using (var g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(f.Handle, dc, 2); g.ReleaseHdc(dc); }
                bmp.Save(Path.Combine(Out, name + ".png"), ImageFormat.Png);
            }
            Note("shot " + name);
        }

        public static void Note(string s) { try { File.AppendAllText(Path.Combine(Out, "notes.txt"), DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine, Encoding.UTF8); } catch { } }
    }
}
