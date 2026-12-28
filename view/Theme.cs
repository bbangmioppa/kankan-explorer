using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KanKanView
{
    // 칸칸 스킨 색 (ExplorerTheme) 을 읽어 온다. 못 읽으면 무난한 기본색.
    static class Theme
    {
        static Type T { get { return View.KK.GetType("KanKan.ExplorerTheme"); } }
        static Color C(string n, Color fb) { try { return (Color)View.Get(T, n); } catch { return fb; } }
        public static Color Surface { get { return C("Surface", SystemColors.Window); } }
        public static Color Text { get { return C("Text", SystemColors.WindowText); } }
        public static Color Muted { get { return C("MutedText", SystemColors.GrayText); } }
        public static Color Toolbar { get { return C("Toolbar", SystemColors.Control); } }
        public static Color Divider { get { return C("Divider", SystemColors.ControlDark); } }
        public static Color Field { get { return C("Field", SystemColors.Window); } }
        public static bool Dark { get { try { return (bool)View.Get(T, "IsDark"); } catch { return Surface.GetBrightness() < 0.45f; } } }
        public static Color Accent
        {
            get
            {
                try { var p = View.Get(T, "Palette"); return (Color)View.Get(p, "Accent"); }
                catch { return Color.FromArgb(0, 120, 215); }
            }
        }
        public static Font Ui(float size, FontStyle style)
        {
            try { return (Font)View.Call(T, "UiFont", size, style); } catch { return new Font("맑은 고딕", size, style); }
        }
        public static float Dpi
        {
            get { try { using (var g = Graphics.FromHwnd(View.Main.Handle)) return g.DpiX / 96f; } catch { return 1f; } }
        }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) return p;      // 창을 아주 좁히면 단추 크기가 0 이 됨 → 빈 모양
            float d = rad * 2;
            if (d > r.Width) d = r.Width; if (d > r.Height) d = r.Height; if (d <= 0) d = 0.01f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
