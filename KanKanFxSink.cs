// 움직임 효과: 파일을 폴더 줄에 끌어 '이동'으로 놓으면 아이콘이 그 폴더 아이콘 가운데로 날아가며 줄어들고 사라진다(12/19 항목 822).
// 1단계 0.2초(ease-in): 아이콘 100%→20%, 투명도 100%→0 · 여러 개면 맨 위 아이콘만 움직이고 옆에 '+N' 배지
// 2단계: 폴더 아이콘이 100%→108%→100%(0.12초) + 줄 배경이 강조색 18%에서 0.3초에 걸쳐 사라짐
// · 끌기를 취소하면 놓기 이벤트가 없어서 아무것도 안 움직임 · 실제 이동은 그대로(여기는 화면 효과만)
// · 포커스를 안 가져가고 마우스를 통과시키는 얇은 창 3개를 재사용 · 색은 강조색 하나 · 바운스·빛 번짐·계속 움직임 없음
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed class FxSinkForm : Form
    {
        internal Bitmap Picture;
        internal bool Headless;     // 점검용: 창을 화면에 띄우지 않음(움직임 계산만)
        internal Color Back = Color.White;

        internal FxSinkForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            TopMost = false; Enabled = false; Opacity = 1;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020;   // NOACTIVATE · TOOLWINDOW · TRANSPARENT(클릭이 아래로 지나감)
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Back);
            if (Picture == null) return;
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(Picture, new Rectangle(0, 0, Width, Height));
        }

        internal void Place(Rectangle screen, double opacity)
        {
            if (Headless) return;
            if (Bounds != screen) Bounds = screen;
            opacity = Math.Max(0.0, Math.Min(1.0, opacity));
            if (Math.Abs(Opacity - opacity) > 0.004) Opacity = opacity;
            if (!Visible) Show();
            else Invalidate();
        }

        internal void Close2()
        {
            if (Visible) Hide();
        }
    }

    internal static class FxSink
    {
        internal const int SinkMs = 200, PulseMs = 120, TintMs = 300;
        internal static bool Headless;                       // 점검용
        // 점검용 기록
        internal static int Plays, GhostFrames, GhostDone, PulseDone, TintDone;
        internal static string LastBadge = "";
        internal static double LastScale = 1, LastOpacity = 1, MaxPulse = 1, MaxTint;
        internal static bool Active { get { return ghostRun.Running || pulseRun.Running || tintRun.Running; } }

        private static readonly FxRun ghostRun = new FxRun(), pulseRun = new FxRun(), tintRun = new FxRun();
        private static FxSinkForm ghost, pulse, tint;
        private static Bitmap ghostPic;

        private static FxSinkForm Make(ref FxSinkForm f, Form owner)
        {
            if (f == null || f.IsDisposed) f = new FxSinkForm();
            f.Headless = Headless;
            f.Owner = owner;
            return f;
        }

        // 놓은 자리(start) → 폴더 아이콘 자리(icon). row = 도착 폴더 줄. files = 끌어 온 경로들.
        internal static bool Play(Control host, string[] files, Point startScreen, Rectangle iconScreen, Rectangle rowScreen, Color rowBack)
        {
            if (!FxBd.FlyOn || !Fx.Allowed || host == null || files == null || files.Length == 0) return false;
            if (iconScreen.Width < 4 || iconScreen.Height < 4 || rowScreen.Width < 4 || rowScreen.Height < 4) return false;
            Form owner = host.FindForm();
            if (owner == null || Fx.Hidden(host)) return false;
            Stop();
            Plays++;
            int n = Math.Max(0, files.Length - 1);
            LastBadge = n > 0 ? "+" + n : "";
            float u = Math.Max(1f, host.DeviceDpi / 96f);
            int side = iconScreen.Height;
            Bitmap pic = MakeGhost(files[0], side, n > 0 ? LastBadge : null, rowBack, u);
            if (ghostPic != null) ghostPic.Dispose();
            ghostPic = pic;
            Make(ref ghost, owner); ghost.Picture = pic; ghost.Back = rowBack;
            double cx0 = startScreen.X, cy0 = startScreen.Y;
            double cx1 = iconScreen.Left + iconScreen.Width / 2.0, cy1 = iconScreen.Top + iconScreen.Height / 2.0;
            double ms = SinkMs * FxBd.Scale;
            ghostRun.Start(host, ms, k =>
            {
                double e = k * k;     // ease-in
                double s = 1 - 0.8 * e;
                double cx = Fx.Lerp(cx0, cx1, e), cy = Fx.Lerp(cy0, cy1, e);
                int w = Math.Max(2, (int)Math.Round(pic.Width * s)), h = Math.Max(2, (int)Math.Round(pic.Height * s));
                LastScale = s; LastOpacity = 1 - e; GhostFrames++;
                ghost.Place(new Rectangle((int)Math.Round(cx - w / 2.0), (int)Math.Round(cy - h / 2.0), w, h), 1 - e);
            }, delegate
            {
                GhostDone++;
                LastScale = 0.2; LastOpacity = 0;
                ghost.Close2();
                StartArrival(host, owner, iconScreen, rowScreen, rowBack);
            });
            return true;
        }

        private static void StartArrival(Control host, Form owner, Rectangle icon, Rectangle row, Color rowBack)
        {
            // 폴더 아이콘 100%→108%→100%: 지금 화면의 아이콘 그림을 떠서 조금 키웠다 줄인다
            Bitmap shot = new Bitmap(icon.Width, icon.Height);
            if (!Headless)
            {
                try { using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(icon.Location, Point.Empty, icon.Size); }
                catch (System.ComponentModel.Win32Exception) { }
                catch (ArgumentException) { }
            }
            Bitmap old = pulsePic; pulsePic = shot; if (old != null) old.Dispose();
            Make(ref pulse, owner); pulse.Picture = shot; pulse.Back = rowBack;
            Make(ref tint, owner); tint.Back = FxBd.Accent();
            double pms = PulseMs * FxBd.Scale, tms = TintMs * FxBd.Scale;
            Point c = new Point(icon.Left + icon.Width / 2, icon.Top + icon.Height / 2);
            pulseRun.Start(host, pms, k =>
            {
                double s = 1 + 0.08 * Math.Sin(Math.PI * k);
                if (s > MaxPulse) MaxPulse = s;
                int w = (int)Math.Round(icon.Width * s), h = (int)Math.Round(icon.Height * s);
                pulse.Place(new Rectangle(c.X - w / 2, c.Y - h / 2, w, h), 1);
            }, delegate { PulseDone++; pulse.Close2(); });
            tintRun.Start(host, tms, k =>
            {
                double a = 0.18 * (1 - k);
                if (a > MaxTint) MaxTint = a;
                tint.Place(row, a);
            }, delegate { TintDone++; tint.Close2(); });
        }

        private static Bitmap pulsePic;

        // 아이콘(없으면 강조색 네모) + 여러 개면 오른쪽 '+N' 배지
        private static Bitmap MakeGhost(string file, int side, string badge, Color back, float u)
        {
            int badgeW = 0;
            Font font = null;
            if (badge != null)
            {
                font = ExplorerTheme.UiFont(8.5f, FontStyle.Bold);
                badgeW = TextRenderer.MeasureText(badge, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + (int)(10 * u);
            }
            var bmp = new Bitmap(side + badgeW, side);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(back);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                Icon ic = null;
                try { ic = Icon.ExtractAssociatedIcon(file); }
                catch (Exception) { }
                if (ic != null) { g.DrawIcon(ic, new Rectangle(0, 0, side, side)); ic.Dispose(); }
                else using (var b = new SolidBrush(FxBd.Accent())) g.FillRectangle(b, 2, 2, side - 4, side - 4);
                if (badge != null)
                {
                    Color fill = FxBd.Accent();
                    var r = new Rectangle(side, Math.Max(0, side / 2 - (int)(8 * u)), badgeW - 1, (int)(16 * u));
                    using (var b = new SolidBrush(fill)) g.FillRectangle(b, r);
                    TextRenderer.DrawText(g, badge, font, r, FxBd.InkOn(fill), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                }
            }
            return bmp;
        }

        internal static void Stop()
        {
            ghostRun.Stop(); pulseRun.Stop(); tintRun.Stop();
            if (ghost != null && !ghost.IsDisposed) ghost.Close2();
            if (pulse != null && !pulse.IsDisposed) pulse.Close2();
            if (tint != null && !tint.IsDisposed) tint.Close2();
        }

        internal static void ResetStats()
        {
            Plays = GhostFrames = GhostDone = PulseDone = TintDone = 0;
            LastBadge = ""; LastScale = 1; LastOpacity = 1; MaxPulse = 1; MaxTint = 0;
        }
    }

    internal sealed partial class FileRows
    {
        // 이동으로 폴더 줄 위에 놓았을 때(놓기 이벤트 안) — 효과가 일을 막지 않게 예외는 삼킨다
        private void FxSinkBegin(string[] files, int screenX, int screenY)
        {
            try
            {
                Point at = list.PointToClient(new Point(screenX, screenY));
                ListViewItem item = list.GetItemAt(at.X, at.Y);
                if (item == null || !(item.Tag is string) || !System.IO.Directory.Exists((string)item.Tag)) return;
                Rectangle row = item.Bounds; row.Intersect(list.ClientRectangle);
                Rectangle ic = item.GetBounds(ItemBoundsPortion.Icon); ic.Intersect(list.ClientRectangle);
                if (row.Width < 4 || row.Height < 4 || ic.Width < 4 || ic.Height < 4) return;
                FxSink.Play(list, files, new Point(screenX, screenY), list.RectangleToScreen(ic), list.RectangleToScreen(row), list.BackColor);
            }
            catch (Exception ex) { Program.Log("쏙 넣기: " + ex.Message); }
        }
    }
}
