using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace KanKan
{
    // 12/8 검색 창 필터: 둥근 알약 모양 '이름표 + 고른 값 + ∨'. 속은 그대로 ComboBox라 키보드·선택 동작은 같음.
    // 고대비 모드에서는 Windows 기본 모양을 씀.
    internal sealed class PillCombo : ComboBox
    {
        private bool hover;

        internal PillCombo(string caption, string[] items)
        {
            AccessibleName = caption;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            Items.AddRange(items);
            if (!SystemInformation.HighContrast)
            {
                DrawMode = DrawMode.OwnerDrawFixed;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }
        }

        private int TextWidth(string text) { return TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }

        internal void Fit()
        {
            int widest = 0;
            foreach (object item in Items) widest = Math.Max(widest, TextWidth(item.ToString()));
            if (DrawMode == DrawMode.OwnerDrawFixed) ItemHeight = Font.Height + 10;
            Width = widest + TextWidth(AccessibleName) + Font.Height * 3;
            DropDownWidth = Width;
        }

        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
        protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintPill(e.Graphics); }); }

        private void PaintPill(Graphics g)
        {
            Color field = ExplorerTheme.Field;
            using (var back = new SolidBrush(Parent == null ? ExplorerTheme.Surface : Parent.BackColor)) g.FillRectangle(back, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var fill = new SolidBrush(hover ? ExplorerTheme.Hover : field)) RoundedChrome.Fill(g, fill, box, 8);
            using (var edge = new Pen(Focused || hover || DroppedDown ? ExplorerTheme.Accent(0) : ExplorerTheme.Divider)) RoundedChrome.Stroke(g, edge, box, 8);
            Color under = hover ? ExplorerTheme.Hover : field;
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            int pad = Font.Height * 2 / 3, caption = TextWidth(AccessibleName);
            TextRenderer.DrawText(g, AccessibleName, Font, new Rectangle(pad, 0, caption, Height), TodayColors.Ensure(ExplorerTheme.MutedText, under, 4.5), flags);
            int at = pad + caption + Font.Height / 2;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(at, 0, Math.Max(0, Width - at - Font.Height), Height),
                TodayColors.Ensure(ExplorerTheme.Text, under, 4.5), flags | TextFormatFlags.EndEllipsis);
            float x = Width - pad - 8, y = Height / 2f - 2;
            using (var chevron = new Pen(TodayColors.Ensure(ExplorerTheme.MutedText, under, 3), 1.6f))
                g.DrawLines(chevron, new[] { new PointF(x, y), new PointF(x + 4, y + 4), new PointF(x + 8, y) });
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool on = (e.State & DrawItemState.Selected) != 0;
            Color under = on ? ExplorerTheme.Tab : ExplorerTheme.Field;
            using (var back = new SolidBrush(under)) e.Graphics.FillRectangle(back, e.Bounds);
            TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, new Rectangle(e.Bounds.X + Font.Height * 2 / 3, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height),
                TodayColors.Ensure(ExplorerTheme.Text, under, 4.5), TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // 켜짐/꺼짐이 보이는 알약 버튼(미리보기). 속은 CheckBox.
    internal sealed class PillToggle : CheckBox
    {
        private bool hover;

        internal PillToggle()
        {
            Appearance = Appearance.Button;
            FlatStyle = FlatStyle.Flat;
            if (!SystemInformation.HighContrast)
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public override Size GetPreferredSize(Size proposed)
        {
            int text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            return new Size(text + Font.Height * 3, Math.Max(MinimumSize.Height, Font.Height + 16));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
            SafePaint.Run(this, e.Graphics, delegate { PaintPill(e.Graphics); });
        }

        private void PaintPill(Graphics g)
        {
            using (var back = new SolidBrush(Parent == null ? ExplorerTheme.Surface : Parent.BackColor)) g.FillRectangle(back, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Color under = Checked ? ExplorerTheme.Tab : hover ? ExplorerTheme.Hover : ExplorerTheme.Field;
            using (var fill = new SolidBrush(under)) RoundedChrome.Fill(g, fill, box, 8);
            using (var edge = new Pen(Checked || Focused || hover ? ExplorerTheme.Accent(0) : ExplorerTheme.Divider)) RoundedChrome.Stroke(g, edge, box, 8);
            int pad = Font.Height * 2 / 3, dot = Math.Max(7, Font.Height / 2);
            var spot = new Rectangle(pad, (Height - dot) / 2, dot, dot);
            if (Checked) using (var mark = new SolidBrush(ExplorerTheme.Accent(0))) g.FillEllipse(mark, spot);
            else using (var ring = new Pen(TodayColors.Ensure(ExplorerTheme.MutedText, under, 3), 1.4f)) g.DrawEllipse(ring, spot);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(pad + dot, 0, Width - pad - dot, Height), TodayColors.Ensure(ExplorerTheme.Text, under, 4.5),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // 창 제목 줄·테두리 색을 스킨에 맞춤(Windows 11). 더 예전 Windows는 어두운 스킨의 제목 줄만 바뀌거나 그대로.
    internal static class TitleBar
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        private const int WindowsDefault = -1;
        internal static int LastResult;   // 마지막 제목 줄 색 적용 결과(0 = 됨)

        internal static void Match(Form form)
        {
            form.HandleCreated -= Created;
            form.HandleCreated += Created;
            if (form.IsHandleCreated) Paint(form);
        }

        private static void Created(object sender, EventArgs e) { Paint((Form)sender); }

        private static void Paint(Form form)
        {
            bool high = SystemInformation.HighContrast;
            Set(form, 20, !high && ExplorerTheme.IsDark ? 1 : 0);                      // 어두운 제목 줄(단추 색)
            LastResult = Set(form, 35, high ? WindowsDefault : Ref(ExplorerTheme.Tab));   // 바탕
            Set(form, 36, high ? WindowsDefault : Ref(TodayColors.Ensure(ExplorerTheme.Text, ExplorerTheme.Tab, 4.5)));
            Set(form, 34, high ? WindowsDefault : Ref(ExplorerTheme.Mark));               // 테두리
        }

        private static int Ref(Color c) { return c.R | c.G << 8 | c.B << 16; }
        private static int Set(Form form, int attribute, int value)
        {
            try { return DwmSetWindowAttribute(form.Handle, attribute, ref value, 4); }
            catch (DllNotFoundException) { return -1; }
            catch (EntryPointNotFoundException) { return -1; }
        }
    }

    // 긴 폴더 경로는 가운데를 …로 줄여 한 줄에(끝의 폴더 이름이 보이게)
    internal sealed class PathLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.PathEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // '이 폴더 안에서만 찾기': 고른 폴더를 뒤에서 직접 훑음(색인에 없는 USB·네트워크 폴더도 됨).
    // PC 색인과 같이 숨김·시스템은 빼고, 바로가기식 폴더(정션)는 따라가지 않음. 읽기만 하고 저장 안 함.
    internal sealed class FolderScan
    {
        internal const int Limit = 500000;
        private volatile SearchEntry[] snapshot = new SearchEntry[0];
        private volatile int seen, failed;
        private volatile bool done, stopped;
        internal readonly string Folder;
        internal SearchEntry[] Snapshot { get { return snapshot; } }
        internal int Seen { get { return seen; } }
        internal int Failed { get { return failed; } }
        internal bool Done { get { return done; } }
        internal DateTime Finished = DateTime.MaxValue;

        internal FolderScan(string folder)
        {
            Folder = folder;
            new System.Threading.Thread(Work) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        internal void Cancel() { stopped = true; }

        private void Work()
        {
            var found = new List<SearchEntry>();
            var waiting = new Stack<string>();
            waiting.Push(Folder);
            DateTime publishAt = DateTime.UtcNow.AddMilliseconds(300);
            while (waiting.Count > 0 && !stopped && found.Count < Limit)
            {
                try
                {
                    foreach (FileSystemInfo info in new DirectoryInfo(waiting.Pop()).EnumerateFileSystemInfos())
                    {
                        if (stopped || found.Count >= Limit) break;
                        try
                        {
                            FileAttributes attributes = info.Attributes;
                            if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                            FileInfo file = info as FileInfo;
                            found.Add(new SearchEntry(info.FullName, file == null ? -1 : file.Length, info.LastWriteTimeUtc));
                            if (file == null && (attributes & FileAttributes.ReparsePoint) == 0) waiting.Push(info.FullName);
                        }
                        catch (Exception) { failed++; }   // 뒤 스레드에서 못 잡은 오류는 프로그램을 꺼뜨림
                    }
                }
                catch (Exception) { failed++; }
                seen = found.Count;
                // 훑는 중에도 지금까지 것을 보여 줌(간격은 점점 벌림)
                if (DateTime.UtcNow >= publishAt)
                {
                    snapshot = found.ToArray();
                    publishAt = DateTime.UtcNow.AddMilliseconds(Math.Max(500, found.Count / 200));
                }
            }
            if (stopped) return;
            snapshot = found.ToArray();
            Finished = DateTime.UtcNow;
            done = true;
        }
    }
}
