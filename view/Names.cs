using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.0 긴 이름은 가운데를 줄여 끝((2)·최종·날짜·확장자)이 보이게, 좁은 칸은 열을 폭에 맞춘다. 끄기: midname=0 / colfit=0
    static class Names
    {
        sealed class Fit { public Live.Rows R; public bool Mine, Queued, Fill; public string Manual, Tip; public ListViewItem Tipped; public Head H; public int Rev, From; public string SnugKey; public int[] Snugs; }
        static readonly Dictionary<string, string> cuts = new Dictionary<string, string>();
        static readonly Dictionary<string, int> chips = new Dictionary<string, int>(); static Font chipFont; static bool? showChip; static DateTime chipAt;
        static Type compare; static readonly int[] order = { 5, 2, 6, 4, 3, 7, 1 };      // 좁을 때 먼저 접는 열: 확장자·종류·경로·만든 날·크기·메모·날짜

        public static void Install()
        {
            compare = Live.Kind("FolderCompare");
            Live.RowsCame += r => { if (Prefs.On("midname")) Hook(r); if (Prefs.On("colfit")) Columns(new Fit { R = r }); };
        }

        // ── 이름 가운데 줄임 ──
        static void Hook(Live.Rows r)
        {
            var list = r.List; var f = new Fit { R = r };
            var key = typeof(ListView).GetFields(View.All).FirstOrDefault(x => x.IsStatic && x.Name.Replace("_", "").ToUpperInvariant() == "EVENTDRAWSUBITEM"); if (key == null) { View.Log("이름 줄임: 자리 없음"); return; }
            var events = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component).GetProperty("Events", View.All).GetValue(list, null); object k = key.GetValue(null);
            var all = events[k] as DrawListViewSubItemEventHandler; if (all == null) return;
            var parts = all.GetInvocationList(); var body = (DrawListViewSubItemEventHandler)parts[0]; Delegate chain = (DrawListViewSubItemEventHandler)((s, e) =>
            {
                string cut = null; try { cut = Shown(r, e.Item, e.ColumnIndex, e.Bounds.Width); } catch (Exception) { }
                if (cut == null) { body(s, e); return; }
                var mine = new DrawListViewSubItemEventArgs(e.Graphics, e.Bounds, e.Item, new ListViewItem.ListViewSubItem(null, cut), e.ItemIndex, e.ColumnIndex, e.Header, e.ItemState);
                body(s, mine); e.DrawDefault = mine.DrawDefault;
            });
            foreach (var p in parts.Skip(1)) chain = Delegate.Combine(chain, p);
            events[k] = chain; list.Invalidate();
            list.MouseMove += (s, e) => { try { Tip(f, list.GetItemAt(e.X, e.Y)); } catch (Exception) { } };
        }
        // 잘린 이름에 마우스를 올리면 전체 이름(메모가 있으면 다음 줄에)
        static void Tip(Fit f, ListViewItem item)
        {
            if (item == f.Tipped) return;
            if (f.Tipped != null) f.Tipped.ToolTipText = f.Tip; f.Tipped = null; if (item == null || f.R.List.View != System.Windows.Forms.View.Details) return;
            int col = NameColumn(f.R); if (col < 0 || col >= item.SubItems.Count) return; string path = item.Tag as string, more = ""; int wide = f.R.List.Columns[col].Width; bool cut = Shown(f.R, item, col, wide) != null;
            if (path != null)      // 줄에 붙은 표시가 무슨 뜻인지
            {
                if (Fold.BadgeWidth(f.R, path, wide, f.R.List.Font) > 0) more += "\n이전 판: 같은 문서의 옛 파일을 접어 뒀어요. 표시를 누르면 펼쳐져요.";
                if (FormCopy.Is(path)) more += "\n서식: 열 때 사본을 만들어 열지 물어봐요. 오른쪽 클릭으로 지울 수 있어요.";
                if (Deep.Is(f.R)) more += "\n흐린 글씨는 파일이 든 안쪽 폴더예요. 누르면 그 폴더로 가요.";
            }
            if (!cut && more.Length == 0) return;
            f.Tipped = item; f.Tip = item.ToolTipText; item.ToolTipText = item.SubItems[col].Text + (string.IsNullOrEmpty(f.Tip) ? "" : "\n" + f.Tip) + more;
        }
        static int NameColumn(Live.Rows r) { return Array.IndexOf((int[])View.Get(r.Box, "detailColumns"), 0); }

        // 줄여야 하면 줄인 글, 다 들어가면 null
        static string Shown(Live.Rows r, ListViewItem item, int col, int width)
        {
            var list = r.List; if (list.View != System.Windows.Forms.View.Details || width < 80 || SystemInformation.HighContrast || NameColumn(r) != col || col >= item.SubItems.Count) return null;
            string full = item.SubItems[col].Text; string path = item.Tag as string ?? full; int badge = Fold.BadgeWidth(r, item.Tag as string, width, list.Font), more = FormCopy.BadgeWidth(item.Tag as string, list.Font) + Deep.BadgeWidth(r, item.Tag as string, width, list.Font); if (more > 0) badge += more + Math.Max(0, 40 - Chip(path, width, list.Font));      // 이전 판 배지 자리는 이름 줄임보다 먼저 비워 둔다
            if (full.Length < 8 && badge == 0) return null;
            int room = width - 30 - Chip(path, width, list.Font) - badge;
            if (TextRenderer.MeasureText(full, list.Font, Size.Empty, TextFormatFlags.NoPrefix).Width <= room) return null;
            int mark = (int)View.Call(compare, "MarkOf", r.Host, path); if (mark != 0) room -= TextRenderer.MeasureText((string)View.Call(compare, "WordOf", mark), list.Font).Width + 4;
            if (room < 50) return null;
            string id = room + "|" + list.Font.Size + "|" + full, made;
            if (!cuts.TryGetValue(id, out made)) { if (cuts.Count > 4000) cuts.Clear(); cuts[id] = made = Cut(full, s => TextRenderer.MeasureText(s, list.Font, Size.Empty, TextFormatFlags.NoPrefix).Width <= room); }
            return made;
        }
        internal static int Chip(string path, int width, Font font)
        {
            if (width < 170) return 0; if (showChip == null || (DateTime.UtcNow - chipAt).TotalSeconds > 2) { showChip = (bool)View.Get(Live.Kind("ExtensionChip"), "Show"); chipAt = DateTime.UtcNow; } if (!showChip.Value) return 0;
            if (chipFont != font) { chips.Clear(); chipFont = font; }
            string ext = Path.GetExtension(path).ToLowerInvariant(); int w; if (chips.TryGetValue(ext, out w)) return w;
            var args = new object[] { path, null, null }; if ((bool)Live.Kind("ExtensionChip").GetMethod("Of", View.All).Invoke(null, args))
                using (var small = new Font(font.FontFamily, Math.Max(7f, font.SizeInPoints - 1.5f), FontStyle.Bold)) w = TextRenderer.MeasureText((string)args[1], small, Size.Empty, TextFormatFlags.NoPadding).Width + 12;
            return chips[ext] = w;
        }
        public static string Cut(string full, Func<string, bool> fits)
        {
            int dot = full.LastIndexOf('.'), ext = dot > 0 && full.Length - dot <= 6 ? full.Length - dot : 0, lo = 1, hi = full.Length - 1; string best = null;
            while (lo <= hi)
            {
                int n = (lo + hi) / 2, tail = Math.Min(n - 1, Math.Max((int)(n * 0.45), Math.Min(ext + 5, n / 2 + 2))), head = n - tail;
                if (head > 0 && char.IsHighSurrogate(full[head - 1])) head--; int from = full.Length - tail; if (from < full.Length && from > 0 && char.IsLowSurrogate(full[from])) from++;
                string t = full.Substring(0, head).TrimEnd() + "…" + full.Substring(from).TrimStart();
                if (fits(t)) { best = t; lo = n + 1; } else hi = n - 1;
            }
            return best;
        }

        // ── 열 너비 자동(v1.32.0): 날짜·종류·크기 열은 글자 길이에 맞춘다. 사람이 끌어 바꾼 열은 그 폴더에서 그대로 두고, 경계선을 두 번 누르면 다시 자동. 끄기: colauto=0 ──
        static List<KeyValuePair<string, int>> hand; static string HandFile { get { return Path.Combine(View.DataDir, "colwidth.txt"); } }      // 폴더|열|너비 한 줄씩, 새것이 뒤
        static List<KeyValuePair<string, int>> Hand
        {
            get
            {
                if (hand != null) return hand; hand = new List<KeyValuePair<string, int>>();
                foreach (string s in SafeFile.LinesOrMark(HandFile, 1500) ?? new string[0]) { int k = s.LastIndexOf('|'), w; if (k > 0 && int.TryParse(s.Substring(k + 1), out w) && w >= 24 && w <= 4096) hand.Add(new KeyValuePair<string, int>(s.Substring(0, k), w)); } return hand;
            }
        }
        static int HandWidth(string key) { int i = Hand.FindIndex(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase)); return i < 0 ? 0 : Hand[i].Value; }
        static string Key(Fit f, int field) { return View.Get(f.R.Box, "currentFolder") + "|" + field; }
        static void Mark(Fit f, int column, bool mine)
        {
            var fields = (int[])View.Get(f.R.Box, "detailColumns"); if (column < 0 || column >= fields.Length || fields[column] == 0) return; string k = Key(f, fields[column]); int w = f.R.List.Columns[column].Width, had = HandWidth(k); if (mine ? had == w || w < 24 : had == 0) return;
            Hand.RemoveAll(x => string.Equals(x.Key, k, StringComparison.OrdinalIgnoreCase)); if (mine) Hand.Add(new KeyValuePair<string, int>(k, w)); if (Hand.Count > 600) Hand.RemoveRange(0, Hand.Count - 500);
            View.Try("열 너비 저장", () => SafeFile.Write(HandFile, SafeFile.Bytes(Hand.Select(x => x.Key + "|" + x.Value).ToList(), true)));
        }
        // 제목 줄 경계선: 끌기가 끝남(-327·-307) = 직접 정함, 두 번 누름(-325·-305) = 다시 자동
        sealed class Head : NativeWindow
        {
            readonly Fit f; readonly Action later; public Head(Fit x, Action l) { f = x; later = l; var v = x.R.List; v.HandleCreated += (s, e) => AssignHandle(v.Handle); v.HandleDestroyed += (s, e) => ReleaseHandle(); if (v.IsHandleCreated) AssignHandle(v.Handle); }
            protected override void WndProc(ref Message m)
            {
                // 본체가 목록을 다시 채우면(그리기 멈춤 → 다시 켬) 줄 수가 같아도 너비를 새로 잰다
                if (m.Msg == 0xB && m.WParam == IntPtr.Zero && !f.Mine) { f.Rev++; f.Fill = true; } else if (m.Msg == 0xB && m.WParam != IntPtr.Zero && f.Fill) { f.Fill = false; later(); }
                if (m.Msg == 0x4E && m.LParam != IntPtr.Zero)
                {
                    int code = System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, IntPtr.Size * 2), item = code <= -305 && code >= -327 ? System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, IntPtr.Size * 3) : -1; if ((code == -326 || code == -306) && item >= 0 && item < f.R.List.Columns.Count) f.From = f.R.List.Columns[item].Width;
                    if (code == -325 || code == -305) { bool name = true; try { name = ((int[])View.Get(f.R.Box, "detailColumns"))[item] == 0; } catch (Exception) { } if (!name && Prefs.On("colauto")) { View.Try("열 자동", () => { Mark(f, item, false); f.Manual = null; later(); }); return; } }
                    if ((code == -327 || code == -307) && Prefs.On("colauto")) { string at = Where(f); f.R.List.BeginInvoke((Action)(() => View.Try("열 너비", () => { if (at == Where(f) && item >= 0 && item < f.R.List.Columns.Count && f.R.List.Columns[item].Width != f.From) Mark(f, item, true); }))); }      // 놓은 뒤의 너비를 적는다
                }
                base.WndProc(ref m);
            }
        }
        // 열마다 제목과 글자가 다 들어가는 너비. 긴 글자 몇 개만 재면 된다
        // v1.34.1: 줄을 열마다 따로, 한 줄씩 윈도우에 물어 읽던 것 → 목록 부품이 이미 가진 줄 묶음을 한 번만 훑는다(1만 개 폴더에서 화면이 덜 멈춤). 숫자 폭이 모두 같은 글꼴이면 숫자만 다른 글자는 한 번만 잰다
        static readonly FieldInfo table = typeof(ListView).GetField("listItemsTable", View.All); static readonly Dictionary<string, int> widths = new Dictionary<string, int>(); static string widthFont; static bool evenDigits;
        static int Measure(string t, Font font) { return TextRenderer.MeasureText(t, font, Size.Empty, TextFormatFlags.NoPrefix).Width; }
        static IEnumerable<ListViewItem> Lines(ListView list)
        {
            const int most = 6000; int n = list.Items.Count; var all = list.IsHandleCreated && !list.VirtualMode && table != null ? table.GetValue(list) as System.Collections.Hashtable : null;
            if (all == null || all.Count != n || all.Keys.Cast<object>().Any(k => !(k is int))) { for (int i = 0; i < Math.Min(n, most); i++) yield return list.Items[i]; yield break; }
            int last = int.MaxValue; if (n > most) { var ids = all.Keys.Cast<int>().ToArray(); Array.Sort(ids); last = ids[most - 1]; }      // 번호는 넣은 차례 = 보이는 차례
            foreach (System.Collections.DictionaryEntry e in all) if ((int)e.Key <= last) yield return (ListViewItem)e.Value;
        }
        static int[] Snug(ListView list, int columns)
        {
            var font = list.Font; string name = font.Name + font.Size + font.Style; if (widthFont != name || widths.Count > 3000) { widths.Clear(); widthFont = name; evenDigits = Enumerable.Range(0, 10).Select(i => Measure(new string((char)('0' + i), 20), font)).Distinct().Count() == 1; }
            var top = new int[columns]; var longs = new Dictionary<string, int>[columns]; for (int c = 0; c < columns; c++) longs[c] = new Dictionary<string, int>();
            foreach (var item in Lines(list))
            {
                var subs = item.SubItems; for (int c = 0; c < columns && c < subs.Count; c++)
                {
                    string t = subs[c].Text; int z = 0; foreach (char x in t) z += x > 0x2E7F ? 2 : 1; if (z == 0 || z < top[c] - 2) continue;      // 한글은 두 칸으로 셈
                    var some = longs[c]; if (z > top[c]) { int now = top[c] = z; foreach (string old in some.Where(x => x.Value < now - 2).Select(x => x.Key).ToList()) some.Remove(old); }
                    if (evenDigits) { var x = t.ToCharArray(); for (int i = 0; i < x.Length; i++) if (x[i] >= '1' && x[i] <= '9') x[i] = '0'; t = new string(x); }
                    if (some.Count < 80 || z == top[c] && some.Count < 160) some[t] = z;
                }
            }
            var r = new int[columns]; for (int c = 0; c < columns; c++)
            {
                r[c] = TextRenderer.MeasureText(list.Columns[c].Text.TrimEnd(' ', '▲', '▼') + " ▼", font).Width;
                foreach (string t in longs[c].Keys) { int w; if (!widths.TryGetValue(t, out w)) widths[t] = w = Measure(t, font); r[c] = Math.Max(r[c], w); } r[c] += 22;      // 본체가 글자 양옆을 비우고 그림
            }
            return r;
        }

        // 한 번 잰 것은 줄이 바뀔 때까지 다시 쓴다(칸 크기를 끄는 동안 줄마다 다시 읽지 않게)
        static int SnugOf(Fit f, int[] fields, int i)
        {
            var list = f.R.List; string key = View.Get(f.R.Box, "currentFolder") + "|" + list.Items.Count + "|" + list.Font.Name + list.Font.Size + "|" + f.Rev + "|" + string.Join(",", fields.Select(x => x.ToString()).ToArray());
            if (f.SnugKey != key) { f.Snugs = Snug(list, fields.Length); f.SnugKey = key; } return f.Snugs[i];
        }

        // ── 열을 칸 폭에 맞추기: 이름을 먼저 줄이고, 그래도 모자라면 덜 중요한 열을 접는다. 넓어지면 되돌린다. 저장된 열 너비는 건드리지 않는다. ──
        static void Columns(Fit f)
        {
            var list = f.R.List;
            Action later = () => { if (f.Queued || !list.IsHandleCreated) return; f.Queued = true; list.BeginInvoke((Action)(() => { f.Queued = false; View.Try("열 맞춤", () => Squeeze(f)); })); };
            list.ClientSizeChanged += (s, e) => { f.Manual = null; later(); };      // 크기가 바뀌는 도중에 열을 바꾸면 가로 막대가 옛 폭으로 남아 한 박자 뒤에 함
            list.ColumnWidthChanging += (s, e) => { if (!f.Mine && e.ColumnIndex < list.Columns.Count - 1 && list.Columns[e.ColumnIndex].Width == 0) { e.Cancel = true; e.NewWidth = 0; } };      // 접어 둔 열이 옆 경계선에 끌려 나와 저장된 너비를 바꾸지 않게
            list.ColumnWidthChanged += (s, e) =>
            {
                if (f.Mine) return; if (!(bool)View.Get(f.R.Box, "fittingColumns")) f.Manual = Where(f);       // 사람이 끌어 바꾼 너비는 창 크기나 폴더가 바뀔 때까지 그대로 둠
                later();
            };
            f.H = new Head(f, later); ((Control)View.Get(f.R.Box, "hint")).TextChanged += (s, e) => { f.Rev++; later(); };      // 목록이 새로 채워지면 다시 잰다
            Squeeze(f);
        }
        static string Where(Fit f) { return f.R.List.ClientSize.Width + "|" + View.Get(f.R.Box, "currentFolder"); }
        static void Squeeze(Fit f)
        {
            var list = f.R.List; var box = f.R.Box; if (box.IsDisposed || list.View != System.Windows.Forms.View.Details || !box.Visible) return;
            var fields = (int[])View.Get(box, "detailColumns"); int client = list.ClientSize.Width, n = Array.IndexOf(fields, 0); if (n < 0 || client < 60 || list.Columns.Count != fields.Length + 1 || (bool)View.Get(box, "fittingColumns")) return;
            if (f.Manual != null) { if (f.Manual == Where(f)) return; f.Manual = null; }
            var pane = View.Get(f.R.Host, "OwnerPane"); var usual = (int[])View.Get(Live.Kind("FileColumns"), "Widths"); object memory = pane == null ? null : View.Call(pane, "MemoryFor", View.Get(box, "currentFolder"), false); var own = memory == null ? null : (int[])View.Get(memory, "Widths");
            var want = fields.Select(x => own != null && own[x] > 0 ? own[x] : usual[x]).ToArray(); if (Prefs.On("colauto")) for (int i = 0; i < fields.Length; i++) if (fields[i] >= 1 && fields[i] <= 5) { int set = HandWidth(Key(f, fields[i])); want[i] = set > 0 ? set : list.Items.Count > 0 ? SnugOf(f, fields, i) : list.Columns[i].Width >= 24 ? list.Columns[i].Width : want[i]; } /* 불러오는 동안은 지금 너비 그대로 */ int least = Math.Min(want[n], 10 * list.Font.Height), others = want.Sum() - want[n];
            foreach (int field in order) { if (others + least <= client) break; int i = Array.IndexOf(fields, field); if (i < 0) continue; others -= want[i]; want[i] = 0; }
            want[n] = Math.Max(least, client - others);
            if (Enumerable.Range(0, fields.Length).All(i => list.Columns[i].Width == want[i])) return;
            f.Mine = true; View.Set(box, "fittingColumns", true);
            list.BeginUpdate();     // 열을 하나 바꿀 때마다 목록 전체를 다시 그리고 막대를 다시 재던 것 → 다 바꾼 뒤 한 번만
            try { list.Columns[fields.Length].Width = 0; foreach (int i in Enumerable.Range(0, fields.Length).OrderBy(i => want[i] - list.Columns[i].Width)) if (list.Columns[i].Width != want[i]) list.Columns[i].Width = want[i]; }
            finally { View.Set(box, "fittingColumns", false); f.Mine = false; try { View.Call(box, "FitTrailingColumn"); } finally { list.EndUpdate(); } }
        }
        public static string TestState()
        {
            return string.Join("\r\n", Live.All.Where(r => r.List.Visible && r.List.View == System.Windows.Forms.View.Details).Select(r => "   폭" + r.List.ClientSize.Width + " 열=" + string.Join(",", r.List.Columns.Cast<ColumnHeader>().Select(c => c.Text + c.Width).ToArray())
                + " 줄임=" + string.Join(" / ", r.List.Items.Cast<ListViewItem>().Select(i => Shown(r, i, NameColumn(r), r.List.Columns[NameColumn(r)].Width)).Where(x => x != null).Take(4).ToArray())).ToArray());
        }
        // 시험: 칸 열 너비(0 = 경계선 두 번 누름). 제목 줄이 보내는 알림을 그대로 흉내 냄
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        public static string TestTime(int pane) { var list = Live.All.First(x => x.Pane == Probe.PaneAt(pane) && x.List.Visible).List; var w = System.Diagnostics.Stopwatch.StartNew(); Snug(list, list.Columns.Count - 1); return list.Items.Count + "줄 " + w.Elapsed.TotalMilliseconds.ToString("0.0") + "ms"; }
        public static void TestDrag(int pane, int col, int width)
        {
            var list = Live.All.First(x => x.Pane == Probe.PaneAt(pane) && x.List.Visible).List; IntPtr head = SendMessage(list.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero), p = System.Runtime.InteropServices.Marshal.AllocHGlobal(64);
            try
            {
                for (int i = 0; i < 64; i++) System.Runtime.InteropServices.Marshal.WriteByte(p, i, 0); System.Runtime.InteropServices.Marshal.WriteInt32(p, IntPtr.Size * 3, col);
                if (width != 0) { System.Runtime.InteropServices.Marshal.WriteInt32(p, IntPtr.Size * 2, -326); SendMessage(list.Handle, 0x4E, IntPtr.Zero, p); } if (width > 0) list.Columns[col].Width = width;      // -1 = 누르기만 하고 안 끎
                System.Runtime.InteropServices.Marshal.WriteIntPtr(p, head); System.Runtime.InteropServices.Marshal.WriteInt32(p, IntPtr.Size * 2, width != 0 ? -327 : -325); System.Runtime.InteropServices.Marshal.WriteInt32(p, IntPtr.Size * 3, col); SendMessage(list.Handle, 0x4E, IntPtr.Zero, p);
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(p); }
        }
        public static string TestTip(int pane) { var r = Live.All.First(x => x.Pane == Probe.PaneAt(pane) && x.List.Visible); var f = new Fit { R = r }; return string.Join(" || ", r.List.Items.Cast<ListViewItem>().Take(40).Select(i => { Tip(f, i); return f.Tipped == null ? null : i.ToolTipText.Replace("\n", "⏎"); }).Where(x => x != null).Take(3).ToArray()); }
    }

    // v1.26.0 창을 줄이면 미리보기도 같이 줄어 파일 칸이 눌리지 않는다. 넓히면 정해 둔 크기로 돌아온다(저장된 크기는 그대로). 끄기: dockfit=0
    static class DockFit
    {
        static Control host, content; static bool busy; static int[] sign;
        public static void Install()
        {
            if (!Prefs.On("dockfit")) return;
            host = (Control)View.Get(View.Main, "previewHost"); content = (Control)View.Get(View.Main, "content");
            ((Splitter)View.Get(View.Main, "previewSplit")).SplitterMoved += (s, e) => { if (!busy && host.Visible) Prefs.Put("dockroom", (Flat ? "b" : "s") + Room); };       // 사람이 직접 정한 크기는 그 창 크기까지 존중
            EventHandler go = (s, e) => View.Try("미리보기 폭", Fit);
            View.Main.ClientSizeChanged += go; host.VisibleChanged += go; host.DockChanged += go; host.ParentChanged += go;
            var t = new Timer { Interval = 500 }; t.Tick += (s, e) => { if (View.Main.IsDisposed) { t.Stop(); return; } var now = new[] { host.Visible ? 1 : 0, (int)host.Dock, Room, Cells(false), Cells(true) }; if (sign == null || !sign.SequenceEqual(now)) { sign = now; Fit(); } }; t.Start();
            Fit();
        }
        static bool Flat { get { return host.Dock == DockStyle.Bottom; } }
        static int Room { get { return Flat ? content.Height + host.Height : content.Width + host.Width; } }
        static int Cells(bool rows) { var a = Live.Panes.Where(p => p.Visible).Select(p => p.Parent == null ? Point.Empty : p.PointToScreen(Point.Empty)).ToList(); return Math.Max(1, (rows ? a.Select(p => p.Y / 8) : a.Select(p => p.X / 8)).Distinct().Count()); }
        static void Fit()
        {
            if (busy || !host.Visible || View.Main.WindowState == FormWindowState.Minimized || host.Dock != DockStyle.Left && host.Dock != DockStyle.Right && host.Dock != DockStyle.Bottom) return;
            int room = Room, chosen = (int)View.Get(View.Main, "previewDockSize"); if (room < 300) return;
            string kept = Prefs.Get("dockroom", ""); int okay; bool mine = kept.Length > 1 && kept[0] == (Flat ? 'b' : 's') && int.TryParse(kept.Substring(1), out okay) && room >= okay;
            float k = Theme.Dpi; int need = (int)Math.Min(Flat ? Cells(true) * 170 * k : Cells(false) * 250 * k, room * 0.66f);
            int size = Math.Max(140, mine ? Math.Min(chosen, room - 200) : Math.Min(chosen, room - need)), now = Flat ? host.Height : host.Width; if (now == size) return;
            busy = true; try { if (Flat) host.Height = size; else host.Width = size; } finally { busy = false; }
        }
        public static string TestState() { return "미리보기 " + host.Dock + " 보임=" + host.Visible + " 크기=" + host.Size + " 정한 크기=" + View.Get(View.Main, "previewDockSize") + " 파일 칸=" + content.Size; }
    }
}
