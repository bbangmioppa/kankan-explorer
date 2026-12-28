// v1.31.0 옆 폴더로 넘기기(구상 1): 주소 줄의 사업 이름 양옆 ‹ › 로 옆 사업의 '같은 안쪽 폴더'에 한 번에 간다.
//  - 어느 폴더가 '사업 모음'인지는 사람이 한 번 정한다(목록 오른쪽 단추 메뉴). 정한 곳은 kankanview.txt 의 hubs 에 | 로 이어 적는다.
//  - 같은 이름의 안쪽 폴더가 없으면 그 사업 폴더에서 멈추고 알린다. 다음에 넘길 때는 처음 보던 안쪽 폴더를 계속 찾는다.
//  - 폴더를 읽는 일은 모두 뒤에서 한다(공유 폴더가 느려도 화면이 안 멈춤).
//  v1.34.4: 정한 모음이 없어도 어느 폴더에서나 그 폴더와 나란한 옆 폴더로 간다(Near). 위 단계를 넘기려면 ‹ › 를 오른쪽 클릭해 고른다(그 탭에서 그 묶음을 벗어날 때까지). 정한 모음 안에서만 보이게 되돌리기: hubauto=0
//  끄기: data\kankanview.txt 에 hubflip=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // '사업 모음' 폴더와 그 바로 아래 사업 폴더 이름들. 서류표(DocTable)도 같이 쓴다.
    static class Hubs
    {
        public sealed class Spot { public string Hub, Project, Inner; public bool Plain; public string Folder { get { return Path.Combine(Hub, Project); } } }
        sealed class Known { public List<string> Names; public DateTime At; public bool Busy, Bad; }
        static readonly Dictionary<string, Known> known = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        static List<string> all; static string raw;
        public static event Action<string> Came;      // 사업 이름을 새로 읽음(모음 경로)
        public static event Action Changed;           // 사업 모음을 정하거나 뺌

        public static List<string> All
        {
            get { string now = Prefs.Get("hubs", ""); if (all == null || now != raw) { raw = now; all = now.Split('|').Select(Trim).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); } return all; }
        }
        public static string Trim(string p) { p = (p ?? "").Trim(); return p.Length > 3 ? p.TrimEnd('\\') : p; }
        public static bool Same(string a, string b) { return a != null && b != null && string.Equals(Trim(a), Trim(b), StringComparison.OrdinalIgnoreCase); }
        public static bool Is(string p) { return p != null && All.Any(h => Same(h, p)); }
        public static void Put(string p, bool on)
        {
            var l = All.Where(h => !Same(h, p)).ToList(); if (on) l.Add(Trim(p)); Prefs.Put("hubs", string.Join("|", l.ToArray())); all = null; if (Changed != null) Changed();
        }
        // 이 경로가 어느 모음의 어느 사업 안인지. 모음 폴더 자신이거나 모음 밖이면 null (디스크는 읽지 않음)
        public static Spot Find(string p)
        {
            if (string.IsNullOrEmpty(p) || p.StartsWith("::")) return null; p = Trim(p); string best = null;
            foreach (string h in All) { string head = h.TrimEnd('\\') + "\\"; if (p.Length > head.Length && p.StartsWith(head, StringComparison.OrdinalIgnoreCase) && (best == null || h.Length > best.Length)) best = h; }
            return best == null ? null : In(best, p);
        }
        // hub 안쪽 경로 p 를 묶음·폴더·안쪽으로 나눈다
        public static Spot In(string best, string p)
        {
            string rest = p.Substring(best.TrimEnd('\\').Length + 1); int i = rest.IndexOf('\\');
            return new Spot { Hub = best, Project = i < 0 ? rest : rest.Substring(0, i), Inner = i < 0 ? "" : rest.Substring(i + 1) };
        }
        // 알고 있는 사업 이름(이름순). 아직 모르면 null. 3초가 지났으면 뒤에서 다시 읽는다
        public static List<string> Names(string hub)
        {
            Known k; if (!known.TryGetValue(hub, out k)) known[hub] = k = new Known();
            if (!k.Busy && (DateTime.UtcNow - k.At).TotalSeconds > 3) { k.Busy = true; new Thread(() => Read(hub, k)) { IsBackground = true, Name = "KanKanView.hub" }.Start(); }
            return k.Names;
        }
        static void Read(string hub, Known k)
        {
            List<string> got = null;
            try { got = new DirectoryInfo(hub).EnumerateDirectories().Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).Select(d => d.Name).ToList(); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException || e is ArgumentException)) View.Log("사업 모음 읽기: " + e); }
            try
            {
                View.Main.BeginInvoke((Action)(() =>
                {
                    k.Busy = false; k.At = DateTime.UtcNow; k.Bad = got == null; if (got == null) return;       // 못 읽었으면 알던 것을 그대로 둠
                    var by = (StringComparer)View.Get(Live.Kind("Merge10"), "Names"); got.Sort((a, b) => by.Compare(a, b));
                    bool same = k.Names != null && k.Names.SequenceEqual(got); k.Names = got; if (!same && Came != null) View.Try("사업 이름", () => Came(hub));
                }));
            }
            catch (InvalidOperationException) { }
        }
        public static int IndexOf(List<string> names, string project) { return names == null ? -1 : names.FindIndex(n => string.Equals(n, project, StringComparison.OrdinalIgnoreCase)); }
        public static string NameOf(string p) { string n = Path.GetFileName(Trim(p)); return n.Length == 0 ? p : n; }
    }

    static class Neighbor
    {
        // ── 주소 줄마다 붙는 두 단추 ──
        sealed class Pair { public Control Pane; public Arrow L, R; public bool Shown, NameHidden; public int Gap; }
        sealed class Want { public string At, Inner, Hub; public bool Busy, Seen; }
        // 이 탭에서 ‹ › 가 넘길 폴더: ① 오른쪽 클릭으로 고른 단계 ② 정해 둔 사업 모음 ③ 지금 폴더(디스크는 읽지 않음)
        static Hubs.Spot Near(Control host, string p)
        {
            Want w; if (string.IsNullOrEmpty(p) || p.StartsWith("::")) return null; p = Hubs.Trim(p);
            if (host != null && wants.TryGetValue(host, out w) && w.Hub != null) { if (p.Length > w.Hub.Length && p.StartsWith(w.Hub.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return Hubs.In(w.Hub, p); w.Hub = null; }
            var spot = Hubs.Find(p); if (spot != null || !Prefs.On("hubauto")) return spot;
            string up = null; try { up = Path.GetDirectoryName(p); } catch (Exception) { } if (string.IsNullOrEmpty(up)) return null;
            spot = Hubs.In(up, p); spot.Plain = true; return spot;
        }
        // ‹ › 오른쪽 클릭: 어느 단계를 넘길지 고른다
        static void Levels(Control pane, Arrow at) { var m = Pick(pane); if (m != null) m.Show(at.Owner, new Point(at.Bounds.Left, at.Bounds.Bottom + 2)); }
        static ContextMenuStrip Pick(Control pane)
        {
            var host = Live.Current(pane); string p = host == null ? null : Hubs.Trim(View.Get(host, "ParsingName") as string); var now = Near(host, p); if (now == null) return null; var m = Menus.New(); string at = p;
            for (int i = 0; i < 4; i++)
            {
                string hub = Path.GetDirectoryName(at); if (string.IsNullOrEmpty(hub)) break; string pick = hub, inner = i == 0 ? "" : p.Substring(at.Length + 1);
                var row = (ToolStripMenuItem)Menus.Add(m, "‘" + Hubs.NameOf(at) + "’ 옆 폴더로 넘기기" + (inner.Length == 0 ? "" : "  ·  같은 ‘" + inner + "’ 폴더로"), () => { var w = wants.GetOrCreateValue(host); w.Hub = pick; w.At = w.Inner = null; Refresh(); }); row.Checked = Hubs.Same(hub, now.Hub); at = hub;
            }
            return m;
        }
        const string Stopped = "여기서 멈췄어요";
        static void Hush(Control host) { var box = View.Get(host, "fileRows"); string t = box == null ? null : View.Get(box, "notice") as string; if (t != null && t.EndsWith(Stopped)) View.Set(box, "notice", null); }      // 앞서 멈췄다는 말은 치운다
        // 멈춘 사업에서 다른 데로 갔으면 찾던 안쪽 폴더를 잊는다
        static string Wanted(Control host)
        {
            Want w; if (host == null || !wants.TryGetValue(host, out w) || w.At == null) return null; if (Hubs.Same(View.Get(host, "ParsingName") as string, w.At)) { w.Seen = true; return w.Inner; } if (w.Seen) { w.At = w.Inner = null; w.Seen = false; Hush(host); } return null;
        }
        static readonly ConditionalWeakTable<object, Pair> pairs = new ConditionalWeakTable<object, Pair>();
        static readonly ConditionalWeakTable<object, Want> wants = new ConditionalWeakTable<object, Want>();
        static FieldInfo fMore, fParts, fWidths, fCount, fLast, fPath; static bool ready;
        public static bool Enabled { get { return ready && Prefs.On("hubflip"); } }

        static FieldInfo Field(Type t, string n) { var x = t.GetField(n, View.All); if (x == null) throw new MissingFieldException(t.Name, n); return x; }
        public static void Install()
        {
            if (!Prefs.On("hubflip") && !Prefs.On("doctable")) return; Live.RowsCame += Menu; if (!Prefs.On("hubflip")) return;      // 사업 모음은 서류표에서도 쓴다
            var bar = Live.Kind("BreadcrumbBar"); fMore = Field(bar, "more"); fParts = Field(bar, "parts"); fWidths = Field(bar, "naturalWidths"); fCount = Field(bar, "partCount"); fLast = Field(bar, "lastWidth"); fPath = Field(bar, "path");
            var theirs = bar.GetMethod("FitParts", View.All, null, Type.EmptyTypes, null); if (theirs == null || theirs.ReturnType != typeof(void)) throw new MissingMethodException("BreadcrumbBar", "FitParts");
            SafeUnzip.Detour.Put(theirs, typeof(Neighbor).GetMethod("Fit", View.All)); ready = true;
            Live.PaneCame += Attach; Live.RowsCame += Foot;
            Hubs.Came += hub => Refresh(); Hubs.Changed += Refresh;
        }

        static void Attach(Control pane)
        {
            var bar = (ToolStrip)View.Get(pane, "crumbs"); if (bar == null) return; var p = pairs.GetOrCreateValue(bar); p.Pane = pane;
            p.L = new Arrow(bar, pane, -1); p.R = new Arrow(bar, pane, 1); p.L.Click += (s, e) => View.Try("옆 폴더", () => Go(pane, -1)); p.R.Click += (s, e) => View.Try("옆 폴더", () => Go(pane, 1)); foreach (var a in new[] { p.L, p.R }) { var one = a; one.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) View.Try("넘길 단계", () => Levels(pane, one)); }; }
            bar.Items.Add(p.L); bar.Items.Add(p.R); Fit(bar);
        }
        public static void Refresh()
        {
            if (!ready) return;
            foreach (var pane in Live.Panes.ToList()) { Side side; if (sides.TryGetValue(pane, out side)) { Update(pane); continue; } var bar = View.Get(pane, "crumbs") as Control; if (bar != null) { Fit(bar); bar.Invalidate(); } }
            foreach (var r in Live.All.ToList()) Tail(r);
        }

        // 본체 BreadcrumbBar.FitParts 대신: 같은 셈에 ‹ › 자리만 더한다. 사업 모음 밖에서는 본체와 똑같다.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Fit(object self)
        {
            try { Place(self); } catch (Exception e) { View.Log("주소 줄 맞춤: " + e); }
        }
        static void Place(object self)
        {
            var bar = (ToolStrip)self; var more = fMore.GetValue(self) as ToolStripButton; if (more == null) return;
            var parts = (List<ToolStripButton>)fParts.GetValue(self); var natural = (List<int>)fWidths.GetValue(self); int count = (int)fCount.GetValue(self); fLast.SetValue(self, bar.Width);
            Pair p; if (!pairs.TryGetValue(self, out p) || p.L == null) p = null;
            Side side; if (p != null && sides.TryGetValue(p.Pane, out side)) { Update(p.Pane); p.Shown = p.NameHidden = false; p.L.Available = p.R.Available = false; p = null; } var spot = p != null && Enabled ? Near(Live.Current(p.Pane), fPath.GetValue(self) as string) : null; int at = -1;
            if (spot != null) for (int i = 0; i < count; i++) if (Hubs.Same(parts[i].Tag as string, spot.Folder)) at = i;
            int available = Math.Max(0, bar.ClientSize.Width - 18), one = 0, gap = 0; var width = natural.Take(count).ToArray();
            if (spot != null)
            {
                one = (int)Math.Round(24 * Dress.K(bar)); available = Math.Max(0, available - one * 2 - 4);
                if (at >= 0 && at < count - 1) { gap = TextRenderer.MeasureText("→", bar.Font).Width; if (width[at] - gap < 20) gap = 0; }
            }
            int used = width.Sum(), first = 0; bool overflow = used > available && count > 1; if (overflow && spot != null && available - more.Width < 48 * Dress.K(bar)) overflow = false; if (overflow) available -= more.Width;      // 아주 좁으면 … 보다 ‹ › 와 폴더 이름을 남긴다(↑ 단추는 그대로 있음)
            if (at >= 0)
            {
                while (first < at && used > available) used -= width[first++];                 // 앞쪽부터 접되 사업 이름은 남긴다
                if (overflow && used > available) { overflow = false; available += more.Width; }      // 사업 이름이 잘릴 바에는 … 를 뺀다
                int over = used - available, least = (int)(52 * Dress.K(bar)) + gap;
                if (over > 0 && width[at] - over >= least) { width[at] -= over; used -= over; }      // 조금 모자라면 사업 이름을 줄인다
            }
            while (first < count - 1 && used > available) used -= width[first++];
            bar.SuspendLayout();
            try
            {
                more.Available = overflow;
                for (int i = 0; i < parts.Count; i++)
                {
                    var part = parts[i]; int w = i >= count ? natural[i] : i == first && used > available ? Math.Max(0, available) : width[i];
                    if (i == at && i >= first) w -= gap;
                    if (i >= first && i < count && part.Width != w) part.Width = w;
                    part.Available = i >= first && i < count && w > 0;
                }
                if (p != null) Arrows(bar, p, spot, parts, more, at >= first ? at : -1, one, gap);
            }
            finally { bar.ResumeLayout(true); }
        }
        static void Arrows(ToolStrip bar, Pair p, Hubs.Spot spot, List<ToolStripButton> parts, ToolStripItem more, int at, int one, int gap)
        {
            bool was = p.NameHidden; p.Shown = spot != null && bar.ClientSize.Width > one * 3; p.NameHidden = spot != null && at < 0;
            if (was != p.NameHidden && bar.IsHandleCreated) bar.BeginInvoke((Action)(() => View.Try("사업 몇 번째", () => { foreach (var x in Live.All.ToList()) if (x.Pane == p.Pane) Tail(x); }))); p.Gap = at < 0 ? 0 : gap;
            if (!p.Shown) { p.L.Available = p.R.Available = false; return; }
            // 자리: 사업 이름이 보이면 양옆, 안 보이면(좁은 칸) 맨 앞에 나란히
            int mid = bar.Items.IndexOf(at >= 0 ? parts[at] : more), l = bar.Items.IndexOf(p.L), r = bar.Items.IndexOf(p.R);
            if (at >= 0 ? l != mid - 1 || r != mid + 1 : l != mid + 1 || r != mid + 2)
            {
                bar.Items.Remove(p.L); bar.Items.Remove(p.R);
                int k = at >= 0 ? bar.Items.IndexOf(parts[at]) : bar.Items.IndexOf(more) + 1; bar.Items.Insert(k, p.L); bar.Items.Insert(at >= 0 ? k + 2 : k + 1, p.R);
            }
            p.L.Width = p.R.Width = one; p.L.Margin = new Padding(0, 3, 2, 3); p.R.Margin = new Padding(0, 3, at < 0 ? 2 : Math.Max(2, gap), 3);
            Words(p.Pane, spot, p.L.Set, p.R.Set);
            p.L.Available = p.R.Available = true;
        }

        // 양쪽 단추가 지금 눌리는지와 설명 글
        static void Words(Control pane, Hubs.Spot spot, Action<bool, string> left, Action<bool, string> right)
        {
            var names = Hubs.Names(spot.Hub); int i = Hubs.IndexOf(names, spot.Project); bool sure = Hubs.Is(spot.Hub); string kind = sure ? "사업" : "폴더", more1 = "\n오른쪽 클릭: 넘길 단계 고르기"; string note = names == null ? "옆 폴더를 읽고 있어요" : i < 0 ? "옆 폴더를 찾지 못했어요" : null;
            string goal = Wanted(Live.Current(pane)) ?? spot.Inner, same = goal.Length == 0 ? "" : "\n같은 ‘" + goal + "’ 폴더로 가요";
            left(i > 0, note ?? (i > 0 ? "이전 " + kind + ": " + names[i - 1] + same : sure ? "첫 사업이에요" : "첫 폴더예요") + more1);
            right(i >= 0 && i < names.Count - 1, note ?? (i < names.Count - 1 ? "다음 " + kind + ": " + names[i + 1] + same : "마지막 " + kind + (sure ? "이에요" : "예요")) + more1);
        }

        // ── v1.34.4: 뒤로·앞으로·위로 옆의 '옆 폴더' 단추(폴더 그림 + ‹ ›). 있으면 주소 줄 안의 ‹ › 는 쓰지 않는다 ──
        public sealed class Side : Control
        {
            readonly Control pane; readonly bool[] can = new bool[2]; readonly string[] say = { "", "" }; int hot = -1, tip = -1; bool down; string sign = "";
            public Side(Control p) { pane = p; TabStop = false; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); AccessibleName = "옆 폴더로"; AccessibleRole = AccessibleRole.PushButton; }
            public bool Tight, Shown = true;      // Tight: 칸이 좁아 폴더 이름 자리를 남기려고 숨김([기능] 메뉴에서 쓴다)
            public bool[] Can { get { return can; } }
            public string[] Say { get { return say; } }
            public void Set(int k, bool ok, string text) { if (can[k] != ok) { can[k] = ok; Invalidate(); } if (say[k] != text) { say[k] = text; if (tip == k || tip < 0) Tell(k); } }
            void Tell(int k) { tip = k; ((ToolTip)View.Get(View.Main, "Tip")).SetToolTip(this, Help(k)); }
            // 커서를 올리면: 무슨 단추인지 먼저, 그다음 지금 누르면 갈 곳
            public string Help(int k) { return (k == 0 ? "이전 옆 폴더로 가기" : "다음 옆 폴더로 가기") + "\n위로 나갔다 들어오지 않고, 나란히 있는 " + (k == 0 ? "앞" : "다음") + " 폴더를 바로 열어요.\n\n" + say[k]; }
            // 스킨이나 '지금 칸'이 바뀌면 다시 그린다
            public void Look() { string now = "" + View.Get(pane, "active") + Theme.Accent.ToArgb() + Theme.Text.ToArgb() + (Parent == null ? 0 : Parent.BackColor.ToArgb()); if (now != sign) { sign = now; Invalidate(); } }
            int At(int x) { return x < Width / 2 ? 0 : 1; }
            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int k = At(e.X); if (k != hot) { hot = k; Invalidate(); Tell(k); } }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); View.Try("옆 폴더", () => Neighbor.Update(pane)); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; down = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = e.Button == MouseButtons.Left; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e); bool was = down; down = false; Invalidate(); if (!ClientRectangle.Contains(e.Location)) return;
                if (e.Button == MouseButtons.Right) View.Try("넘길 단계", () => { var m = Pick(pane); if (m != null) m.Show(this, new Point(0, Height + 2)); }); else if (was) Press(At(e.X));
            }
            public void Press(int k) { if (can[k]) View.Try("옆 폴더", () => Go(pane, k == 0 ? -1 : 1)); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Color bar = Parent.BackColor.A == 255 ? Parent.BackColor : Theme.Toolbar; bool active = (bool)View.Get(pane, "active"); float k = Height / 28f; int half = Width / 2;
                g.Clear(bar); g.SmoothingMode = SmoothingMode.AntiAlias; Color plain = Strip.FaceOn(bar, active, false, false, true), edge = active ? Dress.Nudge(plain, bar, 3) : Strip.EdgeOn(bar);
                using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6 * k))
                {
                    for (int i = 0; i < 2; i++)
                    {
                        bool on = can[i] && hot == i; Color face = can[i] ? Strip.FaceOn(bar, active, on, on && down, true) : bar;
                        if (can[i]) { var s = g.Save(); g.SetClip(path); using (var b = new SolidBrush(face)) g.FillRectangle(b, i * half, 0, i == 0 ? half : Width - half, Height); g.Restore(s); }
                        Color ink = can[i] ? (active ? Strip.Best(face) : Strip.Ink(Theme.Text, face)) : Theme.Mix(Strip.Ink(Theme.Text, bar), bar, 0.62);
                        Folder(g, i * half + half / 2f, Height / 2f + (on && down ? 1 : 0), k, ink, i == 1);
                    }
                    g.SmoothingMode = SmoothingMode.None; using (var p = new Pen(active && can[0] && can[1] ? Theme.Mix(plain, Strip.Best(plain), 0.55) : edge)) g.DrawLine(p, half, 1, half, Height - 3);
                    g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = new Pen(edge)) g.DrawPath(p, path);
                }
            }
            // 폴더 하나와 바깥쪽을 가리키는 꺾쇠
            static void Folder(Graphics g, float x, float y, float k, Color ink, bool right)
            {
                float d = right ? 1 : -1, l = x - 3.8f * d * k - 5.5f * k, t = y - 4.5f * k;
                using (var p = new Pen(ink, 1.4f * k) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, new[] { new PointF(l, t), new PointF(l + 4.2f * k, t), new PointF(l + 5.8f * k, t + 2 * k), new PointF(l + 11 * k, t + 2 * k), new PointF(l + 11 * k, t + 10 * k), new PointF(l, t + 10 * k) });
                Dress.Chevron(g, x + 8 * d * k, y + 1.2f * k, 0.85f * k, ink, right ? 3 : 2);
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rectangle r); [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int f); [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);      // 시험에서만 씀
        static readonly ConditionalWeakTable<object, Side> sides = new ConditionalWeakTable<object, Side>();
        // NavBtns 가 칸 머리에 단추를 붙일 때 부른다. 꺼져 있으면 null
        public static Side Make(Control pane) { if (!Prefs.On("hubflip")) return null; Side s; if (!sides.TryGetValue(pane, out s)) { s = new Side(pane); sides.Add(pane, s); } return s; }
        public static Side Of(Control pane) { Side s; return sides.TryGetValue(pane, out s) ? s : null; }
        public static void Fold(Side s, Control pane, bool tight) { if (s.Tight == tight) return; s.Tight = tight; Update(pane); }
        static void Update(Control pane)
        {
            Side s; if (!sides.TryGetValue(pane, out s) || s.IsDisposed) return; var host = ((TabControl)View.Get(pane, "Tabs")).SelectedTab == null ? null : Live.Current(pane); /* 켜는 중에는 아직 탭이 없다 */ string p = host == null ? null : View.Get(host, "ParsingName") as string; var spot = Near(host, p);
            bool show = !s.Tight && (spot != null || Prefs.On("hubauto")); if (s.Shown != show) { s.Shown = show; s.Visible = show; }
            if (spot == null) { s.Set(0, false, "옆 폴더가 없는 곳이에요"); s.Set(1, false, "옆 폴더가 없는 곳이에요"); return; }
            Words(pane, spot, (ok, t) => s.Set(0, ok, t), (ok, t) => s.Set(1, ok, t));
        }
        // NavBtns 가 > 를 그릴 때: 사업 이름 뒤의 > 는 › 단추 오른쪽에
        public static float Mark(object bar, ToolStripItem part, float usual)
        {
            Pair p; if (!ready || !pairs.TryGetValue(bar, out p) || p.R == null || !p.Shown || p.NameHidden || !p.R.Available || Math.Abs(p.R.Bounds.Left - part.Bounds.Right) > 2) return usual;
            return p.R.Bounds.Right + p.Gap / 2f;
        }

        sealed class Arrow : ToolStripButton
        {
            readonly ToolStrip bar; readonly Control pane; readonly int way; bool can;
            public Arrow(ToolStrip b, Control p, int w) { bar = b; pane = p; way = w; AutoSize = false; Overflow = ToolStripItemOverflow.Never; DisplayStyle = ToolStripItemDisplayStyle.None; Available = false; AccessibleName = w < 0 ? "이전 옆 폴더로" : "다음 옆 폴더로"; }
            public bool Can { get { return can; } }
            public void Set(bool ok, string tip) { if (can != ok) { can = ok; Invalidate(); } if (ToolTipText != tip) ToolTipText = tip; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; float k = Dress.K(bar); Color back = bar.BackColor.A == 255 ? bar.BackColor : Theme.Field; bool active = false; try { active = (bool)View.Get(pane, "active"); } catch (Exception) { }
                bool hot = can && Selected, down = hot && Pressed; var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f); var smooth = g.SmoothingMode;
                Color face = can ? Strip.FaceOn(back, active, hot, down, true) : back, edge = can ? (active ? Dress.Nudge(face, back, 3) : Strip.EdgeOn(back)) : Theme.Mix(back, Theme.Text, 0.25), ink = can ? (active ? Strip.Best(face) : Strip.Ink(Theme.Text, face)) : Theme.Mix(Strip.Ink(Theme.Text, back), back, 0.62);
                Dress.Box(g, r, 5 * k, face, edge, 1); Dress.Chevron(g, Width / 2f, Height / 2f + (down ? 1 : 0), k, ink, way < 0 ? 2 : 3); g.SmoothingMode = smooth;
            }
        }

        // ── 넘기기 ──
        public static void Go(Control pane, int step)
        {
            var host = Live.Current(pane); if (host == null || !Enabled) return; string now = View.Get(host, "ParsingName") as string; var spot = Near(host, now); if (spot == null) return;
            View.Call(View.Main, "SetActive", pane, true);
            var names = Hubs.Names(spot.Hub); int i = Hubs.IndexOf(names, spot.Project); if (i < 0 || i + step < 0 || i + step >= names.Count) return;
            var want = wants.GetOrCreateValue(host); if (want.Busy) return; string inner = Wanted(host) ?? spot.Inner;
            string next = Path.Combine(spot.Hub, names[i + step]), goal = inner.Length == 0 ? next : Path.Combine(next, inner); want.Busy = true; var late = new System.Windows.Forms.Timer { Interval = 500 };
            late.Tick += (s, e) => { late.Stop(); if (want.Busy) View.Call(View.Main, "ShowStatus", "  " + names[i + step] + " 폴더를 찾고 있어요…"); }; late.Start();
            new Thread(() =>
            {
                int got = 0; try { got = Directory.Exists(goal) ? 2 : Directory.Exists(next) ? 1 : 0; } catch (Exception) { }
                try { View.Main.BeginInvoke((Action)(() => { late.Dispose(); want.Busy = false; View.Try("옆 폴더로", () => Land(pane, host, want, now, next, goal, inner, got)); })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "KanKanView.flip" }.Start();
        }
        static void Land(Control pane, Control host, Want want, string from, string next, string goal, string inner, int got)
        {
            if (host.IsDisposed || !Hubs.Same(View.Get(host, "ParsingName") as string, from)) return;      // 그 사이 다른 곳으로 갔으면 그만둠
            if (got == 0) { Say(host, "‘" + Hubs.NameOf(next) + "’ 폴더를 열 수 없어요"); return; }
            string at = want.At = got == 2 ? goal : next; want.Inner = inner; want.Seen = false;
            string stop = "‘" + inner + "’ 폴더가 없어서 " + Stopped; if (got == 2) Hush(host);
            if (!(bool)View.Get(host, "IsPinned")) { if (got == 1) Say(host, stop); View.Call(host, "Go", at); return; }
            // 고정한 탭이면 칸칸이 새 탭으로 연다: 기억과 알림도 새 탭에 붙인다
            string level = want.Hub; want.At = want.Inner = null; View.Call(host, "Go", at); int left = 20; var t = new System.Windows.Forms.Timer { Interval = 100 };
            t.Tick += (s, e) =>
            {
                var other = pane.IsDisposed ? null : Live.Current(pane); bool there = other != null && other != host && Hubs.Same(View.Get(other, "ParsingName") as string, at) && View.Get(other, "fileRows") != null; if (!there && --left > 0) return; t.Dispose(); if (!there) return;
                View.Try("옆 폴더로", () => { var moved = wants.GetOrCreateValue(other); moved.At = at; moved.Inner = inner; moved.Hub = level; moved.Seen = true; if (got == 1) Say(other, stop); Refresh(); });
            }; t.Start();
        }
        // 그 칸 아래 줄에 6초 동안 보인다(칸칸의 알림 자리)
        public static void Say(Control host, string text)
        {
            var box = View.Get(host, "fileRows"); if (box == null) { View.Call(View.Main, "ShowStatus", "  " + text); return; }
            View.Set(box, "notice", text); View.Set(box, "noticeAt", DateTime.Now); View.Call(box, "UpdateHint");
        }

        // ── 칸 아래 줄: '3개 · 사업 5개 중 2번째' ──
        sealed class End { public string Text = ""; } static readonly ConditionalWeakTable<object, End> tails = new ConditionalWeakTable<object, End>();
        static void Foot(Live.Rows r) { var hint = (Control)View.Get(r.Box, "hint"); hint.TextChanged += (s, e) => { try { Tail(r); } catch (Exception x) { View.Log("사업 몇 번째: " + x.Message); } }; Tail(r); }
        static void Tail(Live.Rows r)
        {
            if (!Enabled || r.Box.IsDisposed) return; Wanted(r.Host); var hint = (Control)View.Get(r.Box, "hint"); string count = View.Get(r.Box, "countText") as string;
            if (string.IsNullOrEmpty(count) || !hint.Text.EndsWith(count)) return; string tail = "";
            var spot = Near(r.Host, View.Get(r.Box, "currentFolder") as string); if (spot != null && spot.Plain) spot = null; var names = spot == null ? null : Hubs.Names(spot.Hub); int i = spot == null ? -1 : Hubs.IndexOf(names, spot.Project);
            Pair p; bool hidden = pairs.TryGetValue(View.Get(r.Pane, "crumbs"), out p) && p.NameHidden;      // 좁아서 사업 이름이 안 보이면 여기에 적는다
            if (i >= 0) tail = " · " + (hidden && spot.Inner.Length > 0 ? spot.Project + " · " : "") + (Hubs.Is(spot.Hub) ? "사업 " : "폴더 ") + names.Count + "개 중 " + (i + 1) + "번째";
            var last = tails.GetOrCreateValue(r.Box); string bare = last.Text.Length > 0 && count.EndsWith(last.Text) ? count.Substring(0, count.Length - last.Text.Length) : count; last.Text = tail; if (bare + tail == count) return;
            string head = hint.Text.Substring(0, hint.Text.Length - count.Length); View.Set(r.Box, "countText", bare + tail); hint.Text = head + bare + tail;
        }

        // ── 목록 오른쪽 단추 메뉴: 사업 모음 정하기·빼기 ──
        static void Menu(Live.Rows r)
        {
            var menu = r.List.ContextMenuStrip; if (menu == null) return; string near = (string)View.Call(Live.Kind("L"), "T", "즐겨찾기에 추가"), folder = null;
            var add = new ToolStripMenuItem("사업 모음으로 정하기") { Visible = false }; var at = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Name == near || i.Text == near);
            add.Click += (s, e) => { if (folder != null) View.Try("사업 모음", () => Choose(r.Host, folder, !Hubs.Is(folder))); };
            if (at == null) menu.Items.Add(add); else menu.Items.Insert(menu.Items.IndexOf(at) + 1, add);
            menu.Opening += (s, e) =>
            {
                folder = null; add.Visible = false;
                try
                {
                    if (!Enabled && !DocTable.Enabled) return; var sel = (string[])View.Call(r.Box, "SelectedPaths"); string here = View.Get(r.Box, "currentFolder") as string;
                    if (sel.Length > 1 || here == null || here.StartsWith("::")) return; if (sel.Length == 1 && !Directory.Exists(sel[0])) return;
                    string f = sel.Length == 1 ? sel[0] : here; bool on = Hubs.Is(f); if (!on && Hubs.Find(f) != null) return;      // 사업 안쪽 폴더에서는 안 보임
                    folder = f; add.Text = on ? "사업 모음에서 빼기" : Enabled ? "사업 모음으로 정하기 (‹ ›로 넘겨 보기)" : "사업 모음으로 정하기 (서류표로 보기)"; add.ToolTipText = on ? "서류표가 사라지고, ‹ ›는 지금 폴더의 옆 폴더로 가요. 폴더와 파일은 그대로예요." : "이 폴더 바로 아래 폴더들을 ‘사업’으로 보고, 안쪽 폴더에서 ‹ ›로 옆 사업의 같은 폴더에 가요."; add.Visible = true;
                }
                catch (Exception) { }
            };
        }
        internal static void Choose(Control host, string folder, bool on)
        {
            Hubs.Put(folder, on); if (!on) foreach (var r in Live.All.ToList()) Tail(r);
            Say(host, on ? "‘" + Hubs.NameOf(folder) + "’: 사업 모음으로 정했어요" + (Enabled ? " · 안쪽 폴더에서 ‹ ›로 옆 사업의 같은 폴더에 가요" : "") : "‘" + Hubs.NameOf(folder) + "’: 사업 모음에서 뺐어요");
        }

        // 시험: hub set 경로 | hub unset 경로 | hub go 칸 -1 | hub state 칸
        public static string Test(string arg)
        {
            var w = arg.Split(new[] { ' ' }, 2); string a = w.Length > 1 ? w[1] : "";
            if (w[0] == "set" || w[0] == "unset") { Hubs.Put(a, w[0] == "set"); return arg; }
            if (w[0] == "pick") { var n = a.Split(' '); var m = Pick(Probe.PaneAt(int.Parse(n[0]))); if (n.Length > 1) ((ToolStripMenuItem)m.Items[int.Parse(n[1])]).PerformClick(); return string.Join(" | ", m.Items.Cast<ToolStripMenuItem>().Select(i => (i.Checked ? "✓" : "") + i.Text).ToArray()); }
            if (w[0] == "tip") { var n = a.Split(' '); Side q; if (!sides.TryGetValue(Probe.PaneAt(int.Parse(n[0])), out q)) return "단추 없음"; var at = (IntPtr)((14 << 16) | (n[1] == "-1" ? q.Width / 4 : q.Width * 3 / 4)); SendMessage(q.Handle, 0x200, IntPtr.Zero, at); var t = (ToolTip)View.Get(View.Main, "Tip"); string text = t.GetToolTip(q); bool was = t.ShowAlways; t.ShowAlways = true; t.Show(text, q, 0, q.Height + 4, 3000); for (int z0 = 0; z0 < 30; z0++) { Application.DoEvents(); System.Threading.Thread.Sleep(10); } IntPtr h = (IntPtr)typeof(ToolTip).GetProperty("Handle", View.All).GetValue(t, null); Rectangle z; GetWindowRect(h, out z); using (var bmp = new Bitmap(Math.Max(1, z.Width - z.X), Math.Max(1, z.Height - z.Y))) { using (var g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 0); g.ReleaseHdc(dc); } t.ShowAlways = was; bmp.Save(System.IO.Path.Combine((string)View.Get(typeof(Shot), "Out"), n[2] + ".png")); } return text.Replace("\n", "/"); }
            if (w[0] == "mouse") { var n = a.Split(' '); Side q; if (!sides.TryGetValue(Probe.PaneAt(int.Parse(n[0])), out q)) return "단추 없음"; bool r = n.Length > 2; var at = (IntPtr)(((q.Height / 2) << 16) | (n[1] == "-1" ? q.Width / 4 : q.Width * 3 / 4)); SendMessage(q.Handle, 0x200, IntPtr.Zero, at); SendMessage(q.Handle, r ? 0x204 : 0x201, (IntPtr)(r ? 2 : 1), at); SendMessage(q.Handle, r ? 0x205 : 0x202, IntPtr.Zero, at); return "마우스 " + a; }
            if (w[0] == "side") { var n = a.Split(' '); Side q; if (!sides.TryGetValue(Probe.PaneAt(int.Parse(n[0])), out q)) return "단추 없음"; if (n.Length > 1) q.Press(n[1] == "-1" ? 0 : 1); return q.Visible + " " + q.Bounds + " " + (q.Can[0] ? "" : "(흐림)") + q.Say[0].Replace("\n", "/") + " | " + (q.Can[1] ? "" : "(흐림)") + q.Say[1].Replace("\n", "/") + " 곳=" + View.Get(Live.Current(Probe.PaneAt(int.Parse(n[0]))), "ParsingName"); }
            if (w[0] == "go") { var n = a.Split(' '); var q = pairs.GetOrCreateValue(View.Get(Probe.PaneAt(int.Parse(n[0])), "crumbs")); var b = n[1] == "-1" ? q.L : q.R; b.PerformClick(); return arg + (b.Can ? "" : " (흐림)"); }
            var pane = Probe.PaneAt(int.Parse(a)); var bar = (ToolStrip)View.Get(pane, "crumbs"); Pair p = pairs.GetOrCreateValue(bar); var box = View.Get(View.Get(pane, "Current"), "fileRows");
            return "칸" + a + " 폭" + bar.Width + " [" + string.Join(" ", bar.Items.Cast<ToolStripItem>().Where(i => i.Available).Select(i => (i == p.L ? "‹" : i == p.R ? "›" : i.Text) + (i is Arrow && !((Arrow)i).Can ? "흐림" : "") + i.Bounds.X + "+" + i.Width).ToArray()) + "] 말=" + (p.R.ToolTipText ?? "").Replace("\n", "/") + " 아래=" + ((Control)View.Get(box, "hint")).Text + " 곳=" + View.Get(box, "currentFolder");
        }
    }
}
