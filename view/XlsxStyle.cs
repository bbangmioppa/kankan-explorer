// v1.18.6: 엑셀(xlsx·xlsm) 표 그림에 셀 서식을 반영한다("셀 색깔이랑 글꼴도 반영되서 보이게").
// 칸칸 본체(TrySheetPicture)는 값만 9pt 검은 글씨로 그린다. 칸칸이 표 그림을 띄우면 같은 시트를 같은 크기로 다시 그려 바꿔 끼운다.
// 반영: 셀 채우기 색, 글꼴(이름·크기·굵게·기울임·밑줄·취소선·색), 테두리(선 종류·색), 가로·세로 맞춤, 줄 바꿈, 천 단위 쉼표(#,##0)·백분율.
// 색: rgb / theme(+tint) / indexed. 스타일(styles.xml·theme1.xml)은 파일마다 한 번만 읽어 둔다(경로+크기+수정 시각).
// 끄기: data\kankanview.txt 에 xlsxstyle=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

namespace KanKanView
{
    static class XlsxStyle
    {
        // 미리보기 칸·창으로 보기마다 하나씩
        sealed class Side { public Control Preview, Details; public object DoneThumb; public int Work; public string Key; public int From, High; }   // DoneThumb = 이미 바꿔 끼웠거나 처리 중인 표 그림, Work = 처리 번호(늦게 온 결과 버림)
        static readonly Dictionary<Control, Side> sides = new Dictionary<Control, Side>();
        static Control preview;
        static System.Windows.Forms.Timer timer;
        public static string LastNote = "";

        public static void Install()
        {
            if (!Prefs.On("xlsxstyle")) return;
            preview = (Control)View.Get(View.Main, "preview");
            timer = new System.Windows.Forms.Timer { Interval = 120 };
            timer.Tick += (s, e) => { try { TickAll(); } catch (Exception ex) { timer.Stop(); View.Log("xlsx style: " + ex); } };
            timer.Start();
        }

        static void TickAll()
        {
            foreach (var p in Strips.Panels.Concat(new[] { preview }).Distinct().Where(p => !p.IsDisposed).ToList())
            {
                Side s;
                if (!sides.TryGetValue(p, out s)) { sides[p] = s = new Side { Preview = p, Details = View.Get(p, "details") as Control }; var gone = p; p.Disposed += (o, e) => { Side old; if (sides.TryGetValue(gone, out old)) { sides.Remove(gone); Leave(old); } }; }
                Tick(s);
            }
        }

