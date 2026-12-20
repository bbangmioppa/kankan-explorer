// 864(845): PDF 합치기 · 쪽 빼기 — 인터넷·추가 설치 없이 PDF 안의 물건(object)만 옮겨 담아요. 그림으로 다시 그리지 않아서 글자·화질이 그대로예요.
// 암호가 걸렸거나 구조를 못 읽는 파일은 합치지 않고 이유를 알려 줘요(원본은 읽기만 해요). C# 5 문법.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace KanKan
{
    internal static class PdfMerge
    {
        internal const long FileLimit = 300L * 1024 * 1024;
        private const int UnpackLimit = 64 * 1024 * 1024;

        private sealed class Ref { internal int Number; }
        private sealed class Raw { internal string Text; internal Raw(string text) { Text = text; } }   // 숫자·이름·글자·true/false/null 은 원래 글자 그대로
        private sealed class Dict : List<KeyValuePair<string, object>>
        {
            internal object Get(string key) { foreach (var p in this) if (p.Key == key) return p.Value; return null; }
            internal void Set(string key, object value)
            {
                for (int i = 0; i < Count; i++) if (this[i].Key == key) { this[i] = new KeyValuePair<string, object>(key, value); return; }
                Add(new KeyValuePair<string, object>(key, value));
            }
            internal void Drop(string key) { RemoveAll(p => p.Key == key); }
        }
        private sealed class Stm { internal Dict Head; internal byte[] Data; }

        // ── 읽기 ──
        internal sealed class Document
        {
            private readonly byte[] b;
            private int at, head;
            // 번호 → (파일 안 자리) 또는 (묶음 번호, 묶음 속 순서)
            private readonly Dictionary<int, long> offsets = new Dictionary<int, long>();
            private readonly Dictionary<int, int> packed = new Dictionary<int, int>();
            private readonly HashSet<int> seen = new HashSet<int>();
            private readonly Dictionary<int, object> cache = new Dictionary<int, object>();
            private readonly HashSet<int> loading = new HashSet<int>();
            private Dict trailer;
            private readonly List<Dict> pages = new List<Dict>();
            private readonly List<int> pageNumbers = new List<int>();
            private readonly string name;

            internal int PageCount { get { return pages.Count; } }
            internal object PageDict(int index) { return pages[index]; }
            internal int PageNumber(int index) { return pageNumbers[index]; }

            private Document(byte[] bytes, string name) { b = bytes; this.name = name; }

            internal static Document Open(string path)
            {
                var info = new FileInfo(path);
                if (info.Length > FileLimit) throw new InvalidDataException(L.F("「{0}」은 너무 커서(300MB 넘음) 합칠 수 없어요.", info.Name));
                return Parse(File.ReadAllBytes(path), info.Name);
            }

            internal static Document Parse(byte[] bytes, string name)
            {
                var doc = new Document(bytes, name);
                try { doc.Load(); }
                catch (InvalidDataException) { throw; }
                catch (Exception ex)
                {
                    Program.Log("PDF 읽기: " + ex.Message);
                    throw doc.Bad();
                }
                return doc;
            }

            private InvalidDataException Bad() { return new InvalidDataException(L.F("「{0}」은 PDF 구조를 읽지 못해 합칠 수 없어요.", name)); }

            private void Load()
            {
                head = IndexOf("%PDF-", 0, Math.Min(b.Length, 1024));
                if (head < 0) throw Bad();
                int mark = LastIndexOf("startxref");
                if (mark < 0) throw Bad();
                at = mark + 9;
                long next = Int64.Parse(Word(), CultureInfo.InvariantCulture);
                var visited = new HashSet<long>();
                while (next >= 0 && visited.Add(next))
                {
                    Dict tail = ReadXref(next + head);
                    if (trailer == null) trailer = tail;
                    var extra = tail.Get("/XRefStm") as Raw;
                    if (extra != null && visited.Add(Long(extra))) ReadXref(Long(extra) + head);
                    var prev = tail.Get("/Prev") as Raw;
                    next = prev == null ? -1 : Long(prev);
                }
                if (trailer.Get("/Encrypt") != null) throw new InvalidDataException(L.F("「{0}」은 암호(보안)가 걸려 있어 합칠 수 없어요. 암호를 푼 파일로 해 주세요.", name));
                var root = Resolve(trailer.Get("/Root")) as Dict;
                if (root == null) throw Bad();
                Walk(root.Get("/Pages"), new Dict(), new HashSet<int>(), 0);
                if (pages.Count == 0) throw Bad();
            }

            private static readonly string[] Inherited = { "/Resources", "/MediaBox", "/CropBox", "/Rotate" };

            private void Walk(object node, Dict parent, HashSet<int> visited, int depth)
            {
                var reference = node as Ref;
                if (reference != null && !visited.Add(reference.Number)) return;
                var dict = Resolve(node) as Dict;
                if (dict == null || depth > 60) throw Bad();
                var kids = Resolve(dict.Get("/Kids")) as List<object>;
                if (kids != null)
                {
                    var pass = new Dict();
                    pass.AddRange(parent);
                    foreach (string key in Inherited) { object v = dict.Get(key); if (v != null) pass.Set(key, v); }
                    foreach (object kid in kids) Walk(kid, pass, visited, depth + 1);
                    return;
                }
                var page = new Dict();
                page.AddRange(dict);
                foreach (var p in parent) if (page.Get(p.Key) == null) page.Set(p.Key, p.Value);
                pages.Add(page);
                pageNumbers.Add(reference == null ? 0 : reference.Number);
            }

            private Dict ReadXref(long offset)
            {
                if (offset < 0 || offset >= b.Length) throw Bad();
                at = (int)offset;
                Skip();
                if (Matches("xref"))
                {
                    at += 4;
                    for (;;)
                    {
                        Skip();
                        if (Matches("trailer")) { at += 7; var tail = Value() as Dict; if (tail == null) throw Bad(); return tail; }
                        int first = Int32.Parse(Word()), count = Int32.Parse(Word());
                        for (int i = 0; i < count; i++)
                        {
                            long where = Int64.Parse(Word());
                            Word();
                            bool used = Word() == "n";
                            // 어떤 프로그램은 첫 묶음을 1부터 적고 0번 줄(f)을 넣어요 → 번호를 하나 당겨요
                            if (i == 0 && first == 1 && where == 0 && !used) first = 0;
                            if (seen.Add(first + i) && used && where > 0) offsets[first + i] = where + head;
                        }
                    }
                }
                // 압축 xref(PDF 1.5+)
                var stream = ObjectAt((int)offset) as Stm;
                if (stream == null) throw Bad();
                byte[] data = Unpack(stream);
                var widths = ((List<object>)stream.Head.Get("/W")).Select(w => (int)Long((Raw)w)).ToArray();
                var index = stream.Head.Get("/Index") as List<object>;
                var ranges = index != null ? index.Select(v => (int)Long((Raw)v)).ToList() : new List<int> { 0, (int)Long((Raw)stream.Head.Get("/Size")) };
                int row = widths[0] + widths[1] + widths[2], pos = 0;
                if (row <= 0) throw Bad();
                for (int r = 0; r + 1 < ranges.Count; r += 2)
                    for (int i = 0; i < ranges[r + 1] && pos + row <= data.Length; i++, pos += row)
                    {
                        long type = widths[0] == 0 ? 1 : Big(data, pos, widths[0]);
                        long one = Big(data, pos + widths[0], widths[1]);
                        int number = ranges[r] + i;
                        if (!seen.Add(number)) continue;
                        if (type == 1) offsets[number] = one + head;
                        else if (type == 2) packed[number] = (int)one;
                    }
                return stream.Head;
            }

            private static long Big(byte[] data, int from, int width)
            {
                long v = 0;
                for (int i = 0; i < width; i++) v = (v << 8) | data[from + i];
                return v;
            }

            internal object Resolve(object value)
            {
                for (int i = 0; i < 40 && value is Ref; i++) value = Get(((Ref)value).Number);
                return value;
            }

            internal object Get(int number)
            {
                object value;
                if (cache.TryGetValue(number, out value)) return value;
                if (!loading.Add(number)) throw Bad();
                try
                {
                    long where;
                    int box;
                    if (offsets.TryGetValue(number, out where)) value = ObjectAt((int)where);
                    else if (packed.TryGetValue(number, out box)) { Unbox(box); cache.TryGetValue(number, out value); }
                    cache[number] = value;
                    return value;
                }
                finally { loading.Remove(number); }
            }

            private void Unbox(int box)
            {
                var stream = Get(box) as Stm;
                if (stream == null) throw Bad();
                int count = (int)Long((Raw)Resolve(stream.Head.Get("/N"))), first = (int)Long((Raw)Resolve(stream.Head.Get("/First")));
                var inner = new Document(Unpack(stream), name);
                var list = new List<KeyValuePair<int, int>>();
                for (int i = 0; i < count; i++) list.Add(new KeyValuePair<int, int>(Int32.Parse(inner.Word()), Int32.Parse(inner.Word())));
                foreach (var pair in list)
                {
                    int in_;
                    if (!packed.TryGetValue(pair.Key, out in_) || in_ != box || cache.ContainsKey(pair.Key) && cache[pair.Key] != null) continue;
                    inner.at = first + pair.Value;
                    cache[pair.Key] = inner.Value();
                }
            }

            private object ObjectAt(int offset)
            {
                if (offset < 0 || offset >= b.Length) throw Bad();
                int back = at;
                at = offset;
                Word(); Word();
                if (Word() != "obj") throw Bad();
                object value = Value();
                Skip();
                var dict = value as Dict;
                if (dict != null && Matches("stream"))
                {
                    at += 6;
                    if (at < b.Length && b[at] == '\r') at++;
                    if (at < b.Length && b[at] == '\n') at++;
                    int start = at;
                    var length = Resolve(dict.Get("/Length")) as Raw;
                    at = start;
                    int size = length == null ? -1 : (int)Long(length);
                    bool good = size >= 0 && start + size <= b.Length;
                    if (good) { at = start + size; Skip(); good = Matches("endstream"); }
                    if (!good)
                    {
                        int end = IndexOf("endstream", start, b.Length);
                        if (end < 0) throw Bad();
                        if (end > start && b[end - 1] == '\n') end--;
                        if (end > start && b[end - 1] == '\r') end--;
                        size = end - start;
                    }
                    var data = new byte[size];
                    Array.Copy(b, start, data, 0, size);
                    value = new Stm { Head = dict, Data = data };
                }
                at = back;
                return value;
            }

            private byte[] Unpack(Stm stream)
            {
                object filter = Resolve(stream.Head.Get("/Filter"));
                object parms = Resolve(stream.Head.Get("/DecodeParms"));
                var many = filter as List<object>;
                if (many != null)
                {
                    if (many.Count > 1) throw Bad();
                    filter = many.Count == 0 ? null : many[0];
                    var list = parms as List<object>;
                    if (list != null) parms = list.Count == 0 ? null : Resolve(list[0]);
                }
                if (filter == null) return stream.Data;
                var kind = filter as Raw;
                if (kind == null || kind.Text != "/FlateDecode" || stream.Data.Length < 3) throw Bad();
                var output = new MemoryStream();
                using (var input = new DeflateStream(new MemoryStream(stream.Data, 2, stream.Data.Length - 2), CompressionMode.Decompress))
                {
                    var buffer = new byte[65536];
                    int n;
                    while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, n);
                        if (output.Length > UnpackLimit) throw Bad();
                    }
                }
                byte[] data = output.ToArray();
                var options = parms as Dict;
                if (options == null) return data;
                var predictor = options.Get("/Predictor") as Raw;
                if (predictor == null || Long(predictor) < 2) return data;
                if (Long(predictor) < 10) throw Bad();
                var columns = options.Get("/Columns") as Raw;
                int width = columns == null ? 1 : (int)Long(columns);
                if (width <= 0) throw Bad();
                var rows = new byte[data.Length / (width + 1) * width];
                for (int r = 0, to = 0; to + width <= rows.Length; r += width + 1, to += width)
                {
                    int type = data[r];
                    for (int i = 0; i < width; i++)
                    {
                        int left = i > 0 ? rows[to + i - 1] : 0, up = to >= width ? rows[to + i - width] : 0, corner = i > 0 && to >= width ? rows[to + i - width - 1] : 0;
                        int add = 0;
                        if (type == 1) add = left;
                        else if (type == 2) add = up;
                        else if (type == 3) add = (left + up) / 2;
                        else if (type == 4)
                        {
                            int p = left + up - corner, pa = Math.Abs(p - left), pb = Math.Abs(p - up), pc = Math.Abs(p - corner);
                            add = pa <= pb && pa <= pc ? left : pb <= pc ? up : corner;
                        }
                        rows[to + i] = (byte)(data[r + 1 + i] + add);
                    }
                }
                return rows;
            }

            // ── 글자 조각 ──
            private static bool Space(byte c) { return c == 0 || c == 9 || c == 10 || c == 12 || c == 13 || c == 32; }
            private static bool Edge(byte c) { return Space(c) || c == '(' || c == ')' || c == '<' || c == '>' || c == '[' || c == ']' || c == '{' || c == '}' || c == '/' || c == '%'; }

            private void Skip()
            {
                while (at < b.Length)
                {
                    if (Space(b[at])) at++;
                    else if (b[at] == '%') { while (at < b.Length && b[at] != '\n' && b[at] != '\r') at++; }
                    else break;
                }
            }

            private string Slice(int from) { var chars = new char[at - from]; for (int i = from; i < at; i++) chars[i - from] = (char)b[i]; return new string(chars); }

            private string Word()
            {
                Skip();
                int from = at;
                while (at < b.Length && !Edge(b[at])) at++;
                if (at == from) throw Bad();
                return Slice(from);
            }

            private bool Matches(string word)
            {
                if (at + word.Length > b.Length) return false;
                for (int i = 0; i < word.Length; i++) if (b[at + i] != word[i]) return false;
                return true;
            }

            private int IndexOf(string word, int from, int to)
            {
                for (int i = from; i + word.Length <= to; i++)
                {
                    int j = 0;
                    while (j < word.Length && b[i + j] == word[j]) j++;
                    if (j == word.Length) return i;
                }
                return -1;
            }

            private int LastIndexOf(string word)
            {
                for (int i = b.Length - word.Length; i >= 0; i--)
                {
                    int j = 0;
                    while (j < word.Length && b[i + j] == word[j]) j++;
                    if (j == word.Length) return i;
                }
                return -1;
            }

            private int depthNow;
            private object Value()
            {
                Skip();
                if (at >= b.Length || ++depthNow > 100) throw Bad();
                try { return ValueCore(); }
                finally { depthNow--; }
            }

            private object ValueCore()
            {
                int from = at;
                byte c = b[at];
                if (c == '<' && at + 1 < b.Length && b[at + 1] == '<')
                {
                    at += 2;
                    var dict = new Dict();
                    for (;;)
                    {
                        Skip();
                        if (Matches(">>")) { at += 2; return dict; }
                        var key = Value() as Raw;
                        if (key == null || !key.Text.StartsWith("/")) throw Bad();
                        dict.Add(new KeyValuePair<string, object>(key.Text, Value()));
                    }
                }
                if (c == '[')
                {
                    at++;
                    var list = new List<object>();
                    for (;;)
                    {
                        Skip();
                        if (Matches("]")) { at++; return list; }
                        list.Add(Value());
                    }
                }
                if (c == '(')
                {
                    int depth = 0;
                    while (at < b.Length)
                    {
                        byte x = b[at++];
                        if (x == '\\') at++;
                        else if (x == '(') depth++;
                        else if (x == ')' && --depth == 0) return new Raw(Slice(from));
                    }
                    throw Bad();
                }
                if (c == '<')
                {
                    while (at < b.Length && b[at] != '>') at++;
                    if (at >= b.Length) throw Bad();
                    at++;
                    return new Raw(Slice(from));
                }
                if (c == '/')
                {
                    at++;
                    while (at < b.Length && !Edge(b[at])) at++;
                    return new Raw(Slice(from));
                }
                string word = Word();
                int number;
                if (Int32.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out number))
                {
                    // '12 0 R' 인지 앞을 살짝 봐요
                    int back = at;
                    Skip();
                    int digits = at;
                    while (at < b.Length && b[at] >= '0' && b[at] <= '9') at++;
                    if (at > digits)
                    {
                        Skip();
                        if (at < b.Length && b[at] == 'R' && (at + 1 >= b.Length || Edge(b[at + 1]))) { at++; return new Ref { Number = number }; }
                    }
                    at = back;
                }
                return new Raw(word);
            }
        }

        private static long Long(Raw raw) { return (long)Double.Parse(raw.Text, CultureInfo.InvariantCulture); }

        // "2,4-6" → 빼는 쪽(1부터). 잘못 적었으면 null
        internal static HashSet<int> ParsePages(string text, int count)
        {
            var result = new HashSet<int>();
            foreach (string part in (text ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] ends = part.Split('-', '~');
                int a, z;
                if (ends.Length > 2 || !Int32.TryParse(ends[0], out a)) return null;
                z = a;
                if (ends.Length == 2 && !Int32.TryParse(ends[1], out z)) return null;
                if (a < 1 || z < a || z > count) return null;
                for (int i = a; i <= z; i++) result.Add(i);
            }
            return result;
        }

        // ── 쓰기 ── picks: (문서, 남길 쪽 번호 0부터). 반환: 새 PDF 전체
        internal static byte[] Build(IList<KeyValuePair<Document, int[]>> picks)
        {
            var objects = new List<object> { null, null };   // 1번 = 목록(Catalog), 2번 = 쪽 모음(Pages)
            var kids = new List<object>();
            var maps = new Dictionary<Document, Dictionary<int, int>>();
            var queue = new Queue<KeyValuePair<Document, KeyValuePair<int, object>>>();   // (문서, (새 번호, 옛 값))

            // 쪽부터 번호를 잡아야 쪽끼리 가리키는 링크가 새 번호로 이어져요
            var pageSlots = new List<KeyValuePair<Document, KeyValuePair<int, object>>>();
            foreach (var pick in picks)
            {
                Dictionary<int, int> map;
                if (!maps.TryGetValue(pick.Key, out map)) maps[pick.Key] = map = new Dictionary<int, int>();
                foreach (int index in pick.Value)
                {
                    int number = objects.Count + 1;
                    objects.Add(null);
                    kids.Add(new Ref { Number = number });
                    int old = pick.Key.PageNumber(index);
                    if (old > 0 && !map.ContainsKey(old)) map[old] = number;
                    pageSlots.Add(new KeyValuePair<Document, KeyValuePair<int, object>>(pick.Key, new KeyValuePair<int, object>(number, pick.Key.PageDict(index))));
                }
            }
            if (kids.Count == 0) throw new InvalidDataException(L.T("남는 쪽이 하나도 없어요."));

            foreach (var slot in pageSlots)
            {
                var page = new Dict();
                page.AddRange((Dict)slot.Value.Value);
                page.Drop("/Parent"); page.Drop("/B"); page.Drop("/StructParents");
                var copy = (Dict)Copy(slot.Key, page, maps[slot.Key], objects, queue, 0);
                copy.Set("/Parent", new Ref { Number = 2 });
                objects[slot.Value.Key - 1] = copy;
            }
            while (queue.Count > 0)
            {
                var job = queue.Dequeue();
                objects[job.Value.Key - 1] = Copy(job.Key, job.Value.Value, maps[job.Key], objects, queue, 0);
                if (objects.Count > 2000000) throw new InvalidDataException(L.T("PDF 안의 항목이 너무 많아요."));
            }
            objects[0] = new Dict { new KeyValuePair<string, object>("/Type", new Raw("/Catalog")), new KeyValuePair<string, object>("/Pages", new Ref { Number = 2 }) };
            objects[1] = new Dict { new KeyValuePair<string, object>("/Type", new Raw("/Pages")), new KeyValuePair<string, object>("/Kids", kids),
                new KeyValuePair<string, object>("/Count", new Raw(kids.Count.ToString(CultureInfo.InvariantCulture))) };

            var file = new MemoryStream();
            Text(file, "%PDF-1.7\n%");
            file.Write(new byte[] { 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' }, 0, 5);
            var places = new long[objects.Count];
            for (int i = 0; i < objects.Count; i++)
            {
                places[i] = file.Position;
                Text(file, (i + 1) + " 0 obj\n");
                Write(file, objects[i]);
                Text(file, "\nendobj\n");
            }
            long xref = file.Position;
            Text(file, "xref\n0 " + (objects.Count + 1) + "\n0000000000 65535 f \n");
            foreach (long place in places) Text(file, place.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Text(file, "trailer\n<< /Size " + (objects.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            return file.ToArray();
        }

        private static object Copy(Document doc, object value, Dictionary<int, int> map, List<object> objects,
            Queue<KeyValuePair<Document, KeyValuePair<int, object>>> queue, int depth)
        {
            if (depth > 200) throw new InvalidDataException(L.T("PDF 구조가 너무 깊어요."));
            var reference = value as Ref;
            if (reference != null)
            {
                int number;
                if (map.TryGetValue(reference.Number, out number)) return new Ref { Number = number };
                object target = doc.Get(reference.Number);
                if (target == null) return new Raw("null");
                var head = target as Dict;
                var type = head == null ? null : head.Get("/Type") as Raw;
                // 안 가져가는 쪽·옛 쪽 모음·옛 목록은 끊어요(통째로 따라오지 않게)
                if (type != null && (type.Text == "/Page" || type.Text == "/Pages" || type.Text == "/Catalog")) return new Raw("null");
                number = objects.Count + 1;
                objects.Add(null);
                map[reference.Number] = number;
                queue.Enqueue(new KeyValuePair<Document, KeyValuePair<int, object>>(doc, new KeyValuePair<int, object>(number, target)));
                return new Ref { Number = number };
            }
            var dict = value as Dict;
            if (dict != null)
            {
                var copy = new Dict();
                foreach (var p in dict) copy.Add(new KeyValuePair<string, object>(p.Key, Copy(doc, p.Value, map, objects, queue, depth + 1)));
                return copy;
            }
            var list = value as List<object>;
            if (list != null) return list.Select(v => Copy(doc, v, map, objects, queue, depth + 1)).ToList();
            var stream = value as Stm;
            if (stream != null)
            {
                var head = new Dict();
                head.AddRange(stream.Head);
                head.Drop("/Length");
                head = (Dict)Copy(doc, head, map, objects, queue, depth + 1);
                head.Set("/Length", new Raw(stream.Data.Length.ToString(CultureInfo.InvariantCulture)));
                return new Stm { Head = head, Data = stream.Data };
            }
            return value ?? new Raw("null");
        }

        private static void Text(Stream to, string text)
        {
            var bytes = new byte[text.Length];
            for (int i = 0; i < text.Length; i++) bytes[i] = (byte)text[i];
            to.Write(bytes, 0, bytes.Length);
        }

        private static void Write(Stream to, object value)
        {
            var reference = value as Ref;
            if (reference != null) { Text(to, reference.Number + " 0 R"); return; }
            var raw = value as Raw;
            if (raw != null) { Text(to, raw.Text); return; }
            var dict = value as Dict;
            if (dict != null)
            {
                Text(to, "<<");
                foreach (var p in dict) { Text(to, " " + p.Key + " "); Write(to, p.Value); }
                Text(to, " >>");
                return;
            }
            var list = value as List<object>;
            if (list != null)
            {
                Text(to, "[");
                foreach (object v in list) { Text(to, " "); Write(to, v); }
                Text(to, " ]");
                return;
            }
            var stream = value as Stm;
            if (stream != null)
            {
                Write(to, stream.Head);
                Text(to, "\nstream\n");
                to.Write(stream.Data, 0, stream.Data.Length);
                Text(to, "\nendstream");
                return;
            }
            Text(to, "null");
        }
    }
}
