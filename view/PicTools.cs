using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.18.3 에 있다가 빠진 것 되살림: 사진 90도 회전·투명 그림 체크무늬. 화면에 보이는 그림만 바꾸고 파일은 건드리지 않는다.
    // 끄기: data\kankanview.txt 에 picrotate=0 / picchecker=0
    sealed class PicTools : IDisposable
    {
        readonly Control panel; readonly PictureBox picture;
        public readonly Control TurnButton, CheckButton;
        Image src; Bitmap mix; bool alpha, still, known;
        public bool Checker { get; private set; }

        public PicTools(Strip s)
        {
            panel = s.Panel; picture = (PictureBox)View.Get(panel, "picture");
            TurnButton = s.MakeButton("90도 회전", "사진을 오른쪽으로 90도 돌려 봐요. 화면에서만 돌고 원본 파일은 그대로예요.", Turn);
            CheckButton = s.MakeButton("체크무늬", "투명한 부분을 체크무늬로 보여 줘요. 한 번 더 누르면 꺼져요.", () => { Checker = !Checker; Apply(); });
        }

        bool IsPhoto
        {
            get
            {
                if (!picture.Visible || picture.Image == null || (bool)View.Get(panel, "useWindowsThumbnail") || ((Control)View.Get(panel, "docHost")).Visible) return false;
                var d = View.Get(panel, "direct"); if (d != null && (View.Get(d, "PdfBytes") != null || (bool)View.Get(d, "Sheet"))) return false;
                return ((HashSet<string>)View.Get(panel.GetType(), "ImageTypes")).Contains(Path.GetExtension(View.Get(panel, "key") as string ?? "").ToLowerInvariant());
            }
        }

        // 체크무늬를 깔기 전의 그림(창으로 보기에 넘길 때 씀)
        public Image Source { get { return mix != null && picture.Image == mix ? src : picture.Image; } }

        public void Track()
        {
            Image now = picture.Image;
            if (now == null) { if (src != null) Forget(); }
            else if (now != src && now != mix)
            {
                Forget(); src = now;
            }
            else if (now == src && mix != null) picture.Image = mix;      // 칸칸이 같은 사진을 다시 띄웠을 때
            bool photo = src != null && IsPhoto;
            if (photo && !known)      // 큰 창은 뜨기 전에 한 번 불려서(아직 안 보임) 그때 정하면 단추가 안 나옴 → 보일 때 정함
            {
                known = true; alpha = HasClear(src as Bitmap);
                try { still = src.FrameDimensionsList.Length == 0 || src.GetFrameCount(new FrameDimension(src.FrameDimensionsList[0])) <= 1; } catch (ExternalException) { still = false; }
            }
            Show(TurnButton, photo && still && Prefs.On("picrotate")); Show(CheckButton, photo && alpha && Prefs.On("picchecker"));
        }
        static void Show(Control c, bool on) { if (c.Visible != on) c.Visible = on; }
        void Forget() { src = null; alpha = still = known = Checker = false; if (mix != null) { if (picture.Image == mix) picture.Image = null; mix.Dispose(); mix = null; } }

        void Turn()
        {
            if (src == null) return;
            src.RotateFlip(RotateFlipType.Rotate90FlipNone);
            Apply(); View.Call(picture, "ResetZoom");
        }

        void Apply()
        {
            var old = mix; mix = null;
            if (Checker && src != null)
            {
                mix = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
                double fit = Math.Min((double)picture.ClientSize.Width / src.Width, (double)picture.ClientSize.Height / src.Height);
                int cell = Math.Max(1, (int)Math.Round(9 / Math.Max(0.01, fit)));       // 맞춤 크기에서 한 칸이 9픽셀쯤
                using (var g = Graphics.FromImage(mix)) using (var dark = new SolidBrush(Color.FromArgb(196, 200, 206)))
                {
                    g.Clear(Color.White);
                    for (int y = 0; y * cell < mix.Height; y++) for (int x = y % 2; x * cell < mix.Width; x += 2) g.FillRectangle(dark, x * cell, y * cell, cell, cell);
                    g.DrawImage(src, new Rectangle(0, 0, mix.Width, mix.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
                }
            }
            picture.Image = (Image)mix ?? src; picture.Invalidate();
            if (old != null) old.Dispose();
        }

        static bool HasClear(Bitmap b)
        {
            if (b == null || !Image.IsAlphaPixelFormat(b.PixelFormat) || (long)b.Width * b.Height > 40000000) return false;
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[b.Width];
                for (int y = 0; y < b.Height; y++) { Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length); foreach (int p in row) if ((p >> 24 & 255) < 250) return true; }
            }
            finally { b.UnlockBits(d); }
            return false;
        }
        public string State() { return "회전=" + TurnButton.Visible + " 체크=" + CheckButton.Visible + "/" + Checker + " 그림=" + (picture.Image == null ? "-" : picture.Image.Width + "x" + picture.Image.Height + " " + picture.Image.PixelFormat); }
        public void Dispose() { Forget(); }
    }

    // PDF·한글 쪽 그림: 휠 = 쪽 넘기기, Ctrl+휠 = 확대. 칸보다 크게 확대했으면 먼저 그 쪽 안에서 움직이고, 끝에 닿으면 다음 쪽.
    // 사진·엑셀·글 화면의 휠은 칸칸 원래대로. 끄기: data\kankanview.txt 에 wheelpage=0 (예전처럼 휠 = 확대)
    sealed class Wheel
    {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        readonly Strip strip; readonly Control panel; readonly PictureBox picture;
        int turn, target = -1, asked = -1; bool down; double zoom; PointF offset;

        public Wheel(Strip s) { strip = s; panel = s.Panel; picture = (PictureBox)View.Get(panel, "picture"); }
        public bool Applies { get { return Prefs.On("wheelpage") && picture.Visible && picture.Image != null && strip.Find.CanReadPdf; } }

        public bool Filter(ref Message m)
        {
            long wp = m.WParam.ToInt64(), at = m.LParam.ToInt64();
            if ((wp & 4) != 0 || !picture.IsHandleCreated || !Applies) return false;
            var screen = new Point(unchecked((short)at), unchecked((short)(at >> 16)));
            if (!picture.RectangleToScreen(picture.ClientRectangle).Contains(screen)) return false;
            if (m.HWnd != picture.Handle && WindowFromPoint(screen) != picture.Handle) return false;
            int delta = unchecked((short)(wp >> 16)); if (delta == 0) return false;
            if ((wp & 8) != 0) { View.Call(panel, "ZoomBy", delta, screen); return true; }
            if (strip.Master != null) { Strip.Touched = strip.Master.Panel; strip.Master.Wheel.Roll(delta); } else Roll(delta);
            return true;
        }

        void Roll(int delta)
        {
            var s = (RectangleF)View.Get(picture, "Shown"); int h = picture.ClientSize.Height;
            if (target < 0 && s.Height > h + 1 && (delta < 0 ? s.Bottom > h + 1 : s.Top < -1))
            {
                turn = 0;
                View.Call(picture, "PositionImage", s.X, Math.Max(h - s.Height, Math.Min(0, s.Y + delta / 120f * h * 0.2f)));
                return;
            }
            if (Math.Sign(turn) != Math.Sign(delta)) turn = 0;
            turn += delta; int by = -(turn / 120); turn %= 120;
            if (by == 0) return;
            int from = target >= 0 ? target : strip.Find.Page, to = Math.Max(0, Math.Min(strip.Find.PageCount - 1, from + by * strip.PageStep));
            to -= to % strip.PageStep;
            if (to == from) return;
            if (target < 0) { zoom = (double)View.Get(picture, "zoom"); offset = (PointF)View.Get(picture, "offset"); }
            target = to; down = by > 0; asked = -1; Track();
        }

        // 도구 모음이 갱신될 때마다(0.1초): 앞 쪽을 그리는 동안 더 굴린 만큼은 모아서 한 번에 간다
        public void Track()
        {
            if (target < 0 || strip.Busy) return;
            if (!Applies) { target = -1; return; }
            if (strip.Find.Page != target && asked != target) { asked = target; strip.Jump(target + 1); if (strip.Busy || strip.Find.Page != target) return; }
            if (strip.Find.Page == target && zoom > 1.001)
            {   // 확대해 보던 크기 그대로, 아래로 넘겼으면 맨 위부터·위로 넘겼으면 맨 아래부터
                View.Set(picture, "zoom", zoom); View.Set(picture, "offset", offset);
                var s = (RectangleF)View.Get(picture, "Shown");
                View.Call(picture, "PositionImage", s.X, down ? 0f : picture.ClientSize.Height - s.Height);
            }
            target = asked = -1;
        }

        // '휠로 확대' 안내 글을 지금 동작에 맞춘다
        public string Say(string t)
        {
            if (string.IsNullOrEmpty(t) || !Applies) return t;
            return t.Replace("◀ ▶로 쪽 넘김 · 휠로 확대", "◀ ▶·휠로 쪽 넘김 · Ctrl+휠로 확대").Replace("휠·Ctrl+휠로도", "Ctrl+휠로도").Replace(" · 휠로 확대", " · 휠로 쪽 넘김 · Ctrl+휠로 확대");
        }
    }
}