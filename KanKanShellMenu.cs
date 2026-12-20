// 12/8 오른쪽 클릭: 바로 가기 만들기 · 터미널에서 열기 · 'Windows 메뉴 더 보기'(셸 기본 메뉴). C# 5 문법.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static class ShellExtras
    {
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkWrite
        {
            void _VtblGap1_6();   // GetPath … GetWorkingDirectory
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void _VtblGap2_10();  // GetArguments … Resolve
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink { }

        // folder 안에 '이름 - 바로 가기.lnk' (있으면 (2))
        internal static string CreateShortcut(string target, string folder)
        {
            string name = Path.GetFileName(target.TrimEnd('\\', '/'));
            if (name.Length == 0) name = target.TrimEnd('\\', '/', ':');   // 드라이브 맨 위(D:\)는 이름이 비어 'D' 로
            string link = ZipWork.FreeName(folder, L.F("{0} - 바로 가기", name), ".lnk");
            object shell = new ShellLink();
            try
            {
                var write = (IShellLinkWrite)shell;
                write.SetPath(target);
                write.SetWorkingDirectory(Path.GetDirectoryName(target.TrimEnd('\\', '/')) ?? target);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)shell).Save(link, true);
            }
            finally { Marshal.ReleaseComObject(shell); }
            return link;
        }

        internal static Action<ProcessStartInfo> Launch = info => Process.Start(info);

        // 폴더 이름은 명령줄에 넣지 않고 '시작 폴더'로만 넘김(이름에 ; & 가 있어도 안전). 전체 경로로 실행.
        internal static void OpenTerminal(string folder)
        {
            string shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(shell)) shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            Launch(new ProcessStartInfo(shell) { WorkingDirectory = folder, UseShellExecute = true });
        }
    }

    // Windows(탐색기)가 만드는 오른쪽 메뉴를 그대로 띄움: 다른 압축 프로그램·보내기·백신 검사 같은 항목이 여기 있어요.
    // 누를 때만 만들기 때문에 칸칸 메뉴가 뜨는 속도에는 영향이 없어요.
    internal sealed class ShellMenu : IDisposable
    {
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellFolderMenu
        {
            void _VtblGap1_2();   // ParseDisplayName, EnumObjects
            [PreserveSig] int BindToObject(IntPtr pidl, IntPtr bc, ref Guid iid, out IntPtr result);
            void _VtblGap2_2();   // BindToStorage, CompareIDs
            [PreserveSig] int CreateViewObject(IntPtr owner, ref Guid iid, out IntPtr result);
            void _VtblGap3_1();   // GetAttributesOf
            [PreserveSig] int GetUIObjectOf(IntPtr owner, uint count, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] children, ref Guid iid, IntPtr reserved, out IntPtr result);
        }

        [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IContextMenu
        {
            [PreserveSig] int QueryContextMenu(IntPtr menu, uint index, uint first, uint last, uint flags);
            [PreserveSig] int InvokeCommand(ref InvokeInfo info);
        }

        [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IContextMenu2
        {
            void _VtblGap1_3();
            [PreserveSig] int HandleMenuMsg(uint message, IntPtr w, IntPtr l);
        }

        [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IContextMenu3
        {
            void _VtblGap1_4();
            [PreserveSig] int HandleMenuMsg2(uint message, IntPtr w, IntPtr l, out IntPtr result);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct InvokeInfo
        {
            public int Size, Mask;
            public IntPtr Owner, Verb, Parameters, Directory;
            public int Show, HotKey;
            public IntPtr Icon, Title, VerbW, ParametersW, DirectoryW, TitleW;
            public int X, Y;
        }

        [DllImport("shell32.dll")] private static extern int SHBindToParent(IntPtr pidl, ref Guid iid, out IntPtr parent, out IntPtr child);
        [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr parameters);

        private IntPtr menu, pointer;
        private object com;
        private readonly List<IntPtr> pidls = new List<IntPtr>();

        internal int Count { get { return menu == IntPtr.Zero ? 0 : GetMenuItemCount(menu); } }

        // paths 가 비면 folder 의 빈 곳(배경) 메뉴. 같은 폴더 안의 항목만 넣어요. 못 만들면 null.
        internal static ShellMenu Create(IntPtr owner, string[] paths, string folder)
        {
            var result = new ShellMenu();
            try { if (result.Build(owner, paths, folder)) return result; }
            catch (Exception ex) { Program.Log("Windows 메뉴: " + ex.Message); }
            result.Dispose();
            return null;
        }

        private IntPtr Parse(string path)
        {
            IntPtr pidl; uint attributes;
            if (Native.SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attributes) != 0) return IntPtr.Zero;
            pidls.Add(pidl);
            return pidl;
        }

        private bool Build(IntPtr owner, string[] paths, string folder)
        {
            Guid folderId = typeof(IShellFolderMenu).GUID, menuId = typeof(IContextMenu).GUID;
            bool background = paths == null || paths.Length == 0;
            var children = new List<IntPtr>();
            IntPtr parent = IntPtr.Zero;
            try
            {
                foreach (string path in background ? new[] { folder } : paths)
                {
                    IntPtr full = Parse(path), up, child;
                    if (full == IntPtr.Zero || SHBindToParent(full, ref folderId, out up, out child) != 0) return false;
                    if (parent == IntPtr.Zero) parent = up; else Marshal.Release(up);
                    children.Add(child);
                }
                var shellFolder = (IShellFolderMenu)Marshal.GetObjectForIUnknown(parent);
                try
                {
                    if (background)
                    {
                        IntPtr self;
                        if (shellFolder.BindToObject(children[0], IntPtr.Zero, ref folderId, out self) != 0) return false;
                        var inner = (IShellFolderMenu)Marshal.GetObjectForIUnknown(self);
                        try { if (inner.CreateViewObject(owner, ref menuId, out pointer) != 0) return false; }
                        finally { Marshal.ReleaseComObject(inner); Marshal.Release(self); }
                    }
                    else if (shellFolder.GetUIObjectOf(owner, (uint)children.Count, children.ToArray(), ref menuId, IntPtr.Zero, out pointer) != 0) return false;
                }
                finally { Marshal.ReleaseComObject(shellFolder); }
            }
            finally { if (parent != IntPtr.Zero) Marshal.Release(parent); }
            com = Marshal.GetObjectForIUnknown(pointer);
            menu = CreatePopupMenu();
            return ((IContextMenu)com).QueryContextMenu(menu, 0, 1, 0x7FFF, 0) >= 0 && Count > 0;
        }

        // 메뉴를 띄우고 고른 것을 실행. x, y 는 화면 좌표.
        internal void Show(Form owner, Point at, string folder)
        {
            var hook = new Hook(com);
            hook.AssignHandle(owner.Handle);   // '보내기' 같은 하위 메뉴를 채우려면 창이 받은 메뉴 알림을 넘겨줘야 함
            int id;
            try { id = TrackPopupMenuEx(menu, 0x100 | 0x2, at.X, at.Y, owner.Handle, IntPtr.Zero); }
            finally { hook.ReleaseHandle(); }
            if (id > 0) Invoke(owner.Handle, new IntPtr(id - 1), folder, at);
        }

        private void Invoke(IntPtr owner, IntPtr verb, string folder, Point at)
        {
            IntPtr directory = Marshal.StringToHGlobalUni(folder);
            try
            {
                var info = new InvokeInfo
                {
                    Size = Marshal.SizeOf(typeof(InvokeInfo)), Mask = 0x4000 | 0x20000000,   // UNICODE | PTINVOKE
                    Owner = owner, Verb = verb, VerbW = verb, DirectoryW = directory, Show = 1, X = at.X, Y = at.Y
                };
                ((IContextMenu)com).InvokeCommand(ref info);
            }
            finally { Marshal.FreeHGlobal(directory); }
        }

#if KANKAN_TESTS
        // 점검: 메뉴를 안 띄우고 이름으로 실행('link' = 바로 가기 만들기)
        internal void TestVerb(IntPtr owner, string verb, string folder)
        {
            IntPtr ansi = Marshal.StringToHGlobalAnsi(verb), wide = Marshal.StringToHGlobalUni(verb);
            try
            {
                var info = new InvokeInfo { Size = Marshal.SizeOf(typeof(InvokeInfo)), Mask = 0x4000 | 0x400, Owner = owner, Verb = ansi, VerbW = wide, Show = 1 };
                int hr = ((IContextMenu)com).InvokeCommand(ref info);
                if (hr != 0) throw new COMException("InvokeCommand", hr);
            }
            finally { Marshal.FreeHGlobal(ansi); Marshal.FreeHGlobal(wide); }
        }
#endif

        private sealed class Hook : NativeWindow
        {
            private readonly object com;
            public Hook(object com) { this.com = com; }
            protected override void WndProc(ref Message m)
            {
                // WM_INITMENUPOPUP, WM_DRAWITEM, WM_MEASUREITEM, WM_MENUCHAR
                // WM_DRAWITEM·WM_MEASUREITEM 은 메뉴 것(WParam 0)만. 창 안 다른 컨트롤 것은 그대로 둠
                if (m.Msg == 0x117 || m.Msg == 0x120 || ((m.Msg == 0x2B || m.Msg == 0x2C) && m.WParam == IntPtr.Zero))
                    try
                    {
                        var three = com as IContextMenu3;
                        IntPtr result;
                        if (three != null && three.HandleMenuMsg2((uint)m.Msg, m.WParam, m.LParam, out result) == 0) { m.Result = result; return; }
                        var two = com as IContextMenu2;
                        if (m.Msg != 0x120 && two != null && two.HandleMenuMsg((uint)m.Msg, m.WParam, m.LParam) == 0) { m.Result = m.Msg == 0x117 ? IntPtr.Zero : new IntPtr(1); return; }
                    }
                    catch (Exception ex) { Program.Log("Windows 메뉴 그리기: " + ex.Message); }
                base.WndProc(ref m);
            }
        }

        public void Dispose()
        {
            if (menu != IntPtr.Zero) { DestroyMenu(menu); menu = IntPtr.Zero; }
            if (com != null) { Marshal.ReleaseComObject(com); com = null; }
            if (pointer != IntPtr.Zero) { Marshal.Release(pointer); pointer = IntPtr.Zero; }
            foreach (IntPtr pidl in pidls) Native.ILFree(pidl);
            pidls.Clear();
        }
    }
}
