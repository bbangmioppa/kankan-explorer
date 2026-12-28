// 후보 (item 1013 · F): 똑똑한 아래 단추 줄. 아래 기능 줄(kkplusFuncBar)을 그 자리에서 바꿔, 고른 것이 없을 때·1개·여러 개일 때 단추가 달라진다.
//   켜고 끄기: funcbar (그대로) · 옛 고정 여섯 단추로 되돌리기: smartbar=0 (숨은 설정)
//   칸칸 본체가 가진 일만 부른다(새 폴더·붙여넣기·열기·이름 바꾸기·압축·이름 한꺼번에·인쇄 목록·휴지통).
//   Windows 기본 보기에서는 칸칸 목록(FileRows)에 일을 시키지 않는다(1-4). 휴지통은 누른 순간 한 번 읽은 목록만 쓴다(1-3).
// C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanPlus
{
    // 줄 자체: 한 줄로만 놓는다(AutoSize 없음). 높이는 어떤 상태에서도 같다.
    sealed class BarPanel : Panel
    {
        public BarPanel() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); TabStop = false; }
        public string LeftText = "", Prefix = ""; public Color PrefixColor = Color.Gray; public Rectangle LeftBox;
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            using (Pen p = new Pen(Pal.C("Divider"))) e.Graphics.DrawLine(p, 0, 0, Width, 0);
            if (LeftBox.Width <= 0) return;
            int x = LeftBox.X;
            if (Prefix.Length > 0)
            {
                Size ps = TextRenderer.MeasureText(Prefix, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, Prefix, Font, new Rectangle(x, LeftBox.Y, ps.Width + 2, LeftBox.Height), PrefixColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                x += ps.Width + (int)(4 * DeviceDpi / 96f);
            }
            if (LeftText.Length > 0)
                TextRenderer.DrawText(e.Graphics, LeftText, Font, new Rectangle(x, LeftBox.Y, Math.Max(10, LeftBox.Right - x), LeftBox.Height), Pal.C("Text"), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // 결과·거절 글: 단추를 밀지 않고, 자리가 모자라면 단추 위를 잠깐 덮는다(덮인 동안은 눌러도 아래 단추가 안 눌린다)
    sealed class NoteBox : Control
    {
        public NoteBox() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Selectable, true); SetStyle(ControlStyles.Selectable, false); TabStop = false; Visible = false; Name = "kkplusBarNote"; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Pal.C("Toolbar") : Parent.BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle((int)(4 * DeviceDpi / 96f), 0, Width, Height), Pal.C("Text"), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    sealed class Ctx
    {
        public object Host, Rows, Pane;
        public bool RowsVisible, Stuck, Windows, Protected, NoBin, Drive, AnyFolder, AnyFile;
        public string[] Paths = new string[0];
        public string Folder = "";
        public int Panes = 1, PaneIndex;
        public int Old;   // 고른 것 중 접힌 대표가 있어 빠진 이전 판 수
        public bool Clip, CompareOn, CompareOk; public string CompareWhy = "";
        public int N { get { return Paths.Length; } }
    }

    sealed class Slot
    {
        public string Id; public ColorButton B; public Func<Ctx, string> Why; public Action<Ctx> Do; public string Help = "";
    }

    static class SmartBar
    {
        public static bool On { get { return Prefs.Value("smartbar", "1") != "0"; } }
        static readonly List<Slot> slots = new List<Slot>();
        static Slot trash, more;
        static BarPanel bar; static NoteBox note; static ToolTip tip; static System.Windows.Forms.Timer timer;
        static string sig = "", shownList = "", comp = ""; static string[] shown = new string[0];
        static int changedAt, doneAt, noteUntil, tick;
        static bool dirty = true, working; static uint clipSeq;
        static Ctx last = new Ctx();
        public static string[] Shown { get { return shown; } }
        public static bool NoteVisible { get { return note != null && note.Visible; } }
        public static string NoteText { get { return note == null ? "" : note.Text; } }
        public static string LeftText { get { return bar == null ? "" : bar.Prefix + bar.LeftText; } }

        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

        static Slot Mk(string id, string text, string glyph, int rgb, Func<Ctx, string> why, Action<Ctx> go, string help)
        {
            Slot s = new Slot { Id = id, Why = why, Do = go, Help = help };
            Slot self = s;
            s.B = new ColorButton(text, glyph, Color.FromArgb(255, Color.FromArgb(rgb)), delegate { Press(self); });
            s.B.Visible = false; s.B.Name = "kkplusBar_" + id;
            tip.SetToolTip(s.B, help);
            slots.Add(s);
            return s;
        }

        // FuncBar.Build 가 부름: 새 단추를 같은 줄(bar)에 더한다
        public static void Install(BarPanel panel, ToolTip toolTip)
        {
            bar = panel; tip = toolTip;
            note = new NoteBox(); bar.Controls.Add(note);
            Mk("new", "새 폴더", "newfolder", 0xC18A00, WhyNew, DoNew, "지금 칸의 폴더 안에 새 폴더를 만들 때 눌러요.");
            Mk("paste", "붙여넣기", "paste", 0x3C8DAD, WhyPaste, DoPaste, "복사하거나 잘라낸 파일을 지금 폴더에 붙여 넣을 때 눌러요.");
            Mk("cmp", "두 칸 비교", "compare", 0x4A7BE0, WhyCompare, delegate(Ctx c) { Plus.Call(Plus.Main, "ToggleCompare"); dirty = true; }, "지금 칸과 다음 칸의 폴더에서 다른 파일을 색으로 볼 때 눌러요. 한 번 더 누르면 꺼져요.");
            Mk("open", "열기", "open", 0x1C8C5E, WhyOpen, delegate(Ctx c) { Plus.Call(c.Rows, "OpenSelected", false); }, "고른 파일을 연결된 프로그램으로 열고, 폴더면 들어가요.");
            Mk("ren", "이름 바꾸기", "pen", 0x8A5BD6, WhyRename, delegate(Ctx c) { Plus.Call(c.Rows, "StartRename"); }, "고른 파일의 이름을 바로 고칠 때 눌러요.");
            Mk("path", "경로 복사", "copy", 0x1FA37F, WhyPath, DoPath, "고른 파일의 주소를 복사해 메일·메신저에 붙일 때 눌러요.");
            Mk("zip", "압축", "zip", 0x8B6F47, WhyZip, delegate(Ctx c) { Plus.Call(c.Rows, "CompressSelected"); }, "고른 파일들을 zip 하나로 묶을 때 눌러요.");
            Mk("old", "이전 판도 고르기", "open", 0x2477BD, delegate(Ctx c) { return null; }, delegate(Ctx c) { FoldPeer("PickOld", new object[] { c.Paths }); dirty = true; }, "고른 문서의 접힌 이전 판도 함께 골라요.");
            Mk("batch", "이름 한꺼번에", "pen", 0x8A5BD6, WhyBatch, delegate(Ctx c) { FoldPeer("ExpandFor", new object[] { c.Paths }); Plus.Call(c.Rows, "OpenBatchRename"); }, "고른 파일 이름을 한 번에 바꿀 때 눌러요. 표로 먼저 보여 줘요.");
            Mk("tail", "속 제목으로", "tail", 0x2477BD, WhyTail, DoTail, "문서 안의 제목을 읽어 새 이름을 제안해요. 바로 바뀌지 않아요");
            Mk("print", "인쇄 목록에", "print", 0x6B7B8C, WhyPrint, DoPrint, "고른 파일을 모아 두었다가 한 번에 인쇄해요");
            Mk("pdf", "PDF로", "pdfdown", 0x0E7C86, WhyPdf, DoPdf, "고른 문서를 한꺼번에 PDF로 만들어요. 원본은 그대로예요");
            trash = Mk("trash", "휴지통", "trash", 0xD9443B, WhyTrash, DoTrash, "고른 파일을 휴지통으로 보낼 때 눌러요. 누르면 한 번 더 물어봐요.");
            trash.B.Key = "Del"; slots.Single(s => s.Id == "ren").B.Key = "F2";
            more = Mk("more", "더 보기", "more", 0x6B7B8C, delegate(Ctx c) { return null; }, delegate(Ctx c) { ShowOverflow(); }, "좁아서 가려진 단추를 모아 보여 줘요.");
            more.B.Text = "⋯";
            foreach (Slot s in slots) bar.Controls.Add(s.B);
            note.BringToFront();
            WrapTrashConfirm();
            timer = new System.Windows.Forms.Timer { Interval = 80 };
            timer.Tick += delegate { try { Pulse(); } catch (Exception e) { Plus.Log("단추 줄: " + (e.InnerException ?? e).Message); } };
            timer.Start();
            Plus.Main.Activated += delegate { dirty = true; };
            bar.SizeChanged += delegate { dirty = true; };
            HookUndoBar();
        }

        // ── 보이는 것·고른 것 읽기 ──
        static bool B(object o, string name) { object v = Plus.Get(o, name); return v is bool && (bool)v; }
        static Ctx Read(bool withPaths)
        {
            Ctx c = new Ctx();
            c.Pane = Act.ActivePane; c.Host = Act.Host; c.Rows = c.Host == null ? null : Plus.Get(c.Host, "fileRows");
            if (c.Host == null) return c;
            c.RowsVisible = B(c.Host, "RowsVisible"); c.Stuck = B(c.Host, "StuckShown");
            object look = Plus.Get(c.Host, "CurrentLook"); c.Windows = look != null && look.ToString() == "Windows";
            try { object a = Plus.Get(Plus.Main, "PaneCount"); c.Panes = a is int ? (int)a : 1; } catch { }
            try { object ix = Plus.Get(c.Pane, "Index"); c.PaneIndex = ix is int ? (int)ix : 0; } catch { }
            object fp = Plus.Get(c.Pane, "CurrentPath"); c.Folder = fp as string ?? "";
            if (withPaths)
            {
                try { c.Paths = (string[])Plus.Call(c.Host, "SelectedPaths") ?? new string[0]; } catch { c.Paths = new string[0]; }
                c.AnyFolder = c.Paths.Any(p => Directory.Exists(p)); c.AnyFile = c.Paths.Any(p => !Directory.Exists(p));
                c.Drive = c.Paths.Any(IsRoot);
                if (c.Paths.Length >= 2) { object oo = FoldPeer("HiddenCount", new object[] { c.Paths }); if (oo is int) c.Old = (int)oo; }
                c.NoBin = c.Paths.Any(NoRecycle);
            }
            c.Protected = IsProtected(c.Folder);
            c.Clip = Clip();
            object cb = Plus.Get(Plus.Main, "compareBar"); c.CompareOn = cb != null && B(cb, "Active");
            c.CompareOk = c.Panes >= 2;
            if (!c.CompareOk) c.CompareWhy = "칸 배치에서 좌우 2칸을 고르면 쓸 수 있어요";
            else
            {
                try
                {
                    Array ps = (Array)Plus.Get(Plus.Main, "panes"); int i = c.PaneIndex, j = (i + 1) % c.Panes;
                    string a = (string)Plus.Get(Plus.Get(ps.GetValue(Math.Min(i, j)), "Current"), "ParsingName"), b = (string)Plus.Get(Plus.Get(ps.GetValue(Math.Max(i, j)), "Current"), "ParsingName");
                    if (a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && !c.CompareOn) { c.CompareOk = false; c.CompareWhy = "서로 다른 폴더를 열어 주세요"; }
                }
                catch { }
            }
            return c;
        }
        static bool Summary(object host, out long bytes, out bool sized)
        {
            bytes = 0; sized = false;
            MethodInfo m = host.GetType().GetMethod("SelectionSummary", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (m == null) return false;
            object[] a = { 0, 0L, false };
            bool ok = (bool)m.Invoke(host, a); bytes = (long)a[1]; sized = (bool)a[2];
            return ok;
        }
        public static void Dirty() { dirty = true; }
        static bool hasClip; static uint clipRead = uint.MaxValue;
        static bool Clip()
        {
            uint n = GetClipboardSequenceNumber();
            if (n != clipRead) { clipRead = n; try { hasClip = Clipboard.ContainsFileDropList(); } catch { hasClip = false; } }
            return hasClip;
        }
        static bool IsRoot(string p) { try { return Path.GetPathRoot(p).TrimEnd('\\').Equals(p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); } catch { return true; } }
        static bool NoRecycle(string p)
        {
            try { Type t = Plus.KK.GetType("KanKan.FileOps"); object r = Plus.Call(t, "NoRecycleBin", p); return r is bool && (bool)r; } catch { return false; }
        }
        static bool IsProtected(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            try { object r = Plus.Call(Plus.KK.GetType("KanKan.ProtectedFolders"), "IsBlocked", folder); return r is bool && (bool)r; } catch { return false; }
        }
        static bool AnyBlocked(string[] p)
        {
            try { object r = Plus.Call(Plus.KK.GetType("KanKan.RenameBatch"), "AnyBlocked", new object[] { p }); return r is bool && (bool)r; } catch { return false; }
        }
        static bool OkFolder(Ctx c) { return c.Folder.Length > 0 && !c.Folder.StartsWith("::") && Directory.Exists(c.Folder); }

        // ── 단추마다 못 쓰는 이유 (null 이면 쓸 수 있음) ──
        const string WinMsg = "Windows 기본 보기에서는 못 써요. 보기 방식을 바꾸면 쓸 수 있어요";
        static string Stuck(Ctx c) { return c.Stuck ? "드라이브가 응답하지 않아요" : null; }
        static bool ThisPc(Ctx c) { string f = c.Folder == null ? "" : c.Folder.Trim(); return f.Length == 0 || f.StartsWith("::") || f == "내 PC" || f == "This PC"; }
        // 내 PC처럼 보기 방식을 바꿔도 못 쓰는 곳은 '바꾸면 쓸 수 있어요'라고 하지 않는다
        static string NeedRows(Ctx c) { return Stuck(c) ?? (c.RowsVisible ? null : (!c.Windows || ThisPc(c) ? "이 위치에서는 못 써요" : WinMsg)); }
        static string WhyNew(Ctx c)
        {
            string s = Stuck(c); if (s != null) return s;
            if (!OkFolder(c)) return "여기에는 폴더를 만들 수 없어요";
            return c.Protected ? "보호 폴더라 바꿀 수 없어요" : null;
        }
        static string WhyPaste(Ctx c)
        {
            string s = NeedRows(c); if (s != null) return s;
            if (!OkFolder(c)) return "여기에는 붙여넣을 수 없어요";
            if (c.Protected) return "보호 폴더라 바꿀 수 없어요";
            return c.Clip ? null : "복사한 파일이 없어요";
        }
        static string WhyCompare(Ctx c) { string s = Stuck(c); if (s != null) return s; return c.CompareOk ? null : c.CompareWhy; }
        static string WhyOpen(Ctx c) { return NeedRows(c); }
        static string WhyRename(Ctx c)
        {
            string s = NeedRows(c); if (s != null) return s;
            if (c.Drive) return "드라이브 이름은 여기서 바꿀 수 없어요";
            return c.Protected ? "보호 폴더 안의 파일은 이름을 바꿀 수 없어요" : null;
        }
        static string WhyPath(Ctx c) { return Stuck(c); }
        static string WhyZip(Ctx c)
        {
            string s = NeedRows(c); if (s != null) return s;
            return c.Drive ? "드라이브는 압축할 수 없어요" : null;
        }
        static string WhyBatch(Ctx c)
        {
            string s = NeedRows(c); if (s != null) return s;
            return c.Protected || AnyBlocked(c.Paths) ? "보호 폴더 안의 파일은 이름을 바꿀 수 없어요" : null;
        }
        static string WhyTail(Ctx c)
        {
            string s = NeedRows(c); if (s != null) return s;
            if (c.Protected || AnyBlocked(c.Paths)) return "보호 폴더 안의 파일은 이름을 바꿀 수 없어요";
            object r = Peer("CanRead", new object[] { c.Paths });
            return r is bool && !(bool)r ? "속을 읽을 수 있는 문서가 없어요" : null;
        }
        static string WhyPdf(Ctx c)
        {
            string s = NeedRows(c); if (s != null) return s;
            return c.Protected ? "보호 폴더라 바꿀 수 없어요" : null;
        }
        static string WhyPrint(Ctx c)
        {
            string s = Stuck(c); if (s != null) return s;
            return c.AnyFile ? null : "폴더는 인쇄 목록에 못 넣어요";
        }
        static string WhyTrash(Ctx c)
        {
            string s = Stuck(c); if (s != null) return s;
            return c.N == 0 ? "먼저 파일을 골라 주세요" : null;
        }

        // 보기 모듈(KanKanView)이 있으면 부른다. 없거나 이름이 다르면 null (그 기능만 쉼)
        static object Peer(string method, object[] args)
        {
            try
            {
                Assembly a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "KanKanView");
                Type t = a == null ? null : a.GetType("KanKanView.TitleName");
                if (t == null) return null;
                MethodInfo m = t.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                return m == null ? null : m.Invoke(null, args);
            }
            catch (Exception e) { Plus.Log("보기 모듈 " + method + ": " + (e.InnerException ?? e).Message); return null; }
        }
        // 한꺼번에 PDF로(KanKanView.BatchPdf): 보기 모듈이 옛날 판이거나 batchpdf=0 이면 null/false → 단추를 숨긴다
        static object PdfPeer(string method, object[] args)
        {
            try
            {
                Assembly a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "KanKanView");
                Type t = a == null ? null : a.GetType("KanKanView.BatchPdf");
                MethodInfo m = t == null ? null : t.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                return m == null ? null : m.Invoke(null, args);
            }
            catch (Exception e) { Plus.Log("보기 모듈 PDF " + method + ": " + (e.InnerException ?? e).Message); return null; }
        }
        static bool PdfAvailable(Ctx c) { object r = PdfPeer("CanMake", new object[] { c.Paths }); return r is bool && (bool)r; }
        public static bool TailAvailable { get { return Peer("CanRead", new object[] { new string[0] }) != null; } }

        // ── 단추가 하는 일 ──
        static void DoNew(Ctx c)
        {
            Type qa = Plus.KK.GetType("KanKan.QuickFileActions");
            if (c.RowsVisible && c.Rows != null && qa != null)
            {
                string folder = c.Folder;
                Func<string> make = delegate { return (string)Plus.Call(qa, "NewFolder", folder); };
                Plus.Call(c.Rows, "MakeNew", make);
            }
            else Plus.Call(Plus.Main, "NewFolderIn", c.Folder);
        }
        static void DoPaste(Ctx c) { Plus.Call(c.Rows, "Paste"); dirty = true; }
        static void DoPath(Ctx c)
        {
            try
            {
                string text = (string)Plus.Call(Plus.KK.GetType("KanKan.QuickFileActions"), "PathText", c.Paths, 0);
                Clipboard.SetText(text);
                Note("경로 " + c.N + "개를 복사했어요");
            }
            catch (ExternalException) { Note("클립보드를 사용할 수 없어요"); }
        }
        static void DoTail(Ctx c) { FoldPeer("ExpandFor", new object[] { c.Paths }); Peer("Open", new object[] { c.Paths }); }
        static void DoPdf(Ctx c) { PdfPeer("Open", new object[] { c.Paths }); }
        static void DoPrint(Ctx c)
        {
            string[] files = c.Paths.Where(p => !Directory.Exists(p)).ToArray();
            int skipped = c.N - files.Length;
            Plus.Call(Plus.KK.GetType("KanKan.BatchPrint"), "Add", new object[] { files });
            Plus.Call(Plus.KK.GetType("KanKan.PrintListForm"), "ShowFor", Plus.Main);
            if (skipped > 0) Note("폴더 " + skipped + "개는 뺐어요");
        }
        static void DoTrash(Ctx c)
        {
            ToolStripItem st = Plus.Get(Plus.Main, "status") as ToolStripItem;   // 상태줄이 숨어 있을 수 있으니 결과를 이 줄에도 보여 줌
            string before = st == null || st.Text == null ? "" : st.Text.Trim();
            Plus.Call(Plus.Main, "RecycleDropped", new object[] { c.Paths }); dirty = true;
            string after = st == null || st.Text == null ? "" : st.Text.Trim();
            if (after.Length > 0 && after != before) Note(after);   // 글이 그대로면 이번 결과가 아니니 띄우지 않음(취소 등)
        }

        // ── 누르기: 왼쪽 단추만 · 바뀐 직후와 두 번 누르기는 무시 · 이유가 있으면 파일엔 아무 일도 안 함 ──
        static void Press(Slot s)
        {
            if (working) return;
            int now = Environment.TickCount;
            if (s.B.LastDown != MouseButtons.Left) return;
            s.B.LastDown = MouseButtons.None;
            if (now - changedAt < 500 || now - doneAt < 400) return;
            if (note.Visible && note.Bounds.IntersectsWith(s.B.Bounds)) return;   // 글이 덮은 자리
            working = true;
            try
            {
                Ctx c = Read(true);
                if (s.Id == "trash" || s.Id == "path" || s.Id == "print" || s.Id == "pdf")
                {
                    string[] again = c.Paths;
                    if (!SameList(again, shown)) { dirty = true; Refresh(); Note("고른 파일이 바뀌어서 멈췄어요. 다시 눌러 주세요"); return; }
                }
                string why = s.Why(c);
                if (why != null) { Note(why); return; }
                doneAt = now;
                s.Do(c);
            }
            catch (Exception e) { Plus.Log("단추 " + s.Id + ": " + (e.InnerException ?? e).Message); }
            finally { working = false; dirty = true; }
        }
        static bool SameList(string[] a, string[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        // ── 글: 줄 안에 약 3초 ──
        public static void Note(string text)
        {
            if (note == null) return;
            note.Text = text; noteUntil = Environment.TickCount + 3000; dirty = true; Arrange(last, true);
        }

        // ── 새로 고침 ──
        static void Pulse()
        {
            if (bar == null || !bar.Visible || !bar.IsHandleCreated) return;
            if (note.Visible && Environment.TickCount - noteUntil > 0) { note.Visible = false; note.Text = ""; }
            tick++;
            string s = Signature();
            if (s != sig || dirty) { sig = s; dirty = false; Refresh(); }
        }
        static string Signature()
        {
            object host = Act.Host; if (host == null) return "-";
            bool rv = B(host, "RowsVisible"), st = B(host, "StuckShown");
            string r = (rv ? "R" : "W") + (st ? "S" : "") + Plus.Get(host, "ParsingName") + "|" + Plus.Get(host, "CurrentLook") + "|" + GetClipboardSequenceNumber();
            if (rv)
            {
                ListView lv = Plus.Get(Plus.Get(host, "fileRows"), "list") as ListView;
                if (lv != null) { int n = lv.SelectedIndices.Count; r += "|" + n + (n > 0 ? "," + lv.SelectedIndices[0] + "," + lv.SelectedIndices[n - 1] : ""); }
            }
            else
            {
                try { string[] p = (string[])Plus.Call(host, "SelectedPaths"); r += "|w" + p.Length + (p.Length > 0 ? p[0] : ""); } catch { }
            }
            object cb = Plus.Get(Plus.Main, "compareBar");
            return r + "|" + (cb != null && B(cb, "Active")) + "|" + Plus.Get(Plus.Main, "PaneCount") + "|" + Plus.Get(Plus.Get(Plus.Main, "Active"), "Index");
        }

        public static void Refresh()
        {
            if (bar == null) return;
            Ctx c = Read(true); last = c;
            shown = c.Paths;
            Arrange(c, false);
        }

        // 지금 상태에 맞는 단추만 보이게 하고 한 줄로 놓는다
        static void Arrange(Ctx c, bool onlyNote)
        {
            float K = bar.DeviceDpi / 96f;
            int H = (int)(37 * K); if (bar.Height != H) bar.Height = H;
            Font f = Plus.Main.Font; if (bar.Font != f) bar.Font = f;
            if (bar.BackColor != Pal.C("Toolbar")) bar.BackColor = Pal.C("Toolbar");
            if (!On)
            {
                string[] legacy = { "new", "ren", "zip", "cmp", "path", "trash" };
                foreach (Slot s in slots) { s.B.Visible = legacy.Contains(s.Id); s.B.Dim = false; s.B.IconOnly = false; s.B.Pressed = false; }
                bar.LeftText = ""; bar.Prefix = ""; bar.LeftBox = Rectangle.Empty; more.B.Visible = false;
                int x0 = (int)(8 * K), bh0 = (int)(28 * K);
                foreach (string id in legacy) { Slot s = slots.Single(q => q.Id == id); s.B.Font = f; s.B.Fit(); s.B.SetBounds(x0, (H - bh0) / 2, s.B.Width, bh0); x0 += s.B.Width + (int)(6 * K); }
                bar.Invalidate(true); return;
            }

            string[] ids = c.N == 0 ? new[] { "new", "paste", "cmp" } : c.N == 1 ? new[] { "open", "ren", "path", "zip" } : new[] { "zip", "batch", "tail", "print", "pdf" };
            if (c.Old > 0) ids = new[] { "old" }.Concat(ids).ToArray();
            if (ids.Contains("tail") && !TailAvailable) ids = ids.Where(i => i != "tail").ToArray();
            if (ids.Contains("pdf") && !PdfAvailable(c)) ids = ids.Where(i => i != "pdf").ToArray();
            string composition = string.Join(",", ids) + "|" + c.N + "|" + c.CompareOn;
            if (composition != comp) { comp = composition; changedAt = Environment.TickCount; }

            // 왼쪽 글
            bool multi = c.N >= 2;
            string leftFull = "", leftNoSize = "";
            if (multi)
            {
                leftNoSize = c.N + "개 골랐어요" + (c.Old > 0 ? " · 이전 판 " + c.Old + "개는 빠짐" : ""); leftFull = leftNoSize;
                try
                {
                    long bytes; bool sized;
                    if (c.RowsVisible && c.N <= 5000 && Summary(c.Host, out bytes, out sized) && sized)
                    {
                        string sz = (string)Plus.Call(Plus.KK.GetType("KanKan.FxBd"), "SizeText", bytes);
                        leftFull = leftNoSize + " · " + sz + (c.AnyFolder ? "(폴더 제외)" : "");
                    }
                }
                catch { }
            }
            bar.Prefix = ""; if (c.Panes >= 2) { bar.Prefix = ((char)('①' + Math.Min(c.PaneIndex, 8))).ToString(); try { bar.PrefixColor = PaneColors.Of(c.PaneIndex); } catch { } }

            int gap = (int)(6 * K), bh = (int)(28 * K), pad = (int)(8 * K), by = (H - bh) / 2;
            foreach (Slot s in slots)
            {
                s.B.Font = f; s.B.IconOnly = false; s.B.Pressed = false; s.B.Dim = false;
                s.B.Visible = ids.Contains(s.Id) || s.Id == "trash";
            }
            more.B.Visible = false;
            // 흐림·이유·말풍선
            foreach (Slot s in slots)
            {
                if (!s.B.Visible || s.Id == "more") continue;
                string why = s.Why(c);
                if (s.Id == "trash" && c.N == 0) why = "먼저 파일을 골라 주세요";
                s.B.Dim = why != null;
                string t = why ?? s.Help; tip.SetToolTip(s.B, t);
                s.B.AccessibleName = s.B.Text; s.B.AccessibleDescription = why == null ? s.Help : "지금은 못 써요. " + why;
            }
            Slot cmp = slots.Single(q => q.Id == "cmp"); if (c.CompareOn) { cmp.B.Text = "비교 해제"; cmp.B.Pressed = true; cmp.B.Dim = false; } else cmp.B.Text = "두 칸 비교";
            slots.Single(q => q.Id == "ren").B.Key = "F2";
            trash.B.Key = "Del";
            // 크기: 휴지통은 언제나 같은 크기·자리
            trash.B.Font = f; int tw = (int)(30 * K) + TextRenderer.MeasureText("휴지통", f, Size.Empty, TextFormatFlags.NoPrefix).Width + (int)(6 * K) + TextRenderer.MeasureText("Del", f).Width;
            int trashLeft = bar.Width - pad - tw;
            trash.B.SetBounds(trashLeft, by, tw, bh);
            if (c.NoBin) trash.B.Key = "";   // 휴지통이 없는 곳: Del 글자만 숨김(자리는 그대로)

            List<Slot> vis = ids.Select(i => slots.Single(q => q.Id == i)).ToList();
            int stage = 0; List<Slot> hidden = new List<Slot>(); string left = leftFull;
            for (; stage <= 4; stage++)
            {
                hidden.Clear(); left = stage >= 2 ? leftNoSize : leftFull;
                foreach (Slot s in vis) { s.B.Key = stage >= 1 ? "" : (s.Id == "ren" ? "F2" : ""); s.B.IconOnly = stage >= 3; s.B.Width = s.B.WantedWidth(); }
                int lw = left.Length == 0 && bar.Prefix.Length == 0 ? 0 : TextRenderer.MeasureText((bar.Prefix.Length > 0 ? bar.Prefix + "  " : "") + left, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + gap * 2;
                int need = pad + lw; foreach (Slot s in vis) need += s.B.Width + gap;
                if (need <= trashLeft - (int)(16 * K) || stage == 4)
                {
                    if (stage == 4)
                    {
                        int avail = trashLeft - (int)(16 * K) - pad - lw - more.B.WantedWidth() - gap; int used = 0;
                        List<Slot> keep = new List<Slot>();
                        foreach (Slot s in vis) { if (used + s.B.Width <= avail) { keep.Add(s); used += s.B.Width + gap; } else hidden.Add(s); }
                        vis = keep;
                    }
                    break;
                }
            }
            foreach (Slot s in slots) if (s.Id != "trash" && !vis.Contains(s)) s.B.Visible = false;
            more.B.Visible = hidden.Count > 0; more.B.IconOnly = true; more.B.Font = f; more.B.Width = more.B.WantedWidth(); more.B.Dim = false;
            overflow = hidden;
            bar.LeftText = left;
            int xx = pad;
            int leftW = left.Length == 0 && bar.Prefix.Length == 0 ? 0 : TextRenderer.MeasureText((bar.Prefix.Length > 0 ? bar.Prefix + "  " : "") + left, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + gap;
            bar.LeftBox = leftW > 0 ? new Rectangle(xx, 0, Math.Max(10, Math.Min(leftW, trashLeft - xx - (int)(16 * K))), H) : Rectangle.Empty;
            xx += leftW + (leftW > 0 ? gap : 0);
            foreach (Slot s in vis) { s.B.SetBounds(xx, by, s.B.Width, bh); xx += s.B.Width + gap; }
            if (more.B.Visible) { more.B.SetBounds(xx, by, more.B.Width, bh); xx += more.B.Width + gap; }
            // 글 상자: 마지막 단추와 휴지통 사이 빈자리, 모자라면 단추 위를 덮음
            if (note.Text.Length > 0)
            {
                int tw2 = TextRenderer.MeasureText(note.Text, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + (int)(12 * K);
                int free = trashLeft - (int)(16 * K) - xx;
                Rectangle r = tw2 <= free ? new Rectangle(trashLeft - (int)(8 * K) - tw2, by, tw2, bh) : new Rectangle(pad, by, Math.Max(10, trashLeft - (int)(8 * K) - pad), bh);
                if (note.Bounds != r) note.Bounds = r; note.Font = f; note.Visible = Environment.TickCount - noteUntil <= 0; note.BringToFront(); note.Invalidate();
            }
            else note.Visible = false;
            bar.Invalidate(true);
        }
        static List<Slot> overflow = new List<Slot>();

        static void ShowOverflow()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            foreach (Slot s in overflow) { Slot self = s; m.Items.Add(s.B.Text, null, delegate { self.B.LastDown = MouseButtons.Left; Press(self); }); }
            m.Show(more.B, new Point(0, more.B.Height));
        }

        // ── 휴지통 확인 글(단추·Del 키·오른쪽 단추 메뉴가 함께 쓰는 한 곳만 감쌈) ──
        static void WrapTrashConfirm()
        {
            try
            {
                Type ft = Plus.KK.GetType("KanKan.FileRows");
                FieldInfo fld = ft.GetField("TrashConfirm", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (fld == null || fld.GetValue(null) == null || !On) return;
                fld.SetValue(null, (Func<IWin32Window, int, bool>)delegate(IWin32Window owner, int count) { return AskTrash(owner, count); });
            }
            catch (Exception e) { Plus.Log("휴지통 확인 글: " + e.Message); }
        }
        public static string TrashText(int count, string[] names, bool folderOnly, int oldHidden)
        {
            string t;
            if (count == 1) t = folderOnly ? "이 폴더를 휴지통으로 보낼까요?" : "이 파일을 휴지통으로 보낼까요?";
            else
            {
                t = count + "개를 휴지통으로 보낼까요?";
                if (names != null && names.Length > 0)
                {
                    t += "\n" + string.Join("\n", names.Take(3).ToArray());
                    if (count > 3) t += "\n외 " + (count - 3) + "개";
                }
            }
            if (oldHidden > 0) t += "\n이전 판 " + oldHidden + "개는 지우지 않고 남아요.";
            return t;
        }
        static bool AskTrash(IWin32Window owner, int count)
        {
            string[] names = null; bool folderOnly = false; int old = 0;
            try
            {
                string[] sel = Act.Selected();
                if (sel.Length == count)
                {
                    names = sel.Select(p => Path.GetFileName(p.TrimEnd('\\', '/'))).ToArray();
                    folderOnly = count == 1 && Directory.Exists(sel[0]);
                    object o = FoldPeer("HiddenCount", new object[] { sel });
                    if (o is int) old = (int)o;
                }
            }
            catch { }
            return TrashAsk(owner, TrashText(count, names, folderOnly, old));
        }
        public static Func<IWin32Window, string, bool> TrashAsk = delegate(IWin32Window owner, string text)
        {
            return MessageBox.Show(owner, text, "칸칸 탐색기", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        };
        static object FoldPeer(string method, object[] args)
        {
            try
            {
                Assembly a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "KanKanView");
                Type t = a == null ? null : a.GetType("KanKanView.Fold");
                MethodInfo m = t == null ? null : t.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                return m == null ? null : m.Invoke(null, args);
            }
            catch { return null; }
        }

        // 지운 뒤 뜨는 되돌리기 줄이 이 줄을 밀어 올리지 않게: 되돌리기 줄을 이 줄 '위'에 놓는다
        static void HookUndoBar()
        {
            Form main = Plus.Main;
            main.ControlAdded += delegate(object s, ControlEventArgs e) { Fix(e.Control); };
            foreach (Control c in main.Controls.Cast<Control>().ToList()) Fix(c);
        }
        static void Fix(Control c)
        {
            try
            {
                if (bar == null || c == bar || c.Name == "kkplusFuncBar" || !(c is Panel) || c.Dock != DockStyle.Bottom || c.Controls.Count < 3) return;
                if (!(Plus.Get(Plus.Main, "undoBar") == c)) return;
                if (bar.Dock != DockStyle.Bottom) return;
                Plus.Main.BeginInvoke(new Action(delegate
                {
                    try { Plus.Main.Controls.SetChildIndex(c, Plus.Main.Controls.GetChildIndex(bar)); } catch { }
                }));
            }
            catch { }
        }
    }
}
