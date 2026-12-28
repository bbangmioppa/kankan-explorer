// v1.31.0 서식은 사본으로 열기(구상 2): 서식으로 표시한 파일을 열면 "사본을 만들어 열까요?"를 먼저 묻는다.
//  - 표시는 목록 오른쪽 단추 메뉴에서 한다. data\forms.txt 에 한 줄씩(경로|크기|고친 시간) 적는다. 파일 자체는 건드리지 않는다.
//  - 이름을 바꾸거나 옮겨도 크기·시간이 같으면 알아본다(옛 자리에 파일이 없을 때만).
//  - 같은 이름이 있으면 절대 덮어쓰지 않고 (2)를 붙인다.
//  - 막는 자리: 칸칸이 파일을 여는 길목 한 곳(FileLauncher.Runner). 한글·엑셀의 최근 문서로 열면 원본이 열린다(창에 적어 둠).
//  끄기: data\kankanview.txt 에 formcopy=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    static class FormCopy
    {
        sealed class Mark { public string Path; public long Size, Ticks; }
        static readonly object gate = new object();       // 여는 일은 뒤 스레드에서도 물어본다
        static readonly Dictionary<string, Mark> marks = new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase);
        static Func<string, IntPtr, int> usual; static bool ready; static readonly Queue<string> asks = new Queue<string>(); static Ask cur;
        public static bool Enabled { get { return ready && Prefs.On("formcopy"); } }
        static string FileOf { get { return Path.Combine(View.DataDir, "forms.txt"); } }

        public static void Install()
        {
            if (!Prefs.On("formcopy")) return; Load();
            var f = Live.Kind("FileLauncher").GetField("Runner", View.All); usual = (Func<string, IntPtr, int>)f.GetValue(null); f.SetValue(null, (Func<string, IntPtr, int>)Run); ready = true;
            Live.RowsCame += r => { Draw(r); Menu(r); };
        }

        // ── 표시 적어 두기 ──
        static void Load()
        {
            foreach (string line in SafeFile.LinesOrMark(FileOf, 1500) ?? new string[0])
            {
                var p = line.Split('|'); if (p[0].Trim().Length == 0) continue; var m = new Mark { Path = p[0].Trim() };
                if (p.Length > 2) { long.TryParse(p[1], out m.Size); long.TryParse(p[2], out m.Ticks); } marks[m.Path] = m;
            }
        }
        static readonly object disk = new object();
        static void Save() { lock (disk) { List<string> l; lock (gate) l = marks.Values.Select(m => m.Path + "|" + m.Size + "|" + m.Ticks).ToList(); View.Try("서식 표시 저장", () => SafeFile.Write(FileOf, SafeFile.Bytes(l, true))); } }
        static bool Stamp(Mark m) { try { var f = new FileInfo(m.Path); return f.Exists && Stamp(m, f.Length, f.LastWriteTimeUtc.Ticks); } catch (Exception) { return false; } }
        static bool Stamp(Mark m, long size, long ticks) { lock (gate) { if (m.Size == size && m.Ticks == ticks) return false; m.Size = size; m.Ticks = ticks; return true; } }
        public static bool Is(string path) { if (path == null || !Enabled) return false; lock (gate) return marks.ContainsKey(path); }
        public static void Set(string[] paths, bool on)
        {
            var fresh = new List<Mark>(); foreach (string p in paths) { var m = new Mark { Path = p }; lock (gate) if (on) { marks[p] = m; fresh.Add(m); } else marks.Remove(p); }
            Save(); if (on) ThreadPool.QueueUserWorkItem(_ => { bool any = false; foreach (var m in fresh) any |= Stamp(m); if (any) Save(); });      // 크기·시간은 뒤에서(공유 폴더가 느려도 안 멈춤)
            foreach (var r in Live.All.ToList()) r.List.Invalidate();
        }
        // 이름을 바꾸거나 옮긴 서식인지: 크기와 고친 시간이 같고, 적어 둔 옛 자리에는 파일이 없을 때
        static bool Moved(string path)
        {
            FileInfo f; try { f = new FileInfo(path); if (!f.Exists) return false; } catch (Exception) { return false; }
            List<Mark> like; lock (gate) like = marks.Values.Where(m => m.Size == f.Length && m.Ticks == f.LastWriteTimeUtc.Ticks && string.Equals(Path.GetExtension(m.Path), f.Extension, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var m in like) { bool gone; try { gone = Directory.Exists(Path.GetPathRoot(m.Path)) && !File.Exists(m.Path); } catch (Exception) { gone = false; } if (gone) { lock (gate) { marks.Remove(m.Path); marks[path] = new Mark { Path = path, Size = m.Size, Ticks = m.Ticks }; } Save(); return true; } }
            return false;
        }

        // ── 여는 길목: 서식이면 묻는 창으로 돌리고, 칸칸에는 '사람이 취소'(1223)로 답한다 ──
        static int Run(string path, IntPtr owner)
        {
            try { if (Enabled && (Is(path) || Moved(path))) { View.Main.BeginInvoke((Action)(() => View.Try("서식 묻기", () => { asks.Enqueue(path); Next(); }))); return 1223; } }
            catch (Exception e) { View.Log("서식 열기: " + e); }
            return usual(path, owner);
        }
        static void Next()
        {
            if (cur != null || asks.Count == 0) return; string path = asks.Dequeue();
            using (cur = new Ask(path)) try { cur.ShowDialog(View.Main); } finally { cur = null; }
            if (asks.Count > 0) View.Main.BeginInvoke((Action)(() => View.Try("서식 묻기", Next)));
        }
        // 원본을 그대로 연다(고치면 크기·시간이 바뀌므로 다음에 볼 때 다시 적는다)
        static void OpenReal(string path)
        {
            var t = new Thread(() =>
            {
                int err; try { err = usual(path, IntPtr.Zero); } catch (Exception e) { View.Log("서식 원본: " + e.Message); err = 1155; } if (err == 0 || err == 1223) return;
                try { View.Main.BeginInvoke((Action)(() => View.Call(View.Main, "ShowStatus", "  ‘" + Path.GetFileName(path) + "’ 파일을 열지 못했어요. [다른 프로그램으로 열기]를 써 보세요"))); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "KanKanView.form" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        // 적어 둔 크기·시간을 지금 것으로(원본을 고친 뒤에도 옮긴 것을 알아보게). 뒤에서 가끔
        static void Freshen(string path) { ThreadPool.QueueUserWorkItem(_ => { Mark m; lock (gate) if (!marks.TryGetValue(path, out m)) return; if (Stamp(m)) Save(); }); }
        // 원본을 고친 뒤 목록에 새 크기·시간이 보이면 따라 적는다(디스크는 읽지 않음). 그래야 고친 다음 이름을 바꿔도 알아본다
        static void Follow(ListViewItem item, string path)
        {
            var f = View.Get(item, "Entry") as FileInfo; if (f == null) return; Mark m; lock (gate) if (!marks.TryGetValue(path, out m) || f.LastWriteTimeUtc.Ticks <= m.Ticks) return;
            if (Stamp(m, f.Length, f.LastWriteTimeUtc.Ticks)) ThreadPool.QueueUserWorkItem(_ => Save());
        }

        // ── 새 이름 ──
        static readonly Regex Tail = new Regex(@"[\s_\-]*[\(\[]?(?:서식|양식|템플릿|template|form)[\)\]]?$", RegexOptions.IgnoreCase | RegexOptions.Compiled), Head = new Regex(@"^[\(\[]?(?:서식|양식|템플릿)[\)\]]?[\s_\-]+", RegexOptions.IgnoreCase | RegexOptions.Compiled), Number = new Regex(@"^\s*[\(\[]?\d+(?:[.\-]\d+)*(?:[\)\]][\s._\-]*|[\s._\-]+)(?=\D)", RegexOptions.Compiled);      // 앞 번호만: '01. '·'2) '는 떼고 '154kV'·'3상'은 그대로
        // 착공계_서식 + ○○동 전기공사 → 착공계_○○동. 사업을 모르면 오늘 날짜(261224)
        public static string Stem(string file, string folder)
        {
            string s = Path.GetFileNameWithoutExtension(file), a = Head.Replace(Tail.Replace(s, ""), ""); if (a.Trim().Length == 0) a = s; return a.Trim() + "_" + Word(folder);
        }
        static string Word(string folder)
        {
            var spot = Hubs.Find(folder); if (spot != null) { string n = Number.Replace(spot.Project, "").Trim(), w = n.Split(new[] { ' ', '_' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(); if (w != null) return w; }
            return DateTime.Now.ToString("yyMMdd");
        }
        static readonly Regex Reserved = new Regex(@"^(?:con|prn|aux|nul|com\d|lpt\d)(?:\..*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static string Wrong(string stem)
        {
            if (stem.Length == 0) return "새 이름을 적어 주세요"; if (stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "이름에 \\ / : * ? \" < > | 는 쓸 수 없어요"; return Reserved.IsMatch(stem) || stem.EndsWith(".") ? "Windows에서 못 쓰는 이름이에요" : null;
        }
        // 겹치지 않는 이름으로 만든다. 만든 경로를 돌려준다(덮어쓰지 않음)
        static string Make(string from, string folder, string stem, string ext)
        {
            using (var src = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) for (int n = 1; n < 1000; n++)
            {
                string to = Path.Combine(folder, stem + (n == 1 ? "" : " (" + n + ")") + ext); if (File.Exists(to) || Directory.Exists(to)) continue; FileStream hold;
                try { hold = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None); } catch (IOException) { if (File.Exists(to)) continue; throw; }      // 그 사이 남이 만든 파일은 건드리지 않고 다음 번호로
                try { using (hold) src.CopyTo(hold); } catch (Exception) { try { File.Delete(to); } catch (Exception) { } throw; }      // 쓰다 만 것은 우리가 방금 만든 파일이라 치운다
                return to;       // 새로 쓴 파일이라 읽기 전용·옛 날짜가 따라오지 않는다
            }
            throw new IOException("같은 이름이 너무 많아요");
        }

        // ── 묻는 창 ──
        sealed class Place { public string Folder, Text; public override string ToString() { return Text; } }
        sealed class Ask : Form
        {
            readonly string path, ext; readonly TextBox name = new TextBox(); readonly ComboBox where = new ComboBox(); readonly Label note = new Label(), tail = new Label(); readonly Button make = new TitleName.AccentButton(), real = new Button(), no = new Button(); bool typed, mine, busy;
            public Ask(string p)
            {
                path = p; ext = Path.GetExtension(p); float k = Theme.Dpi; Func<double, int> u = v => (int)Math.Round(v * k);
                Text = "서식 · " + Path.GetFileName(p); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; ShowIcon = false; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(u(460), u(222));
                Font = Theme.Ui(9.5f, FontStyle.Regular); BackColor = Theme.Surface; ForeColor = Theme.Text;
                Controls.Add(new Label { Text = "사본을 만들어 열까요?", Font = Theme.Ui(12f, FontStyle.Bold), Left = u(18), Top = u(14), Width = u(420), Height = u(28), TextAlign = ContentAlignment.MiddleLeft });
                Controls.Add(new Label { Text = "새 이름", Left = u(18), Top = u(54), Width = u(62), Height = u(26), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted });
                Controls.Add(new Label { Text = "만들 곳", Left = u(18), Top = u(90), Width = u(62), Height = u(26), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted });
                tail.Text = ext; tail.UseMnemonic = false; tail.AutoSize = false; tail.Width = TextRenderer.MeasureText(ext + " ", Font).Width; tail.SetBounds(ClientSize.Width - u(18) - tail.Width, u(54), tail.Width, u(26)); tail.TextAlign = ContentAlignment.MiddleLeft; tail.ForeColor = Theme.Muted;
                name.SetBounds(u(82), u(55), tail.Left - u(82) - u(4), u(26)); name.BackColor = Theme.Field; name.ForeColor = Theme.Text; name.BorderStyle = BorderStyle.FixedSingle; name.MaxLength = 200; name.AccessibleName = "새 이름"; name.TextChanged += (s, e) => { if (!mine) typed = true; Check(); };
                where.DropDownStyle = ComboBoxStyle.DropDownList; where.SetBounds(u(82), u(90), ClientSize.Width - u(100), u(26)); where.BackColor = Theme.Field; where.ForeColor = Theme.Text; where.AccessibleName = "만들 곳";
                foreach (var x in Places(Path.GetDirectoryName(p))) where.Items.Add(x); where.SelectedIndexChanged += (s, e) => { Suggest(); Check(); };
                note.SetBounds(u(18), u(124), ClientSize.Width - u(36), u(42)); note.ForeColor = Theme.Muted; note.Font = Theme.Ui(8.5f, FontStyle.Regular); note.UseMnemonic = false;
                make.Text = "만들고 열기"; make.SetBounds(u(18), u(176), u(120), u(32)); make.Click += (s, e) => Do();
                real.Text = "원본 고치기"; real.SetBounds(u(146), u(176), u(110), u(32)); real.Click += (s, e) => { if (busy) return; Close(); OpenReal(path); };
                no.Text = "취소"; no.SetBounds(ClientSize.Width - u(18) - u(80), u(176), u(80), u(32)); no.Click += (s, e) => Close(); CancelButton = no; AcceptButton = make;
                foreach (var b in new[] { make, real, no }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Divider; }
                Controls.AddRange(new Control[] { name, tail, where, note, make, real, no }); name.TabIndex = 0; where.TabIndex = 1; make.TabIndex = 2; real.TabIndex = 3; no.TabIndex = 4;
                where.SelectedIndex = 0; Freshen(path);
                Shown += (s, e) => { name.Focus(); int i = name.Text.LastIndexOf('_') + 1; name.Select(i, name.Text.Length - i); };
                FormClosing += (s, e) => { if (busy) e.Cancel = true; };
            }
            Place At { get { return (Place)where.SelectedItem; } }
            void Suggest() { if (typed) return; mine = true; name.Text = Stem(path, At.Folder); mine = false; }
            // 지금 칸 말고 열려 있는 칸의 폴더들. 사업 폴더가 열린 칸이 먼저, 마지막은 서식과 같은 폴더
            static List<Place> Places(string home)
            {
                var l = new List<Place>(); object active = View.Get(View.Main, "Active");
                foreach (var pane in Live.Panes) { if (pane == active || !pane.Visible) continue; var h = Live.Current(pane); string f = h == null ? null : View.Get(h, "ParsingName") as string; if (f == null || f.StartsWith("::") || f.Length < 3 || f[1] != ':' && !f.StartsWith(@"\\") || Hubs.Same(f, home) || l.Any(x => Hubs.Same(x.Folder, f))) continue; l.Add(new Place { Folder = f, Text = Short(f) + "  (옆 칸)" }); }
                l = l.OrderBy(x => Hubs.Find(x.Folder) == null ? 1 : 0).ToList(); l.Add(new Place { Folder = home, Text = Short(home) + "  (서식과 같은 곳)" }); return l;
            }
            static string Short(string f) { var p = f.TrimEnd('\\').Split('\\').Where(x => x.Length > 0).ToArray(); return p.Length <= 2 ? f : string.Join(" › ", p.Skip(p.Length - 2).ToArray()); }
            void Check()
            {
                string why = Wrong(name.Text.Trim()); make.Enabled = why == null && !busy; note.ForeColor = why == null ? Theme.Muted : Theme.Text;
                note.Text = why ?? "원본은 그대로 두고 새 파일이 열려요. 같은 이름이 있으면 (2)를 붙여요.\n칸칸에서 열 때만 물어봐요. 한글·엑셀의 최근 문서로 열면 원본이 열려요.";
            }
            void Do()
            {
                string stem = name.Text.Trim(), folder = At.Folder; if (busy || Wrong(stem) != null) return;
                try { if ((bool)View.Call(Live.Kind("ProtectedFolders"), "IsBlocked", folder)) { note.Text = "보호 폴더라 여기에는 만들 수 없어요. 만들 곳을 바꿔 주세요."; note.ForeColor = Theme.Text; return; } } catch (MissingMethodException) { }
                busy = true; make.Enabled = real.Enabled = no.Enabled = false; note.Text = "사본을 만들고 있어요…";
                new Thread(() =>
                {
                    string made = null, why = null; try { made = Make(path, folder, stem, ext); } catch (Exception e) { why = CopyNote.Easy(e.Message); View.Log("서식 사본: " + e); }
                    try { BeginInvoke((Action)(() => View.Try("서식 사본", () => { busy = false; real.Enabled = no.Enabled = true; if (made == null) { Check(); note.Text = "사본을 만들지 못했어요. 원본은 그대로예요.\n" + why; note.ForeColor = Theme.Text; return; } Close(); Done(made); }))); } catch (InvalidOperationException) { }
                }) { IsBackground = true, Name = "KanKanView.formcopy" }.Start();
            }
            static void Done(string made)
            {
                View.Call(Live.Kind("FileLauncher"), "Open", View.Main, made); View.Call(View.Main, "ShowStatus", "  ‘" + Path.GetFileName(made) + "’ 사본을 만들어 열었어요. 원본 서식은 그대로예요");
                foreach (var pane in Live.Panes.ToList()) { var h = Live.Current(pane); if (h != null && Hubs.Same(View.Get(h, "ParsingName") as string, Path.GetDirectoryName(made))) { Place_(h, made); } }
            }
            // 옆 칸 목록에서 새 파일을 골라 둔다
            static void Place_(Control h, string made) { var rows = View.Get(h, "fileRows"); if (rows != null) View.Try("사본 고르기", () => View.Call(rows, "Reveal", (object)new[] { made })); }

            public string State() { return Text + " | 이름=" + name.Text + tail.Text + " | 곳=" + string.Join(" / ", where.Items.Cast<object>().Select((x, i) => (i == where.SelectedIndex ? "*" : "") + x).ToArray()) + " | " + note.Text.Replace("\n", "/") + " | 만들기=" + make.Enabled; }
            public void Type(string s) { name.Text = s; } public void Pick(int i) { where.SelectedIndex = i; } public void Press(string b) { (b == "make" ? make : b == "real" ? real : no).PerformClick(); }
        }

        // ── 이름 옆 '서식' 배지 ──
        public static int BadgeWidth(string path, Font font) { return Is(path) ? TextRenderer.MeasureText("서식", font, Size.Empty, TextFormatFlags.NoPadding).Width + 18 : 0; }
        static void Draw(Live.Rows r)
        {
            var list = r.List; var key = typeof(ListView).GetFields(View.All).FirstOrDefault(x => x.IsStatic && x.Name.Replace("_", "").ToUpperInvariant() == "EVENTDRAWSUBITEM"); if (key == null) return;
            var events = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component).GetProperty("Events", View.All).GetValue(list, null); object k = key.GetValue(null); var all = events[k] as DrawListViewSubItemEventHandler; if (all == null) return;
            var parts = all.GetInvocationList(); var body = (DrawListViewSubItemEventHandler)parts[0]; Delegate chain = (DrawListViewSubItemEventHandler)((s, e) => { body(s, e); try { Paint(r, e); } catch (Exception) { } });
            foreach (var p in parts.Skip(1)) chain = Delegate.Combine(chain, p); events[k] = chain; list.Invalidate();
        }
        static void Paint(Live.Rows r, DrawListViewSubItemEventArgs e)
        {
            string path = e.Item.Tag as string; if (!Is(path)) return; if (e.ColumnIndex == 0) try { Follow(e.Item, path); } catch (Exception) { } int[] cols = (int[])View.Get(r.Box, "detailColumns"); if (r.List.View != System.Windows.Forms.View.Details || e.ColumnIndex >= cols.Length || cols[e.ColumnIndex] != 0) return;
            var font = r.List.Font; int w = BadgeWidth(path, font) - 6, h = Math.Min(e.Bounds.Height - 3, font.Height + 2), x = e.Bounds.Right - 40 - Fold.BadgeWidth(r, path, e.Bounds.Width, font) - w; if (x < e.Bounds.Left + 40) return;
            Color back = e.Item.Selected ? Theme.Mix(r.List.BackColor, Theme.Accent, 0.25) : r.List.BackColor, ink = Dress.Glow(back); var box = new RectangleF(x + 0.5f, e.Bounds.Top + (e.Bounds.Height - h) / 2 + 0.5f, w - 1, h - 1); var was = e.Graphics.SmoothingMode;
            Dress.Box(e.Graphics, box, 4, Theme.Mix(back, ink, 0.14), ink, 1); e.Graphics.SmoothingMode = was; TextRenderer.DrawText(e.Graphics, "서식", font, Rectangle.Round(box), Strip.Ink(ink, Theme.Mix(back, ink, 0.14)), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // ── 오른쪽 단추 메뉴 ──
        static void Menu(Live.Rows r)
        {
            var menu = r.List.ContextMenuStrip; if (menu == null) return; string near = (string)View.Call(Live.Kind("L"), "T", "다른 프로그램으로 열기…"); string[] sel = null; bool on = false;
            var add = new ToolStripMenuItem("서식으로 표시") { Visible = false }; var at = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Name == near || i.Text == near);
            add.Click += (s, e) => { if (sel == null) return; View.Try("서식 표시", () => { Set(sel, on); Neighbor.Say(r.Host, on ? "서식으로 표시했어요 · 열면 사본을 만들지 먼저 물어봐요" : "서식 표시를 지웠어요 · 이제 바로 열려요"); }); };
            if (at == null) menu.Items.Add(add); else menu.Items.Insert(menu.Items.IndexOf(at) + 1, add);
            menu.Opening += (s, e) =>
            {
                add.Visible = false; sel = null;
                try
                {
                    if (!Enabled) return; if (r.List.SelectedItems.Cast<ListViewItem>().Any(i => !(View.Get(i, "Entry") is FileInfo))) return; var p = (string[])View.Call(r.Box, "SelectedPaths"); if (p.Length == 0) return; sel = p; on = !p.All(Is);
                    add.Text = on ? "서식으로 표시 (열 때 사본 만들기)" : "서식 표시 지우기"; add.ToolTipText = on ? "이 파일을 열면 원본 대신 사본을 만들어 열지 물어봐요. 서식을 덮어쓰는 실수를 막아 줘요." : "이제 이 파일은 바로 열려요."; add.Visible = true;
                }
                catch (Exception) { }
            };
        }

        // 시험: form mark 경로*경로 | form open 칸 | form state | form type 이름 | form pick 1 | form press make | form shot 이름 | form fake(진짜 프로그램을 띄우지 않고 적기만)
        static readonly List<string> opened = new List<string>();
        public static string Test(string arg)
        {
            var w = arg.Split(new[] { ' ' }, 2); string a = w.Length > 1 ? w[1] : "";
            switch (w[0])
            {
                case "mark": Set(a.Split('*'), true); return "표시 " + marks.Count; case "unmark": Set(a.Split('*'), false); return "표시 " + marks.Count;
                case "fake": usual = (p, h) => { lock (opened) opened.Add(p); return 0; }; return "가짜 열기";
                case "opened": lock (opened) return string.Join(" , ", opened.Select(p => Path.GetFileName(Path.GetDirectoryName(p)) + "\\" + Path.GetFileName(p)).ToArray());
                case "open": { var box = Live.All.First(x => x.Host == Live.Current(Probe.PaneAt(int.Parse(a)))).Box; View.Call(box, "OpenSelected", false); return "열기 누름"; }
                case "state": return cur == null ? "창 없음" : cur.State();
                case "type": cur.Type(a); return a; case "pick": cur.Pick(int.Parse(a)); return a; case "press": { var c = cur; View.Main.BeginInvoke((Action)(() => c.Press(a))); return a; }
                case "shot": Shot.TakeAny(cur, a); return a;
            }
            return "?";
        }
    }
}
