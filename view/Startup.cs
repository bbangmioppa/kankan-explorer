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

        static string ReadPref(string key)
        {
            try
            {
                string f = Path.Combine(View.DataDir, "kankanview.txt");
                if (!File.Exists(f)) return null;
                foreach (var line in File.ReadAllLines(f)) { int i = line.IndexOf('='); if (i > 0 && line.Substring(0, i).Trim() == key) return line.Substring(i + 1).Trim(); }
            }
            catch { }
            return null;
        }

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
                    var close = new System.Windows.Forms.Timer { Interval = 100 };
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

        sealed class SplashForm : Form
        {
            public SplashForm()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterScreen;
                TopMost = false; BackColor = Color.FromArgb(32, 36, 44); Size = new Size(260, 64); Opacity = 0.96;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } } // NOACTIVATE | TOOLWINDOW
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(Color.FromArgb(0, 150, 136))) g.FillEllipse(b, 18, 20, 24, 24);
                using (var f = new Font("맑은 고딕", 11f, FontStyle.Bold))
                    TextRenderer.DrawText(g, "칸칸 켜는 중…", f, new Rectangle(54, 0, Width - 60, Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            }
        }
    }
}
