// 12/15 움직이는 스킨 6종(하늘·일곱빛·비 갠 오후·오로라·용암·반딧불) 전용 가벼운 효과.
// · 설정 '움직이는 스킨 끄기'(session: skinMotionOff) 또는 '움직임 효과 모두 끄기'(Fx.Off) 또는 Windows 애니메이션 끄기·고대비면 완전 정지(타이머 없음 · 정적 색만).
// · 24개 정적 스킨이거나 창이 최소화/숨김 상태여도 타이머를 바로 꺼서 CPU 0%.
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
    internal static class SkinMotion
    {
        internal enum EffectKind { None, SkyClouds, RainbowBand, RainbowArc, Aurora, LavaGlow, Fireflies }

        // 설정 '움직이는 스킨 끄기'(session: skinMotionOff)
        internal static bool Off;
        internal static bool BackgroundOn;
        internal static int Ticks;            // 점검용: 스킨 움직임 타이머가 깨어난 횟수

        internal static bool Allowed { get { return !Off && Fx.Allowed; } }

        internal static EffectKind For(int preset)
        {
            switch (preset)
            {
                case 16: return EffectKind.SkyClouds;     // 하늘 · 맑은 날
                case 20: return EffectKind.RainbowBand;   // 무지개 · 일곱빛
                case 21: return EffectKind.RainbowArc;    // 무지개 · 비 갠 오후
                case 22: return EffectKind.Aurora;        // 오로라 · 밤하늘
                case 26: return EffectKind.LavaGlow;      // 용암 · 화산
                case 27: return EffectKind.Fireflies;     // 반딧불 · 여름밤
                default: return EffectKind.None;
            }
        }

        internal static bool HasEffect(int preset) { return For(preset) != EffectKind.None; }
        internal static bool ActiveFor(int preset) { return Allowed && HasEffect(preset); }
        internal static bool ClockOn { get { return clock != null; } }

        private sealed class Target
        {
            internal Control Control;
            internal Func<int> Preset;
        }

        private static readonly List<Target> targets = new List<Target>();
        private static readonly Stopwatch watch = Stopwatch.StartNew();
        private static Timer clock;

        // 7색 무지개 · 4색 오로라 기준 색
        internal static readonly Color[] Rainbow7 = {
            Color.FromArgb(0xE5, 0x48, 0x4D), Color.FromArgb(0xF0, 0x7A, 0x1A), Color.FromArgb(0xE8, 0xB5, 0x11),
            Color.FromArgb(0x3B, 0xA5, 0x5C), Color.FromArgb(0x2E, 0x86, 0xDE), Color.FromArgb(0x3F, 0x51, 0xB5),
            Color.FromArgb(0x8E, 0x44, 0xAD)
        };
        internal static readonly Color[] Aurora4 = {
            Color.FromArgb(0x2B, 0xD9, 0xA0), Color.FromArgb(0x36, 0xC2, 0xD9),
            Color.FromArgb(0x5A, 0x8C, 0xF0), Color.FromArgb(0x9B, 0x6B, 0xEA)
        };

        internal static void Attach(Control control, Func<int> presetOf)
        {
            if (control == null || presetOf == null) return;
            Detach(control);
            targets.Add(new Target { Control = control, Preset = presetOf });
            Sync();
        }

        internal static void Detach(Control control)
        {
            if (control == null) return;
            for (int i = targets.Count - 1; i >= 0; i--)
                if (targets[i].Control == control || targets[i].Control.IsDisposed) targets.RemoveAt(i);
            Sync();
        }

        internal static void Sync()
        {
            bool need = false;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                Control c = targets[i].Control;
                if (c == null || c.IsDisposed) { targets.RemoveAt(i); continue; }
                if (!Fx.Hidden(c) && Animates(targets[i].Preset())) need = true;
            }
            if (need)
            {
                if (clock == null)
                {
                    clock = new Timer { Interval = 80 };   // ~12.5fps: 눈엔 부드럽고 PC 부담은 최소
                    clock.Tick += OnTick;
                    clock.Start();
                }
                clock.Interval = BackgroundOn ? 33 : 80;
            }
            else if (clock != null)
            {
                clock.Stop();
                clock.Dispose();
                clock = null;
            }
            // 켜짐↔꺼짐 전환 시 정적/동적 화면 즉시 다시 그리기
            foreach (Target t in targets.ToArray())
                if (t.Control != null && !t.Control.IsDisposed && t.Control.IsHandleCreated) t.Control.Invalidate();
        }

        private static void OnTick(object sender, EventArgs e)
        {
            Ticks++;
            bool any = false;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                Target t = targets[i];
                if (t.Control == null || t.Control.IsDisposed) { targets.RemoveAt(i); continue; }
                if (Fx.Hidden(t.Control) || !Animates(t.Preset())) continue;
                t.Control.Invalidate();
                any = true;
            }
            if (!any && clock != null) { clock.Stop(); clock.Dispose(); clock = null; }
        }

        private static bool Animates(int preset)
        {
            return ActiveFor(preset) || SkinBackgroundMotion.ActiveFor(preset);
        }

        internal static bool PaintBackground(Graphics g, Control control, SkinPalette palette, Color back, Color ink)
        {
            if (!SkinBackgroundMotion.ActiveFor(palette.Preset) || !targets.Exists(t => t.Control == control)) return false;
            SkinBackgroundMotion.Paint(g, control.ClientRectangle, palette, back, ink, watch.Elapsed.TotalSeconds);
            return true;
        }

        // 본 창 윗줄(도구줄)·아랫줄(상태줄)에 은은하게 그리기. animate=false면 아무것도 안 그려 정적 색만 보임.
        internal static void PaintBar(Graphics g, Rectangle bounds, int preset, bool isBottomBar, bool animate)
        {
            if (!animate || bounds.Width < 16 || bounds.Height < 6 || SystemInformation.HighContrast) return;
            EffectKind kind = For(preset);
            if (kind == EffectKind.None) return;
            double sec = watch.Elapsed.TotalSeconds;
            var state = g.Save();
            try
            {
                g.SetClip(bounds);
                switch (kind)
                {
                    case EffectKind.RainbowBand:
                        if (!isBottomBar) DrawRainbowBand(g, bounds, sec, 4);
                        break;
                    case EffectKind.SkyClouds:
                        if (!isBottomBar) DrawClouds(g, bounds, sec);
                        break;
                    case EffectKind.RainbowArc:
                        if (!isBottomBar) DrawRainbowArc(g, bounds, sec, 0.42f);
                        break;
                    case EffectKind.Aurora:
                        if (!isBottomBar) DrawAurora(g, bounds, sec, 46);
                        break;
                    case EffectKind.LavaGlow:
                        if (isBottomBar) DrawLava(g, bounds, sec, 85);
                        break;
                    case EffectKind.Fireflies:
                        DrawFireflies(g, bounds, sec, isBottomBar ? 3 : 4);
                        break;
                }
            }
            finally { g.Restore(state); }
        }

        // 스킨 고르기 창 오른쪽 미리보기 칸용(움직임 꺼져 있으면 정적 색만)
        internal static void PaintPreview(Graphics g, Rectangle bounds, int preset, bool animate)
        {
            if (!animate || bounds.Width < 16 || bounds.Height < 16 || SystemInformation.HighContrast) return;
            EffectKind kind = For(preset);
            if (kind == EffectKind.None) return;
            double sec = watch.Elapsed.TotalSeconds;
            var state = g.Save();
            try
            {
                g.SetClip(bounds);
                switch (kind)
                {
                    case EffectKind.RainbowBand: DrawRainbowBand(g, bounds, sec, 5); break;
                    case EffectKind.SkyClouds: DrawClouds(g, new Rectangle(bounds.X, bounds.Y, bounds.Width, Math.Max(36, bounds.Height / 2)), sec); break;
                    case EffectKind.RainbowArc: DrawRainbowArc(g, bounds, sec, 0.72f); break;
                    case EffectKind.Aurora: DrawAurora(g, new Rectangle(bounds.X, bounds.Y, bounds.Width, Math.Max(40, bounds.Height / 2)), sec, 64); break;
                    case EffectKind.LavaGlow: DrawLava(g, new Rectangle(bounds.X, bounds.Bottom - Math.Max(34, bounds.Height / 2), bounds.Width, Math.Max(34, bounds.Height / 2)), sec, 110); break;
                    case EffectKind.Fireflies: DrawFireflies(g, bounds, sec, 5); break;
                }
            }
            finally { g.Restore(state); }
        }

        // 카드 작은 미리보기 그림 안의 정적 특징 표시(움직임 꺼도 어떤 스킨인지 한눈에 구별)
        internal static void PaintCardAccent(Graphics g, Rectangle r, int preset)
        {
            if (SystemInformation.HighContrast || r.Width < 20 || r.Height < 20) return;
            EffectKind kind = For(preset);
            if (kind == EffectKind.None) return;
            var state = g.Save();
            try
            {
                g.SetClip(r);
                switch (kind)
                {
                    case EffectKind.RainbowBand:
                        DrawStaticBand(g, new Rectangle(r.X, r.Y, r.Width, 3), Rainbow7);
                        break;
                    case EffectKind.Aurora:
                        DrawStaticBand(g, new Rectangle(r.X, r.Y, r.Width, 3), Aurora4);
                        break;
                    case EffectKind.RainbowArc:
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        for (int i = 0; i < Rainbow7.Length; i++)
                        {
                            int size = 54 + i * 4;
                            using (var pen = new Pen(Color.FromArgb(190, Rainbow7[Rainbow7.Length - 1 - i]), 2f))
                                g.DrawArc(pen, r.Right - size / 2 - 14, r.Bottom - size / 2 + 6, size, size, 190, 160);
                        }
                        break;
                    case EffectKind.SkyClouds:
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var br = new SolidBrush(Color.FromArgb(185, Color.White)))
                        {
                            g.FillEllipse(br, r.X + r.Width / 3, r.Y + 3, 22, 8);
                            g.FillEllipse(br, r.X + r.Width / 2 + 12, r.Y + 5, 16, 6);
                        }
                        break;
                    case EffectKind.LavaGlow:
                        using (var br = new LinearGradientBrush(new Rectangle(r.X, r.Bottom - 14, r.Width, 14),
                            Color.FromArgb(0, 0xFF, 0x5A, 0x1F), Color.FromArgb(125, 0xFF, 0x5A, 0x1F), 90f))
                        {
                            br.WrapMode = WrapMode.TileFlipXY;
                            g.FillRectangle(br, r.X, r.Bottom - 14, r.Width, 14);
                        }
                        break;
                    case EffectKind.Fireflies:
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        int[,] pts = { { 18, 12 }, { 64, 9 }, { 82, 34 }, { 42, 42 } };
                        using (var glow = new SolidBrush(Color.FromArgb(80, 0xD8, 0xF2, 0x6A)))
                        using (var dot = new SolidBrush(Color.FromArgb(230, 0xD8, 0xF2, 0x6A)))
                            for (int i = 0; i < 4; i++)
                            {
                                int x = r.X + r.Width * pts[i, 0] / 100, y = r.Y + r.Height * pts[i, 1] / 100;
                                g.FillEllipse(glow, x - 3, y - 3, 8, 8);
                                g.FillEllipse(dot, x - 1, y - 1, 4, 4);
                            }
                        break;
                }
            }
            finally { g.Restore(state); }
        }

        private static void DrawStaticBand(Graphics g, Rectangle rect, Color[] colors)
        {
            float w = (float)rect.Width / colors.Length;
            for (int i = 0; i < colors.Length; i++)
                using (var br = new SolidBrush(colors[i]))
                    g.FillRectangle(br, rect.X + i * w, rect.Y, w + 1f, rect.Height);
        }

        // 1. 무지개 · 일곱빛: 위쪽 무지개 띠가 8초 주기로 천천히 흐름
        private static void DrawRainbowBand(Graphics g, Rectangle bounds, double sec, int thickness)
        {
            float shift = (float)((sec % 8.0) / 8.0);
            int span = Math.Max(120, bounds.Width);
            float offset = shift * span;
            var rect = new RectangleF(bounds.X - span + offset, bounds.Y, span * 2f, thickness);
            using (var brush = new LinearGradientBrush(rect, Rainbow7[0], Rainbow7[0], 0f))
            {
                int n = Rainbow7.Length;
                var cols = new Color[n * 2 + 1];
                var pos = new float[n * 2 + 1];
                for (int i = 0; i <= n * 2; i++)
                {
                    cols[i] = Rainbow7[i % n];
                    pos[i] = i / (float)(n * 2);
                }
                brush.InterpolationColors = new ColorBlend { Colors = cols, Positions = pos };
                g.FillRectangle(brush, bounds.X, bounds.Y, bounds.Width, thickness);
            }
        }

        // 2. 하늘 · 맑은 날: 구름 두 조각이 30초 주기로 천천히 지나감
        private static void DrawClouds(Graphics g, Rectangle bounds, double sec)
        {
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int span = bounds.Width + 120;
            for (int i = 0; i < 2; i++)
            {
                double phase = ((sec + i * 15.0) % 30.0) / 30.0;
                float x = bounds.X - 80f + (float)(phase * span);
                float y = bounds.Y + (i == 0 ? 4f : Math.Max(8f, bounds.Height * 0.42f));
                float w = i == 0 ? 68f : 48f;
                float h = i == 0 ? 16f : 12f;
                using (var br = new SolidBrush(Color.FromArgb(120, Color.White)))
                {
                    g.FillEllipse(br, x, y, w, h);
                    g.FillEllipse(br, x + w * 0.22f, y - h * 0.35f, w * 0.56f, h * 0.95f);
                }
            }
            g.SmoothingMode = smooth;
        }

        // 3. 무지개 · 비 갠 오후: 오른쪽 아래에 무지개 반원이 12초 주기로 천천히 떠올랐다 흐려짐
        private static void DrawRainbowArc(Graphics g, Rectangle bounds, double sec, float peakOpacity)
        {
            double phase = (sec % 12.0) / 12.0;   // 0~1
            double vis = phase < 0.35 ? phase / 0.35 : phase < 0.70 ? 1.0 : (1.0 - phase) / 0.30;
            int alpha = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, vis)) * peakOpacity * 255.0);
            if (alpha < 6) return;
            float lift = (float)((1.0 - Math.Min(1.0, vis)) * 12.0);
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int baseSize = Math.Max(70, Math.Min(140, bounds.Height * 2 + 24));
            for (int i = 0; i < Rainbow7.Length; i++)
            {
                int size = baseSize + i * 6;
                float x = bounds.Right - size * 0.58f - 10f;
                float y = bounds.Bottom - size * 0.42f + lift;
                using (var pen = new Pen(Color.FromArgb(alpha, Rainbow7[Rainbow7.Length - 1 - i]), 2.5f))
                    g.DrawArc(pen, x, y, size, size, 195, 150);
            }
            g.SmoothingMode = smooth;
        }

        // 4. 오로라 · 밤하늘: 10초 주기로 위쪽에서 오로라 빛 띠가 느리게 일렁임
        private static void DrawAurora(Graphics g, Rectangle bounds, double sec, int maxAlpha)
        {
            double wave = Math.Sin(sec * Math.PI * 2.0 / 10.0);
            float shift = (float)(wave * bounds.Width * 0.14);
            var rect = new RectangleF(bounds.X - bounds.Width * 0.25f + shift, bounds.Y, bounds.Width * 1.5f, Math.Max(4, bounds.Height));
            using (var brush = new LinearGradientBrush(rect, Color.Transparent, Color.Transparent, 0f))
            {
                brush.InterpolationColors = new ColorBlend
                {
                    Colors = new[] {
                        Color.FromArgb(0, Aurora4[0]),
                        Color.FromArgb(maxAlpha, Aurora4[0]),
                        Color.FromArgb(maxAlpha, Aurora4[1]),
                        Color.FromArgb(maxAlpha, Aurora4[2]),
                        Color.FromArgb(maxAlpha, Aurora4[3]),
                        Color.FromArgb(0, Aurora4[3])
                    },
                    Positions = new[] { 0f, 0.18f, 0.38f, 0.62f, 0.82f, 1f }
                };
                g.FillRectangle(brush, bounds);
            }
            // 위 가장자리 2px 은은한 오로라 선
            using (var line = new LinearGradientBrush(new RectangleF(bounds.X - bounds.Width * 0.2f + shift, bounds.Y, bounds.Width * 1.4f, 2f), Aurora4[0], Aurora4[3], 0f))
            {
                line.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(145, Aurora4[0]), Color.FromArgb(145, Aurora4[1]), Color.FromArgb(145, Aurora4[2]), Color.FromArgb(145, Aurora4[3]) },
                    Positions = new[] { 0f, 0.33f, 0.66f, 1f }
                };
                g.FillRectangle(line, bounds.X, bounds.Y, bounds.Width, 2);
            }
        }

        // 5. 용암 · 화산: 아래쪽 붉은 빛이 4초 주기로 숨 쉬듯 맥박
        private static void DrawLava(Graphics g, Rectangle bounds, double sec, int maxAlpha)
        {
            double pulse = 0.5 - 0.5 * Math.Cos(sec * Math.PI * 2.0 / 4.0);   // 0..1..0
            int alpha = (int)Math.Round(maxAlpha * (0.32 + 0.68 * pulse));
            using (var brush = new LinearGradientBrush(bounds, Color.FromArgb(0, 0xFF, 0x5A, 0x1F), Color.FromArgb(alpha, 0xFF, 0x5A, 0x1F), 90f))
            {
                brush.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(brush, bounds);
            }
            using (var rim = new SolidBrush(Color.FromArgb(Math.Min(200, alpha + 55), 0xFF, 0x5A, 0x1F)))
                g.FillRectangle(rim, bounds.X, bounds.Bottom - 2, bounds.Width, 2);
        }

        // 6. 반딧불 · 여름밤: 빛 점 4~5개가 7초 주기로 부드럽게 떠다님
        private static void DrawFireflies(Graphics g, Rectangle bounds, double sec, int count)
        {
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double[] seeds = { 0.14, 0.36, 0.58, 0.78, 0.91 };
            double[] delays = { 0.0, 1.7, 3.3, 4.9, 6.1 };
            int n = Math.Min(count, seeds.Length);
            for (int i = 0; i < n; i++)
            {
                double t = (sec + delays[i]) * Math.PI * 2.0 / 7.0;
                float cx = bounds.X + (float)(bounds.Width * seeds[i]) + (float)(Math.Sin(t) * 16.0);
                float cy = bounds.Y + bounds.Height * (0.35f + 0.3f * (i % 2)) + (float)(Math.Cos(t * 0.85) * Math.Min(10.0, bounds.Height * 0.28));
                double glow = 0.25 + 0.75 * (0.5 + 0.5 * Math.Sin(t * 1.3));
                int aHalo = (int)Math.Round(70 * glow);
                int aCore = (int)Math.Round(225 * glow);
                using (var halo = new SolidBrush(Color.FromArgb(aHalo, 0xD8, 0xF2, 0x6A)))
                    g.FillEllipse(halo, cx - 5.5f, cy - 5.5f, 11f, 11f);
                using (var core = new SolidBrush(Color.FromArgb(aCore, 0xD8, 0xF2, 0x6A)))
                    g.FillEllipse(core, cx - 2f, cy - 2f, 4f, 4f);
            }
            g.SmoothingMode = smooth;
        }
    }

    internal static class SkinBackgroundMotion
    {
        internal enum Kind { None, Snow, Sunbeams, Stars, Ripples, Petals, Bubbles, Mist, Glints }

        private static readonly Kind[] Presets = {
            Kind.Mist, Kind.Mist, Kind.Mist, Kind.Glints, Kind.Petals,
            Kind.Stars, Kind.Ripples, Kind.Mist, Kind.Petals, Kind.Mist,
            Kind.Petals, Kind.Sunbeams, Kind.Bubbles, Kind.Glints, Kind.Petals,
            Kind.Sunbeams, Kind.Mist, Kind.Bubbles, Kind.Sunbeams, Kind.Petals,
            Kind.Glints, Kind.Ripples, Kind.Stars, Kind.Glints, Kind.None,
            Kind.Ripples, Kind.Sunbeams, Kind.Stars, Kind.Petals, Kind.Glints,
            Kind.Snow, Kind.Bubbles, Kind.Bubbles, Kind.Petals, Kind.Ripples,
            Kind.Sunbeams, Kind.Glints, Kind.Stars, Kind.Glints, Kind.Mist,
            Kind.Mist, Kind.Sunbeams, Kind.Petals,                      // v1.9.8 4칸 먹·흙·이끼
            Kind.Stars, Kind.Stars, Kind.Stars, Kind.Stars              // v1.9.8 4칸 어두운 화면
        };

        internal static Kind For(int preset)
        {
            return preset >= 0 && preset < Presets.Length ? Presets[preset] : Kind.None;
        }

        internal static string Help(int preset)
        {
            switch (For(preset))
            {
                case Kind.Snow: return L.T("눈결정 · 시원한 겨울 느낌을 내려면 배경 효과를 켜세요.");
                case Kind.Sunbeams: return L.T("빛줄기 · 따뜻한 햇살 느낌을 내려면 배경 효과를 켜세요.");
                case Kind.Stars: return L.T("별빛 · 고요한 밤하늘을 보고 싶을 때 배경 효과를 켜세요.");
                case Kind.Ripples: return L.T("물결 · 잔잔한 물결을 보고 싶을 때 배경 효과를 켜세요.");
                case Kind.Petals: return L.T("꽃잎 · 봄날처럼 가볍게 꾸미고 싶을 때 배경 효과를 켜세요.");
                case Kind.Bubbles: return L.T("물방울 · 탄산처럼 산뜻하게 꾸미고 싶을 때 배경 효과를 켜세요.");
                case Kind.Mist: return L.T("안개 · 차분한 분위기를 내고 싶을 때 배경 효과를 켜세요.");
                case Kind.Glints: return L.T("반짝임 · 보석 같은 빛을 더하고 싶을 때 배경 효과를 켜세요.");
                default: return null;
            }
        }

        internal static bool ActiveFor(int preset)
        {
            return SkinMotion.BackgroundOn && SkinMotion.Allowed && For(preset) != Kind.None;
        }

        internal static int TintAlpha(Color tint, Color back, Color ink)
        {
            double minimum = Math.Min(4.5, ExplorerTheme.Contrast(ink, back));
            for (int alpha = 52; alpha > 0; alpha -= 4)
                if (ExplorerTheme.Contrast(ink, SkinPalette.Mix(back, tint, alpha / 255.0)) >= minimum)
                    return alpha;
            return 0;
        }

        internal static void Paint(Graphics g, Rectangle bounds, SkinPalette palette, Color back, Color ink, double seconds)
        {
            if (bounds.Width < 16 || bounds.Height < 10) return;
            Kind kind = For(palette.Preset);
            if (kind == Kind.None) return;
            Color tint = palette.Mark;
            int alpha = TintAlpha(tint, back, ink);
            if (alpha < 20)
            {
                tint = ExplorerTheme.Contrast(ink, Color.Black) > ExplorerTheme.Contrast(ink, Color.White) ? Color.Black : Color.White;
                alpha = TintAlpha(tint, back, ink);
            }
            if (alpha == 0) return;
            var state = g.Save();
            try
            {
                g.SetClip(bounds, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int count = Math.Max(1, Math.Min(19, bounds.Width / 52));
                for (int i = 0; i < count; i++)
                {
                    double phase = (seconds / (8 + i % 4) + i * 0.61803399) % 1;
                    double turn = phase * Math.PI * 2;
                    float x = bounds.Left + bounds.Width * (i + 0.5f) / count + (float)Math.Sin(turn) * 8;
                    float y = bounds.Top + bounds.Height * (0.2f + 0.15f * (i % 5));
                    int pulse = (int)(alpha * (0.2 + 0.8 * Math.Pow(Math.Sin(turn / 2), 2)));
                    Color color = Color.FromArgb(pulse, tint);
                    if (kind == Kind.Snow || kind == Kind.Petals || kind == Kind.Bubbles)
                        y = bounds.Top + bounds.Height * (float)(kind == Kind.Bubbles ? 1 - phase : phase);
                    DrawMark(g, bounds, kind, x, y, phase, color);
                }
            }
            finally { g.Restore(state); }
        }

        private static void DrawMark(Graphics g, Rectangle bounds, Kind kind, float x, float y, double phase, Color color)
        {
            float radius = 3 + (float)phase * 5;
            using (var pen = new Pen(color, 1.25f))
            using (var fill = new SolidBrush(color))
            {
                switch (kind)
                {
                    case Kind.Snow:
                        var points = new PointF[12];
                        for (int branch = 0; branch < points.Length; branch++)
                        {
                            double angle = phase * 2 + branch * Math.PI / 6;
                            float length = branch % 2 == 0 ? 6 : 1.7f;
                            points[branch] = new PointF(x + length * (float)Math.Cos(angle), y + length * (float)Math.Sin(angle));
                        }
                        g.FillPolygon(fill, points);
                        break;
                    case Kind.Sunbeams:
                        g.FillPolygon(fill, new[] { new PointF(x - 8, bounds.Top), new PointF(x, bounds.Top),
                            new PointF(x + 20, bounds.Bottom), new PointF(x + 12, bounds.Bottom) });
                        break;
                    case Kind.Stars:
                        g.FillPolygon(fill, new[] { new PointF(x, y - 5), new PointF(x + 1, y - 1),
                            new PointF(x + 4, y), new PointF(x + 1, y + 1), new PointF(x, y + 5),
                            new PointF(x - 1, y + 1), new PointF(x - 4, y), new PointF(x - 1, y - 1) });
                        break;
                    case Kind.Ripples:
                        g.DrawEllipse(pen, x - radius, y - radius / 2, radius * 2, radius);
                        break;
                    case Kind.Petals:
                        using (var petal = new GraphicsPath())
                        {
                            petal.AddBezier(x - radius, y + 3, x - 5, y - 8, x + 5, y - 5, x + radius, y - 3);
                            petal.AddBezier(x + radius, y - 3, x + 5, y + 7, x - 4, y + 6, x - radius, y + 3);
                            g.FillPath(fill, petal);
                        }
                        break;
                    case Kind.Bubbles:
                        g.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
                        break;
                    case Kind.Mist:
                        g.FillEllipse(fill, x - 16, y - 2, 32, 4);
                        break;
                    case Kind.Glints:
                        g.FillPolygon(fill, new[] { new PointF(x, y - radius), new PointF(x + radius / 2, y),
                            new PointF(x, y + radius), new PointF(x - radius / 2, y) });
                        break;
                }
            }
        }
    }

    internal sealed class SkinRipple : Control
    {
        internal const int Ms = 220;
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        private static readonly List<SkinRipple> live = new List<SkinRipple>();
        private readonly FxRun run = new FxRun();
        private Bitmap before, after;
        private Color ring;
        private double progress;
        internal static int Starts;
        internal static int ActiveCount { get { return live.Count; } }

        private SkinRipple()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = (IntPtr)(-1); return; }   // WM_NCHITTEST → 클릭이 아래 창으로 지나감
            base.WndProc(ref m);
        }

        internal static void Clear(Control parent)
        {
            foreach (SkinRipple old in live.ToArray())
                if (old.Parent == parent || old.IsDisposed) old.Remove();
        }

        internal static Bitmap Capture(Form form)
        {
            if (form == null || form.IsDisposed || !Fx.Allowed || Fx.Hidden(form)) return null;
            Clear(form);
            Size sz = form.ClientSize;
            if (sz.Width < 20 || sz.Height < 20) return null;
            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(sz.Width, sz.Height, PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    bool ok;
                    try { ok = PrintWindow(form.Handle, hdc, 1 /* PW_CLIENTONLY */); } finally { g.ReleaseHdc(hdc); }
                    if (!ok) { bmp.Dispose(); return null; }
                }
                return bmp;
            }
            catch (Exception ex)
            {
                if (bmp != null) bmp.Dispose();
                Program.Log("스킨 물결 캡처: " + ex.Message);
                return null;
            }
        }

        internal static void Play(Form form, Bitmap beforeShot, Color ringColor)
        {
            if (beforeShot == null) return;
            if (form == null || form.IsDisposed || !Fx.Allowed || Fx.Hidden(form)) { beforeShot.Dispose(); return; }
            Bitmap afterShot = Capture(form);
            if (afterShot == null) { beforeShot.Dispose(); return; }
            var ripple = new SkinRipple
            {
                before = beforeShot,
                after = afterShot,
                ring = ringColor,
                Bounds = form.ClientRectangle,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                progress = 0.04
            };
            form.Controls.Add(ripple);
            ripple.BringToFront();
            live.Add(ripple);
            Starts++;
            ripple.run.Start(form, Ms, t => { ripple.progress = 0.04 + 0.96 * Fx.Ease(t); ripple.Invalidate(); }, delegate { ripple.Remove(); });
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (before != null && (Width != before.Width || Height != before.Height)) Remove();
        }

        internal void Remove()
        {
            run.Stop();
            live.Remove(this);
            if (Parent != null && !Parent.IsDisposed) Parent.Controls.Remove(this);
            Dispose();
        }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e.Graphics); }); }

        private void PaintBody(Graphics g)
        {
            if (before == null || after == null) return;
            g.DrawImageUnscaled(before, 0, 0);
            float cx = Width * 0.5f, cy = Math.Min(Height * 0.22f, 96f);
            float dx = Math.Max(cx, Width - cx), dy = Math.Max(cy, Height - cy);
            float maxR = (float)Math.Sqrt(dx * dx + dy * dy) + 12f;
            float r = (float)(maxR * Math.Max(0.0, Math.Min(1.0, progress)));
            if (r <= 1f) return;
            var state = g.Save();
            try
            {
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
                    g.SetClip(path, CombineMode.Intersect);
                    g.DrawImageUnscaled(after, 0, 0);
                }
            }
            finally { g.Restore(state); }
            int alpha = (int)Math.Round(Math.Max(0.0, 1.0 - progress) * 150.0);
            if (alpha > 4)
            {
                var smooth = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var halo = new Pen(Color.FromArgb(alpha / 3, ring), 8f))
                    g.DrawEllipse(halo, cx - r, cy - r, r * 2f, r * 2f);
                using (var edge = new Pen(Color.FromArgb(alpha, ring), 2.5f))
                    g.DrawEllipse(edge, cx - r, cy - r, r * 2f, r * 2f);
                g.SmoothingMode = smooth;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                run.Dispose();
                if (before != null) { before.Dispose(); before = null; }
                if (after != null) { after.Dispose(); after = null; }
                live.Remove(this);
            }
            base.Dispose(disposing);
        }
    }
}
