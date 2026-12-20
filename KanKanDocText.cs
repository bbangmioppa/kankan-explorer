using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Xml;

namespace KanKan
{
    // 12/7 아이디어 2: 문서 안 글자 읽기 + 폴더 하나를 뒤에서 훑어 찾기.
    // 파일은 통째로 메모리에 읽고 바로 닫는다(고치기·옮기기를 막지 않음). 읽은 글은 어디에도 저장하지 않는다.
    internal enum DocState { Ok, Partial, TooBig, Unreadable, Locked, NoText, Cancelled }

    internal static class DocumentText
    {
        internal const long FileLimit = 60L * 1024 * 1024;
        internal const int TextLimit = 8 * 1000 * 1000;
        // 압축 문서를 풀었을 때 크기: 문서 하나 합계 · XML 한 조각의 글자 수(압축 폭탄이면 앞부분만 읽고 멈춤)
        private const long UnzipLimit = 200L * 1024 * 1024;
        private const int PartCharLimit = 64 * 1000 * 1000;

        internal static readonly HashSet<string> Readable = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".hwp", ".hwpx", ".docx", ".docm", ".xlsx", ".xlsm", ".pdf", ".txt", ".csv", ".log", ".md" };
        // 문서이긴 한데 이번에 못 읽는 옛 형식·다른 형식(끝에 몇 개였는지 알려 줌)
        internal static readonly HashSet<string> NotYet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".doc", ".xls", ".xlsb", ".ppt", ".pptx", ".rtf", ".odt", ".ods" };

        internal static DocState Read(string path, Func<bool> cancelled, out string text)
        {
            text = null;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            byte[] bytes;
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan))
                {
                    if (stream.Length > FileLimit) return DocState.TooBig;
                    bytes = new byte[(int)stream.Length];
                    int at = 0;
                    while (at < bytes.Length)
                    {
                        if (cancelled()) return DocState.Cancelled;
                        int n = stream.Read(bytes, at, Math.Min(1 << 20, bytes.Length - at));
                        if (n == 0) { Array.Resize(ref bytes, at); break; }
                        at += n;
                    }
                }
            }
            catch (Exception) { return DocState.Unreadable; }
            try
            {
                var body = new StringBuilder();
                DocState state;
                bool zip = bytes.Length > 4 && bytes[0] == 'P' && bytes[1] == 'K' && bytes[2] == 3 && bytes[3] == 4;
                bool ole = bytes.Length >= 512 && BitConverter.ToUInt64(bytes, 0) == 0xe11ab1a1e011cfd0UL;
                if (extension == ".hwp" || extension == ".hwpx")
                {
                    if (ole) state = PreviewPanel.HwpText(bytes, body, cancelled);
                    else if (zip) state = Package(bytes, ".hwpx", body, cancelled);
                    else state = DocState.Unreadable;
                }
                else if (extension == ".docx" || extension == ".docm" || extension == ".xlsx" || extension == ".xlsm")
                {
                    if (zip) state = Package(bytes, extension.StartsWith(".doc") ? ".docx" : ".xlsx", body, cancelled);
                    else state = ole ? DocState.Locked : DocState.Unreadable;   // 암호 걸린 오피스 파일은 OLE 껍데기
                }
                else if (extension == ".pdf") state = Pdf(bytes, body, cancelled);
                else
                {
                    if (bytes.Length == 0) state = DocState.Ok;
                    else
                    {
                        string encoding;
                        string plain = PreviewPanel.DecodePlain(bytes, out encoding);
                        if (plain == null) state = DocState.Unreadable;
                        else if (plain.Length <= TextLimit) { text = plain; return DocState.Ok; }
                        else { text = plain.Substring(0, TextLimit); return DocState.Partial; }   // 잘랐으면 '앞부분만'으로 알림
                    }
                }
                if (state == DocState.Ok || state == DocState.Partial) text = body.ToString();
                return state;
            }
            catch (OutOfMemoryException) { return DocState.TooBig; }
            catch (Exception) { return DocState.Unreadable; }
        }

        // docx·xlsx·hwpx = 압축 안의 XML에서 글자만
        private static DocState Package(byte[] bytes, string kind, StringBuilder body, Func<bool> cancelled)
        {
            using (var zip = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read))
            {
                var parts = zip.Entries.Where(e => IsTextPart(kind, e.FullName)).OrderBy(e => PartOrder(e.FullName)).ThenBy(e => e.FullName.Length).ThenBy(e => e.FullName, StringComparer.Ordinal).ToList();
                if (parts.Count == 0) return DocState.Unreadable;
                long left = UnzipLimit;
                foreach (var part in parts)
                {
                    if (cancelled()) return DocState.Cancelled;
                    if (body.Length >= TextLimit || left <= 0) return DocState.Partial;
                    using (var stream = new CappedStream(part.Open(), left))
                    {
                        try { XmlText(stream, kind == ".xlsx", body, cancelled); }
                        catch (XmlException)
                        {
                            // 상한에 걸리면 XML이 끝나지 않아 여기로 온다. 그 밖(깨진 XML)은 못 읽음 그대로.
                            if (stream.Left > 0 && left - stream.Left < PartCharLimit) throw;
                            return DocState.Partial;
                        }
                        left = stream.Left;
                    }
                }
            }
            return body.Length >= TextLimit ? DocState.Partial : DocState.Ok;
        }

        // 정해 둔 바이트까지만 읽고 끝난 척하는 스트림(압축에 적힌 크기는 속일 수 있어 직접 셈)
        private sealed class CappedStream : Stream
        {
            private readonly Stream inner;
            internal long Left;
            internal CappedStream(Stream inner, long limit) { this.inner = inner; Left = limit; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (Left <= 0) return 0;
                int n = inner.Read(buffer, offset, (int)Math.Min(count, Left));
                Left -= n;
                return n;
            }
            protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }

        private static bool IsTextPart(string kind, string name)
        {
            if (!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) return false;
            if (kind == ".hwpx") return name.StartsWith("Contents/section", StringComparison.OrdinalIgnoreCase);
            if (kind == ".docx")
                return name == "word/document.xml" || name.StartsWith("word/header") || name.StartsWith("word/footer") ||
                    name == "word/footnotes.xml" || name == "word/endnotes.xml" || name == "word/comments.xml";
            return name == "xl/workbook.xml" || name == "xl/sharedStrings.xml" || name.StartsWith("xl/worksheets/sheet");
        }

        private static int PartOrder(string name)
        {
            return name == "word/document.xml" || name == "xl/workbook.xml" ? 0 : name == "xl/sharedStrings.xml" ? 1 : 2;
        }

        private static void XmlText(Stream stream, bool sheet, StringBuilder body, Func<bool> cancelled)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = PartCharLimit, IgnoreComments = true, IgnoreProcessingInstructions = true };
            using (var reader = XmlReader.Create(stream, settings))
            {
                int inText = 0, nodes = 0;
                bool shared = false, inValue = false;
                while (reader.Read())
                {
                    if ((++nodes & 4095) == 0 && cancelled()) return;
                    if (body.Length >= TextLimit) return;
                    switch (reader.NodeType)
                    {
                        case XmlNodeType.Element:
                            string name = reader.LocalName;
                            if (name == "t" && !reader.IsEmptyElement) inText++;
                            else if (name == "tab") body.Append(' ');
                            else if (name == "br" || name == "lineBreak") body.Append('\n');
                            else if (sheet && name == "c") shared = reader.GetAttribute("t") == "s";
                            else if (sheet && name == "v" && !reader.IsEmptyElement) inValue = true;
                            else if (sheet && name == "sheet") body.Append(reader.GetAttribute("name")).Append('\n');
                            break;
                        case XmlNodeType.Text:
                        case XmlNodeType.CDATA:
                        case XmlNodeType.Whitespace:
                        case XmlNodeType.SignificantWhitespace:
                            if (inText > 0 || (inValue && !shared)) body.Append(reader.Value);
                            break;
                        case XmlNodeType.EndElement:
                            string end = reader.LocalName;
                            if (end == "t" && inText > 0) inText--;
                            else if (sheet && end == "v") inValue = false;
                            else if (end == "p" || end == "si" || end == "row") body.Append('\n');
                            else if (sheet && end == "c") body.Append(' ');
                            break;
                    }
                }
            }
        }

        // ── PDF: Windows에 들어 있는 PDF 글자 읽기(검색 색인이 쓰는 것). 설치할 것 없음. ──
        [StructLayout(LayoutKind.Sequential)] private struct PropSpec { public uint Kind; public IntPtr Data; }
        [StructLayout(LayoutKind.Sequential)] private struct FullPropSpec { public Guid Set; public PropSpec Property; }
        [StructLayout(LayoutKind.Sequential)]
        private struct StatChunk
        {
            public uint Id; public int BreakType; public int Flags; public uint Locale; public FullPropSpec Attribute;
            public uint IdSource, StartSource, LengthSource;
        }
        [ComImport, Guid("89BCB740-6119-101A-BCB7-00DD010655AF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFilter
        {
            [PreserveSig] int Init(int flags, int count, IntPtr attributes, out int result);
            [PreserveSig] int GetChunk(out StatChunk stat);
            [PreserveSig] int GetText(ref int length, [Out, MarshalAs(UnmanagedType.LPArray)] char[] buffer);
        }
        [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IInitializeWithStream
        {
            [PreserveSig] int Initialize(System.Runtime.InteropServices.ComTypes.IStream stream, int mode);
        }
        [DllImport("shlwapi.dll")] private static extern System.Runtime.InteropServices.ComTypes.IStream SHCreateMemStream(byte[] init, uint length);

        private const int PdfTimeoutMs = 20000, PdfStuckLimit = 3;
        private static int pdfStuck;

        private static DocState Pdf(byte[] bytes, StringBuilder body, Func<bool> cancelled)
        {
            if (bytes.Length == 0) return DocState.Unreadable;
            if (Thread.VolatileRead(ref pdfStuck) >= PdfStuckLimit) return DocState.Unreadable;
            var found = new StringBuilder();
            var state = DocState.Unreadable;
            int turn = 0;   // 0 읽는 중 · 1 버려짐 · 2 끝남
            bool stop = false;
            var thread = new Thread(delegate()
            {
                try { state = PdfRead(bytes, found, () => Volatile.Read(ref stop)); }
                catch (Exception) { state = DocState.Unreadable; }
                if (Interlocked.CompareExchange(ref turn, 2, 0) == 1) Interlocked.Decrement(ref pdfStuck);
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!thread.Join(50))
            {
                bool cancel = cancelled();
                if (!cancel && watch.ElapsedMilliseconds < PdfTimeoutMs) continue;
                Volatile.Write(ref stop, true);
                if (thread.Join(500)) break;
                if (Interlocked.CompareExchange(ref turn, 1, 0) == 0) Interlocked.Increment(ref pdfStuck);
                return cancel ? DocState.Cancelled : DocState.Unreadable;
            }
            if (cancelled()) return DocState.Cancelled;
            body.Append(found.ToString());
            return state;
        }

        private static DocState PdfRead(byte[] bytes, StringBuilder body, Func<bool> stop)
        {
            object filterObject = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("6C337B26-3E38-4F98-813B-FBA18BAB64F5")));
            System.Runtime.InteropServices.ComTypes.IStream stream = null;
            try
            {
                stream = SHCreateMemStream(bytes, (uint)bytes.Length);
                int hr = ((IInitializeWithStream)filterObject).Initialize(stream, 0);
                if (hr == unchecked((int)0x8004170B)) return DocState.Locked;
                if (hr != 0) return DocState.Unreadable;
                var filter = (IFilter)filterObject;
                int flags;
                hr = filter.Init(1 | 2 | 4 | 8 | 16, 0, IntPtr.Zero, out flags);
                if (hr == unchecked((int)0x8004170B)) return DocState.Locked;
                if (hr != 0) return DocState.Unreadable;
                var buffer = new char[4096];
                for (int chunk = 0; chunk < 200000; chunk++)
                {
                    if (stop() || body.Length >= TextLimit) return DocState.Partial;
                    StatChunk stat;
                    if (filter.GetChunk(out stat) != 0) break;
                    if ((stat.Flags & 1) == 0) continue;   // 글자 덩어리만
                    while (body.Length < TextLimit)
                    {
                        int length = buffer.Length;
                        int result = filter.GetText(ref length, buffer);
                        if (result < 0) break;
                        body.Append(buffer, 0, Math.Min(length, buffer.Length));
                        if (result != 0) break;
                    }
                    if (stat.BreakType != 0) body.Append(' ');
                }
                for (int i = 0; i < body.Length; i++) if (!Char.IsWhiteSpace(body[i])) return DocState.Ok;
                return DocState.NoText;   // 글자 없는 PDF = 스캔한 그림일 가능성
            }
            finally
            {
                if (stream != null) Marshal.ReleaseComObject(stream);
                Marshal.ReleaseComObject(filterObject);
            }
        }

        // 빈칸·줄바꿈이 여러 개여도, 줄이 나뉘어 있어도 찾도록 빈칸 하나로 모은다
        internal static string Collapse(string text)
        {
            var result = new StringBuilder(text.Length);
            bool gap = false;
            foreach (char c in text)
            {
                if (Char.IsWhiteSpace(c) || c == '\0' || c == '﻿') { gap = result.Length > 0; continue; }
                if (gap) { result.Append(' '); gap = false; }
                result.Append(c);
            }
            return result.ToString();
        }

        // 찾은 자리 앞뒤 30자. 못 찾으면 null
        internal static string Snippet(string text, string query)
        {
            string needle = Collapse(query);
            if (needle.Length == 0) return null;
            // 띄어쓰기 없는 낱말은 원문에 없으면 정리본에도 없음
            if (needle.IndexOf(' ') < 0 && text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) return null;
            string flat = Collapse(text);
            int at = flat.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return null;
            int start = Math.Max(0, at - 30), end = Math.Min(flat.Length, at + needle.Length + 30);
            if (start > 0 && Char.IsLowSurrogate(flat[start])) start--;
            if (end < flat.Length && Char.IsLowSurrogate(flat[end])) end++;
            return (start > 0 ? "…" : "") + flat.Substring(start, end - start) + (end < flat.Length ? "…" : "");
        }
    }

    // 폴더 하나(아래 폴더 포함)를 뒤에서 훑는다. 화면은 Hits 를 가끔 비워 가면 된다.
    internal sealed class ContentSearch : IDisposable
    {
        internal const int HitLimit = 1000;
        internal readonly string Root, Query;
        internal readonly ConcurrentQueue<SearchEntry> Hits = new ConcurrentQueue<SearchEntry>();
        internal volatile bool Done;
        private volatile bool cancel;
        private volatile string current = "";
        internal int Seen, Found, TooBig, Unreadable, Locked, Online, OtherFormat, NoText, Partial, FoldersFailed;

        private readonly Func<SearchEntry, bool> filter;
        private readonly Thread thread;

        internal ContentSearch(string root, string query, Func<SearchEntry, bool> filter)
        {
            Root = root;
            Query = query;
            this.filter = filter;
            thread = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "KanKanContentSearch" };
            thread.SetApartmentState(ApartmentState.STA);
        }

        internal void Start() { thread.Start(); }
        internal string Current { get { return current; } }
        internal bool Cancelled { get { return cancel; } }
        internal void Cancel() { cancel = true; }
        public void Dispose() { cancel = true; }

        private void Work()
        {
            try
            {
                var folders = new Queue<string>();
                folders.Enqueue(Root);
                string[] skip = SearchPlaces.Excluded;   // v1.5.0 제외 폴더는 열지 않음
                Action<string> next = f => { if (!SearchPlaces.IsUnder(f, skip)) folders.Enqueue(f); };
                while (!cancel && folders.Count > 0 && Found < HitLimit)
                {
                    string folder = folders.Dequeue();
                    current = folder;
                    if (!PcFileIndex.ListFolder(folder, next, File_, () => cancel || Found >= HitLimit)) Interlocked.Increment(ref FoldersFailed);
                }
            }
            catch (Exception ex) { Program.Log("문서 안 찾기: " + ex.GetType().Name); }   // 업무 파일 경로는 기록에 안 남김
            finally { current = ""; Done = true; }
        }

        private void File_(SearchEntry entry, bool onlineOnly)
        {
            string extension = Path.GetExtension(entry.Path);
            bool readable = DocumentText.Readable.Contains(extension);
            if (!readable && !DocumentText.NotYet.Contains(extension)) return;
            if (filter != null && !filter(entry)) return;
            if (Path.GetFileName(entry.Path).StartsWith("~$")) return;   // 오피스가 여는 동안 만드는 임시 파일
            if (!readable) { Interlocked.Increment(ref OtherFormat); return; }
            if (onlineOnly) { Interlocked.Increment(ref Online); return; }   // 온라인에만 있는 파일은 내려받지 않음
            string text;
            DocState state = DocumentText.Read(entry.Path, () => cancel, out text);
            if (state == DocState.Cancelled) return;
            Interlocked.Increment(ref Seen);
            if (state == DocState.TooBig) Interlocked.Increment(ref TooBig);
            else if (state == DocState.Unreadable) Interlocked.Increment(ref Unreadable);
            else if (state == DocState.Locked) Interlocked.Increment(ref Locked);
            else if (state == DocState.NoText) Interlocked.Increment(ref NoText);
            else if (state == DocState.Partial) Interlocked.Increment(ref Partial);
            if (text == null) return;
            string snippet = DocumentText.Snippet(text, Query);
            if (snippet == null) return;
            entry.Snippet = snippet;
            Hits.Enqueue(entry);
            Interlocked.Increment(ref Found);
        }

        // 끝나고 보여 줄 '못 읽은 것' 설명
        internal string Skipped()
        {
            var parts = new List<string>();
            if (Locked > 0) parts.Add(L.F("암호 {0}", Locked));
            if (NoText > 0) parts.Add(L.F("글자 없는 PDF(스캔) {0}", NoText));
            if (Unreadable > 0) parts.Add(L.F("못 읽음 {0}", Unreadable));
            if (TooBig > 0) parts.Add(L.F("60MB 넘음 {0}", TooBig));
            if (Online > 0) parts.Add(L.F("온라인 전용 {0}", Online));
            if (OtherFormat > 0) parts.Add(L.F("옛 형식·PPT 등 {0}", OtherFormat));
            if (Partial > 0) parts.Add(L.F("앞부분만 {0}", Partial));
            if (FoldersFailed > 0) parts.Add(L.F("못 연 폴더 {0}", FoldersFailed));
            return String.Join(" · ", parts.ToArray());
        }
    }

    internal sealed partial class PreviewPanel
    {
        // 글 파일: 미리보기와 같은 글자판 판별(BOM → UTF-8 → 한글 윈도우 949)
        internal static string DecodePlain(byte[] bytes, out string encoding)
        {
            return DecodeText(bytes, false, true, out encoding, true);
        }

#if KANKAN_TESTS
        internal static string TestPreviewText(byte[] bytes)
        {
            string encoding;
            return DecodeText(bytes, false, true, out encoding);
        }

        internal static string TestPrvText(byte[] bytes)
        {
            object storageBytes;
            if (CreateILockBytesOnHGlobal(IntPtr.Zero, true, out storageBytes) != 0) return null;
            PreviewStorage storage = null;
            try
            {
                if (((PreviewLockBytes)storageBytes).WriteAt(0, bytes, bytes.Length, IntPtr.Zero) != 0) return null;
                if (StgOpenStorageOnILockBytes(storageBytes, IntPtr.Zero, 0x10, IntPtr.Zero, 0, out storage) != 0) return null;
                byte[] preview = ReadStoredPart(storage, "PrvText", 24000);
                return preview == null ? null : Encoding.Unicode.GetString(preview, 0, preview.Length & ~1).TrimEnd('\0');
            }
            finally { if (storage != null) Marshal.ReleaseComObject(storage); Marshal.ReleaseComObject(storageBytes); }
        }
#endif

        // 한글 5.0(hwp): 본문(BodyText\Section0…)의 글자만. 미리보기 글(PrvText)은 앞부분뿐이라 본문을 읽는다.
        internal static DocState HwpText(byte[] bytes, StringBuilder body, Func<bool> cancelled)
        {
            object storageBytes;
            if (CreateILockBytesOnHGlobal(IntPtr.Zero, true, out storageBytes) != 0) return DocState.Unreadable;
            try
            {
                if (((PreviewLockBytes)storageBytes).WriteAt(0, bytes, bytes.Length, IntPtr.Zero) != 0) return DocState.Unreadable;
                PreviewStorage storage;
                if (StgOpenStorageOnILockBytes(storageBytes, IntPtr.Zero, 0x10, IntPtr.Zero, 0, out storage) != 0) return DocState.Unreadable;
                try
                {
                    byte[] header = ReadStoredPart(storage, "FileHeader", 256);
                    if (header == null || header.Length < 40 || Encoding.ASCII.GetString(header, 0, 17) != "HWP Document File") return DocState.Unreadable;
                    if ((header[36] & 0x02) != 0) return DocState.Locked;
                    bool compressed = (header[36] & 0x01) != 0, distribution = (header[36] & 0x04) != 0;
                    PreviewStorage sections;
                    if (!distribution && storage.OpenStorage("BodyText", IntPtr.Zero, 0x10, IntPtr.Zero, 0, out sections) == 0)
                    {
                        try
                        {
                            for (int n = 0; n < 4096 && body.Length < DocumentText.TextLimit; n++)
                            {
                                if (cancelled()) return DocState.Cancelled;
                                byte[] data = ReadWholePart(sections, "Section" + n);
                                if (data == null) break;
                                if (compressed) data = Inflate(data);
                                HwpRecords(data, body);
                            }
                        }
                        finally { Marshal.ReleaseComObject(sections); }
                        if (body.Length > 0) return body.Length >= DocumentText.TextLimit ? DocState.Partial : DocState.Ok;
                    }
                    // 배포용 문서(본문이 잠김) 등: 저장된 미리보기 글만
                    byte[] preview = ReadStoredPart(storage, "PrvText", 64 * 1024);
                    if (preview == null || preview.Length < 2) return distribution ? DocState.Locked : DocState.Unreadable;
                    body.Append(Encoding.Unicode.GetString(preview, 0, preview.Length & ~1));
                    return DocState.Partial;
                }
                finally { Marshal.ReleaseComObject(storage); }
            }
            catch (Exception) { return DocState.Unreadable; }
            finally { Marshal.ReleaseComObject(storageBytes); }
        }

        private static byte[] ReadWholePart(PreviewStorage storage, string name)
        {
            System.Runtime.InteropServices.ComTypes.IStream stream;
            if (storage.OpenStream(name, IntPtr.Zero, 0x10, 0, out stream) != 0) return null;
            try
            {
                System.Runtime.InteropServices.ComTypes.STATSTG stat;
                stream.Stat(out stat, 1);
                if (stat.cbSize > DocumentText.FileLimit) return null;
                var bytes = new byte[(int)stat.cbSize];
                IntPtr count = Marshal.AllocHGlobal(sizeof(int));
                try
                {
                    Marshal.WriteInt32(count, 0);
                    stream.Read(bytes, bytes.Length, count);
                    Array.Resize(ref bytes, Marshal.ReadInt32(count));
                    return bytes;
                }
                finally { Marshal.FreeHGlobal(count); }
            }
            finally { Marshal.ReleaseComObject(stream); }
        }

        private static byte[] Inflate(byte[] data)
        {
            using (var input = new DeflateStream(new MemoryStream(data, false), CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                var buffer = new byte[65536];
                int n;
                while (output.Length < DocumentText.FileLimit && (n = input.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, n);
                return output.ToArray();
            }
        }

        // 기록 머리 4바이트: 태그 10비트 · 단계 10비트 · 길이 12비트(4095면 다음 4바이트가 길이). 태그 67 = 문단 글자
        private static void HwpRecords(byte[] data, StringBuilder body)
        {
            int at = 0;
            while (at + 4 <= data.Length)
            {
                uint head = BitConverter.ToUInt32(data, at);
                at += 4;
                int tag = (int)(head & 0x3FF);
                long size = (head >> 20) & 0xFFF;
                if (size == 0xFFF)
                {
                    if (at + 4 > data.Length) return;
                    size = BitConverter.ToUInt32(data, at);
                    at += 4;
                }
                if (size > data.Length - at) return;
                if (tag == 67)
                {
                    for (int i = at; i + 1 < at + size; i += 2)
                    {
                        char c = (char)(data[i] | data[i + 1] << 8);
                        if (c >= 32) body.Append(c);
                        else if (c == 10 || c == 13) body.Append('\n');
                        else if (c == 24) body.Append('-');
                        else if (c == 30 || c == 31) body.Append(' ');
                        else if (c == 0 || (c >= 25 && c <= 29)) { }
                        else { if (c == 9) body.Append(' '); i += 14; }   // 표·그림 같은 조절 글자는 8칸짜리
                    }
                }
                at += (int)size;
            }
        }
    }
}
