using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    // 12/14 개선 사항을 본체 소스로 통합. 설정 기본값은 모두 이전 동작과 같아요.
    // naturalSort · tabDoubleClick · refreshButton · noPreviewHex/noPreviewExts 는 설정 > 각 묶음에서 켜요.
    internal static class Merge10
    {
        // 이름순에서 숫자를 크기대로(1, 2, 10 · 1-1, 1-2). 끄면 원래 글자 비교
        internal static bool NaturalSort;
        internal static StringComparer Names { get { return NaturalSort ? NaturalNameComparer.Instance : StringComparer.CurrentCultureIgnoreCase; } }

        // 탭을 두 번 누르면: 0 = 같은 폴더로 새 탭(원래) · 1 = 탭 닫기 · 2 = 메뉴로 물어보기
        internal static int TabDoubleClick;

        // 칸 윗줄 ← → ↑ 옆 ↻ 새로 고침 단추(좁은 칸에선 숨김)
        internal static bool RefreshButton;
        internal const int RefreshMinWidth = 560;

        // 글자로 못 읽는 형식은 16진수 대신 '미리보기 없음'
        internal static bool NoPreviewHex;
        internal const string DefaultNoPreview = ".lnk .url .db .db3 .sqlite .sqlite3 .db-wal .db-shm .ldb .mdb .accdb .dat .bin .dll .exe .sys .msi .obj .o .lib .pdb .class .pak .cab .iso .qdr .tmp";
        private static string noPreviewText = DefaultNoPreview;
        private static HashSet<string> noPreview = Parse(DefaultNoPreview);

        internal static string NoPreviewExts
        {
            get { return noPreviewText; }
            set
            {
                string text = String.IsNullOrWhiteSpace(value) ? DefaultNoPreview : value.Trim();
                var set = Parse(text);
                noPreview = set;
                noPreviewText = String.Join(" ", set.ToArray());
            }
        }

        private static HashSet<string> Parse(string text)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in (text ?? "").Split(new[] { ' ', ',', ';', '|', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string ext = part.Trim().ToLowerInvariant();
                if (ext.Length == 0) continue;
                if (ext[0] != '.') ext = "." + ext;
                if (ext.Length > 1 && ext.IndexOfAny(Path.GetInvalidFileNameChars()) < 0) set.Add(ext);
            }
            return set;
        }

        internal static bool HideHex(string extension)
        {
            return NoPreviewHex && !String.IsNullOrEmpty(extension) && noPreview.Contains(extension);
        }

        // ── 바로 가기(.lnk) 미리보기: 바로 가기 파일 자체(16진수) 대신 가리키는 파일을 보여 줘요 ──
        // 바로 가기가 C:(빠른 곳)에 있을 때만 읽어요. 대상이 느린 곳이면 미리보기 쪽이 시간 제한을 두고 읽어요.
        private static string lastLink, lastTarget;
        private static int lastTick;

        internal static string[] ResolveLinks(string[] paths, Func<string, string> sameName)
        {
            if (paths == null || paths.Length != 1) return paths;
            string link = paths[0];
            if (String.IsNullOrEmpty(link) || !link.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return paths;
            int now = Environment.TickCount;
            if (String.Equals(link, lastLink, StringComparison.OrdinalIgnoreCase) && unchecked(now - lastTick) < 3000)
                return lastTarget == null ? paths : new[] { lastTarget };
            string target = null;
            try { target = FindTarget(link, sameName); } catch (Exception) { target = null; }
            lastLink = link; lastTarget = target; lastTick = now;
            return target == null ? paths : new[] { target };
        }

        private static string FindTarget(string link, Func<string, string> sameName)
        {
            if (!SlowGuard.IsSystemPath(link)) return null;
            string raw = BrokenLinks.ReadTarget(link);
            if (String.IsNullOrEmpty(raw)) return null;
            string target = Environment.ExpandEnvironmentVariables(raw).Trim();
            bool filePath = target.StartsWith(@"\\") || (target.Length >= 3 && target[1] == ':' && target[2] == '\\');
            if (!filePath || target.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            if (!SlowGuard.IsSystemPath(target)) return target;
            if (File.Exists(target) || Directory.Exists(target)) return target;
            // 끊긴 바로 가기: 검색 결과에 같은 이름 파일이 있으면 그걸로(검색 창만)
            return sameName == null ? null : sameName(Path.GetFileName(target));
        }

        // ── 한글(hwp) 미리보기 글: 표 줄 "<칸><칸>"을 "칸 │ 칸"으로, 빈 칸 줄은 빼고, 칸 안 늘어난 빈칸은 하나로 ──
        internal static string HwpRows(string raw)
        {
            if (raw == null) return null;
            string[] lines = raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var sb = new StringBuilder(raw.Length + 16);
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                int end = t.StartsWith("<", StringComparison.Ordinal) ? RowEnd(lines, i) : -1;
                if (end >= 0)
                {
                    var row = new StringBuilder(t);
                    while (i < end) row.Append(' ').Append(lines[++i].Trim());
                    string r = row.ToString().Trim();
                    r = r.EndsWith(">", StringComparison.Ordinal) ? r.Substring(1, r.Length - 2) : r.Substring(1);
                    var parts = new List<string>();
                    foreach (string c in r.Split(new[] { "><" }, StringSplitOptions.None)) { string s = Squash(c); if (s.Length > 0) parts.Add(s); }
                    if (parts.Count > 0) sb.Append(String.Join(" │ ", parts.ToArray())).Append("\r\n");
                    continue;
                }
                sb.Append(lines[i].TrimEnd()).Append("\r\n");
            }
            return sb.ToString().TrimEnd('\r', '\n');
        }

        // '<'로 시작한 표 줄이 끝나는 줄 번호(-1 = 표 줄이 아님). 칸 안에서 줄이 바뀌면 '>'로 끝나는 줄까지예요.
        // "<표 1> 공사 개요" 같은 제목 줄이나 닫는 줄이 없는 줄은 뒤 본문까지 한 줄로 뭉치지 않게 해요.
        private static int RowEnd(string[] lines, int start)
        {
            string t = lines[start].Trim();
            if (t.EndsWith(">", StringComparison.Ordinal)) return start;
            int close = t.IndexOf('>');
            if (close >= 0 && t[close + 1] != '<') return -1;
            for (int j = start + 1; j < lines.Length; j++)
            {
                string next = lines[j].Trim();
                if (next.StartsWith("<", StringComparison.Ordinal)) break;
                if (next.EndsWith(">", StringComparison.Ordinal)) return j;
            }
            return t.Contains("><") ? start : -1;   // 미리보기 글이 잘려 안 닫힌 표 줄
        }

        internal static string Squash(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (char c in s)
            {
                if (Char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
                if (space) { sb.Append(' '); space = false; }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }

    // 12/14 자연 이름순: 숫자는 크기대로(10은 9 뒤), 같은 숫자면 자릿수 적은 것 먼저(0 → 0-1 → 00),
    // 숫자 뒤 기호는 빈칸 < 점(.) < 그 밖의 기호(-, _, ( 등) < 글자. 글자는 가나다·대소문자 무시.
    public sealed class NaturalNameComparer : StringComparer
    {
        private static readonly NaturalNameComparer instance = new NaturalNameComparer();
        public static StringComparer Instance { get { return instance; } }

        public override int Compare(string x, string y)
        {
            if (Object.ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;
            int r = Core(x, y);
            if (r != 0) return r;
            return String.CompareOrdinal(x, y) < 0 ? -1 : (x == y ? 0 : 1);
        }

        private static bool Digit(char c) { return c >= '0' && c <= '9' || c >= '０' && c <= '９'; }
        private static int Val(char c) { return c >= '０' ? c - '０' : c - '0'; }
        private static int Rank(char c)
        {
            if (Char.IsWhiteSpace(c)) return 0;
            if (c == '.') return 1;
            if (Char.IsLetter(c)) return 3;
            return 2;
        }

        private static int Core(string x, string y)
        {
            CompareInfo ci = CultureInfo.CurrentCulture.CompareInfo;
            int i = 0, j = 0;
            while (i < x.Length && j < y.Length)
            {
                char a = x[i], b = y[j];
                if (Digit(a) && Digit(b))
                {
                    int si = i, sj = j;
                    while (i < x.Length && Digit(x[i])) i++;
                    while (j < y.Length && Digit(y[j])) j++;
                    int zi = si, zj = sj;
                    while (zi < i - 1 && Val(x[zi]) == 0) zi++;
                    while (zj < j - 1 && Val(y[zj]) == 0) zj++;
                    int li = i - zi, lj = j - zj;
                    if (li != lj) return li < lj ? -1 : 1;
                    for (int k = 0; k < li; k++) { int d = Val(x[zi + k]) - Val(y[zj + k]); if (d != 0) return d < 0 ? -1 : 1; }
                    int wi = i - si, wj = j - sj;
                    if (wi != wj) return wi < wj ? -1 : 1;   // 0 이 00 보다 먼저
                    continue;
                }
                int ra = Digit(a) ? 4 : Rank(a), rb = Digit(b) ? 4 : Rank(b);
                if (ra == 4 || rb == 4)
                {
                    // 숫자와 글자·기호가 만나면: 기호·빈칸 < 숫자 < 글자
                    int ka = ra == 4 ? 25 : (ra == 3 ? 30 : ra), kb = rb == 4 ? 25 : (rb == 3 ? 30 : rb);
                    if (ka != kb) return ka < kb ? -1 : 1;
                }
                if (ra != rb) return ra < rb ? -1 : 1;
                int c = ra == 3 ? ci.Compare(a.ToString(), b.ToString(), CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType) : a.CompareTo(b);
                if (c != 0) return c < 0 ? -1 : 1;
                i++; j++;
            }
            if (i < x.Length) return 1;
            if (j < y.Length) return -1;
            return 0;
        }

        public override bool Equals(string x, string y) { return StringComparer.OrdinalIgnoreCase.Equals(x, y); }
        public override int GetHashCode(string obj) { return StringComparer.OrdinalIgnoreCase.GetHashCode(obj); }
    }

    public partial class Pane
    {
        private Button refreshButton;

        // 칸 윗줄 ↻ 단추: 설정을 켰고 칸이 넉넉할 때만 보여요(← → ↑ 오른쪽)
        private Button MakeRefreshButton()
        {
            refreshButton = MakeBtn("↻", L.T("새로 고침 (F5)"), delegate { if (Current != null) Current.RefreshView(); }, DockStyle.Left);
            refreshButton.Visible = false;
            return refreshButton;
        }

        internal void FitRefreshButton()
        {
            if (refreshButton == null || paneBar == null) return;
            bool show = Merge10.RefreshButton && BarLevel == 0 && paneBar.ClientSize.Width >= Merge10.RefreshMinWidth;
            if (refreshButton.Visible != show) refreshButton.Visible = show;
        }

        // 탭 두 번 누르기: 설정대로 새 탭 / 닫기 / 물어보기
        private void TabDoubleClicked(int i, Point at)
        {
            if (i < 0 || i >= Tabs.TabCount) return;
            switch (Merge10.TabDoubleClick)
            {
                case 1: CloseTabByDoubleClick(i); break;
                case 2:
                    ContextMenuStrip m = MainForm.CreateSkinMenu();
                    m.Closed += delegate { form.BeginInvoke((MethodInvoker)m.Dispose); };
                    m.Items.Add(L.T("같은 폴더로 새 탭"), null, delegate { DuplicateTab(i); });
                    m.Items.Add(L.T("이 탭 닫기"), null, delegate { CloseTabByDoubleClick(i); }).Enabled = !TabIsPinned(i) && Tabs.TabCount > 1;
                    m.Show(Tabs, at);
                    break;
                default: DuplicateTab(i); break;
            }
        }

        private void CloseTabByDoubleClick(int i)
        {
            if (i < 0 || i >= Tabs.TabCount) return;
            if (TabIsPinned(i)) { form.ShowStatus(L.T("고정한 탭은 두 번 눌러도 닫지 않아요. 탭 오른쪽 메뉴에서 고정을 먼저 풀어 주세요.")); return; }
            if (Tabs.TabCount <= 1) { form.ShowStatus(L.T("마지막 탭은 닫지 않아요.")); return; }
            CloseTab(i);
        }
    }

    public partial class MainForm
    {
        // 설정에서 이름순 방식을 바꾸면 지금 보이는 목록을 다시 정렬
        private void ResortForNaturalSort()
        {
            foreach (Pane pane in panes)
                if (pane != null && pane.Current != null) pane.Current.RefreshView();
        }

        private void FitRefreshButtons()
        {
            foreach (Pane pane in panes) if (pane != null) pane.FitRefreshButton();
        }
    }

    internal sealed partial class PreviewPanel
    {
        // 문단(p)·표 줄(tr)·칸(tc)이 있는 본문 조각: docx 본문 · pptx 쪽 · hwpx 구역
        private static bool ParagraphPart(string name)
        {
            return name == "word/document.xml" ||
                (name.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && name.Count(c => c == '/') == 2 ||
                 name.StartsWith("Contents/section", StringComparison.Ordinal) && name.Count(c => c == '/') == 1) &&
                name.EndsWith(".xml", StringComparison.Ordinal);
        }

        // docx(w:)·hwpx(hp:)·pptx(a:)를 이름만 보고 읽어요: p=문단, t=글, tab, br/lineBreak, tr=표 줄, tc=칸.
        // 전에는 글 조각(t)마다 줄을 바꿔 "목\n차"처럼 보였어요. 여러 칸 표 줄은 "칸 │ 칸" 한 줄로.
        private static void AppendParagraphText(byte[] bytes, StringBuilder body)
        {
            var settings = new System.Xml.XmlReaderSettings {
                DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = XmlLimit, IgnoreComments = true
            };
            var doc = new StringBuilder();
            var cells = new Stack<List<string>>();   // 표 줄마다 칸 글 모음
            var cur = new Stack<StringBuilder>();    // 지금 글을 쓰는 곳(문서 또는 칸)
            cur.Push(doc);
            bool inText = false;
            using (var input = new MemoryStream(bytes, false))
            using (var xml = System.Xml.XmlReader.Create(input, settings))
            {
                while (doc.Length < PreviewCharacters * 2 && xml.Read())
                {
                    string name = xml.LocalName;
                    if (xml.NodeType == System.Xml.XmlNodeType.Element)
                    {
                        bool empty = xml.IsEmptyElement;
                        if (name == "tr") cells.Push(new List<string>());
                        else if (name == "tc") cur.Push(new StringBuilder());
                        else if (name == "t" && !empty) inText = true;
                        else if (name == "tab") cur.Peek().Append(' ');
                        else if (name == "br" || name == "lineBreak") cur.Peek().Append("\r\n");
                    }
                    else if (xml.NodeType == System.Xml.XmlNodeType.EndElement)
                    {
                        if (name == "t") inText = false;
                        else if (name == "p") EndLine(cur.Peek());
                        else if (name == "tc" && cur.Count > 1)
                        {
                            string cell = cur.Pop().ToString().Trim();
                            if (cells.Count > 0) cells.Peek().Add(cell);
                        }
                        else if (name == "tr" && cells.Count > 0)
                        {
                            List<string> row = cells.Pop();
                            row.RemoveAll(x => x.Length == 0);
                            if (row.Count == 0) continue;
                            // 칸이 하나뿐인 줄은 글 상자(문서 틀)라서 그대로, 여러 칸이면 한 줄로
                            string line = row.Count == 1 ? row[0] : String.Join(" │ ", row.Select(Merge10.Squash).ToArray());
                            StringBuilder target = cur.Peek();
                            EndLine(target);
                            target.Append(line).Append("\r\n");
                        }
                    }
                    else if (inText && (xml.NodeType == System.Xml.XmlNodeType.Text || xml.NodeType == System.Xml.XmlNodeType.CDATA ||
                        xml.NodeType == System.Xml.XmlNodeType.SignificantWhitespace || xml.NodeType == System.Xml.XmlNodeType.Whitespace))
                        cur.Peek().Append(xml.Value);
                }
            }
            // 줄 끝 빈칸 지우고, 빈 줄은 하나까지만
            var lines = doc.ToString().Replace("\r\n", "\n").Split('\n');
            var text = new StringBuilder(doc.Length);
            int blank = 0;
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                if (line.Length == 0) { if (text.Length > 0 && ++blank == 1) text.Append("\r\n"); continue; }
                blank = 0;
                text.Append(line).Append("\r\n");
            }
            string result = text.ToString().Trim('\r', '\n');
            if (result.Length == 0) return;
            if (body.Length > 0 && body[body.Length - 1] != '\n') body.AppendLine();
            int length = Math.Min(result.Length, PreviewCharacters - body.Length);
            if (length <= 0) return;
            if (length < result.Length && Char.IsHighSurrogate(result[length - 1])) length--;
            body.Append(result, 0, length).AppendLine();
        }

        private static void EndLine(StringBuilder b)
        {
            if (b.Length > 0 && b[b.Length - 1] != '\n') b.Append("\r\n");
        }
    }

    internal sealed partial class SearchWindow
    {
        // 끊긴 바로 가기: 검색 결과 중 같은 이름 파일(C:에 있는 것만 확인)
        private string SameNameResult(string name)
        {
            if (String.IsNullOrEmpty(name) || results == null) return null;
            foreach (SearchEntry entry in results)
            {
                if (entry == null || !String.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                if (SlowGuard.IsSystemPath(entry.Path) && File.Exists(entry.Path)) return entry.Path;
            }
            return null;
        }

        // 검색 미리보기 폭이 거의 최소(130 이하)로 저장돼 있으면 한 번 300으로 넓혀요
        internal static int FixNarrowPreview(int width) { return width <= 130 ? 300 : width; }
    }
}
