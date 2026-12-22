using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.21.0 쪽에 표시 남기기: 별 + 한 줄 메모. 파일에는 아무것도 쓰지 않고 data\kankanview_marks.txt 에만 적는다.
    //  - 이름을 바꾸거나 옮긴 파일: 열 때 크기·고친 시각·확장자가 같고 옛 자리에 파일이 없으면 표시가 따라온다(드라이브가 안 잡히면 옮기지 않음). 복사본에는 안 따라감.
    //  - 내용이 바뀐 파일: 표시는 그대로 두고 목록에 '파일이 바뀌어 쪽이 밀렸을 수 있음'을 알린다. 없어진 쪽의 표시도 사용자가 지울 때까지 남긴다.
    //  - 엑셀은 시트 이름으로 기억해 시트 순서가 바뀌어도 맞는다.
    // 끄기: 설정 → 미리보기 → 미리보기 추가 기능, 또는 data\kankanview.txt 에 pagemarks=0 (적어 둔 표시는 남음)
    sealed class Mark { public int Page; public bool Star; public string Memo = "", Sheet = ""; public long Time; }

    static class MarkStore
    {
        sealed class Entry { public long Size, Time; public List<Mark> Marks = new List<Mark>(); }
        static Dictionary<string, Entry> all; static bool broken;
        static string FilePath { get { return Path.Combine(View.DataDir, "kankanview_marks.txt"); } }

        static Dictionary<string, Entry> All
        {
            get
            {
                if (all != null) return all;
                all = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (File.Exists(FilePath)) foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {   // 경로, 크기, 고친 시각, 쪽(0부터), 별, 표시할 때의 고친 시각, 시트 이름, 메모
                        string[] f = line.Split('\t'); long size, time, made; int page;
                        if (f.Length < 8 || !long.TryParse(f[1], out size) || !long.TryParse(f[2], out time) || !int.TryParse(f[3], out page) || !long.TryParse(f[5], out made)) continue;
                        Entry e; if (!all.TryGetValue(f[0], out e)) all[f[0]] = e = new Entry { Size = size, Time = time };
                        e.Marks.Add(new Mark { Page = page, Star = f[4] == "1", Time = made, Sheet = f[6], Memo = f[7] });
                    }
                }
                catch (Exception e) { broken = true; View.Log("쪽 표시 읽기: " + e.Message); }     // 못 읽었으면 덮어써서 잃지 않게 저장도 안 함
                return all;
            }
        }

        static bool Save()
        {
            if (broken) return false;
            try
            {
                var sb = new StringBuilder();
                foreach (var p in All) foreach (var m in p.Value.Marks.OrderBy(x => x.Page))
                    sb.Append(string.Join("\t", new[] { p.Key, p.Value.Size.ToString(), p.Value.Time.ToString(), m.Page.ToString(), m.Star ? "1" : "0", m.Time.ToString(), m.Sheet, m.Memo })).Append("\r\n");
                Directory.CreateDirectory(View.DataDir);
                File.WriteAllText(FilePath + ".new", sb.ToString(), Encoding.UTF8);
                if (File.Exists(FilePath)) File.Replace(FilePath + ".new", FilePath, FilePath + ".bak"); else File.Move(FilePath + ".new", FilePath);
                return true;
            }
            catch (Exception e) { View.Log("쪽 표시 저장: " + e.Message); return false; }
        }

        public static List<Mark> Of(string path) { Entry e; return path != null && All.TryGetValue(path, out e) ? e.Marks : new List<Mark>(); }
        public static bool Put(string path, long size, long time, Mark m)
        {
            Entry e; if (!All.TryGetValue(path, out e)) All[path] = e = new Entry();
            e.Size = size; e.Time = time; m.Time = time;
            if (!m.Star && m.Memo.Length == 0) e.Marks.Remove(m); else if (!e.Marks.Contains(m)) e.Marks.Add(m);
            if (e.Marks.Count == 0) All.Remove(path);
            return Save();
        }
        public static void Drop(string path, IEnumerable<Mark> gone) { Entry e; if (!All.TryGetValue(path, out e)) return; foreach (var m in gone.ToList()) e.Marks.Remove(m); if (e.Marks.Count == 0) All.Remove(path); Save(); }

        // 파일을 열었을 때(뒤 쓰레드에서 크기·시각을 본 다음 화면 쓰레드에서): 지금 모습을 적어 두고, 이름이 바뀐 파일이면 표시를 데려온다
        public static void Meet(string path, Action<long, long> known)
        {
            var olds = All.Select(p => new { p.Key, p.Value.Size, p.Value.Time }).ToList(); bool has = All.ContainsKey(path);
            ThreadPool.QueueUserWorkItem(delegate
            {
                long size, time; string from = null;
                try
                {
                    var i = new FileInfo(path); if (!i.Exists) return;
                    size = i.Length; time = i.LastWriteTimeUtc.Ticks;
                    if (!has)
                    {
                        var same = olds.Where(o => o.Size == size && o.Time == time && string.Equals(Path.GetExtension(o.Key), Path.GetExtension(path), StringComparison.OrdinalIgnoreCase)).Select(o => o.Key)
                            .Where(o => !File.Exists(o) && Directory.Exists(Path.GetPathRoot(o))).ToList();
                        if (same.Count == 1) from = same[0];        // 똑같은 후보가 둘이면 어느 것인지 몰라 옮기지 않음
                    }
                }
                catch (Exception e) { View.Log("쪽 표시: " + e.Message); return; }
                try
                {
                    View.Main.BeginInvoke((Action)(() =>
                    {
                        Entry e;
                        if (from != null && !All.ContainsKey(path) && All.TryGetValue(from, out e)) { All.Remove(from); All[path] = e; Save(); View.Log("쪽 표시: 이름이 바뀐 파일로 옮김"); }
                        else if (All.TryGetValue(path, out e) && (e.Size != size || e.Time != time)) { e.Size = size; e.Time = time; Save(); }
                        known(size, time);
                    }));
                }
                catch (InvalidOperationException) { }
            });
        }
    }

    sealed class PageMarks
    {
        readonly Strip strip; public readonly Control StarButton, ListButton;
        string path; object doc; long size, time; bool known;

        public PageMarks(Strip s)
        {
            strip = s;
            StarButton = s.MakeButton("별 표시", "이 쪽에 별을 달아요. 한 번 더 누르면 떼요. 파일은 바뀌지 않아요.", ToggleStar);
            ListButton = s.MakeButton("표시 목록", "이 쪽에 한 줄 메모를 쓰거나, 별·메모를 남긴 쪽으로 바로 가요.", Press);
        }

        bool Here { get { return Prefs.On("pagemarks") && strip.File != null && strip.Find.PageCount > 0 && (strip.Find.CanReadPdf || strip.Find.IsSheet && ((Control)View.Get(strip.Panel, "picture")).Visible); } }
        string[] Sheets { get { return strip.Find.IsSheet ? View.Get(View.Get(strip.Panel, "direct"), "SheetNames") as string[] : null; } }
        string SheetName(int i) { var n = Sheets; return n != null && i >= 0 && i < n.Length ? (n[i] ?? "").Replace('\t', ' ') : ""; }
        // 그 표시가 지금 문서의 몇 쪽인가. -1 = 없어진 쪽
        int PageOf(Mark m)
        {
            if (m.Sheet.Length > 0) { var n = Sheets; return n == null ? -1 : Array.FindIndex(n, x => (x ?? "").Replace('\t', ' ') == m.Sheet); }
            return m.Page < strip.Find.PageCount ? m.Page : -1;
        }
        Mark Current { get { int p = strip.Find.Page; return MarkStore.Of(strip.File).FirstOrDefault(m => PageOf(m) == p); } }
        string Name(int page) { string s = SheetName(page); return s.Length > 0 ? "[" + s + "] 시트" : page + 1 + (strip.Find.IsSheet ? "번째 시트" : "쪽"); }

        public void Track()
        {
            bool here = Here;
            if (StarButton.Visible != here) StarButton.Visible = ListButton.Visible = here;
            if (!here) return;
            object d = strip.Find.Doc;
            if (strip.File == path && d == doc) return;
            path = strip.File; doc = d; known = false; string mine = path;
            MarkStore.Meet(path, (s, t) => { if (mine != path) return; size = s; time = t; known = true; if (!strip.IsDisposed) strip.Sync(); });
        }
        public string Off() { return known ? null : "파일을 확인하는 중이에요."; }
        public bool Starred { get { if (!Here) return false; var m = Current; return m != null && m.Star; } }
        public string Say { get { if (!Here) return ""; var m = Current; return m == null || m.Memo.Length == 0 ? "" : "메모: " + m.Memo; } }

        void Put(Mark m) { if (!MarkStore.Put(path, size, time, m)) strip.Flash("표시를 저장하지 못했어요. 칸칸 폴더에 쓸 수 있는지 확인해 주세요.", 10); strip.Sync(); }
        Mark Mine() { return Current ?? new Mark { Page = strip.Find.Page, Sheet = SheetName(strip.Find.Page) }; }
        void ToggleStar() { if (!known) return; var m = Mine(); m.Star = !m.Star; Put(m); }

        void WriteMemo()
        {
            var m = Mine();
            var text = View.Call(View.KK.GetType("KanKan.InputBox"), "Show", strip.Panel.FindForm(), Name(strip.Find.Page) + "에 붙일 한 줄 메모 (비우면 지워요)\n파일에는 쓰지 않아요.", "메모 쓰기", m.Memo) as string;
            if (text != null) SetMemo(m, text);
        }
        void SetMemo(Mark m, string text)
        {
            string clean = text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            m.Memo = clean.Length > 300 ? clean.Substring(0, 300) : clean; Put(m);
        }

        void Press()
        {
            if (!known) return;
            var menu = Menus.New(); var list = MarkStore.Of(path); var now = Current; int page = strip.Find.Page;
            Menus.Add(menu, Name(page) + (now != null && now.Memo.Length > 0 ? " 메모 고치기…" : "에 한 줄 메모 쓰기…"), WriteMemo);
            menu.Items.Add(new ToolStripSeparator());
            if (list.Count == 0) Menus.Add(menu, "아직 표시한 쪽이 없어요. 별 단추를 누르면 여기에 모여요.", null);
            foreach (var x in list.Select(m => new { M = m, P = PageOf(m) }).Where(x => x.P >= 0).OrderBy(x => x.P))
            {
                int to = x.P; string memo = x.M.Memo.Length > 40 ? x.M.Memo.Substring(0, 40) + "…" : x.M.Memo;
                var i = Menus.Add(menu, (x.M.Star ? "★ " : "☆ ") + Name(to) + (memo.Length > 0 ? "  " + memo : ""), () => strip.Jump(to + 1));
                i.Checked = to == page; i.ToolTipText = x.M.Memo;
            }
            var gone = list.Where(m => PageOf(m) < 0).ToList();
            if (list.Any(m => m.Time != time)) { menu.Items.Add(new ToolStripSeparator()); Menus.Add(menu, "표시한 뒤에 파일이 바뀌었어요. 쪽이 밀렸을 수 있어요.", null); }
            if (gone.Count > 0) Menus.Add(menu, "지금은 없는 " + (strip.Find.IsSheet ? "시트" : "쪽") + "의 표시 " + gone.Count + "개 지우기", () => { MarkStore.Drop(path, gone); strip.Sync(); });
            Menus.Show(menu, strip, ListButton);
        }

        // 시험용
        public string State() { return "표시=" + StarButton.Visible + " 별=" + Starred + " [" + Say + "] 모두=" + string.Join(",", MarkStore.Of(strip.File).Select(m => PageOf(m) + 1 + (m.Star ? "★" : "") + m.Memo + (m.Time != time ? "(바뀜)" : "")).ToArray()); }
        public void TestMemo(string s) { SetMemo(Mine(), s); }
    }
}
