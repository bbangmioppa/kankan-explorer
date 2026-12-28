// v1.18.2: 켤 때 버벅임 줄이기
//  ① 이미 같은 폴더의 칸칸이 켜져 있으면(폴더 인자 없이 또 켠 경우) 새로 띄우지 않고 켜진 창을 앞으로 → 두세 개가 같이 떠서 서로 설정 파일을 붙잡고 느려지던 것 막음
//     (설정: data\kankanview.txt 에 oneinstance=0 이면 끔)
//  ② 창이 뜨기 전(약 1초) 아무것도 안 보여 여러 번 누르게 되던 것 → 바로 작은 '칸칸 켜는 중…' 표시(창이 뜨면 사라짐, 포커스 안 뺏음)
//  ③ 칸칸이 켤 때 가장 오래 붙잡던 '설치된 글꼴 목록 읽기'(약 0.5초)를 옆 쓰레드에서 미리 시작
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // 켜는 구간 재기(v1.34.3): 프로그램이 시작된 때부터 몇 ms 뒤인지 적어 두었다가 로그 한 줄로 남긴다
    static class Lap
    {
        static DateTime born; static readonly System.Text.StringBuilder all = new System.Text.StringBuilder(); static bool shut;
        public static void At(string what) { try { lock (all) { if (shut) return; if (born == DateTime.MinValue) born = Process.GetCurrentProcess().StartTime; all.Append((all.Length > 0 ? " · " : "") + what + " " + (int)(DateTime.Now - born).TotalMilliseconds); } } catch { } }
        public static string End() { lock (all) { shut = true; return all.ToString(); } }

    }

    static class Startup
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        static volatile Form splash;
        static volatile bool done;

        // InitializeNewDomain 안에서(칸칸 Main 전에) 부름. true 면 이 프로세스는 끝내야 함
        public static bool HandOffToRunning()
        {
            try
            {
                if (ReadPref("oneinstance") == "0") return false;
                var args = Environment.GetCommandLineArgs();
                if (args.Length > 1) return false;               // 폴더 열기 요청 등은 칸칸이 스스로 처리
                var me = Process.GetCurrentProcess();
                string myPath = Path.GetFullPath(me.MainModule.FileName);
                foreach (var p in Process.GetProcessesByName(me.ProcessName))
                {
                    if (p.Id == me.Id) continue;
                    string path; try { path = Path.GetFullPath(p.MainModule.FileName); } catch { continue; }
                    if (!string.Equals(path, myPath, StringComparison.OrdinalIgnoreCase)) continue;
                    IntPtr h = p.MainWindowHandle;
                    if (h == IntPtr.Zero) continue;              // 아직 켜는 중인 것은 건드리지 않음
                    if (IsIconic(h)) ShowWindow(h, 9);
                    SetForegroundWindow(h);
                    View.Log("이미 켜진 칸칸(" + p.Id + ")을 앞으로 가져오고 새로 켜지 않음");
                    return true;
                }
            }
            catch (Exception e) { View.Log("oneinstance: " + e.Message); }
            return false;
        }

        // 폴더를 열라고 불려 왔고 같은 칸칸이 이미 켜져 있나
        public static bool Passing()
        {
            try
            {
                if (Environment.GetCommandLineArgs().Length < 2) return false; var me = Process.GetCurrentProcess();
                // 켜진 칸칸은 이 파일을 혼자 잡고 있다(관리자 권한으로 켜져 있어도 알 수 있다)
                string gate = Path.Combine(View.DataDir, "folder-requests-" + me.SessionId, "listener.lock");
                if (File.Exists(gate)) try { using (File.Open(gate, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { } } catch (IOException e) { int c = Marshal.GetHRForException(e) & 0xFFFF; if (c == 32 || c == 33) return true; } string mine = Path.GetFullPath(me.MainModule.FileName);
                foreach (var p in Process.GetProcessesByName(me.ProcessName)) if (p.Id != me.Id) try { if (p.SessionId == me.SessionId && string.Equals(Path.GetFullPath(p.MainModule.FileName), mine, StringComparison.OrdinalIgnoreCase)) return true; } catch { }
            }
            catch { }
            return false;
        }

        public static string ReadPref(string key)
        {
            try
            {
                string f = Path.Combine(View.DataDir, "kankanview.txt");
                if (!File.Exists(f)) return null;
                foreach (var line in SafeFile.Lines(SafeFile.Read(f, waited ? 0 : 1500))) { int i = line.IndexOf('='); if (i > 0 && line.Substring(0, i).Trim() == key) return line.Substring(i + 1).Trim(); }
            }
            catch { waited = true; }
            return null;
        }
        static bool waited;      // 잠겨 있으면 한 번만 기다린다

        public static void ShowSplash()
        {
            if (ReadPref("splash") == "0") return;
            var t = new Thread(() =>
            {
                try
                {
                    if (done) return;
                    var f = new SplashForm();
                    splash = f;
                    var close = new System.Windows.Forms.Timer { Interval = 30 };
                    var sw = Stopwatch.StartNew();
                    close.Tick += (s, e) => { if (done || sw.ElapsedMilliseconds > 15000) { close.Stop(); f.Close(); } };
                    close.Start();
                    Application.Run(f);
                }
                catch { }
            }) { IsBackground = true, Name = "KanKanView.splash" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public static void MainShown() { done = true; }

        public static void Prewarm(System.Reflection.Assembly kk)
        {
            new Thread(() =>
            {
                try
                {
                    var t = kk.GetType("KanKan.InstalledSkinFonts", false);
                    if (t != null) System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                }
                catch { }
            }) { IsBackground = true, Name = "KanKanView.prewarm" }.Start();
        }

        // v1.34.3: 멈춘 그림이던 것 → 네 칸이 차례로 뛰고 아래 줄이 흐른다. 제 쓰레드에서 돌아 본체가 바빠도 멈추지 않는다. 윈도우 애니메이션을 끄면 멈춘 그림
        sealed class SplashForm : Form
        {
            static readonly Color[] Four = { Color.FromArgb(0, 120, 215), Color.FromArgb(38, 160, 90), Color.FromArgb(230, 110, 40), Color.FromArgb(150, 80, 190) };
            readonly Stopwatch clock = Stopwatch.StartNew(); readonly bool move; double at = -1; readonly Font font = new Font("맑은 고딕", 11f, FontStyle.Bold);
            public SplashForm()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterScreen;
                TopMost = false; BackColor = Color.FromArgb(32, 36, 44); Size = new Size(260, 72); Opacity = 0.96;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                move = SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast;
                if (move) { var t = new System.Windows.Forms.Timer { Interval = 15 }; t.Tick += (s, e) => Invalidate(); t.Start(); FormClosed += (s, e) => t.Dispose(); }
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } } // NOACTIVATE | TOOLWINDOW
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; double ms = at >= 0 ? at : clock.Elapsed.TotalMilliseconds;
                for (int i = 0; i < 4; i++)
                {
                    double x = (ms - i * 110) % 900 / 330; float up = move && x > 0 && x < 1 ? (float)Math.Sin(x * Math.PI) : 0, d = 11 + 2.5f * up;      // 하나씩 살짝 커졌다 돌아온다
                    using (var b = new SolidBrush(Four[i])) g.FillRectangle(b, 26.5f + i % 2 * 14 - d / 2, 27.5f + i / 2 * 14 - d / 2, d, d);
                }
                TextRenderer.DrawText(g, "칸칸 켜는 중…", font, new Rectangle(56, 0, Width - 62, Height - 4), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                if (!move) return;
                double p = ms % 1100 / 1100, q = p < .5 ? 2 * p * p : 1 - 2 * (1 - p) * (1 - p); int w = 90, left = (int)(q * (Width + w)) - w;
                using (var b = new SolidBrush(Color.FromArgb(52, 58, 70))) g.FillRectangle(b, 0, Height - 3, Width, 3);
                using (var b = new SolidBrush(Four[0])) g.FillRectangle(b, left, Height - 3, w, 3);
            }
        }
    }
}
