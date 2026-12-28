using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.23.0 뒤로·앞으로·위로를 한 묶음 단추로. 단추 크기가 곧 눌리는 자리라 그려진 경계와 눌리는 곳이 같다. 켜고 끄기: navbtns
    static class NavBtns
    {
        sealed class Set { public object Pane; public Control[] B; public Neighbor.Side Side; public string[] Say = new string[3]; public string Sign = ""; public bool[] Can = new bool[3]; }
        static readonly List<Set> sets = new List<Set>(); static Timer timer; static int bad; static readonly string[] icons = { "back", "forward", "up" };
        public static void Install()
        {
            if (!Prefs.On("navbtns")) return;
            timer = new Timer { Interval = 120 }; timer.Tick += (s, e) => { if (View.Main.IsDisposed || View.Main.Disposing) { timer.Stop(); return; } try { Sync(); bad = 0; } catch (Exception ex) { if (++bad < 20) return; View.Log("뒤로 단추: " + ex); timer.Stop(); } }; timer.Start(); Sync();
        }
        static void Sync()
        {
            if (View.Main.WindowState == FormWindowState.Minimized) return;
            foreach (object pane in (Array)View.Get(View.Main, "panes"))
            {
                if (pane == null) continue; var set = sets.FirstOrDefault(x => x.Pane == pane); if (set == null) set = Attach(pane); if (set.B == null || set.B[0].Parent == null) continue;
                var host = View.Get(pane, "Current"); string back = null, next = null, up = null;
                if (host != null)
                {
                    var h = (List<string>)View.Get(host, "history"); int i = (int)View.Get(host, "historyIndex"); if (i > 0 && i - 1 < h.Count) back = h[i - 1]; if (i >= 0 && i + 1 < h.Count) next = h[i + 1];
                    string now = View.Get(host, "ParsingName") as string ?? ""; if (now.StartsWith("::")) { } else if (now.Length > 3 && now[1] == ':' || now.StartsWith(@"\\")) { try { up = System.IO.Path.GetDirectoryName(now.TrimEnd('\\')); } catch { } if (up == null) up = "::"; } else if (now.Length > 1 && now[1] == ':') up = "::";
                }
                var say = new[] { back == null ? "갈 곳이 없어요" : "뒤로: " + Name(back) + " (Alt+←)", next == null ? "갈 곳이 없어요" : "앞으로: " + Name(next) + " (Alt+→)", up == null ? "맨 위예요" : "위로: " + Name(up) + " (Alt+↑)" };
                set.Can[0] = back != null; set.Can[1] = next != null; set.Can[2] = up != null; var tip = (ToolTip)View.Get(View.Main, "Tip");
                for (int k = 0; k < 3; k++) if (set.Say[k] != say[k]) { set.Say[k] = say[k]; tip.SetToolTip(set.B[k], say[k]); }
                string sign = string.Join(",", set.Can.Select(x => x ? "1" : "0").ToArray()) + View.Get(pane, "active") + Theme.Accent.ToArgb() + Theme.Text.ToArgb() + set.B[0].Parent.BackColor.ToArgb();
                if (sign != set.Sign) { set.Sign = sign; foreach (var b in set.B) b.Invalidate(); } if (set.Side != null) set.Side.Look();
            }
        }
        static string Name(string p) { if (p.StartsWith("::")) return "내 PC"; string n = System.IO.Path.GetFileName(p.TrimEnd('\\')); return n.Length > 0 ? n : p; }
        static Set Attach(object pane)
        {
            var set = new Set { Pane = pane }; sets.Add(set); var bar = (Control)View.Get(pane, "paneBar"); var up = bar.Controls.Cast<Control>().FirstOrDefault(c => c.GetType().Name == "RoundedButton" && (string)View.Get(c, "Icon") == "up");
            var b = new[] { (Control)View.Get(pane, "backButton"), (Control)View.Get(pane, "forwardButton"), up }; if (b.Any(x => x == null)) return set; set.B = b; float k = b[0].Height / 28f;
            for (int i = 0; i < 3; i++) { int n = i; new Over(b[i], g => Draw(g, set, n), 0x200, 0x201, 0x202, 0x2A3); }
            bar.SuspendLayout(); var gaps = new List<Control>(); foreach (var near in new[] { b[0], null }) { var gap = new Panel { Width = (int)(5 * k), Dock = DockStyle.Left, TabStop = false }; gaps.Add(gap); bar.Controls.Add(gap); bar.Controls.SetChildIndex(gap, near == null ? bar.Controls.GetChildIndex(b[2]) : bar.Controls.GetChildIndex(near) + 1); }
            var side = set.Side = Neighbor.Make((Control)pane); Control last = null;      // 옆 폴더 단추: 위로 단추 다음에 한 칸 띄우고
            if (side != null) { side.Dock = DockStyle.Left; side.Height = b[0].Height; bar.Controls.Add(side); bar.Controls.SetChildIndex(side, bar.Controls.GetChildIndex(gaps[1])); last = new Panel { Width = gaps[1].Width, Dock = DockStyle.Left, TabStop = false }; bar.Controls.Add(last); bar.Controls.SetChildIndex(last, bar.Controls.GetChildIndex(side)); gaps.Add(last); side.VisibleChanged += (s, e) => { if (last.Visible != side.Shown) last.Visible = side.Shown; }; }
            bar.ResumeLayout(true);      // 번호표·주소 줄과 살짝 띄움
            Action fit = () => { bool slim = bar.Width < 420 * k; if (side != null) Neighbor.Fold(side, (Control)pane, slim); int one = (int)Math.Round((slim ? 28 : 34) * k), gap = (int)Math.Round((slim ? 3 : 5) * k); int two = one * 2; if (b[0].Width == one && gaps[0].Width == gap && (side == null || side.Width == two)) return; bar.SuspendLayout(); foreach (var x in b) x.Width = one; if (side != null) side.Width = two; foreach (var x in gaps) x.Width = gap; bar.ResumeLayout(true); foreach (var x in b) x.Invalidate(); };
            fit(); bar.SizeChanged += (s, e) => fit();                                                       // 좁은 칸에서는 단추를 줄여 폴더 이름 자리를 남김
            HookCrumbs(View.Get(pane, "crumbs") as Control); if (side != null) Neighbor.Refresh(); return set;
        }
        static void Draw(Graphics g, Set set, int n)
        {
            var c = set.B[n]; Color bar = c.Parent.BackColor.A == 255 ? c.Parent.BackColor : Theme.Toolbar; bool active = (bool)View.Get(set.Pane, "active"), can = set.Can[n], hot = can && c.ClientRectangle.Contains(c.PointToClient(Cursor.Position)), down = hot && (bool)View.Get(c, "down");
            g.Clear(bar); g.SmoothingMode = SmoothingMode.AntiAlias; float k = c.Height / 28f, w = c.Width, left = set.B[0].Left - c.Left; var all = new RectangleF(left + 0.5f, 0.5f, set.B[2].Right - set.B[0].Left - 1.5f, c.Height - 1.5f);
            Color face = Strip.FaceOn(bar, active, hot, down, true), plain = Strip.FaceOn(bar, active, false, false, true), edge = active ? Dress.Nudge(plain, bar, 3) : Strip.EdgeOn(bar);
            using (var path = Theme.Round(all, 6 * k))
            {
                if (can) { var s = g.Save(); g.SetClip(path); using (var b = new SolidBrush(face)) g.FillRectangle(b, 0, 0, w, c.Height); g.Restore(s); }
                g.SmoothingMode = SmoothingMode.None; bool lit = active && can && n > 0 && set.Can[n - 1];
                if (n > 0) using (var p = new Pen(lit ? Theme.Mix(plain, Strip.Best(plain), 0.55) : edge)) g.DrawLine(p, 0, 1, 0, c.Height - 3);
                g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = new Pen(edge)) g.DrawPath(p, path);
            }
            Color ink = can ? (active ? Strip.Best(face) : Strip.Ink(Theme.Text, face)) : Theme.Mix(Strip.Ink(Theme.Text, bar), bar, 0.62);
            Strip.Glyph(g, icons[n], new PointF(w / 2f, c.Height / 2f + (down ? 1 : 0)), k, ink);
        }

        // 주소 줄의 → 를 > 로 (그리던 것은 KanKanEdge)
        static void HookCrumbs(Control c)
        {
            if (c == null) return; var events = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component).GetProperty("Events", View.All).GetValue(c, null); object key = View.Get(typeof(Control), "EventPaint"); int tries = 0;
            Action swap = () => { var d = events[key]; if (d != null) foreach (var one in d.GetInvocationList()) if (one.Method.DeclaringType.FullName.StartsWith("KanKanEdge.Crumbs")) { events.RemoveHandler(key, one); c.Invalidate(); } };
            swap(); var t = new Timer { Interval = 700 }; t.Tick += (s, e) => { swap(); if (++tries > 12) { t.Stop(); t.Dispose(); } }; t.Start();                   // Edge 가 늦게 붙이는 때도 있어 잠깐 지켜봄
            c.Paint += (s, e) => { try { Crumb(e.Graphics, c); } catch { } }; c.Invalidate();
        }
        static void Crumb(Graphics g, Control c)
        {
            var parts = ((System.Collections.IEnumerable)View.Get(c, "parts")).Cast<ToolStripItem>().Take((int)View.Get(c, "partCount")).Where(p => p.Available).ToList(); var more = View.Get(c, "more") as ToolStripItem; if (more != null && more.Available) parts.Insert(0, more);
            Color back = Theme.Field, ink = Strip.Contrast(Theme.Muted, back) >= 4.5 ? Theme.Muted : Strip.Ink(Theme.Text, back); int gap = TextRenderer.MeasureText("→", c.Font).Width;
            for (int i = 0; i + 1 < parts.Count; i++) { var r = parts[i].Bounds; Dress.Chevron(g, Neighbor.Mark(c, parts[i], r.Right - gap / 2f - 1), r.Y + r.Height / 2f, 0.85f * Dress.K(c), ink, 3); }
        }
        public static string TestState() { return string.Join("\r\n", sets.Where(s => s.B != null && s.B[0].Visible).Select((s, i) => "   " + string.Join(" | ", s.B.Select((b, n) => b.Bounds + (s.Can[n] ? " " : " (흐림) ") + s.Say[n]).ToArray())).ToArray()); }
    }
}
