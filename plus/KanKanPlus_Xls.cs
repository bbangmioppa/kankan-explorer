using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KanKanPlus
{
    // 옛 엑셀(xls, Excel 97~2003 BIFF8) 읽기: OLE 복합 문서 → Workbook 흐름 → 시트별 칸 값.
    // 칸칸은 이 형식을 못 읽어서 "내용을 읽지 못했어요"가 나왔다.
    static class Xls
    {
        public class Sheet
        {
            public string Name; public bool Hidden;
            public SortedDictionary<int, SortedDictionary<int, string>> Rows = new SortedDictionary<int, SortedDictionary<int, string>>();
            public int MaxCol = -1, LastRow = -1;      // LastRow = 값이 있는 마지막 줄(보여 주는 한도 밖까지)
            public void Set(int r, int c, string v)
            {
                if (string.IsNullOrEmpty(v)) return;
                SortedDictionary<int, string> row;
                if (!Rows.TryGetValue(r, out row)) { row = new SortedDictionary<int, string>(); Rows[r] = row; }
                row[c] = v;
                if (c > MaxCol) MaxCol = c;
            }
        }

        public static byte[] Stream(byte[] f, string want) { return ReadStream(f, want); }

        // ── OLE 복합 문서
        static byte[] ReadStream(byte[] f, string want)
        {
            if (f.Length < 512 || BitConverter.ToUInt64(f, 0) != 0xE11AB1A1E011CFD0UL) throw new InvalidDataException("OLE 문서가 아니에요");
            int secShift = BitConverter.ToUInt16(f, 0x1E), miniShift = BitConverter.ToUInt16(f, 0x20);
            int secSize = 1 << secShift, miniSize = 1 << miniShift;
            int nFat = BitConverter.ToInt32(f, 0x2C), dirStart = BitConverter.ToInt32(f, 0x30);
            uint cutoff = BitConverter.ToUInt32(f, 0x38);
            int miniFatStart = BitConverter.ToInt32(f, 0x3C), difStart = BitConverter.ToInt32(f, 0x44), nDif = BitConverter.ToInt32(f, 0x48);
            Func<int, int> off = s => (s + 1) * secSize;

            List<int> fatSecs = new List<int>();
            for (int i = 0; i < 109 && fatSecs.Count < nFat; i++) fatSecs.Add(BitConverter.ToInt32(f, 0x4C + i * 4));
            int ds = difStart;
            for (int d = 0; d < nDif && ds >= 0 && off(ds) + secSize <= f.Length; d++)
            {
                int per = secSize / 4 - 1;
                for (int i = 0; i < per && fatSecs.Count < nFat; i++) fatSecs.Add(BitConverter.ToInt32(f, off(ds) + i * 4));
                ds = BitConverter.ToInt32(f, off(ds) + per * 4);
            }
            int[] fat = new int[fatSecs.Count * secSize / 4];
            for (int i = 0; i < fatSecs.Count; i++)
            {
                int o = off(fatSecs[i]);
                for (int j = 0; j < secSize / 4 && o + j * 4 + 4 <= f.Length; j++) fat[i * secSize / 4 + j] = BitConverter.ToInt32(f, o + j * 4);
            }
            Func<int, long, byte[]> chain = (start, size) =>
            {
                MemoryStream ms = new MemoryStream();
                int s = start, guard = 0;
                while (s >= 0 && s < fat.Length && guard++ < fat.Length)
                {
                    int o = off(s);
                    if (o >= f.Length) break;
                    ms.Write(f, o, Math.Min(secSize, f.Length - o));
                    if (size >= 0 && ms.Length >= size) break;
                    s = fat[s];
                }
                byte[] b = ms.ToArray();
                if (size >= 0 && b.Length > size) Array.Resize(ref b, (int)size);
                return b;
            };
            byte[] dir = chain(dirStart, -1);
            int rootStart = -1; long rootSize = 0;
            int found = -1; long foundSize = 0;
            for (int e = 0; e + 128 <= dir.Length; e += 128)
            {
                int nl = BitConverter.ToUInt16(dir, e + 0x40);
                if (nl < 2 || nl > 64) continue;
                string name = Encoding.Unicode.GetString(dir, e, nl - 2);
                int type = dir[e + 0x42];
                int st = BitConverter.ToInt32(dir, e + 0x74);
                long sz = BitConverter.ToUInt32(dir, e + 0x78);
                if (type == 5) { rootStart = st; rootSize = sz; }
                if (type == 2 && string.Equals(name, want, StringComparison.OrdinalIgnoreCase) && found < 0) { found = st; foundSize = sz; }
            }
            if (found < 0) return null;
            if (foundSize >= cutoff) return chain(found, foundSize);
            // 작은 흐름은 mini 흐름에서
            byte[] mini = chain(rootStart, rootSize);
            byte[] mf = chain(miniFatStart, -1);
            int[] mfat = new int[mf.Length / 4];
            for (int i = 0; i < mfat.Length; i++) mfat[i] = BitConverter.ToInt32(mf, i * 4);
            MemoryStream m2 = new MemoryStream();
            int ms2 = found, g2 = 0;
            while (ms2 >= 0 && ms2 < mfat.Length && g2++ < mfat.Length && m2.Length < foundSize)
            {
                int o = ms2 * miniSize;
                if (o + miniSize > mini.Length) break;
                m2.Write(mini, o, miniSize);
                ms2 = mfat[ms2];
            }
            byte[] r = m2.ToArray();
            if (r.Length > foundSize) Array.Resize(ref r, (int)foundSize);
            return r;
        }

        // ── BIFF8 읽기
        class Rec { public int Id; public byte[] Data; public List<int> Breaks = new List<int>(); public int Pos; }

        static List<Rec> Records(byte[] w)
        {
            List<Rec> list = new List<Rec>();
            int p = 0;
            while (p + 4 <= w.Length)
            {
                int id = BitConverter.ToUInt16(w, p), len = BitConverter.ToUInt16(w, p + 2);
                if (p + 4 + len > w.Length) break;
                byte[] d = new byte[len];
                Buffer.BlockCopy(w, p + 4, d, 0, len);
                if (id == 0x003C && list.Count > 0)
                {
                    Rec last = list[list.Count - 1];
                    last.Breaks.Add(last.Data.Length);
                    byte[] nd = new byte[last.Data.Length + len];
                    Buffer.BlockCopy(last.Data, 0, nd, 0, last.Data.Length);
                    Buffer.BlockCopy(d, 0, nd, last.Data.Length, len);
                    last.Data = nd;
                }
                else list.Add(new Rec { Id = id, Data = d, Pos = p });
                p += 4 + len;
            }
            return list;
        }

        // CONTINUE 경계를 지나면 글자 폭 표시 바이트가 다시 나오는 유니코드 문자열
        static string Str(Rec r, ref int p, int cch, bool sizeIs16)
        {
            byte flags = r.Data[p++];
            bool wide = (flags & 1) != 0, rich = (flags & 8) != 0, ext = (flags & 4) != 0;
            int runs = 0, extLen = 0;
            if (rich) { runs = BitConverter.ToUInt16(r.Data, p); p += 2; }
            if (ext) { extLen = BitConverter.ToInt32(r.Data, p); p += 4; }
            StringBuilder sb = new StringBuilder(cch);
            int left = cch;
            while (left > 0 && p < r.Data.Length)
            {
                int next = r.Data.Length;
                foreach (int b in r.Breaks) if (b > p) { next = b; break; }
                int bytesAvail = next - p;
                int n = Math.Min(left, wide ? bytesAvail / 2 : bytesAvail);
                if (n <= 0) break;
                if (wide) sb.Append(Encoding.Unicode.GetString(r.Data, p, n * 2));
                else for (int i = 0; i < n; i++) sb.Append((char)r.Data[p + i]); // 압축 문자열 = 하위 바이트만 (Latin-1)
                p += wide ? n * 2 : n;
                left -= n;
                if (left > 0 && r.Breaks.Contains(p) && p < r.Data.Length) { wide = (r.Data[p] & 1) != 0; p++; }
            }
            p += runs * 4 + extLen;
            return sb.ToString();
        }

        static double Rk(uint rk)
        {
            double v;
            if ((rk & 2) != 0) v = (int)rk >> 2;
            else v = BitConverter.Int64BitsToDouble((long)(rk & 0xFFFFFFFC) << 32);
            if ((rk & 1) != 0) v /= 100;
            return v;
        }

        // 값이 든 칸인가(서식만 있는 빈 칸은 아님)
        static bool HasValue(Rec r)
        {
            switch (r.Id) { case 0x00FD: case 0x0203: case 0x027E: case 0x00BD: case 0x0204: case 0x0205: case 0x0006: return r.Data.Length >= 6; }
            return false;
        }

        // 시간 합계 서식([h]:mm 등): 24시간을 넘어도 이어서 센다. 아니면 null
        static string Total(string fmt, double v)
        {
            if (fmt == null) return null;
            string f = System.Text.RegularExpressions.Regex.Replace(fmt.Split(';')[0], "\"[^\"]*\"|\\\\.", "").ToLowerInvariant();
            var m = System.Text.RegularExpressions.Regex.Match(f, @"\[(h+|m+|s+)\]"); if (!m.Success) return null;
            string rest = f.Substring(m.Index + m.Length); char unit = m.Groups[1].Value[0];
            long sec = (long)Math.Round(v * 86400); bool withSec = rest.IndexOf('s') >= 0, withMin = rest.IndexOf('m') >= 0;
            if (unit == 's') return sec.ToString(CultureInfo.InvariantCulture);
            if (unit == 'm') return (sec / 60).ToString(CultureInfo.InvariantCulture) + (withSec ? ":" + (sec % 60).ToString("00") : "");
            return (sec / 3600).ToString(new string('0', m.Groups[1].Length), CultureInfo.InvariantCulture) + (withMin ? ":" + (sec / 60 % 60).ToString("00") : "") + (withSec ? ":" + (sec % 60).ToString("00") : "");
        }

        public static List<Sheet> Read(string path, int maxRows, out string note)
        {
            note = null;
            byte[] f;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                f = new byte[fs.Length];
                int got = 0; while (got < f.Length) { int n = fs.Read(f, got, f.Length - got); if (n <= 0) break; got += n; }
            }
            byte[] wb = ReadStream(f, "Workbook") ?? ReadStream(f, "Book");
            if (wb == null) throw new InvalidDataException("엑셀 문서가 아니에요 (Workbook 없음)");
            List<Rec> recs = Records(wb);

            List<string> sst = new List<string>();
            Dictionary<int, string> formats = new Dictionary<int, string>();
            List<int> xfFmt = new List<int>();
            List<KeyValuePair<int, string>> sheetPos = new List<KeyValuePair<int, string>>();
            bool date1904 = false; HashSet<int> hidden = new HashSet<int>();
            int i = 0;
            // 전체 정보 (첫 EOF 까지)
            for (; i < recs.Count; i++)
            {
                Rec r = recs[i];
                if (r.Id == 0x000A) { i++; break; }
                try
                {
                    switch (r.Id)
                    {
                        case 0x002F: throw new InvalidDataException("암호가 걸린 엑셀 파일이에요");
                        case 0x0022: date1904 = BitConverter.ToUInt16(r.Data, 0) == 1; break;
                        case 0x0085:
                            {
                                int pos = BitConverter.ToInt32(r.Data, 0);
                                int type = r.Data[5];
                                int p = 7;
                                string nm = Str(r, ref p, r.Data[6], false);
                                if (type == 0) { sheetPos.Add(new KeyValuePair<int, string>(pos, nm)); if ((r.Data[4] & 3) != 0) hidden.Add(pos); }
                                break;
                            }
                        case 0x041E:
                            {
                                int idx = BitConverter.ToUInt16(r.Data, 0);
                                int p = 4;
                                formats[idx] = Str(r, ref p, BitConverter.ToUInt16(r.Data, 2), true);
                                break;
                            }
                        case 0x00E0: xfFmt.Add(BitConverter.ToUInt16(r.Data, 2)); break;
                        case 0x00FC:
                            {
                                int total = BitConverter.ToInt32(r.Data, 4);
                                int p = 8;
                                for (int k = 0; k < total && p + 3 <= r.Data.Length; k++)
                                {
                                    int cch = BitConverter.ToUInt16(r.Data, p); p += 2;
                                    sst.Add(Str(r, ref p, cch, true));
                                }
                                break;
                            }
                    }
                }
                catch (InvalidDataException) { throw; }
                catch { }
            }

            Func<int, double, string> num = (xf, v) =>
            {
                int fi = xf >= 0 && xf < xfFmt.Count ? xfFmt[xf] : 0;
                string fmt; formats.TryGetValue(fi, out fmt);
                bool isDate = (fi >= 14 && fi <= 22) || (fi >= 45 && fi <= 47) || (fi >= 27 && fi <= 36) || (fi >= 50 && fi <= 58);
                if (fmt != null)
                {
                    string plain = System.Text.RegularExpressions.Regex.Replace(fmt, "\"[^\"]*\"|\\[[^\\]]*\\]|\\\\.", "");
                    isDate = plain.IndexOfAny(new[] { 'y', 'Y', 'd', 'D' }) >= 0 || (plain.IndexOfAny(new[] { 'm', 'M' }) >= 0 && plain.IndexOf('#') < 0 && plain.IndexOf('0') < 0);
                }
                string total = v >= 0 && v < 2958465 ? Total(fmt ?? (fi == 46 ? "[h]:mm:ss" : null), v) : null; if (total != null) return total;
                if (isDate && v > 0 && v < 2958465)
                {
                    DateTime d = (date1904 ? new DateTime(1904, 1, 1) : new DateTime(1899, 12, 30)).AddDays(v);
                    if (fi >= 18 && fi <= 21 || (fmt != null && fmt.Contains("h") && !fmt.Contains("y"))) return d.ToString("HH:mm");
                    return d.TimeOfDay.TotalSeconds > 1 ? d.ToString("yyyy-MM-dd HH:mm") : d.ToString("yyyy-MM-dd");
                }
                int dec = -1;
                if (fi == 2 || fi == 4 || fi == 10 || fi == 11 || fi == 39 || fi == 40) dec = 2;
                else if (fi == 1 || fi == 3 || fi == 9 || fi == 37 || fi == 38) dec = 0;
                if (fmt != null)
                {
                    string sec = fmt.Split(';')[0];
                    int dot = sec.IndexOf('.');
                    dec = 0;
                    if (dot >= 0) for (int q = dot + 1; q < sec.Length && (sec[q] == '0' || sec[q] == '#'); q++) dec++;
                    if (sec.IndexOf('0') < 0 && sec.IndexOf('#') < 0) dec = -1; // "General" 등
                }
                if (dec >= 0) v = Math.Round(v * (fmt != null && fmt.Contains("%") || fi == 9 || fi == 10 ? 100 : 1), dec) / (fmt != null && fmt.Contains("%") || fi == 9 || fi == 10 ? 100 : 1);
                bool pct = fi == 9 || fi == 10 || (fmt != null && fmt.Contains("%"));
                if (pct) return (v * 100).ToString(dec > 0 ? "0." + new string('0', dec) : "0.##", CultureInfo.InvariantCulture) + "%";
                bool comma = (fi >= 3 && fi <= 8) || (fi >= 37 && fi <= 44) || (fmt != null && fmt.Contains("#,##"));
                if (Math.Abs(v - Math.Round(v)) < 1e-9 && Math.Abs(v) < 1e15) return comma ? ((long)Math.Round(v)).ToString("#,0") : ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
                string s = comma ? v.ToString("#,0.##########", CultureInfo.InvariantCulture) : v.ToString("0.##########", CultureInfo.InvariantCulture);
                if (s.Length > 14) s = v.ToString("G10", CultureInfo.InvariantCulture);
                return s;
            };

            List<Sheet> sheets = new List<Sheet>();
            Dictionary<int, string> names = sheetPos.ToDictionary(kv => kv.Key, kv => kv.Value);
            Sheet cur = null;
            int pendRow = -1, pendCol = -1;
            for (; i < recs.Count; i++)
            {
                Rec r = recs[i];
                try
                {
                    if (r.Id == 0x0809)
                    {
                        string nm;
                        if (names.TryGetValue(r.Pos, out nm)) { cur = new Sheet { Name = nm, Hidden = hidden.Contains(r.Pos) }; sheets.Add(cur); }
                        else cur = null; // 차트 등
                        continue;
                    }
                    if (cur == null) continue;
                    if (r.Id == 0x000A) { cur = null; continue; }
                    int row = r.Data.Length >= 4 ? BitConverter.ToUInt16(r.Data, 0) : 0;
                    int col = r.Data.Length >= 4 ? BitConverter.ToUInt16(r.Data, 2) : 0;
                    if (row > cur.LastRow && HasValue(r)) cur.LastRow = row;
                    if (row >= maxRows && r.Id != 0x0207) continue;
                    switch (r.Id)
                    {
                        case 0x00FD:
                            {
                                int k = BitConverter.ToInt32(r.Data, 6);
                                if (k >= 0 && k < sst.Count) cur.Set(row, col, sst[k]);
                                break;
                            }
                        case 0x0203: cur.Set(row, col, num(BitConverter.ToUInt16(r.Data, 4), BitConverter.ToDouble(r.Data, 6))); break;
                        case 0x027E: cur.Set(row, col, num(BitConverter.ToUInt16(r.Data, 4), Rk(BitConverter.ToUInt32(r.Data, 6)))); break;
                        case 0x00BD:
                            {
                                int last = BitConverter.ToUInt16(r.Data, r.Data.Length - 2);
                                for (int c = col, p = 4; c <= last && p + 6 <= r.Data.Length - 2; c++, p += 6)
                                    cur.Set(row, c, num(BitConverter.ToUInt16(r.Data, p), Rk(BitConverter.ToUInt32(r.Data, p + 2))));
                                break;
                            }
                        case 0x0204:
                            {
                                int p = 8;
                                cur.Set(row, col, Str(r, ref p, BitConverter.ToUInt16(r.Data, 6), true));
                                break;
                            }
                        case 0x0205:
                            {
                                int v = r.Data[6];
                                cur.Set(row, col, r.Data[7] == 0 ? (v != 0 ? "TRUE" : "FALSE") : "#오류");
                                break;
                            }
                        case 0x0006:
                            {
                                if (BitConverter.ToUInt16(r.Data, 12) == 0xFFFF)
                                {
                                    int t = r.Data[6];
                                    if (t == 0) { pendRow = row; pendCol = col; }
                                    else if (t == 1) cur.Set(row, col, r.Data[8] != 0 ? "TRUE" : "FALSE");
                                    else if (t == 2) cur.Set(row, col, "#오류");
                                }
                                else cur.Set(row, col, num(BitConverter.ToUInt16(r.Data, 4), BitConverter.ToDouble(r.Data, 6)));
                                break;
                            }
                        case 0x0207:
                            {
                                if (pendRow >= 0)
                                {
                                    int p = 2;
                                    cur.Set(pendRow, pendCol, Str(r, ref p, BitConverter.ToUInt16(r.Data, 0), true));
                                    pendRow = -1;
                                }
                                break;
                            }
                    }
                }
                catch { }
            }
            return sheets;
        }
    }
}
