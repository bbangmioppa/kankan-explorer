// 움직임 효과 B·D (12/17) — 은은하게, 일을 늦추지 않게.
// B 복사·이동 꼬리표: 복사·이동이 잘 끝나면 '3개 복사' 꼬리표(작은 그림 1장)가 도착 폴더로 포물선을 그리며 0.35초 날아가고, 도착 폴더가 한 번 반짝.
// D 선택 띠: 고른 줄 왼쪽 색 띠가 0.1초 자라고, 아래 상태줄 '3개 골랐어요 · 12 MB' 숫자가 굴러 바뀜. 새로 고른 줄만 다시 그림.
// · 켜짐 조건: Fx.Allowed(Windows 애니메이션 끔·고대비·'움직임 효과 모두 끄기'면 움직임 없음) + 여기 설정(B·D 각각 켜기/끄기)
// · 타이머는 FxRun 하나를 같이 쓰고, 움직임이 끝나면 멈춘다(CPU 0%) · 동물·캐릭터 없음 · 색은 지금 스킨 색을 따른다
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace KanKan
{
    internal static class FxBd
    {
        // 설정(session: fxFly · fxBand · fxColor · fxSpeed) — 기본은 켜짐·스킨 강조색·보통
        internal static bool FlyOn = true, BandOn = true;
        internal static int ColorChoice = 0;     // 0 강조색 · 1 표시색 · 2 글자색(모두 지금 스킨 색에서 가져옴)
        internal static int SpeedChoice = 1;     // 0 느리게 · 1 보통 · 2 빠르게

        internal const int FlyMs = 350, FlashMs = 250, BandMs = 100, RollMs = 150;

        internal static readonly string[] ColorNames = { "강조색", "표시색", "글자색" };
        internal static readonly string[] SpeedNames = { "느리게", "보통", "빠르게" };

        internal const string FlyTip =
            "언제: 파일을 끌어 놓거나 붙여넣거나 옆 칸으로 보낸 뒤, 어디로 갔는지 놓치기 쉬울 때\n" +
            "어떻게: 복사·이동이 잘 끝나면 '3개 복사' 꼬리표가 도착 폴더로 날아가고 그 폴더가 한 번 반짝여요(0.35초). 실패·취소에는 안 떠요.\n" +
            "끄려면 이 스위치를 끄고 [저장]. Windows 애니메이션을 끄면 저절로 멈춰요.";
        internal const string BandTip =
            "언제: 여러 파일을 고를 때 몇 개·몇 MB를 골랐는지 한눈에 보고 싶을 때\n" +
            "어떻게: 고른 줄 왼쪽에 색 띠가 0.1초 자라고, 아래 상태줄 '3개 골랐어요 · 12 MB' 숫자가 굴러 바뀌어요. 새로 고른 줄만 다시 그려서 가벼워요.\n" +
            "끄려면 이 스위치를 끄고 [저장]. 한꺼번에 많이 고르면(Ctrl+A) 움직임 없이 바로 보여요.";

        // 빠르게=0.6배 · 느리게=1.6배(걸리는 시간)
        internal static double Scale { get { return SpeedChoice == 0 ? 1.6 : SpeedChoice == 2 ? 0.6 : 1.0; } }

        // 지금 스킨 색을 따라간다(스킨을 바꾸면 다음 효과부터 바뀐 색)
        internal static Color Accent()
        {
            switch (ColorChoice)
            {
                case 1: return ExplorerTheme.Mark;
                case 2: return Fx.Blend(ExplorerTheme.Surface, ExplorerTheme.Text, .55);
                default: return ExplorerTheme.Accent(0);
            }
        }

        internal static Color InkOn(Color back)
        {
            Color dark = Color.FromArgb(25, 33, 43);
            return ExplorerTheme.Contrast(Color.White, back) >= ExplorerTheme.Contrast(dark, back) ? Color.White : dark;
        }

        // 복사·이동이 잘 끝났을 때(화면 스레드) — 받는 쪽이 없으면 아무 일 없음. 효과가 일을 막거나 망가뜨리지 않게 예외는 삼킨다.
        internal static event Action<IWin32Window, bool, int, string> Transfer;
        internal static void RaiseTransfer(IWin32Window owner, bool move, int count, string target)
        {
            try { if (Transfer != null) Transfer(owner, move, count, target); }
            catch (Exception ex) { Program.Log("꼬리표: " + ex.Message); }
        }

        // 끌기를 시작한 자리(화면 좌표). 끌어 놓기로 한 복사·이동의 꼬리표가 여기서 떠난다.
        private static Point dragFrom;
        private static DateTime dragFromAt = DateTime.MinValue;
        internal static void NoteDragStart(Point screen) { dragFrom = screen; dragFromAt = DateTime.UtcNow; }
        internal static bool TakeDragFrom(out Point screen)
        {
            screen = dragFrom;
            bool fresh = (DateTime.UtcNow - dragFromAt).TotalSeconds < 120;
            dragFromAt = DateTime.MinValue;
            return fresh;
        }

        // 숫자 글(용량)
        internal static string SizeText(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString(kb < 10 ? "0.#" : "0") + " KB";
            double mb = kb / 1024;
            if (mb < 1024) return mb.ToString(mb < 10 ? "0.#" : "0") + " MB";
            double gb = mb / 1024;
            if (gb < 1024) return gb.ToString(gb < 10 ? "0.#" : "0") + " GB";
            return (gb / 1024).ToString("0.#") + " TB";
        }

        // 설정 저장·읽기
        internal static void Save(List<string> lines)
        {
            lines.Add("fxFly=" + (FlyOn ? "1" : "0"));
            lines.Add("fxBand=" + (BandOn ? "1" : "0"));
            lines.Add("fxColor=" + ColorChoice);
            lines.Add("fxSpeed=" + SpeedChoice);
        }

        internal static void Load(Dictionary<string, string> kv)
        {
            string v;
            if (kv.TryGetValue("fxFly", out v)) FlyOn = v != "0";
            if (kv.TryGetValue("fxBand", out v)) BandOn = v != "0";
            int n;
            if (kv.TryGetValue("fxColor", out v) && Int32.TryParse(v, out n) && n >= 0 && n < ColorNames.Length) ColorChoice = n;
            if (kv.TryGetValue("fxSpeed", out v) && Int32.TryParse(v, out n) && n >= 0 && n < SpeedNames.Length) SpeedChoice = n;
        }
    }

    // B: 꼬리표가 날아가는 그림 한 장(창 안에 얹는 작은 컨트롤 하나를 계속 재사용).
    // 1단계(0.35초) 포물선 비행 → 2단계(0.25초) 도착 폴더 테두리 한 번 반짝(가운데가 빈 테두리 모양이라 아래 목록이 그대로 보임).
    internal sealed class FxFlyLayer : Control
    {
        private readonly FxRun run = new FxRun();
        private string text = "";
        private Point from;
        private Rectangle target;
        private Size tagSize;
        private double flyMs, flashMs;
        private int stage;              // 0 = 날아가는 중 · 1 = 반짝이는 중
        private int thick;
        private Color fill, ink, edge;
        private float arc;
        internal int Plays;             // 점검용
        internal bool Playing { get { return run.Running; } }
        internal int Stage { get { return stage; } }
        internal Rectangle Target { get { return target; } }
        internal string TagText { get { return text; } }
        internal Color TagColor { get { return fill; } }

        internal FxFlyLayer()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false; Visible = false; Enabled = false;
            AccessibleRole = AccessibleRole.None;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = (IntPtr)(-1); return; }   // WM_NCHITTEST → 클릭이 아래 칸으로 지나감
            base.WndProc(ref m);
        }

        private float Unit { get { return Math.Max(1f, DeviceDpi / 96f) * Math.Max(1f, ExplorerTheme.Zoom); } }
        private Font TagFont { get { return ExplorerTheme.UiFont(9.5f, FontStyle.Bold); } }

        // start·end 는 부모(창) 안 좌표. 이미 날고 있으면 그것을 접고 새로 시작.
        internal void Play(string message, Point start, Rectangle end)
        {
            if (Parent == null || String.IsNullOrEmpty(message) || end.Width < 2 || end.Height < 2) return;
            run.Stop();
            Plays++;
            text = message; from = start; target = end;
            float u = Unit;
            Size t = TextRenderer.MeasureText(message, TagFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            tagSize = new Size(t.Width + (int)(22 * u), t.Height + (int)(10 * u));
            fill = FxBd.Accent(); ink = FxBd.InkOn(fill);
            edge = fill;
            double d = Math.Sqrt(Math.Pow(end.Left + end.Width / 2.0 - start.X, 2) + Math.Pow(end.Top + end.Height / 2.0 - start.Y, 2));
            arc = (float)Math.Min(110 * u, Math.Max(24 * u, d * 0.28));   // 멀수록 높이 떴다 내려옴
            flyMs = FxBd.FlyMs * FxBd.Scale; flashMs = FxBd.FlashMs * FxBd.Scale;
            stage = 0; thick = 0;
            BringToFront();
            Visible = true;
            SetTagShape();
            run.Start(Parent, flyMs + flashMs, Frame, Hide);
        }

        private void Hide()
        {
            run.Stop();
            Visible = false;
            Region old = Region;
            Region = null;
            if (old != null) old.Dispose();
        }

        internal void Cancel() { Hide(); }

        private void SetTagShape()
        {
            Region old = Region;
            using (var path = RoundPath(new Rectangle(0, 0, tagSize.Width, tagSize.Height), Math.Max(4, tagSize.Height / 3)))
                Region = new Region(path);
            if (old != null) old.Dispose();
        }

        private static GraphicsPath RoundPath(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Max(1, radius * 2);
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void Frame(double k)
        {
            if (Parent == null) return;
            double ms = k * (flyMs + flashMs);
            if (ms < flyMs)
            {
                if (stage != 0) { stage = 0; SetTagShape(); }
                double t = ms / flyMs, e = Fx.Ease(t);
                double cx = Fx.Lerp(from.X, target.Left + target.Width / 2.0, e);
                double cy = Fx.Lerp(from.Y, target.Top + target.Height / 2.0, e) - arc * 4 * t * (1 - t);   // 포물선
                Rectangle next = new Rectangle((int)Math.Round(cx - tagSize.Width / 2.0), (int)Math.Round(cy - tagSize.Height / 2.0), tagSize.Width, tagSize.Height);
                if (Bounds != next) Bounds = next;
                Invalidate();
                return;
            }
            double q = Math.Min(1, (ms - flyMs) / flashMs);
            int want = Math.Max(1, (int)Math.Round(Fx.Lerp(3 * Unit, 1, Fx.Ease(q))));
            if (stage != 1 || want != thick)
            {
                stage = 1; thick = want;
                Rectangle outer = Rectangle.Inflate(target, 1, 1);
                Bounds = outer;
                Region old = Region;
                using (var path = new GraphicsPath(FillMode.Alternate))
                {
                    path.AddRectangle(new Rectangle(0, 0, outer.Width, outer.Height));
                    Rectangle inner = new Rectangle(thick, thick, outer.Width - 2 * thick, outer.Height - 2 * thick);
                    if (inner.Width > 0 && inner.Height > 0) path.AddRectangle(inner);
                    Region = new Region(path);
                }
                if (old != null) old.Dispose();
            }
            edge = Fx.Blend(fill, ExplorerTheme.Surface, Fx.Ease(q));   // 반짝이다 배경색으로 사라짐
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (stage == 1) { g.Clear(edge); return; }
            g.Clear(fill);
            using (var pen = new Pen(Fx.Blend(fill, Color.Black, .25)))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(g, text, TagFont, new Rectangle(0, 0, Width, Height), ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { run.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // D: 아래 상태줄 '3개 골랐어요 · 12 MB' — 숫자 조각(개수·용량)만 위로 굴러 바뀐다. 움직임이 꺼져 있으면 글만 바로 바뀜.
    internal sealed class FxRollLabel : ToolStripStatusLabel
    {
        private string[] now = new string[5], old = new string[5];   // 앞글 · 개수 · 가운데글 · 용량 · 뒷글
        private double p = 1;
        private readonly FxRun run = new FxRun();
        internal int Rolls;                                           // 점검용: 굴린 횟수
        internal bool Rolling { get { return run.Running; } }
        internal double Progress { get { return p; } }

        internal FxRollLabel()
        {
            for (int i = 0; i < 5; i++) now[i] = old[i] = "";
        }

        internal void Hide()
        {
            run.Stop(); p = 1;
            Visible = false;
            for (int i = 0; i < 5; i++) now[i] = old[i] = "";
            Text = "";
        }

        // pieces: 앞글 · 개수 · 가운데글 · 용량 · 뒷글(5개)
        internal void SetPieces(string[] pieces, bool animate)
        {
            bool same = true;
            for (int i = 0; i < 5; i++) if (now[i] != pieces[i]) same = false;
            if (same && Visible) return;
            bool wasShown = Visible;
            old = now; now = (string[])pieces.Clone();
            Text = String.Concat(now);
            Visible = true;
            bool rolls = old[1] != now[1] || old[3] != now[3];
            if (animate && wasShown && rolls && Owner != null)
            {
                Rolls++;
                run.Start(Owner, FxBd.RollMs * FxBd.Scale, k => { p = k; Invalidate(); }, delegate { p = 1; Invalidate(); });
            }
            else { run.Stop(); p = 1; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (p >= 1 || !run.Running) { base.OnPaint(e); return; }
            Graphics g = e.Graphics;
            Rectangle rc = ContentRectangle;
            double ease = Fx.Ease(p);
            const TextFormatFlags F = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            Color ink = ForeColor;
            var state = g.Save();
            try
            {
                g.SetClip(rc, CombineMode.Intersect);
                int x = rc.Left;
                for (int i = 0; i < 5; i++)
                {
                    int w = TextRenderer.MeasureText(g, now[i], Font, new Size(Int32.MaxValue, 0), F).Width;
                    bool roll = (i == 1 || i == 3) && old[i] != now[i];
                    if (roll)
                    {
                        int h = rc.Height;
                        int ow = TextRenderer.MeasureText(g, old[i], Font, new Size(Int32.MaxValue, 0), F).Width;
                        TextRenderer.DrawText(g, old[i], Font, new Rectangle(x, rc.Top - (int)Math.Round(h * ease), Math.Max(w, ow) + 4, h), Fx.Blend(ink, ExplorerTheme.Toolbar, ease), F);
                        TextRenderer.DrawText(g, now[i], Font, new Rectangle(x, rc.Top + (int)Math.Round(h * (1 - ease)), w + 4, h), Fx.Blend(ExplorerTheme.Toolbar, ink, ease), F);
                    }
                    else if (now[i].Length > 0)
                        TextRenderer.DrawText(g, now[i], Font, new Rectangle(x, rc.Top, w + 4, rc.Height), ink, F);
                    x += w;
                }
            }
            finally { g.Restore(state); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) run.Dispose();
            base.Dispose(disposing);
        }
    }

    // 창 쪽: 꼬리표 층 하나 · 상태줄 '골랐어요' 칸 하나
    public partial class MainForm
    {
        private FxFlyLayer flyLayer;
        private readonly FxRollLabel selInfo = new FxRollLabel { Visible = false };

        private void InitFxBd()
        {
            FxBd.Transfer += OnFxTransfer;
        }

        private void ReleaseFxBd()
        {
            FxBd.Transfer -= OnFxTransfer;
            if (flyLayer != null) { flyLayer.Dispose(); flyLayer = null; }
        }

        internal FxFlyLayer TestFly { get { return flyLayer; } }
        internal FxRollLabel TestSelInfo { get { return selInfo; } }

        // 상태줄에 '골랐어요' 칸을 달아 둔다(받은 곳 칸 왼쪽)
        private void InitSelectionInfo(StatusStrip strip)
        {
            selInfo.Padding = new Padding(8, 3, 8, 3);
            selInfo.ToolTipText = L.T("지금 칸에서 고른 파일의 개수와 크기예요(폴더 안 용량은 세지 않아요)\n한꺼번에 옮기거나 복사할 양을 가늠할 때 써요");
            int at = strip.Items.IndexOf(origin);
            if (at < 0) strip.Items.Add(selInfo); else strip.Items.Insert(at, selInfo);
        }

        // 고른 것이 바뀌고 잠깐 뒤(받은 곳 칸과 같은 타이밍) 한 번
        private void UpdateSelectionInfo()
        {
            if (selInfo.IsDisposed) return;
            if (!FxBd.BandOn) { selInfo.Hide(); return; }
            BrowserHost cur = Active == null ? null : Active.Current;
            int n; long bytes; bool sized;
            if (cur == null || !cur.SelectionSummary(out n, out bytes, out sized) || n <= 0) { selInfo.Hide(); return; }
            selInfo.ForeColor = ExplorerTheme.SubInk(ExplorerTheme.Toolbar);
            string text = sized ? L.F("{0}개 골랐어요 · {1}", "\u0001", "\u0002") : L.F("{0}개 골랐어요", "\u0001", "\u0002");
            int a = text.IndexOf('\u0001'), b = text.IndexOf('\u0002');
            string[] pieces = new string[] { "", n.ToString("N0"), "", sized ? FxBd.SizeText(bytes) : "", "" };
            if (a < 0) { pieces[0] = text; pieces[1] = ""; pieces[3] = ""; }   // 사전 글이 틀어졌으면 글만
            else if (b > a) { pieces[0] = text.Substring(0, a); pieces[2] = text.Substring(a + 1, b - a - 1); pieces[4] = text.Substring(b + 1); }
            else { pieces[0] = text.Substring(0, a); pieces[2] = text.Substring(a + 1); pieces[3] = ""; }
            selInfo.SetPieces(pieces, FxBd.BandOn && Fx.Allowed);
        }

        // 복사·이동이 잘 끝남 → 도착 폴더로 꼬리표
        private void OnFxTransfer(IWin32Window owner, bool move, int count, string target)
        {
            if (IsDisposed || !IsHandleCreated || owner == null || owner.Handle != Handle) return;
            if (InvokeRequired) { try { BeginInvoke((MethodInvoker)delegate { OnFxTransfer(owner, move, count, target); }); } catch (InvalidOperationException) { } return; }
            if (!FxBd.FlyOn || !Fx.Allowed || !Visible || WindowState == FormWindowState.Minimized || count <= 0 || String.IsNullOrEmpty(target)) return;
            Rectangle screenRect;
            if (!FindFxTarget(target, out screenRect)) return;
            Rectangle end = RectangleToClient(screenRect);
            Rectangle me = ClientRectangle;
            end.Intersect(me);
            if (end.Width < 2 || end.Height < 2) return;
            Point startScreen;
            if (!FxBd.TakeDragFrom(out startScreen)) startScreen = Cursor.Position;
            Point start = PointToClient(startScreen);
            Point center = new Point(end.Left + end.Width / 2, end.Top + end.Height / 2);
            if (!me.Contains(start) || Math.Abs(start.X - center.X) + Math.Abs(start.Y - center.Y) < 60)
                start = new Point(Math.Max(me.Left, center.X - 150), Math.Max(me.Top, center.Y - 70));   // 출발점을 모를 때: 도착 쪽 위 왼쪽에서
            if (flyLayer == null) { flyLayer = new FxFlyLayer(); Controls.Add(flyLayer); }
            flyLayer.Play(L.F(move ? "{0}개 이동" : "{0}개 복사", count), start, end);
        }

        // 도착 폴더가 화면에 있는 칸(없으면 줄)을 찾는다. 화면 좌표로 돌려줌.
        private bool FindFxTarget(string target, out Rectangle screen)
        {
            screen = Rectangle.Empty;
            string want = target.TrimEnd('\\', '/');
            for (int i = 0; i < PaneCount; i++)
            {
                Pane p = panes[i];
                if (p == null || !p.Visible || p.Current == null || !p.Current.Visible) continue;
                if (String.Equals((p.CurrentPath ?? "").TrimEnd('\\', '/'), want, StringComparison.OrdinalIgnoreCase))
                { screen = p.Current.RectangleToScreen(p.Current.ClientRectangle); return true; }
            }
            for (int i = 0; i < PaneCount; i++)
            {
                Pane p = panes[i];
                if (p == null || !p.Visible || p.Current == null || !p.Current.Visible) continue;
                if (p.Current.FxFolderRowRect(want, out screen)) return true;
            }
            return false;
        }
    }

    public partial class BrowserHost
    {
        internal bool FxFolderRowRect(string folder, out Rectangle screen)
        {
            screen = Rectangle.Empty;
            return RowsVisible && fileRows.FxFolderRowRect(folder, out screen);
        }

        internal bool SelectionSummary(out int count, out long bytes, out bool sized)
        {
            count = 0; bytes = 0; sized = false;
            return RowsVisible && fileRows.SelectionSummary(out count, out bytes, out sized);
        }
    }

    internal sealed partial class FileRows
    {
        // ── B: 도착 폴더 줄의 화면 자리(칸 안에서 보이는 줄만) ──
        internal bool FxFolderRowRect(string folder, out Rectangle screen)
        {
            screen = Rectangle.Empty;
            if (!Visible || list == null || !list.IsHandleCreated) return false;
            foreach (ListViewItem item in list.Items)
            {
                string path = item.Tag as string;
                if (path == null || !String.Equals(path.TrimEnd('\\', '/'), folder, StringComparison.OrdinalIgnoreCase)) continue;
                Rectangle r = item.Bounds;
                r.Intersect(list.ClientRectangle);
                if (r.Width < 2 || r.Height < 2) return false;   // 스크롤로 안 보이는 줄 → 칸 전체로 대신
                screen = list.RectangleToScreen(r);
                return true;
            }
            return false;
        }

        // 끌기를 시작한 자리: 고른 줄 가운데(없으면 마우스)
        private void FxNoteDragStart()
        {
            Point at = Cursor.Position;
            try
            {
                if (list.SelectedItems.Count > 0)
                {
                    Rectangle r = list.SelectedItems[0].Bounds;
                    r.Intersect(list.ClientRectangle);
                    if (r.Width > 1 && r.Height > 1) at = list.RectangleToScreen(new Rectangle(r.Left + Math.Min(60, r.Width / 2), r.Top + r.Height / 2, 1, 1)).Location;
                }
            }
            catch (InvalidOperationException) { }
            FxBd.NoteDragStart(at);
        }

        // ── D: 고른 줄 왼쪽 띠 · 상태줄 개수·용량 ──
        private readonly Dictionary<ListViewItem, long> bandBorn = new Dictionary<ListViewItem, long>();
        private readonly Stopwatch bandClock = Stopwatch.StartNew();
        private readonly FxRun bandRun = new FxRun();
        private long bandBurstAt;
        private int bandBurst;
        internal int BandStarts, BandRedraws;     // 점검용: 새로 고른 줄이 자라기 시작한 횟수 · 줄 다시 그린 횟수
        internal bool BandAnimating { get { return bandRun.Running; } }
        internal int BandPending { get { return bandBorn.Count; } }

        private void InitFxBand()
        {
            list.ItemSelectionChanged += delegate(object s, ListViewItemSelectionChangedEventArgs e)
            {
                if (e.IsSelected) BandAdd(e.Item); else bandBorn.Remove(e.Item);
            };
        }

        private void BandAdd(ListViewItem item)
        {
            if (!FxBd.BandOn || !Fx.Allowed || fillRows != null || Fx.Hidden(list) || item.Index < 0) return;
            long now = bandClock.ElapsedMilliseconds;
            if (now - bandBurstAt > 60) bandBurst = 0;
            bandBurstAt = now;
            if (++bandBurst > 6) { BandCancel(); return; }       // Ctrl+A처럼 한꺼번에 많이 고르면 움직임 없이 띠만
            bandBorn[item] = now;
            BandStarts++;
            bandRun.Start(list, FxBd.BandMs * FxBd.Scale, BandFrame, BandDone);
        }

        private void BandCancel()
        {
            bandRun.Stop();
            if (bandBorn.Count == 0) return;
            ListViewItem[] was = new ListViewItem[bandBorn.Count];
            bandBorn.Keys.CopyTo(was, 0);
            bandBorn.Clear();
            BandRedraw(was);
        }

        private void BandFrame(double k)
        {
            if (bandBorn.Count == 0) return;
            ListViewItem[] items = new ListViewItem[bandBorn.Count];
            bandBorn.Keys.CopyTo(items, 0);
            BandRedraw(items);
        }

        private void BandDone()
        {
            ListViewItem[] items = new ListViewItem[bandBorn.Count];
            bandBorn.Keys.CopyTo(items, 0);
            bandBorn.Clear();
            BandRedraw(items);
        }

        // 새로 고른 줄만 다시 그린다(목록 전체 다시 그리기 아님)
        private void BandRedraw(ListViewItem[] items)
        {
            foreach (ListViewItem item in items)
            {
                int i = item.Index;
                if (i < 0 || item.ListView != list) continue;
                BandRedraws++;
                list.RedrawItems(i, i, true);
            }
        }

        // 0 = 막 골랐음 · 1 = 다 자람
        private double BandGrow(ListViewItem item)
        {
            long born;
            if (!bandBorn.TryGetValue(item, out born)) return 1;
            double ms = bandClock.ElapsedMilliseconds - born;
            return Fx.Ease(ms / (FxBd.BandMs * FxBd.Scale));
        }

        private void DrawSelectBand(Graphics g, ListViewItem item, Rectangle bounds)
        {
            if (!FxBd.BandOn) return;
            double grow = BandGrow(item);
            int full = Math.Max(2, bounds.Height - 6);
            int h = Math.Max(2, (int)Math.Round(full * grow));
            using (var brush = new SolidBrush(FxBd.Accent()))
                g.FillRectangle(brush, bounds.Left + 1, bounds.Top + (bounds.Height - h) / 2, 4, h);
        }

        // 고른 개수 · 파일 크기 합(폴더 안 용량은 세지 않음). 너무 많이 골랐으면 크기는 생략.
        internal bool SelectionSummary(out int count, out long bytes, out bool sized)
        {
            count = list.SelectedIndices.Count; bytes = 0; sized = false;
            if (count == 0 || count > 5000) return count > 0;
            foreach (ListViewItem item in list.SelectedItems)
            {
                var row = item as FileRow;
                var file = row == null ? null : row.Entry as FileInfo;
                if (file == null) continue;
                try { bytes += file.Length; sized = true; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return true;
        }
    }
}
