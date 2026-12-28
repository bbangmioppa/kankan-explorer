using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.22.0 새 폴더에서 처음 켜면 지난 판 설정을 알아서 가져온다.
    //  - 이 폴더 data 에 설정이 하나라도 있으면 아무것도 안 함(절대 안 덮어씀). 지난 판 폴더는 읽기만 함.
    //  - 어디서: 마지막으로 쓴 판(마지막판.txt → 자동저장\last.txt) · 바탕화면 바로가기 · 폴더 열기 연결. 폴더를 뒤지지 않음.
    //  - 분명하지 않으면 한 번만 물음. 실패하면 넣던 것을 빼고 기본 설정으로 켜짐.
    //  - 기록: data\kankanview_import.txt (이 파일이 있으면 다시 안 가져옴)
    static class Import
    {
        public static string Home { get { string h = Environment.GetEnvironmentVariable("KANKAN_PLUS_HOME"); return string.IsNullOrEmpty(h) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KanKanPlus") : h; } }
        public static bool Testing { get { return Environment.GetEnvironmentVariable("KANKAN_VIEW_TEST") == "1"; } }
        static string Marker { get { return Path.Combine(View.DataDir, "kankanview_import.txt"); } }
        static string LastPath { get { return Path.Combine(Home, "마지막판.txt"); } }
        static readonly string[] Folders = { "sets", "edge_icons", "plus_pictures" };

        sealed class Source { public string Dir, Data, Version, How; public DateTime Used; }

        // 칸칸이 설정을 읽기 전에 부른다
        public static void Run()
        {
            // 시험으로 켠 칸칸이 사용자의 공용 자동저장을 덮어쓰던 것(시험 설정이 '이전 설정'으로 들어온 원인)을 막음
            if (Testing && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KANKAN_PLUS_HOME"))) Environment.SetEnvironmentVariable("KANKAN_PLUS_HOME", Path.Combine(View.DataDir, "시험용_홈"));
            string data = View.DataDir;
            if (File.Exists(Marker))
            {
                if (Read("state") == "undo") Undo();
                if (Read("state") != "done") Quiet();
                return;
            }
            if (Directory.Exists(Path.Combine(data, "_plus_import")) || HasSettings(data)) return;
            var sw = Stopwatch.StartNew(); bool ask; var s = Pick(out ask); if (s == null) return;       // 없으면 Plus 의 예전 방식(자동저장이 있으면 물음)에 맡김
            if (ask && !Agree(s)) { Write("declined", s, new List<string>()); Quiet(); View.Log("지난 판 설정: 안 가져옴(고름) " + s.Dir); return; }
            Copy(s); View.Log("지난 판 설정: " + s.Version + " " + s.How + " " + s.Dir + " " + sw.ElapsedMilliseconds + "ms");
        }
        static void Quiet() { Environment.SetEnvironmentVariable("KANKAN_PLUS_NOASK", "1"); }
        static bool HasSettings(string data)
        {
            if (!Directory.Exists(data)) return false;
            return Directory.GetFiles(data, "*.txt").Length > 0 || Folders.Any(f => Directory.Exists(Path.Combine(data, f)) && Directory.GetFiles(Path.Combine(data, f)).Length > 0);
        }

        static string Norm(string dir) { try { return Path.GetFullPath(dir.Trim().Trim('"')).TrimEnd('\\'); } catch { return ""; } }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static Source At(string dir, string how)
        {
            dir = Norm(dir); if (dir == "" || Same(dir, Norm(View.AppDir))) return null;
            string session = Path.Combine(dir, "data", "session.txt");
            try { if (!File.Exists(Path.Combine(dir, "KanKan.exe")) || !File.Exists(session)) return null; } catch { return null; }
            return new Source { Dir = dir, Data = Path.Combine(dir, "data"), How = how, Used = File.GetLastWriteTime(session), Version = VersionOf(dir) };
        }
        public static string VersionOf(string dir)
        {
            Version best = new Version(0, 0);
            foreach (string f in new[] { "KanKan.exe", "KanKanView.dll" }) { Version v; string p = Path.Combine(dir, f); try { if (File.Exists(p) && Version.TryParse(FileVersionInfo.GetVersionInfo(p).FileVersion ?? "", out v) && v > best) best = v; } catch { } }
            return best.Major == 0 ? "" : "v" + best.Major + "." + best.Minor + "." + Math.Max(0, best.Build);
        }

        static Source Pick(out bool ask)
        {
            ask = false; string recorded = null, info = Path.Combine(Home, "자동저장", "last.txt"), infoText = "";
            try { if (File.Exists(LastPath)) recorded = File.ReadAllText(LastPath, Encoding.UTF8).Split('\t')[0]; } catch { }
            try { if (File.Exists(info)) infoText = File.ReadAllText(info, Encoding.UTF8); } catch { }
            if (string.IsNullOrEmpty(recorded)) recorded = infoText.Split('\n').Where(l => l.StartsWith("칸칸 위치:")).Select(l => l.Substring(6).Trim()).FirstOrDefault();
            recorded = Norm(recorded ?? "");
            var links = Shortcuts().Select(Norm).Where(d => d != "" && !Same(d, Norm(View.AppDir))).ToList();
            var all = new List<Source>();
            Action<Source> add = s => { if (s != null && !all.Any(x => Same(x.Dir, s.Dir))) all.Add(s); };
            add(At(recorded, "마지막으로 쓴 판")); foreach (string d in links) add(At(d, "바탕화면 바로가기")); foreach (string d in FolderLink.Registered()) add(At(d, "폴더 열기 연결"));
            links = links.Where(d => all.Any(x => Same(x.Dir, d))).ToList();
            // 마지막으로 쓴 판의 폴더가 없어졌으면 그 판이 남긴 자동저장으로. 확인할 길이 없으니 묻고 가져옴
            string kept = Path.Combine(Home, "자동저장", "last"); bool gone = recorded != "" && !Same(recorded, Norm(View.AppDir)) && !Directory.Exists(recorded);
            if (gone && File.Exists(Path.Combine(kept, "session.txt")) && infoText.IndexOf(recorded, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var m = System.Text.RegularExpressions.Regex.Match(infoText, @"v\d+\.\d+\.\d+"); ask = true;
                return new Source { Dir = recorded, Data = kept, How = "없어진 판의 자동저장", Version = m.Value, Used = File.GetLastWriteTime(info) };
            }
            var newest = all.OrderByDescending(x => x.Used).FirstOrDefault(); if (newest == null) return null;
            bool last = Same(newest.Dir, recorded), linked = links.Any(d => Same(d, newest.Dir));
            ask = !(last && (links.Count == 0 || linked) || recorded == "" && (linked || all.Count == 1));
            return newest;
        }

        static List<string> Shortcuts()
        {
            var found = new List<string>();
            string given = Testing ? Environment.GetEnvironmentVariable("KANKAN_VIEW_DESKTOP") ?? "" : null;      // 시험 때는 실제 바탕화면을 안 봄
            var th = new Thread(() =>                                       // 따로 쓰레드에서: 본체 화면 쓰레드의 COM 방식을 먼저 정해 버리지 않게
            {
                try
                {
                    var places = given != null ? new[] { given } : new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) };
                    object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    foreach (string dir in places.Where(d => d != "" && Directory.Exists(d)))
                        foreach (string lnk in Directory.GetFiles(dir, "*.lnk"))
                            try
                            {
                                object l = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                                string to = l.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, l, null) as string ?? "";
                                if (Same(Path.GetFileName(to), "KanKan.exe")) lock (found) found.Add(Path.GetDirectoryName(to));
                            }
                            catch { }
                }
                catch (Exception e) { View.Log("바로가기 읽기: " + e.Message); }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join(3000);
            lock (found) return found.ToList();
        }

        static bool Agree(Source s)
        {
            string text = "지난 칸칸 설정이 어느 것인지 분명하지 않아요.\n가장 최근에 쓴 것은 이거예요.\n\n" + (s.Version == "" ? "" : "칸칸 " + s.Version + "\n") + s.Dir + "\n마지막으로 쓴 때: " + s.Used.ToString("yyyy-MM-dd HH:mm") + "\n\n이 설정(탭·스킨·즐겨찾기·작업 세트)을 가져올까요?\n[아니요]를 누르면 처음 상태로 켜져요. 지난 판 설정은 그대로 남아요.";
            string answer = Testing ? Environment.GetEnvironmentVariable("KANKAN_VIEW_ASK") : null;
            if (answer != null) { View.Log("물음(시험 " + answer + "): " + text.Replace("\n", " / ")); return answer == "yes"; }
            return MessageBox.Show(text, "칸칸 · 지난 판 설정 가져오기", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        static IEnumerable<string> Files(string data)
        {
            foreach (string f in Directory.GetFiles(data)) { string n = Path.GetFileName(f), x = Path.GetExtension(f).ToLowerInvariant(); if ((x == ".txt" || x == ".layout" || n == "rename_presets.tsv") && !n.StartsWith("kankanview_import") && !n.StartsWith("kankanview_profile")) yield return n; }
            foreach (string sub in Folders) if (Directory.Exists(Path.Combine(data, sub))) foreach (string f in Directory.GetFiles(Path.Combine(data, sub))) { string x = Path.GetExtension(f).ToLowerInvariant(); if (x == ".txt" || x == ".ico" || x == ".png") yield return sub + "\\" + Path.GetFileName(f); }
        }

        static void Copy(Source s)
        {
            string data = View.DataDir, stage = Path.Combine(data, "_가져오는중"); var put = new List<string>();
            try
            {
                Directory.CreateDirectory(stage); var names = Files(s.Data).ToList();
                foreach (string n in names)                               // 먼저 옆에 다 모은 다음에 한꺼번에 넣음. 지난 판이 켜져 있어도 읽히게 같이 열기
                {
                    string to = Path.Combine(stage, n); Directory.CreateDirectory(Path.GetDirectoryName(to));
                    using (var a = new FileStream(Path.Combine(s.Data, n), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var b = File.Create(to)) a.CopyTo(b);
                }
                if (Testing && Environment.GetEnvironmentVariable("KANKAN_VIEW_IMPORTFAIL") == "1") throw new IOException("시험: 중간에 실패");
                foreach (string n in names)
                {
                    string to = Path.Combine(data, n); if (File.Exists(to)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Move(Path.Combine(stage, n), to); put.Add(n);
                }
                Write("done", s, put);
            }
            catch (Exception e)
            {
                foreach (string n in put) try { File.Delete(Path.Combine(data, n)); } catch { }       // 방금 넣은 사본만 뺌
                View.Log("지난 판 설정을 못 가져옴(기본 설정으로 켬): " + e.Message);
            }
            try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { }
        }

        static void Write(string state, Source s, List<string> files)
        {
            Directory.CreateDirectory(View.DataDir);
            File.WriteAllLines(Marker, new[] { "state=" + state, "from=" + s.Dir, "version=" + s.Version, "when=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), "shown=0" }.Concat(files.Select(f => "file=" + f)).ToArray(), Encoding.UTF8);
        }
        static string Read(string key) { try { return File.ReadAllLines(Marker, Encoding.UTF8).Where(l => l.StartsWith(key + "=")).Select(l => l.Substring(key.Length + 1)).FirstOrDefault() ?? ""; } catch { return ""; } }
        static void Put(string key, string value) { File.WriteAllLines(Marker, File.ReadAllLines(Marker, Encoding.UTF8).Select(l => l.StartsWith(key + "=") ? key + "=" + value : l).ToArray(), Encoding.UTF8); }

        // [되돌리기]를 누른 다음 켤 때: 가져온 파일을 지우지 않고 옆 폴더로 옮김
        static void Undo()
        {
            string to = Path.Combine(View.DataDir, "_되돌린_설정_" + DateTime.Now.ToString("MMdd_HHmmss")); int n = 0;
            foreach (string f in File.ReadAllLines(Marker, Encoding.UTF8).Where(l => l.StartsWith("file=")).Select(l => l.Substring(5)))
                try { string from = Path.Combine(View.DataDir, f); if (!File.Exists(from)) continue; Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(to, f))); File.Move(from, Path.Combine(to, f)); n++; } catch (Exception e) { View.Log("되돌리기 " + f + ": " + e.Message); }
            Put("state", "undone"); View.Log("가져온 설정 되돌림: " + n + "개 → " + to);
        }

        // 켜진 뒤: 마지막으로 쓴 판을 적고, 바뀐 것이 있으면 한 번만 작게 알림
        public static void Installed()
        {
            Record(); View.Main.FormClosed += (s, e) => Record();
            string linked = FolderLink.Update();
            bool news = File.Exists(Marker) && Read("state") == "done" && Read("shown") == "0"; if (!news && linked == null) return;
            string text = news ? "지난 판" + (Read("version") == "" ? "" : "(" + Read("version") + ")") + " 설정을 가져왔어요" : "윈도우 폴더 열기 연결을 이 판으로 바꿨어요";
            if (news && linked != null) text += "\n윈도우 폴더 열기 연결도 이 판으로 바꿨어요";
            if (news) Put("shown", "1");
            new NoteBar(text, () => { if (news) Put("state", "undo"); if (linked != null) FolderLink.Undo(); return news ? "칸칸을 껐다 켜면 처음 상태로 열려요. 가져온 설정은 data 폴더에 남겨 둬요." : "연결을 전에 쓰던 판으로 되돌렸어요."; }).Show(View.Main);
        }
        static void Record()
        {
            try { Directory.CreateDirectory(Home); File.WriteAllText(LastPath, Norm(View.AppDir) + "\t" + VersionOf(View.AppDir) + "\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Encoding.UTF8); } catch (Exception e) { View.Log("마지막판: " + e.Message); }
        }
    }

    // 칸칸 오른쪽 아래에 잠깐 뜨는 작은 알림. 쓰던 창의 입력을 뺏지 않음. 25초 뒤 저절로 닫힘
    sealed class NoteBar : Form
    {
        readonly Label label = new Label(); readonly Button undo = new Button { Text = "되돌리기" }, close = new Button { Text = "닫기" }; readonly System.Windows.Forms.Timer end = new System.Windows.Forms.Timer { Interval = 25000 };
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } }
        public NoteBar(string text, Func<string> back)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Theme.Toolbar; ForeColor = Theme.Text; Font = Theme.Ui(9.5f, FontStyle.Regular);
            float z = Theme.Dpi; int pad = (int)(14 * z), high = (int)(30 * z);
            label.Text = text; label.AutoSize = true; label.MaximumSize = new Size((int)(340 * z), 0); label.Location = new Point(pad, pad); label.BackColor = Color.Transparent; Controls.Add(label);
            foreach (var b in new[] { undo, close }) { b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Theme.Divider; b.BackColor = Theme.Field; b.ForeColor = Theme.Text; b.Size = new Size((int)(84 * z), high); b.TabStop = false; Controls.Add(b); }
            Action arrange = () => { var t = label.PreferredSize; ClientSize = new Size(Math.Max(t.Width + pad * 2, (int)(230 * z)), t.Height + pad * 2 + (int)(10 * z) + high); close.Location = new Point(ClientSize.Width - pad - close.Width, ClientSize.Height - pad - high); undo.Location = new Point(close.Left - undo.Width - (int)(8 * z), close.Top); };
            arrange();
            undo.Click += (s, e) => { try { label.Text = back(); } catch (Exception x) { label.Text = "되돌리지 못했어요: " + x.Message; } undo.Visible = false; arrange(); Place(); end.Stop(); end.Start(); };
            close.Click += (s, e) => Close(); end.Tick += (s, e) => Close(); FormClosed += (s, e) => end.Dispose();
            Paint += (s, e) => { using (var p = new Pen(Theme.Accent, 2)) e.Graphics.DrawRectangle(p, 1, 1, ClientSize.Width - 2, ClientSize.Height - 2); };
        }
        void Place() { var r = View.Main.RectangleToScreen(View.Main.ClientRectangle); Location = new Point(r.Right - Width - 18, r.Bottom - Height - 44); Invalidate(); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Place(); end.Start(); }
        public void TestUndo() { undo.PerformClick(); }
    }
}
