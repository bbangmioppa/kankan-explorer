using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KanKanView
{
    // 글 찾기·글자 선택 (칸칸 v1.18.2 에 있던 것을 v1.19.0 에 되살림).
    // 원래는 [글 찾기]가 그림을 숨기고 글자 화면으로 바꿔 지금 쪽만 찾았다(OpenPreviewFind → ReadPdfText → ShowPdfText).
    // 여기서는 그림을 그대로 두고, 뒤에서 쪽마다 Windows 글자 인식(OCR)을 해 낱말의 실제 위치에만 형광 표시를 한다.
    sealed class OcrWord { public string Text; public RectangleF Box; }          // Box = 쪽 그림에 대한 비율(0~1)
    sealed class OcrLine { public List<OcrWord> Words = new List<OcrWord>(); public string Text = ""; public bool Cell, Real; public int Pass; public string Key; public RectangleF Area; }   // Cell = 엑셀 셀, Real = 파일 안의 실제 글자(둘 다 정확함), 나머지는 그림에서 읽은 글, Pass = 몇 번째 읽기
    sealed class Hit { public int Page, Pass; public List<RectangleF> Boxes = new List<RectangleF>(); }

    static class Ocr
    {
        const BindingFlags F = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        public static Type Win(string ns, string name) { return Type.GetType(ns + "." + name + ", " + ns + ", ContentType=WindowsRuntime", true); }

        public static object Wait(MethodInfo asTask, Type result, object op, CancellationToken cancel)
        {
            var t = (Task)asTask.MakeGenericMethod(result).Invoke(null, new[] { op, (object)cancel });
            t.GetAwaiter().GetResult();
            return t.GetType().GetProperty("Result").GetValue(t, null);
        }

        // null = 글자 인식을 쓸 수 없음
        public static List<OcrLine> Read(Image image, CancellationToken outer)
        {
#pragma warning disable 618
            var rt = Assembly.LoadWithPartialName("System.Runtime.WindowsRuntime");
#pragma warning restore 618
            if (rt == null) return null;
            Type decoderT = Win("Windows.Graphics.Imaging", "BitmapDecoder"), softT = Win("Windows.Graphics.Imaging", "SoftwareBitmap");
            Type engineT = Win("Windows.Media.Ocr", "OcrEngine"), resultT = Win("Windows.Media.Ocr", "OcrResult");
            object engine = engineT.GetMethod("TryCreateFromUserProfileLanguages").Invoke(null, null);
            if (engine == null) return null;
            var wrap = rt.GetType("System.IO.WindowsRuntimeStreamExtensions", true).GetMethod("AsRandomAccessStream");
            var asTask = rt.GetType("System.WindowsRuntimeSystemExtensions", true).GetMethods().First(m => m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1
                && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(CancellationToken) && m.GetParameters()[0].ParameterType.Name.StartsWith("IAsyncOperation"));
            var lines = new List<OcrLine>();
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(outer))
            using (var ms = new MemoryStream())
            {
                limit.CancelAfter(15000);
                image.Save(ms, ImageFormat.Png); ms.Position = 0;
                using (var stream = (IDisposable)wrap.Invoke(null, new object[] { ms }))
                {
                    var create = decoderT.GetMethods().First(m => m.Name == "CreateAsync" && m.GetParameters().Length == 1);
                    object decoder = Wait(asTask, decoderT, create.Invoke(null, new object[] { stream }), limit.Token);
                    var get = decoderT.GetMethods().First(m => m.Name == "GetSoftwareBitmapAsync" && m.GetParameters().Length == 2);
                    var ps = get.GetParameters();
                    using (var soft = (IDisposable)Wait(asTask, softT, get.Invoke(decoder, new[] { Enum.Parse(ps[0].ParameterType, "Bgra8"), Enum.Parse(ps[1].ParameterType, "Ignore") }), limit.Token))
                    {
                        object res = Wait(asTask, resultT, engineT.GetMethod("RecognizeAsync").Invoke(engine, new object[] { soft }), limit.Token);
                        foreach (object line in (System.Collections.IEnumerable)resultT.GetProperty("Lines").GetValue(res, null))
                        {
                            var l = new OcrLine { Text = (string)line.GetType().GetProperty("Text").GetValue(line, null) };
                            foreach (object word in (System.Collections.IEnumerable)line.GetType().GetProperty("Words").GetValue(line, null))
                            {
                                object box = word.GetType().GetProperty("BoundingRect").GetValue(word, null);
                                Func<string, float> v = n => Convert.ToSingle(box.GetType().GetProperty(n).GetValue(box, null));
                                l.Words.Add(new OcrWord { Text = (string)word.GetType().GetProperty("Text").GetValue(word, null), Box = new RectangleF(v("X") / image.Width, v("Y") / image.Height, v("Width") / image.Width, v("Height") / image.Height) });
                            }
                            SplitWords(l); lines.Add(l);
                        }
                    }
                }
            }
            return lines;
        }

        // 같은 그림도 읽을 때마다 글자가 조금씩 다르다(감리업자 → 김리업자) → 크기를 바꿔 한 번 더 읽어 빠뜨리는 것을 줄인다
        public static List<OcrLine> ReadTwice(Image image, CancellationToken cancel)
        {
            var lines = Read(image, cancel);
            if (lines == null) return null;
            try
            {
                int max = Convert.ToInt32(Win("Windows.Media.Ocr", "OcrEngine").GetProperty("MaxImageDimension", F).GetValue(null, null));
                double k = Math.Min(1.4, (double)max / Math.Max(image.Width, image.Height));
                if (k > 1.05) using (var big = new Bitmap(image, (int)(image.Width * k), (int)(image.Height * k)))
                { var more = Read(big, cancel); if (more != null) { foreach (var l in more) l.Pass = 1; lines.AddRange(more); } }
            }
            catch (Exception e) { if (cancel.IsCancellationRequested) throw; View.Log("ocr 두 번째: " + (e.InnerException ?? e).Message); }
            return lines;
        }

        // 띄어 쓴 말("감  리  기  간")은 여러 줄로 끊겨 온다 → 같은 높이에서 바로 옆이면 한 줄로 잇는다
        static List<OcrLine> Join(IEnumerable<OcrLine> lines)
        {
            var made = new List<OcrLine>();
            foreach (var l in lines.Where(x => x.Words.Count > 0).OrderBy(x => x.Words[0].Box.X))
            {
                var a = l.Words[0].Box;
                var to = made.FirstOrDefault(m =>
                {
                    var b = m.Words[m.Words.Count - 1].Box; float h = Math.Min(a.Height, b.Height), gap = a.X - b.Right;
                    return Math.Abs(a.Y + a.Height / 2 - b.Y - b.Height / 2) < h * 0.5f && gap > -h && gap < h * 2.2f;
                });
                if (to == null) { to = new OcrLine { Pass = l.Pass }; made.Add(to); }
                to.Words.AddRange(l.Words);
            }
            return made;
        }

        static string Squeeze(string s) { return new string(s.Where(ch => !char.IsWhiteSpace(ch)).ToArray()); }

        // 낱말 네모를 글자마다 나눈다(한글·한자 1, 그 밖 0.55 너비로 어림) → 찾은 글자만 칠하려고
        static void SplitWords(OcrLine l)
        {
            var made = new List<OcrWord>();
            foreach (var w in l.Words)
            {
                double all = w.Text.Sum(ch => ch < 0x1100 ? 0.55 : 1.0), at = 0;
                foreach (char ch in w.Text) { double k = ch < 0x1100 ? 0.55 : 1.0; made.Add(new OcrWord { Text = ch.ToString(), Box = new RectangleF(w.Box.X + (float)(at / all) * w.Box.Width, w.Box.Y, (float)(k / all) * w.Box.Width, w.Box.Height) }); at += k; }
            }
            l.Words = made;
        }

        // 빈칸은 빼고 견준다("감 리"도 "감리"로). 표시는 찾은 글자의 네모만.
        public static List<Hit> Search(int page, List<OcrLine> lines, string query)
        {
            var hits = new List<Hit>();
            string q = Squeeze(query);
            if (q.Length == 0 || lines == null) return hits;
            var use = lines.Count > 0 && !lines[0].Cell ? lines.GroupBy(l => l.Pass).OrderBy(g => g.Key).SelectMany(g => Join(g)).ToList() : lines;
            foreach (var l in use) Match(page, l.Words, q, l.Pass, -1, hits);
            // 줄 끝에서 다음 줄로 이어진 말(실제 글자를 아는 PDF·한글만)
            for (int i = 0; i + 1 < lines.Count; i++)
            {
                OcrLine a = lines[i], n = lines[i + 1]; if (!a.Real || !n.Real || a.Words.Count == 0 || n.Words.Count == 0) continue;
                RectangleF a0 = a.Words[0].Box, a1 = a.Words[a.Words.Count - 1].Box, n0 = n.Words[0].Box, n1 = n.Words[n.Words.Count - 1].Box; float h = a0.Height, down = n0.Y - a0.Y;
                if (down < h * 0.6f || down > h * 2.6f || n0.X > a0.X + h * 2 || n0.X < a0.X - h * 4 || a1.Right < n1.Right - h * 2) continue;
                var tail = a.Words.Skip(Math.Max(0, a.Words.Count - q.Length * 3)).ToList();
                Match(page, tail.Concat(n.Words.Take(q.Length * 3)).ToList(), q, 0, tail.Count, hits);
            }
            return InOrder(hits);
        }

        // cross ≥ 0 이면 그 자리를 넘어가는 것만
        static void Match(int page, List<OcrWord> words, string q, int pass, int cross, List<Hit> hits)
        {
            var sb = new StringBuilder(); var owner = new List<int>(); int before = hits.Count;
            for (int i = 0; i < words.Count; i++) foreach (char ch in Squeeze(words[i].Text)) { sb.Append(ch); owner.Add(i); }
            string t = sb.ToString();
            for (int at = t.IndexOf(q, StringComparison.OrdinalIgnoreCase); at >= 0; at = t.IndexOf(q, at + q.Length, StringComparison.OrdinalIgnoreCase))
            {
                if (cross >= 0 && !(owner[at] < cross && owner[at + q.Length - 1] >= cross)) continue;
                var boxes = new List<RectangleF>();
                foreach (int n in Enumerable.Range(at, q.Length).Select(k => owner[k]).Distinct())
                {   // 옆 글자끼리는 한 네모로
                    var r = words[n].Box; int last = boxes.Count - 1;
                    if (last >= 0 && Math.Abs(boxes[last].Y - r.Y) < r.Height * 0.5f && r.X - boxes[last].Right < r.Height * 1.2f && r.X >= boxes[last].X) boxes[last] = RectangleF.Union(boxes[last], r);
                    else boxes.Add(r);
                }
                if (pass > 0 && hits.Take(before).Any(h => h.Boxes.Any(x => boxes.Any(y => Same(x, y))))) continue;      // 첫 번째 읽기에서 이미 찾은 자리
                hits.Add(new Hit { Page = page, Pass = pass, Boxes = boxes });
            }
        }
        static bool Same(RectangleF a, RectangleF b)
        {
            var c = RectangleF.Intersect(a, b);
            return !c.IsEmpty && c.Width * c.Height > 0.3f * Math.Min(a.Width * a.Height, b.Width * b.Height);
        }

        // 글자 인식이 주는 줄 순서는 들쭉날쭉 → 눈으로 읽는 순서(위 → 아래, 같은 줄은 왼쪽 → 오른쪽)로
        static List<Hit> InOrder(List<Hit> hits)
        {
            var rest = hits.OrderBy(h => h.Boxes[0].Y + h.Boxes[0].Height / 2).ToList(); var done = new List<Hit>();
            while (rest.Count > 0)
            {
                var b = rest[0].Boxes[0]; float mid = b.Y + b.Height / 2;
                var row = rest.TakeWhile(h => h.Boxes[0].Y + h.Boxes[0].Height / 2 - mid <= b.Height * 0.6f).OrderBy(h => h.Boxes[0].X).ToList();
                done.AddRange(row); rest.RemoveRange(0, row.Count);
            }
            return done;
        }
    }

    sealed class PicFind : IDisposable
    {
        readonly Strip strip;
        readonly Control panel, docHost;
        readonly PictureBox picture;
        readonly RichTextBox text;
        readonly System.Windows.Forms.Timer wait = new System.Windows.Forms.Timer { Interval = 350 };
        public readonly Control FindButton, ReadButton, PrevButton, NextButton, CloseButton;
        public bool Open { get; private set; }
        bool reading, noOcr;
        int readShown = -1, readAsked = -1;

        // 지금 문서
        byte[] bytes; string key; object lastDirect;
        CancellationTokenSource job;
        readonly Dictionary<int, List<OcrLine>> pages = new Dictionary<int, List<OcrLine>>();
        readonly HashSet<int> failed = new HashSet<int>();
        int startPage, pending = -1;
        List<Hit> hits = new List<Hit>(); Hit current; string searched = "";
        int textAt = -1;
        readonly Overlay overlay;

        public PicFind(Strip s)
        {
            strip = s; panel = s.Panel;
            picture = (PictureBox)View.Get(panel, "picture"); text = (RichTextBox)View.Get(panel, "text"); docHost = (Control)View.Get(panel, "docHost");
            FindButton = s.MakeButton("글 찾기", "미리보기에서 글을 찾아 표시해요 (Ctrl+F). 그림은 그대로 둬요.", OpenFind);
            ReadButton = s.MakeButton("글자 선택", "PDF 쪽의 글을 읽어요. 글을 끌어 고른 뒤 Ctrl+C로 복사해요.", ToggleRead);
            PrevButton = s.MakeButton("이전 찾기", "앞에서 찾은 곳으로 옮겨요 (Shift+Enter)", () => Next(-1));
            NextButton = s.MakeButton("다음 찾기", "다음에 찾은 곳으로 옮겨요 (Enter)", () => Next(1));
            CloseButton = s.MakeButton("찾기 닫기", "찾기와 형광 표시를 닫아요 (Esc). 보던 쪽은 그대로예요.", CloseFind);
            wait.Tick += (o, e) => { wait.Stop(); Start(); };
            overlay = new Overlay(this, picture);
        }

        // 창으로 보기: 비교할 때 Buddy(왼쪽이 앎)·Lead(오른쪽이 앎) = 같이 찾는 상대, 두 쪽 보기의 오른쪽 = Follow 의 결과를 자기 쪽에 그림
        public PicFind Buddy, Lead, Follow; public PictureBox Echo; public Action Painted;
        Dictionary<int, List<RectangleF>> marks; bool textMarked; int textCount;
        void Redraw() { picture.Invalidate(); if (Echo != null && !Echo.IsDisposed) Echo.Invalidate(); }

        public object Doc { get { return Direct; } }
        public bool Ready { get { return (Direct != null || picture.Image != null || text.Visible) && !(bool)View.Get(panel, "HwpPagesBusy"); } }
        public int Kind { get { return CanReadPdf ? 1 : CanSheet ? 2 : OnText ? 3 : 0; } }      // 1 PDF·한글 쪽, 2 엑셀, 3 글 화면
        // 문서 전체 글을 읽는 일(뒤 쓰레드에서 부름). 글자 정보가 없는 쪽은 null
        public Func<List<List<OcrLine>>> AllText()
        {
            int n = PageCount, kind = Kind;
            if (kind == 1) { var data = (byte[])View.Get(Direct, "PdfBytes"); return () => Enumerable.Range(0, Math.Min(n, 1000)).Select(i => PdfText.Page(data, i)).ToList(); }
            if (kind == 2) { string file = SheetFile; return () => Enumerable.Range(0, Math.Min(n, 40)).Select(i => XlsxStyle.Cells(file, i)).ToList(); }
            if (kind != 3) return null;
            string all = text.Text;             // 글 화면: 네모의 X = 글자 차례
            return () =>
            {
                var lines = new List<OcrLine> { new OcrLine { Text = "", Real = true } };
                for (int i = 0; i < all.Length; i++)
                    if (all[i] == '\n') lines.Add(new OcrLine { Text = "", Real = true });
                    else if (!char.IsWhiteSpace(all[i])) lines[lines.Count - 1].Words.Add(new OcrWord { Text = all[i].ToString(), Box = new RectangleF(i, 0, 1, 1) });
                return new List<List<OcrLine>> { lines };
            };
        }
        // 비교에서 다른 곳 표시
        public void SetMarks(Dictionary<int, List<RectangleF>> now)
        {
            if (marks == null && now == null) return;
            marks = now; Redraw();
            if (!OnText || now == null && !textMarked) return;
            int at = text.SelectionStart; bool finding = Open && searched.Length > 0;
            textAt = -1; MarkText(finding ? searched : "", 1); if (!finding) text.Select(at, 0);
        }

        // 왼쪽에서 찾는 말을 오른쪽에서도 찾는다(쪽은 안 옮김)
        public void Echoes() { if (Buddy != null) Buddy.Mirror(searched); }
        void Mirror(string q)
        {
            if (!CanFind) return;
            Open = true; searched = q; current = null; pending = -1;
            if (OnText) { textAt = -1; MarkText(q, 1); return; }
            startPage = Page; Collect(); if (q.Length > 0) Scan(); Redraw();
        }
        void Unmirror()
        {
            if (!Open) return;
            Open = false; if (job != null) { job.Cancel(); job = null; }
            searched = ""; hits.Clear(); current = null; if (OnText) MarkText("", 0); Redraw();
        }

        object Direct { get { return View.Get(panel, "direct"); } }
        public int Page { get { return IsSheet ? (int)View.Get(Direct, "SheetIndex") : (int)(uint)View.Get(panel, "pdfPage"); } }
        public int PageCount { get { var d = Direct; return d == null ? 0 : IsSheet ? ((string[])View.Get(d, "SheetNames") ?? new string[1]).Length : (int)Math.Min(int.MaxValue, (uint)View.Get(d, "PdfPages")); } }
        // 엑셀 표 그림: 셀 글과 위치를 파일에서 바로 앎(XlsxStyle.Cells) → 쪽 = 시트
        public bool IsSheet { get { var d = Direct; return d != null && (bool)View.Get(d, "Sheet") && View.Get(d, "Thumb") != null; } }
        public string SheetFile { get { var d = Direct; return (View.Get(d, "SheetPath") as string) ?? (View.Get(panel, "key") as string) ?? ""; } }
        public bool CanSheet { get { return IsSheet && picture.Visible && !(bool)View.Get(panel, "useWindowsThumbnail") && !docHost.Visible && (SheetFile.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || SheetFile.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase)); } }
        string Unit { get { return IsSheet ? "시트" : "쪽"; } }
        public bool CanReadPdf
        {
            get { var d = Direct; return d != null && View.Get(d, "PdfBytes") != null && View.Get(d, "Thumb") != null && !(bool)View.Get(panel, "useWindowsThumbnail") && !docHost.Visible; }
        }
        public bool CanFind { get { return CanReadPdf || CanSheet || text.Visible; } }
        public bool OnText { get { return text.Visible; } }

        // 도구 모음이 그려질 때마다: 파일이 바뀌었으면 찾기를 비우고, 단추를 지금 상태에 맞춘다
        public void Track()
        {
            object d = Direct;
            string k = View.Get(panel, "key") as string;
            if (d != lastDirect || k != key)
            {
                lastDirect = d; key = k; Reset();
                bytes = d == null ? null : View.Get(d, "PdfBytes") as byte[];
            }
            else if (d != null) { var b = View.Get(d, "PdfBytes") as byte[]; if (b != bytes) { Reset(); bytes = b; } }
            bool can = CanFind, pdf = CanReadPdf;
            if (Open && !can) { Open = false; strip.Message = ""; if (Buddy != null) Buddy.Unmirror(); }
            Show(FindButton, can && !Open);
            Show(PrevButton, Open); Show(NextButton, Open); Show(CloseButton, Open);
            Show(ReadButton, pdf);
            string label = reading ? "그림으로 보기" : "글자 선택";
            if (ReadButton.Text != label) ReadButton.Text = ReadButton.AccessibleName = label;
            if (reading && pdf && Page != readShown && readAsked != Page && !(bool)View.Get(panel, "pdfBusy")) ReadPage();
            if (pending >= 0 && !(bool)View.Get(panel, "pdfBusy")) { int p = pending; pending = -1; if (p != Page) strip.Jump(p + 1); }
        }
        static void Show(Control c, bool on) { if (c.Visible != on) c.Visible = on; }

        void Reset()
        {
            if (job != null) { job.Cancel(); job = null; }
            pages.Clear(); failed.Clear(); hits.Clear(); current = null; searched = ""; pending = -1; textAt = -1; noOcr = false;
            Open = reading = false; readShown = readAsked = -1; wait.Stop();
            if (strip.Query != null && strip.Query.TextLength > 0) strip.Query.Clear();
            strip.Message = strip.Note = "";
            if (picture.IsHandleCreated) Redraw();
        }

        // ── 글 찾기 ──
        public void OpenFind()
        {
            if (!CanFind) return;
            Open = true; strip.Sync();
            strip.Query.Focus(); strip.Query.SelectAll();
        }
        public void CloseFind()
        {
            wait.Stop(); Open = false;
            if (job != null) { job.Cancel(); job = null; }
            if (OnText && searched.Length > 0) MarkText("", 0);
            if (Buddy != null) Buddy.Unmirror();
            strip.Query.Clear(); wait.Stop(); hits.Clear(); current = null; searched = ""; pending = -1; strip.Message = strip.Note = "";
            Redraw(); strip.Sync();
            if (OnText) text.Focus(); else panel.Focus();
        }
        // 엑셀에서 다른 60줄로 넘어갔을 때: 그 시트만 다시 찾는다
        bool stay;      // 줄 묶음만 넘긴 뒤에는 다른 시트의 찾은 자리로 끌고 가지 않음
        public void Renew()
        {
            if (job != null) { job.Cancel(); job = null; }
            pages.Remove(Page); failed.Remove(Page); hits.Clear(); current = null; stay = true;
            if (Open) { searched = ""; wait.Stop(); wait.Start(); } else Redraw();
        }
        public void QueryChanged() { stay = false; if (!Open) return; wait.Stop(); wait.Start(); }

        void Start()
        {
            if (!Open) return;
            string q = strip.Query.Text.Trim();
            searched = q; current = null; pending = -1; Echoes();
            if (OnText) { textAt = -1; MarkText(q, 1); return; }
            startPage = Page;
            Collect();
            if (q.Length > 0) Scan();
            Tell(); Redraw(); strip.Sync();
        }

        void Collect()
        {
            hits = pages.OrderBy(p => p.Key).SelectMany(p => Ocr.Search(p.Key, p.Value, searched)).ToList();
            if (current != null) current = hits.FirstOrDefault(h => h.Page == current.Page && h.Boxes[0] == current.Boxes[0]);
            if (current == null && hits.Count > 0 && Lead == null && (Buddy == null || Buddy.current == null)) { var to = stay ? hits.FirstOrDefault(h => h.Page == Page) : hits.FirstOrDefault(h => h.Page >= startPage) ?? hits[0]; if (to != null) Go(to); }
        }

        public void Next(int by)
        {
            if (!Open) return;
            if (wait.Enabled || strip.Query.Text.Trim() != searched) { wait.Stop(); Start(); return; }
            if (OnText) { if (Buddy != null && Buddy.Open && Buddy.OnText) Buddy.MarkText(searched, by); MarkText(searched, by); return; }
            var list = hits.Select(h => Tuple.Create(this, h)).ToList();                       // 비교 중이면 왼쪽 것을 다 돈 뒤 오른쪽 것
            if (Buddy != null && Buddy.Open && !Buddy.OnText) list.AddRange(Buddy.hits.Select(h => Tuple.Create(Buddy, h)));
            if (list.Count == 0) { Tell(); strip.Sync(); return; }
            int i = list.FindIndex(t => t.Item2 == t.Item1.current); i = i < 0 ? (by < 0 ? list.Count - 1 : 0) : (i + by + list.Count) % list.Count;
            if (Buddy != null) { Buddy.current = null; Buddy.Redraw(); }
            current = null; Strip.Touched = list[i].Item1.panel;
            list[i].Item1.Go(list[i].Item2); Redraw(); Tell(); strip.Sync();
        }

        void Go(Hit h)
        {
            current = h;
            if (h.Page != Page && !(strip.PageStep > 1 && h.Page == Page + 1)) { if ((bool)View.Get(panel, "pdfBusy")) pending = h.Page; else strip.Jump(h.Page + 1); }
            else Reveal(h);
            Redraw();
        }

        // 확대해 둔 상태면 찾은 곳이 보이게 그림을 옮긴다(확대 정도는 그대로)
        void Reveal(Hit h)
        {
            try
            {
                var s = (RectangleF)View.Get(picture, "Shown");
                if (s.Width <= picture.ClientSize.Width + 1 && s.Height <= picture.ClientSize.Height + 1) return;
                var b = h.Boxes[0];
                View.Call(picture, "PositionImage", picture.ClientSize.Width / 2f - (b.X + b.Width / 2) * s.Width, picture.ClientSize.Height / 2f - (b.Y + b.Height / 2) * s.Height);
            }
            catch (Exception e) { View.Log("reveal: " + e.Message); }
        }

        void Tell()
        {
            if (Lead != null) { Lead.Tell(); Lead.strip.Sync(); return; }
            if (searched.Length == 0) { strip.Message = strip.Note = ""; return; }
            int total = PageCount, done = pages.Count + failed.Count;
            string rest = done < total && job != null ? " · 찾는 중 " + done + "/" + total + Unit : "";
            bool guess = pages.Values.Any(l => l.Any(x => !x.Real && !x.Cell));
            strip.Note = guess && !noOcr ? "그림에서 읽어 찾음(빠질 수 있음)" : "";
            string bad = failed.Count > 0 ? " · " + failed.Count + Unit + "는 글자를 못 읽었어요" : "";
            if (noOcr) strip.Message = "글자를 읽지 못했어요. Windows 글자 인식 언어를 확인해 주세요.";
            else if (hits.Count == 0) strip.Message = (rest.Length > 0 ? "찾는 중 " + done + "/" + total + Unit : "찾은 글이 없어요" + (IsSheet ? " · 그림에 보이는 칸에서만 찾아요" : "")) + bad;
            else strip.Message = (current == null ? "" : (IsSheet ? strip.Tabs.NumberOf(current.Page) : current.Page + 1) + (IsSheet ? "번째 시트에 있음 · " : "쪽에 있음 · ")) + hits.Count + "개 중 " + (current == null ? 0 : hits.IndexOf(current) + 1) + "번째" + rest + bad;
            if (Buddy == null) return;
            PicFind b = Buddy;
            if (!b.Open) { strip.Message += " · 오른쪽 문서에서는 찾을 수 없어요"; return; }
            PicFind on = current != null ? this : b.current != null ? b : null;
            strip.Message = "왼쪽 " + hits.Count + "개 · 오른쪽 " + (b.OnText ? b.textCount : b.hits.Count) + "개" + (on == null ? "" : " · 지금 " + (on == b ? "오른쪽 " : "왼쪽 ") + (on.hits.IndexOf(on.current) + 1) + "번째(" + (on.IsSheet ? on.strip.Tabs.NumberOf(on.current.Page) : on.current.Page + 1) + on.Unit + ")") + rest + (b.job != null ? " · 오른쪽 찾는 중" : "") + bad;
            if (b.pages.Values.Any(l => l.Any(x => !x.Real && !x.Cell))) strip.Note = "그림에서 읽어 찾음(빠질 수 있음)";
        }

        // 지금 쪽부터 끝까지, 이어서 앞쪽을 뒤 쓰레드에서 읽는다. 한 번 읽은 쪽은 그 파일을 보는 동안 다시 안 읽음.
        void Scan()
        {
            bool sheets = IsSheet; string file = sheets ? SheetFile : null;
            if (job != null || bytes == null && !sheets) return;
            int total = PageCount, from = Page;
            var todo = Enumerable.Range(0, total).Select(i => (from + i) % total).Where(i => !pages.ContainsKey(i) && !failed.Contains(i)).ToList();
            if (todo.Count == 0) return;
            var mine = job = new CancellationTokenSource(); byte[] data = bytes;
            var thread = new Thread(() =>
            {
                int stuck = 0;
                foreach (int p in todo)
                {
                    if (mine.IsCancellationRequested) return;
                    List<OcrLine> lines = null; bool none = false;
                    try
                    {
                        if (sheets) lines = strip.Tabs.Hides(p) ? new List<OcrLine>() : XlsxStyle.Cells(file, p);      // 숨긴 시트에서는 안 찾음
                        else if ((lines = PdfText.Page(data, p)) != null) { }
                        else using (Image im = Render(data, p, mine.Token, ref stuck)) if (im != null) { lines = Ocr.ReadTwice(im, mine.Token); none = lines == null; }
                    }
                    catch (Exception e) { if (mine.IsCancellationRequested) return; View.Log("ocr " + (p + 1) + "쪽: " + (e.InnerException ?? e).Message); }
                    int page = p; bool last = none || stuck >= 2 || p == todo[todo.Count - 1];
                    try
                    {
                        panel.BeginInvoke((Action)(() =>
                        {
                            if (mine != job) return;
                            if (none) noOcr = true;
                            if (lines != null) pages[page] = lines; else failed.Add(page);
                            if (Environment.GetEnvironmentVariable("KANKAN_VIEW_TEST") == "1" && lines != null) View.Log("읽음 " + (page + 1) + ": " + string.Join(" / ", lines.Select(l => l.Text).ToArray()));
                            if (last) { foreach (int left in todo) if (!pages.ContainsKey(left)) failed.Add(left); job = null; }
                            if (Open && !OnText && searched.Length > 0) { Collect(); Tell(); Redraw(); strip.Sync(); }
                        }));
                    }
                    catch (InvalidOperationException) { return; }
                    if (last) return;
                }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "KanKanView.find" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        // 칸칸의 쪽 그리기(RenderPdf)를 그대로 씀. 화면의 쪽 넘기기 자리(pdfRendering)는 쓰지 않아 서로 안 막힘.
        public static Image Draw(byte[] data, int page) { int stuck = 0; return Render(data, page, CancellationToken.None, ref stuck); }
        static Image Render(byte[] data, int page, CancellationToken cancel, ref int stuck)
        {
            var m = View.KK.GetType("KanKan.PreviewPanel").GetMethod("RenderPdf", View.All);
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                var token = limit.Token;
                var t = Task.Factory.StartNew(() => (Image)m.Invoke(null, new object[] { data, (uint)page, 0u, token }), TaskCreationOptions.LongRunning);
                if (t.Wait(25000)) return t.Result;
                limit.Cancel(); stuck++;
                t.ContinueWith(x => { if (x.Result != null) x.Result.Dispose(); }, TaskContinuationOptions.OnlyOnRanToCompletion);
                return null;
            }
        }

        // 글 화면(txt·워드 글·글자 선택)에서는 예전처럼 글 위에 표시
        void MarkText(string q, int by)
        {
            string all = text.Text; var at = new List<int>();
            if (q.Length > 0) for (int i = all.IndexOf(q, StringComparison.OrdinalIgnoreCase); i >= 0 && at.Count < 5000; i = all.IndexOf(q, i + q.Length, StringComparison.OrdinalIgnoreCase)) at.Add(i);
            text.SuspendLayout();
            text.SelectAll(); text.SelectionBackColor = text.BackColor; text.SelectionColor = text.ForeColor;
            textMarked = marks != null; textCount = at.Count;
            if (marks != null) foreach (var r in marks.Values.SelectMany(m => m)) { text.Select((int)r.X, Math.Max(1, (int)Math.Ceiling(r.Width))); text.SelectionBackColor = Color.FromArgb(255, 190, 200); text.SelectionColor = Color.FromArgb(48, 12, 20); }
            foreach (int i in at) { text.Select(i, q.Length); text.SelectionBackColor = Color.FromArgb(255, 226, 106); text.SelectionColor = Color.FromArgb(36, 29, 12); }
            if (at.Count > 0) { textAt = textAt < 0 ? 0 : (textAt + by + at.Count) % at.Count; text.Select(at[textAt], q.Length); text.ScrollToCaret(); }
            else { textAt = -1; text.Select(0, 0); }
            text.ResumeLayout();
            if (Lead != null) return;
            strip.Message = q.Length == 0 ? "" : at.Count == 0 ? "찾은 글이 없어요" : at.Count + "개 중 " + (textAt + 1) + "번째";
            if (q.Length > 0 && Buddy != null && Buddy.Open) strip.Message = "왼쪽 " + strip.Message + " · 오른쪽 " + (Buddy.OnText ? Buddy.textCount : Buddy.hits.Count) + "개";
            strip.Sync();
        }

        // ── 글자 선택: 예전 동작 그대로(지금 쪽을 글자로 읽어 글 화면에 보임) ──
        void ToggleRead()
        {
            if (reading) { reading = false; readShown = readAsked = -1; strip.Message = ""; if (Open) { hits.Clear(); current = null; } View.Call(panel, "ShowDirect", true); if (Open) Start(); }
            else if (CanReadPdf) { reading = true; ReadPage(); }
            strip.Sync();
        }
        void ReadPage()
        {
            int p = Page; readAsked = p;
            List<OcrLine> known;
            if (pages.TryGetValue(p, out known)) { ShowRead(p, known); return; }
            strip.Message = "이 쪽의 글자를 읽는 중이에요…";
            var copy = new Bitmap((Image)View.Get(Direct, "Thumb")); object d = Direct; byte[] data = bytes;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<OcrLine> lines = null;
                try { using (copy) lines = (data == null ? null : PdfText.Page(data, p)) ?? Ocr.Read(copy, CancellationToken.None); } catch (Exception e) { View.Log("글자 선택: " + (e.InnerException ?? e).Message); }
                try { panel.BeginInvoke((Action)(() => { if (d != Direct || !reading || p != Page) return; ShowRead(p, lines); })); } catch (InvalidOperationException) { }
            });
        }
        void ShowRead(int p, List<OcrLine> lines)
        {
            readShown = p;
            string all = lines == null ? "" : string.Join("\n", lines.Where(l => l.Pass == 0).Select(l => l.Text).ToArray());
            if (all.Trim().Length == 0) { strip.Message = "글자를 읽지 못했어요. Windows 글자 인식 언어를 확인하거나 그림으로 보세요."; strip.Sync(); return; }
            picture.Hide();
            text.WordWrap = true; text.ScrollBars = RichTextBoxScrollBars.Vertical; text.Text = all; text.Show();
            View.Set(text, "<SelectWhileZoomed>k__BackingField", true);
            View.Call(panel, "ShowZoomHelp", false);
            strip.Message = "글자를 끌어 고르고 Ctrl+C로 복사해요." + (lines.Any(l => l.Real) ? "" : " 읽은 글은 원문과 다를 수 있어요.");
            View.Call(panel, "Arrange");
            if (Open && searched.Length > 0) { textAt = -1; MarkText(searched, 1); }
            strip.Sync();
        }

        public void Paint(Graphics g)
        {
            if (!picture.Visible || picture.Image == null) return;
            var tiles = strip.Freeze.Tiles();
            if (tiles == null) { Paint(g, (RectangleF)View.Get(picture, "Shown")); return; }
            for (int i = 0; i < tiles.Count; i++)
            {   // 제목 줄을 고정했으면 조각마다 제자리에(고정한 줄에 가려진 표시는 안 보이게)
                var saved = g.Save(); g.SetClip(tiles[i].Clip, System.Drawing.Drawing2D.CombineMode.Intersect);
                for (int j = i + 1; j < tiles.Count; j++) g.SetClip(tiles[j].Clip, System.Drawing.Drawing2D.CombineMode.Exclude);
                Paint(g, tiles[i].Shown); g.Restore(saved);
            }
        }
        void Paint(Graphics g, RectangleF s)
        {
            int p = Page; PicFind from = Follow ?? this; List<RectangleF> mine;
            if (marks != null && marks.TryGetValue(p, out mine))
                using (var f = new SolidBrush(Color.FromArgb(105, 255, 70, 120))) foreach (var b in mine) g.FillRectangle(f, s.X + b.X * s.Width - 1, s.Y + b.Y * s.Height - 1, Math.Max(3, b.Width * s.Width + 2), b.Height * s.Height + 2);
            if (!from.Open || from.searched.Length == 0) return;
            var current = from.current;
            foreach (var h in from.hits.Where(x => x.Page == p))
                foreach (var b in h.Boxes)
                {
                    var r = new RectangleF(s.X + b.X * s.Width - 1, s.Y + b.Y * s.Height - 1, b.Width * s.Width + 2, b.Height * s.Height + 2);
                    using (var f = new SolidBrush(h == current ? Color.FromArgb(120, 255, 140, 0) : Color.FromArgb(105, 255, 226, 0))) g.FillRectangle(f, r);
                    if (h == current) using (var pen = new Pen(Color.FromArgb(214, 84, 0), 2f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
        }

        public string State() { return Open + " \"" + searched + "\" " + hits.Count + "개 지금=" + (current == null ? "-" : hits.IndexOf(current) + 1 + "번째/" + (current.Page + 1) + "쪽") + " 읽은쪽=" + pages.Count + " 그림=" + picture.Visible + " 글화면=" + text.Visible + " 확대=" + View.Get(picture, "Zoom") + " 안내=" + strip.Message; }
        public void Dispose() { wait.Dispose(); if (job != null) job.Cancel(); overlay.ReleaseHandle(); }

        // 그림 칸이 다 그려진 뒤 그 위에 표시만 덧그린다(원본 그림은 안 바꿈)
        sealed class Overlay : NativeWindow
        {
            [DllImport("user32.dll")] static extern int GetUpdateRgn(IntPtr h, IntPtr rgn, bool erase);
            [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int a, int b, int c, int d);
            [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
            readonly PicFind owner; readonly PictureBox box;
            public Overlay(PicFind o, PictureBox b)
            {
                owner = o; box = b;
                if (b.IsHandleCreated) AssignHandle(b.Handle);
                b.HandleCreated += (s, e) => AssignHandle(b.Handle);
                b.HandleDestroyed += (s, e) => ReleaseHandle();
            }
            [StructLayout(LayoutKind.Sequential)] struct PaintInfo { public IntPtr Dc; public bool Erase; public int L, T, R, B; public bool Restore, Update; public long A, C, D, E; }
            [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PaintInfo p);
            [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PaintInfo p);
            // 제목 줄을 고정했을 때: 칸칸 그림 + 고정한 줄 + 표시를 한 장에 그린 뒤 한 번에 옮긴다(끌 때 안 깜빡이게)
            void Whole()
            {
                PaintInfo info; IntPtr dc = BeginPaint(Handle, out info);
                try
                {
                    if (dc == IntPtr.Zero || box.ClientSize.Width < 1 || box.ClientSize.Height < 1) return;
                    using (var buffer = BufferedGraphicsManager.Current.Allocate(dc, box.ClientRectangle))
                    {
                        IntPtr mem = buffer.Graphics.GetHdc();
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        try { var m = Message.Create(Handle, 0x0F, mem, IntPtr.Zero); base.WndProc(ref m); } finally { buffer.Graphics.ReleaseHdc(mem); }
                        double one = sw.Elapsed.TotalMilliseconds;
                        owner.strip.Freeze.Draw(buffer.Graphics); Freeze.Cost = one.ToString("0") + "+" + (sw.Elapsed.TotalMilliseconds - one).ToString("0") + "ms";
                        owner.Paint(buffer.Graphics);
                        buffer.Render(dc);
                    }
                }
                catch (Exception e) { View.Log("틀 고정 그리기: " + e.Message); }
                finally { EndPaint(Handle, ref info); }
                if (owner.Painted != null) owner.Painted();
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x203 && Prefs.On("bigwin") && box.Image != null && !(bool)View.Get(owner.panel, "enlargedWindow")) { BigWin.Open(owner.panel); return; }   // 두 번 누르기 = 창으로 보기
                if (m.Msg == 0x0F && m.WParam == IntPtr.Zero && box.Image != null && owner.strip.Freeze.Drawing) { Whole(); return; }
                if (m.Msg != 0x0F || !(owner.Open || owner.marks != null || owner.Painted != null || owner.Follow != null)) { base.WndProc(ref m); return; }
                IntPtr rgn = CreateRectRgn(0, 0, 0, 0);
                try
                {
                    GetUpdateRgn(Handle, rgn, false);
                    base.WndProc(ref m);
                    using (var clip = Region.FromHrgn(rgn)) using (var g = Graphics.FromHwnd(Handle)) { g.Clip = clip; owner.Paint(g); }
                    if (owner.Painted != null) owner.Painted();
                }
                catch (Exception e) { View.Log("overlay: " + e.Message); }
                finally { DeleteObject(rgn); }
            }
        }
    }
}
