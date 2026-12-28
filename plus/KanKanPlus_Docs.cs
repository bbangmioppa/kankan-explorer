using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace KanKanPlus
{
    // 옛 워드(.doc, Word 97~2003) 본문 글 읽기
    static class Doc
    {
        public static string Read(string path, int maxChars, out string head)
        {
            byte[] f = File.ReadAllBytes(path);
            byte[] wd = Xls.Stream(f, "WordDocument");
            if (wd == null || wd.Length < 0x200) throw new InvalidDataException("워드 문서가 아니에요");
            if (BitConverter.ToUInt16(wd, 0) != 0xA5EC) throw new InvalidDataException("워드 97 이전 형식이에요");
            int flags = BitConverter.ToUInt16(wd, 0x0A);
            if ((flags & 0x0100) != 0) throw new InvalidDataException("암호가 걸린 워드 파일이에요");
            string tableName = (flags & 0x0200) != 0 ? "1Table" : "0Table";
            byte[] tbl = Xls.Stream(f, tableName);
            int ccpText = BitConverter.ToInt32(wd, 0x4C);
            int fcClx = BitConverter.ToInt32(wd, 0x1A2), lcbClx = BitConverter.ToInt32(wd, 0x1A6);
            if (tbl == null || fcClx <= 0 || lcbClx <= 0 || fcClx + lcbClx > tbl.Length) throw new InvalidDataException("글 위치표를 못 찾았어요");

            // Clx → Pcdt → PlcPcd
            int p = fcClx, end = fcClx + lcbClx;
            while (p < end && tbl[p] == 0x01) p += 3 + BitConverter.ToUInt16(tbl, p + 1);
            if (p >= end || tbl[p] != 0x02) throw new InvalidDataException("글 조각표가 이상해요");
            int lcb = BitConverter.ToInt32(tbl, p + 1);
            int plc = p + 5;
            int n = (lcb - 4) / 12;
            StringBuilder raw = new StringBuilder();
            for (int i = 0; i < n && raw.Length < ccpText && raw.Length < maxChars * 2; i++)
            {
                int cpStart = BitConverter.ToInt32(tbl, plc + i * 4), cpEnd = BitConverter.ToInt32(tbl, plc + (i + 1) * 4);
                int pcd = plc + (n + 1) * 4 + i * 8;
                uint fc = BitConverter.ToUInt32(tbl, pcd + 2);
                bool compressed = (fc & 0x40000000) != 0;
                int count = Math.Min(cpEnd - cpStart, ccpText - cpStart);
                if (count <= 0) continue;
                if (compressed)
                {
                    int o = (int)((fc & 0x3FFFFFFF) / 2);
                    count = Math.Min(count, wd.Length - o);
                    if (count > 0) raw.Append(Encoding.GetEncoding(1252).GetString(wd, o, count));
                }
                else
                {
                    int o = (int)fc;
                    count = Math.Min(count, (wd.Length - o) / 2);
                    if (count > 0) raw.Append(Encoding.Unicode.GetString(wd, o, count * 2));
                }
            }

            // 특수 글자 정리: 문단 \r, 칸 끝 \x07, 줄바꿈 \x0B, 쪽 \x0C, 필드 \x13 코드 \x14 결과 \x15
            StringBuilder sb = new StringBuilder();
            int fieldDepth = 0;
            bool inCode = false;
            Stack<bool> codes = new Stack<bool>();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '\x13') { codes.Push(inCode); inCode = true; fieldDepth++; continue; }
                if (c == '\x14') { inCode = false; continue; }
                if (c == '\x15') { if (fieldDepth > 0) { fieldDepth--; inCode = codes.Count > 0 && codes.Pop(); } continue; }
                if (inCode) continue;
                switch (c)
                {
                    case '\r': sb.Append('\n'); break;
                    case '\x0B': sb.Append('\n'); break;
                    case '\x0C': sb.Append("\n── 다음 쪽 ──\n"); break;
                    case '\x07':
                        if (i + 1 < raw.Length && raw[i + 1] == '\x07') { sb.Append('\n'); i++; }
                        else sb.Append(" │ ");
                        break;
                    case '\x01': case '\x08': case '\x02': case '\x05': case '\x00': break;
                    case '\x1E': sb.Append('-'); break;
                    case '\x1F': break;
                    case '\t': sb.Append('\t'); break;
                    default: if (c >= ' ' || c == '\n') sb.Append(c); break;
                }
                if (sb.Length > maxChars) { sb.Append("\n… (너무 길어서 여기까지만)"); break; }
            }
            string text = CellTidy.Cells(sb.ToString());
            head = "옛 워드 문서 · 본문 글 " + text.Length.ToString("#,0") + "자 · 칸칸 추가 기능으로 읽음 (Ctrl+휠 확대)";
            return text;
        }
    }

    static class CellTidy
    {
        // 빈 칸이 줄줄이 이어진 " │  │  │ " 를 하나로, 줄 앞뒤 칸 표시는 지움
        public static string Cells(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s, "[ \t]*│(?:[ \t]*│)+[ \t]*", " │ ");
            s = System.Text.RegularExpressions.Regex.Replace(s, "(?m)^[ \t]*│[ \t]*", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, "(?m)[ \t]*│[ \t]*$", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, "(?m)[ \t]+$", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, "\n{3,}", "\n\n");
            return s.Trim();
        }
    }

    // 오픈 문서(odt 글 · ods 표 · odp 발표) 본문 읽기: content.xml
    static class Odf
    {
        public static string Read(string path, int maxChars, out string head)
        {
            string kind = Path.GetExtension(path).ToLowerInvariant();
            StringBuilder sb = new StringBuilder();
            int tables = 0;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (ZipArchive z = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                ZipArchiveEntry e = z.GetEntry("content.xml");
                if (e == null) throw new InvalidDataException("content.xml 이 없어요");
                XmlReaderSettings st = new XmlReaderSettings();
                st.DtdProcessing = DtdProcessing.Ignore;
                st.XmlResolver = null;
                using (Stream s = e.Open())
                using (XmlReader x = XmlReader.Create(s, st))
                {
                    bool inBody = false;
                    int skip = 0;          // 주석·숨은 글 건너뛰기 깊이
                    int cellRepeat = 1, cellAt = 0, blanks = 0;      // blanks = 아직 안 적은 칸 띄우기(줄 끝 빈칸은 안 적음)
                    int rowRepeat = 1, rowAt = 0;

                    int pageNo = 0;
                    while (x.Read() && sb.Length < maxChars)
                    {
                        if (x.NodeType == XmlNodeType.Element)
                        {
                            string n = x.Name;
                            if (n == "office:body") { inBody = true; continue; }
                            if (!inBody) continue;
                            if (skip > 0) { if (!x.IsEmptyElement) skip++; continue; }
                            if (n == "office:annotation" || n == "text:tracked-changes" || n == "text:sequence-decls" || n == "svg:desc" || n == "svg:title")
                            { if (!x.IsEmptyElement) skip = 1; continue; }
                            switch (n)
                            {
                                case "text:tab": sb.Append('\t'); break;
                                case "text:line-break": sb.Append('\n'); break;
                                case "text:s":
                                    {
                                        int c; if (!int.TryParse(x.GetAttribute("text:c"), out c)) c = 1;
                                        sb.Append(' ', Math.Min(c, 40)); break;
                                    }
                                case "table:table":
                                    tables++;
                                    if (kind == ".ods") sb.Append("\n■ ").Append(x.GetAttribute("table:name")).Append('\n');
                                    else EnsureBreak(sb);
                                    break;
                                case "draw:page":
                                    pageNo++;
                                    sb.Append("\n── ").Append(pageNo).Append("쪽 ──\n");
                                    break;
                                case "table:table-row":
                                    EnsureBreak(sb); blanks = 0; rowAt = sb.Length;
                                    if (!int.TryParse(x.GetAttribute("table:number-rows-repeated"), out rowRepeat)) rowRepeat = 1;
                                    break;
                                case "table:table-cell":
                                case "table:covered-table-cell":
                                    {
                                        int r; if (!int.TryParse(x.GetAttribute("table:number-columns-repeated"), out r)) r = 1;
                                        cellRepeat = Math.Max(1, Math.Min(r, 16384)); cellAt = sb.Length;

                                        if (x.IsEmptyElement) { if (kind == ".ods") blanks += cellRepeat; else sb.Append(" │ "); }
                                        break;
                                    }
                            }
                        }
                        else if (x.NodeType == XmlNodeType.EndElement)
                        {
                            string n = x.Name;
                            if (!inBody) continue;
                            if (skip > 0) { skip--; continue; }
                            switch (n)
                            {
                                case "text:p": case "text:h": sb.Append('\n'); break;
                                case "table:table-cell":
                                case "table:covered-table-cell":
                                    TrimEndNewlines(sb);
                                    if (kind != ".ods") { sb.Append(" │ "); break; }
                                    // 같은 값이 이어진 칸은 파일에 한 번만 적혀 있으므로 그 수만큼 펼친다
                                    string cell = sb.Length > cellAt ? sb.ToString(cellAt, sb.Length - cellAt) : "";
                                    if (sb.Length > cellAt) sb.Length = cellAt;
                                    if (cell.Trim().Length == 0) { blanks += cellRepeat; break; }
                                    sb.Append('\t', Math.Min(blanks, 16384)).Append(cell); blanks = 1;
                                    for (int k = 1; k < cellRepeat && sb.Length < maxChars; k++) sb.Append('\t').Append(cell);
                                    break;
                                case "table:table-row":
                                    TrimCellEnd(sb);
                                    sb.Append('\n');
                                    if (kind == ".ods" && rowRepeat > 1 && sb.Length - rowAt > 1)      // 똑같은 줄이 이어진 것도 한 번만 적혀 있다
                                    {
                                        string line = sb.ToString(rowAt, sb.Length - rowAt);
                                        for (int k = 1; k < rowRepeat && sb.Length < maxChars; k++) sb.Append(line);
                                    }
                                    break;
                                case "table:table": sb.Append('\n'); break;
                                case "office:body": inBody = false; break;
                            }
                        }
                        else if ((x.NodeType == XmlNodeType.Text || x.NodeType == XmlNodeType.SignificantWhitespace) && inBody && skip == 0)
                        {
                            sb.Append(x.Value);

                        }
                    }
                }
            }
            string text = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "[ \t]*\n", "\n");
            text = CellTidy.Cells(text);
            if (text.Length >= maxChars) text += "\n… (너무 길어서 여기까지만)";
            string what = kind == ".ods" ? "오픈 문서 표(ods)" : kind == ".odp" ? "오픈 문서 발표(odp)" : "오픈 문서 글(odt)";
            head = what + " · 본문 글 " + text.Length.ToString("#,0") + "자" + (tables > 0 ? " · 표 " + tables + "개" : "") + " · 칸칸 추가 기능으로 읽음 (Ctrl+휠 확대)";
            return text;
        }

        static void EnsureBreak(StringBuilder sb) { if (sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append('\n'); }
        static void TrimEndNewlines(StringBuilder sb) { while (sb.Length > 0 && sb[sb.Length - 1] == '\n') sb.Length--; }
        static void TrimCellEnd(StringBuilder sb)
        {
            while (true)
            {
                if (sb.Length >= 3 && sb.ToString(sb.Length - 3, 3) == " │ ") sb.Length -= 3;
                else if (sb.Length > 0 && sb[sb.Length - 1] == '\t') sb.Length--;
                else break;
            }
        }
    }
}
