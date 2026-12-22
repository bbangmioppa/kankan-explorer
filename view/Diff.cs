using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace KanKanView
{
    // 비교: 두 문서에서 다른 글자. 글자 차례대로 견주므로(줄이 밀려도) 바뀐 글자만 나온다.
    sealed class DiffResult
    {
        public readonly Dictionary<int, List<RectangleF>> Left = new Dictionary<int, List<RectangleF>>(), Right = new Dictionary<int, List<RectangleF>>();
        int count, skipped; bool rough; readonly SortedSet<int> pages = new SortedSet<int>();

        public string HowMany { get { return count == 0 ? " · 다른 곳 없음" : " · 다른 곳 " + count + "군데"; } }
        // kind 1 PDF·한글, 2 엑셀, 3 글 화면
        public string Where(int kind)
        {
            string s = count == 0 || kind == 3 ? "" : " · 다른 곳: " + string.Join("·", pages.Take(6).Select(p => (p + 1).ToString()).ToArray()) + (pages.Count > 6 ? "…" : "") + (kind == 2 ? "번째 시트" : "쪽");
            return s + (skipped > 0 ? " · 글자 없는 " + skipped + "쪽은 뺌" : "") + (rough ? " · 줄 단위로 표시" : "");
        }
        static void Put(Dictionary<int, List<RectangleF>> to, int page, RectangleF r)
        {
            List<RectangleF> l; if (!to.TryGetValue(page, out l)) to[page] = l = new List<RectangleF>();
            int n = l.Count - 1;
            if (n >= 0 && Math.Abs(l[n].Y - r.Y) < r.Height * 0.3f && r.X >= l[n].X && r.X - l[n].Right < r.Height * 0.6f) l[n] = RectangleF.Union(l[n], r); else l.Add(r);
        }

        public static DiffResult Cells(List<List<OcrLine>> a, List<List<OcrLine>> b)
        {
            var res = new DiffResult();
            Func<List<List<OcrLine>>, int, Dictionary<string, OcrLine>> sheet = (d, p) => p < d.Count && d[p] != null ? d[p].GroupBy(l => l.Key).ToDictionary(g => g.Key, g => g.First()) : new Dictionary<string, OcrLine>();
            for (int p = 0; p < Math.Max(a.Count, b.Count); p++)
            {
                var x = sheet(a, p); var y = sheet(b, p);
                foreach (string k in x.Keys.Union(y.Keys))
                {
                    OcrLine l, r; x.TryGetValue(k, out l); y.TryGetValue(k, out r);
                    if (l != null && r != null && l.Text == r.Text) continue;
                    res.count++; res.pages.Add(p);
                    if (l != null) Put(res.Left, p, l.Area);
                    if (r != null) Put(res.Right, p, r.Area);
                }
            }
            return res;
        }

        sealed class Ch { public string T; public int Page, Line; public RectangleF Box; }
        static List<Ch> Flat(List<List<OcrLine>> doc)
        {
            var o = new List<Ch>(); int line = 0;
            for (int p = 0; p < doc.Count; p++)
                if (doc[p] != null) foreach (var l in doc[p]) { line++; foreach (var w in l.Words) if (w.Text.Trim().Length > 0) o.Add(new Ch { T = w.Text, Page = p, Line = line, Box = w.Box }); }
            return o;
        }

        public static DiffResult Text(List<List<OcrLine>> a, List<List<OcrLine>> b)
        {
            var res = new DiffResult { skipped = a.Count(p => p == null) + b.Count(p => p == null) };
            List<Ch> x = Flat(a), y = Flat(b);
            var hunks = Hunks(x.Select(c => c.T).ToArray(), y.Select(c => c.T).ToArray());
            if (hunks == null) { res.rough = true; res.Lines(x, y); return res; }
            // 우연히 맞은 한두 글자는 붙여서 한 군데로
            var merged = new List<int[]>();
            foreach (var h in hunks)
            {
                var last = merged.LastOrDefault();
                if (last != null && h[0] - last[1] <= 2 && h[2] - last[3] <= 2) { last[1] = h[1]; last[3] = h[3]; } else merged.Add(h);
            }
            for (int i = 0; i < merged.Count; i++) Slide(x, y, merged[i], i + 1 < merged.Count ? merged[i + 1] : null);
            foreach (var h in merged)
            {
                res.count++; res.pages.Add(x.Count == 0 ? 0 : x[Math.Min(h[0], x.Count - 1)].Page);
                Mark(res.Left, x, h[0], h[1]); Mark(res.Right, y, h[2], h[3]);
            }
            return res;
        }

        // 통째로 더해지거나 빠진 글: 같은 뜻이면 줄 첫머리에서 시작하게 옮긴다(예: "번째 줄…20" 대신 "20 번째 줄…")
        static void Slide(List<Ch> x, List<Ch> y, int[] h, int[] next)
        {
            int o = h[0] == h[1] ? 2 : h[2] == h[3] ? 0 : -1; if (o < 0) return;
            var c = o == 2 ? y : x; int a = h[o], b = h[o + 1], end = next == null ? c.Count : next[o];
            for (int by = 0; ; by++)
            {
                if (a + by == 0 || c[a + by].Line != c[a + by - 1].Line) { for (int k = 0; k < 4; k++) h[k] += by; return; }
                if (b + by >= end || c[a + by].T != c[b + by].T) return;
            }
        }

        static void Mark(Dictionary<int, List<RectangleF>> to, List<Ch> c, int from, int end)
        {
            for (int i = from; i < end; i++) Put(to, c[i].Page, c[i].Box);
            if (from != end || c.Count == 0) return;                          // 이쪽에는 없는 글: 빠진 자리에 가는 줄
            var at = c[Math.Max(0, Math.Min(c.Count - 1, from - 1))]; var r = at.Box;
            if (r.Width == 1 && r.Height == 1) return;                        // 글 화면은 글자 사이에 줄을 못 그어 상대 쪽만 표시
            float thin = r.Width * 0.22f;
            Put(to, at.Page, new RectangleF(from == 0 ? r.X : r.Right - thin, r.Y, thin, r.Height));
        }

        // 너무 많이 다르면: 상대 문서에 없는 줄만
        void Lines(List<Ch> x, List<Ch> y)
        {
            Func<IGrouping<int, Ch>, string> say = g => string.Concat(g.Select(k => k.T).ToArray());
            var both = new[] { x.GroupBy(k => k.Line).ToList(), y.GroupBy(k => k.Line).ToList() };
            for (int side = 0; side < 2; side++)
            {
                var bag = new Dictionary<string, int>(); int n;
                foreach (var g in both[1 - side]) { string s = say(g); bag.TryGetValue(s, out n); bag[s] = n + 1; }
                foreach (var g in both[side])
                {
                    string s = say(g); if (bag.TryGetValue(s, out n) && n > 0) { bag[s] = n - 1; continue; }
                    if (side == 0) pages.Add(g.First().Page);
                    count++; foreach (var k in g) Put(side == 0 ? Left : Right, k.Page, k.Box);
                }
            }
        }

        // Myers O(ND). {a시작,a끝,b시작,b끝}. 다른 글자가 3000개를 넘으면 null
        static List<int[]> Hunks(string[] a, string[] b)
        {
            int pre = 0, n = a.Length, m = b.Length;
            while (pre < n && pre < m && a[pre] == b[pre]) pre++;
            while (n > pre && m > pre && a[n - 1] == b[m - 1]) { n--; m--; }
            int N = n - pre, M = m - pre, max = Math.Min(3000, N + M); var made = new List<int[]>();
            if (N == 0 && M == 0) return made;
            if (N == 0 || M == 0) { made.Add(new[] { pre, n, pre, m }); return made; }
            var v = new int[2 * max + 3]; int o = max + 1, found = -1; var trace = new List<int[]>();
            for (int d = 0; d <= max && found < 0; d++)
            {
                for (int k = -d; k <= d; k += 2)
                {
                    int x = k == -d || k != d && v[o + k - 1] < v[o + k + 1] ? v[o + k + 1] : v[o + k - 1] + 1, y = x - k;
                    while (x < N && y < M && y >= 0 && a[pre + x] == b[pre + y]) { x++; y++; }
                    v[o + k] = x;
                    if (x >= N && y >= M) { found = d; break; }
                }
                var keep = new int[2 * d + 1]; Array.Copy(v, o - d, keep, 0, keep.Length); trace.Add(keep);
            }
            if (found < 0) return null;
            int cx = N, cy = M; var back = new List<int[]>();
            for (int d = found; d > 0; d--)
            {
                var p = trace[d - 1]; int k = cx - cy, half = d - 1;
                Func<int, int> at = q => Math.Abs(q) > half ? -1 : p[q + half];
                bool down = k == -d || k != d && at(k - 1) < at(k + 1);
                int pk = down ? k + 1 : k - 1, px = at(pk), py = px - pk;
                back.Add(down ? new[] { px, px, py, py + 1 } : new[] { px, px + 1, py, py });
                cx = px; cy = py;
            }
            back.Reverse();
            foreach (var e in back)
            {
                var last = made.LastOrDefault();
                if (last != null && last[1] == e[0] + pre && last[3] == e[2] + pre) { last[1] = e[1] + pre; last[3] = e[3] + pre; }
                else made.Add(new[] { e[0] + pre, e[1] + pre, e[2] + pre, e[3] + pre });
            }
            return made;
        }
    }
}
