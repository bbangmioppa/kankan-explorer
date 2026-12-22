using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace KanKanView
{
    // PDF 안의 실제 글자와 위치를 읽는다(바깥 프로그램 없이). 한글 쪽 그림도 rhwp 가 만든 PDF 라 같은 길로 읽힌다.
    // 글자 정보가 없는 쪽(스캔)이거나 글꼴을 글자로 바꿀 수 없으면 null → 부르는 쪽이 글자 인식(OCR)을 쓴다.
    sealed class PdfText
    {
        static readonly ConditionalWeakTable<byte[], PdfText> docs = new ConditionalWeakTable<byte[], PdfText>();

        public static List<OcrLine> Page(byte[] bytes, int page)
        {
            PdfText d = docs.GetValue(bytes, b => new PdfText(b));
            lock (d)
            {
                try { d.Open(); return d.pages == null || page >= d.pages.Count ? null : d.Read(d.pages[page]); }
                catch (Exception e) { View.Log("pdf 글자 " + (page + 1) + "쪽: " + e.GetType().Name + " " + e.Message); return null; }
            }
        }

        // ── PDF 값 ──
        sealed class Name { public string V; }
        sealed class Ref { public int N; }
        sealed class Op { public string V; }
        sealed class Str { public Dict D; public int At; public byte[] Src; }
        sealed class Dict : Dictionary<string, object> { }

        readonly byte[] b;
        readonly Dictionary<int, int> where = new Dictionary<int, int>();                 // 번호 → 파일 안 자리
        readonly Dictionary<int, object> loaded = new Dictionary<int, object>();
        readonly HashSet<int> loading = new HashSet<int>();
        readonly Dictionary<object, FontInfo> fonts = new Dictionary<object, FontInfo>();
        List<Dict> pages; bool opened;

        PdfText(byte[] bytes) { b = bytes; }

        void Open()
        {
            if (opened) return;
            opened = true;
            // 색인(xref)이 깨진 PDF 도 있어서 "번호 0 obj"를 직접 훑는다. 뒤에 나온 것이 이긴다(고쳐 저장한 PDF).
            for (int i = 4; i + 3 <= b.Length; i++)
            {
                if (b[i] != 'o' || b[i + 1] != 'b' || b[i + 2] != 'j') continue;
                int j = i - 1;
                if (!White(b[j])) continue;
                while (j > 0 && White(b[j])) j--;
                int g = j; while (j >= 0 && b[j] >= '0' && b[j] <= '9') j--;
                if (j == g || j < 1 || !White(b[j])) continue;
                while (j > 0 && White(b[j])) j--;
                int e = j, n = 0; while (j >= 0 && b[j] >= '0' && b[j] <= '9') j--;
                if (j == e || e - j > 9) continue;
                for (int k = j + 1; k <= e; k++) n = n * 10 + b[k] - '0';
                where[n] = i + 3;
            }
            if (Find("/Encrypt") >= 0) { View.Log("pdf 글자: 암호가 걸린 PDF → 글자 인식으로"); return; }
            foreach (int n in where.Keys.ToList())
            {
                int at = where[n], end = Math.Min(b.Length, at + 400);
                if (IndexOf(b, "/ObjStm", at, end) < 0) continue;
                var s = Load(n) as Str; if (s == null || NameOf(s.D, "Type") != "ObjStm") continue;
                byte[] data = Decode(s); if (data == null) continue;
                int count = (int)Num(Get(s.D, "N")), first = (int)Num(Get(s.D, "First"));
                var p = new Lexer(data, 0, this); var heads = new List<int>();
                for (int k = 0; k < count * 2; k++) heads.Add((int)Num(p.Next()));
                for (int k = 0; k < count; k++) if (!where.ContainsKey(heads[2 * k])) loaded[heads[2 * k]] = new Lexer(data, first + heads[2 * k + 1], this).Value();
            }
            Dict root = null;
            foreach (int n in where.Keys.Concat(loaded.Keys).Distinct().OrderBy(x => x).ToList())
            {
                object o; try { o = Load(n); } catch { continue; }
                var d = o as Dict;
                if (d != null && NameOf(d, "Type") == "Catalog" && d.ContainsKey("Pages")) root = d;
            }
            if (root == null) return;
            pages = new List<Dict>();
            Walk(Get(root, "Pages") as Dict, new Dict(), 0);
        }

        void Walk(Dict node, Dict inherit, int depth)
        {
            if (node == null || depth > 40 || pages.Count > 20000) return;
            var mine = new Dict(); foreach (var p in inherit) mine[p.Key] = p.Value;
            foreach (string k in new[] { "Resources", "MediaBox", "CropBox", "Rotate" }) if (node.ContainsKey(k)) mine[k] = node[k];
            var kids = Get(node, "Kids") as List<object>;
            if (kids != null) { foreach (var k in kids) Walk(Deref(k) as Dict, mine, depth + 1); return; }
            foreach (var p in mine) if (!node.ContainsKey(p.Key)) node[p.Key] = p.Value;
            pages.Add(node);
        }

        static bool White(byte c) { return c == 32 || c == 10 || c == 13 || c == 9 || c == 12 || c == 0; }
        int Find(string s) { return IndexOf(b, s, 0, b.Length); }
        static int IndexOf(byte[] a, string s, int from, int to)
        {
            for (int i = from; i + s.Length <= to; i++) { int k = 0; while (k < s.Length && a[i + k] == s[k]) k++; if (k == s.Length) return i; }
            return -1;
        }

        object Load(int n)
        {
            object o; int at;
            if (loaded.TryGetValue(n, out o)) return o;
            if (!where.TryGetValue(n, out at) || !loading.Add(n)) return null;
            try { o = new Lexer(b, at, this).Value(); loaded[n] = o; return o; }
            finally { loading.Remove(n); }
        }
        object Deref(object o) { for (int i = 0; i < 20; i++) { var r = o as Ref; if (r == null) return o; o = Load(r.N); } return null; }
        object Get(Dict d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? Deref(o) : null; }
        string NameOf(Dict d, string k) { var n = Get(d, k) as Name; return n == null ? null : n.V; }
        static double Num(object o) { return o is double ? (double)o : 0; }
        static Dict DictOf(object o) { var s = o as Str; return s != null ? s.D : o as Dict; }

        // ── 낱말 자르기 ──
        sealed class Lexer
        {
            readonly byte[] a; public int I; readonly PdfText doc;
            public Lexer(byte[] data, int at, PdfText d) { a = data; I = at; doc = d; }
            static bool Edge(byte c) { return White(c) || c == '(' || c == ')' || c == '<' || c == '>' || c == '[' || c == ']' || c == '/' || c == '%' || c == '{' || c == '}'; }
            void Skip()
            {
                while (I < a.Length)
                {
                    if (White(a[I])) I++;
                    else if (a[I] == '%') while (I < a.Length && a[I] != 10 && a[I] != 13) I++;
                    else break;
                }
            }
            static readonly object EndArray = new object(), EndDict = new object();
            public bool End { get { Skip(); return I >= a.Length; } }

            public object Next()
            {
                Skip();
                if (I >= a.Length) return null;
                byte c = a[I];
                if (c == '/')
                {
                    int s = ++I; while (I < a.Length && !Edge(a[I])) I++;
                    var sb = new StringBuilder();
                    for (int k = s; k < I; k++)
                    {
                        if (a[k] == '#' && k + 2 < I) { int h = Hex(a[k + 1]) * 16 + Hex(a[k + 2]); sb.Append((char)h); k += 2; }
                        else sb.Append((char)a[k]);
                    }
                    return new Name { V = sb.ToString() };
                }
                if (c == '(') return Text();
                if (c == '<')
                {
                    if (I + 1 < a.Length && a[I + 1] == '<')
                    {
                        I += 2; var d = new Dict();
                        while (true)
                        {
                            object k = Next();
                            if (k == null || k == EndDict) break;
                            var n = k as Name; if (n == null) continue;
                            object v = Value(); if (v == EndDict) break;
                            d[n.V] = v;
                        }
                        return d;
                    }
                    I++; var raw = new List<byte>(); int hi = -1;
                    while (I < a.Length && a[I] != '>') { int h = Hex(a[I++]); if (h < 0) continue; if (hi < 0) hi = h; else { raw.Add((byte)(hi * 16 + h)); hi = -1; } }
                    I++; if (hi >= 0) raw.Add((byte)(hi * 16));
                    return raw.ToArray();
                }
                if (c == '>') { I += I + 1 < a.Length && a[I + 1] == '>' ? 2 : 1; return EndDict; }
                if (c == '[')
                {
                    I++; var list = new List<object>();
                    while (true) { object v = Value(); if (v == EndArray || v == EndDict || v == null && I >= a.Length) break; list.Add(v); }
                    return list;
                }
                if (c == ']') { I++; return EndArray; }
                if (c == '{' || c == '}' || c == ')') { I++; return new Op { V = ((char)c).ToString() }; }
                int st = I; while (I < a.Length && !Edge(a[I])) I++;
                if (I == st) { I++; return new Op { V = "" }; }
                string w = Encoding.ASCII.GetString(a, st, I - st); double num;
                if ((c >= '0' && c <= '9' || c == '-' || c == '+' || c == '.') && double.TryParse(w.Replace("--", "-"), NumberStyles.Float, CultureInfo.InvariantCulture, out num)) return num;
                if (w == "true") return true; if (w == "false") return false;
                return new Op { V = w };
            }

            // 값 하나(참조 "12 0 R", 흐름 "<<…>> stream" 까지)
            public object Value()
            {
                object v = Next();
                if (v is double && (double)v >= 0 && (double)v == Math.Floor((double)v))
                {
                    int back = I; object g = Next();
                    if (g is double) { var r = Next() as Op; if (r != null && r.V == "R") return new Ref { N = (int)(double)v }; }
                    I = back; return v;
                }
                var d = v as Dict;
                if (d != null)
                {
                    int back = I; var o = Next() as Op;
                    if (o != null && o.V == "stream") { if (I < a.Length && a[I] == 13) I++; if (I < a.Length && a[I] == 10) I++; return new Str { D = d, At = I, Src = a }; }
                    I = back;
                }
                var op = v as Op;
                return op != null && op.V == "null" ? null : v;
            }

            static int Hex(byte c) { return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1; }

            byte[] Text()
            {
                var o = new List<byte>(); int depth = 1; I++;
                while (I < a.Length)
                {
                    byte c = a[I++];
                    if (c == '(') depth++;
                    else if (c == ')') { if (--depth == 0) break; }
                    else if (c == '\\' && I < a.Length)
                    {
                        c = a[I++];
                        if (c == 'n') c = 10; else if (c == 'r') c = 13; else if (c == 't') c = 9; else if (c == 'b') c = 8; else if (c == 'f') c = 12;
                        else if (c >= '0' && c <= '7') { int v = c - '0'; for (int k = 0; k < 2 && I < a.Length && a[I] >= '0' && a[I] <= '7'; k++) v = v * 8 + a[I++] - '0'; c = (byte)v; }
                        else if (c == 13) { if (I < a.Length && a[I] == 10) I++; continue; }
                        else if (c == 10) continue;
                    }
                    o.Add(c);
                }
                return o.ToArray();
            }

            // 본문 속 그림(BI … ID … EI) 건너뛰기
            public void SkipInline()
            {
                while (I + 2 < a.Length && !(a[I] == 'I' && a[I + 1] == 'D' && White(a[I + 2]))) I++;
                I += 3;
                while (I + 2 < a.Length && !(White(a[I - 1]) && a[I] == 'E' && a[I + 1] == 'I' && (I + 2 >= a.Length || Edge(a[I + 2])))) I++;
                I += 2;
            }
        }

        // ── 흐름 풀기 ──
        byte[] Decode(Str s)
        {
            int len = (int)Num(Get(s.D, "Length"));
            if (len <= 0 || s.At + len > s.Src.Length || IndexOf(s.Src, "endstream", s.At + len, Math.Min(s.Src.Length, s.At + len + 20)) < 0)
            { int e = IndexOf(s.Src, "endstream", s.At, s.Src.Length); if (e < 0) return null; len = e - s.At; }
            byte[] data = new byte[len]; Buffer.BlockCopy(s.Src, s.At, data, 0, len);
            object f = Get(s.D, "Filter"), parm = Get(s.D, "DecodeParms");
            var filters = f is Name ? new List<object> { f } : f as List<object> ?? new List<object>();
            var parms = parm as List<object>;
            for (int i = 0; i < filters.Count; i++)
            {
                string n = ((Name)Deref(filters[i])).V;
                var p = DictOf(Deref(parms != null ? (i < parms.Count ? parms[i] : null) : parm));
                if (n == "FlateDecode" || n == "Fl") data = Predict(Inflate(data), p);
                else if (n == "ASCIIHexDecode" || n == "AHx") data = (byte[])new Lexer(Encoding.ASCII.GetBytes("<" + Encoding.ASCII.GetString(data).TrimEnd('>', '\r', '\n', ' ') + ">"), 0, this).Next();
                else if (n == "ASCII85Decode" || n == "A85") data = A85(data);
                else return null;       // 글 흐름에 안 쓰이는 방식
            }
            return data;
        }
        static byte[] Inflate(byte[] z)
        {
            var o = new MemoryStream();
            if (z.Length < 3) return new byte[0];
            try { using (var d = new DeflateStream(new MemoryStream(z, 2, z.Length - 2), CompressionMode.Decompress)) { var buf = new byte[65536]; int n; while ((n = d.Read(buf, 0, buf.Length)) > 0) { o.Write(buf, 0, n); if (o.Length > 200L << 20) break; } } }
            catch (InvalidDataException) { }      // 끝이 잘린 흐름: 푼 데까지만
            return o.ToArray();
        }
        byte[] Predict(byte[] d, Dict p)
        {
            int kind = p == null ? 1 : (int)Num(Get(p, "Predictor"));
            if (kind < 10) return d;
            int colors = Math.Max(1, (int)Num(Get(p, "Colors"))), bits = p.ContainsKey("BitsPerComponent") ? (int)Num(Get(p, "BitsPerComponent")) : 8, cols = Math.Max(1, (int)Num(Get(p, "Columns")));
            int bpp = Math.Max(1, colors * bits / 8), row = (colors * bits * cols + 7) / 8;
            var o = new MemoryStream(); var prev = new byte[row];
            for (int at = 0; at + 1 < d.Length; at += row + 1)
            {
                var cur = new byte[row]; Buffer.BlockCopy(d, at + 1, cur, 0, Math.Min(row, d.Length - at - 1));
                for (int i = 0; i < row; i++)
                {
                    int l = i >= bpp ? cur[i - bpp] : 0, u = prev[i], c = i >= bpp ? prev[i - bpp] : 0, add = 0;
                    switch (d[at]) { case 1: add = l; break; case 2: add = u; break; case 3: add = (l + u) / 2; break; case 4: int q = l + u - c, a = Math.Abs(q - l), e = Math.Abs(q - u), g = Math.Abs(q - c); add = a <= e && a <= g ? l : e <= g ? u : c; break; }
                    cur[i] = (byte)(cur[i] + add);
                }
                o.Write(cur, 0, row); prev = cur;
            }
            return o.ToArray();
        }
        static byte[] A85(byte[] d)
        {
            var o = new List<byte>(); var g = new List<uint>();
            Action<int> flush = n => { while (g.Count < 5) g.Add(84); uint v = 0; foreach (uint x in g) v = v * 85 + x; for (int i = 0; i < n; i++) o.Add((byte)(v >> (24 - 8 * i))); g.Clear(); };
            foreach (byte c in d)
            {
                if (White(c)) continue; if (c == '~') break;
                if (c == 'z' && g.Count == 0) { o.AddRange(new byte[4]); continue; }
                if (c < '!' || c > 'u') continue;
                g.Add((uint)(c - '!')); if (g.Count == 5) flush(4);
            }
            if (g.Count > 1) flush(g.Count - 1);
            return o.ToArray();
        }

        // ── 글꼴: 글자 번호 → 글자, 너비 ──
        sealed class FontInfo
        {
            public bool Wide; public string Direct;          // Direct = 번호가 곧 글자(ucs2 / 949)
            public Dictionary<int, string> Uni = new Dictionary<int, string>();
            public HashSet<int> Lengths = new HashSet<int>(); // ToUnicode 가 말한 글자 길이(바이트)
            public Dictionary<int, double> Width = new Dictionary<int, double>();
            public double Default = 1000, Scale = 0.001; public bool Vertical;
        }

        FontInfo FontOf(object raw)
        {
            object key = raw is Ref ? (object)((Ref)raw).N : raw;
            FontInfo f;
            if (key == null) return new FontInfo();
            if (fonts.TryGetValue(key, out f)) return f;
            fonts[key] = f = new FontInfo();
            var d = Deref(raw) as Dict; if (d == null) return f;
            var tu = Get(d, "ToUnicode") as Str;
            if (tu != null) { byte[] map = Decode(tu); if (map != null) ReadMap(map, f); }
            string sub = NameOf(d, "Subtype"), enc = NameOf(d, "Encoding");
            if (sub == "Type0")
            {
                f.Wide = true;
                f.Vertical = enc != null && enc.EndsWith("-V");
                if (enc != null && (enc.Contains("UCS2") || enc.Contains("UTF16"))) f.Direct = "ucs2";
                else if (enc != null && enc.StartsWith("KSC")) f.Direct = "949";
                var kids = Get(d, "DescendantFonts") as List<object>;
                var cid = kids == null || kids.Count == 0 ? null : Deref(kids[0]) as Dict;
                if (cid != null)
                {
                    if (cid.ContainsKey("DW")) f.Default = Num(Get(cid, "DW"));
                    var w = Get(cid, "W") as List<object>;
                    if (w != null && f.Direct == null)
                        for (int i = 0; i + 1 < w.Count;)
                        {
                            int from = (int)Num(Deref(w[i])); object two = Deref(w[i + 1]); var list = two as List<object>;
                            if (list != null) { for (int k = 0; k < list.Count; k++) f.Width[from + k] = Num(Deref(list[k])); i += 2; }
                            else { if (i + 2 >= w.Count) break; int to = Math.Min((int)Num(two), from + 70000); double v = Num(Deref(w[i + 2])); for (int k = from; k <= to; k++) f.Width[k] = v; i += 3; }
                        }
                }
                return f;
            }
            f.Default = 0;
            var fd = Get(d, "FontDescriptor") as Dict;
            if (fd != null) f.Default = Num(Get(fd, "MissingWidth"));
            var ws = Get(d, "Widths") as List<object>; int first = (int)Num(Get(d, "FirstChar"));
            if (ws != null) for (int i = 0; i < ws.Count; i++) f.Width[first + i] = Num(Deref(ws[i]));
            else f.Default = 550;                                                       // 기본 14 글꼴: 대략
            if (sub == "Type3") { var m = Get(d, "FontMatrix") as List<object>; if (m != null && m.Count > 0) f.Scale = Math.Abs(Num(Deref(m[0]))); }
            var ed = Get(d, "Encoding") as Dict;
            if (ed != null) enc = NameOf(ed, "BaseEncoding");
            bool symbolic = fd != null && ((int)Num(Get(fd, "Flags")) & 4) != 0 && enc == null || sub == "Type3";
            if (!symbolic)
            {
                var cp = Encoding.GetEncoding(enc == "MacRomanEncoding" ? 10000 : 1252);
                for (int c = 32; c < 256; c++) if (!f.Uni.ContainsKey(c)) f.Uni[c] = cp.GetString(new[] { (byte)c });
            }
            var diff = ed == null ? null : Get(ed, "Differences") as List<object>;
            if (diff != null && tu == null)
            {
                int c = 0;
                foreach (object o in diff) { object v = Deref(o); if (v is double) c = (int)(double)v; else if (v is Name) { string u = Glyph(((Name)v).V); if (u != null) f.Uni[c] = u; else f.Uni.Remove(c); c++; } }
            }
            return f;
        }

        static readonly Dictionary<string, string> glyphs = ("space= |exclam=!|quotedbl=\"|numbersign=#|dollar=$|percent=%|ampersand=&|quotesingle='|parenleft=(|parenright=)|asterisk=*|plus=+|comma=,|hyphen=-|period=.|slash=/|zero=0|one=1|two=2|three=3|four=4|five=5|six=6|seven=7|eight=8|nine=9|colon=:|semicolon=;|less=<|greater=>|question=?|at=@|bracketleft=[|backslash=\\|bracketright=]|asciicircum=^|underscore=_|grave=`|braceleft={|braceright=}|asciitilde=~|quoteleft=‘|quoteright=’|quotedblleft=“|quotedblright=”|endash=–|emdash=—|bullet=•|periodcentered=·|middot=·|fi=fi|fl=fl|degree=°|won=₩")
            .Split('|').Select(x => new { K = x.Substring(0, x.IndexOf('=')), V = x.Substring(x.IndexOf('=') + 1) }).ToDictionary(x => x.K, x => x.V);
        static string Glyph(string n)
        {
            string s; int dot = n.IndexOf('.'); if (dot > 0) n = n.Substring(0, dot);
            if (n == "equal") return "=";
            if (n == "bar") return "|";
            if (glyphs.TryGetValue(n, out s)) return s;
            if (n.Length == 1) return n;
            int v;
            if ((n.StartsWith("uni") && n.Length >= 7 && int.TryParse(n.Substring(3, 4), NumberStyles.HexNumber, null, out v)) || (n[0] == 'u' && n.Length >= 5 && int.TryParse(n.Substring(1), NumberStyles.HexNumber, null, out v)))
                return v > 0 && v < 0x110000 && (v < 0xD800 || v > 0xDFFF) ? char.ConvertFromUtf32(v) : null;
            return null;
        }

        void ReadMap(byte[] map, FontInfo f)
        {
            var x = new Lexer(map, 0, this); var stack = new List<object>();
            while (!x.End)
            {
                object t = x.Next(); var op = t as Op;
                if (op == null) { stack.Add(t); continue; }
                if (op.V == "endcodespacerange") foreach (var s in stack.OfType<byte[]>()) f.Lengths.Add(s.Length);
                else if (op.V == "endbfchar") for (int i = 0; i + 1 < stack.Count; i += 2) { var a = stack[i] as byte[]; var u = stack[i + 1] as byte[]; if (a != null && u != null) f.Uni[Code(a)] = Utf(u); }
                else if (op.V == "endbfrange")
                    for (int i = 0; i + 2 < stack.Count; i += 3)
                    {
                        var a = stack[i] as byte[]; var z = stack[i + 1] as byte[]; if (a == null || z == null) continue;
                        int from = Code(a), to = Math.Min(Code(z), from + 65535); var list = stack[i + 2] as List<object>; var u = stack[i + 2] as byte[];
                        for (int c = from; c <= to; c++)
                        {
                            if (list != null) { if (c - from < list.Count && list[c - from] is byte[]) f.Uni[c] = Utf((byte[])list[c - from]); }
                            else if (u != null && u.Length > 0) { string s = Utf(u); if (s.Length > 0) f.Uni[c] = s.Substring(0, s.Length - 1) + (char)(s[s.Length - 1] + c - from); }
                        }
                    }
                stack.Clear();
            }
        }
        static int Code(byte[] a) { int v = 0; foreach (byte x in a) v = v << 8 | x; return v; }
        static string Utf(byte[] u) { return u.Length == 1 ? ((char)u[0]).ToString() : Encoding.BigEndianUnicode.GetString(u); }

        // ── 쪽 읽기 ──
        struct M
        {
            public double A, B, C, D, E, F;
            public M(double a, double b, double c, double d, double e, double f) { A = a; B = b; C = c; D = d; E = e; F = f; }
            public static readonly M One = new M(1, 0, 0, 1, 0, 0);
            public M Mul(M o) { return new M(A * o.A + B * o.C, A * o.B + B * o.D, C * o.A + D * o.C, C * o.B + D * o.D, E * o.A + F * o.C + o.E, E * o.B + F * o.D + o.F); }   // this 먼저, 다음 o
            public PointF At(double x, double y) { return new PointF((float)(A * x + C * y + E), (float)(B * x + D * y + F)); }
        }
        sealed class State { public M Ctm = M.One; public FontInfo Font; public double Size, Tc, Tw, Tz = 1, TL, Rise; public State Copy() { return (State)MemberwiseClone(); } }

        List<OcrWord> chars; int unknown; double imageArea; HashSet<string> seen; RectangleF box; int rotate;

        List<OcrLine> Read(Dict page)
        {
            var mb = Box(Get(page, "MediaBox")); if (mb.Width <= 0) mb = new RectangleF(0, 0, 612, 792);
            var cb = Box(Get(page, "CropBox")); box = cb.Width > 0 ? RectangleF.Intersect(cb, mb) : mb; if (box.Width <= 0) box = mb;
            rotate = (((int)Num(Get(page, "Rotate")) % 360) + 360) % 360;
            chars = new List<OcrWord>(); unknown = 0; imageArea = 0; seen = new HashSet<string>();
            object c = Get(page, "Contents"); var all = new MemoryStream();
            foreach (object part in c as List<object> ?? new List<object> { c })
            {
                var s = Deref(part) as Str; if (s == null) continue;
                byte[] d = Decode(s); if (d == null) return null;
                all.Write(d, 0, d.Length); all.WriteByte(10);
            }
            Run(all.ToArray(), Get(page, "Resources") as Dict, new State(), 0);
            int real = chars.Count(w => w.Text.Trim().Length > 0);
            if (real == 0 || unknown * 5 > real) return null;                            // 글자 없음 / 글자로 못 바꾸는 글꼴
            if (imageArea > 0.5 && real < 100) return null;                              // 스캔 그림에 쪽 번호·문서 번호만 얹은 쪽
            return Lines();
        }

        RectangleF Box(object o)
        {
            var l = o as List<object>; if (l == null || l.Count < 4) return RectangleF.Empty;
            double a = Num(Deref(l[0])), b0 = Num(Deref(l[1])), c = Num(Deref(l[2])), d = Num(Deref(l[3]));
            return RectangleF.FromLTRB((float)Math.Min(a, c), (float)Math.Min(b0, d), (float)Math.Max(a, c), (float)Math.Max(b0, d));
        }

        // PDF 자리 → 보이는 쪽 그림의 비율(0~1, 위가 0)
        PointF Norm(PointF p)
        {
            float x = (p.X - box.X) / box.Width, y = 1 - (p.Y - box.Y) / box.Height;
            return rotate == 90 ? new PointF(1 - y, x) : rotate == 180 ? new PointF(1 - x, 1 - y) : rotate == 270 ? new PointF(y, 1 - x) : new PointF(x, y);
        }

        void Run(byte[] code, Dict res, State g, int depth)
        {
            if (depth > 12) return;
            var x = new Lexer(code, 0, this); var a = new List<object>(); var saved = new Stack<State>();
            M tm = M.One, tl = M.One;
            var fontDict = Get(res, "Font") as Dict; var xobj = Get(res, "XObject") as Dict; var gs = Get(res, "ExtGState") as Dict;
            Func<int, double> n = i => i < a.Count ? Num(a[i]) : 0;
            Action<double, double> move = (dx, dy) => { tl = new M(1, 0, 0, 1, dx, dy).Mul(tl); tm = tl; };
            while (!x.End)
            {
                object t = x.Next(); var op = t as Op;
                if (op == null) { a.Add(t); if (a.Count > 500) a.Clear(); continue; }
                switch (op.V)
                {
                    case "q": saved.Push(g.Copy()); break;
                    case "Q": if (saved.Count > 0) g = saved.Pop(); break;
                    case "cm": g.Ctm = new M(n(0), n(1), n(2), n(3), n(4), n(5)).Mul(g.Ctm); break;
                    case "BT": tm = tl = M.One; break;
                    case "Tf": { object f; g.Font = a.Count > 0 && a[0] is Name && fontDict != null && fontDict.TryGetValue(((Name)a[0]).V, out f) ? FontOf(f) : null; g.Size = n(1); } break;
                    case "gs":
                        if (a.Count > 0 && a[0] is Name) { var e = Get(gs, ((Name)a[0]).V) as Dict; var fl = Get(e, "Font") as List<object>; if (fl != null && fl.Count > 1) { g.Font = FontOf(fl[0]); g.Size = Num(Deref(fl[1])); } }
                        break;
                    case "Tc": g.Tc = n(0); break;
                    case "Tw": g.Tw = n(0); break;
                    case "Tz": g.Tz = n(0) / 100; break;
                    case "TL": g.TL = n(0); break;
                    case "Ts": g.Rise = n(0); break;
                    case "Td": move(n(0), n(1)); break;
                    case "TD": g.TL = -n(1); move(n(0), n(1)); break;
                    case "Tm": tl = tm = new M(n(0), n(1), n(2), n(3), n(4), n(5)); break;
                    case "T*": move(0, -g.TL); break;
                    case "Tj": if (a.Count > 0) Show(a[0] as byte[], g, ref tm); break;
                    case "'": move(0, -g.TL); if (a.Count > 0) Show(a[0] as byte[], g, ref tm); break;
                    case "\"": g.Tw = n(0); g.Tc = n(1); move(0, -g.TL); if (a.Count > 2) Show(a[2] as byte[], g, ref tm); break;
                    case "TJ":
                        foreach (object o in (a.Count > 0 ? a[0] as List<object> : null) ?? new List<object>())
                        {
                            if (o is double) { double k = -(double)o / 1000 * g.Size; tm = (g.Font != null && g.Font.Vertical ? new M(1, 0, 0, 1, 0, k) : new M(1, 0, 0, 1, k * g.Tz, 0)).Mul(tm); }
                            else Show(o as byte[], g, ref tm);
                        }
                        break;
                    case "BI": x.SkipInline(); break;
                    case "Do":
                        {
                            var s = a.Count > 0 && a[0] is Name ? Get(xobj, ((Name)a[0]).V) as Str : null; if (s == null) break;
                            if (NameOf(s.D, "Subtype") == "Image") imageArea += Math.Abs(g.Ctm.A * g.Ctm.D - g.Ctm.B * g.Ctm.C) / (box.Width * box.Height);
                            else if (NameOf(s.D, "Subtype") == "Form")
                            {
                                byte[] body = Decode(s); if (body == null) break;
                                var inner = g.Copy(); var m = Get(s.D, "Matrix") as List<object>;
                                if (m != null && m.Count > 5) { var v = m.Select(o => Num(Deref(o))).ToArray(); inner.Ctm = new M(v[0], v[1], v[2], v[3], v[4], v[5]).Mul(g.Ctm); }
                                Run(body, Get(s.D, "Resources") as Dict ?? res, inner, depth + 1);
                            }
                        }
                        break;
                }
                a.Clear();
            }
        }

        void Show(byte[] s, State g, ref M tm)
        {
            if (s == null || g.Font == null) return;
            FontInfo f = g.Font;
            for (int i = 0; i < s.Length;)
            {
                int len = 1, code; string u = null; double w;
                if (f.Wide)
                {
                    if (f.Direct == "949") len = s[i] >= 0x81 && i + 1 < s.Length ? 2 : 1;
                    else len = f.Lengths.Count == 1 && f.Lengths.First() == 1 && f.Direct == null ? 1 : 2;
                    if (i + len > s.Length) len = s.Length - i;
                }
                code = 0; for (int k = 0; k < len; k++) code = code << 8 | s[i + k];
                if (!f.Uni.TryGetValue(code, out u))
                    u = f.Direct == "ucs2" ? ((char)code).ToString() : f.Direct == "949" ? Encoding.GetEncoding(949).GetString(s, i, len) : null;
                if (!f.Width.TryGetValue(code, out w)) w = f.Direct == "949" && len == 1 || f.Direct == "ucs2" && code < 128 ? 500 : f.Default;
                double adv = w * f.Scale * g.Size;
                M to = tm.Mul(g.Ctm);
                bool blank = u != null && u.Trim('\0', ' ', '\u00A0', '\u3000', '\t', '\r', '\n').Length == 0;
                double x0 = f.Vertical ? -g.Size / 2 : 0, x1 = f.Vertical ? g.Size / 2 : (adv > 0 ? adv : g.Size * 0.5) * g.Tz, y0 = f.Vertical ? -g.Size : g.Rise - 0.16 * g.Size, y1 = f.Vertical ? 0 : g.Rise + 0.86 * g.Size;
                PointF p = Norm(to.At(x0, y0)), q = Norm(to.At(x1, y1)), r1 = Norm(to.At(x0, y1)), r2 = Norm(to.At(x1, y0));
                var r = RectangleF.FromLTRB(Math.Min(Math.Min(p.X, q.X), Math.Min(r1.X, r2.X)), Math.Min(Math.Min(p.Y, q.Y), Math.Min(r1.Y, r2.Y)), Math.Max(Math.Max(p.X, q.X), Math.Max(r1.X, r2.X)), Math.Max(Math.Max(p.Y, q.Y), Math.Max(r1.Y, r2.Y)));
                bool inside = r.Right > 0 && r.X < 1 && r.Bottom > 0 && r.Y < 1;
                if (inside && u == null) unknown++;
                else if (inside && chars.Count < 200000 && (blank || seen.Add(u + "|" + Math.Round(r.X * 700) + "|" + Math.Round(r.Y * 700)) ))       // 굵게 보이려고 같은 글자를 겹쳐 쓴 것은 한 번만
                    chars.Add(new OcrWord { Text = blank ? " " : u, Box = r });
                double step = adv + g.Tc + (s[i] == 32 && len == 1 ? g.Tw : 0);
                tm = (f.Vertical ? new M(1, 0, 0, 1, 0, -g.Size + g.Tc) : new M(1, 0, 0, 1, step * g.Tz, 0)).Mul(tm);
                i += len;
            }
        }

        // 적힌 차례대로, 같은 높이에서 이어지면 한 줄
        List<OcrLine> Lines()
        {
            var lines = new List<OcrLine>(); OcrLine cur = null; var sb = new StringBuilder(); float ratio = box.Width / box.Height; if (rotate % 180 != 0) ratio = 1 / ratio;
            foreach (var w in chars)
            {
                if (cur != null)
                {
                    var last = cur.Words[cur.Words.Count - 1].Box; float h = Math.Max(1e-4f, Math.Min(w.Box.Height, last.Height)), gap = (w.Box.X - last.Right) * ratio;      // 높이와 같은 자로
                    if (Math.Abs(w.Box.Y + w.Box.Height / 2 - last.Y - last.Height / 2) > h * 0.5f || gap < -h || gap > h * 2.2f) { cur.Text = sb.ToString().TrimEnd(); lines.Add(cur); cur = null; }
                    else if (gap > h * 0.25f && w.Text != " " && sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
                }
                if (cur == null) { if (w.Text == " ") continue; cur = new OcrLine { Real = true }; sb.Clear(); }
                cur.Words.Add(w); sb.Append(w.Text);
            }
            if (cur != null) { cur.Text = sb.ToString().TrimEnd(); lines.Add(cur); }
            return lines;
        }
    }
}
