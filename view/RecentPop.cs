using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.24.0 전체 검색의 최근 검색어 목록. 윈도우 자동완성은 다른 쓰레드가 목록을 읽는 동안 칸칸이 목록을 바꾸면(Enter·창 닫기) 칸칸이 통째로 꺼져서 떼어 내고 직접 보여 준다.
    // 칸칸은 하던 대로 query.AutoCompleteCustomSource 에 최근 검색어를 넣어 주고, 여기서는 그것을 읽기만 한다.
    sealed class RecentPop : Control, IMessageFilter
    {
        const int Rows = 8; readonly TextBox box; readonly Form form; List<string> found = new List<string>(); int at = -1; bool quiet;
        static readonly HashSet<Form> done = new HashSet<Form>();
        public static void Install()
        {
            var t = new Timer { Interval = 60 };
            t.Tick += (s, e) => { foreach (Form f in Application.OpenForms.Cast<Form>().Where(x => x.GetType().FullName == "KanKan.SearchWindow" && x.IsHandleCreated && !done.Contains(x)).ToList()) { done.Add(f); f.FormClosed += (a, b) => done.Remove(f); try { new RecentPop(f, (TextBox)View.Get(f, "query")); } catch (Exception ex) { View.Log("최근 검색어: " + ex); } } };
            t.Start();
        }
        RecentPop(Form f, TextBox q)
        {
            form = f; box = q; SetStyle(ControlStyles.Selectable, false); DoubleBuffered = true; Visible = false; TabStop = false; AccessibleName = "최근 검색어";
            // 아무 데도 이어지지 않은 빈 목록을 끼우고 글자 칸을 새로 만들면 윈도우 자동완성이 붙지 않음
            var type = typeof(TextBox).Assembly.GetType("System.Windows.Forms.StringSource"); object empty = FormatterServices.GetUninitializedObject(type); type.GetField("strings", View.All).SetValue(empty, new string[0]); typeof(TextBox).GetField("stringSource", View.All).SetValue(box, empty);
            typeof(Control).GetMethod("RecreateHandle", View.All).Invoke(box, null);
            // fromHandleCreate 를 켜 두면 목록이 바뀔 때마다 글자 칸 창을 부수고 다시 만드는 일(자판 처리 도중이라 위험)도 안 함
            var keep = typeof(TextBox).GetField("fromHandleCreate", View.All); keep.SetValue(box, true); box.HandleCreated += (s, e) => box.BeginInvoke((Action)(() => keep.SetValue(box, true)));
            form.Controls.Add(this); box.TextChanged += (s, e) => { if (!quiet && box.Focused) Open(); }; box.MouseDown += (s, e) => { if (box.TextLength == 0) Open(); }; box.LostFocus += (s, e) => Hide(); form.Resize += (s, e) => Hide();
            Application.AddMessageFilter(this); form.FormClosed += (s, e) => Application.RemoveMessageFilter(this);
        }
        int Line { get { return Math.Max(24, box.Font.Height + 10); } }
        void Open()
        {
            string t = box.Text.Trim(); var all = box.AutoCompleteCustomSource.Cast<string>().Where(x => x.IndexOf(t, StringComparison.CurrentCultureIgnoreCase) >= 0 && !x.Equals(t, StringComparison.CurrentCultureIgnoreCase)).ToList();
            found = all.OrderBy(x => x.StartsWith(t, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1).Take(Rows).ToList(); at = -1; if (found.Count == 0) { Hide(); return; }
            Font = box.Font; var p = form.PointToClient(box.PointToScreen(new Point(0, box.Height))); int w = Math.Max(box.Width, 220); Bounds = new Rectangle(p.X, p.Y + 3, Math.Min(w, form.ClientSize.Width - p.X - 4), Line * found.Count + 8); BringToFront(); Show(); Invalidate();
        }
        void Pick(int i) { quiet = true; try { box.Text = found[i]; box.SelectionStart = box.TextLength; } finally { quiet = false; } Hide(); }
        public bool PreFilterMessage(ref Message m)
        {
            if (!Visible || m.Msg != 0x100 || m.HWnd != box.Handle) return false; int k = (int)m.WParam;
            if (k == 40 || k == 38) { at = k == 40 ? (at + 1) % found.Count : (at <= 0 ? found.Count : at) - 1; Invalidate(); return true; }
            if (k == 27) { Hide(); return true; }
            if (k == 13 && at >= 0) { Pick(at); return false; }                  // 고른 낱말로 바로 찾기(Enter 는 칸칸에게도 보냄)
            if (k == 13 || k == 9) Hide(); return false;
        }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); }       // 눌러도 글자 칸이 초점을 안 잃음
        protected override void OnMouseMove(MouseEventArgs e) { int i = (e.Y - 4) / Line; if (i >= 0 && i < found.Count && i != at) { at = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseDown(MouseEventArgs e) { int i = (e.Y - 4) / Line; if (e.Button == MouseButtons.Left && e.Y >= 4 && i < found.Count) Pick(i); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Color back = Theme.Surface, ink = Strip.Ink(Theme.Text, back); g.Clear(back);
            for (int i = 0; i < found.Count; i++) { var r = new Rectangle(4, 4 + i * Line, Width - 8, Line); Color face = i == at ? Strip.FaceOn(back, true, false, false, true) : back; if (i == at) Dress.Box(g, new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), 5, face, face, 1f); TextRenderer.DrawText(g, found[i], Font, new Rectangle(r.X + 6, r.Y, r.Width - 12, r.Height), i == at ? Strip.Best(face) : ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine); }
            using (var p = new Pen(Strip.EdgeOn(back))) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
        public static string TestState() { var p = Application.OpenForms.Cast<Form>().SelectMany(f => f.Controls.Cast<Control>()).OfType<RecentPop>().FirstOrDefault(); return p == null ? "없음" : (p.Visible ? "보임 " : "숨음 ") + p.at + " [" + string.Join(", ", p.found.ToArray()) + "] 글자 칸=" + p.box.Text; }
    }
}