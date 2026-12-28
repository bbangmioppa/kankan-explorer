// v1.28.0: 파일이 많은 폴더를 빨리 열기. 되돌리기: data\kankanview.txt 에 bulk=0
//  목록에 한 줄을 넣을 때마다 ① 윈도우가 "줄이 생겼다"는 알림을 PC 의 모든 지켜보는 프로그램에 보내고(보안 프로그램이 많으면 한 번에 1ms 남짓)
//  ② 칸칸이 스크롤 막대를 다시 쟀다 → 한꺼번에 넣는 동안(BeginUpdate ~ EndUpdate)에는 쉬었다가 끝에 "목록이 바뀌었다" 한 번, 막대 한 번만.
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanView
{
    static class Bulk
    {
        [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr a, UIntPtr n, uint p, out uint old);
        [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr p, IntPtr a, UIntPtr n);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("user32.dll")] static extern void NotifyWinEvent(int e, IntPtr h, int obj, int child);
        static IntPtr quiet;        // 1 이면 윈도우 목록 부품(comctl32)이 보내는 알림을 쉰다. 이 프로그램 안의 comctl32 만 해당
        public static int Skipped;  // 시험용: 가볍게 넣은 줄 수

        public static void Install()
        {
            if (Startup.ReadPref("fast") == "0" || Startup.ReadPref("bulk") == "0") return;
            View.Try("알림 쉬기", () => Hook());
            Live.RowsCame += r => View.Try("한꺼번에 넣기", () => { new Watch(r.List); });
        }

        // comctl32 가 부르는 NotifyWinEvent 의 주소 칸(가져오기 표)만 바꾼다. 코드는 건드리지 않는다
        static void Hook()
        {
            if (IntPtr.Size != 8 || quiet != IntPtr.Zero) return; IntPtr stub = IntPtr.Zero, flag = IntPtr.Zero; int n = 0;
            foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
            {
                if (!string.Equals(m.ModuleName, "comctl32.dll", StringComparison.OrdinalIgnoreCase)) continue;
                IntPtr slot = Slot(m.BaseAddress, "NotifyWinEvent"); if (slot == IntPtr.Zero) continue;
                long real = Marshal.ReadInt64(slot);
                if (stub == IntPtr.Zero)
                {
                    stub = Fonts.Near(m.BaseAddress); if (stub == IntPtr.Zero) return; flag = Fonts.Near(stub); if (flag == IntPtr.Zero) return;
                }
                IntPtr at = (IntPtr)(stub.ToInt64() + 32 * n);
                // cmp dword [flag],0 ; je +1 ; ret ; mov rax,진짜 ; jmp rax
                var b = new byte[22]; b[0] = 0x83; b[1] = 0x3D; Array.Copy(BitConverter.GetBytes((int)(flag.ToInt64() - at.ToInt64() - 7)), 0, b, 2, 4); b[7] = 0x74; b[8] = 1; b[9] = 0xC3; b[10] = 0x48; b[11] = 0xB8; Array.Copy(BitConverter.GetBytes(real), 0, b, 12, 8); b[20] = 0xFF; b[21] = 0xE0;
                uint old; if (n > 0) VirtualProtect(stub, (UIntPtr)4096, 0x40, out old);
                Marshal.Copy(b, 0, at, b.Length); VirtualProtect(stub, (UIntPtr)4096, 0x20, out old); FlushInstructionCache(GetCurrentProcess(), at, (UIntPtr)b.Length);
                if (!VirtualProtect(slot, (UIntPtr)8, 0x04, out old)) continue;
                Marshal.WriteInt64(slot, at.ToInt64()); VirtualProtect(slot, (UIntPtr)8, old, out old); n++;
            }
            if (n > 0) quiet = flag; else View.Log("알림 쉬기: 자리 없음");
        }
        static IntPtr Slot(IntPtr module, string name)
        {
            long b = module.ToInt64(); Func<long, int> I = o => Marshal.ReadInt32((IntPtr)(b + o)); int pe = I(0x3C), dir = I(pe + 0x90); if (dir == 0) return IntPtr.Zero;
            for (int d = dir; I(d + 12) != 0; d += 20)
            {
                int names = I(d), slots = I(d + 16); if (names == 0) continue;
                for (int k = 0; ; k++)
                {
                    long v = Marshal.ReadInt64((IntPtr)(b + names + 8 * k)); if (v == 0) break; if (v < 0) continue;       // 번호로 가져오는 것
                    if (Marshal.PtrToStringAnsi((IntPtr)(b + v + 2)) == name) return (IntPtr)(b + slots + 8 * k);
                }
            }
            return IntPtr.Zero;
        }

        sealed class Watch : NativeWindow
        {
            readonly ListView list; readonly object inner; readonly FieldInfo native; readonly Action bars, scroll; readonly bool calm = Prefs.On("fastsize"); bool batch, added, sizing;
            public Watch(ListView l)
            {
                list = l; inner = typeof(Control).GetField("window", View.All).GetValue(l); native = typeof(NativeWindow).GetField("defWindowProc", View.All);
                bars = (Action)Delegate.CreateDelegate(typeof(Action), l, l.GetType().GetMethod("HideNativeBars", View.All)); scroll = (Action)Delegate.CreateDelegate(typeof(Action), l, l.GetType().GetMethod("NotifyScrollStateChanged", View.All));
                if (inner == null || native == null) return;
                l.HandleCreated += (s, e) => { batch = added = false; AssignHandle(l.Handle); }; l.HandleDestroyed += (s, e) => ReleaseHandle(); if (l.IsHandleCreated) AssignHandle(l.Handle);
            }
            [DllImport("user32.dll")] static extern IntPtr CallWindowProc(IntPtr f, IntPtr h, int m, IntPtr w, IntPtr l);
            protected override void WndProc(ref Message m)
            {
                if (batch && (m.Msg == 0x104D || m.Msg == 0x1074))      // LVM_INSERTITEMW, LVM_SETITEMTEXTW
                {
                    var f = (IntPtr)native.GetValue(inner);
                    if (f != IntPtr.Zero)
                    {
                        if (quiet != IntPtr.Zero) Marshal.WriteInt32(quiet, 1);
                        try { m.Result = CallWindowProc(f, m.HWnd, m.Msg, m.WParam, m.LParam); } finally { if (quiet != IntPtr.Zero) Marshal.WriteInt32(quiet, 0); }
                        if (m.Msg == 0x104D) { added = true; Skipped++; }
                        return;
                    }
                }
                // 크기가 바뀌는 동안 열 너비를 고칠 때마다 줄을 다시 그리던 것 → 다 맞춘 뒤 한 번만 그린다. 되돌리기 fastsize=0
                if (m.Msg == 0x47 && calm && !sizing && m.LParam != IntPtr.Zero && (Marshal.ReadInt32(m.LParam, IntPtr.Size * 2 + 16) & 1) == 0 && list.IsHandleCreated && list.Visible)
                {
                    sizing = true; list.BeginUpdate();
                    try { base.WndProc(ref m); } finally { sizing = false; if (!list.IsDisposed) list.EndUpdate(); }
                    return;
                }
                base.WndProc(ref m);
                if (m.Msg != 0xB) return;                               // WM_SETREDRAW
                batch = m.WParam == IntPtr.Zero; if (batch || !added) return;
                added = false; bars(); scroll(); if (quiet != IntPtr.Zero) NotifyWinEvent(0x8004, m.HWnd, -4, 0);      // EVENT_OBJECT_REORDER
            }
        }
    }
}
