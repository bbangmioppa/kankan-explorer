using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.32.0 옮기기·복사 중에 윈도우가 묻는 창('사용 중인 파일' 등)이 칸칸 뒤로 숨지 않게 한다. 되돌리기 optop=0
    //  - 윈도우는 이 창을 주인 없이 칸칸 왼쪽 위에 띄운다. 칸칸을 한 번 누르면 뒤로 숨어서 아무 안내도 없이 안 옮겨진 것처럼 보였다.
    //  - 답을 기다리는 창만 가운데로 옮기고 앞에 둔다. 진행률 창과 파일을 옮기는 일 자체는 건드리지 않는다.
    static class OpTop
    {
        [StructLayout(LayoutKind.Sequential)] struct RC { public int L, T, R, B; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string text);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr h, StringBuilder s, int n);      // 그 창에 묻지 않고 읽는다(창 쪽이 멎어 있어도 칸칸은 안 멎게)
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RC r);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int k);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);

        // 답을 기다리는 창의 제목(진행률 창은 '35% 완료'처럼 다르다)
        static readonly Regex ask = new Regex("사용 중|거부|바꾸기|건너뛰|중단|필요|오류|찾을 수 없|공간|확인|In Use|Denied|Replace|Skip|Interrupted|Error");
        static readonly int me = System.Diagnostics.Process.GetCurrentProcess().Id;
        static Dictionary<IntPtr, string> known = new Dictionary<IntPtr, string>();      // 이미 가운데로 옮긴 창 → 그때 제목

        public static void Install()
        {
            if (!Prefs.On("optop")) return;
            var t = new Timer { Interval = 250 }; t.Tick += (s, e) => View.Try("안내 창 앞으로", Look); t.Start(); View.Main.FormClosed += (s, e) => t.Dispose();
        }
        static void Look()
        {
            var now = new Dictionary<IntPtr, string>();
            for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "OperationStatusWindow", null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, "OperationStatusWindow", null))
            {
                int id; GetWindowThreadProcessId(h, out id); if (id != me || !IsWindowVisible(h) || IsIconic(h)) continue;
                var b = new StringBuilder(200); InternalGetWindowText(h, b, 200); string title = b.ToString(); if (title.Contains("%") || !ask.IsMatch(title)) continue;
                string was; bool first = !known.TryGetValue(h, out was), fresh = first || was != title; now[h] = title;
                int front; IntPtr f = GetForegroundWindow(); GetWindowThreadProcessId(f, out front); if (f != IntPtr.Zero && front != me) { if (fresh) now.Remove(h); continue; }      // 다른 프로그램을 쓰는 중이면 끼어들지 않고, 칸칸으로 돌아왔을 때 앞으로
                var main = View.Main; if (main.WindowState == FormWindowState.Minimized) { if (fresh) now.Remove(h); continue; }
                if (fresh)
                {
                    known[h] = title;
                    if (first) {      // 자리는 처음 한 번만 옮긴다(사람이 치워 둔 창을 다시 끌고 오지 않게)
                    RC r; GetWindowRect(h, out r); var area = Screen.FromControl(main).WorkingArea; int w = r.R - r.L, t = r.B - r.T;
                    int x = Math.Max(area.Left, Math.Min(area.Right - w, main.Left + (main.Width - w) / 2)), y = Math.Max(area.Top, Math.Min(area.Bottom - t, main.Top + (main.Height - t) / 2));
                    int step = 28 * (now.Count - 1); x = Math.Min(area.Right - w, x + step); y = Math.Min(area.Bottom - t, y + step);      // 둘이 같이 물으면 비껴 놓는다
                    // 커서 밑에 불쑥 놓이면 하던 클릭이 단추에 떨어질 수 있다 → 커서를 비켜 놓는다
                    var c = Cursor.Position; if (new System.Drawing.Rectangle(x - 12, y - 12, w + 24, t + 24).Contains(c)) { if (c.X + 24 + w <= area.Right) x = c.X + 24; else if (c.X - 24 - w >= area.Left) x = c.X - 24 - w; else if (c.Y + 24 + t <= area.Bottom) y = c.Y + 24; else y = Math.Max(area.Top, c.Y - 24 - t); }
                    SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010 | 0x4000); }
                    Up(h); if (title.Contains("사용 중") || title.Contains("In Use")) Say(title.Contains("폴더"));      // 치던 글자가 [취소]로 들어가지 않게 앞에 두기만 하고 누를 창으로 만들지는 않는다
                }
                else if (Behind(h, main.Handle)) Up(h);
            }
            known = now;
        }
        // 앞 고정을 켰다가 바로 끄면 보통 창들의 맨 앞에 온다(그냥 앞으로 보내기는 칸칸이 눌려 있을 때 안 먹었다)
        static void Up(IntPtr h) { foreach (int k in new[] { -1, -2 }) SetWindowPos(h, (IntPtr)k, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x4000); }
        // 칸칸 알림줄에도 한 줄
        static void Say(bool folder)
        {
            View.Call(View.Main, "ShowUndoSkipped",folder ? "폴더 안에 다른 프로그램에서 열려 있는 파일이 있어요. 그 파일을 닫고 다시 해 주세요." : "다른 프로그램에서 열려 있는 파일이에요. 그 파일을 닫고 다시 해 주세요.", false);
        }
        static bool Behind(IntPtr h, IntPtr main) { for (IntPtr p = GetWindow(h, 3); p != IntPtr.Zero; p = GetWindow(p, 3)) if (p == main) return true; return false; }
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        public static bool TestBehind() { return Behind(FindWindowEx(IntPtr.Zero, IntPtr.Zero, "OperationStatusWindow", null), View.Main.Handle); }
        public static string TestBury()      // 시험: 칸칸을 눌러 앞으로 온 것처럼
        {
            var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "OperationStatusWindow", null); string s = "앞 고정=" + ((GetWindowLong(h, -20) & 8) != 0) + " 스타일=" + GetWindowLong(h, -20).ToString("X"); bool fg = SetForegroundWindow(View.Main.Handle); BringWindowToTop(View.Main.Handle); if (!Behind(h, View.Main.Handle)) SetWindowPos(h, View.Main.Handle, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            return s + " 앞으로=" + fg + " 칸칸이 가림=" + Behind(h, View.Main.Handle) + " 지금 앞=" + (GetForegroundWindow() == View.Main.Handle ? "칸칸" : GetForegroundWindow() == h ? "안내 창" : "다른 것");
        }
    }
}
