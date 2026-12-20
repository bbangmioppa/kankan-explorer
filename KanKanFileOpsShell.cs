// Windows shell-operation implementation split from FileOps orchestration.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace KanKan
{
    internal static partial class FileOps
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc;
            public string pFrom; public string pTo;
            public ushort fFlags; public bool fAnyOperationsAborted;
            public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid riid, out IShellItemLite item);

        // Windows 가 알려 준 옮기기·복사 결과(원본 경로 → 실제 도착 경로). 부탁한 항목의 알림만 받는다.
        private sealed class ResultSink : IFileOperationSink
        {
            internal readonly List<KeyValuePair<string, string>> Done = new List<KeyValuePair<string, string>>();
            internal readonly Dictionary<string, FileStamp> Stamps = new Dictionary<string, FileStamp>(StringComparer.OrdinalIgnoreCase);
            internal int Recycled, Deleted;
            internal readonly List<KeyValuePair<string, int>> CopyFailed = new List<KeyValuePair<string, int>>();   // 복사 실패(원본 경로, Windows 오류 번호) · 안내 한 줄용
            internal readonly HashSet<string> TransferFailures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal bool RecycleOnly, Blocked;   // 휴지통에 못 넣을 항목이면 지우기 직전에 멈춤
            private readonly Dictionary<string, string> asked = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly bool recordStamps;
            private readonly Dictionary<string, FileStamp> recycling;
            internal ResultSink(string[] sources, bool recordStamps)
            {
                this.recordStamps = recordStamps;
                foreach (string s in sources) asked[s.TrimEnd('\\')] = s;
            }
            internal ResultSink(Dictionary<string, FileStamp> recycling) { this.recycling = recycling; }

            private static string PathOf(IShellItemLite item)
            {
                IntPtr text;
                if (item == null || item.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out text) != 0) return null;
                try { return Marshal.PtrToStringUni(text); }
                finally { Marshal.FreeCoTaskMem(text); }
            }

            public int PostMoveItem(uint flags, IShellItemLite item, IntPtr folder, IntPtr newName, int result, IShellItemLite made)
            { return Report(item, result, made, true, MayOverwrite(flags)); }
            public int PostCopyItem(uint flags, IShellItemLite item, IntPtr folder, IntPtr newName, int result, IShellItemLite made)
            { return Report(item, result, made, false, false); }
            private static bool MayOverwrite(uint flags)
            {
#if KANKAN_TESTS
                // 대화상자를 끈 시험은 충돌 여부와 무관하게 이 플래그를 받는다. 충돌은 작업 전 목록으로 확인한다.
                if ((TestMoveFlags & 0x10) != 0) return false;   // FOF_NOCONFIRMATION
#endif
                return (flags & 0x2) != 0;   // TSF_OVERWRITE_EXIST
            }
            private const int DontProcessChildren = 0x00270008;   // COPYENGINE_S_DONT_PROCESS_CHILDREN
            private int Report(IShellItemLite item, int result, IShellItemLite made, bool moveOrRename, bool overwritten)
            {
                try
                {
                    string old = PathOf(item), now = PathOf(made), source;
                    if (result < 0 && old != null && !IsCancel(result))
                    {
                        if (!moveOrRename) CopyFailed.Add(new KeyValuePair<string, int>(old, result));
                        if (asked.TryGetValue(old.TrimEnd('\\'), out source)) TransferFailures.Add(source);
                    }
                    if (result >= 0 && old != null && now != null && asked.TryGetValue(old.TrimEnd('\\'), out source))
                    {
                        Done.Add(new KeyValuePair<string, string>(source, now));
                        if (recordStamps && (result == 0 || (moveOrRename && result == DontProcessChildren)) && !overwritten)
                        {
                            FileStamp stamp = UndoStamp(now);
                            if (stamp != null) Stamps[now] = stamp;
                        }
                    }
                }
                catch (Exception ex) { Program.Log("옮긴·복사한 결과 읽기: " + ex.Message); }
                return 0;
            }
            private static bool IsCancel(int hr)
            {
                return hr == unchecked((int)0x80270000) || hr == unchecked((int)0x800704C7) || hr == unchecked((int)0x80004004);   // 사용자가 취소 · 중단
            }
            public int StartOperations() { return 0; }
            public int FinishOperations(int result) { return 0; }
            public int PreRenameItem(uint flags, IntPtr item, IntPtr newName) { return 0; }
            public int PostRenameItem(uint flags, IShellItemLite item, IntPtr newName, int result, IShellItemLite made)
            { return Report(item, result, made, true, MayOverwrite(flags)); }
            public int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName) { return 0; }
            public int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName) { return 0; }
            public int PreDeleteItem(uint flags, IShellItemLite item)
            {
                if (RecycleOnly)
                {
                    if ((flags & 0x80) != 0) return 0;   // TSF_DELETE_RECYCLE_IF_POSSIBLE: Windows가 휴지통에 넣겠다고 함
                    Blocked = true;
                    return unchecked((int)0x80004004);   // E_ABORT: 영구 삭제가 될 것이면 아무것도 안 지움
                }
                if (recycling == null) return 0;   // 보통 지우기(고침1): 결과만 센다
                try
                {
                    string path = PathOf(item);
                    FileStamp stamp;
                    if (path != null && recycling.TryGetValue(path, out stamp) && stamp.Same(UndoStamp(path))) return 0;
                }
                catch (Exception ex) { Program.Log("휴지통에 보내기 전 확인: " + ex.Message); }
                return unchecked((int)0x80004004);   // E_ABORT: 넘긴 뒤 달라진 항목이 있으면 남은 작업 중단
            }
            public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr made)
            {
                if (result >= 0 && made != IntPtr.Zero) Recycled++;
                if (result >= 0) Deleted++;
                return 0;
            }
            public int PreNewItem(uint flags, IntPtr folder, IntPtr newName) { return 0; }
            public int PostNewItem(uint flags, IntPtr folder, IntPtr newName, IntPtr template, uint attributes, int result, IntPtr made) { return 0; }
            public int UpdateProgress(uint total, uint done) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }

        private static IShellItemLite Item(string path)
        {
            Guid iid = typeof(IShellItemLite).GUID;
            IShellItemLite item;
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item));
            return item;
        }

        // 지우기를 Windows 작업(IFileOperation)으로 하고, 항목마다 휴지통에 들어갔는지 센다.
        // 휴지통을 못 쓰는 곳(공유 폴더·USB·휴지통 꺼짐·너무 큼)이면 Windows가 '영구 삭제' 경고를 띄우게 WarnPermanent를 늘 붙인다.
        // 준비(COM)가 안 되면 예전 방식(SHFileOperation)으로 하고 LastRecycled는 -1(모름)로 둔다.
        private static bool DeleteReported(IWin32Window owner, string[] sources, ushort flags)
        {
            foreach (string source in sources) MarkOwnWrite(source);
            var sink = new ResultSink(sources, false);
            IFileOperationLite op = null;
            try
            {
                try
                {
                    op = NewFileOperation();
                    Marshal.ThrowExceptionForHR(op.SetOperationFlags((uint)(flags | WarnPermanent)));
                    if (owner != null) op.SetOwnerWindow(owner.Handle);
                    foreach (string source in sources)
                        Marshal.ThrowExceptionForHR(op.DeleteItem(Item(source), sink));
                }
                catch (Exception ex)
                {
                    Program.Log("지우기 준비: " + ex.Message);
                    return Shell(owner, Delete, sources, null, flags);
                }
                int result = op.PerformOperations();
                bool aborted;
                op.GetAnyOperationsAborted(out aborted);
                LastRecycled = sink.Recycled;
                return result >= 0 && !aborted;
            }
            finally { if (op != null) Marshal.ReleaseComObject(op); }
        }

        // 휴지통 단추·칸에 끌어 놓기(12/8): 휴지통에 넣을 수 있을 때만 지운다. 다른 지우기 방식으로 넘어가지 않음.
        private static bool RecycleReported(IWin32Window owner, string[] sources)
        {
            const uint RecycleOnDelete = 0x80000, NoConnectedElements = 0x2000;
            foreach (string source in sources) MarkOwnWrite(source);
            var sink = new ResultSink(sources, false) { RecycleOnly = true };
            IFileOperationLite op = null;
            try
            {
                op = NewFileOperation();
                Marshal.ThrowExceptionForHR(op.SetOperationFlags(AllowUndo | RecycleOnDelete | WarnPermanent | NoConnectedElements));
                if (owner != null) op.SetOwnerWindow(owner.Handle);
                foreach (string source in sources)
                    Marshal.ThrowExceptionForHR(op.DeleteItem(Item(source), sink));
                int result = op.PerformOperations();
                bool aborted;
                op.GetAnyOperationsAborted(out aborted);
                LastRecycled = sink.Recycled;
                LastRecycleBlocked = sink.Blocked;
                return result >= 0 && !aborted;
            }
            catch (Exception ex) { Program.Log("휴지통에 보내기: " + ex.Message); LastRecycleBlocked = true; return false; }
            finally { if (op != null) Marshal.ReleaseComObject(op); }
        }

        // 옮기기·복사. Windows 가 알려 준 성공 항목만 done 에 담는다. 반환 = 빠짐없이 끝났나.
        // 준비(COM)가 안 되면 예전 방식으로 하고 done 은 비운다(확인 못 한 것은 되돌리기에 안 넣음).
        private static bool Reported(IWin32Window owner, uint kind, string[] sources, string target, ushort flags, ResultSink sink)
        {
            foreach (string source in sources)
            {
                if (kind != Copy) MarkOwnWrite(source);
                MarkOwnWrite(kind == Rename ? target : Path.Combine(target, Path.GetFileName(source.TrimEnd('\\'))));
            }
            IFileOperationLite op = null;
            try
            {
                try
                {
                    op = NewFileOperation();
                    uint all = flags;
#if KANKAN_TESTS
                    all |= TestMoveFlags;
#endif
                    Marshal.ThrowExceptionForHR(op.SetOperationFlags(all));
                    if (owner != null) op.SetOwnerWindow(owner.Handle);
                    if (kind == Rename)
                        Marshal.ThrowExceptionForHR(op.RenameItem(Item(sources[0]), Path.GetFileName(target), sink));
                    else
                    {
                        IShellItemLite folder = Item(target);
                        foreach (string source in sources)
                            Marshal.ThrowExceptionForHR(kind == Move ? op.MoveItem(Item(source), folder, null, sink) : op.CopyItem(Item(source), folder, null, sink));
                    }
                }
                catch (Exception ex)
                {
                    Program.Log("옮기기·복사 준비: " + ex.Message);
                    return Shell(owner, kind, sources, target, flags);
                }
                int result = op.PerformOperations();
                bool aborted;
                op.GetAnyOperationsAborted(out aborted);
                return result >= 0 && !aborted;
            }
            finally { if (op != null) Marshal.ReleaseComObject(op); }
        }

        // 복사가 실패했을 때 쉬운 한 줄. 이유는 경로 길이 · 잠김 · 용량 · 그 밖(원래 메시지 앞부분) 중 하나. 성공이면 null.
        internal static string CopyFailNote(List<KeyValuePair<string, int>> failed, string target)
        {
            if (failed == null || failed.Count == 0) return null;
            string first = null, reason = null;
            bool mixed = false;
            foreach (var f in failed)
            {
                string r = CopyFailReason(f.Value, f.Key, target);
                if (reason == null) { reason = r; first = f.Key; } else if (r != reason) mixed = true;
            }
            string name = Path.GetFileName(first.TrimEnd('\\'));
            if (name.Length > 40) name = name.Substring(0, 37) + "…";
            string line = L.F("복사하지 못한 것이 {0}개 있어요 — {1} ({2})", failed.Count, reason, name);
            if (mixed) line += L.T(" 다른 이유로 못 한 것도 있어요.");
            return line;
        }

        private static string CopyFailReason(int hr, string source, string target)
        {
            int code = hr & 0xFFFF;
            bool win32 = ((uint)hr >> 16) == 0x8007;
            if (win32 && (code == 206 || code == 111 || code == 123 && TooLong(source, target))) return L.T("경로가 너무 길어요");
            if (win32 && (code == 32 || code == 33)) return L.T("다른 프로그램이 쓰고 있어요");
            if (win32 && (code == 112 || code == 39)) return L.T("대상 드라이브에 빈 공간이 모자라요");
            if (TooLong(source, target)) return L.T("경로가 너무 길어요");
            if (Locked(source)) return L.T("다른 프로그램이 쓰고 있어요");
            if (NoRoom(source, target)) return L.T("대상 드라이브에 빈 공간이 모자라요");
            string text;
            try { text = Marshal.GetExceptionForHR(hr).Message; } catch (Exception) { text = ""; }
            text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            int paren = text.IndexOf(" (");
            if (paren > 0) text = text.Substring(0, paren).Trim();   // "(예외가 발생한 HRESULT …)" 같은 꼬리는 뺌
            if (text.Length > 50) text = text.Substring(0, 47) + "…";
            return L.F("그 밖의 오류: {0}", text.Length > 0 ? text : "0x" + ((uint)hr).ToString("X8"));
        }

        private static bool TooLong(string source, string target)
        {
            try { return target != null && Path.Combine(target, Path.GetFileName(source.TrimEnd('\\'))).Length >= 260; }
            catch (ArgumentException) { return false; }
        }

        private static bool Locked(string source)
        {
            try
            {
                if (!File.Exists(source)) return false;
                using (new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read)) return false;
            }
            catch (IOException) { return true; }
            catch (Exception) { return false; }
        }

        private static bool NoRoom(string source, string target)
        {
            try
            {
                if (target == null || !File.Exists(source)) return false;
                return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(target))).AvailableFreeSpace < new FileInfo(source).Length;
            }
            catch (Exception) { return false; }
        }

        private static IFileOperationLite NewFileOperation()
        {
            return (IFileOperationLite)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09")));
        }

        // 복사 되돌리기는 휴지통으로만 요청한다. Windows 작업 준비에 실패해도 다른 삭제 방식으로 다시 하지 않는다.
        private static int RecycleCopies(IWin32Window owner, Dictionary<string, FileStamp> copies)
        {
            const uint RecycleOnDelete = 0x80000, WarnPermanent = 0x4000, NoConnectedElements = 0x2000;
            var sink = new ResultSink(copies);
            IFileOperationLite op = NewFileOperation();
            try
            {
                uint flags = AllowUndo | RecycleOnDelete | WarnPermanent | NoConnectedElements;
#if KANKAN_TESTS
                flags |= TestMoveFlags & 0x4u;   // 진행 창만 끔. 영구 삭제 경고에는 자동 응답하지 않음.
#endif
                Marshal.ThrowExceptionForHR(op.SetOperationFlags(flags));
                if (owner != null) op.SetOwnerWindow(owner.Handle);
                foreach (string path in copies.Keys)
                {
                    MarkOwnWrite(path);
                    Marshal.ThrowExceptionForHR(op.DeleteItem(Item(path), sink));
                }
                op.PerformOperations();
                return sink.Recycled;
            }
            finally { Marshal.ReleaseComObject(op); }
        }

        private static bool Shell(IWin32Window owner, uint kind, string[] sources, string target, ushort flags)
        {
            foreach (string source in sources)
            {
                if (kind != Copy) MarkOwnWrite(source);
                if ((kind == Copy || kind == Move) && target != null) MarkOwnWrite(Path.Combine(target, Path.GetFileName(source.TrimEnd('\\'))));
            }
            if (kind == Rename) MarkOwnWrite(target);
            var op = new SHFILEOPSTRUCT
            {
                hwnd = owner != null ? owner.Handle : IntPtr.Zero, wFunc = kind,
                pFrom = String.Join("\0", sources) + "\0\0",
                pTo = target == null ? null : target + "\0\0",
                fFlags = flags
            };
            int result = SHFileOperation(ref op);
            return result == 0 && !op.fAnyOperationsAborted;
        }
    }
}
