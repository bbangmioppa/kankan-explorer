// v1.18.6: PDF 첫 쪽 그림이 '다른 PDF 그림을 만드는 중'으로 멈춘 채 남던 문제.
// 원인: 칸칸 본체는 첫 쪽을 2초 안에 못 그리면 자동으로 딱 한 번(MaybeStartPages → MovePdfPage(0)) 다시 그린다.
//   그 한 번이 ① 앞 PDF 그리기가 그리기 자리(pdfRendering)를 잡고 있거나 ② 끝나지 않는 Windows PDF 그리기가 2개 쌓여(pdfAbandoned ≥ 2)
//   바로 실패하면 더는 다시 하지 않는다. ②는 칸칸을 끄기 전까지 안 풀려서 그 뒤 모든 PDF가 같은 문구로 멈춘다.
// 해결: 지금 고른 PDF가 아직 그림이 없으면 조금씩 간격을 두고 자동으로 다시 그린다(최대 45초·10번).
//   앞 PDF가 1.5초 넘게 자리를 잡고 있으면 지금 PDF를 먼저 그리게 자리를 넘기고, 쌓인 멈춘 그리기 수는 0으로 되돌린다.
//   자동으로 끝내 못 그리면 미리보기 가운데에 큰 [다시 시도] 단추를 보인다.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace KanKanView
{
    static class PdfAuto
    {
        const int MaxTries = 10;
        const double MaxSeconds = 45, HoldGiveMs = 1500;
        static Control preview, details, bar;
        static Timer timer;
        static BigRetry button;
        static FieldInfo rendering, abandoned;
        static int gen = int.MinValue, tries;
        static bool exhausted;
        static DateTime startAt, nextAt, heldSince = DateTime.MinValue;
        static string lastNote;

        public static void Install()
        {
            if (!Prefs.On("pdfauto")) return;
            preview = (Control)View.Get(View.Main, "preview");
            details = View.Get(preview, "details") as Control;
            try { bar = View.Get(preview, "bar") as Control; } catch { }
            var pt = preview.GetType();
            rendering = pt.GetField("pdfRendering", View.All);
            abandoned = pt.GetField("pdfAbandoned", View.All);
            button = new BigRetry { Visible = false, Name = "kkviewPdfRetry" };
            button.Click += (s, e) => Retry(true);
            preview.Controls.Add(button);
            timer = new Timer { Interval = 250 };
            timer.Tick += (s, e) => { try { Tick(); } catch (Exception ex) { timer.Stop(); View.Log("pdf auto: " + ex); } };
            timer.Start();
        }

        // 시험 훅(Shot "pdfgiveup"): 자동 다시 그리기를 다 쓴 상태로 만들어 큰 단추 모양을 찍음
        static bool testGiveUp;
        public static void TestGiveUp() { testGiveUp = true; exhausted = true; tries = MaxTries; }

        static int Static(FieldInfo f) { return f == null ? 0 : (int)f.GetValue(null); }

        public static string State()
        {
            object d = View.Get(preview, "direct");
            return "pdfRendering=" + Static(rendering) + " pdfAbandoned=" + Static(abandoned) + " pdfBusy=" + View.Get(preview, "pdfBusy")
                + " pages=" + (d == null ? "-" : View.Get(d, "PdfPages").ToString()) + " tries=" + tries + " exhausted=" + exhausted
                + " button=" + (button != null && button.Visible) + " details=" + (details == null ? "" : details.Text.Replace("\n", " / "));
        }

        static void Tick()
        {
            // 그리기 자리가 얼마나 오래 잡혀 있는지(앞 PDF 때문에 지금 PDF가 막히는지 보려고)
            if (Static(rendering) == 1) { if (heldSince == DateTime.MinValue) heldSince = DateTime.Now; }
            else heldSince = DateTime.MinValue;

            object direct = View.Get(preview, "direct");
            string key = View.Get(preview, "key") as string;
            bool waiting = preview.Visible && direct != null && key != null && key.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                && View.Get(direct, "PdfBytes") != null && (uint)View.Get(direct, "PdfPages") == 0 && !(bool)View.Get(preview, "useWindowsThumbnail");
            if (!waiting) { Hide(); return; }

            int g = (int)View.Get(preview, "generation");
            if (g != gen)
            {
                gen = g; tries = 0; exhausted = false; lastNote = null;
                startAt = DateTime.Now; nextAt = startAt.AddMilliseconds(600);   // 칸칸이 스스로 한 번 해 보는 시간을 줌
                Hide();
            }
            if ((bool)View.Get(preview, "pdfBusy")) { Hide(); return; }   // 지금 PDF를 그리는 중(칸칸이 최대 25초 기다림)

            if (testGiveUp) exhausted = true;
            if (exhausted) { Note("PDF 그림을 자동으로 못 만들었어요. 가운데 [다시 시도]를 눌러 보세요."); Show(); return; }
            Note(tries == 0 ? "PDF 첫 쪽 그림을 자동으로 다시 만드는 중이에요… 잠깐만요."
                            : "PDF 첫 쪽 그림을 자동으로 다시 만드는 중이에요… (" + (tries + 1) + "번째, 누르지 않아도 돼요)");
            if (DateTime.Now < nextAt) return;
            if (tries >= MaxTries || (DateTime.Now - startAt).TotalSeconds > MaxSeconds)
            {
                exhausted = true;
                View.Log("PDF 자동 다시 그리기 " + tries + "번 실패: " + Path.GetFileName(key));
                return;
            }
            Retry(false);
        }

        static void Retry(bool byHand)
        {
            if (byHand) { testGiveUp = false; tries = 0; exhausted = false; startAt = DateTime.Now; lastNote = null; Hide(); }
            Unjam(byHand);
            tries++;
            nextAt = DateTime.Now.AddMilliseconds(Math.Min(4000, 500 * tries));
            try { View.Call(preview, "MovePdfPage", (uint)0); }
            catch (Exception e) { View.Log("MovePdfPage: " + (e.InnerException ?? e).Message); }
        }

        // 막힌 그리기 자리 풀기: 칸칸의 그리기는 자리가 하나뿐이라 앞 PDF가 쥐고 있거나, 끝나지 않는 그리기가 쌓이면 다음 PDF가 계속 거절됨
        static void Unjam(bool byHand)
        {
            try
            {
                if (abandoned != null)
                {
                    int max = 2;
                    try { max = (int)View.Get(preview.GetType(), "MaxAbandonedPdf"); } catch { }
                    int n = Static(abandoned);
                    if (n >= max) { abandoned.SetValue(null, 0); View.Log("멈춘 PDF 그리기 " + n + "개를 잊고 다시 그림"); }
                }
                if (rendering != null && Static(rendering) == 1 && heldSince != DateTime.MinValue
                    && (byHand || (DateTime.Now - heldSince).TotalMilliseconds > HoldGiveMs))
                {
                    rendering.SetValue(null, 0);   // 앞 PDF는 뒤에서 마저 끝나게 두고, 지금 PDF를 먼저 그림
                    heldSince = DateTime.MinValue;
                    View.Log("앞 PDF 그리기가 자리를 오래 잡고 있어 지금 PDF를 먼저 그림");
                }
            }
            catch (Exception e) { View.Log("Unjam: " + e.Message); }
        }

        static readonly string[] OldHints = {
            "첫 쪽 그림을 만드는 데 2초가 넘게 걸려 잠깐 멈췄어요. 위의 'PDF 그림 다시 시도'를 눌러 보세요.",
            "첫 쪽 그림을 다시 만들어요. 최대 25초 기다리거나 위의 [다시 시도]를 눌러 보세요." };
        static readonly System.Collections.Generic.List<string> Lines = new System.Collections.Generic.List<string>();

        static void Note(string line)
        {
            if (details == null || line == lastNote) return;
            if (!Lines.Contains(line)) Lines.Add(line);
            object direct = View.Get(preview, "direct");
            string head = (View.Get(direct, "PdfSummary") as string) ?? (View.Get(direct, "Summary") as string) ?? "";
            details.Text = head + "\n" + line;
            lastNote = line;
            // 아래 설명 글의 옛 안내("위의 PDF 그림 다시 시도를 눌러 보세요")도 지금 상태로 바꿈
            try
            {
                var body = View.Get(preview, "text") as Control;
                if (body != null && body.Text != null)
                {
                    string now = body.Text;
                    foreach (string old in OldHints) now = now.Replace(old, line);
                    foreach (string mine in Lines) if (mine != line) now = now.Replace(mine, line);
                    if (now != body.Text) body.Text = now;
                }
            }
            catch { }
        }

        static void Show()
        {
            Place();
            if (!button.Visible) { button.Visible = true; button.BringToFront(); }
        }

        static void Hide() { if (button != null && button.Visible) button.Visible = false; }

        static void Place()
        {
            int top = details != null && details.Visible ? details.Bottom : 0;
            if (bar != null && bar.Visible) top = Math.Max(top, bar.Bottom);
            int bottom = preview.ClientSize.Height;
            foreach (Control c in preview.Controls)
                if (c.Visible && c.Dock == DockStyle.Bottom && c != button) bottom = Math.Min(bottom, c.Top);
            float k = Theme.Dpi;
            var size = new Size((int)Math.Min(preview.ClientSize.Width - 24 * k, 230 * k), (int)(60 * k));
            int y = top + Math.Max(0, (bottom - top - size.Height) / 2);
            var r = new Rectangle((preview.ClientSize.Width - size.Width) / 2, y, size.Width, size.Height);
            if (button.Bounds != r) button.Bounds = r;
        }

        // 큰 [다시 시도] 단추: 굵은 글씨 · 스킨 강조색 바탕 · 손가락 커서
        sealed class BigRetry : Control
        {
            bool hover, down;
            public BigRetry()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
                Cursor = Cursors.Hand;
                Text = "↻  다시 시도";
                Font = Theme.Ui(13f, FontStyle.Bold);
                TabStop = true;
            }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
            protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); base.OnKeyDown(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color back = Parent != null ? Parent.BackColor : Theme.Surface;
                if (Parent != null)   // 단추 뒤에 있는 칸(설명 글 상자 등)의 색으로 모서리를 칠해 네모 테가 안 보이게
                    foreach (Control c in Parent.Controls)
                        if (c != this && c.Visible && c.Bounds.Contains(Left + Width / 2, Top + Height / 2)) { back = c.BackColor; break; }
                g.Clear(back);
                Color accent = Theme.Accent;
                if (hover) accent = Theme.Mix(accent, Color.White, 0.12);
                if (down) accent = Theme.Mix(accent, Color.Black, 0.15);
                float k = Theme.Dpi;
                var r = new RectangleF(1.5f * k, 1.5f * k, Width - 3 * k, Height - 3 * k);
                using (var shadow = Theme.Round(new RectangleF(r.X, r.Y + 2 * k, r.Width, r.Height), 12 * k))
                using (var sb = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillPath(sb, shadow);
                using (var p = Theme.Round(r, 12 * k))
                using (var b = new SolidBrush(accent)) g.FillPath(b, p);
                Color ink = accent.GetBrightness() > 0.62f ? Color.FromArgb(25, 25, 25) : Color.White;
                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (Focused) using (var pen = new Pen(ink, 1.5f * k) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, Rectangle.Round(RectangleF.Inflate(r, -5 * k, -5 * k)));
            }
        }
    }
}
