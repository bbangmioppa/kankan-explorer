using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KanKanView
{
    // v1.26.3 엑셀의 숫자 서식 풀이: 천 단위로 줄이기(#,##0,) · 앞의 0(00000) · 단위 글자("원"·㎡) · 사이 글자(000-0000) · 분수(# ?/?) · 음수 모양(▲) · 지수
    // 못 푸는 서식이면 null → 부르는 쪽이 예전처럼 보여 준다
    static class NumFmt
    {
        public static string BuiltIn(int id)
        {
            switch (id)
            {
                case 1: return "0"; case 2: return "0.00"; case 3: case 37: case 38: return "#,##0"; case 4: case 39: case 40: return "#,##0.00";
                case 9: return "0%"; case 10: return "0.00%"; case 11: return "0.00E+00"; case 12: return "# ?/?"; case 13: return "# ??/??"; case 48: return "##0.0E+0";
            }
            return null;
        }

        sealed class Part { public char K; public string V; public Part(char k, string v) { K = k; V = v; } }      // K: t=글자 그대로, 9=숫자 자리(0 # ?), . , % / E

        public static string Show(double value, string code)
        {
            if (string.IsNullOrEmpty(code) || double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) >= 1e21) return null;
            var all = Split(code); if (all.Count > 4) return null;
            var nums = all.Take(3).ToList(); bool strip; string sec = Pick(value, nums, out strip); if (sec == null) return null;
            List<Part> parts = Cut(sec); if (parts == null) return null;
            double v = strip ? Math.Abs(value) : value; bool minus = v < 0; v = Math.Abs(v); bool zero;
            if (parts.Any(p => p.K == 'G')) { if (parts.Count == 1) return null; zero = v == 0; return ((minus ? "-" : "") + string.Concat(parts.Select(p => p.K == 'G' ? v.ToString(v >= 10000 ? "#,##0.######" : "0.######", CultureInfo.InvariantCulture) : p.V))).Trim(); }
            string s = parts.All(p => p.K == 't') ? Lit(parts, v, out zero) : parts.Any(p => p.K == '/') ? Fraction(parts, v, out zero) : parts.Any(p => p.K == 'E') ? Power(parts, v, out zero) : Plain(parts, v, out zero);
            return s == null ? null : ((minus && !zero ? "-" : "") + s.Trim());
        }
        static string Lit(List<Part> parts, double v, out bool zero) { zero = v == 0; return string.Concat(parts.Select(p => p.V)); }

        // 따옴표·역슬래시·괄호 안의 ; 는 나누지 않는다
        static List<string> Split(string code)
        {
            var list = new List<string>(); var sb = new StringBuilder(); bool quote = false, box = false;
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                if (!quote && !box && (c == '\\' || c == '_' || c == '*') && i + 1 < code.Length) { sb.Append(c).Append(code[++i]); continue; }
                if (c == '"' && !box) quote = !quote; else if (!quote && c == '[') box = true; else if (!quote && c == ']') box = false;
                if (c == ';' && !quote && !box) { list.Add(sb.ToString()); sb.Clear(); } else sb.Append(c);
            }
            list.Add(sb.ToString()); return list;
        }

        // strip = 음수 부호를 서식이 대신 나타냄
        static string Pick(double v, List<string> s, out bool strip)
        {
            strip = false; var when = s.Select(Condition).ToList();
            if (when.Any(w => w != null))
            {
                for (int i = 0; i < s.Count; i++) if (when[i] == null || when[i](v)) { strip = v < 0 && i > 0 && when[i] == null && s.Count == 2 && when[0](0); return s[i]; }
                return null;
            }
            if (s.Count == 1) return s[0];
            if (v < 0) { strip = true; return s[1]; }
            return v == 0 && s.Count > 2 ? s[2] : s[0];
        }
        static Func<double, bool> Condition(string s)
        {
            for (int i = s.IndexOf('['); i >= 0; i = s.IndexOf('[', i + 1))
            {
                int e = s.IndexOf(']', i); if (e < 0) return null; string t = s.Substring(i + 1, e - i - 1), op = new string(t.TakeWhile(c => "<>=".IndexOf(c) >= 0).ToArray()); double n;
                if (op.Length == 0 || !double.TryParse(t.Substring(op.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out n)) continue;
                switch (op) { case "<": return v => v < n; case "<=": return v => v <= n; case ">": return v => v > n; case ">=": return v => v >= n; case "=": return v => v == n; case "<>": return v => v != n; }
            }
            return null;
        }

        static List<Part> Cut(string s)
        {
            var list = new List<Part>();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') { int e = s.IndexOf('"', i + 1); if (e < 0) e = s.Length; list.Add(new Part('t', s.Substring(i + 1, e - i - 1))); i = e; }
                else if (c == '\\') { if (++i < s.Length) list.Add(new Part('t', s[i].ToString())); }
                else if (c == '_') { i++; list.Add(new Part('t', " ")); }
                else if (c == '*') i++;
                else if (c == '[')
                {
                    int e = s.IndexOf(']', i); if (e < 0) return null; string t = s.Substring(i + 1, e - i - 1); i = e;
                    if (t.StartsWith("$")) { int d = t.LastIndexOf('-'); t = d > 0 ? t.Substring(1, d - 1) : t.Substring(1); if (t.Length > 0) list.Add(new Part('t', t)); }
                }
                else if (c == '0' || c == '#' || c == '?') list.Add(new Part('9', c.ToString()));
                else if (c == '.' || c == ',' || c == '%' || c == '/') list.Add(new Part(c, c.ToString()));
                else if ((c == 'E' || c == 'e') && i + 1 < s.Length && (s[i + 1] == '+' || s[i + 1] == '-')) { list.Add(new Part('E', s[i + 1].ToString())); i++; }
                else if (string.Compare(s, i, "General", 0, 7, StringComparison.OrdinalIgnoreCase) == 0) { list.Add(new Part('G', "")); i += 6; }
                else if (c == '@' || "ymdhsYMDHS".IndexOf(c) >= 0) return null;      // 글자·날짜 서식
                else list.Add(new Part('t', c.ToString()));
            }
            return list;
        }

        static string Plain(List<Part> p, double v, out bool zero)
        {
            int dot = p.FindIndex(x => x.K == '.'), end = dot < 0 ? p.Count : dot, last = -1, first = -1;
            for (int i = 0; i < end; i++) if (p[i].K == '9') { if (first < 0) first = i; last = i; }
            // 마지막 숫자 자리 바로 뒤의 쉼표 = 1000씩 줄이기, 숫자 자리 사이의 쉼표 = 세 자리마다 쉼표
            int scale = 0; bool group = false; var use = new List<Part>(); int at = -1, fracLast = p.FindLastIndex(x => x.K == '9');
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].K == ',') { if (i < last && i > first && first >= 0) { group = true; continue; } if (i > 0 && (i > last && last >= 0 && i < end && Run(p, last, i) || i > fracLast && dot >= 0 && fracLast > dot && Run(p, fracLast, i))) { scale++; continue; } use.Add(new Part('t', ",")); continue; }
                if (p[i].K == '.') { if (at >= 0) { use.Add(new Part('t', ".")); continue; } at = use.Count; } use.Add(p[i]);
            }
            int places = at < 0 ? 0 : use.Skip(at).Count(x => x.K == '9'); if (places > 15) return Null(out zero);
            decimal d = (decimal)v; for (int i = 0; i < scale; i++) d /= 1000; foreach (var x in p) if (x.K == '%') d *= 100;
            d = Math.Round(d, places, MidpointRounding.AwayFromZero); zero = d == 0;
            string digits = decimal.Truncate(d).ToString(CultureInfo.InvariantCulture), frac = places == 0 ? "" : (d - decimal.Truncate(d)).ToString("0." + new string('0', places), CultureInfo.InvariantCulture).Substring(2); if (digits == "0") digits = "";
            var left = at < 0 ? use : use.Take(at).ToList(); string head = Fill(left, digits, group);
            if (at < 0) return head; if (left.All(x => x.K != '9')) head += digits;
            var tail = new StringBuilder("."); int n = 0;
            foreach (var x in use.Skip(at + 1))
            {
                if (x.K != '9') { tail.Append(x.V); continue; }
                bool rest = frac.Substring(n).All(c => c == '0'); tail.Append(rest && x.V != "0" ? (x.V == "?" ? " " : "") : frac[n].ToString()); n++;
            }
            return head + tail;
        }
        static string Null(out bool zero) { zero = false; return null; }
        static bool Run(List<Part> p, int from, int to) { for (int i = from + 1; i < to; i++) if (p[i].K != ',') return false; return true; }
        // 숫자를 오른쪽 자리부터 채운다. 맨 왼쪽 자리는 남은 숫자를 모두 받는다
        static string Fill(List<Part> p, string digits, bool group)
        {
            int first = p.FindIndex(x => x.K == '9'), n = 0; var back = new List<string>();
            Action<char> put = c => { if (group && n > 0 && n % 3 == 0) back.Add(c == ' ' ? " " : ","); back.Add(c.ToString()); n++; };
            for (int i = p.Count - 1; i >= 0; i--)
            {
                if (p[i].K != '9') { back.Add(p[i].V); continue; }
                if (n < digits.Length) put(digits[digits.Length - 1 - n]); else if (p[i].V == "0") put('0'); else if (p[i].V == "?") put(' ');
                if (i == first) while (n < digits.Length) put(digits[digits.Length - 1 - n]);
            }
            back.Reverse(); return string.Concat(back);
        }

        static string Fraction(List<Part> p, double v, out bool zero)
        {
            int slash = p.FindIndex(x => x.K == '/'), up = slash; while (up > 0 && p[up - 1].K == '9') up--; if (up == slash) return Null(out zero);
            int down = slash + 1; string den = ""; while (down < p.Count && (p[down].K == '9' || p[down].K == 't' && p[down].V.Length == 1 && char.IsDigit(p[down].V[0]))) den += p[down++].V;
            int size = den.Length, best = 1; if (size == 0 || size > 4) return Null(out zero); bool whole = p.Take(up).Any(x => x.K == '9'); foreach (var x in p) if (x.K == '%') v *= 100;
            double part = whole ? v - Math.Floor(v) : v; long big = whole ? (long)Math.Floor(v) : 0;
            if (den.Any(c => c >= '1' && c <= '9')) best = int.Parse(new string(den.Select(c => char.IsDigit(c) ? c : '0').ToArray()));
            else { double gap = double.MaxValue; for (int d = 1, most = (int)Math.Pow(10, size) - 1; d <= most; d++) { double g = Math.Abs(part - Math.Round(part * d) / d); if (g < gap - 1e-12) { gap = g; best = d; } } }
            long num = (long)Math.Round(part * best, MidpointRounding.AwayFromZero); if (whole && num == best) { big++; num = 0; } zero = big == 0 && num == 0;
            string head = whole ? Fill(p.Take(up).ToList(), big == 0 ? num == 0 ? "0" : "" : big.ToString(CultureInfo.InvariantCulture), false) : string.Concat(p.Take(up).Select(x => x.V)), tail = string.Concat(p.Skip(down).Select(x => x.V));
            return whole && num == 0 ? head.TrimEnd() + tail : head + num + "/" + best + tail;
        }

        static string Power(List<Part> p, double v, out bool zero)
        {
            int e = p.FindIndex(x => x.K == 'E'), dot = p.FindIndex(x => x.K == '.'); if (dot > e) return Null(out zero);
            int step = Math.Max(1, p.Take(dot < 0 ? e : dot).Count(x => x.K == '9')), places = dot < 0 ? 0 : p.Skip(dot).Take(e - dot).Count(x => x.K == '9'), end = e + 1; while (end < p.Count && p[end].K == '9') end++;
            if (places > 15 || p.Take(e).Any(x => x.K == ',' || x.K == '%')) return Null(out zero);
            int pow = v == 0 ? 0 : (int)Math.Floor(Math.Log10(v) + 1e-12); if (step > 1) pow = (int)Math.Floor(pow / (double)step) * step;
            double m = Math.Round(v / Math.Pow(10, pow), places, MidpointRounding.AwayFromZero); if (m >= Math.Pow(10, step)) { pow += step; m = Math.Round(v / Math.Pow(10, pow), places, MidpointRounding.AwayFromZero); } zero = m == 0;
            bool z; string head = Plain(p.Take(e).ToList(), m, out z);
            return head + "E" + (pow < 0 ? "-" : p[e].V == "+" ? "+" : "") + Math.Abs(pow).ToString(new string('0', Math.Max(1, end - e - 1)), CultureInfo.InvariantCulture) + string.Concat(p.Skip(end).Select(x => x.V));
        }
    }
}
