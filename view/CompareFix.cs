// 두 칸 비교 손보기
//  · 원래는 '지금 칸 ↔ 바로 다음 칸'만 비교됨 → 칸이 3개 이상이면 비교 줄에 [↔ 3번 칸 · 폴더이름] 단추를 붙여 다른 칸과 바로 비교
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace KanKanView
{
    static class CompareFix
    {
        static Timer timer;
        static FlowLayoutPanel pick;
        static string shownFor;

        public static void Install()
        {
            if (!Prefs.On("comparefix")) return;
            timer = new Timer { Interval = 300 };
            timer.Tick += (s, e) => View.Try("CompareFix", Tick);
            timer.Start();
        }

        static Control Bar() { return View.Get(View.Main, "compareBar") as Control; }
        static int PaneCount() { try { return (int)View.Get(View.Main, "PaneCount"); } catch { return 1; } }
        static object[] Panes() { var a = View.Get(View.Main, "panes") as Array; return a == null ? new object[0] : a.Cast<object>().ToArray(); }
        static int IndexOf(object pane) { try { return (int)View.Get(pane, "Index"); } catch { return -1; } }

        static string FolderName(object pane)
        {
            string p = null;
            try { p = View.Get(pane, "CurrentPath") as string; } catch { }
            if (string.IsNullOrEmpty(p)) return "?";
            string n = System.IO.Path.GetFileName(p.TrimEnd('\\'));
            return string.IsNullOrEmpty(n) ? p : n;
        }

        static void Tick()
        {
            var bar = Bar();
            if (bar == null) return;
            bool active = false;
            try { active = (bool)View.Get(bar, "Active"); } catch { }
            if (!active || !bar.Visible || PaneCount() < 3)
            {
                if (pick != null && pick.Visible) pick.Visible = false;
                shownFor = null;
                return;
            }
            var a = View.Get(bar, "firstPane"); var b = View.Get(bar, "secondPane");
            if (a == null || b == null) return;
            string key = IndexOf(a) + ">" + IndexOf(b) + ":" + FolderName(a) + "|" + string.Join(",", Panes().Take(PaneCount()).Select(FolderName).ToArray());
            if (key == shownFor && pick != null && pick.Visible) return;
            shownFor = key;
            Build(bar, a, b);
        }

        static void Build(Control bar, object a, object b)
        {
            float k = Theme.Dpi;
            if (pick == null || pick.IsDisposed)
            {
                pick = new FlowLayoutPanel { Name = "kkviewCmpPick", Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, (int)(3 * k), (int)(6 * k), 0) };
                bar.Controls.Add(pick);
                // 닫기(비교 해제) 단추보다 안쪽
                bar.Controls.SetChildIndex(pick, 0);
            }
            pick.SuspendLayout();
            foreach (Control c in pick.Controls.Cast<Control>().ToList()) { pick.Controls.Remove(c); c.Dispose(); }
            pick.Controls.Add(new Label { Text = "다른 칸과 비교:", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, (int)(7 * k), (int)(4 * k), 0), Font = Theme.Ui(9f, FontStyle.Regular) });
            int ia = IndexOf(a);
            var panes = Panes().Take(PaneCount()).ToArray();
            foreach (var p in panes)
            {
                int ip = IndexOf(p);
                if (ip == ia) continue;
                bool on = ReferenceEquals(p, b);
                var chip = new Chip { Text = (on ? "✓ " : "↔ ") + (ip + 1) + "번 칸 · " + Short(FolderName(p)), On = on, Margin = new Padding((int)(2 * k), 0, (int)(2 * k), 0) };
                chip.Size = new Size(TextRenderer.MeasureText(chip.Text, chip.Font).Width + (int)(20 * k), (int)(28 * k));
                var target = p;
                if (!on) chip.Click += (s, e) => View.Try("다른 칸과 비교", () => Restart(a, target));
                pick.Controls.Add(chip);
            }
            pick.ResumeLayout(true);
            pick.Visible = true;
        }

        static string Short(string s) { return s.Length > 12 ? s.Substring(0, 11) + "…" : s; }

        static void Restart(object a, object b)
        {
            var bar = Bar();
            View.Call(bar, "Clear");
            var ha = View.Get(a, "Current"); var hb = View.Get(b, "Current");
            string msg = View.Call(bar, "Start", ha, (IndexOf(a) + 1) + "번 칸", hb, (IndexOf(b) + 1) + "번 칸") as string;
            var status = View.Get(View.Main, "status") as ToolStripItem;
            if (status != null && msg != null) status.Text = msg;
            try { View.Call(View.Main, "SyncFileRows"); } catch { }
            View.Log("두 칸 비교: " + (IndexOf(a) + 1) + "번 ↔ " + (IndexOf(b) + 1) + "번");
            shownFor = null;
        }

        sealed class Chip : Control
        {
            public bool On; bool hover;
            public Chip()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                Font = Theme.Ui(9f, FontStyle.Bold); Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                Color back = Parent != null && Parent.Parent != null ? Parent.Parent.BackColor : Theme.Toolbar;
                g.Clear(back);
                var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                using (var p = Theme.Round(r, 6 * Theme.Dpi))
                {
                    using (var b = new SolidBrush(On ? Theme.Mix(back, Theme.Accent, 0.35) : Theme.Mix(back, Theme.Text, hover ? 0.18 : 0.08))) g.FillPath(b, p);
                    using (var pen = new Pen(On ? Theme.Accent : Theme.Mix(back, Theme.Text, 0.25))) g.DrawPath(pen, p);
                }
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
