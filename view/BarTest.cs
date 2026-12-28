using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KanKanView
{
    // 시험 전용(KANKAN_VIEW_TEST=1 일 때 Shot 이 부름): 아래 단추 줄·이전 판 접기·속 제목 시험. 실제 마우스·키보드는 쓰지 않는다.
    static class BarTest
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        delegate bool EP(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EP p, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct LVITEM { public uint mask; public int iItem, iSubItem; public uint state, stateMask; public IntPtr pszText; public int cchTextMax, iImage; public IntPtr lParam; }

        static string Tmp(string sub) { return Path.Combine(Path.GetTempPath(), "kk_bt", sub); }
        static object Host { get { return View.Get(View.Get(View.Main, "Active"), "Current"); } }
        static Control Rows { get { return (Control)View.Get(Host, "fileRows"); } }
        static void Note(string s) { Shot.Note(s); }
        static Type PlusType(string n) { var a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "KanKanPlus"); return a == null ? null : a.GetType("KanKanPlus." + n); }

        public static void Run(string arg)
        {
            var pr = arg.Split(new[] { ' ' }, 2); string cmd = pr[0], a = pr.Length > 1 ? pr[1] : "";
            try { Do(cmd, a); } catch (Exception e) { e = e.InnerException ?? e; Note("BT " + cmd + " 오류 " + e.GetType().Name + ": " + e.Message + " @ " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); }
        }

        static void Do(string cmd, string a)
        {
            switch (cmd)
            {
                case "mk":      // 버리는 파일로 시험 폴더를 만들고 첫 칸에서 연다: bt mk 이름
                    {
                        string d = Tmp(a); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(Path.Combine(d, "sub"));
                        for (int i = 1; i <= 4; i++) File.WriteAllText(Path.Combine(d, "p" + i + ".txt"), "버리는 파일 " + i);
                        File.WriteAllText(Path.Combine(d, "sub", "s1.txt"), "s1"); File.WriteAllText(Path.Combine(d, "sub", "s2.txt"), "s2");
                        Note("BT mk " + d + " go=" + View.Call(Host, "Go", d));
                    }
                    break;
                case "go": Note("BT go " + View.Call(Host, "Go", Tmp(a))); break;
                case "sel": // bt sel p1.txt*p2.txt : 칸칸 목록(fileRows)에서 고르기
                    {
                        var lv = (ListView)View.Get(Rows, "list"); var names = a.Split('*'); lv.SelectedIndices.Clear();
                        foreach (ListViewItem i in lv.Items) if (names.Contains(i.Text)) i.Selected = true;
                        Note("BT sel 고름=" + lv.SelectedItems.Count);
                    }
                    break;
                case "look": View.Call(View.Get(View.Main, "Active"), "ChangeLook", Enum.Parse(View.KK.GetType("KanKan.FolderLook"), a)); Note("BT look " + a); break;
                case "shgo": View.Call(Host, "Go", a.Contains(":") ? a : Tmp(a)); Note("BT shgo " + a); break;
                case "shall":   // 윈도우 기본 보기 목록의 모두 고르기(진짜 키 입력이 아니라 목록에 직접 요청)
                    {
                        int n = 0; var h = Host as Control; if (h == null) { Note("BT shall: 칸 없음"); break; }
                        EnumChildWindows(h.Handle, (c, l) => { var sb = new StringBuilder(100); GetClassName(c, sb, 100); if (sb.ToString() == "SysListView32") { var it = new LVITEM { mask = 0, stateMask = 2, state = 2 }; IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf(it)); Marshal.StructureToPtr(it, p, false); SendMessage(c, 0x102B, (IntPtr)(-1), p); Marshal.FreeHGlobal(p); n++; } return true; }, IntPtr.Zero);
                        Note("BT shall 목록 " + n + "개");
                    }
                    break;
                case "nsel":    // 윈도우 기본 보기에서 보이는 선택만 바꾸기(셸이 새로 열릴 때 고르는 길): bt nsel p3.txt
                    {
                        object h = Host; View.Set(h, "nativeSelection", a.Split('*').Select(x => Path.Combine(Tmp("risk"), x)).ToArray());
                        Note("BT nsel " + a + " go=" + View.Call(h, "Go", (string)View.Get(h, "ParsingName")));
                    }
                    break;
                case "bar":     // 아래 단추 줄 모양 덤프
                    {
                        var ft = PlusType("FuncBar"); var bp = (Control)ft.GetField("Bar", View.All).GetValue(null); var sb = new StringBuilder();
                        foreach (Control c in bp.Controls.Cast<Control>().OrderBy(x => x.Left))
                        {
                            if (!c.Visible || c.GetType().Name == "NoteBox") continue;
                            var dim = c.GetType().GetField("Dim").GetValue(c); var key = c.GetType().GetField("Key").GetValue(c); var ico = c.GetType().GetField("IconOnly").GetValue(c);
                            sb.Append("[" + c.Text + (key.ToString().Length > 0 ? " " + key : "") + (dim.Equals(true) ? " (흐림)" : "") + (ico.Equals(true) ? " (그림만)" : "") + " @" + c.Left + "," + c.Top + " " + c.Width + "x" + c.Height + "] ");
                        }
                        var st = PlusType("SmartBar"); var noteBox = bp.Controls.Cast<Control>().FirstOrDefault(x => x.GetType().Name == "NoteBox");
                        var ub = View.Get(View.Main, "undoBar") as Control; Note("BT bar " + bp.Width + "x" + bp.Height + " 줄위치=" + bp.Top + " 되돌리기줄=" + (ub == null ? "없음" : ub.Visible ? ub.Bounds.ToString() : "숨김") + " 왼쪽=\"" + st.GetProperty("LeftText").GetValue(null, null) + "\" 글=" + (noteBox != null && noteBox.Visible ? "\"" + noteBox.Text + "\"@" + noteBox.Bounds : "없음") + " :: " + sb);
                    }
                    break;
                case "press":   // 단추 누르기(누른 것과 같은 길): bt press trash
                    {
                        var ft = PlusType("FuncBar"); var bp = (Control)ft.GetField("Bar", View.All).GetValue(null); var b = bp.Controls.Cast<Control>().First(x => x.Name == "kkplusBar_" + a);
                        b.GetType().GetMethod("PerformClick").Invoke(b, null); Note("BT press " + a);
                    }
                    break;
                case "ask":     // 휴지통 확인 창을 대신해 글을 적고 yes|no 로 답함: bt ask no
                    {
                        var st = PlusType("SmartBar"); bool yes = a == "yes";
                        st.GetField("TrashAsk", View.All).SetValue(null, (Func<IWin32Window, string, bool>)((o, t) => { LastAsk = t; return yes; })); Note("BT ask " + a);
                    }
                    break;
                case "lastask": Note("BT lastask \"" + (LastAsk ?? "(없음)").Replace("\n", " ⏎ ") + "\""); LastAsk = null; break;
                case "state":
                    {
                        object h = Host; var rows = Rows; bool vis = (bool)View.Get(h, "RowsVisible");
                        string[] viewSel = (string[])View.Call(h, "SelectedPaths"), rowSel = (string[])View.Call(rows, "SelectedPaths");
                        Note("BT state RowsVisible=" + vis + " StuckShown=" + View.Get(h, "StuckShown") + " 보이는선택=" + viewSel.Length + "[" + Short(viewSel) + "] 칸칸목록선택=" + rowSel.Length + "[" + Short(rowSel) + "]");
                    }
                    break;
                case "act":     // 지금 줄이 부르는 길 그대로 누르기(확인 창은 '아니요'로 바꿔 끼워 아무것도 안 지움): bt act Trash|Zip|Rename|Open|CopyPath
                    {
                        var t = PlusType("Act"); if (t == null) { Note("BT act: Plus 없음"); break; }
                        var ft = View.KK.GetType("KanKan.FileRows"); var fld = ft.GetField("TrashConfirm", View.All); var old = fld.GetValue(null); int asked = -1;
                        fld.SetValue(null, (Func<IWin32Window, int, bool>)((o, n) => { asked = n; return false; }));
                        try { t.GetMethod(a, View.All).Invoke(null, null); } finally { fld.SetValue(null, old); }
                        Note("BT act " + a + " → 확인 창이 물은 개수=" + asked + (asked > 0 ? " (보이는 선택=" + ((string[])View.Call(Host, "SelectedPaths")).Length + ")" : ""));
                    }
                    break;
                case "fold67": Note("BT " + FoldTest.Run()); break;
                case "mkfold": { var q = a.Split('*'); string d = FoldTest.Make(Tmp(q[0]), q.Length > 1 ? int.Parse(q[1]) : 0); Note("BT mkfold " + d + " go=" + View.Call(Host, "Go", d)); } break;
                case "flist": Note("BT flist " + FoldTest.Dump(Rows, a.Length == 0 ? 30 : int.Parse(a))); break;
                case "fclick": Note("BT fclick " + FoldTest.Click(Rows, a)); break;
                case "ftouch": { string f = Tmp(a); File.AppendAllText(f, "x"); File.SetLastWriteTimeUtc(f, DateTime.UtcNow); Note("BT ftouch " + a); } break;
                case "fdel": { File.Delete(Tmp(a)); Note("BT fdel " + a); } break;
                case "fpref": { Prefs.Put("foldold", a); Fold.Apply(); Note("BT fpref " + a); } break;
                case "fnew": { foreach (var n in a.Split('*')) File.WriteAllText(Tmp(n), "새 파일 " + n); Note("BT fnew " + a); } break;
                case "fperf": { var fs = new DirectoryInfo(Tmp(a)).GetFileSystemInfos(); var sw = System.Diagnostics.Stopwatch.StartNew(); int g = 0; for (int i = 0; i < 5; i++) g = Fold.Plan(fs).Count; Note("BT fperf 파일 " + fs.Length + "개 · 묶음 " + g + "개 · 1회 " + (sw.ElapsedMilliseconds / 5) + "ms"); } break;
                case "tread": { var dt = Live.Kind("DocumentText"); var args = new object[] { Tmp(a), (Func<bool>)(() => false), null }; var st = dt.GetMethod("Read", View.All).Invoke(null, args); string tx = args[2] as string; Note("BT tread " + a + " → " + st + " · " + (tx == null ? "(없음)" : tx.Length + "자 · " + tx.Substring(0, Math.Min(260, tx.Length)).Replace("\r", "").Replace("\n", " ⏎ "))); } break;
                case "tshow": Note("BT tshow " + TitleName.TestShow(a.Split('*').Select(x => Tmp(x)).ToArray())); break;
                case "tdump": Note("BT tdump " + TitleName.TestDump()); break;
                case "tedit": { var q = a.Split('|'); TitleName.TestEdit(int.Parse(q[0]), q[1]); Note("BT tedit"); } break;
                case "tcheck": { var q = a.Split('|'); TitleName.TestCheck(int.Parse(q[0]), q[1] == "1"); Note("BT tcheck"); } break;
                case "tsize": { var q = a.Split('x'); TitleName.TestSize(int.Parse(q[0]), int.Parse(q[1])); Note("BT tsize " + a); } break;
                case "nonews": { var nw = View.Get(View.Main, "news"); if (nw != null) View.Call(nw, "Dismiss"); Note("BT nonews"); } break;
                case "tspace": Note("BT tspace " + TitleName.TestSpace(int.Parse(a))); break;
                case "tgo": TitleName.TestGo(); Note("BT tgo"); break;
                case "tclose": TitleName.TestClose(); Note("BT tclose"); break;
                case "pshow": Note("BT pshow " + BatchPdf.TestShow(a.Split('*').Select(x => Tmp(x)).ToArray())); break;       // 한꺼번에 PDF로 창(시험용)
                case "pabs": Note("BT pabs " + BatchPdf.TestShow(a.Split('*'))); break;                                         // 같은 것을 절대 경로로
                case "pdump": Note("BT pdump " + BatchPdf.TestDump()); break;
                case "pstate": Note("BT pstate " + BatchPdf.TestState()); break;
                case "pcheck": { var q = a.Split('|'); BatchPdf.TestCheck(int.Parse(q[0]), q[1] == "1"); Note("BT pcheck"); } break;
                case "pgo": BatchPdf.TestGo(); Note("BT pgo"); break;
                case "pstop": BatchPdf.TestStop(); Note("BT pstop"); break;
                case "pretry": BatchPdf.TestRetry(); Note("BT pretry"); break;
                case "pview": BatchPdf.TestView(); Note("BT pview"); break;
                case "psize": { var q = a.Split('x'); BatchPdf.TestSize(int.Parse(q[0]), int.Parse(q[1])); Note("BT psize " + a); } break;
                case "pclose": Note("BT pclose " + BatchPdf.TestClose(int.Parse(a))); break;
                case "pend": BatchPdf.TestEnd(); Note("BT pend"); break;
                case "pmissing": { foreach (var k in a.Split('*')) if (k.Length > 0) PdfCom.PretendMissing.Add((PdfKind)Enum.Parse(typeof(PdfKind), k)); Note("BT pmissing " + a); } break;
                case "hash": Note("BT hash " + string.Join(" ", Directory.GetFiles(Tmp(a)).OrderBy(x => x).Select(x => Path.GetFileName(x) + "=" + BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(x))).Replace("-", "").Substring(0, 8)).ToArray())); break;
                case "ex": Note("BT ex " + string.Join(" ", a.Split('*').Select(x => x + "=" + (File.Exists(Tmp(x)) || Directory.Exists(Tmp(x)))).ToArray())); break;
                case "plusset": { var pr2 = a.Split('='); ((Dictionary<string, string>)PlusType("Prefs").GetField("Extra", View.All).GetValue(null))[pr2[0]] = pr2[1]; PlusType("SmartBar").GetMethod("Dirty").Invoke(null, null); Note("BT plusset " + a); } break;
                case "barwidth": { var bp = (Control)PlusType("FuncBar").GetField("Bar", View.All).GetValue(null); if (a == "0") bp.Dock = DockStyle.Bottom; else { bp.Dock = DockStyle.None; bp.Width = int.Parse(a); } PlusType("SmartBar").GetMethod("Dirty").Invoke(null, null); Note("BT barwidth " + a); } break;
                case "size": { var wh = a.Split('x'); View.Main.Size = new System.Drawing.Size(int.Parse(wh[0]), int.Parse(wh[1])); Note("BT size " + a); } break;
                default: Note("BT 모르는 명령 " + cmd); break;
            }
        }

        static string LastAsk;
        static string Short(string[] s) { return string.Join(",", s.Select(x => Path.GetFileName(x)).ToArray()); }
    }
}
