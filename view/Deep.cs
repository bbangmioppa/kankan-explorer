// v1.31.0 속까지 펼쳐 보기(구상 3): 칸 머리의 [속까지]를 켜면 안쪽 폴더의 파일까지 한 목록에 날짜순으로 보인다.
//  - 파일을 옮기거나 바꾸지 않는다. 칸칸이 목록을 채우기 직전(BeginUpdate 의 WM_SETREDRAW 0)에 채울 목록만 바꾼다(이전 판 접기와 같은 방법).
//  - 폴더 읽기는 모두 뒤에서 하고, 읽는 동안 단추가 [멈추기]가 된다. 5,000개까지만 읽는다.
//  - 켜져 있는 동안에는 붙여넣기·끌어다 놓기를 막는다(어느 폴더로 들어갈지 헷갈리므로).
//  끄기: data\kankanview.txt 에 deep=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace KanKanView
{
    // 안쪽 폴더의 파일을 모두 찾는다(뒤 스레드에서만 부른다). 서류표도 같이 쓴다.
    static class Walker
    {
        public sealed class Got { public readonly List<FileSystemInfo> Files = new List<FileSystemInfo>(); public int Folders, Denied, Links; public bool Cut, Stopped; public bool Whole { get { return !Cut && !Stopped && Denied == 0; } } }
        public static Got Files(string root, int limit, Func<bool> stop, Action<int> step)
        {
            var got = new Got(); var left = new Stack<DirectoryInfo>(); left.Push(new DirectoryInfo(root));
            while (left.Count > 0)
            {
                var dir = left.Pop(); var inner = new List<DirectoryInfo>();
                try
                {
                    foreach (var f in dir.EnumerateFileSystemInfos())
                    {
                        if (stop()) { got.Stopped = true; return got; }
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue; var d = f as DirectoryInfo;
                        if (d != null) { if ((d.Attributes & FileAttributes.ReparsePoint) != 0) { got.Denied++; got.Links++; } else { got.Folders++; inner.Add(d); } continue; }      // 다른 곳을 가리키는 폴더는 끝없이 돌 수 있어 들어가지 않는다
                        if (got.Files.Count >= limit) { got.Cut = true; return got; }
                        got.Files.Add(f); if (step != null) step(got.Files.Count);
                    }
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)) throw; got.Denied++; }
                for (int i = inner.Count - 1; i >= 0; i--) left.Push(inner[i]);
            }
            return got;
        }
    }

    // 옆 칸에 폴더를 열고 파일을 골라 둔다. 칸이 하나뿐이면 새 탭으로 연다.
    static class Side
    {
        public static Control Of(Control pane)
        {
            var all = Live.Panes.Where(p => p.Visible).ToList(); int i = all.IndexOf(pane); return all.Count < 2 || i < 0 ? null : all[(i + 1) % all.Count];
        }
        public static void Show(Control from, string folder, string file)
        {
            var to = Of(from); if (file != null) Place.Want(folder, file); if (to == null) { View.Call(from, "OpenFolder", folder, true); return; }
            var host = Live.Current(to); var box = host == null ? null : View.Get(host, "fileRows") as Control;
            if (file != null && box != null && box.Visible && Hubs.Same(View.Get(box, "currentFolder") as string, folder)) View.Call(box, "Reveal", (object)new[] { file }); else View.Call(to, "OpenFolder", folder, false);
        }
    }

    static class Deep
    {
        public const int Limit = 5000;
        sealed class State
        {
            public Live.Rows R; public bool On; public string Folder; public List<FileSystemInfo> Files; public HashSet<FileSystemInfo> Set; public Walker.Got Got; public System.Collections.IDictionary Meta;
            public int Run, Field = 1, WasField; public bool Desc = true, WasDesc, Busy, CanDrop; public volatile bool Cancel; public volatile int Count; public DateTime Dirty = DateTime.MaxValue, Ended; public double Took; public FileSystemWatcher W;
            public readonly Dictionary<string, Rectangle> Hits = new Dictionary<string, Rectangle>(StringComparer.OrdinalIgnoreCase);
        }
        sealed class Said { public string Text = ""; }
        static readonly ConditionalWeakTable<object, State> states = new ConditionalWeakTable<object, State>();
        static readonly ConditionalWeakTable<object, Said> said = new ConditionalWeakTable<object, Said>();
        sealed class Btn { public Live.Rows R; public Control Bar, Columns; public Button B, T, M, S; public string Sign = "", Seen = ""; public Font BarFont, Font; public bool Wait, Icon; }
        static readonly List<Btn> buttons = new List<Btn>(); static Timer timer; static int bad; static bool ready;
        public static bool Enabled { get { return ready && Prefs.On("deep"); } }

        // 서류표 단추와 아래 글도 여기서 같이 돌본다
        public static void Install()
        {
            if (!Prefs.On("deep") && !Prefs.On("doctable") && !Prefs.On("panetools") && !Prefs.On("headroom")) return;
            if (Prefs.On("deep")) View.Try("속까지 붙여넣기", () =>
            {
                var theirs = Live.Kind("FileRows").GetMethod("Paste", View.All, null, Type.EmptyTypes, null); if (theirs == null || theirs.ReturnType != typeof(void)) throw new MissingMethodException("FileRows", "Paste");
                SafeUnzip.Detour.Put(theirs, typeof(Deep).GetMethod("Paste", View.All)); ready = true;
            });
            Live.RowsCame += r => View.Try("속까지", () => { states.Add(r.Box, new State { R = r }); new Watch(r); Draw(r); Menu(r); Foot(r); r.List.ColumnClick += (s, e) => Clicked(r); r.Box.Disposed += (s, e) => End(Of(r)); }); Live.RowsCame += r => { if (View.Installing) Soon(r); else View.Try("찾기 줄 단추", () => Attach(r)); };
            Live.PaneCame += pane => { ((TabControl)View.Get(pane, "Tabs")).SelectedIndexChanged += (s, e) => { if (View.Main.IsHandleCreated) View.Main.BeginInvoke((Action)(() => View.Try("찾기 줄", Look))); }; ((Control)View.Get(pane, "SortButton")).TextChanged += (s, e) => View.Try("정렬 글자", () => { foreach (var b in buttons.Where(x => Now(x) && x.R.Pane == pane).ToList()) Face(b); }); };
            timer = new Timer { Interval = 300 }; timer.Tick += (s, e) => { try { Look(); bad = 0; } catch (Exception x) { if (++bad == 20) { timer.Stop(); View.Log("속까지: " + x); } } }; timer.Start();
        }
        static State Of(Live.Rows r) { State s; return r != null && states.TryGetValue(r.Box, out s) ? s : null; }
        static State At(Control pane) { var h = Live.Current(pane); var box = h == null ? null : View.Get(h, "fileRows"); State s; return box != null && states.TryGetValue(box, out s) ? s : null; }
        public static bool Is(Live.Rows r) { var s = Of(r); return s != null && s.On; }
        static string Here(State s) { return View.Get(s.R.Box, "currentFolder") as string; }
        public static bool Comparing() { try { var c = View.Get(View.Main, "compareBar"); return c != null && (bool)View.Get(c, "Active"); } catch (MissingMemberException) { return false; } }

        // ── '이름 찾기' 줄의 단추 ──
        // 칸 머리(주소 줄)에 다 있으면 좁은 칸에서 주소가 한두 글자만 남는다 → 목록을 다루는 단추는 거의 비어 있던 '이름 찾기' 줄로 내리고, 머리에는 이동·주소·☆·+ 탭만 둔다.
        // 단추는 목록마다 따로 만든다: 하나를 옮겨 다니면 탭을 닫을 때 같이 버려진다. 본체의 정렬 단추(SortButton)는 숨은 자리에 두고 글자와 메뉴만 빌린다. headroom=0 이면 정렬은 머리에 그대로
        static Button Make(Live.Rows r, string text, string tip, Action click)
        {
            var b = (Button)Activator.CreateInstance(Live.Kind("RoundedButton"), true); b.Text = text; b.AccessibleName = tip.Split('\n')[0]; b.Font = Theme.Ui(9f, FontStyle.Regular); b.TabStop = false; b.Dock = DockStyle.Right; b.Visible = false; Tone(b, false);
            b.Click += (s, e) => View.Try(text, () => { View.Call(View.Main, "SetActive", r.Pane, true); click(); }); var tips = (ToolTip)View.Get(View.Main, "Tip"); tips.SetToolTip(b, tip); b.Disposed += (s, e) => { try { tips.SetToolTip(b, null); } catch (Exception) { } }; return b;
        }
        static void Tone(Button b, bool on)
        {
            var kind = b.GetType().GetProperty("Kind", View.All); object want = Enum.Parse(kind.PropertyType, on ? "On" : "Quiet"); if (!kind.GetValue(b, null).Equals(want)) { kind.SetValue(b, want, null); b.Invalidate(); }
        }
        // 켤 때는 칸마다 단추 창을 만드느라 멈칫한다 → 첫 그림이 나온 뒤(타이머는 그리기보다 나중) 하나씩 만든다
        static void Soon(Live.Rows r)
        {
            waiting.Enqueue(r); if (soon != null) return; soon = new Timer { Interval = 10 };
            soon.Tick += (s, e) => { if (waiting.Count > 0) { var n = waiting.Dequeue(); if (!n.Box.IsDisposed) View.Try("찾기 줄 단추", () => Attach(n)); } if (waiting.Count == 0) { soon.Dispose(); soon = null; } }; soon.Start();
        }
        static readonly Queue<Live.Rows> waiting = new Queue<Live.Rows>(); static Timer soon;
        static void Attach(Live.Rows r)
        {
            var bar = (Control)View.Get(r.Box, "filterBar"); var b = new Btn { R = r, Bar = bar, Columns = (Control)View.Get(r.Box, "columnSettings") };
            b.S = Make(r, "정렬", "정렬 순서를 바꿔요", () => { var m = (ContextMenuStrip)View.Call(r.Pane, "BuildSortMenu"); PickClose.Guard(m); m.Closed += (s, e) => View.Main.BeginInvoke((Action)m.Dispose); Menus.Last = m; m.Show(b.S, new Point(0, b.S.Height + 2)); });
            b.M = Make(r, "기능", "편한 기능 모음: 속까지 펼쳐 보기 · 옆 폴더로 넘기기 · 서류표 · 서식\n누르면 하나씩 설명과 함께 나와요", () => PaneTools.Open(r.Pane, b.M));
            b.B = Make(r, "속까지", "속까지 펼쳐 보기: 안쪽 폴더에 든 파일까지 한 목록에 날짜순으로 보여 줘요\n파일은 옮기지 않아요 · 다시 누르면 원래대로", () => Press(r.Pane));
            b.T = Make(r, "서류표", "서류표: 이 폴더 아래 폴더마다 착공계·준공계 같은 서류가 있는지 표로 보여 줘요\n볼 서류는 직접 정해요 · 다시 누르면 원래대로", () => DocTable.Toggle(r));
            bar.SuspendLayout(); foreach (var x in new[] { b.S, b.M, b.B, b.T }) { bar.Controls.Add(x); bar.Controls.SetChildIndex(x, bar.Controls.GetChildIndex(b.Columns)); } bar.ResumeLayout(true);
            buttons.Add(b); r.Box.Disposed += (s, e) => buttons.Remove(b); bar.Resize += (s, e) => { if (b.Wait || !bar.IsHandleCreated) return; b.Wait = true; bar.BeginInvoke((Action)(() => { b.Wait = false; View.Try("찾기 줄 자리", () => Face(b)); })); }; Face(b);      // 줄이 자리를 잡는 도중에 너비를 바꾸면 그 줄은 다시 안 재서 단추가 겹친다
        }
        static bool Now(Btn b) { return !b.R.Box.IsDisposed && b.R.Box.Visible && b.R.Pane != null && Live.Current(b.R.Pane) == b.R.Host; }
        static void Face(Btn b)
        {
            if (!Now(b)) return; var s = Of(b.R); if (s == null) return; string here = Here(s); bool real = here != null && !here.StartsWith("::"), table = real && DocTable.Enabled && Hubs.Is(here), shown = table && DocTable.Showing(b.R);
            var sort = (Control)View.Get(b.R.Pane, "SortButton"); var tips = (ToolTip)View.Get(View.Main, "Tip"); string tip = tips.GetToolTip(sort), order = sort.Text, tools = "기능", list = "서류표", deep = s.On && s.Busy && s.Files == null ? "멈추기" : "속까지"; if (tip.Length > 0 && tips.GetToolTip(b.S) != tip) tips.SetToolTip(b.S, tip);
            if (order == NoOrder && b.S.Text != "정렬" && (bool)View.Get(b.R.Host, "CanSortRows")) order = b.S.Text;      // 탭을 바꾸는 순간 본체 글자가 잠깐 비어도 단추 너비가 들썩이지 않게
            bool own = Prefs.On("headroom"), m = real && PaneTools.Enabled, d = real && Enabled && !shown, icon = false;
            string seen = string.Join("|", new object[] { order, deep, s.On, own, m, d, table, shown, b.Bar.Visible, b.Bar.ClientSize.Width, b.Bar.Padding.Horizontal, b.Columns.Visible, b.Columns.Width }); var bf = b.Bar.Font; var mf = b.M.Font;
            if (seen == b.Seen && bf == b.BarFont && mf == b.Font) return; float k = Dress.K(b.Bar);      // 0.3초마다 불리는데 바뀐 것이 없으면 글자 너비·글꼴 높이를 다시 재지 않는다(가만히 있을 때 CPU의 가장 큰 몫이었음)
            Func<string, int> wide = t => TextRenderer.MeasureText(t, b.M.Font).Width + (int)(14 * k); int one = (int)(30 * k), bare = (int)(24 * k);
            int room = b.Bar.ClientSize.Width - b.Bar.Padding.Horizontal - (b.Columns.Visible ? b.Columns.Width : 0) - (int)(150 * k); Func<bool> over = () => (own ? icon ? one : wide(order) : 0) + (m ? tools == "▾" ? bare : wide(tools) : 0) + (d ? wide(deep) : 0) + (table ? wide(list) : 0) > room;
            if (over() && d && !s.On && m) d = false; if (over()) tools = "▾"; if (over()) icon = true; if (over()) list = "표";      // 좁아지면 [기능] 안에도 있는 [속까지]부터 접는다
            b.Bar.SuspendLayout(); try { Put(b.S, own && !shown, false, order, icon ? one : wide(order)); if (b.Icon != icon) { b.Icon = icon; var kind = b.S.GetType(); kind.GetProperty("Icon", View.All).SetValue(b.S, icon ? "sort" : "", null); kind.GetProperty("IconOnly", View.All).SetValue(b.S, icon, null); b.S.Invalidate(); }
            Put(b.M, m, false, tools, tools == "▾" ? bare : wide(tools)); Put(b.B, d, s.On, deep, wide(deep)); Put(b.T, table, shown, list, wide(list)); } finally { b.Bar.ResumeLayout(true); } string sign = b.Bar.Width + "," + b.Columns.Width + b.Columns.Visible + string.Join(",", new[] { b.S, b.M, b.B, b.T }.Select(x => x.Visible ? x.Width : 0)); if (sign != b.Sign) { b.Sign = sign; b.Bar.PerformLayout(); } b.Seen = seen; b.BarFont = bf; b.Font = mf;
        }
        static void Put(Button b, bool show, bool on, string text, int w) { if (b.Text != text) b.Text = text; if (b.Width != w) b.Width = w; if (b.Visible != show) b.Visible = show; Tone(b, on); }

        // 본체 정렬 단추의 자리: 우리 줄이 보이면 숨은 곳, 내 PC·윈도우 보기처럼 그 줄이 없으면 원래 자리
        sealed class Seat { public Panel Park; public int At; }
        static readonly ConditionalWeakTable<object, Seat> seats = new ConditionalWeakTable<object, Seat>();
        static string NoOrder { get { return (string)View.Call(Live.Kind("L"), "T", "정렬"); } }      // 기준이 안 적힌 정렬 단추의 글자(영어 화면에서는 영어)
        static void Move(Control pane)
        {
            if (!pane.Visible) return;
            var sort = (Control)View.Get(pane, "SortButton"); var bar = (Control)View.Get(pane, "paneBar"); bool away = Prefs.On("headroom") && buttons.Any(b => Now(b) && b.R.Pane == pane); Seat seat;
            if (!seats.TryGetValue(pane, out seat)) { if (!away) return; seat = new Seat { Park = new Panel { Visible = false, Size = new Size(80, 28) }, At = bar.Controls.GetChildIndex(sort) }; seats.Add(pane, seat); pane.Controls.Add(seat.Park); }
            if (away && sort.Text == NoOrder && (bool)View.Get(Live.Current(pane), "CanSortRows")) View.Call(pane, "RefreshSortButton");      // 되살리거나 옮겨 온 탭은 폴더가 늦게 열려 기준이 안 적힌 채 남는다
            if (away == (sort.Parent == seat.Park)) return; bar.SuspendLayout(); if (away) seat.Park.Controls.Add(sort); else { bar.Controls.Add(sort); bar.Controls.SetChildIndex(sort, seat.At); View.Call(pane, "FitBar"); } bar.ResumeLayout(true);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        public static string TestPress(string arg) { var q = arg.Split('|'); var pane = Probe.PaneAt(int.Parse(q[0])); var b = buttons.First(x => Now(x) && x.R.Pane == pane); var c = q[1] == "정렬" ? b.S : q[1] == "기능" ? b.M : q[1] == "속까지" ? b.B : b.T; var at = c.PointToScreen(new Point(c.Width / 2, c.Height / 2)); var under = Control.FromHandle(WindowFromPoint(at)); var plus = (Control)View.Get(pane, "addTabButton"); var p2 = Control.FromHandle(WindowFromPoint(plus.PointToScreen(new Point(plus.Width / 2, plus.Height / 2)))); View.Main.BeginInvoke((Action)c.PerformClick); return "[+ 탭] 자리의 창=" + (p2 == null ? "없음" : p2.GetType().Name) + " " + "보임=" + c.Visible + " 켜짐=" + c.Enabled + " 화면 자리=" + at + " 그 자리의 창=" + (under == null ? "없음" : under.GetType().Name + "/" + under.Text) + " 화면=" + Screen.PrimaryScreen.Bounds; }
        public static string TestRow(int n)
        {
            var pane = Probe.PaneAt(n); var bar = (Control)View.Get(pane, "paneBar"); var b = buttons.FirstOrDefault(x => Now(x) && x.R.Pane == pane); Func<Control, string> say = c => string.Join(" ", c.Controls.Cast<Control>().Where(x => x.Visible && x.Width > 5).OrderBy(x => x.Left).Select(x => (x.Text.Length > 0 ? x.Text : x.GetType().Name) + "(" + x.Left + "~" + x.Right + ")").ToArray());
            var so = (Control)View.Get(pane, "SortButton"); return "칸 폭 " + pane.Width + " 정렬[" + so.Text + " 보임=" + so.Visible + " " + so.Bounds + " 부모=" + (so.Parent == bar ? "머리" : "숨은 곳") + " 단계=" + View.Get(pane, "BarLevel") + "]" + "\r\n   머리: " + say(bar) + "\r\n   찾기: " + (b == null ? "없음" : say(b.Bar));
        }
        internal static void Press(Control pane)
        {
            var s = At(pane); if (s == null) return; if (s.On && s.Busy && s.Files == null) { s.Cancel = true; return; } if (s.On) Off(s, true); else Start(s);
        }

        // ── 켜기·끄기 ──
        static void Start(State s)
        {
            string f = Here(s); if (!Enabled || f == null || f.StartsWith("::")) return; if (Comparing()) { Neighbor.Say(s.R.Host, "두 칸 비교를 끄면 속까지 펼칠 수 있어요"); return; }
            DocTable.Hide(s.R); s.On = true; s.Folder = f; s.Files = null; s.Got = null; s.Field = 1; s.Desc = true; Remember(s); s.CanDrop = s.R.List.AllowDrop; s.R.List.AllowDrop = false; Scan(s); Look();
        }
        static void End(State s)
        {
            if (s == null) return; s.On = false; s.Cancel = true; s.Run++; s.Busy = false; s.Files = null; s.Set = null; s.Meta = null; s.Hits.Clear(); s.Dirty = DateTime.MaxValue; var w = s.W; s.W = null; if (w != null) ThreadPool.QueueUserWorkItem(_ => { try { w.Dispose(); } catch (Exception) { } });
        }
        public static void Off(Live.Rows r) { var s = Of(r); if (s != null && s.On) Off(s, false); }
        static void Off(State s, bool reload)
        {
            End(s); if (s.R.Box.IsDisposed) return; s.R.List.AllowDrop = s.CanDrop; if (reload) View.Call(s.R.Host, "RefreshView"); View.Call(s.R.Pane, "RefreshSortButton"); Look();
        }

        // ── 뒤에서 읽기 ──
        static void Scan(State s)
        {
            int run = ++s.Run; string root = s.Folder; s.Busy = true; s.Cancel = false; s.Count = 0; s.Dirty = DateTime.MaxValue; var clock = System.Diagnostics.Stopwatch.StartNew();
            new Thread(() =>
            {
                Walker.Got got = null; System.Collections.IDictionary meta = null; try { got = Walker.Files(root, Limit, () => s.Cancel || s.Run != run, n => s.Count = n); meta = Metas(got.Files); } catch (Exception e) { View.Log("속까지 읽기: " + e); }
                try { View.Main.BeginInvoke((Action)(() => View.Try("속까지", () => Came(s, run, got, meta, clock.Elapsed.TotalSeconds)))); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "KanKanView.deep" }.Start();
        }
        // 줄 세우기에 쓰는 값(날짜·크기 글자)을 뒤에서 미리 만든다. 안 그러면 비교할 때마다 새로 만들어 화면이 멈칫한다
        static readonly Type MetaKind = Live.Kind("FileRows").GetNestedType("EntryMeta", View.All), MetaMap = typeof(Dictionary<,>).MakeGenericType(typeof(FileSystemInfo), MetaKind);
        static System.Collections.IDictionary Metas(List<FileSystemInfo> files)
        {
            var make = MetaKind.GetConstructor(View.All, null, new[] { typeof(FileSystemInfo) }, null); var all = (System.Collections.IDictionary)Activator.CreateInstance(MetaMap); foreach (var f in files) all[f] = make.Invoke(new object[] { f }); return all;
        }
        static void Came(State s, int run, Walker.Got got, System.Collections.IDictionary meta, double took)
        {
            if (!s.On || s.Run != run || s.R.Box.IsDisposed) return; if (!Hubs.Same(Here(s), s.Folder)) { Off(s, false); return; }      // 읽는 사이 다른 폴더로 갔음
            if (s.R.List.LabelEdit) { var t = new Timer { Interval = 300 }; t.Tick += (a, b) => { t.Dispose(); View.Try("속까지", () => Came(s, run, got, meta, took)); }; t.Start(); return; }      // 이름을 고치는 중이면 기다린다
            s.Busy = false; s.Took = took; s.Ended = DateTime.Now; bool first = s.Files == null;
            if (got == null || first && got.Files.Count == 0) { bool part = got == null || !got.Whole; Off(s, true); Neighbor.Say(s.R.Host, part ? "안쪽 폴더를 다 읽지 못했어요" : "안쪽 폴더에도 파일이 없어요"); return; }
            if (!first && Same(s.Files, got.Files)) { s.Got = got; Recount(s.R); return; }
            s.Files = got.Files; s.Got = got; s.Meta = meta; s.Set = new HashSet<FileSystemInfo>(got.Files); s.Hits.Clear(); if (first) Listen(s);
            var box = s.R.Box; var sel = View.Call(box, "SelectedPaths"); object view = first ? Activator.CreateInstance(Live.Kind("TabViewState"), View.All | BindingFlags.CreateInstance, null, new object[] { null, sel, 0 }, null) : View.Call(box, "CaptureTabView");
            Order(s); Heads(s); View.Set(box, "entries", Sorted(s)); View.Set(box, "renderedEntries", null); View.Call(box, "RenderRows", sel, view); if (first && ((string[])sel).Length == 0 && s.R.List.Items.Count > 0) s.R.List.EnsureVisible(0); Look();
        }
        static bool Same(List<FileSystemInfo> a, List<FileSystemInfo> b)
        {
            if (a.Count != b.Count) return false; var by = new Dictionary<string, FileSystemInfo>(StringComparer.OrdinalIgnoreCase); foreach (var f in a) by[f.FullName] = f;
            foreach (var f in b) { FileSystemInfo o; if (!by.TryGetValue(f.FullName, out o) || o.LastWriteTimeUtc != f.LastWriteTimeUtc || ((FileInfo)o).Length != ((FileInfo)f).Length) return false; } return true;
        }
        // 안쪽에서 파일이 생기거나 바뀌면 조금 뒤 다시 읽는다. 지켜보기가 안 되는 곳(일부 공유 폴더)은 새로 고침으로
        static void Listen(State s)
        {
            int run = s.Run; string root = s.Folder;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                FileSystemWatcher w = null; Action touch = () => { try { View.Main.BeginInvoke((Action)(() => { if (s.On && s.W == w) s.Dirty = DateTime.Now; })); } catch (InvalidOperationException) { } }; int last = 0;
                Action calm = () => { int now = Environment.TickCount; if (unchecked(now - last) < 200 && last != 0) return; last = now; touch(); };
                try { w = new FileSystemWatcher(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size }; w.Created += (a, b) => calm(); w.Deleted += (a, b) => calm(); w.Renamed += (a, b) => calm(); w.Changed += (a, b) => calm(); w.Error += (a, b) => calm(); w.EnableRaisingEvents = true; }
                catch (Exception) { if (w != null) w.Dispose(); return; }
                try { View.Main.BeginInvoke((Action)(() => { if (s.On && Hubs.Same(s.Folder, root) && s.W == null) s.W = w; else w.Dispose(); })); } catch (InvalidOperationException) { w.Dispose(); }
            });
        }

        // ── 순서: 켤 때는 날짜(최근 것 먼저). 제목을 누르거나 정렬을 바꾸면 그 순서로 ──
        static object PaneOrder(State s) { return View.Call(s.R.Pane, "ShownOrder", s.Folder); }
        static void Remember(State s) { var o = PaneOrder(s); s.WasField = (int)View.Get(o, "Field"); s.WasDesc = (bool)View.Get(o, "Descending"); }
        static void Adopt(State s) { int f = s.WasField; bool d = s.WasDesc; Remember(s); if (f != s.WasField || d != s.WasDesc) { s.Field = s.WasField; s.Desc = s.WasDesc; } }
        static void Order(State s) { View.Set(s.R.Box, "sortColumn", s.Field); View.Set(s.R.Box, "descending", s.Desc); }
        static List<FileSystemInfo> Sorted(State s)
        {
            if (s.Meta != null) { var all = (System.Collections.IDictionary)Activator.CreateInstance(MetaMap, View.Get(s.R.Box, "entryMeta")); foreach (System.Collections.DictionaryEntry m in s.Meta) all[m.Key] = m.Value; View.Set(s.R.Box, "entryMeta", all); }      // 새로 만들어 바꿔 끼운다(본체가 뒤에서 쓰는 중일 수 있어 고치지 않음)
            var by = (Comparison<FileSystemInfo>)Delegate.CreateDelegate(typeof(Comparison<FileSystemInfo>), s.R.Box, s.R.Box.GetType().GetMethod("Compare", View.All)); var l = new List<FileSystemInfo>(s.Files); l.Sort(by); return l;
        }
        static void Heads(State s)
        {
            var box = s.R.Box; var cols = (int[])View.Get(box, "detailColumns"); bool was = (bool)View.Get(box, "fittingColumns"); View.Set(box, "fittingColumns", true);
            try { for (int i = 0; i < cols.Length && i < s.R.List.Columns.Count; i++) { string t = (string)View.Call(box, "Heading", cols[i]); if (s.R.List.Columns[i].Text != t) s.R.List.Columns[i].Text = t; } } finally { View.Set(box, "fittingColumns", was); }
        }
        static void Clicked(Live.Rows r)
        {
            var s = Of(r); if (s == null || !s.On || s.Files == null) return; s.Field = (int)View.Get(r.Box, "sortColumn"); s.Desc = (bool)View.Get(r.Box, "descending"); Remember(s); Recount(r);
        }

        // ── 채우기 직전 갈아끼우기 ──
        sealed class Watch : NativeWindow
        {
            readonly Live.Rows R; public Watch(Live.Rows r) { R = r; var l = r.List; l.HandleCreated += (s, e) => AssignHandle(l.Handle); l.HandleDestroyed += (s, e) => ReleaseHandle(); if (l.IsHandleCreated) AssignHandle(l.Handle); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x201 || m.Msg == 0x202 || m.Msg == 0x203)
                {
                    string hit = null; try { long p = m.LParam.ToInt64(); hit = Hit(R, new Point((short)(p & 0xFFFF), (short)((p >> 16) & 0xFFFF))); } catch (Exception) { }
                    if (hit != null) { if (m.Msg == 0x202) View.Try("안쪽 폴더 열기", () => Side.Show(R.Pane, Path.GetDirectoryName(hit), hit)); return; }
                }
                base.WndProc(ref m); if (m.Msg == 0xB && m.WParam == IntPtr.Zero) try { Swap(R); } catch (Exception e) { View.Log("속까지 끔: " + e); End(Of(R)); }
            }
        }
        static void Swap(Live.Rows r)
        {
            var box = r.Box; var fe = View.Get(box, "fillEntries") as List<FileSystemInfo>; if (fe == null || (int)View.Get(box, "fillIndex") != 0) return;
            var s = Of(r); var now = (List<FileSystemInfo>)View.Get(box, "entries"); bool ours = s != null && s.On && s.Set != null && (now.Count > 0 ? s.Set.Contains(now[0]) : s.Files.Count == 0); if (!ours) DocTable.Reloaded(r);
            if (s == null || !s.On || !Hubs.Same(Here(s), s.Folder)) return;
            if (!ours && View.Get(box, "renameAfter") != null && DateTime.Now <= (DateTime)View.Get(box, "renameAfterUntil"))
            {       // 방금 새 폴더·새 파일을 만들었음: 펼친 목록에는 폴더가 안 보여 이름을 못 적으므로 끈다
                End(s); r.List.AllowDrop = s.CanDrop; r.List.BeginInvoke((Action)(() => View.Try("속까지", () => { View.Call(r.Pane, "RefreshSortButton"); Look(); }))); return;
            }
            if (s.Files == null) return;
            if (!ours)
            {       // 칸칸이 폴더를 다시 읽었음: 펼친 목록은 그대로 두고 뒤에서 다시 읽는다
                Adopt(s); Order(s); now = Sorted(s); View.Set(box, "entries", now); s.Dirty = DateTime.Now; r.List.BeginInvoke((Action)(() => View.Try("속까지 제목", () => { if (s.On) Heads(s); })));
            }
            string q = r.Filter.Text.Trim(); var list = q.Length == 0 ? new List<FileSystemInfo>(now) : now.Where(f => f.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            View.Set(box, "fillEntries", list); View.Set(box, "renderedEntries", list); View.Set(box, "countText", Words(r)); said.GetOrCreateValue(box).Text = Words(r);
        }

        // ── 아래 글 ──
        static string Words(Live.Rows r)
        {
            string t = DocTable.Words(r); if (t != null) return t; var s = Of(r); if (s == null || !s.On || s.Got == null || s.Files == null || !Hubs.Same(Here(s), s.Folder)) return null; var g = s.Got;
            string q = r.Filter.Text.Trim(), by = s.Field == 0 ? "이름순" : s.Field == 1 ? "날짜순" : s.Field == 2 ? "종류순" : s.Field == 3 ? "크기순" : ""; int hit = q.Length == 0 ? 0 : s.Files.Count(f => f.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0);
            return "폴더 " + g.Folders.ToString("N0") + "개 속 파일 " + s.Files.Count.ToString("N0") + "개" + (q.Length > 0 ? " 중 " + hit.ToString("N0") + "개" : "") + (by.Length > 0 ? " · " + by : "")
                + (g.Cut ? " · 너무 많아 " + Limit.ToString("N0") + "개까지만 읽었어요" : g.Stopped ? " · 멈춰서 일부만 보여요" : "") + (g.Denied > 0 ? " · 못 읽은 폴더 " + g.Denied + "개" : "");
        }
        static void Foot(Live.Rows r) { ((Control)View.Get(r.Box, "hint")).TextChanged += (s, e) => { try { if (!r.Box.IsDisposed) Recount(r); } catch (Exception x) { View.Log("속까지 글: " + x.Message); } }; }
        public static void Recount(Live.Rows r)
        {
            string want = Words(r); var last = said.GetOrCreateValue(r.Box); if (want == null) { last.Text = ""; return; }
            var hint = (Control)View.Get(r.Box, "hint"); string count = View.Get(r.Box, "countText") as string ?? ""; if (last.Text == want && count.StartsWith(want)) return;
            string head = count.Length > 0 && hint.Text.EndsWith(count) ? hint.Text.Substring(0, hint.Text.Length - count.Length) : hint.Text.StartsWith("속까지 읽는 중") ? "" : null; last.Text = want; View.Set(r.Box, "countText", want); if (head != null) hint.Text = head + want;
        }

        static void Look()
        {
            foreach (var r in Live.All.ToList())
            {
                var s = Of(r); if (s == null || !s.On) continue; if (!Hubs.Same(Here(s), s.Folder)) { Off(s, false); continue; } if (!Enabled || Comparing()) { Off(s, true); continue; } if (!r.Box.Visible) continue;
                if (s.Files == null) { ((Control)View.Get(r.Box, "hint")).Text = "속까지 읽는 중… " + s.Count.ToString("N0") + "개"; continue; }
                int f = s.Field; bool d = s.Desc; Adopt(s); if (f != s.Field || d != s.Desc) Recount(r);
                if (!s.Busy && s.Dirty != DateTime.MaxValue && (DateTime.Now - s.Dirty).TotalMilliseconds > 800 && (DateTime.Now - s.Ended).TotalSeconds > Math.Max(2, s.Took * 5)) Scan(s);
                if (Live.Current(r.Pane) == r.Host) { var sort = (Control)View.Get(r.Pane, "SortButton"); string t = (string)View.Call(Live.Kind("SortText"), "Button", Activator.CreateInstance(Live.Kind("ListOrder"), View.All | BindingFlags.CreateInstance, null, new object[] { s.Field, s.Desc }, null)); if (sort.Text != t) sort.Text = t; }
            }
            DocTable.Look(); foreach (var b in buttons.ToList()) Face(b); foreach (var p in Live.Panes.ToList()) Move(p);
        }

        // ── 줄마다 안쪽 폴더 이름 ──
        static string Inner(State s, string path)
        {
            string d = Path.GetDirectoryName(path), root = s.Folder.TrimEnd('\\'); return d == null || d.Length <= root.Length + 1 || !d.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? "" : d.Substring(root.Length + 1).Replace("\\", " › ");
        }
        static int Wide(State s, string path, int cell, Font font) { string t = Inner(s, path); if (t.Length == 0) return 0; int w = Math.Min(TextRenderer.MeasureText(t, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + 4, Math.Min((int)(cell * 0.38), cell - 150 - FormCopy.BadgeWidth(path, font))); return w < 24 ? 0 : w; }      // 파일 이름 자리를 먼저 남긴다
        public static int BadgeWidth(Live.Rows r, string path, int cell, Font font) { var s = Of(r); if (s == null || !s.On || s.Files == null || path == null) return 0; int w = Wide(s, path, cell, font); return w == 0 ? 0 : w + 10; }
        static string Hit(Live.Rows r, Point at)
        {
            var s = Of(r); if (s == null || !s.On || s.Files == null) return null; var it = r.List.GetItemAt(8, at.Y); string p = it == null ? null : it.Tag as string; Rectangle rc; return p != null && s.Hits.TryGetValue(p, out rc) && rc.Contains(at.X, rc.Top) ? p : null;
        }
        static void Draw(Live.Rows r)
        {
            var list = r.List; var key = typeof(ListView).GetFields(View.All).FirstOrDefault(x => x.IsStatic && x.Name.Replace("_", "").ToUpperInvariant() == "EVENTDRAWSUBITEM"); if (key == null) return;
            var events = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component).GetProperty("Events", View.All).GetValue(list, null); object k = key.GetValue(null); var all = events[k] as DrawListViewSubItemEventHandler; if (all == null) return;
            var parts = all.GetInvocationList(); var body = (DrawListViewSubItemEventHandler)parts[0]; Delegate chain = (DrawListViewSubItemEventHandler)((s, e) => { body(s, e); try { Paint(r, e); } catch (Exception) { } });
            foreach (var p in parts.Skip(1)) chain = Delegate.Combine(chain, p); events[k] = chain;
        }
        static void Paint(Live.Rows r, DrawListViewSubItemEventArgs e)
        {
            var s = Of(r); if (s == null || !s.On || s.Files == null || r.List.View != System.Windows.Forms.View.Details) return; string path = e.Item.Tag as string; int[] cols = (int[])View.Get(r.Box, "detailColumns"); if (path == null || e.ColumnIndex >= cols.Length || cols[e.ColumnIndex] != 0) return;
            var font = r.List.Font; int w = Wide(s, path, e.Bounds.Width, font), x = e.Bounds.Right - 42 - FormCopy.BadgeWidth(path, font) - w; if (w == 0 || x < e.Bounds.Left + 60) { s.Hits.Remove(path); return; }
            var box = new Rectangle(x, e.Bounds.Top, w, e.Bounds.Height); s.Hits[path] = box; Color back = e.Item.Selected ? Theme.Mix(r.List.BackColor, Theme.Accent, 0.25) : r.List.BackColor;
            TextRenderer.DrawText(e.Graphics, Inner(s, path), font, box, Strip.Ink(Theme.Muted, back), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        // ── 오른쪽 단추 메뉴(좁은 칸에서도 켤 수 있게) ──
        static void Menu(Live.Rows r)
        {
            var menu = r.List.ContextMenuStrip; if (menu == null) return; var deep = new ToolStripMenuItem("속까지 펼쳐 보기") { Visible = false }; var paste = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Name == (string)View.Call(Live.Kind("L"), "T", "붙여넣기") || i.Text.StartsWith("붙여넣기"));
            deep.Click += (s, e) => View.Try("속까지", () => { var t = Of(r); if (t.On) Off(t, true); else Start(t); }); menu.Items.Add(deep);
            menu.Opening += (s, e) => { try { var t = Of(r); string f = Here(t); deep.Visible = Enabled && f != null && !f.StartsWith("::"); deep.Text = t.On ? "속까지 펼치기 끄기" : "속까지 펼쳐 보기 (안쪽 폴더 파일까지)"; if (t.On && paste != null) paste.Enabled = false; } catch (Exception) { deep.Visible = false; } };
        }

        // ── 붙여넣기: 본체 FileRows.Paste 대신. 펼친 동안만 막고 나머지는 본체와 같다 ──
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Paste(object self)
        {
            State s; if (states.TryGetValue(self, out s) && s.On) { View.Try("붙여넣기", () => Neighbor.Say(s.R.Host, "속까지 펼친 동안에는 붙여넣을 수 없어요 · [속까지]를 끄고 붙여 주세요")); return; }
            IDataObject data; try { data = Clipboard.GetDataObject(); } catch (System.Runtime.InteropServices.ExternalException) { return; }
            if (Put(self, data)) try { Clipboard.Clear(); } catch (System.Runtime.InteropServices.ExternalException) { }
        }
        // 옮기기였고 끝났으면 true(잘라낸 것을 비운다)
        static bool Put(object self, IDataObject data)
        {
            string folder = View.Get(self, "currentFolder") as string; if (folder == null) return false;
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return false; var files = data.GetData(DataFormats.FileDrop) as string[]; bool cut = false; var effect = data.GetData("Preferred DropEffect") as MemoryStream;
            if (effect != null && effect.Length >= 4) { var b = new byte[4]; effect.Position = 0; effect.Read(b, 0, 4); int v = BitConverter.ToInt32(b, 0); cut = (v & 2) != 0 && (v & 1) == 0; }
            var ops = Live.Kind("FileOps"); if (!(bool)View.Call(ops, "Run", ((Control)self).FindForm(), View.Get(ops, cut ? "Move" : "Copy"), files, folder, false, false) || !cut) return false;
            View.Call(self.GetType(), "SetCut", new object[] { null }); return true;
        }

        // 시험: deep on 칸 | deep off 칸 | deep state 칸 | deep hit 칸 이름 | deep paste 칸 | deep limit
        public static string Test(string arg)
        {
            var w = arg.Split(new[] { ' ' }, 3); var pane = Probe.PaneAt(int.Parse(w[1])); var s = At(pane); var b = buttons.First(x => Now(x) && x.R.Pane == pane);
            if (w[0] == "on" || w[0] == "off") { if (s.On != (w[0] == "on")) Press(pane); return arg; } if (w[0] == "press") { Press(pane); return arg; }
            if (w[0] == "put" || w[0] == "move") { var o = new DataObject(); o.SetData(DataFormats.FileDrop, w[2].Split('*')); o.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(w[0] == "put" ? 5 : 2))); return arg + " → " + Put(s.R.Box, o); }      // 클립보드는 안 건드림
            if (w[0] == "tabto") { View.Call(Probe.PaneAt(int.Parse(w[2])), "MoveTabHere", ((TabControl)View.Get(pane, "Tabs")).SelectedTab, 0); return arg; } if (w[0] == "cmp") { View.Call(View.Main, "ToggleCompare"); return arg + " 비교=" + Comparing(); } if (w[0] == "new") { string h = Here(s); Func<string> mk = () => (string)View.Call(Live.Kind("QuickFileActions"), "NewEntry", h, 2); View.Call(s.R.Box, "MakeNew", mk); return arg; } if (w[0] == "sort") { var k = System.Diagnostics.Stopwatch.StartNew(); Sorted(s); return arg + " " + k.ElapsedMilliseconds + "ms"; }
            if (w[0] == "paste") { View.Call(s.R.Box, "Paste"); return arg; }
            if (w[0] == "hit") { var h = s.Hits.First(x => x.Key.EndsWith(w[2])); return w[2] + " " + h.Value + " → " + Hit(s.R, new Point(h.Value.X + 3, h.Value.Y + 3)) + Click(s, h.Key); }
            return "칸" + w[1] + " 켬=" + s.On + " 읽는중=" + s.Busy + " 단추=" + (b.B.Visible ? b.B.Text : "-") + "/" + (b.T.Visible ? b.T.Text : "-") + " 정렬=" + ((Control)View.Get(pane, "SortButton")).Text + " 놓기=" + s.R.List.AllowDrop + " 줄=" + string.Join(", ", s.R.List.Items.Cast<ListViewItem>().Take(6).Select(i => (s.On && s.Files != null ? Inner(s, (string)i.Tag) + "/" : "") + i.Text).ToArray()) + " (" + s.R.List.Items.Count + ") 아래=" + ((Control)View.Get(s.R.Box, "hint")).Text;
        }
        static string Click(State s, string path) { Side.Show(s.R.Pane, Path.GetDirectoryName(path), path); return ""; }
    }
}
