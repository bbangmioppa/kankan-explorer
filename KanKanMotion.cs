// 움직임 효과 모음 — 은은하게, 일을 늦추지 않게.
// · 켜짐 조건 한 곳: Fx.Allowed = Windows '애니메이션 효과'(메뉴·0x1042 둘 다) + 고대비 아님 + 설정 '움직임 효과 끄기' 아님
// · 타이머는 움직이는 동안만 돈다(끝나면 멈춤) · 창이 작아졌거나 안 보이면 끝 모양으로 바로 · 시간은 Stopwatch 로 잰다
// · 파일 작업·목록 읽기와 아무 상관 없음: 일이 다 끝난 뒤 알림만 받아 그린다
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKan
{
    internal static class Fx
    {
        // 설정 '움직임 효과 모두 끄기'(session: motionFxOff)
        internal static bool Off;

        // 효과마다 '언제 쓰는지'(설정 › 모양 · 도움말 F1 '움직임 효과'가 같은 글을 씀)
        internal const string Guide =
            "움직임 효과는 모두 은은하고 0.4초 안에 끝나요. 일(복사·이동·목록 읽기)은 조금도 늦추지 않아요.\n" +
            "· 탭 줄: 탭을 바꾸면 밑줄이 고무줄처럼 늘었다 줄어요 → 어느 탭으로 갔는지 놓치지 않을 때\n" +
            "· 지금 칸: 칸을 바꾸면 그 칸 테두리가 스르르 진해져요 → 어느 칸을 쓰는지 놓치지 않을 때\n" +
            "· 끝 알림: 복사·이동·이름 바꾸기가 끝나면 오른쪽 아래에 '✓ 3개 이름 바꿈'이 잠깐 떠요 → 잘 끝났는지 볼 때(실패·취소에는 안 떠요)\n" +
            "· 오늘 판: 디스크 숫자와 막대가 차올라요 → 남은 자리를 한눈에 볼 때\n" +
            "· 카드: 오늘 판 즐겨찾기 칩이 살짝 떠오르고 눌려요 → 누를 수 있는 곳을 알릴 때\n" +
            "· 거르기: 태그로 거르면 목록이 부드럽게 나타나요 → 바뀐 걸 알아챌 때\n" +
            "· 자석 테두리: 파일을 끌어 폴더 줄 위로 가면 테두리가 미끄러져 와 붙어요 → 어느 폴더에 놓일지 놓치지 않을 때\n" +
            "· 이름 캡슐: F2로 이름을 고치면 이름 칸이 알약 모양으로 감싸여요 → 지금 고치는 칸을 찾을 때\n" +
            "Windows '애니메이션 효과'를 끄면 저절로 멈추고, 고대비에서도 멈춰요.";
        // 첫 실행 움직임 안내를 이미 보여 줬나(session: fxIntro)
        internal static bool IntroSeen;
        internal static bool? TestAllow;          // 점검용(평소엔 null)
        internal static int Ticks;                // 점검용: 움직임 타이머가 깨어난 횟수
        private static int checkedAt; private static bool system = true;

        // Windows 가 움직임을 허락하나(메뉴 애니메이션 · 클라이언트 영역 애니메이션 · 고대비). 0.15초마다만 다시 읽는다.
        internal static bool SystemAllows
        {
            get
            {
                int now = Environment.TickCount;
                if (unchecked(now - checkedAt) > 150 || checkedAt == 0)
                {
                    checkedAt = now == 0 ? 1 : now;
                    system = SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast && !Motion.Reduced;
                }
                return system;
            }
        }

        internal static bool Allowed
        {
            get
            {
                if (TestAllow.HasValue) return TestAllow.Value;
                return !Off && SystemAllows;
            }
        }

        // 점검용: 캐시를 버리고 바로 다시 읽게
        internal static void Recheck() { checkedAt = 0; }

        // C안 곡선 하나: 처음 빠르게 · 끝에서 부드럽게 1-(1-t)^3 (척척과 같음)
        internal static double Ease(double x)
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            double u = 1 - x;
            return 1 - u * u * u;
        }
        internal static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        internal static Color Blend(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // 이 컨트롤이 지금 안 보이거나 창이 작아졌나 → 움직임을 멈추고 끝 모양으로
        internal static bool Hidden(Control c)
        {
            if (c == null || c.IsDisposed || !c.IsHandleCreated || !c.Visible) return true;
            Form f = c.FindForm();
            return f == null || !f.Visible || f.WindowState == FormWindowState.Minimized;
        }

        internal static bool HighlightHidden(Control c)
        {
            if (Hidden(c)) return true;
            Rectangle bounds = c.RectangleToScreen(c.ClientRectangle);
            return !Screen.FromRectangle(bounds).Bounds.IntersectsWith(bounds);
        }

        // 일이 끝난 뒤 알림(복사·이동·이름 바꾸기). 받는 쪽이 없으면 아무 일도 없음. 알림이 일을 막거나 망가뜨리지 않게 예외는 삼킨다.
        internal static event Action<string> Notified;
        internal static void Notify(string text)
        {
            try { if (Notified != null) Notified(text); }
            catch (Exception ex) { Program.Log("알림: " + ex.Message); }
        }
    }

    // 한 번 돌고 멈추는 움직임 하나. 모든 움직임이 시계 하나(24ms)를 같이 쓰고, 아무것도 안 움직이면 시계를 없앤다.
    internal sealed class FxRun : IDisposable
    {
        private static Timer shared;
        private static readonly List<FxRun> live = new List<FxRun>();
        private readonly Stopwatch clock = new Stopwatch();
        private Control owner;
        private double duration;
        private Action<double> frame;     // 0~1 진행(곡선 적용 전)
        private Action done;
        private Func<Control, bool> isHidden;
        private bool running;

        internal bool Running { get { return running; } }
        internal static bool ClockOn { get { return shared != null; } }   // 점검용

        // 움직임을 시작한다. 안 움직여도 되는 때(끄기·작게 줄임)는 바로 끝 모양으로 frame(1) → done 을 부른다.
        internal void Start(Control host, double ms, Action<double> onFrame, Action onDone = null,
            Func<Control, bool> hidden = null)
        {
            Stop();
            owner = host; duration = Math.Max(1, ms); frame = onFrame; done = onDone;
            isHidden = hidden ?? Fx.Hidden;
            if (!Fx.Allowed || isHidden(host)) { Finish(); return; }
            frame(0);
            clock.Restart();
            running = true;
            live.Add(this);
            if (shared == null)
            {
                shared = new Timer { Interval = 24 };
                shared.Tick += delegate { Fx.Ticks++; foreach (var one in live.ToArray()) if (one.running) one.Tick(); };
                shared.Start();
            }
        }

        // 움직임을 멈추고 끝 모양으로 두지 않는다(그 자리에서 멈춤)
        internal void Stop()
        {
            running = false; clock.Stop();
            live.Remove(this);
            if (live.Count == 0 && shared != null) { shared.Stop(); shared.Dispose(); shared = null; }
        }

        private void Tick()
        {
            double ms = clock.Elapsed.TotalMilliseconds;
            if (!Fx.Allowed || ms >= duration || isHidden(owner)) { Finish(); return; }
            frame(ms / duration);
        }

        private void Finish()
        {
            Stop();
            Action<double> f = frame; Action d = done;
            frame = null; done = null;
            if (f != null) f(1);
            if (d != null) d();
        }

        public void Dispose() { Stop(); }
    }

    // 저장·복사·이동·이름 바꾸기 끝 알림: 창 아래 오른쪽에 '✓ 3개 이름 바꿈'. 새 창·소리·포커스 없음(창 안 그림 한 장).
    // 들어옴 0.2초 · 머묾 2.5초 · 나감 0.15초. 움직임이 꺼져 있으면 그냥 나타났다 사라진다.
    internal sealed class FxToast : Control
    {
        internal const int InMs = 200, HoldMs = 2500, OutMs = 150;
        private readonly FxRun run = new FxRun();
        private readonly Timer hold = new Timer();
        private string text = "";
        private double p;                 // 0 = 숨음 · 1 = 다 나옴
        private double from;
        private bool leaving;
        private int fullHeight, fullWidth;
        internal int Shows;               // 점검용

        internal FxToast()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false; Visible = false; Enabled = false;
            AccessibleName = L.T("알림");
            AccessibleRole = AccessibleRole.Alert;
            hold.Tick += delegate { hold.Stop(); Dismiss(); };
        }

        internal string ToastText { get { return text; } }
        internal bool Showing { get { return Visible && p > 0; } }
        internal bool Animating { get { return run.Running; } }
        internal bool Holding { get { return hold.Enabled; } }
        internal double Progress { get { return p; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = (IntPtr)(-1); return; }   // WM_NCHITTEST → 클릭이 아래 칸으로 지나감
            base.WndProc(ref m);
        }

        private float Unit
        {
            get { return Math.Max(1f, DeviceDpi / 96f) * Math.Max(1f, ExplorerTheme.Zoom); }
        }

        private Font ToastFont { get { return ExplorerTheme.UiFont(10f, FontStyle.Bold); } }

        internal void Show(string message, int holdMs = HoldMs)
        {
            if (Parent == null || String.IsNullOrEmpty(message)) return;
            Shows++;
            text = message;
            hold.Interval = Math.Max(500, holdMs);
            float u = Unit;
            Size t = TextRenderer.MeasureText(message, ToastFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int maxWidth = Math.Max(160, Parent.ClientSize.Width - (int)(40 * u));
            fullWidth = Math.Min(maxWidth, t.Width + (int)(40 * u));
            fullHeight = t.Height + (int)(18 * u);
            bool wasShowing = Visible && p > 0;
            hold.Stop();
            leaving = false;
            if (!Fx.Allowed || Fx.Hidden(this.Parent) )
            {
                run.Stop(); p = 1; Place(); Visible = true; BringToFront(); Invalidate();
                hold.Start();
                return;
            }
            Visible = true; BringToFront();
            if (wasShowing && p >= 1) { run.Stop(); Place(); Invalidate(); hold.Start(); return; }   // 이미 떠 있으면 글만 바꾸고 머묾 다시 시작(막 시작한 '나감'은 멈춤)
            from = p;
            Place();
            run.Start(Parent, InMs * (1 - from), k => { p = Fx.Lerp(from, 1, Fx.Ease(k)); Place(); Invalidate(); }, delegate { p = 1; Place(); Invalidate(); hold.Start(); });
        }

        private void Dismiss()
        {
            leaving = true;
            if (!Fx.Allowed || Fx.Hidden(this)) { End(); return; }
            from = p;
            run.Start(this, OutMs * Math.Max(0.2, from), t => { p = Fx.Lerp(from, 0, Fx.Ease(t)); Place(); Invalidate(); }, delegate { End(); });
        }

        private void End()
        {
            run.Stop(); hold.Stop();
            p = 0; leaving = false;
            Visible = false;
        }

        // 지금 보이는 모양: 아래 줄 위에 얹히고, 나올수록 위로 자란다(아래 끝 고정)
        internal void Place()
        {
            Control parent = Parent;
            if (parent == null) return;
            int right = parent.ClientSize.Width, bottom = parent.ClientSize.Height;
            foreach (Control c in parent.Controls)
            {
                if (c == this || !c.Visible) continue;
                if (c.Dock == DockStyle.Bottom) bottom = Math.Min(bottom, c.Top);
                else if (c.Dock == DockStyle.Right) right = Math.Min(right, c.Left);
            }
            int gap = (int)(14 * Unit);
            int height = Math.Max(1, (int)Math.Round(fullHeight * p));
            Rectangle next = new Rectangle(right - fullWidth - (int)(18 * Unit), bottom - gap - height, fullWidth, height);
            if (Bounds != next) Bounds = next;
        }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = ExplorerTheme.Toolbar, ink = ExplorerTheme.Text, line = ExplorerTheme.Divider, accent = ExplorerTheme.Accent(0);
            Color card = SkinPalette.Mix(back, ink, ExplorerTheme.Surface.GetBrightness() < .45f ? .10 : .04);
            g.Clear(card);
            double fade = p;                                           // 나올수록 글이 또렷해짐(들어옴 · 나감 둘 다)
            int w = Width, top = Height - fullHeight;                   // 아래 끝 기준으로 그림 → 자라는 동안 글이 밀려 올라옴
            Rectangle body = new Rectangle(0, top, w, fullHeight);
            using (var pen = new Pen(Fx.Blend(card, line, fade))) g.DrawRectangle(pen, 0, 0, w - 1, Height - 1);
            using (var stripe = new SolidBrush(Fx.Blend(card, accent, fade))) g.FillRectangle(stripe, 0, 0, Math.Max(2, (int)(3 * Unit)), Height);
            TextRenderer.DrawText(g, text, ToastFont, new Rectangle(body.Left + (int)(16 * Unit), body.Top, body.Width - (int)(24 * Unit), body.Height),
                    Fx.Blend(card, ink, fade), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { run.Dispose(); hold.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // 걸러 낸 목록이 나타날 때 한 번(0.2초) 흐릿하다 또렷해진다: 그리기가 끝난 목록을 그림 한 장으로 떠서 위에 덮고 서서히 걷는다.
    // 마우스는 그대로 아래 목록으로 지나가고, 목록 읽기·거르기는 이미 끝난 뒤라 전혀 늦추지 않는다.
    internal sealed class FxFade : Control
    {
        internal const int Ms = 200;
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        private readonly FxRun run = new FxRun();
        private Bitmap shot;
        private Color backdrop;
        private double progress;          // 0 = 배경색만 · 1 = 목록 그대로
        internal static int Starts;       // 점검용
        internal bool Animating { get { return run.Running; } }

        private FxFade() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true); TabStop = false; }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = (IntPtr)(-1); return; }
            base.WndProc(ref m);
        }

        private static readonly List<FxFade> live = new List<FxFade>();

        internal static void Play(Control target)
        {
            if (target == null || target.Parent == null || !Fx.Allowed || Fx.Hidden(target) || target.Width < 10 || target.Height < 10) return;
            foreach (FxFade old in live.ToArray()) if (old.Parent == target.Parent) old.Remove();   // 빨리 여러 번 눌러도 하나만
            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(target.Width, target.Height, PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    bool ok;
                    try { ok = PrintWindow(target.Handle, hdc, 0); } finally { g.ReleaseHdc(hdc); }
                    if (!ok) { bmp.Dispose(); return; }
                }
            }
            catch (Exception ex) { if (bmp != null) bmp.Dispose(); Program.Log("거르기 나타남: " + ex.Message); return; }
            var fade = new FxFade { shot = bmp, backdrop = ExplorerTheme.Surface, Bounds = target.Bounds, progress = 0.15 };
            target.Parent.Controls.Add(fade);
            fade.BringToFront();
            live.Add(fade);
            Starts++;
            fade.run.Start(target, Ms, t => { fade.progress = 0.15 + 0.85 * Fx.Ease(t); fade.Invalidate(); }, delegate { fade.Remove(); });
        }

        internal void Remove()
        {
            run.Stop();
            live.Remove(this);
            if (Parent != null) Parent.Controls.Remove(this);
            Dispose();
        }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            if (shot == null) return;
            e.Graphics.Clear(backdrop);
            using (var attributes = new ImageAttributes())
            {
                var matrix = new ColorMatrix { Matrix33 = (float)Math.Max(0, Math.Min(1, progress)) };
                attributes.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                e.Graphics.DrawImage(shot, new Rectangle(0, 0, Width, Height), 0, 0, shot.Width, shot.Height, GraphicsUnit.Pixel, attributes);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { run.Dispose(); if (shot != null) { shot.Dispose(); shot = null; } live.Remove(this); }
            base.Dispose(disposing);
        }
    }

    public partial class MainForm
    {
        private FxToast fxToast;

        // 생성자에서 한 번: 알림 받기 + 처음 켤 때 ✨ 안내 한 번
        private void InitFx()
        {
            Fx.Notified += OnFxNotice;
            InitFxBd();
            Shown += delegate
            {
                if (Fx.IntroSeen) return;
                Fx.IntroSeen = true;
                if (FxIntroEnabled && Fx.Allowed) ShowFxNotice(L.T("✨ 새로 생겼어요: 탭·알림·카드에 은은한 움직임. 설정 › 모양에서 끌 수 있어요"), 6000);
            };
        }

        internal static bool FxIntroEnabled = true;     // 점검용(점검은 안내 없이 돌려도 됨)

        private void ReleaseFx()
        {
            Fx.Notified -= OnFxNotice;
            ReleaseFxBd();
            if (fxToast != null) { fxToast.Dispose(); fxToast = null; }
        }

        internal FxToast TestToast { get { return fxToast; } }

        private void OnFxNotice(string text)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) { try { BeginInvoke((MethodInvoker)delegate { OnFxNotice(text); }); } catch (InvalidOperationException) { } return; }
            if (!IsActiveFxTarget()) return;
            ShowFxNotice(text, FxToast.HoldMs);
        }

        // 칸칸 창이 여러 개 떠 있으면 파일 작업을 한 창에서만 알림(마지막으로 쓴 창)
        private bool IsActiveFxTarget() { return Visible && WindowState != FormWindowState.Minimized; }

        internal void ShowFxNotice(string text, int holdMs)
        {
            if (fxToast == null)
            {
                fxToast = new FxToast();
                Controls.Add(fxToast);
            }
            fxToast.Show(text, holdMs);
        }
    }
}
