// 이전 판 접기(A · item 1013): 같은 문서의 이전 판을 목록에서만 한 줄로 모은다. 파일은 옮기거나 지우거나 이름을 바꾸지 않는다.
//  끄기: data\kankanview.txt 에 foldold=0 (끄면 바로 모든 파일이 보임)
//  하는 일은 하나: 칸칸이 목록을 채우기 직전(BeginUpdate 의 WM_SETREDRAW 0)에 fillEntries·renderedEntries 만 더 짧은 새 목록으로 바꾼다. 원본 entries 는 건드리지 않는다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKanView
{
    static class Fold
    {
        public static string Default = "1";
        public static bool Enabled { get { return !broken && Prefs.Get("foldold", Default) != "0"; } }
        static bool broken;          // 필요한 멤버를 못 찾으면 이번 실행 동안 끈다
        public static string Last = "";   // 시험용: 마지막 접기 결과

        // ───────────── 같은 문서 묶기 (순수 계산 · 디스크는 읽지 않고 받은 정보만 본다) ─────────────
        public sealed class Grp { public FileSystemInfo Rep; public List<FileSystemInfo> Hidden = new List<FileSystemInfo>(); }
        sealed class Mark { public string Kind; public int Rank; public int[] Num; }
        sealed class Info
        {
            public FileSystemInfo F; public string Ext, Base, Stem; public bool Copy, Skip; public Info Orig; public List<Mark> Marks = new List<Mark>(); public long Ticks, Size; public int Rank;
            public string Key { get { return Ext + "|" + Stem; } }
        }
        static readonly HashSet<string> Exts = new HashSet<string>(("hwp hwpx doc docx xls xlsx xlsm ppt pptx pdf txt rtf csv dwg dxf").Split(' '));
        static readonly Regex CopyRx = new Regex(@"^(?<pre>.*\S) - (?:복사본|copy)(?: \((?<n>\d+)\))?$", RegexOptions.Compiled);
        static readonly Regex FixRx = new Regex(@"^(?<pre>.*?)(?:(?<sep>[_\- ])|(?<open>[\(\[]))(?<w>수정본|수정|최종수정본|최종수정|수정최종|최종본|최종|진짜최종|최최종|final)(?<n>\d{1,2})?(?<close>[\)\]])?$", RegexOptions.Compiled);
        static readonly Regex VerRx = new Regex(@"^(?<pre>.*?)(?:(?<sep>[_\- ])|(?<open>[\(\[])|(?<=[가-힣]))(?<w>ver|rev|v)(?<d>[. ])?(?<n>\d{1,2}(?:\.\d{1,2})?)(?<close>[\)\]])?$", RegexOptions.Compiled);
        static readonly Regex ParenRx = new Regex(@"^(?<pre>.*\S)\s?\((?<n>\d{1,2})\)$", RegexOptions.Compiled);
        static readonly Regex PureMarkRx = new Regex(@"^(?:수정본?|최종수정본?|수정최종|최종본?|진짜최종|최최종|final|(?:ver|rev|v)[. ]?\d+(?:\.\d+)?)\d{0,2}$", RegexOptions.Compiled);
        static readonly Regex NoMeaningRx = new Regex(@"^(?:(?:문서1|새 문서|빈 문서 ?1|제목 없음|한글1|document|doc1|통합 문서1|book1|download|새 텍스트 문서|새 excel 통합 문서)(?![가-힣a-z0-9])|scan)", RegexOptions.Compiled);
        static readonly Regex ProofRx = new Regex(@"세금계산서|계산서|계약서|영수증|거래명세서", RegexOptions.Compiled);

        static string Norm(string s) { return Regex.Replace(s.Normalize(NormalizationForm.FormC).ToLowerInvariant(), @"\s+", " ").Trim(); }

        static int[] Dotted(string s) { return s.Split('.').Select(x => int.Parse(x)).ToArray(); }
        static int Cmp(int[] a, int[] b) { for (int i = 0; i < Math.Max(a.Length, b.Length); i++) { int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0; if (x != y) return x < y ? -1 : 1; } return 0; }

        static int WordRank(string w)
        {
            switch (w) { case "수정": case "수정본": return 2; case "최종": case "최종본": case "final": return 3; case "최종수정": case "최종수정본": case "수정최종": return 4; case "진짜최종": case "최최종": return 5; }
            return 1;
        }
        static string Trim(string s) { return s.TrimEnd('_', '-', ' '); }
        static bool GoodStem(string s) { return s.Length >= 2 && !PureMarkRx.IsMatch(s); }
        static bool Pair(System.Text.RegularExpressions.Group open, System.Text.RegularExpressions.Group close) { return open.Success == close.Success; }

        // 끝의 고침·최종 표시 하나를 뗀다. 안 되면 null
        static Mark TryFix(string name, out string rest)
        {
            rest = null; var m = FixRx.Match(name); if (!m.Success || !Pair(m.Groups["open"], m.Groups["close"])) return null;
            string w = m.Groups["w"].Value; int[] num = new[] { 0 };
            if (m.Groups["n"].Success) { int n = int.Parse(m.Groups["n"].Value); if (n < 1 || n > 19) return null; num = new[] { n }; }
            if (m.Groups["close"].Success && m.Groups["close"].Value != (m.Groups["open"].Value == "(" ? ")" : "]")) return null;
            string pre = Trim(m.Groups["pre"].Value); if (!GoodStem(pre) || ProofRx.IsMatch(pre)) return null;
            rest = pre; return new Mark { Kind = w, Rank = WordRank(w), Num = num };
        }
        static Mark TryVer(string name, out string rest)
        {
            rest = null; var m = VerRx.Match(name); if (!m.Success || !Pair(m.Groups["open"], m.Groups["close"])) return null;
            string w = m.Groups["w"].Value; if (w == "v" && m.Groups["d"].Success) return null;
            int[] num = Dotted(m.Groups["n"].Value); if (num[0] > 19) return null;
            string pre = Trim(m.Groups["pre"].Value); if (!GoodStem(pre)) return null;
            rest = pre; return new Mark { Kind = w, Rank = 1, Num = num };
        }

        // files: 폴더 안 파일. 돌려주는 것: 접을 수 있는 묶음(대표 + 접힐 파일)
        public static List<Grp> Plan(IEnumerable<FileSystemInfo> files)
        {
            var all = new List<Info>(); var byBase = new Dictionary<string, Info>();
            foreach (var f in files)
            {
                var fi = f as FileInfo; if (fi == null) continue; string name = fi.Name;
                if (name.StartsWith("~$") || (fi.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                string ext = Path.GetExtension(name).TrimStart('.').ToLowerInvariant(); if (!Exts.Contains(ext)) continue;
                var it = new Info { F = f, Ext = ext, Base = Norm(Path.GetFileNameWithoutExtension(name)) };
                try { it.Ticks = fi.LastWriteTimeUtc.Ticks; it.Size = fi.Length; } catch (Exception) { it.Ticks = 0; }
                all.Add(it); string k = ext + "|" + it.Base; if (!byBase.ContainsKey(k)) byBase[k] = it;
            }
            foreach (var it in all) Parse(it, byBase);
            foreach (var it in all) if (it.Copy) { it.Stem = it.Orig.Stem; if (it.Orig.Skip) it.Skip = true; }
            var res = new List<Grp>();
            foreach (var g in all.Where(x => !x.Skip).GroupBy(x => x.Key))
            {
                var mem = g.ToList(); if (mem.Count < 2 || !mem.Any(x => x.Copy || x.Marks.Count > 0)) continue;
                if (mem.Any(x => x.Ticks <= 0)) continue;
                var plain = mem.Where(x => !x.Copy).OrderBy(x => x.Ticks).ToList(); if (plain.Count == 0) continue;
                bool ok = true;
                for (int i = 0; ok && i < plain.Count; i++)
                    for (int j = i + 1; ok && j < plain.Count; j++)
                    {
                        if (plain[j].Ticks - plain[i].Ticks <= 2 * TimeSpan.TicksPerSecond) { ok = false; break; }      // 두 파일의 고친 시간이 2초 이내
                        if (plain[j].Rank < plain[i].Rank) { ok = false; break; }
                        foreach (var a in plain[i].Marks) foreach (var b in plain[j].Marks) if (a.Kind == b.Kind && Cmp(b.Num, a.Num) < 0) ok = false;
                    }
                if (!ok) continue;
                var grp = new Grp { Rep = plain[plain.Count - 1].F };
                foreach (var x in mem) if (!ReferenceEquals(x.F, grp.Rep)) grp.Hidden.Add(x.F);
                grp.Hidden = grp.Hidden.OrderByDescending(x => x.LastWriteTimeUtc).ToList(); res.Add(grp);
            }
            return res;
        }

        static void Parse(Info it, Dictionary<string, Info> byBase)
        {
            string rem = it.Base; if (NoMeaningRx.IsMatch(rem)) { it.Skip = true; return; }
            for (int i = 0; i < 3; i++)
            {
                var c = CopyRx.Match(rem);
                if (c.Success)
                {
                    Info o; if (byBase.TryGetValue(it.Ext + "|" + c.Groups["pre"].Value, out o) && !ReferenceEquals(o, it) && o.Ticks > 0 && it.Ticks > 0 && Math.Abs(o.Ticks - it.Ticks) <= 2 * TimeSpan.TicksPerSecond && o.Size == it.Size)
                    { it.Copy = true; it.Orig = o; rem = c.Groups["pre"].Value; }
                    break;
                }
                string r2; Mark mk = TryFix(rem, out r2) ?? TryVer(rem, out r2);
                if (mk != null) { it.Marks.Add(mk); rem = r2; continue; }
                var p = ParenRx.Match(rem);
                if (p.Success)
                {
                    string pre = p.Groups["pre"].Value; string e;
                    if (byBase.ContainsKey(it.Ext + "|" + pre) && (TryFix(pre, out e) != null || TryVer(pre, out e) != null) && GoodStem(pre))
                    { it.Marks.Add(new Mark { Kind = "()", Rank = 0, Num = new[] { int.Parse(p.Groups["n"].Value) } }); rem = pre; continue; }
                }
                break;
            }
            if (it.Marks.Count > 0 || it.Copy) { if (NoMeaningRx.IsMatch(rem)) { it.Skip = true; } }
            it.Stem = rem; it.Rank = 0; bool two = false, three = false;
            foreach (var m in it.Marks) { it.Rank = Math.Max(it.Rank, m.Rank); if (m.Rank == 2) two = true; if (m.Rank == 3) three = true; }
            if (two && three) it.Rank = Math.Max(it.Rank, 4);
        }

        // ───────────── 목록마다 붙는 상태 ─────────────
        sealed class Mine
        {
            public string Folder; public bool Computed;
            public Dictionary<string, G> Groups = new Dictionary<string, G>(StringComparer.OrdinalIgnoreCase);       // 대표 경로 → 묶음
            public HashSet<string> Open = new HashSet<string>(StringComparer.OrdinalIgnoreCase), Pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, Rectangle> Badge = new Dictionary<string, Rectangle>(StringComparer.OrdinalIgnoreCase);
            public int Hidden; public bool Told;
        }
        sealed class G { public string Rep; public bool Released; public Dictionary<string, long[]> Hidden = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase); }
        static readonly Dictionary<ListView, Mine> mine = new Dictionary<ListView, Mine>();
        static Type LType;
        static DateTime lastClick = DateTime.MinValue;

        public static void Install()
        {
            LType = Live.Kind("L");
            Live.RowsCame += r => View.Try("이전 판 접기", () => { mine[r.List] = new Mine(); new Watch(r); Draw(r); Menu(r); });
        }
        // 오른쪽 단추 메뉴: 고른 문서에 접힌 이전 판이 있으면 '이전 판 펼치기', 펼쳐져 있으면 '이전 판 접기'
        static void Menu(Live.Rows r)
        {
            var menu = r.List.ContextMenuStrip; if (menu == null) return;
            var add = new ToolStripMenuItem("이전 판 펼치기") { Visible = false }; string rep = null;
            add.Click += (s, e) => { if (rep != null) View.Try("이전 판 펼치기", () => Toggle(r, rep)); };
            menu.Items.Add(add);
            menu.Opening += (s, e) =>
            {
                rep = null; add.Visible = false;
                try
                {
                    Mine m; if (!Enabled || !mine.TryGetValue(r.List, out m)) return;
                    foreach (string p in (string[])View.Call(r.Box, "SelectedPaths")) { G g; if (m.Groups.TryGetValue(p, out g) && !g.Released && g.Hidden.Count > 0) { rep = p; add.Text = m.Open.Contains(p) ? "이전 판 접기" : "이전 판 펼치기"; add.Visible = true; return; } }
                }
                catch (Exception) { }
            };
        }

        // 휴지통 확인 글에 쓰는 수: 고른 것 중 접힌 대표가 있으면 같이 안 지워지고 남는 이전 판 수
        // 지금 보는 칸(탭)의 목록만 찾는다 — 닫은 탭·다른 칸의 묶음은 세지 않는다
        static Live.Rows Cur()
        {
            try
            {
                object box = View.Get(View.Get(View.Get(View.Main, "Active"), "Current"), "fileRows");
                foreach (var r in Live.All.ToList()) if (ReferenceEquals(r.Box, box)) return r;
            }
            catch (Exception) { }
            return null;
        }
        public static int HiddenCount(string[] paths)
        {
            if (!Enabled || paths == null) return 0; int n = 0; var set = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
            var cr = Cur(); Mine m; if (cr == null || !mine.TryGetValue(cr.List, out m)) return 0;
            foreach (var g in m.Groups.Values)
                if (!g.Released && set.Contains(g.Rep) && !m.Open.Contains(g.Rep)) n += g.Hidden.Keys.Count(h => !set.Contains(h) && !m.Pinned.Contains(h));
            return n;
        }
        // 고른 것 중 접힌 대표를 펼친다(이름 한꺼번에·속 제목으로가 이전 판을 빠뜨리지 않게). 고른 것은 그대로 둔다
        public static void ExpandFor(string[] paths) { Pick(paths, false); }
        // 접힌 대표를 펼치고 그 이전 판까지 모두 고른다
        public static void PickOld(string[] paths) { Pick(paths, true); }
        static void Pick(string[] paths, bool selectOld)
        {
            if (!Enabled || paths == null) return; var cr = Cur(); Mine m; if (cr == null || !mine.TryGetValue(cr.List, out m)) return;
            var set = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase); var all = new List<string>(paths); bool any = false;
            foreach (var g in m.Groups.Values)
            {
                if (g.Released || !set.Contains(g.Rep)) continue;
                if (!m.Open.Contains(g.Rep)) { m.Open.Add(g.Rep); any = true; }
                if (selectOld) foreach (var h in g.Hidden.Keys) if (set.Add(h)) all.Add(h);
            }
            if (!any && !selectOld) return;
            View.Try("이전 판 펼치기", () =>
            {
                var view = View.Call(cr.Box, "CaptureTabView"); lastClick = DateTime.Now;
                View.Set(cr.Box, "renderedEntries", null); View.Call(cr.Box, "RenderRows", all.ToArray(), view);
            });
        }

        public static Rectangle BadgeRect(Live.Rows r, string path) { Mine m; Rectangle rc; return mine.TryGetValue(r.List, out m) && m.Badge.TryGetValue(path, out rc) ? rc : Rectangle.Empty; }
        static FileSystemInfo Info2(string p) { try { return new FileInfo(p); } catch (Exception) { return null; } }

        // 칸칸이 막 채우려는 목록을 짧은 목록으로 바꾼다
        static void Swap(Live.Rows r)
        {
            Last = "시작"; if (!Enabled) { Last = "꺼짐"; return; } Mine m; if (!mine.TryGetValue(r.List, out m)) { Last = "상태없음"; return; }
            if (Deep.Is(r)) { mine[r.List] = new Mine { Told = m.Told }; Last = "속까지 펼침"; return; }      // 속까지 펼친 동안에는 접지 않는다
            var box = r.Box; var fe = View.Get(box, "fillEntries") as List<FileSystemInfo>; if (fe == null || (int)View.Get(box, "fillIndex") != 0) { Last = "채우는 중 아님"; return; }
            string folder = View.Get(box, "currentFolder") as string;
            if (folder == null || r.Filter.Text.Trim().Length > 0 || r.List.View != System.Windows.Forms.View.Details) { m.Hidden = 0; Last = "접지 않는 모양/글자 " + r.List.View; return; }
            bool compare = false; try { var cb = View.Get(View.Main, "compareBar"); compare = cb != null && (bool)View.Get(cb, "Active"); } catch (Exception) { compare = true; }
            if (compare || !Directory.Exists(folder)) { m.Hidden = 0; Last = "비교 중 또는 폴더 아님"; return; }
            string dir = folder.TrimEnd('\\');
            if (!string.Equals(m.Folder, dir, StringComparison.OrdinalIgnoreCase))
            {       // 폴더에 들어올 때 한 번만 묶는다
                m = mine[r.List] = new Mine { Folder = dir, Told = m.Told };
                foreach (var e in fe) { string pd = Path.GetDirectoryName(e.FullName); if (pd == null || !string.Equals(pd.TrimEnd('\\'), dir, StringComparison.OrdinalIgnoreCase)) { m.Computed = true; break; } }
                if (!m.Computed)
                {
                    m.Computed = true; var sw = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var g in Plan(fe)) { var gg = new G { Rep = g.Rep.FullName }; foreach (var h in g.Hidden) gg.Hidden[h.FullName] = Snap(h); m.Groups[gg.Rep] = gg; }
                    Last = "묶음 " + m.Groups.Count + "개 · 계산 " + sw.ElapsedMilliseconds + "ms";
                }
            }
            if (m.Groups.Count == 0) { m.Hidden = 0; return; }
            // 이미 있는 묶음 확인: 대표가 없어지거나 접힌 파일이 바뀌면 그 묶음은 폴더를 나갈 때까지 푼다
            var now = new Dictionary<string, FileSystemInfo>(StringComparer.OrdinalIgnoreCase); foreach (var e in fe) now[e.FullName] = e;
            foreach (var g in m.Groups.Values.ToList())
            {
                if (g.Released) continue; if (!now.ContainsKey(g.Rep)) { g.Released = true; continue; }
                foreach (var h in g.Hidden.Keys.ToList())
                {
                    FileSystemInfo f; if (!now.TryGetValue(h, out f)) { g.Hidden.Remove(h); continue; }
                    var s = Snap(f); var o = g.Hidden[h]; if (s[0] != o[0] || s[1] != o[1]) { g.Released = true; break; }
                }
                if (g.Hidden.Count == 0) g.Released = true;
            }
            var sel = View.Get(box, "fillSelected") as HashSet<string>; if (sel != null && (int)View.Get(box, "fillArrived") > 0) m.Pinned.UnionWith(sel);
            var hid = new Dictionary<string, G>(StringComparer.OrdinalIgnoreCase); var follow = new Dictionary<string, List<FileSystemInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in m.Groups.Values) if (!g.Released) foreach (var h in g.Hidden.Keys) hid[h] = g;
            int hidden = 0; var list = new List<FileSystemInfo>(fe.Count);
            foreach (var e in fe)
            {
                G g; if (!hid.TryGetValue(e.FullName, out g)) { list.Add(e); continue; }
                bool open = m.Open.Contains(g.Rep) || (sel != null && sel.Contains(e.FullName)) || m.Pinned.Contains(e.FullName);
                if (!open) { hidden++; continue; }
                List<FileSystemInfo> l; if (!follow.TryGetValue(g.Rep, out l)) follow[g.Rep] = l = new List<FileSystemInfo>(); l.Add(e);
            }
            if (follow.Count > 0)
            {
                var o = new List<FileSystemInfo>(list.Count + follow.Sum(x => x.Value.Count));
                foreach (var e in list) { o.Add(e); List<FileSystemInfo> l; if (follow.TryGetValue(e.FullName, out l)) o.AddRange(l.OrderByDescending(x => x.LastWriteTimeUtc)); }
                list = o;
            }
            m.Hidden = hidden; if (hidden == 0 && follow.Count == 0) return;
            View.Set(box, "fillEntries", list); View.Set(box, "renderedEntries", list);
            string text = LType == null ? null : (string)View.Call(LType, "Count", list.Count);
            if (text != null && hidden > 0) View.Set(box, "countText", text + " · 이전 판 " + hidden + "개 접음");
            Last = "보임 " + list.Count + " · 접음 " + hidden;
            if (!m.Told && hidden > 0)
            {
                m.Told = true;
                if (Prefs.Get("foldtold", "0") != "1") { Prefs.Put("foldtold", "1"); Tell("이전 판을 한 줄로 모았어요. 이름 옆 '이전 판 2개'를 누르면 펼쳐져요."); }
            }
        }
        static long[] Snap(FileSystemInfo f) { try { return new[] { f.LastWriteTimeUtc.Ticks, ((FileInfo)f).Length }; } catch (Exception) { return new long[] { -1, -1 }; } }

        static void Tell(string s)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { var t = a.GetType("KanKanPlus.SmartBar"); if (t == null) continue; var mm = t.GetMethod("Note", View.All); if (mm != null) { try { mm.Invoke(null, new object[] { s }); } catch (Exception) { } } return; }
        }

        // ───────────── 펼치기·접기 ─────────────
        public static void Toggle(Live.Rows r, string rep)
        {
            Mine m; if (!mine.TryGetValue(r.List, out m)) return;
            if (!m.Open.Remove(rep)) m.Open.Add(rep); else { G g; if (m.Groups.TryGetValue(rep, out g)) foreach (var h in g.Hidden.Keys) { ListViewItem it = null; foreach (ListViewItem x in r.List.SelectedItems) if (string.Equals(x.Tag as string, h, StringComparison.OrdinalIgnoreCase)) it = x; if (it != null) it.Selected = false; } }
            lastClick = DateTime.Now; Redo(r, 0);
        }
        public static void Apply() { foreach (var r in Live.All.ToList()) Redo(r, 0); }
        static void Redo(Live.Rows r, int tries)
        {
            if (!r.List.IsHandleCreated) return;
            bool busy = View.Get(r.Box, "fillEntries") != null || Editing(r.List);
            if (busy) { if (tries < 40) { var t = new Timer { Interval = 100 }; t.Tick += (s, e) => { t.Stop(); t.Dispose(); View.Try("이전 판 다시 그리기", () => Redo(r, tries + 1)); }; t.Start(); } return; }
            View.Try("이전 판 다시 그리기", () =>
            {
                var sel = (string[])View.Call(r.Box, "SelectedPaths"); var view = View.Call(r.Box, "CaptureTabView");
                View.Set(r.Box, "renderedEntries", null); View.Call(r.Box, "RenderRows", sel, view);
            });
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string text);
        static bool Editing(ListView l) { return l.IsHandleCreated && FindWindowEx(l.Handle, IntPtr.Zero, "Edit", null) != IntPtr.Zero; }

        // 이름 칸 오른쪽의 배지가 차지할 너비(이름이 가려지지 않게 Names 가 비워 둔다). 없으면 0
        public static int BadgeWidth(Live.Rows r, string path, int cellWidth, Font font)
        {
            Mine m; G g; if (!Enabled || !mine.TryGetValue(r.List, out m) || path == null || !m.Groups.TryGetValue(path, out g) || g.Released || g.Hidden.Count == 0) return 0;
            return TextRenderer.MeasureText(Words(m, g, cellWidth), font).Width + 14;
        }
        static string Words(Mine m, G g, int width)
        {
            bool open = m.Open.Contains(g.Rep);
            return width < 260 ? (open ? "▴" : "▾") + g.Hidden.Count : "이전 판 " + g.Hidden.Count + "개 " + (open ? "▴" : "▾");
        }

        // ───────────── 배지 그리기 ─────────────
        static void Draw(Live.Rows r)
        {
            var list = r.List;
            var key = typeof(ListView).GetFields(View.All).FirstOrDefault(x => x.IsStatic && x.Name.Replace("_", "").ToUpperInvariant() == "EVENTDRAWSUBITEM"); if (key == null) { View.Log("이전 판 배지: 자리 없음"); broken = true; return; }
            var events = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component).GetProperty("Events", View.All).GetValue(list, null); object k = key.GetValue(null);
            var all = events[k] as DrawListViewSubItemEventHandler; if (all == null) return;
            var parts = all.GetInvocationList(); var body = (DrawListViewSubItemEventHandler)parts[0];
            Delegate chain = (DrawListViewSubItemEventHandler)((s, e) =>
            {
                body(s, e);
                try { Dim(r, e); Paint(r, e); } catch (Exception) { }
            });
            foreach (var p in parts.Skip(1)) chain = Delegate.Combine(chain, p);
            events[k] = chain; list.Invalidate();
        }
        // 펼쳐진 이전 판 줄은 글만 흐리게(칸칸이 글 색을 직접 정해 그려서, 그린 뒤 바탕색을 얇게 덮는다). 고른 줄은 그대로 둔다
        static void Dim(Live.Rows r, DrawListViewSubItemEventArgs e)
        {
            Mine m; string path = e.Item.Tag as string; if (!Enabled || path == null || e.Item.Selected || !mine.TryGetValue(r.List, out m) || m.Open.Count == 0) return;
            int[] cols = (int[])View.Get(r.Box, "detailColumns"); if (r.List.View != System.Windows.Forms.View.Details || e.ColumnIndex >= cols.Length || cols[e.ColumnIndex] != 0) return;
            bool old = false; G g;
            foreach (var rep in m.Open) if (m.Groups.TryGetValue(rep, out g) && !g.Released && g.Hidden.ContainsKey(path)) { old = true; break; }
            if (!old) return;
            using (var br = new SolidBrush(Color.FromArgb(110, r.List.BackColor))) e.Graphics.FillRectangle(br, e.Bounds);
        }
        static void Paint(Live.Rows r, DrawListViewSubItemEventArgs e)
        {
            Mine m; G g; string path = e.Item.Tag as string; if (!Enabled || path == null || !mine.TryGetValue(r.List, out m) || !m.Groups.TryGetValue(path, out g) || g.Released || g.Hidden.Count == 0) return;
            int[] cols = (int[])View.Get(r.Box, "detailColumns"); if (r.List.View != System.Windows.Forms.View.Details || e.ColumnIndex >= cols.Length || cols[e.ColumnIndex] != 0) return;
            string text = Words(m, g, e.Bounds.Width); bool open = m.Open.Contains(g.Rep); var font = r.List.Font;
            Size sz = TextRenderer.MeasureText(e.Graphics, text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int w = sz.Width + 10, h = Math.Min(e.Bounds.Height - 2, sz.Height + 2), x = e.Bounds.Right - 40 - w; if (x < e.Bounds.Left + 40) return;
            var box = new Rectangle(x, e.Bounds.Top + (e.Bounds.Height - h) / 2, w, h); m.Badge[path] = box;
            Color fg = r.List.ForeColor, bg = r.List.BackColor; Color fill = Mix(bg, fg, 0.08);   // 테두리 없이 글자 색 8% 바탕
            if (open) { fg = Color.FromArgb(0x0e, 0x7c, 0x86); for (int i = 0; i < 8 && Contrast(fg, fill) < 4.5; i++) fg = Mix(fg, r.List.ForeColor, 0.25); }   // 펼치면 글자만 청록
            var oldMode = e.Graphics.SmoothingMode; e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path2 = new System.Drawing.Drawing2D.GraphicsPath())
            {
                int d = 8; var rc = new Rectangle(box.X, box.Y, box.Width - 1, box.Height - 1);
                path2.AddArc(rc.X, rc.Y, d, d, 180, 90); path2.AddArc(rc.Right - d, rc.Y, d, d, 270, 90); path2.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90); path2.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90); path2.CloseFigure();
                using (var b = new SolidBrush(fill)) e.Graphics.FillPath(b, path2);
            }
            e.Graphics.SmoothingMode = oldMode;
            TextRenderer.DrawText(e.Graphics, text, font, box, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
        static Color Mix(Color a, Color b, double t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
        static double Lum(Color c) { Func<int, double> f = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }; return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B); }
        static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

        // ───────────── 목록 창 감시: 채우기 직전 갈아끼우기 + 배지 누르기 ─────────────
        sealed class Watch : NativeWindow
        {
            readonly Live.Rows R;
            public Watch(Live.Rows r)
            {
                R = r; var l = r.List;
                l.HandleCreated += (s, e) => AssignHandle(l.Handle); l.HandleDestroyed += (s, e) => ReleaseHandle(); if (l.IsHandleCreated) AssignHandle(l.Handle);
                l.ColumnClick += (s, e) => { Mine m; if (mine.TryGetValue(l, out m) && m.Open.Count > 0) l.BeginInvoke((Action)(() => Redo(R, 0))); };      // 펼친 채 정렬하면 이전 판이 대표 아래에 붙게 다시 그린다
            }
            protected override void WndProc(ref Message m)
            {
                if ((m.Msg == 0x201 || m.Msg == 0x202 || m.Msg == 0x203) && Enabled)
                {
                    long lp = m.LParam.ToInt64(); var pt = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)); string hit = Hit(pt);
                    if (hit != null)
                    {
                        if (m.Msg == 0x201 && (DateTime.Now - lastClick).TotalMilliseconds > 500) { R.List.Focus(); Toggle(R, hit); }
                        return;       // 선택·끌기·이름 바꾸기·열기 없음
                    }
                }
                base.WndProc(ref m);
                if (m.Msg == 0xB && m.WParam == IntPtr.Zero) { try { Swap(R); } catch (Exception e) { broken = true; View.Log("이전 판 접기 끔: " + e); } }
            }
            string Hit(Point pt)
            {
                Mine mm; if (!mine.TryGetValue(R.List, out mm)) return null;
                ListViewItem it = null; try { it = R.List.GetItemAt(8, pt.Y); } catch (Exception) { }
                string p = it == null ? null : it.Tag as string; Rectangle rc; return p != null && mm.Badge.TryGetValue(p, out rc) && rc.Contains(pt) && mm.Groups.ContainsKey(p) ? p : null;
            }
        }
    }
}
