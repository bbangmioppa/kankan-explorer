using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.23.0 옛날식 부품(고르기 상자·체크·동그라미·글자 칸·숫자 칸·밀대·스크롤 막대·풍선 도움말·알림 창)을 스킨에 맞는 모양으로.
    // 원인: 본체 창들이 윈도우 기본 부품을 그대로 써서 스킨과 상관없이 흰 테두리·흰 단추로 보였다.
    // 방법: 부품은 그대로 두고 '그리기'만 바꾼다. 누르기·키보드·휠·기본 단추·Esc 는 전부 원래 부품이 한다. 켜고 끄기: kankanview.txt 의 dress
    static class Dress
    {
        static readonly ConditionalWeakTable<object, object> done = new ConditionalWeakTable<object, object>();
        static readonly List<object> keep = new List<object>();
        static Timer timer;
        public static bool On { get { return Prefs.On("dress") && !SystemInformation.HighContrast; } }
        static bool Once(object o) { object x; if (done.TryGetValue(o, out x)) return false; done.Add(o, o); return true; }

        public static void Install()
        {
            if (!On) return;
            Application.EnterThreadModal += (s, e) => { try { Look(); } catch (Exception ex) { View.Log("부품: " + ex); } };      // 창이 보이기 바로 전
            timer = new Timer { Interval = 150 }; timer.Tick += (s, e) => { try { Look(); } catch (Exception ex) { View.Log("부품: " + ex); } }; timer.Start();
            MsgSkin.Install();
        }
        static int tick;
        static void Look()
        {
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) if (!f.IsDisposed) Walk(f);
            if (tick++ % 3 == 0) Tips.Look();
        }
        static void Walk(Control c)
        {
            if (Once(c))
            {
                try { One(c); } catch (Exception e) { View.Log("부품 " + c.GetType().Name + ": " + e.Message); }
                c.ControlAdded += (s, e) => { if (e.Control is Slim || e.Control is Knob) return; if (c.IsHandleCreated) try { c.BeginInvoke(new Action(() => { if (!e.Control.IsDisposed) Walk(e.Control); })); } catch { } };
                foreach (Control k in c.Controls.Cast<Control>().ToList()) Walk(k);
            }
        }

        static void One(Control c)
        {
            var t = c.GetType();
            if (c is Slim || c is Knob || c is Strip || c.FindForm() is BigWin && !(c is ComboBox)) return;
            var combo = c as ComboBox; if (combo != null) { if (t.Name != "PillCombo") { if (combo.FindForm() != null && combo.FindForm().GetType().Name == "SkinDialog" && combo.DrawMode == DrawMode.Normal) Later(combo); else Combo(combo); } return; }
            var check = c as CheckBox; if (check != null) { if (t == typeof(CheckBox) && check.Appearance == Appearance.Normal) { check.Paint += (s, e) => Tick(e.Graphics, check, false, check.CheckState); check.Invalidate(); } return; }
            var radio = c as RadioButton; if (radio != null) { if (t == typeof(RadioButton) && radio.Appearance == Appearance.Normal) { radio.Paint += (s, e) => Tick(e.Graphics, radio, true, radio.Checked ? CheckState.Checked : CheckState.Unchecked); radio.Invalidate(); } return; }
            var num = c as NumericUpDown; if (num != null) { Number(num); return; }
            var track = c as TrackBar; if (track != null) { new Over(track, g => Rail(g, track), 0x200, 0x201, 0x202, 0x100, 7, 8, 0x405); return; }
            var button = c as Button; if (button != null) { if (t == typeof(Button) && button.Image == null && button.BackgroundImage == null && button.Text.Length > 0) { button.Paint += (s, e) => Push(e.Graphics, button); button.Invalidate(); } return; }
            var box = c as TextBoxBase;
            if (box != null)
            {
                if (box.BorderStyle != BorderStyle.None) { if (!box.Multiline && box is TextBox && !(c.Parent is NumericUpDown)) Field(box); else new Rim(box); }
                if (box.Multiline) Slim.For(box);
                return;
            }
            if (t.Name == "SkinFileList") return;                                                       // 파일 목록은 본체가 이미 스킨 막대를 씀
            var list = c as ListBox; if (list != null) { Rows(list); if (list.BorderStyle != BorderStyle.None) new Rim(list); Slim.For(list); return; }
            var lv = c as ListView; if (lv != null) { if (lv.BorderStyle != BorderStyle.None) new Rim(lv); Slim.For(lv); Heads(lv); return; }
            var bar = c as ScrollBar; if (bar != null) { if (c.Parent is DataGridView) GridBar(bar); return; }
            var tree = c as TreeView; if (tree != null) { EventHandler skin = (s, e) => { if (!Theme.Dark) ListRim.Theming(tree.Handle); }; tree.HandleCreated += skin; tree.BackColorChanged += skin; if (tree.IsHandleCreated) skin(null, null); if (tree.BorderStyle != BorderStyle.None) new Rim(tree); Slim.For(tree); return; }
            var pan = c as ScrollableControl; if (pan != null && pan.AutoScroll && !(c is Form)) Slim.For(pan);
        }

        // v1.24.0 전체 검색 결과 표의 흰 스크롤 막대: 움직임은 원래 막대가 하고 그림만 덮음
        static void GridBar(ScrollBar b)
        {
            Action theme = () => ListRim.Theming(b.Handle); b.HandleCreated += (s, e) => theme(); if (b.IsHandleCreated) theme(); bool tall = b is VScrollBar;
            Action<Graphics> draw = g =>
            {
                var grid = (DataGridView)b.Parent; Color back = grid.BackgroundColor.A == 255 ? grid.BackgroundColor : Theme.Surface; g.Clear(back); int range = b.Maximum - b.Minimum + 1, page = b.LargeChange, room = (tall ? b.Height : b.Width) - 4; if (range <= 0 || page >= range) return;
                int len = Math.Max(24, (int)((long)room * page / range)), at = 2 + (int)((long)(room - len) * Math.Min(range - page, b.Value - b.Minimum) / (range - page)); bool hot = Over_(b); float z = hot ? 8 : 6, m = ((tall ? b.Width : b.Height) - z) / 2f; Color k = Slim.Thumb(back, hot); Box(g, tall ? new RectangleF(m, at, z, len) : new RectangleF(at, m, len, z), z / 2, k, k, 1);
            };
            new Over(b, draw, 0xE0, 0xE6, 0xE9, 0x200, 0x201, 0x202, 0x2A3, 5); b.ValueChanged += (s, e) => { if (b.IsHandleCreated) using (var g = b.CreateGraphics()) draw(g); };
            var host = b.Parent; host.Paint += (s, e) => { var v = host.Controls.OfType<VScrollBar>().FirstOrDefault(x => x.Visible); var h = host.Controls.OfType<HScrollBar>().FirstOrDefault(x => x.Visible); if (v != null && h != null) using (var n = new SolidBrush(((DataGridView)host).BackgroundColor)) e.Graphics.FillRectangle(n, v.Left, h.Top, v.Width, h.Height); };
        }
        // 폴더 안 목록의 흰 머리글 줄. 줄 내용은 원래대로 그림
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b);
        static void Heads(ListView v)
        {
            if (v.OwnerDraw || v.View != System.Windows.Forms.View.Details || v.HeaderStyle == ColumnHeaderStyle.None) return; Action theme = () => SetWindowTheme(SendMessage(v.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero), Theme.Dark ? "DarkMode_ItemsView" : "ItemsView", null); v.HandleCreated += (s, e) => theme(); if (v.IsHandleCreated) theme();
            v.OwnerDraw = true; v.DrawItem += (s, e) => e.DrawDefault = true; v.DrawSubItem += (s, e) => e.DrawDefault = true;
            v.DrawColumnHeader += (s, e) =>
            {
                Color back = v.BackColor.A == 255 ? v.BackColor : Theme.Surface, face = Theme.Mix(back, Theme.Text, 0.08); using (var b = new SolidBrush(face)) e.Graphics.FillRectangle(b, e.Bounds); using (var p = new Pen(Strip.EdgeOn(back))) { e.Graphics.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 5); e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1); }
                TextRenderer.DrawText(e.Graphics, e.Header.Text, v.Font, Rectangle.Inflate(e.Bounds, -6, 0), Strip.Ink(Theme.Text, face), Line | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : e.Header.TextAlign == HorizontalAlignment.Center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
            };
        }

        // 스킨 창의 색 견본은 KanKanPlus 가 조금 뒤에 붙인다. 먼저 손대면 견본이 안 붙으므로 기다렸다가(길어야 0.9초) 입힘
        static void Later(ComboBox c) { int n = 0; var t = new Timer { Interval = 60 }; t.Tick += (s, e) => { if (c.IsDisposed) { t.Dispose(); return; } if (c.DrawMode == DrawMode.Normal && ++n < 15) return; t.Dispose(); try { Combo(c); } catch (Exception ex) { View.Log("부품 ComboBox: " + ex.Message); } }; t.Start(); }

        // ── 공통 색 ──
        public static Color Back(Control c) { for (var p = c.Parent; p != null; p = p.Parent) if (p.BackColor.A == 255) return p.BackColor; return Theme.Surface; }
        public static Color Glow(Color back) { return Strip.Contrast(Theme.Accent, back) >= 3 ? Theme.Accent : Nudge(Theme.Accent, back, 3); }     // 바탕과 헷갈리지 않는 강조색
        public static Color Nudge(Color c, Color back, double min) { Color to = Strip.Best(back); for (double t = 0.08; t <= 1; t += 0.08) { var x = Theme.Mix(c, to, t); if (Strip.Contrast(x, back) >= min) return x; } return to; }
        public static float K(Control c) { return Math.Max(1f, c.Font.Height / 15f); }
        const TextFormatFlags Line = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        public static void Box(Graphics g, RectangleF r, float rad, Color face, Color edge, float pen)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(r, rad)) { using (var b = new SolidBrush(face)) g.FillPath(b, p); using (var n = new Pen(edge, pen)) g.DrawPath(n, p); }
        }
        public static void Chevron(Graphics g, float x, float y, float k, Color ink, int way)      // 0 아래 1 위 2 왼쪽 3 오른쪽
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; float a = 4 * k, b = 2 * k;
            var p = way == 0 ? new[] { new PointF(x - a, y - b), new PointF(x, y + b), new PointF(x + a, y - b) } : way == 1 ? new[] { new PointF(x - a, y + b), new PointF(x, y - b), new PointF(x + a, y + b) } : way == 2 ? new[] { new PointF(x + b, y - a), new PointF(x - b, y), new PointF(x + b, y + a) } : new[] { new PointF(x - b, y - a), new PointF(x + b, y), new PointF(x - b, y + a) };
            using (var n = new Pen(ink, 1.7f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(n, p);
        }
        static bool Over_(Control c) { return c.Enabled && c.IsHandleCreated && c.Visible && c.ClientRectangle.Contains(c.PointToClient(Cursor.Position)); }

        // ── 고르기 상자 ──
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct RC { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct CBI { public int Size; public RC Item, Button; public int State; public IntPtr Combo, Edit, List; }
        [DllImport("user32.dll")] static extern bool GetComboBoxInfo(IntPtr h, ref CBI i);
        static readonly MethodInfo setStyle = typeof(Control).GetMethod("SetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
        static void Combo(ComboBox c)
        {
            if (c.DropDownStyle == ComboBoxStyle.Simple) return;
            bool own = c.DrawMode != DrawMode.Normal; float k = K(c); int was = c.Height, row = (int)Math.Round(25 * k), high = (int)Math.Round(22 * k);
            setStyle.Invoke(c, new object[] { ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true });
            if (!own)
            {
                c.DrawMode = DrawMode.OwnerDrawFixed; bool fresh = !c.IsHandleCreated && !TestOldList; if (fresh) c.DropDownHeight = Tall(c, row);   // 만들어진 뒤에 바꾸면 목록을 통째로 다시 만듦
                if (fresh && c.Items.Count > 3 && !c.Sorted && LongList.Make(c, () => c.ItemHeight = high)) { } else c.ItemHeight = high; c.DrawItem += (s, e) => Item(c, e);
            }
            else new PickEar(c);
            Action rows = () => { if (!own && c.IsHandleCreated) { SendMessage(c.Handle, 0x153, IntPtr.Zero, (IntPtr)row); c.DropDownHeight = Tall(c, row); SendMessage(c.Handle, 0x153, IntPtr.Zero, (IntPtr)row); } };
            if (c.Dock == DockStyle.None && !(c.Parent is FlowLayoutPanel) && !(c.Parent is TableLayoutPanel) && c.Height > was) c.Top -= (c.Height - was) / 2;
            c.HandleCreated += (s, e) => rows(); rows();
            c.DropDown += (s, e) => { rows(); var i = new CBI { Size = Marshal.SizeOf(typeof(CBI)) }; if (GetComboBoxInfo(c.Handle, ref i) && i.List != IntPtr.Zero) ListRim.For(i.List); };
            EventHandler again = (s, e) => c.Invalidate();
            c.MouseEnter += again; c.MouseLeave += again; c.GotFocus += again; c.LostFocus += again; c.SelectedIndexChanged += again; c.DropDownClosed += again; c.EnabledChanged += again; c.TextChanged += again;
            c.Paint += (s, e) => Closed(e.Graphics, c, own);
            c.Invalidate();
        }
        public static bool TestOldList;      // 시험: 옛 방식과 견주기
        static int Tall(ComboBox c, int row) { return Math.Max(row, row * Math.Min(Math.Max(1, c.Items.Count), Math.Max(12, c.MaxDropDownItems))) + 2; }
        public static int NativeCount(ComboBox c) { return (int)SendMessage(c.Handle, 0x146, IntPtr.Zero, IntPtr.Zero); }      // 시험
        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] static extern IntPtr GetItem(IntPtr h, int m, IntPtr w, StringBuilder l);
        public static bool NativeSame(ComboBox c) { for (int i = 0; i < c.Items.Count; i++) { var s = new StringBuilder(300); GetItem(c.Handle, 0x148, (IntPtr)i, s); if (s.ToString() != c.GetItemText(c.Items[i])) return false; } return true; }
        // 항목이 많은 목록(글꼴 300여 개)은 고른 것까지만 넣어 창부터 띄우고 나머지는 조금씩 채운다. 하나 넣는 데 6~10ms 걸리는 PC에서 설정 창이 8초 멈췄다.
        // 펼치거나 글자를 누르거나 다른 것을 고르면 그 자리에서 다 채운다 → 고르는 차례·값은 전과 같음
        sealed class LongList : NativeWindow
        {
            static readonly FieldInfo inner = typeof(ComboBox.ObjectCollection).GetField("innerList", BindingFlags.Instance | BindingFlags.NonPublic);
            readonly ComboBox box; readonly Timer tick = new Timer { Interval = 30 }; int put; bool busy;
            public static int Count;
            public static bool Make(ComboBox c, Action size)
            {
                var all = inner == null ? null : inner.GetValue(c.Items) as System.Collections.ArrayList; int first = Math.Max(1, c.SelectedIndex + 1); if (all == null || first >= all.Count) return false;
                try { inner.SetValue(c.Items, all.GetRange(0, first)); size(); var h = c.Handle; } finally { inner.SetValue(c.Items, all); }
                new LongList(c, first); return true;
            }
            LongList(ComboBox c, int first) { box = c; put = first; Count++; AssignHandle(c.Handle); tick.Tick += (s, e) => Fill(2); tick.Start(); }
            void Fill(int n)
            {
                if (busy) return; busy = true;
                try { for (; n > 0 && put < box.Items.Count; n--, put++) SendText(Handle, 0x143, IntPtr.Zero, box.GetItemText(box.Items[put])); } finally { busy = false; }
                if (put >= box.Items.Count) End();
            }
            void End() { tick.Dispose(); ReleaseHandle(); }
            protected override void WndProc(ref Message m)
            {
                int i = m.Msg; if (i == 0x2) { tick.Dispose(); base.WndProc(ref m); return; }                                             // 창이 닫힘
                if (!busy && (i == 0x143 || i == 0x14A && (int)m.WParam.ToInt64() >= put)) { m.Result = (IntPtr)(i == 0x143 ? box.Items.Count - 1 : (int)m.WParam.ToInt64()); return; }     // 그사이 더해진 것도 차례대로 나중에 채움
                if (!busy && i == 0x14A) { put++; base.WndProc(ref m); return; }
                bool need = i == 0x14E ? (int)m.WParam.ToInt64() >= put : i == 0x100 || i == 0x102 || i == 0x20A || i == 0x201 || i == 0x203 || i == 0x14F || i == 0x146 || i == 0x148 || i == 0x149 || i == 0x14C || i == 0x158 || i == 0x144 || i == 0x14B;
                if (need && !busy) { var h = m.HWnd; Fill(int.MaxValue); m.Result = SendMessage(h, i, m.WParam, m.LParam); return; }
                base.WndProc(ref m);
            }
            [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] static extern IntPtr SendText(IntPtr h, int m, IntPtr w, string l);
        }
        static void Closed(Graphics g, ComboBox c, bool own)
        {
            Color back = Back(c); bool hot = Over_(c); float k = K(c); g.Clear(back);
            Color face = Strip.FaceOn(back, false, hot, c.DroppedDown, c.Enabled), edge = c.Enabled && (c.Focused || c.DroppedDown) ? Glow(back) : Strip.EdgeOn(back);
            if (!c.Enabled) edge = Theme.Mix(edge, back, 0.45);
            Box(g, new RectangleF(0.5f, own ? 1.5f : 0.5f, c.Width - 1.5f, c.Height - (own ? 3.5f : 1.5f)), 6 * k, face, edge, c.Focused ? 1.6f : 1f);
            Color ink = Strip.Ink(Theme.Text, face); if (!c.Enabled) ink = Theme.Mix(ink, face, 0.45);
            int arrow = (int)(24 * k); Chevron(g, c.Width - 14 * k, c.Height / 2f, k, ink, 0);
            var r = new Rectangle((int)(9 * k), 0, c.Width - arrow - (int)(9 * k), c.Height);
            if (c.DropDownStyle == ComboBoxStyle.DropDown) return;                                       // 글자는 안쪽 입력칸이 그림
            if (own && c.SelectedIndex >= 0)                                                               // 색 견본처럼 본체가 직접 그리는 항목은 그 그림을 그대로 씀
            {
                var at = g.Save(); r = new Rectangle((int)(5 * k), 4, c.Width - arrow - (int)(5 * k), c.Height - 9); g.SetClip(r); drawItem.Invoke(c, new object[] { new DrawItemEventArgs(g, c.Font, r, c.SelectedIndex, DrawItemState.ComboBoxEdit, ink, face) }); g.Restore(at); return;
            }
            TextRenderer.DrawText(g, c.SelectedIndex >= 0 ? c.GetItemText(c.SelectedItem) : c.Text, c.Font, r, ink, Line);
        }
        static readonly MethodInfo drawItem = typeof(ComboBox).GetMethod("OnDrawItem", BindingFlags.Instance | BindingFlags.NonPublic);

        // ── 목록(고르기 줄·체크 줄) ──
        static void Rows(ListBox l)
        {
            var ch = l as CheckedListBox; if (ch != null) { new RowEar(ch); return; }
            if (l.GetType() != typeof(ListBox) || l.DrawMode != DrawMode.Normal || l.MultiColumn) return; int high = Math.Max(l.ItemHeight, l.Font.Height + 4); l.DrawMode = DrawMode.OwnerDrawFixed; l.ItemHeight = high;
            l.DrawItem += (s, e) => { if (e.Index >= 0 && e.Index < l.Items.Count) Row(e.Graphics, l, e.Index, e.Bounds, (e.State & DrawItemState.Selected) != 0, null); };
        }
        static void Row(Graphics g, ListBox l, int i, Rectangle r, bool on, CheckState? tick)
        {
            Color field = l.BackColor, face = on ? Theme.Mix(field, Theme.Accent, l.Focused ? 0.42 : 0.24) : field, ink = Strip.Ink(l.ForeColor, face); float k = K(l); using (var b = new SolidBrush(face)) g.FillRectangle(b, r); if (on) using (var b = new SolidBrush(Glow(field))) g.FillRectangle(b, r.X, r.Y, 3, r.Height);
            if (!l.Enabled) ink = Theme.Mix(ink, face, 0.45); int x = r.X + 6;
            if (tick != null)
            {
                float z = Math.Min(13 * k, r.Height - 3); bool yes = tick != CheckState.Unchecked; Color a = Glow(field), box = yes ? a : Strip.FaceOn(field, false, false, false, l.Enabled); Box(g, new RectangleF(x, r.Y + (r.Height - z) / 2f - 0.5f, z, z), 3.5f, box, yes ? a : Strip.EdgeOn(field), 1.1f);
                if (yes) Check(g, x + z / 2, r.Y + r.Height / 2f - 0.5f, z / 15f, Strip.Best(box)); x += (int)z + 6; g.SmoothingMode = SmoothingMode.Default;
            }
            TextRenderer.DrawText(g, l.GetItemText(l.Items[i]), l.Font, new Rectangle(x, r.Y, Math.Max(1, r.Right - x), r.Height), ink, Line);
        }
        // 본체가 직접 그리는 고르기 상자(색 견본): 그림은 본체 것, 고른 줄 색만 스킨 색으로
        sealed class PickEar : NativeWindow
        {
            readonly ComboBox c; public PickEar(ComboBox c) { this.c = c; c.HandleCreated += (s, e) => AssignHandle(c.Handle); c.HandleDestroyed += (s, e) => ReleaseHandle(); c.Disposed += (s, e) => Drop(this); if (c.IsHandleCreated) AssignHandle(c.Handle); Keep(this); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x202B) { var d = (RowEar.DI)Marshal.PtrToStructure(m.LParam, typeof(RowEar.DI)); if (d.Item >= 0 && d.Item < c.Items.Count && (d.State & 0x1000) == 0) try { Color f = Theme.Field, face = (d.State & 1) != 0 ? Theme.Mix(f, Theme.Accent, 0.42) : f; using (var g = Graphics.FromHdc(d.Dc)) drawItem.Invoke(c, new object[] { new DrawItemEventArgs(g, c.Font, Rectangle.FromLTRB(d.R.L, d.R.T, d.R.R, d.R.B), d.Item, DrawItemState.None, Strip.Ink(Theme.Text, face), face) }); m.Result = (IntPtr)1; return; } catch { } }
                base.WndProc(ref m);
            }
        }
        // 체크 목록은 DrawMode 를 못 바꾸므로 "이 줄을 그려라"는 쪽지를 대신 받아 그림. 고르기·체크는 원래 부품이 함
        sealed class RowEar : NativeWindow
        {
            [StructLayout(LayoutKind.Sequential)] public struct DI { public int Type, Id, Item, Action, State; public IntPtr H, Dc; public RC R; public IntPtr Data; } readonly CheckedListBox c;
            public RowEar(CheckedListBox c) { this.c = c; c.HandleCreated += (s, e) => AssignHandle(c.Handle); c.HandleDestroyed += (s, e) => ReleaseHandle(); c.Disposed += (s, e) => Drop(this); if (c.IsHandleCreated) AssignHandle(c.Handle); c.GotFocus += (s, e) => c.Invalidate(); c.LostFocus += (s, e) => c.Invalidate(); Keep(this); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x202B) { var d = (DI)Marshal.PtrToStructure(m.LParam, typeof(DI)); if (d.Item >= 0 && d.Item < c.Items.Count) try { using (var g = Graphics.FromHdc(d.Dc)) Row(g, c, d.Item, Rectangle.FromLTRB(d.R.L, d.R.T, d.R.R, d.R.B), (d.State & 1) != 0, c.GetItemCheckState(d.Item)); m.Result = (IntPtr)1; return; } catch { } }
                base.WndProc(ref m);
            }
        }
        static void Item(ComboBox c, DrawItemEventArgs e)
        {
            if (e.Index < 0) return; float k = K(c); Color field = Theme.Field; bool hot = (e.State & DrawItemState.Selected) != 0, on = e.Index == c.SelectedIndex;
            Color face = hot ? Strip.FaceOn(field, false, true, false, true) : field;
            using (var b = new SolidBrush(field)) e.Graphics.FillRectangle(b, e.Bounds);
            if (hot) Box(e.Graphics, new RectangleF(e.Bounds.X + 2.5f, e.Bounds.Y + 1.5f, e.Bounds.Width - 6, e.Bounds.Height - 3), 4 * k, face, face, 1);
            Color ink = Strip.Ink(Theme.Text, face);
            if (on) Check(e.Graphics, e.Bounds.X + 13 * k, e.Bounds.Y + e.Bounds.Height / 2f, k, Glow(face));
            int left = (int)(26 * k); TextRenderer.DrawText(e.Graphics, c.GetItemText(c.Items[e.Index]), c.Font, new Rectangle(e.Bounds.X + left, e.Bounds.Y, e.Bounds.Width - left - 4, e.Bounds.Height), ink, Line);
        }
        static void Check(Graphics g, float x, float y, float k, Color ink)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(ink, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(p, new[] { new PointF(x - 4 * k, y), new PointF(x - 1 * k, y + 3 * k), new PointF(x + 4.2f * k, y - 3.4f * k) });
        }

        // ── 체크·동그라미 ──
        static void Tick(Graphics g, ButtonBase c, bool round, CheckState st)
        {
            Color back = c.BackColor.A == 255 ? c.BackColor : Back(c); float k = K(c); bool hot = Over_(c); g.Clear(back);
            float z = 14 * k; var r = new RectangleF(0.8f, (c.Height - z) / 2f, z, z); if (c.Height > c.Font.Height * 2) r.Y = 2 + (c.Font.Height - z) / 2f;
            bool on = st != CheckState.Unchecked; Color accent = Glow(back), face = on ? (hot ? Theme.Mix(accent, Strip.Best(accent), 0.12) : accent) : Strip.FaceOn(back, false, hot, false, c.Enabled), edge = on ? accent : Strip.EdgeOn(back);
            if (!c.Enabled) { edge = Theme.Mix(edge, back, 0.5); if (on) face = edge; }
            Box(g, r, round ? z / 2 : 4 * k, face, edge, 1.2f); Color mark = Strip.Best(face);
            if (st == CheckState.Checked && !round) Check(g, r.X + z / 2, r.Y + z / 2, k * 0.92f, mark);
            else if (on && round) using (var b = new SolidBrush(mark)) g.FillEllipse(b, r.X + z / 2 - 2.8f * k, r.Y + z / 2 - 2.8f * k, 5.6f * k, 5.6f * k);
            else if (on) using (var p = new Pen(mark, 2f * k)) g.DrawLine(p, r.X + 4 * k, r.Y + z / 2, r.Right - 4 * k, r.Y + z / 2);
            Color ink = Strip.Ink(c.ForeColor.A == 255 ? c.ForeColor : Theme.Text, back); if (!c.Enabled) ink = Theme.Mix(ink, back, 0.45);
            int x = (int)(r.Right + 5 * k); var words = new Rectangle(x, 0, Math.Max(1, c.Width - x), c.Height);
            var f = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | (c.UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix) | (c.Height > c.Font.Height * 2 ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, c.Text, c.Font, words, ink, f);
            if (c.Focused && (bool)View.Get(c, "ShowFocusCues")) { var s = TextRenderer.MeasureText(g, c.Text, c.Font, words.Size, f); using (var p = new Pen(accent, 1.4f)) g.DrawLine(p, x, words.Y + (words.Height + s.Height) / 2f, x + Math.Min(s.Width, words.Width), words.Y + (words.Height + s.Height) / 2f); }
        }

        static void Push(Graphics g, Button c)
        {
            Color back = Back(c); bool hot = Over_(c), down = hot && Control.MouseButtons == MouseButtons.Left, main = c.FindForm() != null && c.FindForm().AcceptButton == c; g.Clear(back); float k = K(c);
            Color face = Strip.FaceOn(back, main, hot, down, c.Enabled), ink = main ? Strip.Best(face) : Strip.Ink(Theme.Text, face), edge = Strip.EdgeOn(back); if (!c.Enabled) { ink = Theme.Mix(ink, face, 0.45); edge = Theme.Mix(edge, back, 0.45); }
            Box(g, new RectangleF(0.5f, 0.5f, c.Width - 1.5f, c.Height - 1.5f), 6 * k, face, c.Focused ? Glow(back) : edge, c.Focused ? 1.8f : 1f);
            TextRenderer.DrawText(g, c.Text, c.Font, new Rectangle(4, 0, c.Width - 8, c.Height), ink, (c.UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix) | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        // ── 한 줄 글자 칸: 테두리를 없애고 부모 위에 둥근 칸을 그린 뒤 그 안에 앉힘 ──
        static void Field(TextBoxBase t)
        {
            var p = t.Parent; if (p == null) return; Rectangle was = t.Bounds; float k = K(t); int side = (int)(8 * k), high = Math.Max(was.Height, (int)(26 * k)); bool flow = p is FlowLayoutPanel || p is TableLayoutPanel || t.Dock != DockStyle.None;
            if (flow) { new Rim(t); return; }
            t.BorderStyle = BorderStyle.None; int h = t.Height; t.SetBounds(was.X + side, was.Y + (was.Height - h) / 2, Math.Max(10, was.Width - side * 2), h);
            Plate(t, p, () => new Rectangle(t.Left - side, t.Top + t.Height / 2 - high / 2, t.Width + side * 2, high));
        }
        static void Plate(Control t, Control p, Func<Rectangle> at)
        {
            Rectangle last = at(); PaintEventHandler paint = (s, e) =>
            {
                if (!t.Visible) return; var r = at(); Color back = p.BackColor.A == 255 ? p.BackColor : Back(p), edge = t.ContainsFocus ? Glow(back) : Strip.EdgeOn(back); if (!t.Enabled) edge = Theme.Mix(edge, back, 0.45);
                Box(e.Graphics, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f), 6 * K(t), t.BackColor, edge, t.ContainsFocus ? 1.6f : 1f);
            };
            EventHandler again = (s, e) => { var r = at(); var u = Rectangle.Union(r, last); last = r; u.Inflate(2, 2); p.Invalidate(u); };
            p.Paint += paint; t.LocationChanged += again; t.SizeChanged += again; t.VisibleChanged += again; t.Enter += again; t.Leave += again; t.GotFocus += again; t.LostFocus += again; t.BackColorChanged += again; t.EnabledChanged += again;
            MouseEventHandler down = (s, e) => { if (t.Visible && t.Enabled && at().Contains(e.Location)) t.Focus(); }; p.MouseDown += down;
            t.Disposed += (s, e) => { p.Paint -= paint; p.MouseDown -= down; };
            again(null, null);
        }

        // ── 숫자 칸 [− 값 +] ──
        static void Number(NumericUpDown n)
        {
            var p = n.Parent; if (p == null || p is FlowLayoutPanel || p is TableLayoutPanel || n.Dock != DockStyle.None) return;
            float k = K(n); var was = n.Bounds; int w = (int)(26 * k), high = Math.Max(was.Height, (int)(26 * k)), wide = Math.Max(was.Width, w * 2 + (int)(34 * k));
            foreach (Control q in p.Controls) if (q != n && q.Left >= was.Right - 1 && q.Left < was.X + wide + 6 && q.Top < was.Bottom && q.Bottom > was.Top) q.Left += wide - was.Width;      // 바로 옆 글("MB")을 가리지 않게
            var spin = n.Controls[0]; var edit = n.Controls[1]; n.BorderStyle = BorderStyle.None; n.TextAlign = HorizontalAlignment.Center; spin.Visible = false;
            LayoutEventHandler lay = (s, e) => { if (edit.Width != n.Width - 2) edit.SetBounds(1, edit.Top, n.Width - 2, edit.Height); }; n.Layout += lay;
            n.SetBounds(was.X + w + 1, was.Y + (was.Height - n.Height) / 2, wide - w * 2 - 2, n.Height); lay(null, null);
            Func<Rectangle> at = () => new Rectangle(n.Left - w - 1, n.Top + n.Height / 2 - high / 2, n.Width + w * 2 + 2, high);
            Plate(n, p, at);
            var a = new Knob(n, false); var b = new Knob(n, true);
            EventHandler put = (s, e) => { var r = at(); a.SetBounds(r.X + 2, r.Y + 2, w - 2, r.Height - 5); b.SetBounds(r.Right - w - 1, r.Y + 2, w - 2, r.Height - 5); a.Visible = b.Visible = n.Visible; a.Enabled = b.Enabled = n.Enabled; };
            p.Controls.Add(a); p.Controls.Add(b); a.BringToFront(); b.BringToFront(); n.LocationChanged += put; n.SizeChanged += put; n.VisibleChanged += put; n.EnabledChanged += put; n.ValueChanged += (s, e) => { a.Invalidate(); b.Invalidate(); }; put(null, null);
        }
        sealed class Knob : Control
        {
            readonly NumericUpDown n; readonly bool up; bool hot, down; readonly Timer rep = new Timer { Interval = 380 };
            public Knob(NumericUpDown n, bool up)
            {
                this.n = n; this.up = up; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); AccessibleName = up ? "1 올리기" : "1 내리기";
                rep.Tick += (s, e) => { rep.Interval = 60; Go(); };
            }
            void Go() { if (up) n.UpButton(); else n.DownButton(); }
            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = down = false; rep.Stop(); Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; n.Focus(); Go(); rep.Interval = 380; rep.Start(); Invalidate(); } base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { down = false; rep.Stop(); Invalidate(); base.OnMouseUp(e); }
            protected override void Dispose(bool d) { if (d) rep.Dispose(); base.Dispose(d); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Color back = n.BackColor; bool can = Enabled && (up ? n.Value < n.Maximum : n.Value > n.Minimum); e.Graphics.Clear(back); Color face = Strip.FaceOn(back, false, hot, down, can), ink = Strip.Ink(Theme.Text, face); if (!can) ink = Theme.Mix(ink, face, 0.55);
                Box(e.Graphics, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 4, face, face, 1); Strip.Glyph(e.Graphics, up ? "plus" : "minus", new PointF(Width / 2f, Height / 2f), 0.75f * K(n), ink);
            }
        }

        // ── 밀대 ──
        static void Rail(Graphics g, TrackBar t)
        {
            Color back = t.BackColor.A == 255 ? t.BackColor : Back(t); g.Clear(back); var ch = new RC(); var th = new RC(); SendRect(t.Handle, 0x41A, IntPtr.Zero, ref ch); SendRect(t.Handle, 0x419, IntPtr.Zero, ref th);
            if (t.Orientation == Orientation.Vertical) return; float y = (th.T + th.B) / 2f, x = (th.L + th.R) / 2f; Color on = t.Enabled ? Glow(back) : Theme.Mix(Theme.Text, back, 0.6), rail = Strip.EdgeOn(back);
            Box(g, new RectangleF(ch.L, y - 2, ch.R - ch.L, 4), 2, Theme.Mix(rail, back, 0.35), Theme.Mix(rail, back, 0.35), 1); if (x > ch.L + 2) Box(g, new RectangleF(ch.L, y - 2, x - ch.L, 4), 2, on, on, 1);
            float r = Over_(t) ? 8 : 7; g.SmoothingMode = SmoothingMode.AntiAlias; using (var b = new SolidBrush(on)) g.FillEllipse(b, x - r, y - r, r * 2, r * 2); using (var b = new SolidBrush(Strip.Best(on))) g.FillEllipse(b, x - 2.5f, y - 2.5f, 5, 5);
            if (t.Focused) using (var p = new Pen(Strip.Ink(Theme.Text, back), 1.2f)) g.DrawEllipse(p, x - r - 2, y - r - 2, r * 2 + 4, r * 2 + 4);
        }
        [DllImport("user32.dll", EntryPoint = "SendMessage")] static extern IntPtr SendRect(IntPtr h, int m, IntPtr w, ref RC r);

        public static string TestCount() { return "부품 " + string.Join(", ", Application.OpenForms.Cast<Form>().Where(f => f.Visible).SelectMany(f => All(f)).Where(c => c.Visible).Select(c => c.GetType().Name).Where(n => n == "Slim" || n == "Knob" || n == "ComboBox" || n == "CheckBox" || n == "RadioButton" || n == "TextBox" || n == "ListBox").GroupBy(n => n).Select(g => g.Key + g.Count()).ToArray()) + " 풍선 " + Tips.Count + " 알림 창 " + MsgSkin.Count; }
        public static IEnumerable<Control> All(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (var x in All(k)) yield return x; } }
        public static T Keep<T>(T o) { keep.Add(o); return o; }
        public static void Drop(object o) { keep.Remove(o); }

        // 60개 스킨에서 글자 4.5, 테두리·표시 3 이상인지
        public static string TestTable()
        {
            Type st = View.KK.GetType("KanKan.SkinSettings"), pt = View.KK.GetType("KanKan.SkinPalette"); var names = (string[])st.GetField("Presets", View.All).GetValue(null); var pal = View.KK.GetType("KanKan.ExplorerTheme").GetField("Palette", View.All); object old = pal.GetValue(null);
            var sb = new StringBuilder("번호,이름,단추 글자,고른 칸 단추 글자,테두리:도구줄,테두리:바탕,입력칸 글자,켜짐 표시:바탕,체크:켜짐,새 파일 글자,수정됨 글자,탭 점:탭,탭 개수 글자,깜빡일 때 탭 글자,깜빡임 줄:탭,스크롤 막대:바탕\r\n");
            for (int i = 0; i < names.Length; i++)
            {
                object s = Activator.CreateInstance(st, true); st.GetField("Preset", View.All).SetValue(s, i); pal.SetValue(null, i >= Skins.First ? Skins.Build(s) : Activator.CreateInstance(pt, View.All, null, new[] { s }, null));
                Color tb = Theme.Toolbar, sf = Theme.Surface, f = Strip.FaceOn(tb, false, false, false, true), a = Strip.FaceOn(tb, true, false, false, true), fs = Strip.FaceOn(sf, false, false, false, true), gl = Glow(sf), ta = TabAlert.TabBack(0, false), nw = RowMarks.Paint(true), md = RowMarks.Paint(false), dot = TabAlert.Dot(ta), hi = TabAlert.Flash(ta, 1);
                var v = new[] { Math.Min(Strip.Contrast(Strip.Ink(Theme.Text, f), f), Strip.Contrast(Strip.Ink(Theme.Text, fs), fs)), Strip.Contrast(Strip.Best(a), a), Strip.Contrast(Strip.EdgeOn(tb), tb), Strip.Contrast(Strip.EdgeOn(sf), sf), Strip.Contrast(Strip.Ink(Theme.Text, Theme.Field), Theme.Field), Strip.Contrast(gl, sf), Strip.Contrast(Strip.Best(gl), gl), Strip.Contrast(Strip.Best(nw), nw), Strip.Contrast(Strip.Best(md), md), Strip.Contrast(dot, ta), Strip.Contrast(Strip.Ink(Theme.Text, ta), ta), Strip.Contrast(Strip.Ink(Theme.Text, hi), hi), Strip.Contrast(TabAlert.Dot(ta), ta), Strip.Contrast(Slim.Thumb(sf, false), sf) };
                sb.AppendLine(i + "," + names[i] + "," + string.Join(",", v.Select(x => x.ToString("0.00")).ToArray()));
            }
            pal.SetValue(null, old); return sb.ToString();
        }
    }

    // 부품 위에 통째로 그리는 껍데기(원래 부품의 동작은 그대로)
    sealed class Over : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)] struct PS { public IntPtr Dc; public bool Erase; public Dress.RC R; public bool A, B; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] C; }
        [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PS p); [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PS p); [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr r, bool e); [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Dress.RC r);
        readonly Action<Graphics> draw; readonly int[] again; bool broken;
        public Over(Control c, Action<Graphics> draw, params int[] again) { this.draw = draw; this.again = again; c.HandleCreated += (s, e) => AssignHandle(c.Handle); c.HandleDestroyed += (s, e) => ReleaseHandle(); c.Disposed += (s, e) => Dress.Drop(this); if (c.IsHandleCreated) AssignHandle(c.Handle); Dress.Keep(this); c.Invalidate(); }
        public Over(IntPtr h, Action<Graphics> draw, params int[] again) { this.draw = draw; this.again = again; AssignHandle(h); Dress.Keep(this); InvalidateRect(h, IntPtr.Zero, true); }
        void Go(IntPtr dc) { Dress.RC r; GetClientRect(Handle, out r); if (r.R <= 0 || r.B <= 0) return; using (var b = BufferedGraphicsManager.Current.Allocate(dc, new Rectangle(0, 0, r.R, r.B))) { draw(b.Graphics); b.Render(dc); } }
        protected override void WndProc(ref Message m)
        {
            if (!broken)
            {
                if (m.Msg == 0x14) { m.Result = (IntPtr)1; return; }
                if (m.Msg == 0xF) { PS p; IntPtr dc = BeginPaint(Handle, out p); try { Go(dc); } catch (Exception e) { broken = true; View.Log("부품 그리기: " + e); } EndPaint(Handle, ref p); if (broken) InvalidateRect(Handle, IntPtr.Zero, true); m.Result = IntPtr.Zero; return; }
                if (m.Msg == 0x318) { try { Go(m.WParam); } catch { } return; }
            }
            int msg = m.Msg; if (msg == 0x82) Dress.Drop(this);
            base.WndProc(ref m); if (Array.IndexOf(again, msg) >= 0 && Handle != IntPtr.Zero) InvalidateRect(Handle, IntPtr.Zero, false);
        }
    }

    // 여러 줄 칸·목록의 테두리(창 바깥 테두리 자리)
    class Rim : NativeWindow
    {
        [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Dress.RC r); [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr g, int f);
        protected Control c;
        protected Rim() { }
        public Rim(Control c) { this.c = c; c.HandleCreated += (s, e) => AssignHandle(c.Handle); c.HandleDestroyed += (s, e) => ReleaseHandle(); c.Disposed += (s, e) => Dress.Drop(this); if (c.IsHandleCreated) { AssignHandle(c.Handle); RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, 0x401); } Dress.Keep(this); }
        protected virtual void Colors(out Color edge, out Color inner, out int thick) { Color back = Dress.Back(c); edge = c.Focused ? Dress.Glow(back) : Strip.EdgeOn(back); inner = c.BackColor; thick = Math.Max(1, (c.Width - c.ClientSize.Width) / 2); if (thick > 2) thick = c is TextBoxBase && ((TextBoxBase)c).BorderStyle == BorderStyle.FixedSingle || c is ListBox && ((ListBox)c).BorderStyle == BorderStyle.FixedSingle || c is ListView && ((ListView)c).BorderStyle == BorderStyle.FixedSingle || c is TreeView && ((TreeView)c).BorderStyle == BorderStyle.FixedSingle ? 1 : 2; }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m); int k = m.Msg; if (k == 0x82) Dress.Drop(this);
            if (k != 0x85 && k != 7 && k != 8 && k != 0xF) return;
            try
            {
                Color edge, inner; int n; Colors(out edge, out inner, out n); Dress.RC r; GetWindowRect(Handle, out r); int w = r.R - r.L, h = r.B - r.T; IntPtr dc = GetWindowDC(Handle); if (dc == IntPtr.Zero) return;
                try { using (var g = Graphics.FromHdc(dc)) { using (var p = new Pen(edge)) g.DrawRectangle(p, 0, 0, w - 1, h - 1); if (n > 1) using (var p = new Pen(inner)) g.DrawRectangle(p, 1, 1, w - 3, h - 3); } } finally { ReleaseDC(Handle, dc); }
            }
            catch { }
        }
    }
    // 고르기 상자가 펼친 목록
    sealed class ListRim : Rim
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b); static readonly HashSet<IntPtr> have = new HashSet<IntPtr>();
        public static void Theming(IntPtr h) { SetWindowTheme(h, Theme.Dark ? "DarkMode_Explorer" : "Explorer", null); }
        public static void For(IntPtr h) { Theming(h); if (!have.Add(h)) return; var r = new ListRim(); r.AssignHandle(h); Dress.Keep(r); }
        protected override void Colors(out Color edge, out Color inner, out int thick) { edge = Strip.EdgeOn(Theme.Field); inner = edge; thick = 1; }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x82) have.Remove(m.HWnd); base.WndProc(ref m); }
    }

    // 스크롤 막대: 원래 막대 위에 덮는 얇은 막대. 자리는 원래 막대에서 읽고, 움직임도 원래 막대에 시킨다
    sealed class Slim : Control
    {
        [StructLayout(LayoutKind.Sequential)] struct BI { public int Size; public Dress.RC R; public int Line, Top, Bottom, Reserved; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public int[] St; }
        [StructLayout(LayoutKind.Sequential)] struct SI { public int Size, Mask, Min, Max, Page, Pos, Track; }
        [DllImport("user32.dll")] static extern bool GetScrollBarInfo(IntPtr h, int obj, ref BI i); [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int bar, ref SI i); [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        readonly Control c; readonly bool tall; bool hot, drag, queued; int from, at; SI now;
        sealed class Ear : NativeWindow { public Slim A, B; protected override void WndProc(ref Message m) { int k = m.Msg; base.WndProc(ref m); if (k == 0x82) Dress.Drop(this); if (k == 0xF || k == 0x85 || k == 5 || k == 0x114 || k == 0x115 || k == 0x20A || k == 0x100 || k == 0x18 || k == 0x47) { A.Later(); B.Later(); } } }
        public static void For(Control c)
        {
            if (c.Parent == null || c.Parent is FlowLayoutPanel || c.Parent is TableLayoutPanel) { EventHandler t = (s, e) => ListRim.Theming(c.Handle); c.HandleCreated += t; if (c.IsHandleCreated) t(null, null); return; }
            var ear = new Ear { A = new Slim(c, true), B = new Slim(c, false) }; c.HandleCreated += (s, e) => ear.AssignHandle(c.Handle); c.HandleDestroyed += (s, e) => ear.ReleaseHandle(); if (c.IsHandleCreated) ear.AssignHandle(c.Handle); Dress.Keep(ear);
            c.VisibleChanged += (s, e) => { ear.A.Later(); ear.B.Later(); }; c.Disposed += (s, e) => { Dress.Drop(ear); ear.A.Dispose(); ear.B.Dispose(); }; ear.A.Later(); ear.B.Later();
        }
        Slim(Control c, bool tall) { this.c = c; this.tall = tall; Visible = false; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); }
        void Later() { if (queued || c.IsDisposed || !c.IsHandleCreated) return; queued = true; try { c.BeginInvoke(new Action(() => { queued = false; try { Sync(); } catch (Exception e) { View.Log("스크롤 막대: " + e.Message); } })); } catch { queued = false; } }
        void Sync()
        {
            if (c.IsDisposed || IsDisposed || c.Parent == null) return; var b = new BI { Size = Marshal.SizeOf(typeof(BI)), St = new int[6] };
            bool on = c.Visible && GetScrollBarInfo(c.Handle, tall ? -5 : -6, ref b) && (b.St[0] & 0x18000) == 0 && b.R.R > b.R.L && b.R.B > b.R.T;
            if (on) { if (Parent != c.Parent) { c.Parent.Controls.Add(this); } var r = c.Parent.RectangleToClient(Rectangle.FromLTRB(b.R.L, b.R.T, b.R.R, b.R.B)); if (Bounds != r) Bounds = r; }
            var i = new SI { Size = 28, Mask = 0x17 }; GetScrollInfo(c.Handle, tall ? 1 : 0, ref i); bool moved = i.Pos != now.Pos || i.Max != now.Max || i.Page != now.Page || i.Min != now.Min; now = i;
            if (Visible != on) Visible = on; if (on) { if (c.Parent.Controls.GetChildIndex(this) > c.Parent.Controls.GetChildIndex(c)) BringToFront(); if (moved || BackColor != c.BackColor) { BackColor = c.BackColor.A == 255 ? c.BackColor : Theme.Surface; Invalidate(); } }
        }
        int Len { get { return tall ? Height : Width; } }
        bool Geo(out int top, out int len) { int range = now.Max - now.Min + 1, room = Len - 4; top = 2; len = room; if (range <= 0 || now.Page >= range) return false; len = Math.Max(24, (int)((long)room * now.Page / range)); int free = range - now.Page; top = 2 + (int)((long)(room - len) * Math.Max(0, Math.Min(free, now.Pos - now.Min)) / Math.Max(1, free)); return true; }
        public static Color Thumb(Color back, bool hot) { Color t = Strip.EdgeOn(back); return hot ? Theme.Mix(t, Strip.Best(back), 0.3) : t; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor); int t, l; if (!Geo(out t, out l)) return; float z = hot || drag ? 8 : 6, m = ((tall ? Width : Height) - z) / 2f; var r = tall ? new RectangleF(m, t, z, l) : new RectangleF(t, m, l, z); Color k = Thumb(BackColor, hot || drag); Dress.Box(e.Graphics, r, z / 2, k, k, 1);
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); int t, l; if (e.Button != MouseButtons.Left || !Geo(out t, out l)) return; int p = tall ? e.Y : e.X;
            if (p >= t && p < t + l) { drag = true; from = p; at = now.Pos; Invalidate(); } else Put(now.Pos + (p < t ? -1 : 1) * Math.Max(1, now.Page - 1));
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int t, l; if (!drag || !Geo(out t, out l)) return; int free = now.Max - now.Min + 1 - now.Page, room = Math.Max(1, Len - 4 - l); Put(at + (int)Math.Round((double)((tall ? e.Y : e.X) - from) * free / room)); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { SendMessage(c.Handle, 0x20A, (IntPtr)(e.Delta << 16), IntPtr.Zero); }
        void Put(int pos)
        {
            pos = Math.Max(now.Min, Math.Min(now.Max - now.Page + 1, pos)); if (pos == now.Pos) return; var pan = c as ScrollableControl; var lb = c as ListBox; var lv = c as ListView;
            if (pan != null) { var o = pan.AutoScrollPosition; pan.AutoScrollPosition = tall ? new Point(-o.X, pos) : new Point(pos, -o.Y); }
            else if (lb != null && tall) lb.TopIndex = pos;
            else if (lv != null) SendMessage(c.Handle, 0x1014, tall ? IntPtr.Zero : (IntPtr)(pos - now.Pos), tall ? (IntPtr)((pos - now.Pos) * (lv.View == System.Windows.Forms.View.Details && lv.Items.Count > 0 ? lv.Items[0].Bounds.Height : 1)) : IntPtr.Zero);
            else { SendMessage(c.Handle, tall ? 0x115 : 0x114, (IntPtr)(pos << 16 | 4), IntPtr.Zero); SendMessage(c.Handle, tall ? 0x115 : 0x114, (IntPtr)8, IntPtr.Zero); }
            Sync();
        }
        public string TestDrag(int px) { int a = now.Pos; OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, tall ? 5 : TopNow + 3, tall ? TopNow + 3 : 5, 0)); OnMouseMove(new MouseEventArgs(MouseButtons.Left, 1, tall ? 5 : TopNow + 3 + px, tall ? TopNow + 3 + px : 5, 0)); OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0)); return c.GetType().Name + " " + a + "→" + now.Pos + " / " + now.Max; }
        int TopNow { get { int t, l; Geo(out t, out l); return t; } }
    }

    // 풍선 도움말
    static class Tips
    {
        delegate bool EP(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumThreadWindows(int t, EP p, IntPtr l); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); [DllImport("kernel32.dll")] static extern int GetCurrentThreadId(); [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        static readonly HashSet<IntPtr> seen = new HashSet<IntPtr>(); public static int Count; static readonly ConditionalWeakTable<object, object> have = new ConditionalWeakTable<object, object>();
        public static void Look()
        {
            var live = new HashSet<IntPtr>();
            EnumThreadWindows(GetCurrentThreadId(), (h, l) =>
            {
                var s = new StringBuilder(80); GetClassName(h, s, 80); if (s.ToString().IndexOf("tooltips_class32", StringComparison.OrdinalIgnoreCase) < 0) return true; live.Add(h); if (seen.Contains(h)) return true;
                try { var w = NativeWindow.FromHandle(h); if (w != null) { var f = w.GetType().GetField("control", View.All); var tip = f == null ? null : f.GetValue(w) as ToolTip; if (tip != null) Do(tip, h); } } catch (Exception e) { View.Log("풍선: " + e.Message); }
                return true;
            }, IntPtr.Zero);
            seen.Clear(); seen.UnionWith(live);
        }
        const TextFormatFlags F = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        static Font Face { get { return Theme.Ui(9f, FontStyle.Regular); } }
        static void Do(ToolTip t, IntPtr h)
        {
            int round = 3; DwmSetWindowAttribute(h, 33, ref round, 4); object x; if (t.OwnerDraw || t.IsBalloon || have.TryGetValue(t, out x)) return; have.Add(t, t); Count++;
            t.OwnerDraw = true;
            t.Popup += (s, e) => { string w = e.AssociatedControl == null ? "" : t.GetToolTip(e.AssociatedControl); if (w.Length == 0) return; var z = TextRenderer.MeasureText(w, Face, new Size(420, 0), F); e.ToolTipSize = new Size(z.Width + 18, z.Height + 12); };
            t.Draw += (s, e) => { Color back = Theme.Field; using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds); using (var p = new Pen(Strip.EdgeOn(back))) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1); TextRenderer.DrawText(e.Graphics, e.ToolTipText, Face, new Rectangle(9, 6, e.Bounds.Width - 14, e.Bounds.Height - 8), Strip.Ink(Theme.Text, back), F); };
        }
    }

    // 알림·확인 창: 윈도우 창을 그대로 두고 색과 단추 모양만 바꿈 → 글·단추 차례·기본 단추·Esc 는 전과 같음
    sealed class MsgSkin : NativeWindow
    {
        delegate IntPtr HP(int c, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HP p, IntPtr m, int t); [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l); [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        delegate bool EP(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EP p, IntPtr l); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32.dll")] static extern IntPtr GetFocus(); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Dress.RC r); [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Dress.RC r); [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h); [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p); [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr g, int f);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int c); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern int SetTextColor(IntPtr dc, int c); [DllImport("gdi32.dll")] static extern int SetBkColor(IntPtr dc, int c); [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        static HP hook; static IntPtr handle; public static int Count; static readonly HashSet<IntPtr> have = new HashSet<IntPtr>();
        public static void Install()
        {
            hook = (c, w, l) => { if (c == 5) try { Try(w); } catch (Exception e) { View.Log("알림 창: " + e.Message); } return CallNextHookEx(handle, c, w, l); };
            // 창을 띄운 동안에만 걸어 둠. 늘 걸어 두면 끝낼 때 윈도우가 사라진 코드를 부르며 14초쯤 기다렸다(v1.23.0 시험에서 찾음)
            Application.EnterThreadModal += (s, e) => { if (handle == IntPtr.Zero) handle = SetWindowsHookEx(5, hook, IntPtr.Zero, GetCurrentThreadId()); };
            Application.LeaveThreadModal += (s, e) => Off(); View.Main.FormClosed += (s, e) => Off();
        }
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h); static void Off() { if (handle != IntPtr.Zero) UnhookWindowsHookEx(handle); handle = IntPtr.Zero; }
        static string Cls(IntPtr h) { var s = new StringBuilder(80); GetClassName(h, s, 80); return s.ToString(); }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr h, string s);
        // v1.24.0 윈도우 영어 문구를 쉬운 우리말로
        static void Reword(IntPtr h) { EnumChildWindows(h, (k, l) => { if (Cls(k) == "Static") { var t = new StringBuilder(2000); GetWindowText(k, t, 2000); string was = t.ToString(), now = CopyNote.Easy(was); if (now != was) SetWindowText(k, now); } return true; }, IntPtr.Zero); }
        static void Try(IntPtr h)
        {
            if (have.Contains(h) || Cls(h) != "#32770") return; Reword(h); if (!Dress.On) return; var buttons = new List<IntPtr>(); bool plain = true, words = false;
            EnumChildWindows(h, (k, l) => { string n = Cls(k); if (n == "Button") { buttons.Add(k); int ty = GetWindowLong(k, -16) & 0xF; if (ty > 1) plain = false; } else if (n == "Static") words = true; else plain = false; return true; }, IntPtr.Zero);
            if (!plain || !words || buttons.Count == 0 || buttons.Count > 4) return;                      // 글과 단추만 있는 알림 창만. 폴더·파일·색·인쇄 고르기는 그대로
            have.Add(h); Count++; new MsgSkin(h, buttons);
        }
        readonly IntPtr brush; readonly Color back, text; readonly int foot;
        static int Cr(Color c) { return c.R | c.G << 8 | c.B << 16; }
        MsgSkin(IntPtr h, List<IntPtr> buttons)
        {
            back = Theme.Surface; text = Strip.Ink(Theme.Text, back); brush = CreateSolidBrush(Cr(back)); Dress.RC r; GetWindowRect(buttons[0], out r); var o = Point.Empty; ClientToScreen(h, ref o); foot = r.T - o.Y;
            int v = Theme.Dark ? 1 : 0; DwmSetWindowAttribute(h, 20, ref v, 4); v = Cr(Theme.Toolbar); DwmSetWindowAttribute(h, 35, ref v, 4); v = Cr(Strip.Ink(Theme.Text, Theme.Toolbar)); DwmSetWindowAttribute(h, 36, ref v, 4);
            AssignHandle(h); Dress.Keep(this); foreach (var b in buttons) { var k = b; ListRimOff(k); new Over(k, g => Button(g, k), 0xF3, 0x200, 0x2A3, 7, 8, 0xA, 0xF4, 0x100, 0x101); }
            RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x485);
        }
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b); static void ListRimOff(IntPtr h) { SetWindowTheme(h, "", ""); }
        void Button(Graphics g, IntPtr h)
        {
            Dress.RC r, s; GetClientRect(h, out r); GetWindowRect(h, out s); Color bar = Theme.Toolbar; g.Clear(bar); bool main = (GetWindowLong(h, -16) & 0xF) == 1, on = IsWindowEnabled(h), hot = on && new Rectangle(s.L, s.T, s.R - s.L, s.B - s.T).Contains(Cursor.Position), down = ((long)SendMessage(h, 0xF2, IntPtr.Zero, IntPtr.Zero) & 4) != 0;
            Color face = Strip.FaceOn(bar, main, hot, down, on), ink = main ? Strip.Best(face) : Strip.Ink(Theme.Text, face); if (!on) ink = Theme.Mix(ink, face, 0.45);
            Dress.Box(g, new RectangleF(0.5f, 0.5f, r.R - 1.5f, r.B - 1.5f), 6, face, Strip.EdgeOn(bar), 1f); if (GetFocus() == h) using (var p = Theme.Round(new RectangleF(3, 3, r.R - 6.5f, r.B - 6.5f), 4)) using (var n = new Pen(ink, 1.2f)) g.DrawPath(n, p);
            var t = new StringBuilder(200); GetWindowText(h, t, 200); IntPtr f = SendMessage(h, 0x31, IntPtr.Zero, IntPtr.Zero); using (var font = f == IntPtr.Zero ? (Font)Theme.Ui(9f, FontStyle.Regular).Clone() : Font.FromHfont(f)) TextRenderer.DrawText(g, t.ToString(), font, new Rectangle(0, 0, r.R, r.B), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x136 || m.Msg == 0x138 || m.Msg == 0x135) { SetTextColor(m.WParam, Cr(text)); SetBkColor(m.WParam, Cr(back)); m.Result = brush; return; }
            if (m.Msg == 0x14 || m.Msg == 0x318) { Fill(m.WParam); m.Result = (IntPtr)1; return; }
            if (m.Msg == 0x82) { var h = m.HWnd; base.WndProc(ref m); have.Remove(h); DeleteObject(brush); Dress.Drop(this); return; }
            base.WndProc(ref m);
            if (m.Msg == 0xF) using (var g = Graphics.FromHwnd(Handle)) Fill(g);
        }
        void Fill(IntPtr dc) { using (var g = Graphics.FromHdc(dc)) Fill(g); }
        void Fill(Graphics g)
        {
            Dress.RC r; GetClientRect(Handle, out r); var o = Point.Empty; ClientToScreen(Handle, ref o); int top = foot - 11;
            EnumChildWindows(Handle, (k, l) => { { Dress.RC s; GetWindowRect(k, out s); g.ExcludeClip(new Rectangle(s.L - o.X, s.T - o.Y, s.R - s.L, s.B - s.T)); } return true; }, IntPtr.Zero);
            using (var b = new SolidBrush(back)) g.FillRectangle(b, 0, 0, r.R, r.B); using (var b = new SolidBrush(Theme.Toolbar)) g.FillRectangle(b, 0, top, r.R, r.B - top); using (var p = new Pen(Theme.Divider)) g.DrawLine(p, 0, top, r.R, top);
        }
    }
}
