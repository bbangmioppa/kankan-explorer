using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.21.0 보던 쪽만 뽑기: 지금 보는 쪽을 인쇄하거나 PDF 한 쪽으로 저장. 원본 파일은 읽지도 고치지도 않고(미리보기가 이미 읽은 내용을 씀) 있는 파일을 덮어쓰지 않는다.
    // 저장은 칸칸 'PDF 합치기·쪽 빼기'(PdfMerge)를 그대로 써서 쪽을 그림으로 바꾸지 않고 옮긴다 = 원래 화질·글자 그대로.
    // 끄기: 설정 → 미리보기 → 미리보기 추가 기능, 또는 data\kankanview.txt 에 pageout=0
    sealed class PageOut
    {
        readonly Strip strip; public readonly Control Button; bool working;

        public PageOut(Strip s)
        {
            strip = s;
            Button = s.MakeButton("이 쪽만", "지금 보는 쪽만 인쇄하거나 PDF 파일로 저장해요. 원본은 그대로예요.", Press);
        }

        public void Track()
        {
            bool on = Prefs.On("pageout") && BigFile(strip.File) && (strip.Find.Ready || ((Control)View.Get(strip.Panel, "docHost")).Visible);
            if (Button.Visible != on) Button.Visible = on;
        }
        static bool BigFile(string p) { return p != null && p.Length > 3 && (p[1] == ':' || p.StartsWith("\\\\")); }

        public string Off()
        {
            if (working) return "앞의 쪽을 뽑는 중이에요.";
            if (strip.Find.CanReadPdf && strip.Find.PageCount > 0) return null;
            if (strip.Find.IsSheet) return "엑셀은 표 앞부분만 그린 그림이라 뽑을 수 없어요. 파일을 열어 인쇄해 주세요.";
            if (((Control)View.Get(strip.Panel, "docHost")).Visible) return "원래 보기에서는 쓸 수 없어요.";
            return "쪽 그림이 있는 PDF·한글에서만 쓸 수 있어요.";
        }

        void Press()
        {
            if (Off() != null) return;
            var menu = Menus.New(); int page = strip.Find.Page, n = strip.Find.PageCount;
            for (int p = page; p < Math.Min(n, page + strip.PageStep); p++)
            {
                int one = p;
                Menus.Add(menu, one + 1 + "쪽 인쇄…", () => Print(one));
                Menus.Add(menu, one + 1 + "쪽만 PDF로 저장…", () => Save(one));
            }
            Menus.Show(menu, strip, Button);
        }

        // ───────── 저장 ─────────
        static string Free(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++) { string p = Path.Combine(dir, name + " (" + i + ")" + ext); if (!File.Exists(p) && !Directory.Exists(p)) return p; }
        }

        void Save(int page)
        {
            using (var d = new SaveFileDialog { Title = page + 1 + "쪽만 PDF로 저장", Filter = "PDF 파일|*.pdf", DefaultExt = "pdf", AddExtension = true, OverwritePrompt = false })
            {
                string name = Path.GetFileNameWithoutExtension(strip.File) + "_" + (page + 1) + "쪽.pdf";
                try { string dir = Path.GetDirectoryName(strip.File); d.InitialDirectory = dir; name = Path.GetFileName(Free(Path.Combine(dir, name))); } catch (ArgumentException) { }
                d.FileName = name;
                if (d.ShowDialog(strip.Panel.FindForm()) == DialogResult.OK) SaveTo(page, d.FileName);
            }
        }

        public void SaveTo(int page, string path)
        {
            byte[] data = Bytes; if (data == null) return;
            string name = Path.GetFileName(strip.File); working = true;
            Run("저장하지 못했어요", () =>
            {
                byte[] made = Extract(data, name, page);
                for (; ; )
                {   // CreateNew: 그 사이 같은 이름이 생겨도 덮어쓰지 않고 다음 번호로
                    path = Free(path);
                    try
                    {
                        View.Call(View.KK.GetType("KanKan.FileOps"), "MarkOwnWrite", path);      // 내가 만든 파일이라 새 파일 알림에서 뺌
                        using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) f.Write(made, 0, made.Length);
                        return page + 1 + "쪽을 저장했어요: " + Path.GetFileName(path);
                    }
                    catch (IOException) { if (!File.Exists(path)) throw; }
                }
            });
        }
        byte[] Bytes { get { var d = View.Get(strip.Panel, "direct"); return d == null ? null : View.Get(d, "PdfBytes") as byte[]; } }

        public static byte[] Extract(byte[] data, string name, int page)
        {
            Type merge = View.KK.GetType("KanKan.PdfMerge"), doc = View.KK.GetType("KanKan.PdfMerge+Document");
            var parse = doc.GetMethod("Parse", View.All);
            object d = parse.Invoke(null, new object[] { data, name });
            Type pair = typeof(KeyValuePair<,>).MakeGenericType(doc, typeof(int[]));
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(pair));
            list.Add(Activator.CreateInstance(pair, d, new[] { page }));
            var made = (byte[])merge.GetMethod("Build", View.All).Invoke(null, new object[] { list });
            object check = parse.Invoke(null, new object[] { made, name });
            if ((int)View.Get(check, "PageCount") != 1) throw new InvalidDataException("한 쪽짜리 PDF가 되지 않았어요.");
            return made;
        }

        // ───────── 인쇄 ─────────
        void Print(int page)
        {
            byte[] data = Bytes; if (data == null) return;
            using (var dialog = new PrintDialog { UseEXDialog = true, AllowSomePages = false, AllowSelection = false, AllowCurrentPage = false })
            {
                dialog.PrinterSettings = new PrinterSettings();
                var thumb = View.Get(View.Get(strip.Panel, "direct"), "Thumb") as Image;
                if (thumb != null) dialog.PrinterSettings.DefaultPageSettings.Landscape = thumb.Width > thumb.Height;
                if (dialog.ShowDialog(strip.Panel.FindForm()) != DialogResult.OK) return;
                PrintTo(page, dialog.PrinterSettings);
            }
        }
        public void PrintTo(int page, PrinterSettings printer)
        {
            byte[] data = Bytes; if (data == null) return;
            string name = Path.GetFileName(strip.File); working = true; strip.Flash(page + 1 + "쪽을 인쇄로 보내는 중이에요…", 60);
            Run("인쇄하지 못했어요", () =>
            {
                using (var im = Sharp(data, page))
                using (var doc = new PrintDocument { PrinterSettings = printer, DocumentName = name + " " + (page + 1) + "쪽", PrintController = new StandardPrintController() })
                {
                    doc.DefaultPageSettings = (PageSettings)printer.DefaultPageSettings.Clone();
                    doc.DefaultPageSettings.Landscape = im.Width > im.Height;
                    doc.PrintPage += (s, e) =>
                    {   // 프린터가 못 찍는 가장자리 안쪽에 맞춤(잘리지 않게), 원래 크기보다 키우지는 않음
                        var a = e.PageSettings.PrintableArea; bool wide = e.PageSettings.Landscape;
                        float w = wide ? a.Height : a.Width, h = wide ? a.Width : a.Height, iw = im.Width / Dots * 100f, ih = im.Height / Dots * 100f, k = Math.Min(1f, Math.Min(w / iw, h / ih));
                        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        e.Graphics.DrawImage(im, new RectangleF((w - iw * k) / 2, (h - ih * k) / 2, iw * k, ih * k));
                    };
                    doc.Print();
                }
                return page + 1 + "쪽을 인쇄로 보냈어요: " + printer.PrinterName;
            });
        }

        const float Dots = 300f;
        // 인쇄용 선명한 쪽 그림(300dpi). 화면용 RenderPdf 는 긴 쪽이 1920점이라 종이에서 흐림
        static Image Sharp(byte[] data, int page)
        {
#pragma warning disable 618
            var rt = Assembly.LoadWithPartialName("System.Runtime.WindowsRuntime");
#pragma warning restore 618
            Type docT = Ocr.Win("Windows.Data.Pdf", "PdfDocument"), optT = Ocr.Win("Windows.Data.Pdf", "PdfPageRenderOptions");
            var wrap = rt.GetType("System.IO.WindowsRuntimeStreamExtensions", true).GetMethod("AsRandomAccessStream");
            var tasks = rt.GetType("System.WindowsRuntimeSystemExtensions", true).GetMethods().Where(m => m.Name == "AsTask").ToList();
            var op = tasks.First(m => m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(CancellationToken) && m.GetParameters()[0].ParameterType.Name.StartsWith("IAsyncOperation"));
            var act = tasks.First(m => !m.IsGenericMethodDefinition && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(CancellationToken));
            using (var limit = new CancellationTokenSource(60000))
            using (var ms = new MemoryStream(data, false))
            using (var input = (IDisposable)wrap.Invoke(null, new object[] { ms }))
            {
                var load = docT.GetMethods().First(m => m.Name == "LoadFromStreamAsync" && m.GetParameters().Length == 1);
                object doc = Ocr.Wait(op, docT, load.Invoke(null, new object[] { input }), limit.Token);
                using (var pg = (IDisposable)docT.GetMethod("GetPage").Invoke(doc, new object[] { (uint)page }))
                using (var output = new MemoryStream())
                {
                    object size = pg.GetType().GetProperty("Size").GetValue(pg, null);          // 1/96인치
                    double w = Convert.ToDouble(size.GetType().GetProperty("Width").GetValue(size, null)) * Dots / 96, h = Convert.ToDouble(size.GetType().GetProperty("Height").GetValue(size, null)) * Dots / 96;
                    double k = Math.Min(1, 7000 / Math.Max(w, h));                              // A2 도면까지는 300dpi, 더 크면 그만큼 낮춤(메모리)
                    object opt = Activator.CreateInstance(optT);
                    optT.GetProperty("DestinationWidth").SetValue(opt, (uint)Math.Max(1, Math.Round(w * k)), null); optT.GetProperty("DestinationHeight").SetValue(opt, (uint)Math.Max(1, Math.Round(h * k)), null);
                    using (var stream = (IDisposable)wrap.Invoke(null, new object[] { output }))
                    {
                        var render = pg.GetType().GetMethods().First(m => m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2);
                        ((Task)act.Invoke(null, new object[] { render.Invoke(pg, new[] { stream, opt }), limit.Token })).GetAwaiter().GetResult();
                        output.Position = 0;                                                    // 감싼 stream 을 닫으면 output 도 닫히므로 닫기 전에 읽음
                        using (var im = Image.FromStream(output)) return new Bitmap(im);
                    }
                }
            }
        }

        // 뒤에서 하고, 끝나면 도구 모음에 한 줄로 알림
        void Run(string failed, Func<string> work)
        {
            strip.Sync();
            var t = new Thread(() =>
            {
                string say;
                try { say = work(); }
                catch (Exception e) { while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException; if (e is AggregateException && e.InnerException != null) e = e.InnerException; View.Log("이 쪽만: " + e); say = failed + ": " + e.Message; }
                try { strip.BeginInvoke((Action)(() => { working = false; strip.Flash(say, 12); })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "KanKanView.pageout" };
            t.SetApartmentState(ApartmentState.MTA); t.Start();
        }
    }
}