        static void Leave(Side me) { string was = me.Key; me.Key = null; me.From = me.High = 0; if (was != null && !sides.Values.Any(x => x.Key == was)) lock (starts) starts.Remove(was); }
        static void Tick(Side me)
        {
            Control preview = me.Preview, details = me.Details;
            object direct = View.Get(preview, "direct");
            if (direct == null || !(bool)View.Get(direct, "Sheet"))
            {   // 다른 파일(사진·PDF 등)로 갔으면 다음에 다시 볼 때 첫 줄부터
                string other = View.Get(preview, "key") as string; if (me.Key != null && other != null && !me.Key.StartsWith(other + "|", StringComparison.OrdinalIgnoreCase)) Leave(me);
                return;
            }
            var thumb = View.Get(direct, "Thumb") as Image;
            if (thumb == null || ReferenceEquals(thumb, me.DoneThumb)) return;
            string path = (View.Get(direct, "SheetPath") as string) ?? (View.Get(preview, "key") as string);
            if (path == null) return;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".xlsx" && ext != ".xlsm") { me.DoneThumb = thumb; return; }
            me.DoneThumb = thumb;
            int sheet = (int)View.Get(direct, "SheetIndex");
            string now = path + "|" + sheet; if (me.Key != now) { Leave(me); me.Key = now; }      // 다른 시트·파일로 가면 처음 줄부터
            int my = ++me.Work;
            Size want = thumb.Size;
            var limits = Limits();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Bitmap made = null; string err = null;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try { made = Render(path, sheet, limits); }
                catch (Exception e) { err = e.GetType().Name + ": " + e.Message; }
                long ms = watch.ElapsedMilliseconds;
                try
                {
                    View.Main.BeginInvoke(new Action(() =>
                    {
                        if (preview.IsDisposed || my != me.Work || View.Get(preview, "direct") != direct || View.Get(direct, "Thumb") != thumb)
                        { if (made != null) made.Dispose(); return; }
                        if (made == null) { var had = LayoutOf(path, sheet); int start = StartOf(path, sheet); if (start > 1) { bool moved = had != null && had.From != start; lock (starts) starts[path + "|" + sheet] = moved ? had.From : 1; if (moved) { var s1 = Strips.Of(preview); if (s1 != null) s1.Blocks.Came(true); } else Again(path, sheet); } LastNote = "서식 그림 실패 " + (err ?? "표 없음"); if (err != null) View.Log("xlsx style " + Path.GetFileName(path) + ": " + err); return; }
                        var picture = View.Get(preview, "picture") as PictureBox;
                        View.Set(direct, "Thumb", made);
                        me.DoneThumb = made;
                        if (picture != null && picture.Image == thumb) picture.Image = made;
                        thumb.Dispose();
                        string sum = View.Get(direct, "Summary") as string;
                        if (sum != null && sum.Contains("값만(수식·서식 생략)"))
                        {
                            sum = sum.Replace("값만(수식·서식 생략)", "값·서식(색·글꼴·테두리) · 수식 생략");
                            View.Set(direct, "Summary", sum);
                            if (details != null && details.Text.Contains("값만(수식·서식 생략)")) details.Text = details.Text.Replace("값만(수식·서식 생략)", "값·서식(색·글꼴·테두리) · 수식 생략");
                        }
                        var drawn = LayoutOf(path, sheet); var strip = Strips.Of(preview);
                        if (drawn != null && sum != null)
                        {
                            string say = Told(sum, drawn); if (say != sum) { if (details != null && details.Text.Contains(sum)) details.Text = details.Text.Replace(sum, say); View.Set(direct, "Summary", say); }
                        }
                        if (strip != null && me.From != 0 && drawn != null) { if (me.From != drawn.From) strip.Blocks.Came(false); else if (me.High != drawn.H) strip.Find.Renew(); }      // 줄 자리가 달라졌으면 찾은 자리도 다시
                        me.From = drawn == null ? 0 : drawn.From; me.High = drawn == null ? 0 : drawn.H;
                        LastNote = "서식 그림 " + made.Width + "x" + made.Height + " (칸칸 " + want.Width + "x" + want.Height + ") " + ms + "ms";
                    }));
                }
                catch { if (made != null) made.Dispose(); }
            });
        }

        // v1.26.0 60줄씩 넘겨 보기: 그 시트를 몇째 줄부터 그릴지(없으면 1). 앞 줄은 '숨긴 줄'처럼 높이 0 으로 두어 제목 줄 고정·글 찾기 자리가 그대로 맞는다.
        public const int Block = 60; const int BigPart = 64 * 1024 * 1024;
        static readonly Dictionary<string, int> starts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public static int StartOf(string path, int sheet) { int n; lock (starts) return starts.TryGetValue(path + "|" + sheet, out n) ? n : 1; }
        public static void GoTo(string path, int sheet, int from) { lock (starts) { if (from <= 1) starts.Remove(path + "|" + sheet); else starts[path + "|" + sheet] = from; } Again(path, sheet); }
        public static void Again(string path, int sheet) { foreach (var x in sides.Values) if (string.Equals(x.Key, path + "|" + sheet, StringComparison.OrdinalIgnoreCase)) x.DoneThumb = null; }

        // "A1부터 P60까지 · 나머지는 엑셀에서" → 지금 보이는 줄과 전체 줄 수
        static string Told(string text, Layout l)
        {
            var m = System.Text.RegularExpressions.Regex.Match(text, @"A\d+부터 ([A-Z]+)\d+까지( · 나머지는 엑셀에서| · 전체 \d+줄(?: · 오른쪽 열은 엑셀에서)?)?"); if (!m.Success) return text;
            bool long_ = Prefs.On("xlsxmore") && (l.From > 1 || l.Last > l.Rows); if (!long_) return text;
            return text.Substring(0, m.Index) + "A" + l.From + "부터 " + m.Groups[1].Value + l.Rows + "까지" + (l.More ? " · 나머지는 엑셀에서" : " · 전체 " + l.Last + "줄" + (l.Wide ? " · 오른쪽 열은 엑셀에서" : "")) + text.Substring(m.Index + m.Length);
        }

        static int[] Limits()
        {
            var t = preview.GetType();
            Func<string, int, int> get = (n, d) => { try { return (int)View.Get(t, n); } catch { return d; } };
            return new[] { get("SheetRows", 60), get("SheetCols", 16), get("SheetMaxWidth", 2400), get("SheetPartLimit", 4 * 1024 * 1024) };
        }

        // ───────── 스타일(한 번만 읽어 둠) ─────────
        sealed class FontX { public string Name = "맑은 고딕"; public float Size = 11; public bool B, I, U, S; public Color? Color; }
        sealed class Border { public string Style; public Color Color = System.Drawing.Color.Black; }
        sealed class Xf { public int Font, Fill, Border, NumFmt; public string H, V; public bool Wrap; public int Indent; }
        sealed class Styles
        {
            public List<FontX> Fonts = new List<FontX>();
            public List<Color?> Fills = new List<Color?>();
            public List<Border[]> Borders = new List<Border[]>();   // 왼·오른·위·아래
            public List<Xf> Xfs = new List<Xf>();
            public Dictionary<int, string> NumFmts = new Dictionary<int, string>();
            public Color[] Theme;
        }

        static readonly object cacheLock = new object();
        static string cacheKey; static Styles cache;

        static Styles ReadStyles(ZipArchive zip, string key)
        {
            lock (cacheLock) if (key == cacheKey && cache != null) return cache;
            var st = new Styles();
            st.Theme = ReadTheme(zip);
            var e = zip.GetEntry("xl/styles.xml");
            if (e != null)
            {
                var doc = new XmlDocument { XmlResolver = null };
                using (var s = e.Open()) doc.Load(XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }));
                var ns = new XmlNamespaceManager(doc.NameTable); ns.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                foreach (XmlElement n in doc.SelectNodes("/x:styleSheet/x:numFmts/x:numFmt", ns))
                { int id; if (int.TryParse(n.GetAttribute("numFmtId"), out id)) st.NumFmts[id] = n.GetAttribute("formatCode"); }
                foreach (XmlElement f in doc.SelectNodes("/x:styleSheet/x:fonts/x:font", ns))
                {
                    var fx = new FontX();
                    foreach (XmlNode c in f.ChildNodes)
                    {
                        var el = c as XmlElement; if (el == null) continue;
                        string val = el.GetAttribute("val");
                        switch (el.LocalName)
                        {
                            case "b": fx.B = val != "0" && val != "false"; break;
                            case "i": fx.I = val != "0" && val != "false"; break;
                            case "strike": fx.S = val != "0" && val != "false"; break;
                            case "u": fx.U = val != "none"; break;
                            case "sz": float sz; if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out sz) && sz > 1 && sz < 200) fx.Size = sz; break;
                            case "name": if (val.Length > 0) fx.Name = val; break;
                            case "color": fx.Color = ColorOf(el, st.Theme); break;
                        }
                    }
                    st.Fonts.Add(fx);
                }
                foreach (XmlElement f in doc.SelectNodes("/x:styleSheet/x:fills/x:fill", ns))
                {
                    Color? fill = null;
                    var p = f.SelectSingleNode("x:patternFill", ns) as XmlElement;
                    if (p != null)
                    {
                        string type = p.GetAttribute("patternType");
                        var fg = p.SelectSingleNode("x:fgColor", ns) as XmlElement;
                        var bg = p.SelectSingleNode("x:bgColor", ns) as XmlElement;
                        if (type == "solid") fill = fg != null ? ColorOf(fg, st.Theme) : null;
                        else if (type.Length > 0 && type != "none")
                        {
                            // 무늬 채우기: 앞색과 뒷색을 무늬 밀도만큼 섞어 한 색으로
                            Color a = (fg != null ? ColorOf(fg, st.Theme) : null) ?? Color.Black, b = (bg != null ? ColorOf(bg, st.Theme) : null) ?? Color.White;
                            double k = type.StartsWith("gray") ? (type == "gray125" ? 0.125 : type == "gray0625" ? 0.0625 : type == "darkGray" ? 0.75 : type == "lightGray" ? 0.25 : 0.5) : 0.5;
                            fill = Theme.Mix(b, a, k);
                        }
                    }
                    else
                    {
                        var stop = f.SelectSingleNode("x:gradientFill/x:stop/x:color", ns) as XmlElement;   // 그라데이션: 첫 색
                        if (stop != null) fill = ColorOf(stop, st.Theme);
                    }
                    st.Fills.Add(fill);
                }
                foreach (XmlElement b in doc.SelectNodes("/x:styleSheet/x:borders/x:border", ns))
                {
                    var arr = new Border[4];
                    string[] sides = { "left", "right", "top", "bottom" };
                    for (int i = 0; i < 4; i++)
                    {
                        var side = b.SelectSingleNode("x:" + sides[i], ns) as XmlElement;
                        if (side == null) { if (i == 0) side = b.SelectSingleNode("x:start", ns) as XmlElement; else if (i == 1) side = b.SelectSingleNode("x:end", ns) as XmlElement; }
                        if (side == null || side.GetAttribute("style").Length == 0 || side.GetAttribute("style") == "none") continue;
                        var bc = side.SelectSingleNode("x:color", ns) as XmlElement;
                        arr[i] = new Border { Style = side.GetAttribute("style"), Color = (bc != null ? ColorOf(bc, st.Theme) : null) ?? Color.Black };
                    }
                    st.Borders.Add(arr);
                }
                foreach (XmlElement x in doc.SelectNodes("/x:styleSheet/x:cellXfs/x:xf", ns))
                {
                    var xf = new Xf();
                    int.TryParse(x.GetAttribute("fontId"), out xf.Font);
                    int.TryParse(x.GetAttribute("fillId"), out xf.Fill);
                    int.TryParse(x.GetAttribute("borderId"), out xf.Border);
                    int.TryParse(x.GetAttribute("numFmtId"), out xf.NumFmt);
                    var al = x.SelectSingleNode("x:alignment", ns) as XmlElement;
                    if (al != null)
                    {
                        xf.H = al.GetAttribute("horizontal"); xf.V = al.GetAttribute("vertical");
                        xf.Wrap = al.GetAttribute("wrapText") == "1" || al.GetAttribute("wrapText") == "true";
                        int.TryParse(al.GetAttribute("indent"), out xf.Indent);
                    }
                    st.Xfs.Add(xf);
                }
            }
            lock (cacheLock) { cacheKey = key; cache = st; }
            return st;
        }

        static Color[] ReadTheme(ZipArchive zip)
        {
            // 엑셀 theme 번호 순서: 0 lt1, 1 dk1, 2 lt2, 3 dk2, 4~9 accent1~6, 10 hlink, 11 folHlink
            var def = new[] { "FFFFFF", "000000", "E7E6E6", "44546A", "4472C4", "ED7D31", "A5A5A5", "FFC000", "5B9BD5", "70AD47", "0563C1", "954F72" };
            var colors = def.Select(Hex).ToArray();
            try
            {
                var e = zip.Entries.FirstOrDefault(x => x.FullName.StartsWith("xl/theme/", StringComparison.OrdinalIgnoreCase) && x.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
                if (e == null) return colors;
                var doc = new XmlDocument { XmlResolver = null };
                using (var s = e.Open()) doc.Load(XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }));
                var ns = new XmlNamespaceManager(doc.NameTable); ns.AddNamespace("a", "http://schemas.openxmlformats.org/drawingml/2006/main");
                var scheme = doc.SelectSingleNode("//a:clrScheme", ns);
                if (scheme == null) return colors;
                string[] order = { "lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink" };
                for (int i = 0; i < order.Length; i++)
                {
                    var n = scheme.SelectSingleNode("a:" + order[i], ns);
                    if (n == null) continue;
                    var srgb = n.SelectSingleNode("a:srgbClr", ns) as XmlElement;
                    var sys = n.SelectSingleNode("a:sysClr", ns) as XmlElement;
                    string v = srgb != null ? srgb.GetAttribute("val") : sys != null ? sys.GetAttribute("lastClr") : null;
                    if (!string.IsNullOrEmpty(v)) colors[i] = Hex(v);
                }
            }
            catch { }
            return colors;
        }

        static Color Hex(string v)
        {
            if (v.Length == 8) v = v.Substring(2);   // ARGB → RGB (엑셀은 알파를 거의 FF로 둠)
            int n; if (v.Length != 6 || !int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) return Color.Black;
            return Color.FromArgb((n >> 16) & 255, (n >> 8) & 255, n & 255);
        }

        static readonly string[] Indexed = {
            "000000","FFFFFF","FF0000","00FF00","0000FF","FFFF00","FF00FF","00FFFF","000000","FFFFFF","FF0000","00FF00","0000FF","FFFF00","FF00FF","00FFFF",
            "800000","008000","000080","808000","800080","008080","C0C0C0","808080","9999FF","993366","FFFFCC","CCFFFF","660066","FF8080","0066CC","CCCCFF",
            "000080","FF00FF","FFFF00","00FFFF","800080","800000","008080","0000FF","00CCFF","CCFFFF","CCFFCC","FFFF99","99CCFF","FF99CC","CC99FF","FFCC99",
            "3366FF","33CCCC","99CC00","FFCC00","FF9900","FF6600","666699","969696","003366","339966","003300","333300","993300","993366","333399","333333" };

        static Color? ColorOf(XmlElement el, Color[] theme)
        {
            if (el.GetAttribute("auto") == "1" || el.GetAttribute("auto") == "true") return null;
            Color? c = null;
            string rgb = el.GetAttribute("rgb"), th = el.GetAttribute("theme"), ix = el.GetAttribute("indexed");
            int n;
            if (rgb.Length >= 6) c = Hex(rgb);
            else if (th.Length > 0 && int.TryParse(th, out n) && n >= 0 && n < theme.Length) c = theme[n];
            else if (ix.Length > 0 && int.TryParse(ix, out n)) { if (n >= 0 && n < Indexed.Length) c = Hex(Indexed[n]); else return null; }   // 64·65 = 시스템 앞/뒤색 → 기본
            if (c == null) return null;
            double tint;
            if (double.TryParse(el.GetAttribute("tint"), NumberStyles.Float, CultureInfo.InvariantCulture, out tint) && tint != 0) c = Tint(c.Value, tint);
            return c;
        }

        // 엑셀 tint: HLS 밝기만 바꿈(음수 = 어둡게, 양수 = 밝게)
        static Color Tint(Color c, double tint)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double l = (max + min) / 2, s = 0, h = 0, d = max - min;
            if (d > 0)
            {
                s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6 : 0); else if (max == g) h = (b - r) / d + 2; else h = (r - g) / d + 4;
                h /= 6;
            }
            l = tint < 0 ? l * (1 + tint) : l * (1 - tint) + tint;
            Func<double, double, double, double> hue = (p, q, t) => { if (t < 0) t += 1; if (t > 1) t -= 1; return t < 1 / 6.0 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p; };
            if (s == 0) { int v = (int)Math.Round(l * 255); v = Math.Max(0, Math.Min(255, v)); return Color.FromArgb(v, v, v); }
            double q2 = l < 0.5 ? l * (1 + s) : l + s - l * s, p2 = 2 * l - q2;
            Func<double, int> to = x => Math.Max(0, Math.Min(255, (int)Math.Round(x * 255)));
            return Color.FromArgb(to(hue(p2, q2, h + 1 / 3.0)), to(hue(p2, q2, h)), to(hue(p2, q2, h - 1 / 3.0)));
        }

        // ───────── 시트 읽기·그리기 (칸칸 TrySheetPicture 와 같은 크기 규칙) ─────────
        static XmlReader Xml(ZipArchiveEntry e, int limit)
        {
            var ms = new MemoryStream();
            using (var s = e.Open())
            {
                var buf = new byte[81920]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0 && ms.Length < limit) ms.Write(buf, 0, n);
            }
            ms.Position = 0;
            return XmlReader.Create(ms, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        }

        static int ColumnIndex(string reference, out int row)
        {
            int col = 0, i = 0; row = 0;
            while (i < reference.Length && char.IsLetter(reference[i])) { col = col * 26 + (char.ToUpperInvariant(reference[i]) - 'A' + 1); i++; }
            int.TryParse(reference.Substring(i), out row);
            return col;
        }

        public static string ColumnName(int col) { string name = ""; for (; col > 0; col = (col - 1) / 26) name = (char)('A' + (col - 1) % 26) + name; return name; }

        // ── 날짜·시간: 날짜 서식이 걸린 셀만 바꾼다. 끄기: data\kankanview.txt 에 xlsxdate=0 ──
        // 엑셀 한국어판의 기본 날짜 서식 번호
        static string BuiltInDate(int id)
        {
            switch (id)
            {
                case 14: case 34: case 35: case 52: case 53: case 55: case 56: return "yyyy-mm-dd";
                case 15: return "d-mmm-yy"; case 16: return "d-mmm"; case 17: return "mmm-yy";
                case 18: return "h:mm AM/PM"; case 19: return "h:mm:ss AM/PM"; case 20: return "h:mm"; case 21: return "h:mm:ss"; case 22: return "yyyy-mm-dd h:mm";
                case 27: case 36: case 50: case 57: return "yyyy\"年\" mm\"月\" dd\"日\"";
                case 28: case 29: case 51: case 54: case 58: return "mm-dd"; case 30: return "mm-dd-yy";
                case 31: return "yyyy\"년\" mm\"월\" dd\"일\""; case 32: return "h\"시\" mm\"분\""; case 33: return "h\"시\" mm\"분\" ss\"초\"";
                case 45: return "mm:ss"; case 46: return "[h]:mm:ss"; case 47: return "mm:ss.0";
            }
            return null;
        }

        // 날짜 서식이 아니거나 날짜로 못 바꾸면 null → 예전처럼 숫자
        static string DateText(double value, string code, bool from1904)
        {
            if (code == null || value < 0 || value >= 2958466) return null;
            code = code.Split(';')[0];
            // 토막내기: 글자 그대로 / [h] / 같은 글자 묶음
            var parts = new List<string[]>();          // {종류, 값}  종류 t=글자, y m d h s a(오전·오후) f(초 아래) H M S([h] 등 누적)
            bool date = false;
            for (int i = 0; i < code.Length;)
            {
                char ch = code[i], low = char.ToLowerInvariant(ch);
                if (ch == '"') { int e = code.IndexOf('"', i + 1); if (e < 0) e = code.Length; parts.Add(new[] { "t", code.Substring(i + 1, e - i - 1) }); i = e + 1; continue; }
                if (ch == '\\' ) { if (i + 1 < code.Length) parts.Add(new[] { "t", code[i + 1].ToString() }); i += 2; continue; }
                if (ch == '_') { parts.Add(new[] { "t", " " }); i += 2; continue; }
                if (ch == '*') { i += 2; continue; }
                if (ch == '[')
                {
                    int e = code.IndexOf(']', i); if (e < 0) return null; string inner = code.Substring(i + 1, e - i - 1).ToLowerInvariant(); i = e + 1;
                    if (inner.Length > 0 && inner.Trim('h').Length == 0) { parts.Add(new[] { "H", inner }); date = true; }
                    else if (inner.Length > 0 && inner.Trim('m').Length == 0) { parts.Add(new[] { "M", inner }); date = true; }
                    else if (inner.Length > 0 && inner.Trim('s').Length == 0) { parts.Add(new[] { "S", inner }); date = true; }
                    continue;                               // 색·언어 표시([Red], [$-412])
                }
                if (string.Compare(code, i, "AM/PM", 0, 5, StringComparison.OrdinalIgnoreCase) == 0) { parts.Add(new[] { "a", "en" }); i += 5; continue; }
                if (string.Compare(code, i, "A/P", 0, 3, StringComparison.OrdinalIgnoreCase) == 0) { parts.Add(new[] { "a", "en" }); i += 3; continue; }
                if (string.Compare(code, i, "오전/오후", 0, 5, StringComparison.Ordinal) == 0) { parts.Add(new[] { "a", "ko" }); i += 5; continue; }
                if (string.Compare(code, i, "General", 0, 7, StringComparison.OrdinalIgnoreCase) == 0) return null;
                if ("ymdhse".IndexOf(low) >= 0 || low == 'a' && string.Compare(code, i, "aaa", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    int e = i; while (e < code.Length && char.ToLowerInvariant(code[e]) == low) e++;
                    parts.Add(new[] { low == 'e' ? "y" : low == 'a' ? "w" : low.ToString(), low == 'e' ? "yyyy" : new string(low, e - i) }); date = true; i = e; continue;
                }
                if (ch == '.' && i + 1 < code.Length && code[i + 1] == '0' && parts.Any(p => p[0] == "s" || p[0] == "S")) { int e = i + 1; while (e < code.Length && code[e] == '0') e++; parts.Add(new[] { "f", new string('0', e - i - 1) }); i = e; continue; }
                if (ch == '#' || ch == '0' || ch == '?' || ch == '@' || ch == '%') return null;   // 숫자 서식
                parts.Add(new[] { "t", ch.ToString() }); i++;
            }
            if (!date) return null;
            // m: 앞이 시간이거나 뒤가 초면 분
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i][0] != "m" || parts[i][1].Length > 2) continue;
                var before = parts.Take(i).LastOrDefault(p => p[0] != "t" && p[0] != "a"); var after = parts.Skip(i + 1).FirstOrDefault(p => p[0] != "t" && p[0] != "a");
                if (before != null && (before[0] == "h" || before[0] == "H") || after != null && (after[0] == "s" || after[0] == "S")) parts[i][0] = "n";
            }
            int decimals = parts.Where(p => p[0] == "f").Select(p => p[1].Length).DefaultIfEmpty(0).Max();
            double unit = Math.Pow(10, Math.Min(3, decimals)), seconds = Math.Round(value * 86400 * unit) / unit;    // 끝자리 반올림(12:59:59.9999 → 13:00:00)
            long day = (long)Math.Floor(seconds / 86400); double left = seconds - day * 86400.0;
            bool days = parts.Any(p => "ymdw".IndexOf(p[0], StringComparison.Ordinal) >= 0);
            int year, month, dom; DayOfWeek week;
            if (!from1904 && day == 60) { year = 1900; month = 2; dom = 29; week = DayOfWeek.Wednesday; }            // 엑셀에만 있는 1900-02-29
            else if (!from1904 && day == 0) { year = 1900; month = 1; dom = 0; week = DayOfWeek.Saturday; }
            else
            {
                DateTime d = from1904 ? new DateTime(1904, 1, 1).AddDays(day) : new DateTime(1899, 12, day < 60 ? 31 : 30).AddDays(day);
                year = d.Year; month = d.Month; dom = d.Day; week = d.DayOfWeek;
            }
            int hour = (int)(left / 3600), minute = (int)(left / 60) % 60; double second = left - hour * 3600 - minute * 60;
            bool half = parts.Any(p => p[0] == "a"); int shownHour = half ? (hour % 12 == 0 ? 12 : hour % 12) : hour;
            var ko = CultureInfo.GetCultureInfo("ko-KR"); var en = CultureInfo.GetCultureInfo("en-US"); var sb = new StringBuilder();
            Func<long, int, string> pad = (n, len) => n.ToString(new string('0', Math.Max(1, len)), CultureInfo.InvariantCulture);
            foreach (var p in parts)
            {
                int len = p[1].Length;
                switch (p[0])
                {
                    case "t": sb.Append(p[1]); break;
                    case "y": sb.Append(len <= 2 ? pad(year % 100, 2) : pad(year, 4)); break;
                    case "m": sb.Append(len <= 2 ? pad(month, len) : len == 3 ? en.DateTimeFormat.GetAbbreviatedMonthName(month) : len == 4 ? en.DateTimeFormat.GetMonthName(month) : en.DateTimeFormat.GetMonthName(month).Substring(0, 1)); break;
                    case "d": sb.Append(len <= 2 ? pad(dom, len) : len == 3 ? en.DateTimeFormat.GetAbbreviatedDayName(week) : en.DateTimeFormat.GetDayName(week)); break;
                    case "w": sb.Append(len == 3 ? ko.DateTimeFormat.GetAbbreviatedDayName(week) : ko.DateTimeFormat.GetDayName(week)); break;
                    case "h": sb.Append(pad(shownHour, len)); break;
                    case "n": sb.Append(pad(minute, len)); break;
                    case "s": sb.Append(pad((long)Math.Floor(second + 1e-6), len)); break;
                    case "f": sb.Append('.').Append(((long)Math.Floor((second - Math.Floor(second + 1e-6) + 1e-6) * Math.Pow(10, len))).ToString(new string('0', len), CultureInfo.InvariantCulture)); break;
                    case "a": sb.Append(p[1] == "ko" ? (hour < 12 ? "오전" : "오후") : hour < 12 ? "AM" : "PM"); break;
                    case "H": sb.Append(pad((long)Math.Floor(seconds / 3600 + 1e-9), len)); break;
                    case "M": sb.Append(pad((long)Math.Floor(seconds / 60 + 1e-9), len)); break;
                    case "S": sb.Append(pad((long)Math.Floor(seconds + 1e-9), len)); break;
                }
            }
            return sb.ToString().Trim();
        }

        static string Number(string raw, Xf xf, Styles st, bool from1904)
        {
            double value;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return raw;
            string code = null;
            if (xf != null && Prefs.On("xlsxdate"))
            {
                string custom; string shown = null;
                try { shown = DateText(value, st.NumFmts.TryGetValue(xf.NumFmt, out custom) ? custom : BuiltInDate(xf.NumFmt), from1904); } catch (ArgumentException) { }
                if (shown != null) return shown;
            }
            if (xf != null && !st.NumFmts.TryGetValue(xf.NumFmt, out code)) code = NumFmt.BuiltIn(xf.NumFmt);
            string formatted = NumFmt.Show(value, code); if (formatted != null) return formatted;
            value = Math.Round(value, 6);
            return Math.Abs(value) >= 10000 ? value.ToString("#,##0.######", CultureInfo.InvariantCulture) : value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        sealed class Cell { public string Text; public bool Num; public int S = -1; }

        // 제목 줄 고정용: 그린 표의 줄·칸 자리(그림을 W x H 로 볼 때)와 파일에 저장된 틀 고정
        public sealed class Layout { public int[] RowY, ColX; public int Rows, Cols, W, H, From = 1, Last; public bool More, Wide; public int TopRow = 1, LeftCol = 1, FrozenRows, FrozenCols; }
        static readonly Dictionary<string, Layout> layouts = new Dictionary<string, Layout>(StringComparer.OrdinalIgnoreCase);
        public static Layout LayoutOf(string path, int sheet) { Layout l; lock (layouts) return layouts.TryGetValue(path + "|" + sheet, out l) ? l : null; }

        // 글 찾기용: 그 시트의 보이는 셀 글과 실제 네모(그림에 대한 비율). 그림과 같은 계산(Render)을 그대로 씀
        public static List<OcrLine> Cells(string path, int sheet)
        {
            var found = new List<OcrLine>();
            var made = Render(path, sheet, Limits(), found);
            if (made != null) made.Dispose();
            return found;
        }

        public static Bitmap Render(string path, int want, int[] limits, List<OcrLine> found = null)
        {
            int SheetRows = limits[0], SheetCols = limits[1], SheetMaxWidth = limits[2], PartLimit = limits[3];
            var info = new FileInfo(path);
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                var st = ReadStyles(zip, path + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks);
                var sheets = new List<string[]>(); bool from1904 = false;
                using (var xml = Xml(zip.GetEntry("xl/workbook.xml"), PartLimit))
                    while (xml.Read())
                        if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "workbookPr") from1904 = xml.GetAttribute("date1904") == "1" || xml.GetAttribute("date1904") == "true";
                        else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "sheet")
                            sheets.Add(new[] { xml.GetAttribute("name") ?? "", xml.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships") ?? "", xml.GetAttribute("state") ?? "" });
                if (sheets.Count == 0) return null;
                var targets = new Dictionary<string, string>();
                var rels = zip.GetEntry("xl/_rels/workbook.xml.rels");
                if (rels != null)
                    using (var xml = Xml(rels, PartLimit))
                        while (xml.Read())
                            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "Relationship" && xml.GetAttribute("Id") != null)
                                targets[xml.GetAttribute("Id")] = xml.GetAttribute("Target") ?? "";
                int pick = sheets.FindIndex(s => s[2] != "hidden" && s[2] != "veryHidden");
                if (pick < 0) pick = 0;
                if (want >= 0 && want < sheets.Count) pick = want;
                int from = StartOf(path, pick), held = Freeze.RowsOf(path, pick); SheetRows += from - 1; if (from > 1) PartLimit = Math.Max(PartLimit, BigPart);
                string target;
                if (!targets.TryGetValue(sheets[pick][1], out target)) target = "worksheets/sheet" + (pick + 1) + ".xml";
                target = target.StartsWith("/", StringComparison.Ordinal) ? target.Substring(1) : "xl/" + target;
                var sheetEntry = zip.GetEntry(target);
                if (sheetEntry == null) return null;

                var shared = new List<string>();
                var sharedEntry = zip.GetEntry("xl/sharedStrings.xml");
                if (sharedEntry != null)
                    try
                    {
                        using (var xml = Xml(sharedEntry, PartLimit))
                        {
                            StringBuilder item = null; int phonetic = -1;
                            while (xml.Read())
                            {
                                if (xml.NodeType == XmlNodeType.Element)
                                {
                                    if (xml.LocalName == "si") { item = new StringBuilder(); if (xml.IsEmptyElement) { shared.Add(""); item = null; } }
                                    else if (xml.LocalName == "rPh" && !xml.IsEmptyElement) phonetic = xml.Depth;
                                }
                                else if (xml.NodeType == XmlNodeType.EndElement)
                                {
                                    if (xml.LocalName == "rPh" && xml.Depth == phonetic) phonetic = -1;
                                    else if (xml.LocalName == "si" && item != null) { shared.Add(item.ToString()); item = null; }
                                }
                                else if ((xml.NodeType == XmlNodeType.Text || xml.NodeType == XmlNodeType.SignificantWhitespace || xml.NodeType == XmlNodeType.Whitespace) && item != null && phonetic < 0 && item.Length < 2000) item.Append(xml.Value);
                            }
                        }
                    }
                    catch (XmlException) { }

                var cells = new Dictionary<long, Cell>();
                var widths = new Dictionary<int, double>(); var heights = new Dictionary<int, double>();
                var colStyle = new Dictionary<int, int>(); var rowStyle = new Dictionary<int, int>();
                var hiddenCols = new HashSet<int>(); var hiddenRows = new HashSet<int>();
                var merges = new List<Rectangle>();
                var layout = new Layout { From = from }; bool viewed = false; Func<int, bool> ahead = x => x < from && x > held && !(x >= layout.TopRow && x < layout.TopRow + layout.FrozenRows);      // 건너뛴 앞 줄
                double defaultWidth = 8.43, defaultHeight = 15;
                int maxRow = 0, maxCol = 0;
                try
                {
                    using (var xml = Xml(sheetEntry, PartLimit))
                    {
                        int row = 0, col = 0, nextCol = 1, style = -1; string type = null, value = null; bool inValue = false, inInline = false;
                        while (xml.Read())
                        {
                            if (xml.NodeType == XmlNodeType.Element)
                            {
                                switch (xml.LocalName)
                                {
                                    case "sheetView":
                                        int topRow; string first = viewed ? null : xml.GetAttribute("topLeftCell"); viewed = true;
                                        if (first != null) { int leftCol = ColumnIndex(first, out topRow); if (leftCol > 0 && topRow > 0) { layout.LeftCol = leftCol; layout.TopRow = topRow; } }
                                        break;
                                    case "pane":      // 틀 고정만(나누기 split 은 제목 줄이 아님). 숨긴 줄도 줄 수에 들어 있음(엑셀로 만든 파일로 확인)
                                        double split;
                                        if ((xml.GetAttribute("state") ?? "").StartsWith("frozen", StringComparison.Ordinal))
                                        {
                                            if (double.TryParse(xml.GetAttribute("ySplit"), NumberStyles.Float, CultureInfo.InvariantCulture, out split)) layout.FrozenRows = (int)split;
                                            if (double.TryParse(xml.GetAttribute("xSplit"), NumberStyles.Float, CultureInfo.InvariantCulture, out split)) layout.FrozenCols = (int)split;
                                        }
                                        break;
                                    case "sheetFormatPr":
                                        double number;
                                        if (double.TryParse(xml.GetAttribute("defaultColWidth"), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) defaultWidth = number;
                                        else if (double.TryParse(xml.GetAttribute("baseColWidth"), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) defaultWidth = number + 0.71;
                                        if (double.TryParse(xml.GetAttribute("defaultRowHeight"), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) defaultHeight = number;
                                        break;
                                    case "col":
                                        int min, max; double width; int cs;
                                        if (!int.TryParse(xml.GetAttribute("min"), out min) || !int.TryParse(xml.GetAttribute("max"), out max)) break;
                                        bool hide = xml.GetAttribute("hidden") == "1" || xml.GetAttribute("hidden") == "true";
                                        bool hasWidth = double.TryParse(xml.GetAttribute("width"), NumberStyles.Float, CultureInfo.InvariantCulture, out width);
                                        bool hasStyle = int.TryParse(xml.GetAttribute("style"), out cs);
                                        for (int c = Math.Max(1, min); c <= Math.Min(max, SheetCols); c++)
                                        {
                                            if (hide) hiddenCols.Add(c); else if (hasWidth) widths[c] = width;
                                            if (hasStyle) colStyle[c] = cs;
                                        }
                                        break;
                                    case "row":
                                        if (!int.TryParse(xml.GetAttribute("r"), out row)) row++;
                                        nextCol = 1;
                                        if (row > SheetRows || row < from - 200 && ahead(row)) break;
                                        double height; int rs;
                                        if (xml.GetAttribute("hidden") == "1" || xml.GetAttribute("hidden") == "true") hiddenRows.Add(row);
                                        else if (double.TryParse(xml.GetAttribute("ht"), NumberStyles.Float, CultureInfo.InvariantCulture, out height)) heights[row] = height;
                                        if ((xml.GetAttribute("customFormat") == "1" || xml.GetAttribute("customFormat") == "true") && int.TryParse(xml.GetAttribute("s"), out rs)) rowStyle[row] = rs;
                                        break;
                                    case "c":
                                        string reference = xml.GetAttribute("r"); int cellRow = 0;
                                        col = reference != null ? ColumnIndex(reference, out cellRow) : nextCol;
                                        if (reference != null && cellRow > 0) row = cellRow;
                                        nextCol = col + 1;
                                        type = xml.GetAttribute("t");
                                        if (!int.TryParse(xml.GetAttribute("s"), out style)) style = -1;
                                        value = null;
                                        if (xml.IsEmptyElement) goto case "/c";
                                        break;
                                    case "v": inValue = !xml.IsEmptyElement; break;
                                    case "is": inInline = !xml.IsEmptyElement; break;
                                    case "mergeCell":
                                        string range = xml.GetAttribute("ref") ?? ""; int colon = range.IndexOf(':');
                                        if (colon < 0) break;
                                        int r1, r2; int c1 = ColumnIndex(range.Substring(0, colon), out r1), c2 = ColumnIndex(range.Substring(colon + 1), out r2);
                                        if (c1 > 0 && r1 > 0 && c2 >= c1 && r2 >= r1 && c1 <= SheetCols && r1 <= SheetRows) merges.Add(new Rectangle(c1, r1, c2 - c1 + 1, r2 - r1 + 1));
                                        break;
                                    case "/c":
                                        // 빈 셀(<c r=".." s=".."/>)도 채우기·테두리가 있을 수 있어 스타일만 기억
                                        if (row >= 1 && col >= 1 && row <= SheetRows && col <= SheetCols && style >= 0 && !(row < from - 200 && ahead(row)))
                                            cells[(long)row << 16 | (uint)col] = new Cell { S = style };
                                        break;
                                }
                            }
                            else if (xml.NodeType == XmlNodeType.Text || xml.NodeType == XmlNodeType.SignificantWhitespace) { if (inValue || inInline) value = (value ?? "") + xml.Value; }
                            else if (xml.NodeType == XmlNodeType.EndElement)
                            {
                                if (xml.LocalName == "v") inValue = false;
                                else if (xml.LocalName == "is") inInline = false;
                                else if (xml.LocalName == "c")
                                {
                                    if (row > layout.Last && value != null && value.Length > 0) layout.Last = row; if (col > SheetCols && value != null && value.Length > 0) layout.Wide = true;
                                    if (row >= 1 && col >= 1 && row <= SheetRows && col <= SheetCols && !(row < from - 200 && ahead(row)))
                                    {
                                        var cell = new Cell { S = style };
                                        if (value != null && value.Length > 0)
                                        {
                                            Xf xf = style >= 0 && style < st.Xfs.Count ? st.Xfs[style] : null;
                                            string shown = value; int index;
                                            if (type == "s") shown = int.TryParse(value, out index) && index >= 0 && index < shared.Count ? shared[index] : "";
                                            else if (type == "b") shown = value == "1" ? "TRUE" : "FALSE";
                                            else if (type != "str" && type != "inlineStr" && type != "e") { shown = Number(value, xf, st, from1904); cell.Num = true; }
                                            if (shown.Length > 0)
                                            {
                                                cell.Text = shown.Length > 300 ? shown.Substring(0, 300) : shown;
                                                maxRow = Math.Max(maxRow, row); maxCol = Math.Max(maxCol, col);
                                            }
                                        }
                                        if (cell.Text != null || style >= 0) cells[(long)row << 16 | (uint)col] = cell;
                                    }
                                    value = null;
                                }
                            }
                        }
                    }
                }
                catch (XmlException) { layout.More = true; }      // 너무 커서 앞부분만 읽음
                if (from > 1 && layout.Last >= from) { maxRow = Math.Max(maxRow, Math.Min(SheetRows, layout.Last)); maxCol = Math.Max(1, maxCol); } else if (from > 1) return null;      // 그 구간이 비어 있어도 줄 번호는 보여 줌
                if (maxRow == 0) return null;   // 값이 없는 시트: 칸칸 글 안내 그대로
                foreach (Rectangle m in merges)
                {
                    Cell a; if (!cells.TryGetValue((long)m.Y << 16 | (uint)m.X, out a) || a.Text == null) continue;
                    maxRow = Math.Max(maxRow, Math.Min(SheetRows, m.Bottom - 1));
                    maxCol = Math.Max(maxCol, Math.Min(SheetCols, m.Right - 1));
                }

                const int headerWidth = 40, headerHeight = 20;
                var colX = new int[maxCol + 2]; colX[1] = headerWidth; int lastCol = maxCol;
                for (int c = 1; c <= maxCol; c++)
                {
                    double w;
                    int px = hiddenCols.Contains(c) ? 0 : (int)Math.Round((widths.TryGetValue(c, out w) ? w : defaultWidth) * 7 + 5);
                    px = Math.Min(px, 480);
                    if (colX[c] + px > SheetMaxWidth) { lastCol = c - 1; break; }
                    colX[c + 1] = colX[c] + px;
                }
                if (lastCol < maxCol) layout.Wide = true;
                if (lastCol < 1) return null;
                var rowY = new int[maxRow + 2]; rowY[1] = headerHeight;
                for (int r = 1; r <= maxRow; r++)
                {
                    double h;
                    int px = hiddenRows.Contains(r) || ahead(r) ? 0 : (int)Math.Round((heights.TryGetValue(r, out h) ? h : defaultHeight) * 96 / 72);
                    rowY[r + 1] = rowY[r] + Math.Min(px, 200);
                }
                int imageWidth = colX[lastCol + 1] + 1, imageHeight = rowY[maxRow + 1] + 1;
                layout.RowY = rowY; layout.ColX = colX; layout.Rows = maxRow; layout.Cols = lastCol; layout.W = imageWidth; layout.H = imageHeight;
                lock (layouts) { if (layouts.Count > 300) layouts.Clear(); layouts[path + "|" + pick] = layout; }
                var covered = new HashSet<long>();
                var mergeAt = new Dictionary<long, Rectangle>();
                foreach (Rectangle m in merges)
                {
                    mergeAt[(long)m.Y << 16 | (uint)m.X] = m;
                    for (int r = m.Y; r < m.Bottom && r <= maxRow; r++)
                        for (int c = m.X; c < m.Right && c <= lastCol; c++)
                            if (r != m.Y || c != m.X) covered.Add((long)r << 16 | (uint)c);
                }
                Func<int, int, int> styleAt = (r, c) =>
                {
                    Cell x; int s;
                    if (cells.TryGetValue((long)r << 16 | (uint)c, out x) && x.S >= 0) return x.S;
                    if (rowStyle.TryGetValue(r, out s)) return s;
                    if (colStyle.TryGetValue(c, out s)) return s;
                    return -1;
                };
                Func<int, Xf> xfOf = s => s >= 0 && s < st.Xfs.Count ? st.Xfs[s] : null;

                int sharp = Math.Max(imageWidth, imageHeight) <= 1600 ? 3 : (Math.Max(imageWidth, imageHeight) <= 2400 ? 2 : 1);
                var bitmap = new Bitmap(imageWidth * sharp, imageHeight * sharp);
                var fonts = new Dictionary<string, Font>();
                try
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    using (var headFont = new Font("Malgun Gothic", 9f, GraphicsUnit.Point))
                    using (var grid = new Pen(Color.FromArgb(218, 220, 224)))
                    using (var headerBrush = new SolidBrush(Color.FromArgb(243, 244, 246)))
                    using (var headerText = new SolidBrush(Color.FromArgb(96, 100, 108)))
                    {
                        g.Clear(Color.White);
                        g.ScaleTransform(sharp, sharp);
                        g.TextRenderingHint = sharp > 1 ? System.Drawing.Text.TextRenderingHint.AntiAlias : System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                        // 1) 칸 줄
                        for (int c = 1; c <= lastCol + 1; c++) g.DrawLine(grid, colX[c] - (c > lastCol ? 1 : 0), 0, colX[c] - (c > lastCol ? 1 : 0), imageHeight);
                        for (int r = 1; r <= maxRow + 1; r++) if (r > maxRow || r == 1 || rowY[r + 1] > rowY[r]) g.DrawLine(grid, 0, rowY[r] - (r > maxRow ? 1 : 0), imageWidth, rowY[r] - (r > maxRow ? 1 : 0));
                        // 2) 채우기(병합은 첫 칸 색으로 전체) · 병합 안쪽 줄 덮기
                        Func<int, int, Rectangle> area = (r, c) =>
                        {
                            Rectangle m; int er = r, ec = c;
                            if (mergeAt.TryGetValue((long)r << 16 | (uint)c, out m)) { ec = Math.Min(m.Right - 1, lastCol); er = Math.Min(m.Bottom - 1, maxRow); }
                            return Rectangle.FromLTRB(colX[c], rowY[r], colX[ec + 1], rowY[er + 1]);
                        };
                        foreach (Rectangle m in merges)
                        {
                            if (m.X > lastCol || m.Y > maxRow) continue;
                            var a = area(m.Y, m.X);
                            g.FillRectangle(Brushes.White, a.X + 1, a.Y + 1, a.Width - 1, a.Height - 1);
                        }
                        for (int r = 1; r <= maxRow; r++)
                            for (int c = 1; c <= lastCol; c++)
                            {
                                if (r < from - 200 && ahead(r)) break;
                                if (covered.Contains((long)r << 16 | (uint)c)) continue;
                                var xf = xfOf(styleAt(r, c));
                                if (xf == null || xf.Fill < 0 || xf.Fill >= st.Fills.Count || st.Fills[xf.Fill] == null) continue;
                                var a = area(r, c);
                                using (var b = new SolidBrush(st.Fills[xf.Fill].Value)) g.FillRectangle(b, a.X, a.Y, a.Width + 1, a.Height + 1);
                            }
                        // 3) 테두리
                        for (int r = 1; r <= maxRow; r++)
                            for (int c = 1; c <= lastCol; c++)
                            {
                                if (r < from - 200 && ahead(r)) break;
                                if (covered.Contains((long)r << 16 | (uint)c)) continue;
                                var xf = xfOf(styleAt(r, c));
                                if (xf == null || xf.Border <= 0 || xf.Border >= st.Borders.Count) continue;
                                var bd = st.Borders[xf.Border];
                                var a = area(r, c);
                                // 병합 칸: 오른쪽·아래 테두리는 끝 칸 스타일에 있는 경우가 많아 끝 칸도 봄
                                Rectangle m;
                                Border[] endBd = bd;
                                if (mergeAt.TryGetValue((long)r << 16 | (uint)c, out m))
                                {
                                    var ex = xfOf(styleAt(Math.Min(m.Bottom - 1, maxRow), Math.Min(m.Right - 1, lastCol)));
                                    if (ex != null && ex.Border > 0 && ex.Border < st.Borders.Count) endBd = st.Borders[ex.Border];
                                }
                                Line(g, bd[0], a.Left, a.Top, a.Left, a.Bottom);
                                Line(g, endBd[1] ?? bd[1], a.Right, a.Top, a.Right, a.Bottom);
                                Line(g, bd[2], a.Left, a.Top, a.Right, a.Top);
                                Line(g, endBd[3] ?? bd[3], a.Left, a.Bottom, a.Right, a.Bottom);
                            }
                        // 4) 글
                        foreach (var kv in cells)
                        {
                            var cell = kv.Value; if (cell.Text == null) continue;
                            int r = (int)(kv.Key >> 16), c = (int)(kv.Key & 0xFFFF);
                            if (r > maxRow || c > lastCol || covered.Contains(kv.Key)) continue;
                            var xf = xfOf(styleAt(r, c));
                            var fx = xf != null && xf.Font >= 0 && xf.Font < st.Fonts.Count ? st.Fonts[xf.Font] : (st.Fonts.Count > 0 ? st.Fonts[0] : new FontX());
                            string h = xf != null && !string.IsNullOrEmpty(xf.H) ? xf.H : "general";
                            if (h == "general") h = cell.Num ? "right" : "left";
                            if (h == "centerContinuous" || h == "distributed" || h == "justify" || h == "fill") h = h == "centerContinuous" || h == "distributed" ? "center" : "left";
                            string v = xf != null && !string.IsNullOrEmpty(xf.V) ? xf.V : "bottom";
                            bool wrap = xf != null && xf.Wrap;
                            int endCol = c, endRow = r;
                            Rectangle m;
                            if (mergeAt.TryGetValue(kv.Key, out m)) { endCol = Math.Min(m.Right - 1, lastCol); endRow = Math.Min(m.Bottom - 1, maxRow); }
                            else if (!wrap && h == "left")
                                while (endCol < lastCol && !Has(cells, r, endCol + 1) && !covered.Contains((long)r << 16 | (uint)(endCol + 1)) && !mergeAt.ContainsKey((long)r << 16 | (uint)(endCol + 1))) endCol++;
                            int indent = xf != null ? xf.Indent * 9 : 0;
                            var box = new RectangleF(colX[c] + 2 + (h == "left" ? indent : 0), rowY[r] + 1, colX[endCol + 1] - colX[c] - 4 - (h == "left" ? indent : 0), rowY[endRow + 1] - rowY[r] - 1);
                            if (box.Width <= 0 || box.Height <= 0) continue;
                            var sf = new StringFormat
                            {
                                Alignment = h == "center" ? StringAlignment.Center : h == "right" ? StringAlignment.Far : StringAlignment.Near,
                                LineAlignment = v == "top" ? StringAlignment.Near : v == "center" || v == "distributed" || v == "justify" ? StringAlignment.Center : StringAlignment.Far,
                                Trimming = StringTrimming.None,
                                FormatFlags = wrap ? 0 : StringFormatFlags.NoWrap
                            };
                            using (sf)
                            using (var brush = new SolidBrush(fx.Color ?? Color.Black))
                            {
                                var font = FontFor(fonts, fx);
                                string text = wrap ? cell.Text.Replace("\r", "") : cell.Text.Replace("\r", "").Replace('\n', ' ');
                                if (found != null) { found.Add(CellLine(g, text, font, box, sf, area(r, c), imageWidth, imageHeight, r + "," + c)); continue; }
                                var clip = g.Clip; g.SetClip(box);
                                g.DrawString(text, font, brush, box, sf);
                                g.Clip = clip;
                            }
                        }
                        // 5) 머리(열 이름·행 번호)는 맨 위에
                        g.FillRectangle(headerBrush, 0, 0, imageWidth, headerHeight);
                        g.FillRectangle(headerBrush, 0, 0, headerWidth, imageHeight);
                        using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                        {
                            for (int c = 1; c <= lastCol; c++)
                            {
                                g.DrawLine(grid, colX[c], 0, colX[c], headerHeight);
                                if (colX[c + 1] > colX[c]) g.DrawString(ColumnName(c), headFont, headerText, new RectangleF(colX[c], 0, colX[c + 1] - colX[c], headerHeight), center);
                            }
                            for (int r = 1; r <= maxRow; r++)
                            {
                                g.DrawLine(grid, 0, rowY[r], headerWidth, rowY[r]);
                                if (rowY[r + 1] > rowY[r]) g.DrawString(r.ToString(), headFont, headerText, new RectangleF(0, rowY[r], headerWidth, rowY[r + 1] - rowY[r]), center);
                            }
                        }
                        g.DrawLine(grid, 0, headerHeight, imageWidth, headerHeight);
                        g.DrawLine(grid, headerWidth, 0, headerWidth, imageHeight);
                    }
                }
                catch { bitmap.Dispose(); throw; }
                finally { foreach (var f in fonts.Values) f.Dispose(); }
                return bitmap;
            }
        }

        // 셀 글의 글자마다 실제 자리(그림을 그린 것과 같은 글꼴·맞춤으로 잼). 칸 밖으로 잘린 글자는 셀 네모로.
        static OcrLine CellLine(Graphics g, string text, Font font, RectangleF box, StringFormat sf, Rectangle area, float w, float h, string key)
        {
            Func<RectangleF, RectangleF> part = r => new RectangleF(r.X / w, r.Y / h, r.Width / w, r.Height / h);
            var line = new OcrLine { Text = text, Cell = true, Key = key, Area = part(area) };
            for (int at = 0; at < text.Length; at += 32)
            {
                int n = Math.Min(32, text.Length - at);
                Region[] rs = null;
                try { sf.SetMeasurableCharacterRanges(Enumerable.Range(at, n).Select(i => new CharacterRange(i, 1)).ToArray()); rs = g.MeasureCharacterRanges(text, font, box, sf); } catch (ArgumentException) { } catch (System.Runtime.InteropServices.ExternalException) { }
                for (int i = 0; i < n; i++)
                {
                    var r = rs == null || i >= rs.Length ? RectangleF.Empty : RectangleF.Intersect(rs[i].GetBounds(g), box);
                    line.Words.Add(new OcrWord { Text = text[at + i].ToString(), Box = r.Width < 0.5f || r.Height < 0.5f ? line.Area : part(r) });
                }
                if (rs != null) foreach (var x in rs) x.Dispose();
            }
            return line;
        }

        static bool Has(Dictionary<long, Cell> cells, int r, int c) { Cell x; return cells.TryGetValue((long)r << 16 | (uint)c, out x) && x.Text != null; }

        static readonly HashSet<string> installed = new HashSet<string>(new System.Drawing.Text.InstalledFontCollection().Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

        static Font FontFor(Dictionary<string, Font> cache, FontX fx)
        {
            var style = (fx.B ? FontStyle.Bold : 0) | (fx.I ? FontStyle.Italic : 0) | (fx.U ? FontStyle.Underline : 0) | (fx.S ? FontStyle.Strikeout : 0);
            string name = installed.Contains(fx.Name) ? fx.Name : "Malgun Gothic";
            string key = name + "|" + fx.Size + "|" + (int)style;
            Font f;
            if (!cache.TryGetValue(key, out f))
            {
                try { f = new Font(name, fx.Size, style, GraphicsUnit.Point); }
                catch { f = new Font("Malgun Gothic", fx.Size, style, GraphicsUnit.Point); }
                cache[key] = f;
            }
            return f;
        }

        static void Line(Graphics g, Border b, float x1, float y1, float x2, float y2)
        {
            if (b == null) return;
            float w = b.Style == "medium" || b.Style == "mediumDashed" || b.Style == "mediumDashDot" || b.Style == "mediumDashDotDot" || b.Style == "slantDashDot" ? 2f : b.Style == "thick" ? 3f : 1f;
            using (var pen = new Pen(b.Color, w))
            {
                if (b.Style.Contains("Dash") || b.Style == "dashed") pen.DashStyle = b.Style.Contains("DotDot") ? DashStyle.DashDotDot : b.Style.Contains("Dot") ? DashStyle.DashDot : DashStyle.Dash;
                else if (b.Style == "dotted" || b.Style == "hair") pen.DashStyle = DashStyle.Dot;
                if (b.Style == "double")
                {
                    bool horizontal = y1 == y2;
                    g.DrawLine(pen, x1 - (horizontal ? 0 : 1), y1 - (horizontal ? 1 : 0), x2 - (horizontal ? 0 : 1), y2 - (horizontal ? 1 : 0));
                    g.DrawLine(pen, x1 + (horizontal ? 0 : 1), y1 + (horizontal ? 1 : 0), x2 + (horizontal ? 0 : 1), y2 + (horizontal ? 1 : 0));
                }
                else g.DrawLine(pen, x1, y1, x2, y2);
            }
        }
    }
}
