using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.21.0 엑셀 제목 줄 고정. 파일에 '틀 고정'이 저장돼 있으면 그대로 쓰고, 없으면 사용자가 줄을 눌러 고른다(짐작하지 않음).
    // 표 그림은 그대로 두고, 고정한 줄·칸을 같은 그림·같은 비율로 자리만 옮겨 덧그린다 → 확대·가로 이동에도 칸이 어긋나지 않음.
    // 끄기: 설정 → 미리보기 → 미리보기 추가 기능, 또는 data\kankanview.txt 에 freeze=0
    sealed class Freeze
    {
        // 조각: Clip = 화면에서 그릴 자리, Shown = 그 조각을 그릴 때의 그림 전체 자리. 뒤의 것이 앞의 것을 덮는다. 첫 조각 = 원래 그림
        public struct Tile { public RectangleF Clip, Shown, Full; }      // Full = 끌어도 안 바뀌는 조각 전체(한 번 그려 두고 옮기기만)

        static readonly Dictionary<string, int> chosen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);     // 파일|시트 → 0 = 풀림, n = 1~n줄 고정. 없으면 파일에 저장된 대로. 칸칸을 끌 때까지 기억
        readonly Strip strip; readonly PictureBox picture;
        public readonly Control Button;
        public bool Picking { get; private set; }
        int hover; string at, asked;
        public static string Cost = "";         // 마지막 그리기에 걸린 시간(칸칸 그림 + 고정한 줄), 시험용

        public Freeze(Strip s)
        {
            strip = s; picture = (PictureBox)View.Get(s.Panel, "picture");
            Button = s.MakeButton("제목 줄 고정", "표를 내려도 제목 줄이 맨 위에 남아 있게 해요. 엑셀에서 틀 고정을 해 둔 파일은 저절로 고정돼요.", Press);
        }

        bool Here { get { return Prefs.On("freeze") && strip.Find.IsSheet && picture.Visible && picture.Image != null; } }
        string Key { get { return strip.Find.SheetFile + "|" + strip.Find.Page; } }
        XlsxStyle.Layout Now
        {
            get
            {
                if (!Here || !strip.Find.CanSheet) return null;
                var l = XlsxStyle.LayoutOf(strip.Find.SheetFile, strip.Find.Page); var im = picture.Image;
                return l != null && Math.Abs((double)im.Width / im.Height - (double)l.W / l.H) < 0.01 * l.W / l.H ? l : null;      // 파일이 바뀌어 그림과 안 맞는 정보는 안 씀
            }
        }

        public string Off()
        {
            if (!strip.Find.CanSheet) return "옛 엑셀 파일(.xls)에서는 쓸 수 없어요.";
            return Now == null ? "표를 읽는 중이에요." : null;
        }

        // 지금 고정할 줄(a~b)과 칸(c~d). 없으면 0
        bool Range(XlsxStyle.Layout l, out int a, out int b, out int c, out int d)
        {
            a = b = c = d = 0; int n;
            if (l == null || Picking) return false;
            if (chosen.TryGetValue(Key, out n)) { if (n > 0) { a = 1; b = Math.Min(n, l.Rows); } }
            else
            {
                if (l.FrozenRows > 0 && l.TopRow + l.FrozenRows - 1 <= l.Rows) { a = l.TopRow; b = a + l.FrozenRows - 1; }
                if (l.FrozenCols > 0 && l.LeftCol + l.FrozenCols - 1 <= l.Cols) { c = l.LeftCol; d = c + l.FrozenCols - 1; }
            }
            return a > 0 || c > 0;
        }
        public bool On { get { int a, b, c, d; return Range(Now, out a, out b, out c, out d); } }

        public void Track()
        {
            bool here = Here;
            if (Button.Visible != here) Button.Visible = here;
            string now = here ? Key : null;
            if (piecesOf != null && (picture.Image != piecesOf || !here)) Forget();
            if (now != at) { at = now; if (Picking) Stop(); }
            if (here && strip.Find.CanSheet && !Prefs.On("xlsxstyle") && asked != now)
            {   // 셀 서식 보기를 꺼 둔 사람: 줄 자리만 따로 읽음
                asked = now; string file = strip.Find.SheetFile; int sheet = strip.Find.Page;
                ThreadPool.QueueUserWorkItem(delegate { try { XlsxStyle.Cells(file, sheet); } catch (Exception e) { View.Log("틀 고정: " + e.Message); } });
            }
        }

        void Press()
        {
            var l = Now; if (l == null) return;
            if (Picking) { Stop(); return; }
            bool saved = l.FrozenRows > 0 || l.FrozenCols > 0;
            if (!On && !saved) { Pick(); return; }
            var menu = Menus.New(); int n; bool mine = chosen.TryGetValue(Key, out n);
            if (saved) Menus.Add(menu, "파일에 저장된 대로 고정 (" + (l.FrozenRows > 0 ? l.TopRow + l.FrozenRows - 1 + "줄까지" : "") + (l.FrozenRows > 0 && l.FrozenCols > 0 ? " · " : "") + (l.FrozenCols > 0 ? XlsxStyle.ColumnName(l.LeftCol + l.FrozenCols - 1) + "열까지" : "") + ")", () => { Choose(-1); }).Checked = !mine;
            Menus.Add(menu, "줄을 눌러서 고정…" + (mine && n > 0 ? " (지금 " + n + "줄까지)" : ""), Pick).Checked = mine && n > 0;
            Menus.Add(menu, "고정 풀기", () => { Choose(0); }).Checked = mine && n == 0;
            Menus.Show(menu, strip, Button);
        }
        void Choose(int n) { lock (chosen) { if (n < 0) chosen.Remove(Key); else chosen[Key] = n; } if (strip.Find.CanSheet && XlsxStyle.StartOf(strip.Find.SheetFile, strip.Find.Page) > 1) XlsxStyle.Again(strip.Find.SheetFile, strip.Find.Page); Done(); }
        void Pick()
        {
            if (Now == null) return;
            Picking = true; hover = 0; picture.Cursor = Cursors.Hand; Done();
        }
        void Stop()
        {
            Picking = false; hover = 0;
            try { View.Call(picture, "UpdateCursor", (RectangleF)View.Get(picture, "Shown")); } catch { picture.Cursor = Cursors.Default; }
            Done();
        }
        // 사람이 고른 제목 줄 수(60줄씩 넘겨 볼 때도 그 줄은 남겨 그림)
        public static int RowsOf(string path, int sheet) { int n; lock (chosen) return chosen.TryGetValue(path + "|" + sheet, out n) ? n : 0; }
        void Done() { picture.Invalidate(); if (!strip.IsDisposed) strip.Sync(); }
        public string Say { get { return !Picking ? "" : hover > 0 ? hover + "줄까지 고정할까요? 누르면 고정돼요 · Esc 그만" : "고정할 마지막 제목 줄을 눌러 주세요 · Esc 그만"; } }

        // 줄 고르는 동안의 마우스·Esc (칸칸의 끌기보다 먼저 받음)
        public bool Filter(ref Message m)
        {
            if (!Picking) return false;
            if (m.Msg == 0x100 && (Keys)(int)m.WParam == Keys.Escape) { Stop(); return true; }
            if (!picture.IsHandleCreated || m.HWnd != picture.Handle || m.Msg < 0x200 || m.Msg > 0x203) return false;
            var l = Now; if (l == null) { Stop(); return false; }
            var s = (RectangleF)View.Get(picture, "Shown"); float y = (unchecked((short)(m.LParam.ToInt64() >> 16)) - s.Y) * l.H / s.Height;
            int row = 0; for (int r = 1; r <= l.Rows; r++) if (y >= l.RowY[r] && y < l.RowY[r + 1]) row = r;
            if (row != hover) { hover = row; Done(); }
            if (m.Msg == 0x201 && row > 0) { Choose(row); Stop(); }
            return true;
        }

        // null = 옮겨 그릴 것 없음
        public List<Tile> Tiles()
        {
            var l = Now; int a, b, c, d;
            if (!Range(l, out a, out b, out c, out d)) return null;
            var s = (RectangleF)View.Get(picture, "Shown"); Size v = picture.ClientSize;
            float kx = s.Width / l.W, ky = s.Height / l.H;
            var rows = Segments(s.Y, ky, l.RowY, a, b, v.Height); var cols = Segments(s.X, kx, l.ColX, c, d, v.Width);
            if (rows.Count == 0 && cols.Count == 0) return null;
            float x1 = Math.Max(0, s.X), x2 = Math.Min(v.Width, s.Right), y1 = Math.Max(0, s.Y), y2 = Math.Min(v.Height, s.Bottom);
            var made = new List<Tile> { new Tile { Clip = new RectangleF(0, 0, v.Width, v.Height), Shown = s } };
            foreach (var r in rows) made.Add(new Tile { Clip = RectangleF.FromLTRB(x1, r[0], x2, r[1]), Shown = new RectangleF(s.X, s.Y + r[2], s.Width, s.Height), Full = new RectangleF(s.X, r[0], s.Width, r[1] - r[0]) });
            foreach (var q in cols) made.Add(new Tile { Clip = RectangleF.FromLTRB(q[0], y1, q[1], y2), Shown = new RectangleF(s.X + q[2], s.Y, s.Width, s.Height), Full = new RectangleF(q[0], s.Y, q[1] - q[0], s.Height) });
            foreach (var r in rows) foreach (var q in cols) made.Add(new Tile { Clip = RectangleF.FromLTRB(q[0], r[0], q[1], r[1]), Shown = new RectangleF(s.X + q[2], s.Y + r[2], s.Width, s.Height), Full = RectangleF.FromLTRB(q[0], r[0], q[1], r[1]) });
            return made;
        }
        // 한 방향: 머리(A·B·C / 1·2·3)와 고정한 구간 → {화면 시작, 화면 끝, 옮긴 거리}. 화면의 70%를 넘으면 내용이 안 보이므로 고정하지 않음
        static List<float[]> Segments(float start, float k, int[] edge, int from, int to, int view)
        {
            var made = new List<float[]>(); if (start >= -0.01f) return made;
            float head = edge[1] * k, size = from > 0 ? (edge[to + 1] - edge[from]) * k : 0;
            if (head + size > view * 0.7f) return made;
            made.Add(new[] { 0f, head, -start });
            float natural = from > 0 ? start + edge[from] * k : 0;
            if (from > 0 && natural < head) made.Add(new[] { head, head + size, head - natural });
            return made;
        }

        // 큰 표 그림을 줄여 그리는 일이 느려(조각마다 10ms쯤) 그림·확대가 그대로면 한 번 그린 조각을 다시 쓴다
        readonly Dictionary<string, Bitmap> pieces = new Dictionary<string, Bitmap>(); Image piecesOf; float piecesWidth;
        public void Forget() { foreach (var b in pieces.Values) b.Dispose(); pieces.Clear(); piecesOf = null; }
        Bitmap Piece(Image im, Tile t, Point o)
        {
            if (im != piecesOf || Math.Abs(t.Shown.Width - piecesWidth) > 0.01f || pieces.Count > 40) { Forget(); piecesOf = im; piecesWidth = t.Shown.Width; }
            var size = new Size((int)Math.Ceiling(t.Full.Right) - o.X, (int)Math.Ceiling(t.Full.Bottom) - o.Y);
            if (size.Width < 1 || size.Height < 1 || (long)size.Width * size.Height > 12000000) return null;
            float x = t.Shown.X - o.X, y = t.Shown.Y - o.Y; string key = size + "|" + Math.Round(x * 16) + "|" + Math.Round(y * 16); Bitmap b;
            if (pieces.TryGetValue(key, out b)) return b;
            b = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(im, new RectangleF(x, y, t.Shown.Width, t.Shown.Height)); }
            return pieces[key] = b;
        }

        // 원래 그림이 그려진 뒤에 부른다
        public void Draw(Graphics g)
        {
            var im = picture.Image; if (im == null) return;
            var tiles = Tiles();
            if (tiles != null)
            {
                var saved = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;       // 칸칸 PaintBody 와 같은 그리기 → 글자 모양·자리가 똑같음
                foreach (var t in tiles.Skip(1))
                {
                    g.SetClip(t.Clip); var o = new Point((int)Math.Floor(t.Full.X), (int)Math.Floor(t.Full.Y)); var made = Piece(im, t, o);
                    if (made != null) g.DrawImage(made, new Rectangle(o, made.Size), 0, 0, made.Width, made.Height, GraphicsUnit.Pixel);
                    else { g.FillRectangle(Brushes.White, t.Clip); g.DrawImage(im, t.Shown); }
                }
                g.Restore(saved);
                Color line = Color.FromArgb(110, 120, 135);
                using (var p = new Pen(line, 1.5f))
                {
                    var last = tiles[tiles.Count - 1].Clip; var first = tiles[1].Clip;
                    bool down = first.Width >= last.Width && first.X <= last.X && tiles.Skip(1).Any(t => t.Shown.Y > tiles[0].Shown.Y), side = tiles.Skip(1).Any(t => t.Shown.X > tiles[0].Shown.X);
                    if (down) { float y = tiles.Skip(1).Where(t => t.Shown.Y > tiles[0].Shown.Y).Max(t => t.Clip.Bottom); g.DrawLine(p, Math.Max(0, tiles[0].Shown.X), y, Math.Min(picture.ClientSize.Width, tiles[0].Shown.Right), y); }
                    if (side) { float x = tiles.Skip(1).Where(t => t.Shown.X > tiles[0].Shown.X).Max(t => t.Clip.Right); g.DrawLine(p, x, Math.Max(0, tiles[0].Shown.Y), x, Math.Min(picture.ClientSize.Height, tiles[0].Shown.Bottom)); }
                }
            }
            if (!Picking || hover == 0) return;
            var l = Now; if (l == null) return;
            var s = (RectangleF)View.Get(picture, "Shown"); float bottom = s.Y + l.RowY[hover + 1] * s.Height / l.H, top = s.Y + l.RowY[1] * s.Height / l.H;
            using (var b = new SolidBrush(Color.FromArgb(70, 30, 120, 255))) g.FillRectangle(b, s.X, top, s.Width, bottom - top);
            using (var p = new Pen(Color.FromArgb(20, 90, 220), 2.5f)) g.DrawLine(p, s.X, bottom, s.Right, bottom);
        }
        public bool Drawing { get { return Picking || On; } }

        // 시험용
        public string State()
        {
            var l = Now; int a, b, c, d; bool on = Range(l, out a, out b, out c, out d); var t = Tiles();
            return "고정=" + on + " 줄" + a + "-" + b + " 칸" + c + "-" + d + " 고르는 중=" + Picking + " 단추=" + Button.Visible + " 저장된 틀=" + (l == null ? "-" : l.TopRow + "+" + l.FrozenRows + "/" + l.LeftCol + "+" + l.FrozenCols) + " 조각=" + (t == null ? 0 : t.Count) + " 그림자리=" + View.Get(picture, "Shown");
        }
        public Point TestRow(int row) { var l = Now; var s = (RectangleF)View.Get(picture, "Shown"); return new Point((int)(s.X + 60 * s.Width / l.W), (int)(s.Y + (l.RowY[row] + l.RowY[row + 1]) / 2f * s.Height / l.H)); }
        public void TestChoose(int n) { Choose(n); }
    }

    // 칸칸 스킨을 입힌 펼침 목록
    static class Menus
    {
        public static ContextMenuStrip Last;
        public static ContextMenuStrip New()
        {
            var m = (ContextMenuStrip)View.Call(View.KK.GetType("KanKan.MainForm"), "CreateSkinMenu"); m.ShowItemToolTips = true; m.ShowCheckMargin = true; m.ShowImageMargin = false;
            m.Closed += (s, e) => { if (View.Main.IsHandleCreated) View.Main.BeginInvoke((Action)(() => { if (!m.IsDisposed) m.Dispose(); })); };
            return Last = m;
        }
        public static ToolStripMenuItem Add(ContextMenuStrip m, string text, Action click)
        {
            var i = new ToolStripMenuItem(text.Replace("&", "&&")) { Enabled = click != null };
            if (click != null) i.Click += (s, e) => { try { click(); } catch (Exception ex) { View.Log("menu: " + ex); } };
            m.Items.Add(i); return i;
        }
        public static void Show(ContextMenuStrip m, Strip strip, Control button) { var r = strip.RectOf(button); m.Show(strip, new Point(r.X, r.Bottom + 2)); }
    }
}
