// 글꼴 크게 미리보기(12/3): 설치된 글꼴과 .ttf/.otf 파일을 큰 글씨로 비교한다.
// 읽기만 한다: 설치·삭제·레지스트리 변경 없음. 파일 글꼴은 칸칸 안에서만 쓰고 창을 닫으면 내려놓는다.
// 목록은 보이는 줄만 그리고, 글꼴 개체도 최근에 쓴 것 몇 개만 들고 있는다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace KanKan
{
    internal sealed class FontEntry
    {
        public string Name, English;
        public FontFamily Family;      // GDI+ 로 그리는 글꼴. null 이면 Face 를 GDI 로 그림(.otf)
        public string Face;
        public string File;            // '글꼴 파일 열기'로 본 것이면 그 경로
        public int Hangul;             // 0 모름 · 1 있음 · -1 없음
    }

    internal static class FontNative
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("gdi32.dll")] internal static extern IntPtr AddFontMemResourceEx(IntPtr data, uint size, IntPtr reserved, ref uint count);
        [DllImport("gdi32.dll")] internal static extern bool RemoveFontMemResourceEx(IntPtr handle);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight,
            uint italic, uint underline, uint strike, uint charset, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string face);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] internal static extern int SetTextColor(IntPtr dc, int color);
        [DllImport("gdi32.dll")] internal static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] internal static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern bool RestoreDC(IntPtr dc, int saved);
        [DllImport("gdi32.dll")] internal static extern int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] internal static extern uint GetFontUnicodeRanges(IntPtr dc, IntPtr glyphSet);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int DrawTextW(IntPtr dc, string text, int length, ref Rect box, uint format);
    }

    // 글꼴 파일 속 표(이름·들어 있는 글자) 읽기
    internal static class FontTables
    {
        private static int U16(byte[] b, long at) { return (b[at] << 8) | b[at + 1]; }
        private static long U32(byte[] b, long at) { return ((long)U16(b, at) << 16) | (uint)U16(b, at + 2); }

        private static long Table(byte[] b, string tag)
        {
            int count = U16(b, 4);
            for (int i = 0; i < count; i++)
                if (Encoding.ASCII.GetString(b, 12 + i * 16, 4) == tag) return U32(b, 12 + i * 16 + 8);
            return -1;
        }

        // 글꼴 가족 이름(Windows 이름표). 원하는 말이 없으면 영어, 그것도 없으면 아무거나.
        internal static string FamilyName(byte[] b, int language)
        {
            try
            {
                long name = Table(b, "name");
                if (name < 0) return null;
                int count = U16(b, name + 2);
                long strings = name + U16(b, name + 4);
                string english = null, any = null;
                for (int i = 0; i < count; i++)
                {
                    long record = name + 6 + i * 12;
                    if (U16(b, record) != 3 || U16(b, record + 6) != 1) continue;
                    string text = Encoding.BigEndianUnicode.GetString(b, (int)(strings + U16(b, record + 10)), U16(b, record + 8)).Trim('\0', ' ');
                    if (text.Length == 0) continue;
                    int lang = U16(b, record + 4);
                    if (lang == language) return text;
                    if (lang == 0x409) english = text;
                    if (any == null) any = text;
                }
                return english ?? any;
            }
            catch (IndexOutOfRangeException) { return null; }
            catch (ArgumentException) { return null; }
        }

        // 한글 '가'가 들어 있는지. 1 있음 · -1 없음 · 0 모름
        internal static int Hangul(byte[] b)
        {
            try
            {
                long cmap = Table(b, "cmap");
                if (cmap < 0) return 0;
                int tables = U16(b, cmap + 2);
                bool read = false;
                for (int i = 0; i < tables; i++)
                {
                    long at = cmap + U32(b, cmap + 4 + i * 8 + 4);
                    int format = U16(b, at);
                    if (format == 4)
                    {
                        int segments = U16(b, at + 6) / 2;
                        for (int s = 0; s < segments; s++)
                        {
                            int end = U16(b, at + 14 + s * 2), start = U16(b, at + 16 + segments * 2 + s * 2);
                            if (start <= 0xAC00 && 0xAC00 <= end && end != 0xFFFF) return 1;
                        }
                        read = true;
                    }
                    else if (format == 12)
                    {
                        long groups = U32(b, at + 12);
                        for (long g = 0; g < groups; g++)
                            if (U32(b, at + 16 + g * 12) <= 0xAC00 && 0xAC00 <= U32(b, at + 20 + g * 12)) return 1;
                        read = true;
                    }
                }
                return read ? -1 : 0;
            }
            catch (IndexOutOfRangeException) { return 0; }
            catch (ArgumentException) { return 0; }
        }
        // 표 목록이 파일 안에 제대로 들어 있는지, 꼭 필요한 표의 크기·범위가 맞는지 먼저 본다(12/3 검토1).
        // 겉(머리표·이름)만 멀쩡하고 속이 깨진 글꼴을 Windows 에 넘기지 않으려고.
        internal static void Check(byte[] b)
        {
            try { CheckTables(b); }
            catch (IndexOutOfRangeException) { throw new InvalidDataException(L.T("글꼴 파일 속이 깨져 있어요.")); }
        }

        private static void CheckTables(byte[] b)
        {
            Action bad = () => { throw new InvalidDataException(L.T("글꼴 파일 속이 깨져 있어요.")); };
            if (b.Length < 12) bad();
            long version = U32(b, 0);
            bool cff = version == 0x4F54544F, trueType = version == 0x00010000 || version == 0x74727565;
            if (!cff && !trueType) bad();
            int count = U16(b, 4);
            if (count < 4 || count > 64 || 12 + count * 16 > b.Length) bad();
            var tables = new Dictionary<string, KeyValuePair<long, long>>();
            for (int i = 0; i < count; i++)
            {
                int at = 12 + i * 16;
                for (int k = 0; k < 4; k++) if (b[at + k] < 0x20 || b[at + k] > 0x7E) bad();
                string tag = Encoding.ASCII.GetString(b, at, 4);
                long offset = U32(b, at + 8), length = U32(b, at + 12);
                if (offset < 12 + count * 16 || offset > b.Length || length > b.Length - offset || tables.ContainsKey(tag)) bad();
                tables[tag] = new KeyValuePair<long, long>(offset, length);
            }
            foreach (string need in new[] { "head", "name", "cmap", "maxp", "hhea", "hmtx" }) if (!tables.ContainsKey(need)) bad();
            if (trueType && (!tables.ContainsKey("glyf") || !tables.ContainsKey("loca"))) bad();
            if (cff && !tables.ContainsKey("CFF ") && !tables.ContainsKey("CFF2")) bad();
            Func<string, long> at0 = tag => tables[tag].Key;
            Func<string, long> len = tag => tables[tag].Value;

            if (len("head") < 54 || U32(b, at0("head") + 12) != 0x5F0F3CF5) bad();
            int em = U16(b, at0("head") + 18), locFormat = U16(b, at0("head") + 50);
            if (em < 16 || em > 16384 || locFormat > 1) bad();
            if (len("maxp") < 6) bad();
            int glyphs = U16(b, at0("maxp") + 4);
            if (glyphs < 1) bad();
            if (len("hhea") < 36) bad();
            int metrics = U16(b, at0("hhea") + 34);
            if (metrics < 1 || metrics > glyphs || len("hmtx") < 4L * metrics + 2L * (glyphs - metrics)) bad();
            if (trueType)
            {
                int step = locFormat == 0 ? 2 : 4;
                if (len("loca") < (long)(glyphs + 1) * step) bad();
                long previous = 0, glyf = len("glyf");
                for (int g = 0; g <= glyphs; g++)
                {
                    long where = at0("loca") + (long)g * step;
                    long value = step == 2 ? U16(b, where) * 2L : U32(b, where);
                    if (value < previous || value > glyf) bad();
                    previous = value;
                }
            }
            // name: 줄 목록과 글자 자리가 표 안에
            long name = at0("name"), nameLen = len("name");
            if (nameLen < 6) bad();
            int names = U16(b, name + 2), storage = U16(b, name + 4);
            if (6L + names * 12L > nameLen || storage > nameLen) bad();
            for (int i = 0; i < names; i++)
            {
                long record = name + 6 + i * 12;
                if ((long)storage + U16(b, record + 10) + U16(b, record + 8) > nameLen) bad();
            }
            // cmap: 작은 표마다 범위 확인
            long cmap = at0("cmap"), cmapLen = len("cmap");
            if (cmapLen < 4) bad();
            int subs = U16(b, cmap + 2);
            if (4L + subs * 8L > cmapLen) bad();
            for (int i = 0; i < subs; i++)
            {
                long off = U32(b, cmap + 4 + i * 8 + 4);
                if (off + 4 > cmapLen) bad();
                long sub = cmap + off;
                int format = U16(b, sub);
                if (format == 4)
                {
                    if (off + 14 > cmapLen) bad();
                    long subLen = U16(b, sub + 2);
                    int segX2 = U16(b, sub + 6);
                    if (off + subLen > cmapLen || 16L + segX2 * 4L > subLen) bad();
                }
                else if (format == 12)
                {
                    if (off + 16 > cmapLen) bad();
                    long groups = U32(b, sub + 12);
                    if (groups > 1000000 || off + 16 + groups * 12 > cmapLen) bad();
                }
            }
        }

        // GDI 로 그릴 글꼴(.otf)은 이름표를 이 창만 쓰는 새 이름으로 바꿔 등록한다.
        // 그래야 같은 가족 이름의 파일이 여럿이거나 같은 이름이 설치돼 있어도 '고른 그 파일'로 그려진다(12/3 검토1).
        internal static byte[] Renamed(byte[] b, string face)
        {
            int count = U16(b, 4), entry = -1;
            for (int i = 0; i < count; i++) if (Encoding.ASCII.GetString(b, 12 + i * 16, 4) == "name") entry = 12 + i * 16;
            if (entry < 0) throw new InvalidDataException(L.T("글꼴 이름표가 없어요."));
            // 1 가족 · 2 모양 · 3 고유 이름 · 4 전체 이름 · 5 판 · 6 PostScript (GDI 는 3·5 가 없으면 등록을 거절함)
            int[] ids = { 1, 2, 3, 4, 5, 6 };
            string[] values = { face, "Regular", face, face, "Version 1.0", face };
            var strings = new MemoryStream();
            var table = new MemoryStream();
            Action<int> u16 = v => { table.WriteByte((byte)(v >> 8)); table.WriteByte((byte)v); };
            u16(0); u16(ids.Length); u16(6 + ids.Length * 12);
            for (int i = 0; i < ids.Length; i++)
            {
                byte[] text = Encoding.BigEndianUnicode.GetBytes(values[i]);
                u16(3); u16(1); u16(0x409); u16(ids[i]); u16(text.Length); u16((int)strings.Length);
                strings.Write(text, 0, text.Length);
            }
            strings.WriteTo(table);
            while (table.Length % 4 != 0) table.WriteByte(0);
            byte[] fresh = table.ToArray();
            int start = (b.Length + 3) & ~3;
            var result = new byte[start + fresh.Length];
            Buffer.BlockCopy(b, 0, result, 0, b.Length);
            Buffer.BlockCopy(fresh, 0, result, start, fresh.Length);
            Put32(result, entry + 4, Sum(fresh));
            Put32(result, entry + 8, (uint)start);
            Put32(result, entry + 12, (uint)(fresh.Length));
            // 파일 전체 체크섬(head.checkSumAdjustment)도 새 내용에 맞춘다: 그 칸을 0 으로 두고 전체 합 → 0xB1B0AFBA - 합
            for (int i = 0; i < count; i++)
                if (Encoding.ASCII.GetString(result, 12 + i * 16, 4) == "head")
                {
                    int adjust = (int)U32(result, 12 + i * 16 + 8) + 8;
                    Put32(result, adjust, 0);
                    Put32(result, adjust, unchecked(0xB1B0AFBAu - Sum(result)));
                }
            return result;
        }

        // 4바이트씩 더한 값(길이는 4의 배수)
        internal static uint Sum(byte[] b)
        {
            uint sum = 0;
            for (int i = 0; i + 3 < b.Length; i += 4) sum = unchecked(sum + (uint)((b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]));
            return sum;
        }

        private static void Put32(byte[] b, int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
    }

    // 뒤 스레드에서 읽고 검사까지 마친 글꼴 파일 내용(화면 스레드는 등록만 한다)
    internal sealed class FontBytes
    {
        public string Path, English, Korean;
        public byte[] Data;
        public bool TrueType;
        public int Hangul;
    }

    // 파일 글꼴 하나: 설치하지 않고 이 프로그램 메모리에만 올린다.
    internal sealed class LoadedFont : IDisposable
    {
        internal static bool TestForceGdi;   // 점검용: .otf 길(GDI)을 .ttf 로 확인
        internal const long MaxBytes = 64L * 1048576;
        private static int faces;            // 새 이름 번호
        private PrivateFontCollection collection;
        private IntPtr memory, gdi;
        internal readonly List<FontEntry> Entries = new List<FontEntry>();
        internal string Path;
        internal long Bytes;                 // 이 글꼴이 붙잡고 있는 메모리(창 전체 한도 계산용)

        internal static bool IsFontFile(string path)
        {
            return path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".otf", StringComparison.OrdinalIgnoreCase);
        }

        // 뒤 스레드에서: 한 번 연 파일에서 크기 한도까지만 읽고 속을 검사한다. 못 읽으면 쉬운 말이 든 InvalidDataException.
        // reserve: 크기를 안 뒤 메모리를 잡기 전에 부름. false 면 읽지 않음.
        internal static FontBytes Read(string path, Func<long, bool> reserve = null)
        {
            byte[] b;
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long length = stream.Length;   // 한 번만 읽은 크기로 검사·예약·배열(그 사이 크기가 바뀌어도 예약을 안 넘음)
                    if (length > MaxBytes) throw new InvalidDataException(L.T("파일이 너무 커요(64MB까지)."));
                    if (reserve != null && !reserve(length)) throw new InvalidDataException(FontPreviewForm.TooMuch);
                    b = new byte[length];
                    int got = 0, n;
                    while (got < b.Length && (n = stream.Read(b, got, b.Length - got)) > 0) got += n;
                    if (got != b.Length) throw new InvalidDataException(L.T("파일을 끝까지 읽지 못했어요."));
                }
            }
            catch (FileNotFoundException) { throw new InvalidDataException(L.T("그 파일이 지금은 없어요.")); }
            catch (DirectoryNotFoundException) { throw new InvalidDataException(L.T("그 파일이 지금은 없어요.")); }
            bool cff = b.Length > 12 && b[0] == 'O' && b[1] == 'T' && b[2] == 'T' && b[3] == 'O';
            bool trueType = b.Length > 12 && ((b[0] == 0 && b[1] == 1 && b[2] == 0 && b[3] == 0) || (b[0] == 't' && b[1] == 'r' && b[2] == 'u' && b[3] == 'e'));
            if (!cff && !trueType) throw new InvalidDataException(L.T("글꼴 파일(.ttf·.otf)이 아니거나 깨진 것 같아요."));
            FontTables.Check(b);
            string english = FontTables.FamilyName(b, 0x409);
            if (english == null) throw new InvalidDataException(L.T("글꼴 파일(.ttf·.otf)이 아니거나 깨진 것 같아요."));
            return new FontBytes { Path = path, Data = b, TrueType = trueType, English = english, Korean = FontTables.FamilyName(b, 0x412), Hangul = FontTables.Hangul(b) };
        }

        internal static LoadedFont Open(string path) { return Load(Read(path)); }

        // 화면 스레드에서: 이 프로그램 메모리에만 등록
        internal static LoadedFont Load(FontBytes data)
        {
            var font = new LoadedFont { Path = data.Path };
            try
            {
                byte[] b = data.Data;
                if (data.TrueType && !TestForceGdi)
                {
                    font.memory = Marshal.AllocCoTaskMem(b.Length);
                    Marshal.Copy(b, 0, font.memory, b.Length);
                    font.Bytes = b.Length;
                    font.collection = new PrivateFontCollection();
                    try { font.collection.AddMemoryFont(font.memory, b.Length); }
                    catch (ArgumentException) { }
                    catch (ExternalException) { }
                    foreach (FontFamily family in font.collection.Families)
                        font.Entries.Add(new FontEntry { Name = family.Name, English = data.English, Family = family, File = data.Path, Hangul = data.Hangul });
                    if (font.Entries.Count > 0) return font;
                    font.Dispose();                                  // GDI+ 가 못 읽으면 아래 GDI 길로
                    font = new LoadedFont { Path = data.Path };
                }
                string face = "KanKanPreview" + System.Threading.Interlocked.Increment(ref faces).ToString("D4");
                byte[] renamed = FontTables.Renamed(b, face);
                font.memory = Marshal.AllocCoTaskMem(renamed.Length);
                Marshal.Copy(renamed, 0, font.memory, renamed.Length);
                font.Bytes = renamed.Length;
                uint count = 0;
                font.gdi = FontNative.AddFontMemResourceEx(font.memory, (uint)renamed.Length, IntPtr.Zero, ref count);
                if (font.gdi == IntPtr.Zero || count == 0) throw new InvalidDataException(L.T("Windows가 이 글꼴을 읽지 못했어요."));
                font.Entries.Add(new FontEntry { Name = data.Korean ?? data.English, English = data.English, Face = face, File = data.Path, Hangul = data.Hangul });
                return font;
            }
            catch { font.Dispose(); throw; }
        }

        public void Dispose()
        {
            if (collection != null) { collection.Dispose(); collection = null; }
            if (gdi != IntPtr.Zero) { FontNative.RemoveFontMemResourceEx(gdi); gdi = IntPtr.Zero; }
            if (memory != IntPtr.Zero) { Marshal.FreeCoTaskMem(memory); memory = IntPtr.Zero; }
        }
    }

    // 즐겨찾기·마지막 문구와 크기: data\fonts.txt
    internal sealed class FontSettings
    {
        internal const string FileName = "fonts.txt";
        internal const string DefaultSample = "가나다라 마바사 ABC abc 123";
        internal readonly HashSet<string> Stars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal string Sample = DefaultSample;
        internal int Size = 36;

        internal static FontSettings Load()
        {
            var s = new FontSettings();
            try
            {
                string path = Path.Combine(Store.Dir, FileName);
                if (!File.Exists(path)) return s;
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int at = line.IndexOf('=');
                    if (at < 1) continue;
                    string key = line.Substring(0, at), value = line.Substring(at + 1);
                    int n;
                    if (key == "star" && value.Length > 0) s.Stars.Add(value);
                    else if (key == "text") s.Sample = value;
                    else if (key == "size" && int.TryParse(value, out n)) s.Size = Math.Max(12, Math.Min(200, n));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        internal void Save()
        {
            var lines = new List<string> { "text=" + Sample.Replace("\r", " ").Replace("\n", " "), "size=" + Size };
            lines.AddRange(Stars.OrderBy(x => x).Select(x => "star=" + x));
            Store.SafeWrite(Path.Combine(Store.Dir, FileName), lines);
        }
    }

    // 글꼴 목록: 보이는 줄만 그린다.
    internal sealed class FontListView : Control
    {
        internal const int CacheLimit = 40;
        internal List<FontEntry> Rows = new List<FontEntry>();
        internal HashSet<string> Stars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal string EmptyText = "";
        internal Action<FontEntry> Picked, Starred;
        internal Action<string> Tip;
        internal int PaintedRows;                 // 점검용: 마지막에 그린 줄 수
        private readonly Dictionary<FontEntry, Font> cache = new Dictionary<FontEntry, Font>();
        private readonly List<FontEntry> recent = new List<FontEntry>();
        private string sample = "";
        private int points = 36;
        private int scroll, selected = -1, hover = -1, dragFrom = -1, dragScroll;
        private bool hoverStar;
        private float unit = 1f, dpi = 96f;
        private Font small, bold, symbol;
        private FontEntry copied;
        private readonly Timer flash = new Timer { Interval = 1800 };

        internal FontListView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleName = L.T("글꼴 목록");
            flash.Tick += delegate { flash.Stop(); copied = null; Invalidate(); };
        }

        internal int CachedFonts { get { return cache.Count; } }
        internal int Selected { get { return selected; } }
        internal int ScrollOffset { get { return scroll; } }
        internal FontEntry Copied { get { return copied; } }
        private int S(int px) { return (int)Math.Round(px * unit); }
        private float SamplePixels { get { return points * dpi / 72f; } }
        private int HeadHeight { get { return (bold == null ? 18 : bold.Height) + S(10); } }
        internal int RowHeight { get { return HeadHeight + (int)Math.Ceiling(SamplePixels * 1.4f) + S(10); } }
        internal int ContentHeight { get { return Rows.Count * RowHeight; } }
        private int BarWidth { get { return S(14); } }

        private void EnsureFonts()
        {
            if (small != null) return;
            using (var g = CreateGraphics()) dpi = g.DpiX;
            unit = dpi / 96f * Math.Max(1f, ExplorerTheme.Zoom);
            small = ExplorerTheme.UiFont(8.5f);
            bold = ExplorerTheme.UiFont(9.5f, FontStyle.Bold);
            symbol = new Font("Segoe UI Symbol", 12f * Math.Max(1f, ExplorerTheme.Zoom));
        }

        internal void ThemeChanged()
        {
            DropUiFonts();
            Invalidate();
        }

        private void DropUiFonts()
        {
            if (symbol != null) symbol.Dispose();
            small = bold = symbol = null;
        }

        private void DropCache()
        {
            foreach (Font f in cache.Values) f.Dispose();
            cache.Clear(); recent.Clear();
        }

        // 내려놓을 파일 글꼴의 그림 개체를 먼저 버린다.
        internal void Forget(IEnumerable<FontEntry> entries)
        {
            foreach (FontEntry entry in entries.ToArray())
            {
                Font font;
                if (cache.TryGetValue(entry, out font)) { font.Dispose(); cache.Remove(entry); recent.Remove(entry); }
                if (entry == copied) copied = null;
            }
        }

        internal void SetRows(List<FontEntry> rows)
        {
            Rows = rows; scroll = 0; selected = -1; hover = -1;
            Invalidate();
        }

        internal void SetSample(string text, int size)
        {
            if (size != points)
            {
                EnsureFonts();
                double at = Rows.Count == 0 ? 0 : scroll / (double)RowHeight;    // 크기를 바꿔도 보던 글꼴 자리
                points = size; DropCache();
                scroll = (int)(at * RowHeight);
                Clamp();
            }
            sample = text;
            Invalidate();
        }

        private void Clamp() { scroll = Math.Max(0, Math.Min(scroll, ContentHeight - ClientSize.Height)); }

        internal void ScrollTo(int offset) { EnsureFonts(); scroll = offset; Clamp(); Invalidate(); }

        // 최근에 그린 글꼴만 들고 있는다.
        private Font FontFor(FontEntry entry)
        {
            Font font;
            if (cache.TryGetValue(entry, out font)) { recent.Remove(entry); recent.Add(entry); return font; }
            try
            {
                FontStyle style = FontStyle.Regular;
                foreach (FontStyle s in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
                    if (entry.Family.IsStyleAvailable(s)) { style = s; break; }
                font = new Font(entry.Family, SamplePixels, style, GraphicsUnit.Pixel);
            }
            catch (ArgumentException) { return null; }
            catch (ExternalException) { return null; }
            cache[entry] = font; recent.Add(entry);
            while (recent.Count > CacheLimit) { FontEntry old = recent[0]; recent.RemoveAt(0); cache[old].Dispose(); cache.Remove(old); }
            return font;
        }

        // 설치된 글꼴에 한글이 들어 있는지(없으면 Windows 가 다른 글꼴로 대신 그려서 헷갈린다)
        private static int HangulOf(Graphics g, FontEntry entry, Font font)
        {
            IntPtr handle = IntPtr.Zero, buffer = IntPtr.Zero, dc = IntPtr.Zero;
            try
            {
                handle = font.ToHfont();
                dc = g.GetHdc();
                IntPtr old = FontNative.SelectObject(dc, handle);
                try
                {
                    uint size = FontNative.GetFontUnicodeRanges(dc, IntPtr.Zero);
                    if (size == 0) return 0;
                    buffer = Marshal.AllocHGlobal((int)size);
                    if (FontNative.GetFontUnicodeRanges(dc, buffer) == 0) return 0;
                    int ranges = Marshal.ReadInt32(buffer, 12);
                    for (int i = 0; i < ranges; i++)
                    {
                        int low = (ushort)Marshal.ReadInt16(buffer, 16 + i * 4), count = (ushort)Marshal.ReadInt16(buffer, 18 + i * 4);
                        if (low <= 0xAC00 && 0xAC00 < low + count) return 1;
                    }
                    return -1;
                }
                finally { FontNative.SelectObject(dc, old); }
            }
            catch (ArgumentException) { return 0; }
            catch (ExternalException) { return 0; }
            finally
            {
                if (dc != IntPtr.Zero) g.ReleaseHdc(dc);
                if (handle != IntPtr.Zero) FontNative.DeleteObject(handle);
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            }
        }

        private void DrawSample(Graphics g, FontEntry entry, Rectangle box, Color ink)
        {
            if (entry.Family != null)
            {
                Font font = FontFor(entry);
                if (font == null) { TextRenderer.DrawText(g, L.T("이 글꼴은 그릴 수 없어요"), small, box, ink, TextFormatFlags.NoPrefix); return; }
                var state = g.Save();
                g.SetClip(box, System.Drawing.Drawing2D.CombineMode.Intersect);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var brush = new SolidBrush(ink))
                using (var format = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center })
                {
                    try { g.DrawString(sample, font, brush, new RectangleF(box.Left, box.Top, 20000, box.Height), format); }
                    catch (ExternalException) { }
                }
                g.Restore(state);
                return;
            }
            // .otf: GDI 로 그린다
            IntPtr dc = g.GetHdc();
            int saved = FontNative.SaveDC(dc);
            IntPtr handle = FontNative.CreateFontW(-(int)SamplePixels, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, entry.Face);
            try
            {
                FontNative.IntersectClipRect(dc, box.Left, box.Top, box.Right, box.Bottom);
                FontNative.SelectObject(dc, handle);
                FontNative.SetBkMode(dc, 1);
                FontNative.SetTextColor(dc, ColorTranslator.ToWin32(ink));
                var r = new FontNative.Rect { Left = box.Left, Top = box.Top, Right = box.Right, Bottom = box.Bottom };
                FontNative.DrawTextW(dc, sample, sample.Length, ref r, 0x20 | 0x4 | 0x800);   // 한 줄 · 세로 가운데 · & 그대로
            }
            finally
            {
                FontNative.RestoreDC(dc, saved);
                FontNative.DeleteObject(handle);
                g.ReleaseHdc(dc);
            }
        }

        internal Rectangle RowBox(int index) { EnsureFonts(); return new Rectangle(0, index * RowHeight - scroll, Math.Max(0, ClientSize.Width - BarWidth), RowHeight); }
        internal Rectangle StarBox(int index) { Rectangle r = RowBox(index); return new Rectangle(r.Left + S(6), r.Top + S(2), S(30), HeadHeight - S(2)); }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            EnsureFonts();
            Graphics g = e.Graphics;
            bool high = SystemInformation.HighContrast;
            Color field = high ? SystemColors.Window : ExplorerTheme.Field;
            g.Clear(field);
            PaintedRows = 0;
            if (Rows.Count == 0)
            {
                TextRenderer.DrawText(g, EmptyText, bold, ClientRectangle, high ? SystemColors.WindowText : TodayColors.Ensure(ExplorerTheme.SubInk(field), field, 4.5),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            Clamp();
            int height = RowHeight;
            for (int i = scroll / height; i < Rows.Count; i++)
            {
                Rectangle row = RowBox(i);
                if (row.Top >= ClientSize.Height) break;
                if (!row.IntersectsWith(e.ClipRectangle)) continue;
                PaintedRows++;
                FontEntry entry = Rows[i];
                bool pick = i == selected, over = i == hover;
                Color back = high ? (pick ? SystemColors.Highlight : SystemColors.Window)
                    : pick ? SkinPalette.Mix(field, ExplorerTheme.Palette.Accent, .18) : over ? SkinPalette.Mix(field, ExplorerTheme.Palette.Accent, .08) : i % 2 == 0 ? field : ExplorerTheme.Surface;
                Color ink = high ? (pick ? SystemColors.HighlightText : SystemColors.WindowText) : TodayColors.Ensure(ExplorerTheme.Text, back, 4.5);
                Color soft = high ? ink : TodayColors.Ensure(ExplorerTheme.SubInk(back), back, 4.5);
                using (var brush = new SolidBrush(back)) g.FillRectangle(brush, row);

                bool starred = entry.File == null && Stars.Contains(entry.Name);
                Rectangle star = StarBox(i);
                if (entry.File == null)
                {
                    Color gold = high ? ink : TodayColors.Ensure(starred ? Color.FromArgb(0xD9, 0x8E, 0x04) : soft, back, 3.0);
                    TextRenderer.DrawText(g, starred ? "★" : "☆", symbol, star, over && hoverStar ? ink : gold, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                Font own = entry.Family == null ? null : FontFor(entry);
                if (entry.Hangul == 0 && own != null) entry.Hangul = HangulOf(g, entry, own);
                int left = star.Right + S(6);
                var head = new Rectangle(left, row.Top + S(4), Math.Max(10, row.Right - left - S(8)), HeadHeight - S(4));
                int used = TextRenderer.MeasureText(g, entry.Name, bold, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
                TextRenderer.DrawText(g, entry.Name, bold, head, ink, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                string more = "";
                if (entry == copied) more = L.T("✔ 이름을 복사했어요");
                else
                {
                    if (!String.IsNullOrEmpty(entry.English) && !String.Equals(entry.English, entry.Name, StringComparison.OrdinalIgnoreCase)) more = entry.English;
                    if (entry.File != null) more = L.F("파일에서 보는 중(설치 안 함) · {0}{1}", Path.GetFileName(entry.File), (more.Length > 0 ? " · " + more : ""));
                    if (entry.Hangul < 0) more = L.F("한글 없음(한글은 다른 글꼴로 대신 보여요){0}", (more.Length > 0 ? " · " + more : ""));
                }
                if (more.Length > 0 && head.Width - used > S(40))
                    TextRenderer.DrawText(g, more, small, new Rectangle(head.Left + used + S(12), head.Top, head.Width - used - S(12), head.Height), entry == copied ? ink : soft,
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                DrawSample(g, entry, new Rectangle(left, row.Top + HeadHeight, Math.Max(10, row.Right - left - S(4)), row.Height - HeadHeight - S(4)), ink);
                using (var pen = new Pen(high ? SystemColors.WindowText : ExplorerTheme.Divider)) g.DrawLine(pen, row.Left, row.Bottom - 1, row.Right, row.Bottom - 1);
                if (pick) using (var brush = new SolidBrush(high ? ink : TodayColors.Ensure(ExplorerTheme.Palette.Accent, back, 3.0))) g.FillRectangle(brush, row.Left, row.Top, S(3), row.Height);
            }
            Rectangle thumb = Thumb();
            if (!thumb.IsEmpty)
                using (var brush = new SolidBrush(high ? SystemColors.WindowText : TodayColors.Ensure(ExplorerTheme.MutedText, field, 3.0)))
                    g.FillRectangle(brush, Rectangle.Inflate(thumb, -S(3), -1));
        }

        internal Rectangle Thumb()
        {
            int total = ContentHeight, view = ClientSize.Height;
            if (total <= view || view <= 0) return Rectangle.Empty;
            int size = Math.Max(S(32), (int)((long)view * view / total));
            int at = (int)((long)(view - size) * scroll / (total - view));
            return new Rectangle(ClientSize.Width - BarWidth, at, BarWidth, size);
        }

        private int IndexAt(Point p)
        {
            if (Rows.Count == 0 || p.Y < 0 || p.Y >= ClientSize.Height || p.X < 0 || p.X >= ClientSize.Width - BarWidth) return -1;
            int i = (p.Y + scroll) / RowHeight;
            return i < Rows.Count ? i : -1;
        }

        internal void ClickAt(Point p)
        {
            int i = IndexAt(p);
            if (i < 0) return;
            if (Rows[i].File == null && StarBox(i).Contains(p)) { if (Starred != null) Starred(Rows[i]); Invalidate(); return; }
            selected = i;
            Pick(Rows[i]);
        }

        private void Pick(FontEntry entry)
        {
            if (Picked != null) Picked(entry);
            copied = entry;
            flash.Stop(); flash.Start();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            Rectangle thumb = Thumb();
            if (!thumb.IsEmpty && e.X >= ClientSize.Width - BarWidth)
            {
                if (thumb.Contains(e.Location)) { dragFrom = e.Y; dragScroll = scroll; }
                else ScrollTo(scroll + (e.Y < thumb.Top ? -ClientSize.Height : ClientSize.Height));
                return;
            }
            ClickAt(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragFrom >= 0)
            {
                Rectangle thumb = Thumb();
                int travel = ClientSize.Height - thumb.Height;
                if (travel > 0) ScrollTo(dragScroll + (int)((long)(e.Y - dragFrom) * (ContentHeight - ClientSize.Height) / travel));
                return;
            }
            HoverAt(e.Location);
        }

        internal void HoverAt(Point p)
        {
            int i = IndexAt(p);
            bool star = i >= 0 && Rows[i].File == null && StarBox(i).Contains(p);
            if (i == hover && star == hoverStar) return;
            if (hover >= 0) Invalidate(RowBox(hover));
            hover = i; hoverStar = star;
            if (i >= 0) Invalidate(RowBox(i));
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            if (Tip != null) Tip(star ? L.T("자주 쓰는 글꼴을 모아 둘 때\n누르면 즐겨찾기를 켜고 꺼요") : L.T("서류의 글꼴 칸에 붙여 넣을 때\n누르면 글꼴 이름을 복사해요"));
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragFrom = -1; }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); HoverAt(new Point(-1, -1)); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollTo(scroll - e.Delta * Math.Max(S(60), Math.Min(RowHeight, ClientSize.Height / 2)) / 120); }   // 곱한 뒤 나눔: 터치패드처럼 120보다 작게 오는 휠도 움직이게

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Rows.Count == 0) return;
            EnsureFonts();
            int page = Math.Max(1, ClientSize.Height / RowHeight), next = selected;
            if (e.KeyCode == Keys.Down) next++;
            else if (e.KeyCode == Keys.Up) next--;
            else if (e.KeyCode == Keys.PageDown) next += page;
            else if (e.KeyCode == Keys.PageUp) next -= page;
            else if (e.KeyCode == Keys.Home) next = 0;
            else if (e.KeyCode == Keys.End) next = Rows.Count - 1;
            else if (e.KeyCode == Keys.Enter && selected >= 0) { Pick(Rows[selected]); e.Handled = true; return; }
            else if (e.KeyCode == Keys.Space && selected >= 0 && Rows[selected].File == null) { if (Starred != null) Starred(Rows[selected]); Invalidate(); e.Handled = true; return; }
            else return;
            selected = Math.Max(0, Math.Min(Rows.Count - 1, next));
            int top = selected * RowHeight;
            if (top < scroll) scroll = top;
            else if (top + RowHeight > scroll + ClientSize.Height) scroll = Math.Min(top, top + RowHeight - ClientSize.Height);
            Clamp(); Invalidate(); e.Handled = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { flash.Dispose(); DropCache(); DropUiFonts(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class FontPreviewForm : Form
    {
        internal const string WhenLine = "서류·현수막 글꼴을 고를 때 써요. 문구를 치고 크기를 끌어 비교하고, 마음에 드는 줄을 누르면 이름이 복사돼요.";
        internal static Action<string> CopyText = text => Clipboard.SetText(text);        // 점검 때 바꿔 끼움
        internal static string TestUserFontDir;                                           // 점검용(평소엔 null)

        internal readonly TextBox Sample = new TextBox(), Search = new TextBox();
        internal readonly TrackBar SizeBar = new TrackBar { Minimum = 12, Maximum = 200, TickStyle = TickStyle.None, SmallChange = 1, LargeChange = 10 };
        internal readonly CheckBox StarsOnly = new CheckBox { Text = L.T("★ 즐겨찾기만"), AutoSize = true };
        internal readonly FontListView List = new FontListView { Dock = DockStyle.Fill };
        internal readonly Label Status = new Label { Dock = DockStyle.Bottom, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        internal readonly Label SizeText = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly Label hint = new Label { Text = WhenLine, Dock = DockStyle.Fill, AutoSize = true };
        private readonly RoundedButton openButton = new RoundedButton { Text = L.T("글꼴 파일 열기…"), AutoSize = true, MinimumSize = new Size(0, 36) };
        private readonly RoundedButton windowsButton = new RoundedButton { Text = L.T("Windows로 열기"), AutoSize = true, Visible = false, MinimumSize = new Size(0, 36) };
        private readonly RoundedButton removeButton = new RoundedButton { Text = L.T("파일 글꼴 빼기"), AutoSize = true, Visible = false, MinimumSize = new Size(0, 36) };
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 9000 };
        private readonly FontSettings settings = FontSettings.Load();
        private readonly InstalledFontCollection installed = new InstalledFontCollection();
        private readonly List<FontEntry> all = new List<FontEntry>();
        private readonly List<LoadedFont> files = new List<LoadedFont>(), mine = new List<LoadedFont>();
        private readonly TableLayoutPanel top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(8, 6, 8, 6) };
        private readonly bool quiet;
        private string listTip;

        internal int InstalledCount { get { return all.Count; } }
        internal IList<LoadedFont> Files { get { return files; } }
        internal FontSettings Settings { get { return settings; } }
        protected override bool ShowWithoutActivation { get { return quiet; } }

        internal FontPreviewForm(bool testQuiet)
        {
            quiet = testQuiet;
            Text = L.T("글꼴 크게 미리보기");
            float unit;
            using (var g = CreateGraphics()) unit = g.DpiX / 96f * Math.Max(1f, ExplorerTheme.Zoom);
            Font = ExplorerTheme.UiFont(9.5f);
            Size = new Size((int)(900 * unit), (int)(660 * unit));
            MinimumSize = new Size((int)(560 * unit), (int)(420 * unit));
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = false; KeyPreview = true; AllowDrop = true;
            ShowInTaskbar = false;

            LoadInstalled();

            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.Controls.Add(hint, 0, 0); top.SetColumnSpan(hint, 4);
            hint.Margin = new Padding(3, 2, 3, 8);
            Func<string, Label> caption = text => new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
            Sample.Dock = Search.Dock = DockStyle.Fill;
            SizeBar.Dock = DockStyle.Fill; SizeBar.AutoSize = false; SizeBar.Height = (int)(30 * unit);
            Label sampleCaption = caption(L.T("문구")), sizeCaption = caption(L.T("크기")), searchCaption = caption(L.T("이름 찾기"));
            top.Controls.Add(sampleCaption, 0, 1); top.Controls.Add(Sample, 1, 1); top.Controls.Add(openButton, 2, 1); top.SetColumnSpan(openButton, 2);
            top.Controls.Add(sizeCaption, 0, 2); top.Controls.Add(SizeBar, 1, 2); top.Controls.Add(SizeText, 2, 2); top.SetColumnSpan(SizeText, 2);
            top.Controls.Add(searchCaption, 0, 3); top.Controls.Add(Search, 1, 3); top.Controls.Add(StarsOnly, 2, 3); top.SetColumnSpan(StarsOnly, 2);
            top.Controls.Add(windowsButton, 2, 4); top.Controls.Add(removeButton, 3, 4);
            StarsOnly.Anchor = openButton.Anchor = AnchorStyles.Left;
            Status.Height = (int)(24 * unit); Status.Padding = new Padding(8, 0, 8, 0);
            Controls.Add(List);
            Controls.Add(top);
            Controls.Add(Status);

            Action<Control, string> tip = (control, text) => tips.SetToolTip(control, text);
            foreach (Control c in new Control[] { Sample, sampleCaption }) tip(c, L.T("서류 제목을 미리 써 보고 싶을 때\n여기 친 글이 모든 글꼴로 보여요"));
            foreach (Control c in new Control[] { SizeBar, SizeText, sizeCaption }) tip(c, L.T("제목·현수막 크기를 가늠할 때\n12~200pt 로 끌어 보세요"));
            foreach (Control c in new Control[] { Search, searchCaption }) tip(c, L.T("이름을 아는 글꼴을 찾을 때\n한글·영어 이름 모두 돼요"));
            tip(StarsOnly, L.T("자주 쓰는 글꼴만 볼 때\n글꼴 앞 ☆ 를 눌러 담아요"));
            tip(openButton, L.T("받은 글꼴을 설치 전에 볼 때\n.ttf·.otf 파일을 골라요"));
            tip(windowsButton, L.T("정말 설치하고 싶을 때\nWindows 글꼴 화면이 열려요"));
            tip(removeButton, L.T("파일 글꼴을 그만 볼 때\n목록에서만 빼요(파일은 그대로)"));
            tip(hint, L.T("서류 글꼴을 고를 때 써요"));
            List.Tip = text => { if (text != listTip) { listTip = text; tips.SetToolTip(List, text); } };
            List.Stars = settings.Stars;
            List.Picked = CopyName;
            List.Starred = ToggleStar;

            Sample.Text = settings.Sample;
            SizeBar.Value = settings.Size;
            Sample.TextChanged += delegate { ShowSample(); };
            SizeBar.ValueChanged += delegate { ShowSample(); };
            Search.TextChanged += delegate { Filter(); };
            StarsOnly.CheckedChanged += delegate { Filter(); };
            openButton.Click += delegate { ChooseFile(); };
            windowsButton.Click += delegate { if (files.Count > 0) FileLauncher.Open(this, files[files.Count - 1].Path); };
            removeButton.Click += delegate { RemoveFiles(); };
            DragEnter += delegate(object s, DragEventArgs e) { e.Effect = Dropped(e).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += delegate(object s, DragEventArgs e) { foreach (string path in Dropped(e)) AddFile(path); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); }
                else if (e.KeyData == (Keys.Control | Keys.F)) { e.SuppressKeyPress = true; Search.Focus(); Search.SelectAll(); }
                else if (e.KeyCode == Keys.Down && Search.Focused) { e.SuppressKeyPress = true; List.Focus(); }
            };
            ApplyFontSkin();
            ShowSample();
            Filter();
        }

        private static string[] Dropped(DragEventArgs e)
        {
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            return paths == null ? new string[0] : paths.Where(LoadedFont.IsFontFile).Take(20).ToArray();
        }

        // 창 하나가 붙잡는 글꼴 메모리 한도(12/3 검토1: 여러 번 추가해도 계속 쌓이지 않게)
        internal const int MaxFiles = 20;
        internal const long MaxFileBytes = 128L * 1048576, MaxMineBytes = 128L * 1048576;
        internal const string TooMuch = "파일 글꼴은 합쳐 128MB까지 볼 수 있어요. '파일 글꼴 빼기' 뒤 다시 골라 주세요.";
        // 고른 파일은 읽기 전에 자리를 먼저 잡는다: 올려 둔 것 + 읽는 중인 것을 합쳐 MaxFileBytes 까지
        private readonly object budget = new object();
        private long heldBytes, readingBytes;
        internal long ReadingBytes { get { lock (budget) return readingBytes; } }   // 점검용

        private bool Reserve(long bytes)   // 같은 파일을 다시 골라도 옛 글꼴은 새것을 올릴 때까지 메모리에 있으니 빼지 않음
        {
            lock (budget)
            {
                if (heldBytes + readingBytes + bytes > MaxFileBytes) return false;
                readingBytes += bytes;
                return true;
            }
        }

        private void CountHeld() { long sum = files.Sum(f => f.Bytes); lock (budget) heldBytes = sum; }
        private readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int loading;
        internal int Loading { get { return loading; } }   // 뒤에서 읽는 중인 파일 수(점검용)

        private void LoadInstalled()
        {
            foreach (FontFamily family in installed.Families)
            {
                string english;
                try { english = family.GetName(1033); }
                catch (ArgumentException) { english = family.Name; }
                if (seen.Add(family.Name)) all.Add(new FontEntry { Name = family.Name, English = english, Family = family });
            }
            all.Sort((a, b) => String.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            // '나만 설치'한 글꼴은 Windows 목록에서 빠질 수 있어 그 폴더도 읽는다(읽기만 · 뒤에서 · 합쳐 128MB까지).
            string folder = TestUserFontDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");
            loading++;
            if (IsHandleCreated) ReadMine(folder);
            else
            {
                EventHandler once = null;
                once = delegate { HandleCreated -= once; ReadMine(folder); };
                HandleCreated += once;
            }
        }

        private void ReadMine(string folder)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var read = new List<FontBytes>();
                long total = 0;
                try
                {
                    if (Directory.Exists(folder))
                        foreach (string path in Directory.EnumerateFiles(folder).Where(LoadedFont.IsFontFile).Take(500))
                        {
                            try
                            {
                                if (total + new FileInfo(path).Length > MaxMineBytes) break;
                                FontBytes data = LoadedFont.Read(path);
                                total += data.Data.Length;
                                read.Add(data);
                            }
                            catch (InvalidDataException) { }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                        }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                OnWindow(() => AddMine(read));
            });
        }

        private void AddMine(List<FontBytes> read)
        {
            loading--;
            bool added = false;
            foreach (FontBytes data in read)
            {
                LoadedFont font;
                try { font = LoadedFont.Load(data); }
                catch (InvalidDataException) { continue; }
                catch (ExternalException) { continue; }
                var fresh = font.Entries.Where(x => seen.Add(x.Name)).ToList();
                if (fresh.Count == 0) { font.Dispose(); continue; }
                foreach (FontEntry x in fresh) { x.File = null; all.Add(x); }
                mine.Add(font);
                added = true;
            }
            if (!added) return;
            all.Sort((a, b) => String.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            Filter();
        }

        // 창이 아직 살아 있을 때만 화면 스레드에서
        private void OnWindow(Action act)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) act(); });
            }
            catch (InvalidOperationException) { }
        }

        internal void ApplyFontSkin()
        {
            MainForm.ApplySkinTo(this);
            Color back = SystemInformation.HighContrast ? SystemColors.Window : ExplorerTheme.Surface;
            top.BackColor = back;
            Color soft = SystemInformation.HighContrast ? SystemColors.WindowText : TodayColors.Ensure(ExplorerTheme.SubInk(back), back, 4.5);
            Color text = SystemInformation.HighContrast ? SystemColors.WindowText : TodayColors.Ensure(ExplorerTheme.Text, back, 4.5);
            foreach (Control c in top.Controls) if (c is Label || c is CheckBox) c.ForeColor = text;
            SizeBar.BackColor = back;
            hint.ForeColor = soft; Status.ForeColor = soft; Status.BackColor = back;
            List.ThemeChanged();
        }

        private void ShowSample()
        {
            SizeText.Text = SizeBar.Value + "pt";
            settings.Size = SizeBar.Value;
            settings.Sample = Sample.Text;
            List.SetSample(Sample.Text.Length == 0 ? FontSettings.DefaultSample : Sample.Text, SizeBar.Value);
        }

        // 파일에서 연 글꼴 → 즐겨찾기 → 나머지(이름순)
        internal void Filter()
        {
            string find = Search.Text.Trim();
            Func<FontEntry, bool> match = f => find.Length == 0 || f.Name.IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0
                || (f.English != null && f.English.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0);
            var rows = new List<FontEntry>();
            if (!StarsOnly.Checked) rows.AddRange(files.AsEnumerable().Reverse().SelectMany(f => f.Entries).Where(match));
            rows.AddRange(all.Where(f => settings.Stars.Contains(f.Name) && match(f)));
            if (!StarsOnly.Checked) rows.AddRange(all.Where(f => !settings.Stars.Contains(f.Name) && match(f)));
            List.EmptyText = StarsOnly.Checked && settings.Stars.Count == 0 ? L.T("즐겨찾기가 아직 없어요. 글꼴 앞의 ☆ 를 눌러 담아 보세요.")
                : L.T("그 이름의 글꼴이 없어요.");
            List.SetRows(rows);
            Status.Text = L.F("설치된 글꼴 {0}개 중 {1}개 보임 · 즐겨찾기 {2}개 · 읽기만 해요(설치·제거 없음)", all.Count, rows.Count(f => f.File == null), all.Count(f => settings.Stars.Contains(f.Name)));
        }

        private void CopyName(FontEntry entry)
        {
            try { CopyText(entry.Name); Status.Text = L.F("✔ 복사됨: {0}  (글꼴 칸에 Ctrl+V)", entry.Name); }
            catch (ExternalException) { Status.Text = L.T("지금은 복사하지 못했어요. 한 번 더 눌러 주세요."); }
        }

        private void ToggleStar(FontEntry entry)
        {
            if (!settings.Stars.Remove(entry.Name)) settings.Stars.Add(entry.Name);
            settings.Save();
            if (StarsOnly.Checked) Filter();
            else Status.Text = (settings.Stars.Contains(entry.Name) ? L.T("★ 즐겨찾기에 담았어요: ") : L.T("즐겨찾기에서 뺐어요: ")) + entry.Name;
        }

        private void ChooseFile()
        {
            using (var dialog = new OpenFileDialog { Filter = L.T("글꼴 파일 (*.ttf;*.otf)|*.ttf;*.otf"), Multiselect = true, Title = L.T("설치 없이 볼 글꼴 파일 고르기") })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    foreach (string path in dialog.FileNames.Take(20)) AddFile(path);
        }

        // 파일 읽기·검사는 뒤에서(USB·네트워크 글꼴도 화면이 안 멈춤), 등록만 화면에서.
        internal void AddFile(string path)
        {
            string shown = Path.GetFileName(path);
            if (files.Count >= MaxFiles && !files.Any(f => String.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                Status.Text = L.F("파일 글꼴은 한 번에 {0}개까지 볼 수 있어요. '파일 글꼴 빼기' 뒤 다시 골라 주세요.", MaxFiles);
                return;
            }
            loading++;
            Status.Text = L.F("읽는 중이에요…  ({0})", shown);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                FontBytes data = null;
                string error = null;
                long taken = 0;
                try { data = LoadedFont.Read(path, size => { if (!Reserve(size)) return false; taken = size; return true; }); }
                catch (InvalidDataException ex) { error = ex.Message; }
                catch (IOException) { error = L.T("파일을 읽을 수 없어요."); }
                catch (UnauthorizedAccessException) { error = L.T("읽을 권한이 없어요."); }
                catch (Exception ex) { error = L.T("글꼴을 읽지 못했어요."); Program.Log("글꼴 읽기: " + ex.Message); }
                OnWindow(() =>
                {
                    loading--;
                    if (error != null) Status.Text = L.F("열지 못했어요: {0}  ({1})", error, shown);
                    else AddLoaded(data);
                    lock (budget) readingBytes -= taken;   // 올라간 것은 AddLoaded 가 먼저 heldBytes 에 옮겨 적음
                });
            });
        }

        private bool AddLoaded(FontBytes data)
        {
            string path = data.Path, shown = Path.GetFileName(path);
            LoadedFont old = files.FirstOrDefault(f => String.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
            if (old == null && files.Count >= MaxFiles) { Status.Text = L.F("파일 글꼴은 한 번에 {0}개까지 볼 수 있어요.  ({1})", MaxFiles, shown); return false; }
            long holding = files.Where(f => f != old).Sum(f => f.Bytes);
            if (holding + data.Data.Length > MaxFileBytes)
            {
                Status.Text = L.F("열지 못했어요: {0}  ({1})", TooMuch, shown);
                return false;
            }
            LoadedFont font;
            try { font = LoadedFont.Load(data); }
            catch (InvalidDataException ex) { Status.Text = L.F("열지 못했어요: {0}  ({1})", ex.Message, shown); return false; }
            catch (ExternalException) { Status.Text = L.F("열지 못했어요: Windows가 이 글꼴을 읽지 못했어요.  ({0})", shown); return false; }
            if (old != null) { files.Remove(old); List.SetRows(new List<FontEntry>()); List.Forget(old.Entries); old.Dispose(); }
            files.Add(font);
            CountHeld();
            Search.Text = ""; StarsOnly.Checked = false;
            windowsButton.Visible = removeButton.Visible = true;
            Filter();
            Status.Text = L.F("파일 글꼴을 설치 없이 보는 중이에요: {0}  (맨 윗줄)", font.Entries[0].Name);
            return true;
        }

        internal void RemoveFiles()
        {
            var drop = files.ToArray();
            files.Clear();
            CountHeld();
            windowsButton.Visible = removeButton.Visible = false;
            Filter();
            List.Forget(drop.SelectMany(f => f.Entries));
            foreach (LoadedFont f in drop) f.Dispose();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel) settings.Save();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);          // 목록(글꼴 개체)을 먼저 내려놓고
            if (!disposing) return;
            foreach (LoadedFont f in files.Concat(mine)) f.Dispose();
            files.Clear(); mine.Clear(); all.Clear(); seen.Clear();
            installed.Dispose();
            tips.Dispose();
        }
    }

    public partial class MainForm
    {
        private FontPreviewForm fontWindow;
        internal FontPreviewForm TestFontWindow { get { return fontWindow; } }

        internal void ShowFontPreview(string file)
        {
            if (fontWindow == null || fontWindow.IsDisposed)
            {
                fontWindow = new FontPreviewForm(TestQuiet);
                fontWindow.FormClosed += delegate { fontWindow = null; };   // 창을 닫으면 Windows Forms 가 Dispose 까지 한다
                if (TestQuiet) { fontWindow.StartPosition = FormStartPosition.Manual; fontWindow.Location = new Point(-32000, -32000); }
                fontWindow.Show(this);
            }
            else if (fontWindow.WindowState == FormWindowState.Minimized) fontWindow.WindowState = FormWindowState.Normal;
            if (file != null) fontWindow.AddFile(file);
            if (!TestQuiet) fontWindow.Activate();
        }
    }
}
