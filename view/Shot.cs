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
                        case "setshow": Note("설정: " + Settings.TestShow()); break;
                        case "settoggle": Note("설정: " + Settings.TestToggle(arg)); break;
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
