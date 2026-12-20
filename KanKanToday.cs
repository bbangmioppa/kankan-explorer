// '오늘 판' 옆 패널 · 방금 연 파일 다시 열기 · 최근 30분 받은 파일 · 즐겨찾기 · 디스크 여유.
// 남의 PC에서도 되게: Windows 표준 폴더만 보고, 기록은 exe 옆 data 폴더에만 남긴다. 인터넷·외부 연결 없음.
// 타이머는 움직일 때만 돈다(가만히 있으면 폴더 변화 알림만 기다림).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using Timer = System.Windows.Forms.Timer;

namespace KanKan
{
    internal sealed class FileStamp
    {
        public long Size, Written;   // 크기 · 고친 시각(UTC ticks)
        public string Id = "";       // 볼륨 번호(8자리):파일 번호(16자리) · 못 읽으면 빈칸 → 바로 열지 않음
        internal bool HasId
        {
            get
            {
                if (Id == null || Id.Length != 25 || Id[8] != ':') return false;
                for (int i = 0; i < Id.Length; i++) if (i != 8 && !Uri.IsHexDigit(Id[i])) return false;
                return !Id.EndsWith(":0000000000000000") && !Id.EndsWith(":FFFFFFFFFFFFFFFF", StringComparison.OrdinalIgnoreCase);
            }
        }
        // 같은 파일 = 양쪽 번호가 있고 크기·고친 시각·볼륨·파일 번호가 모두 같음
        internal bool Same(FileStamp other)
        {
            return other != null && HasId && other.HasId && Id == other.Id && Size == other.Size && Written == other.Written;
        }
    }

    internal sealed class OpenedFile
    {
        public string Path;
        public DateTime When;      // 현지 시각
        public bool? Exists;       // null = 확인 안 함(느린 드라이브·네트워크)
        public FileStamp Stamp;    // null = 옛 기록(경로만) → 위치만 보여 줌
        internal bool CanReopen { get { return Stamp != null && Stamp.HasId && RecentOpened.Allowed(Path) && !RecentOpened.IsShare(Path); } }
    }

    // 칸칸에서 연 파일 기록: data\recent-files.txt 에 최대 Max 줄. 끄면 파일째 지운다(.bak 도 안 남김).
    // 12/3 검토1: 문서·그림·영상 같은 확장자만 기록하고, 다시 열기 직전에 크기·고친 시각·파일 번호가 같을 때만 연다.
    internal static class RecentOpened
    {
        internal const int Max = 10;
        private const string FileName = "recent-files.txt";
        private const int ReadBytes = 64 * 1024, LineChars = 2100;
        private static readonly object gate = new object();
        private static volatile bool enabled = true;
        private static volatile int generation;     // 지우기·끄기마다 +1 → 그 전에 시작한 열기는 기록 안 함
        internal static bool LastEraseFailed;
        internal static string LastEraseError = "";  // Windows 가 알려 준 실제 이유
        internal static event Action Changed;

        // 화면 담당이 자주 묻는 값: 잠금 없이 읽는다(느린 목록 읽기가 잠금을 잡고 있어도 안 기다림). 바꾸기는 잠금 안에서만.
        internal static bool Enabled { get { return enabled; } }
        internal static int Generation { get { return generation; } }

        private static string StorePath { get { return System.IO.Path.Combine(Store.Dir, FileName); } }

        // 다시 열어도 되는 종류(문서·그림·영상·소리·도면·글꼴). 실행·바로가기·스크립트·설치·웹 문서는 없음 → 위치만.
        private static readonly HashSet<string> documents = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".txt", ".rtf", ".csv", ".log", ".md",
            ".doc", ".docx", ".xls", ".xlsx", ".xlsm", ".xlsb", ".ppt", ".pptx", ".hwp", ".hwpx", ".cell", ".show", ".odt", ".ods", ".odp",
            ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic",
            ".mp4", ".avi", ".mkv", ".mov", ".wmv", ".m4v", ".webm", ".mpg", ".mpeg",
            ".mp3", ".wav", ".m4a", ".wma", ".flac", ".aac", ".ogg",
            ".dwg", ".dxf", ".dwf", ".ttf", ".otf"
        };

        // 절대 경로(드라이브 글자 또는 \\서버\공유)이고 이상한 꼴(상대·장치·흐름 이름·.. ·와일드카드)이 아닌 것
        internal static bool IsPlainPath(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length > 1024) return false;
            foreach (char ch in path) if (ch < 32 || ch == '*' || ch == '?' || ch == '"' || ch == '<' || ch == '>' || ch == '|' || ch == '/') return false;
            bool drive = path.Length >= 4 && ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) && path[1] == ':' && path[2] == '\\';
            bool unc = path.Length > 5 && path[0] == '\\' && path[1] == '\\' && path[2] != '?' && path[2] != '.' && path[2] != '\\';
            if (!drive && !unc) return false;
            if (path.IndexOf(':', drive ? 2 : 0) >= 0) return false;
            foreach (string part in path.Substring(drive ? 3 : 2).Split('\\'))
                if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ")) return false;
            try { return String.Equals(System.IO.Path.GetFullPath(path), path, StringComparison.Ordinal); }
            catch (Exception) { return false; }
        }

        internal static bool Allowed(string path)
        {
            if (!IsPlainPath(path)) return false;
            string ext;
            try { ext = System.IO.Path.GetExtension(path); } catch (ArgumentException) { return false; }
            return documents.Contains(ext);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        // Windows BY_HANDLE_FILE_INFORMATION 그대로(52바이트 · FILETIME 은 DWORD 두 개)
        [StructLayout(LayoutKind.Sequential)]
        internal struct ByHandleInfo
        {
            public uint Attributes, CreatedLow, CreatedHigh, AccessedLow, AccessedHigh, WrittenLow, WrittenHigh;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleInfo info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint size, uint flags);

        private const uint ReadAttributes = 0x80, GenericRead = 0x80000000, ShareRead = 1, ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000;

        // 크기·고친 시각·볼륨·파일 번호를 열린 핸들 하나에서 모두 읽는다. 폴더면 null.
        private static FileStamp StampOf(SafeFileHandle h, string path, bool regularOnly = false)
        {
            ByHandleInfo i;
            if (!GetFileInformationByHandle(h, out i))
            {
                if (regularOnly) return null;
                var file = new FileInfo(path);   // 번호를 안 주는 곳: 번호 빈칸 → 위치만
                return file.Exists ? new FileStamp { Size = file.Length, Written = file.LastWriteTimeUtc.Ticks } : null;
            }
            if ((i.Attributes & (uint)FileAttributes.Directory) != 0 || (regularOnly && (i.Attributes & (uint)FileAttributes.ReparsePoint) != 0)) return null;
            return new FileStamp
            {
                Size = (long)(((ulong)i.SizeHigh << 32) | i.SizeLow),
                Written = DateTime.FromFileTimeUtc((long)(((ulong)i.WrittenHigh << 32) | i.WrittenLow)).Ticks,
                Id = i.VolumeSerial.ToString("X8") + ":" + i.IndexHigh.ToString("X8") + i.IndexLow.ToString("X8")
            };
        }

        // 없거나 폴더면 null. 확인이 안 되면(권한·끊김) 예외. 느릴 수 있으니 뒤 스레드에서만.
        internal static FileStamp ReadStamp(string path)
        {
            using (SafeFileHandle h = CreateFileW(path, ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero))
            {
                if (!h.IsInvalid) return StampOf(h, path);
                int error = Marshal.GetLastWin32Error();
                if (error == 2 || error == 3) return null;
                throw new IOException(L.F("파일을 확인하지 못했어요(Windows 오류 {0})", error));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributesW(string path);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, byte[] info, uint size);

        internal static bool VacantFilePath(string path)
        {
            return IsPlainPath(path) && GetFileAttributesW(path) == UInt32.MaxValue && Marshal.GetLastWin32Error() == 2;
        }

        // 확인한 핸들로 바로 이름을 바꾼다. Windows 가 같은 볼륨에서 빈 경로에만 되돌린다.
        internal static bool RestoreStampedFile(string from, string to, FileStamp expected)
        {
            if (!IsPlainPath(from) || !VacantFilePath(to)) return false;
            const uint DeleteAccess = 0x10000, OpenReparsePoint = 0x00200000;
            const int FileRenameInfo = 3;
            using (SafeFileHandle h = CreateFileW(from, ReadAttributes | DeleteAccess, ShareRead, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
            {
                if (h.IsInvalid || !expected.Same(StampOf(h, from, true))) return false;
                byte[] name = Encoding.Unicode.GetBytes(to);
                int lengthOffset = IntPtr.Size * 2; // ReplaceIfExists = false, RootDirectory = NULL
                int nameOffset = lengthOffset + sizeof(uint);
                byte[] info = new byte[nameOffset + name.Length + sizeof(uint)];
                Buffer.BlockCopy(BitConverter.GetBytes(name.Length), 0, info, lengthOffset, sizeof(uint));
                Buffer.BlockCopy(name, 0, info, nameOffset, name.Length);
                return SetFileInformationByHandle(h, FileRenameInfo, info, (uint)info.Length);
            }
        }

        // 다시 열기 동안 붙잡은 파일. Stamp 가 null 이면 붙잡지 못했거나 파일이 아닌 것.
        internal sealed class HeldFile : IDisposable
        {
            internal SafeFileHandle Handle;
            internal FileStamp Stamp;
            public void Dispose() { if (Handle != null) Handle.Dispose(); }
        }

        // 바로 여는 곳은 이 PC의 고정 NTFS 디스크에 내용까지 있는 파일뿐. 네트워크(UNC·연결 드라이브)·USB·
        // 클라우드 드라이브·OneDrive 온라인 전용처럼 파일을 붙잡아도 경로나 내용이 바뀔 수 있는 곳은 위치만(12/3 검토3).
        // ReFS 는 64비트 파일 번호가 겹치지 않는다는 보장이 없어, FAT 계열과 함께 위치만(12/3 검토4).
        internal static bool TrustedFormat(string format) { return format == "NTFS"; }
        internal static bool IsShare(string path) { return path.StartsWith(@"\\"); }

        private static bool IsFixedDisk(string path)   // 느릴 수 있으니 뒤 스레드에서만
        {
            var drive = new DriveInfo(path.Substring(0, 1));
            return drive.DriveType == DriveType.Fixed && TrustedFormat(drive.DriveFormat);
        }
        internal static Func<string, bool> FixedDisk = IsFixedDisk;   // 점검 때만 바꿔 끼움(연결 드라이브 흉내)

        private const FileAttributes OnlineOnly = (FileAttributes)(0x400000 | 0x40000) | FileAttributes.Offline;   // 열거나 읽으면 내려받음

        // 폴더에 끼워 넣은(마운트) 다른 디스크면 드라이브 맨 위와 볼륨 번호가 다르다. 확인이 안 되면 false.
        private static bool OnRootVolume(FileStamp stamp, string path)
        {
            using (SafeFileHandle h = CreateFileW(path.Substring(0, 3), ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero))
            {
                ByHandleInfo i;
                return !h.IsInvalid && GetFileInformationByHandle(h, out i) && stamp.Id.StartsWith(i.VolumeSerial.ToString("X8") + ":");
            }
        }

        // 읽기만 같이 쓸 수 있게 연다 → 붙잡고 있는 동안 아무도 고치기·지우기·이름 바꾸기·바꿔치기를 못 한다. 없으면 null.
        internal static HeldFile Hold(string path)
        {
            SafeFileHandle h = CreateFileW(path, GenericRead, ShareRead, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                h.Dispose();
                if (error == 2 || error == 3) return null;
                if (error == 5 || error == 32 || error == 33) return new HeldFile();   // 권한 없음 · 다른 프로그램이 쓰는 중
                throw new IOException(L.F("파일을 확인하지 못했어요(Windows 오류 {0})", error));
            }
            try { return new HeldFile { Handle = h, Stamp = StampOf(h, path) }; }
            catch { h.Dispose(); throw; }
        }

        // 붙잡은 파일의 실제 경로가 넘길 경로 그대로인가. 연결 폴더·subst·네트워크처럼 돌아가는 길이면 고정할 수 없다.
        private static bool PlainTarget(SafeFileHandle h, string path)
        {
            var real = new StringBuilder(2048);
            uint n = GetFinalPathNameByHandleW(h, real, (uint)real.Capacity, 0);
            return n > 0 && n < real.Capacity && String.Equals(real.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase);
        }

        // 뒤 스레드용: ms 안에 끝나면 결과, 아니면 fallback(드라이브가 답이 없을 때). 한꺼번에 4개까지만.
        private static int waiting;
        internal static T Timed<T>(Func<T> work, int ms, T fallback)
        {
            if (Interlocked.Increment(ref waiting) > 4) { Interlocked.Decrement(ref waiting); return fallback; }
            var box = new object();
            T result = fallback; bool done = false;
            var thread = new Thread(() =>
            {
                try { T r = work(); lock (box) { result = r; done = true; } }
                catch (Exception) { }
                finally { Interlocked.Decrement(ref waiting); }
            });
            thread.IsBackground = true; thread.Name = "recent-check";
            thread.Start();
            thread.Join(ms);
            lock (box) return done ? result : fallback;
        }

        // Same 열었음 · Missing 없음 · Changed 바뀜 · Unknown 확인 못 함 · NotPinned 안전하게 못 붙잡음 · NotLaunched Windows 가 못 엶
        // NotLocal 이 PC 고정 디스크의 파일이 아님 · Cancelled 사람이 취소
        internal enum Verdict { Same, Missing, Changed, Unknown, NotAllowed, NotPinned, NotLaunched, NotLocal, Cancelled }
        internal static Func<string, HeldFile> Holder = Hold;   // 점검 때만 바꿔 끼움(답 없는 드라이브 흉내)

        // 붙잡기 → 기록과 같은 파일인지 → 넘기기 직전 같은 경로의 번호 다시 → commit 이 true 면 붙잡은 채 launch.
        private static Verdict OpenSame(OpenedFile file, Func<bool> commit, Func<int> launch)
        {
            if (file == null || !file.CanReopen) return Verdict.NotAllowed;
            if (!FixedDisk(file.Path)) return Verdict.NotLocal;       // 파일을 건드리기 전에
            try { if ((File.GetAttributes(file.Path) & OnlineOnly) != 0) return Verdict.NotLocal; }
            catch (FileNotFoundException) { return Verdict.Missing; }
            catch (DirectoryNotFoundException) { return Verdict.Missing; }
            using (HeldFile held = Holder(file.Path))
            {
                if (held == null) return Verdict.Missing;
                if (held.Stamp == null || !held.Stamp.HasId) return Verdict.NotPinned;
                if (!file.Stamp.Same(held.Stamp)) return Verdict.Changed;
                if (!PlainTarget(held.Handle, file.Path) || !OnRootVolume(held.Stamp, file.Path)) return Verdict.NotPinned;
                if (!held.Stamp.Same(ReadStamp(file.Path))) return Verdict.Changed;
                if (!commit()) return Verdict.Unknown;
                int error = launch();
                return error == 0 ? Verdict.Same : error == 1223 ? Verdict.Cancelled : Verdict.NotLaunched;   // 1223 = 사람이 취소
            }
        }

        // 뒤에서 다시 열기. ms 안에 '넘기기 직전'까지 못 가면 Unknown 을 알리고, 늦게 끝난 확인은 절대 열지 않는다.
        internal static void Reopen(OpenedFile file, IntPtr owner, int ms, Func<bool> stillWanted, Action<Verdict> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (Interlocked.Increment(ref waiting) > 4) { Interlocked.Decrement(ref waiting); done(Verdict.Unknown); return; }
                int state = 0;               // 0 확인 중 · 1 여는 중 · 2 포기
                int ticket = Generation, error = -1;
                Verdict verdict = Verdict.Unknown;
                var worker = new Thread(() =>
                {
                    try
                    {
                        verdict = OpenSame(file, () => stillWanted() && Interlocked.CompareExchange(ref state, 1, 0) == 0,
                            () => error = FileLauncher.Launch(file.Path, owner));
                    }
                    catch (Exception ex) { Program.Log("다시 열기: " + ex.Message); }
                    finally { Interlocked.Decrement(ref waiting); }
                });
                worker.IsBackground = true; worker.Name = "reopen";
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
                if (!worker.Join(ms) && Interlocked.CompareExchange(ref state, 2, 0) == 0) { done(Verdict.Unknown); return; }
                worker.Join();
                done(verdict);
                if (error == 0) Record(file.Path, ticket);
            });
        }

#if KANKAN_TESTS
        internal static int TestReadDelay;   // 점검용: 기록 파일이 있는 드라이브가 느린 흉내
#endif
        internal static List<OpenedFile> List()
        {
            var list = new List<OpenedFile>();
            lock (gate)
            {
                if (!enabled) return list;
#if KANKAN_TESTS
                if (TestReadDelay > 0) Thread.Sleep(TestReadDelay);
#endif
                try
                {
                    string text;
                    bool cut;
                    using (var stream = new FileStream(StorePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        int want = (int)Math.Min(stream.Length, ReadBytes), got = 0, n;
                        cut = stream.Length > ReadBytes;
                        var bytes = new byte[want];
                        while (got < want && (n = stream.Read(bytes, got, want - got)) > 0) got += n;
                        text = new UTF8Encoding(false).GetString(bytes, 0, got);
                    }
                    string[] lines = text.Split('\n');
                    int last = cut ? lines.Length - 1 : lines.Length;      // 잘린 마지막 줄은 버린다
                    for (int i = 0; i < last && list.Count < Max; i++)
                    {
                        string line = lines[i].TrimEnd('\r');
                        if (line.Length == 0 || line.Length > LineChars) continue;
                        OpenedFile f = Parse(line);
                        if (f != null && !list.Any(x => String.Equals(x.Path, f.Path, StringComparison.OrdinalIgnoreCase))) list.Add(f);
                    }
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return list;
        }

        // 새 줄: 2 \t 시각 \t 크기 \t 고친 시각 \t 파일 번호 \t 경로 · 옛 줄: 시각 \t 경로(위치만)
        private static OpenedFile Parse(string line)
        {
            string[] part = line.Split('\t');
            long ticks, size, written;
            if (part.Length == 6 && part[0] == "2")
            {
                if (!Int64.TryParse(part[1], out ticks) || !Int64.TryParse(part[2], out size) || !Int64.TryParse(part[3], out written)) return null;
                if (!ValidTicks(ticks) || size < 0 || !ValidTicks(written) || part[4].Length > 40 || !IsPlainPath(part[5])) return null;
                return new OpenedFile { Path = part[5], When = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime(),
                    Stamp = new FileStamp { Size = size, Written = written, Id = part[4] } };
            }
            if (part.Length == 2 && Int64.TryParse(part[0], out ticks) && ValidTicks(ticks) && IsPlainPath(part[1]))
                return new OpenedFile { Path = part[1], When = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime() };
            return null;
        }

        private static bool ValidTicks(long ticks) { return ticks > DateTime.MinValue.Ticks && ticks < DateTime.MaxValue.Ticks; }

        // 열기에 성공한 뒤(뒤 스레드) 부른다. ticket = 열기를 시작할 때의 Generation.
        internal static void Record(string path, int ticket)
        {
            if (!Allowed(path) || ticket != Generation || !Enabled) return;
            FileStamp stamp;
            try { stamp = ReadStamp(path); }
            catch (Exception ex) { Program.Log("연 파일 확인 실패: " + ex.Message); return; }
            if (stamp == null) return;
            Put(path, stamp, DateTime.UtcNow, ticket);
        }

        internal static void Add(string path) { Add(path, DateTime.UtcNow); }

        internal static void Add(string path, DateTime utc)
        {
            if (!Allowed(path)) return;
            FileStamp stamp;
            try { stamp = ReadStamp(path); } catch (Exception) { return; }
            if (stamp != null) Put(path, stamp, utc, Generation);
        }

        // 켜짐 확인 · 지우기 순번 확인 · 저장을 한 잠금 안에서(지운 뒤 늦게 끝난 저장이 파일을 다시 만들지 않게)
        private static void Put(string path, FileStamp stamp, DateTime utc, int ticket)
        {
            lock (gate)
            {
                if (!enabled || ticket != generation) return;
                var list = List();
                list.RemoveAll(f => String.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
                list.Insert(0, new OpenedFile { Path = path, When = utc.ToLocalTime(), Stamp = stamp });
                if (list.Count > Max) list.RemoveRange(Max, list.Count - Max);
                Save(list);
            }
            Raise();
        }

        internal static void Remove(string path)
        {
            lock (gate)
            {
                var list = List();
                if (list.RemoveAll(f => String.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)) == 0) return;
                Save(list);
            }
            Raise();
        }

        // 지웠으면 true. 못 지웠으면(다른 프로그램이 잡고 있음 등) false → 화면에 '못 지웠어요'
        internal static bool Clear()
        {
            bool ok;
            lock (gate) { generation++; ok = Erase(); LastEraseFailed = !ok; }
            Raise();
            return ok;
        }

        internal static bool SetEnabled(bool on)
        {
            bool ok = true;
            lock (gate)
            {
                if (enabled == on) return !LastEraseFailed;
                enabled = on;
                if (!on) { generation++; ok = Erase(); LastEraseFailed = !ok; }
            }
            Raise();
            return ok;
        }

        // 점검용: 잠금을 잡은 채로 기다리게 해 경합을 만든다
#if KANKAN_TESTS
        internal static Action TestInsideLock;
#endif

        private static bool Erase()
        {
            bool ok = true;
#if KANKAN_TESTS
            if (TestInsideLock != null) TestInsideLock();
#endif
            // 있는지 먼저 묻지 않고 바로 지운다(묻기가 권한 때문에 '없음'이 되면 못 지운 것을 성공으로 알게 됨). 없는 파일 지우기는 오류가 아님.
            foreach (string path in new[] { StorePath, StorePath + ".tmp", StorePath + ".bak" })
                try { File.Delete(path); }
                catch (DirectoryNotFoundException) { }
                catch (Exception ex) { ok = false; LastEraseError = ex.Message.Replace(path, System.IO.Path.GetFileName(path)); Program.Log("연 파일 기록 지우기 실패: " + ex.Message); }
            return ok;
        }

        private static void Save(List<OpenedFile> list)
        {
            try
            {
                if (list.Count == 0) { Erase(); return; }
                string tmp = StorePath + ".tmp";
                File.WriteAllLines(tmp, list.Select(f => f.Stamp == null
                    ? f.When.ToUniversalTime().Ticks + "\t" + f.Path
                    : "2\t" + f.When.ToUniversalTime().Ticks + "\t" + f.Stamp.Size + "\t" + f.Stamp.Written + "\t" + f.Stamp.Id + "\t" + f.Path).ToArray(), new UTF8Encoding(false));
                if (File.Exists(StorePath)) File.Replace(tmp, StorePath, null); else File.Move(tmp, StorePath);
            }
            catch (Exception ex) { Program.Log("연 파일 기록 저장 실패: " + ex.Message); }
        }

        private static void Raise() { var handler = Changed; if (handler != null) handler(); }

        // 파일이 아직 있나(뒤 스레드에서): 0.3초 안에 답이 없으면 null. 네트워크는 안 본다(null).
        internal static bool? Exists(string path)
        {
            if (!SlowGuard.IsSystemPath(path))
            {
                if (path.StartsWith("\\\\")) return null;
                if (PreviewPanel.DriveProbe.Peek(SlowGuard.RootOf(path)) < 0) return null;
            }
            return Timed<bool?>(() => File.Exists(path), 300, null);
        }
    }

    internal sealed class Arrival
    {
        public string Path;
        public DateTime Created;   // 현지 시각(받은 시각)
        public DateTime Until;     // UTC, 30분 지나는 때
    }

    // 최근 30분에 받은 파일. 판정은 '받은 파일 색칠'과 같은 RecentDownload.Judge.
    internal static class RecentArrivals
    {
        internal const int Show = 5;
        internal static string[] TestFolders;   // 점검용(평소엔 null)

        internal static List<string> Folders(IEnumerable<string> openFolders)
        {
            var list = new List<string>();
            Action<string> add = folder =>
            {
                if (String.IsNullOrEmpty(folder) || folder.Length < 3 || folder[1] != ':') return;
                if (!list.Any(f => String.Equals(f.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) list.Add(folder);
            };
            if (TestFolders != null) { foreach (string f in TestFolders) add(f); return list; }
            // 화면 스레드에서도 부르므로 있는지 묻지 않는다(없는 폴더는 뒤에서 읽을 때 건너뜀). Places.Downloads 는 묻기 때문에 안 씀.
            add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            add(Places.Desktop);
            // 지금 열어 둔 폴더(받는 폴더를 따로 정한 사람용). C: 와 다른 고정 디스크만.
            if (openFolders != null)
                foreach (string f in openFolders)
                    if (!String.IsNullOrEmpty(f) && (SlowGuard.IsSystemPath(f) || PreviewPanel.DriveProbe.Peek(SlowGuard.RootOf(f)) == 1)) add(f);
            return list;
        }

        // 뒤 스레드에서 부른다.
        internal static List<Arrival> Scan(IEnumerable<string> folders)
        {
            var found = new List<Arrival>();
            DateTime now = DateTime.UtcNow;
            foreach (string folder in folders)
            {
                try
                {
                    var info = new DirectoryInfo(folder);
                    if (!info.Exists) continue;
                    foreach (FileInfo file in info.EnumerateFiles())
                    {
                        if ((file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        // 목록에 이미 있는 만든 시각으로 먼저 거른다(파일을 열지 않음)
                        if ((now - file.CreationTimeUtc).TotalMinutes >= RecentDownload.Minutes) continue;
                        DateTime? until = RecentDownload.Judge(file);
                        if (until == null || until.Value <= now) continue;
                        found.Add(new Arrival { Path = file.FullName, Created = file.CreationTime, Until = until.Value });
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
            }
            return found.OrderByDescending(a => a.Created).ToList();
        }

        private sealed class Job { public string Folder; public List<Arrival> Found; public bool Started, Again, Done; public Action<string, List<Arrival>> Late, AgainLate; }
        internal const int MaxScans = 8;      // 한꺼번에 읽는 폴더 수(답 없는 폴더가 스레드를 쌓지 않게)
        private static readonly object scans = new object();
        private static readonly Dictionary<string, Job> inFlight = new Dictionary<string, Job>(StringComparer.OrdinalIgnoreCase);   // 읽는 중 + 차례 기다림
        private static readonly Queue<Job> queued = new Queue<Job>();
        private static int running;
        internal static Func<string, List<Arrival>> ScanOne = folder => Scan(new[] { folder });   // 점검 때만 바꿔 끼움(느린 폴더 흉내)

        // 폴더마다 따로 읽는다. ms 안에 끝난 것은 바로 돌려주고, 늦은 폴더는 pending 에 담았다가 끝나면 late 로 알려 준다.
        // 읽는 중인 폴더는 새로 시작하지 않고 그 작업을 같이 기다리되, 이미 읽기 시작한 것은 끝난 뒤 한 번 더 읽어 late 로 알린다(그새 온 파일).
        internal static List<Arrival> ScanEach(IEnumerable<string> folders, int ms, ICollection<string> pending = null, Action<string, List<Arrival>> late = null)
        {
            var round = new List<Job>();
            var found = new List<Arrival>();
            var clock = Stopwatch.StartNew();
            lock (scans)
            {
                foreach (string folder in folders)
                {
                    Job job;
                    if (!inFlight.TryGetValue(folder, out job)) { job = new Job { Folder = folder }; inFlight.Add(folder, job); queued.Enqueue(job); }
                    else if (job.Started && late != null) { job.Again = true; job.AgainLate = late; }
                    round.Add(job);
                }
                StartQueued();
                while (round.Any(j => !j.Done))
                {
                    int left = ms - (int)clock.ElapsedMilliseconds;
                    if (left <= 0) break;
                    Monitor.Wait(scans, left);
                }
                foreach (Job job in round)
                    if (job.Done) found.AddRange(job.Found);
                    else { job.Late = late; if (pending != null) pending.Add(job.Folder); }
            }
            return found.OrderByDescending(a => a.Created).ToList();
        }

        private static void StartQueued()   // scans 잠금 안에서 부른다
        {
            while (running < MaxScans && queued.Count > 0)
            {
                Job job = queued.Dequeue();
                running++; job.Started = true;
                new Thread(() => RunScan(job)) { IsBackground = true, Name = "arrival-scan" }.Start();
            }
        }

        private static void RunScan(Job job)
        {
            List<Arrival> found = null;
            try { found = ScanOne(job.Folder); }
            catch (Exception ex) { Program.Log("받은 파일 읽기: " + ex.Message); }
            Action<string, List<Arrival>> late;
            Job next = null;
            lock (scans)
            {
                job.Found = found ?? new List<Arrival>(); job.Done = true;
                inFlight.Remove(job.Folder); running--;
                late = job.Late;
                if (job.Again) { next = new Job { Folder = job.Folder, Late = job.AgainLate, Started = true }; inFlight.Add(next.Folder, next); running++; }
                StartQueued();
                Monitor.PulseAll(scans);
            }
            if (late != null) late(job.Folder, job.Found);
            if (next != null) RunScan(next);   // 같은 스레드에서 이어서: 앞 결과를 알린 뒤에 새 결과(순서가 뒤바뀌지 않게)
        }

        internal static bool IsIn(Arrival a, string folder)
        {
            return String.Equals(System.IO.Path.GetDirectoryName(a.Path).TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
    }

    // 오늘 판 폴더 감시의 주인: 연결 중인 것까지 여기가 가진다. 필요 없어졌거나 닫힌 뒤에 연결이 끝나면 그 자리에서 치운다.
    // 연결은 폴더마다 따로 뒤에서(답 없는 폴더가 다른 폴더를 막지 않게) · 같은 폴더는 한 번만.
    internal sealed class FolderWatch : IDisposable
    {
        private readonly object gate = new object();
        private readonly Dictionary<string, FileSystemWatcher> live = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase), connecting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Action changed;
        private bool closed;
        internal const int MaxConnecting = 8;   // 닫힌 패널 것까지 합친 연결 대기 상한(답 없는 폴더가 스레드를 쌓지 않게)
        private static int attaching;
        internal static Func<string, Action, FileSystemWatcher> Connect = Watch;   // 점검 때만 바꿔 끼움

        internal FolderWatch(Action changed) { this.changed = changed; }
        internal int Count { get { lock (gate) return live.Count; } }

        internal void Want(IEnumerable<string> folders)
        {
            lock (gate)
            {
                if (closed) return;
                wanted.Clear();
                wanted.UnionWith(folders);
                foreach (string old in live.Keys.Where(k => !wanted.Contains(k)).ToList()) { live[old].Dispose(); live.Remove(old); }
                foreach (string f in wanted)
                {
                    string folder = f;
                    if (live.ContainsKey(folder) || connecting.Contains(folder)) continue;
                    if (Interlocked.Increment(ref attaching) > MaxConnecting) { Interlocked.Decrement(ref attaching); continue; }   // 다음 Want 때 다시
                    connecting.Add(folder);
                    new Thread(() => Attach(folder)) { IsBackground = true, Name = "today-watch" }.Start();
                }
            }
        }

        private void Attach(string folder)
        {
            FileSystemWatcher made = null;
            try { made = Connect(folder, changed); }
            catch (Exception ex) { Program.Log("폴더 감시 연결: " + ex.Message); }
            finally { Interlocked.Decrement(ref attaching); }
            lock (gate)
            {
                connecting.Remove(folder);
                if (made == null) return;
                if (!closed && wanted.Contains(folder) && !live.ContainsKey(folder)) live.Add(folder, made); else made.Dispose();
            }
        }

        private static FileSystemWatcher Watch(string folder, Action changed)
        {
            if (!Directory.Exists(folder)) return null;
            var watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size, IncludeSubdirectories = false };
            try
            {
                FileSystemEventHandler any = (s, e) => changed();
                watcher.Created += any; watcher.Deleted += any; watcher.Changed += any;
                watcher.Renamed += (s, e) => changed();
                watcher.EnableRaisingEvents = true;
                return watcher;
            }
            catch { watcher.Dispose(); throw; }
        }

        public void Dispose()
        {
            lock (gate)
            {
                closed = true;
                wanted.Clear();
                foreach (FileSystemWatcher w in live.Values) w.Dispose();
                live.Clear();
            }
        }
    }

    internal sealed class DiskRow
    {
        public string Root;                    // "C:\"
        public long Total, Free;
        public int State;                      // 0 확인 중 · 1 숫자 있음 · 2 네트워크(안 봄) · 3 못 읽음 · 4 보여 주지 않음(빈 드라이브)
        public bool Low { get { return State == 1 && (Free < Total / 10 || Free < 5L * 1073741824); } }
        public double Used { get { return State == 1 && Total > 0 ? Math.Max(0, Math.Min(1, 1 - Free / (double)Total)) : 0; } }
        public string Letter { get { return Root.TrimEnd('\\'); } }
        public string Right
        {
            get
            {
                if (State == 0) return L.T("확인 중…");
                if (State == 2) return L.T("네트워크 · 안 봐요");
                if (State == 3) return L.T("읽지 못했어요");
                return L.F("{0}{1} 남음", Low ? L.T("부족 · ") : "", SizeText(Free));
            }
        }
        internal static string SizeText(long bytes)
        {
            double gb = bytes / 1073741824.0;
            if (gb >= 1024) return (gb / 1024).ToString("0.0") + " TB";
            if (gb >= 10) return gb.ToString("0") + " GB";
            if (gb >= 1) return gb.ToString("0.0") + " GB";
            return (bytes / 1048576.0).ToString("0") + " MB";
        }
    }

    // 드라이브마다 따로 뒤 스레드에서 확인한다. 답 없는 드라이브는 '확인 중'으로 남고 화면은 안 멈춘다.
    internal static class DiskScan
    {
        internal static Func<string[]> Roots = () => DriveInfo.GetDrives().Select(d => d.Name).ToArray();
        internal static Func<string, DiskRow> Query = Read;
        private static readonly object gate = new object();
        private static readonly Dictionary<string, DiskRow> known = new Dictionary<string, DiskRow>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static void Reset() { lock (gate) { known.Clear(); pending.Clear(); } }

        private static DiskRow Read(string root)
        {
            var row = new DiskRow { Root = root, State = 3 };
            try
            {
                var drive = new DriveInfo(root);
                DriveType type = drive.DriveType;
                if (type == DriveType.Network) { row.State = 2; return row; }   // 끊긴 네트워크 드라이브는 오래 걸려서 묻지 않는다
                if (type != DriveType.Fixed && type != DriveType.Removable && type != DriveType.Ram) { row.State = 4; return row; }
                if (!drive.IsReady) { row.State = type == DriveType.Fixed ? 3 : 4; return row; }
                row.Total = drive.TotalSize; row.Free = drive.AvailableFreeSpace; row.State = 1;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return row;
        }

        // 지금까지 아는 값(드라이브 글자 순)
        internal static List<DiskRow> Snapshot(string[] roots)
        {
            var list = new List<DiskRow>();
            lock (gate)
                foreach (string root in roots)
                {
                    DiskRow row;
                    if (!known.TryGetValue(root, out row)) row = new DiskRow { Root = root, State = 0 };
                    if (row.State != 4) list.Add(row);
                }
            return list;
        }

        // updated 는 뒤 스레드에서 불린다.
        internal static string[] Refresh(Action updated)
        {
            string[] roots;
            try { roots = Roots(); }
            catch (IOException) { roots = new string[0]; }
            catch (UnauthorizedAccessException) { roots = new string[0]; }
            foreach (string r in roots)
            {
                string root = r;
                lock (gate) if (!pending.Add(root)) continue;   // 아직 답 없는 드라이브는 또 묻지 않는다
                var thread = new Thread(delegate()
                {
                    DiskRow row;
                    try { row = Query(root); }
                    catch (Exception ex) { Program.Log("디스크 확인: " + ex.Message); row = new DiskRow { Root = root, State = 3 }; }
                    lock (gate) { known[root] = row; pending.Remove(root); }
                    if (updated != null) updated();
                });
                thread.IsBackground = true;
                thread.Name = "disk-scan";
                thread.Start();
            }
            return roots;
        }
    }

    internal static class Motion
    {
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint winIni);
        internal static bool? TestReduced;   // 점검용(평소엔 null)
        // Windows 설정 '애니메이션 효과' 끔
        internal static bool Reduced
        {
            get
            {
                if (TestReduced.HasValue) return TestReduced.Value;
                int on = 1;
                if (!SystemParametersInfo(0x1042, 0, ref on, 0)) return false;   // SPI_GETCLIENTAREAANIMATION
                return on == 0;
            }
        }
    }

    // 패널 색: 스킨 색을 바탕으로 하되 글 4.5:1, 막대·테두리 3:1 에 모자라면 글자색 쪽으로 당겨 맞춘다.
    internal sealed class TodayColors
    {
        public Color Back, Card, Hover, Text, Sub, SubOnHover, Edge, Accent, OnAccent, Heading, Track, BarOk, BarLow, Low, Dot, Line;

        internal static Color Ensure(Color color, Color back, double target)
        {
            if (ExplorerTheme.Contrast(color, back) >= target) return color;
            Color toward = ExplorerTheme.Contrast(Color.White, back) > ExplorerTheme.Contrast(Color.Black, back) ? Color.White : Color.Black;
            for (int i = 1; i <= 20; i++)
            {
                Color mixed = SkinPalette.Mix(color, toward, i / 20.0);
                if (ExplorerTheme.Contrast(mixed, back) >= target) return mixed;
            }
            return toward;
        }

        // 두 바탕 모두에서 맞는 색
        private static Color Both(Color color, Color a, Color b, double target) { return Ensure(Ensure(color, a, target), b, target); }

        internal static TodayColors Current()
        {
            var c = new TodayColors();
            if (SystemInformation.HighContrast)
            {
                c.Back = c.Card = c.Track = SystemColors.Window; c.Hover = SystemColors.Highlight;
                c.Text = c.Sub = c.Heading = c.Edge = c.Line = c.Dot = c.BarOk = c.BarLow = c.Low = SystemColors.WindowText;
                c.SubOnHover = SystemColors.HighlightText; c.Accent = SystemColors.Highlight; c.OnAccent = SystemColors.HighlightText;
                return c;
            }
            bool dark = ExplorerTheme.IsDark;
            c.Back = ExplorerTheme.Toolbar;
            c.Card = ExplorerTheme.Field;
            c.Hover = SkinPalette.Mix(c.Back, ExplorerTheme.Palette.Accent, dark ? .24 : .10);
            c.Text = Both(ExplorerTheme.Text, c.Back, c.Hover, 4.5);
            c.Heading = c.Text;
            c.Sub = Ensure(ExplorerTheme.SubInk(c.Back), c.Back, 4.5);
            c.SubOnHover = Ensure(c.Sub, c.Hover, 4.5);
            c.Edge = Both(SkinPalette.Mix(c.Back, ExplorerTheme.MutedText, .75), c.Back, c.Hover, 3.0);
            c.Line = ExplorerTheme.Divider;
            c.Accent = Both(ExplorerTheme.Palette.Accent, c.Back, c.Hover, 3.0);
            c.OnAccent = ExplorerTheme.Contrast(Color.White, c.Accent) >= ExplorerTheme.Contrast(Color.Black, c.Accent) ? Color.White : Color.Black;
            c.Track = SkinPalette.Mix(c.Back, ExplorerTheme.Text, .08);
            c.BarOk = Both(dark ? SkinPalette.Ok : Color.FromArgb(0x15, 0x80, 0x3D), c.Track, c.Back, 3.0);
            c.BarLow = Both(dark ? SkinPalette.Bad : Color.FromArgb(0xB9, 0x1C, 0x1C), c.Track, c.Back, 3.0);
            c.Low = Both(c.BarLow, c.Back, c.Hover, 4.5);
            c.Dot = c.Accent;
            return c;
        }

        // 파일 종류 글자 상자 색(글자 4.5:1)
        internal Color Kind(string extension, Color back)
        {
            if (SystemInformation.HighContrast) return Text;
            bool dark = ExplorerTheme.IsDark;
            Color tone;
            switch ((extension ?? "").ToLowerInvariant())
            {
                case ".xls": case ".xlsx": case ".xlsm": case ".csv": tone = dark ? Color.FromArgb(0x4A, 0xDE, 0x80) : Color.FromArgb(0x15, 0x6F, 0x3B); break;
                case ".ppt": case ".pptx": tone = dark ? Color.FromArgb(0xFB, 0xB0, 0x4C) : Color.FromArgb(0x9A, 0x4D, 0x00); break;
                case ".pdf": tone = dark ? Color.FromArgb(0xFF, 0x8A, 0x80) : Color.FromArgb(0xB0, 0x1E, 0x1E); break;
                case ".doc": case ".docx": case ".hwp": case ".hwpx": tone = dark ? Color.FromArgb(0x7C, 0xB7, 0xFF) : Color.FromArgb(0x17, 0x55, 0xA6); break;
                default: tone = Sub; break;
            }
            return Ensure(tone, back, 4.5);
        }
    }

    // 패널 그림: 한 장에 직접 그리고, 마우스가 올라간 곳만 다시 칠한다.
    internal sealed class TodayPanel : Control
    {
        internal enum Kind { Title, Section, File, Arrived, Chip, Disk, Note, Moved, Close, Trash }

        internal sealed class Item
        {
            public Kind Kind;
            public Rectangle Box, Button;      // 화면 좌표가 아니라 내용 좌표(스크롤 전)
            public string Text, Sub, Right, Extension, Tip, ButtonText, ButtonTip;
            public Action Click, ButtonClick;
            public DiskRow Disk;
            public bool Missing;
        }

        private readonly MainForm form;
        private readonly List<Item> items = new List<Item>();
        private Item hover;
        private bool hoverButton;
        private int scroll, contentHeight, headHeight;
        private double smoothRem;
        private readonly Timer smoothTimer = new Timer { Interval = 15 };
        private float unit = 1f;
        private Font body, bold, small, title, letter;
        private string fontKey;

        internal List<OpenedFile> Opened = new List<OpenedFile>();
        internal bool OpenedRead;                  // 기록을 한 번이라도 읽어 왔나(전에는 '읽는 중')
        internal List<Arrival> Arrivals = new List<Arrival>();
        internal bool ArrivalsKnown;
        internal List<DiskRow> Disks = new List<DiskRow>();
        internal double Fill = 1;          // 디스크 막대가 차오른 정도 0~1
        internal int Paints;               // 점검용

        // ── 12/7 움직임: 즐겨찾기 칩 올림 2px(0.15초)·누름(0.08초) · 늦게 도착한 디스크 줄 0.4초 차오름 ──
        // 타이머는 움직이는 동안만 돌고 끝나면 멈춘다. 일(기록 읽기·드라이브 확인)과는 따로라서 아무것도 늦추지 않는다.
        private readonly Timer fxTimer = new Timer { Interval = 15 };
        private readonly Dictionary<string, double> lifts = new Dictionary<string, double>();      // 칩 글자 → 0~1
        private readonly Dictionary<string, long> diskArrived = new Dictionary<string, long>();    // 드라이브 → 시작 시각(Stopwatch)
        private readonly Dictionary<string, int> diskSeen = new Dictionary<string, int>();
        private string pressKey;
        private double press;
        private long fxLast;
        internal bool FxTimerOn { get { return fxTimer.Enabled; } }
        internal double LiftOf(string key) { double v; return lifts.TryGetValue(key, out v) ? v : 0; }
        internal double PressNow { get { return press; } }
        internal bool DiskArriving { get { return diskArrived.Count > 0; } }          // 점검용
        internal double TestArrival(string root) { return ArrivalOf(root); }           // 점검용
        internal double TestArrivalAge(string root)                                    // 점검용: 차오름 시작 뒤 지난 ms(없으면 -1)
        {
            long start;
            return diskArrived.TryGetValue(root, out start) ? (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency : -1;
        }
        internal const int LiftMs = 150, PressMs = 80, ArriveMs = 400;

        private bool FxOk { get { return Fx.Allowed && !form.TodayInstant; } }

        private double ArrivalOf(string root)
        {
            long start;
            if (!diskArrived.TryGetValue(root, out start)) return 1;
            double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            return ms >= ArriveMs ? 1 : Fx.Ease(ms / ArriveMs);
        }

        private void StartFx()
        {
            if (!FxOk || !Visible || fxTimer.Enabled) return;
            fxLast = Stopwatch.GetTimestamp();
            fxTimer.Start();
        }

        private void StopFx(bool settle)
        {
            fxTimer.Stop();
            if (!settle) return;
            lifts.Clear(); diskArrived.Clear(); press = 0; pressKey = null;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) StopFx(true);          // 숨겨지면 바로 멈춤
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) fxTimer.Dispose();
            base.Dispose(disposing);
        }

        private void FxStep()
        {
            Fx.Ticks++;
            if (!FxOk || Fx.Hidden(this)) { StopFx(true); Invalidate(); return; }
            long now = Stopwatch.GetTimestamp();
            double dt = (now - fxLast) * 1000.0 / Stopwatch.Frequency;
            fxLast = now;
            bool busy = false;
            string hoverKey = hover != null && hover.Kind == Kind.Chip ? hover.Text : null;
            if (hoverKey != null && !lifts.ContainsKey(hoverKey)) lifts[hoverKey] = 0;
            var drawChips = new HashSet<string>(lifts.Keys);                    // 이번 틱에 그려야 할 칩 = 아직 움직이는 칩 + 방금 끝난 칩(마지막 모양)
            foreach (string key in new List<string>(lifts.Keys))
            {
                double target = key == hoverKey ? 1 : 0, v = lifts[key];
                v = target > v ? Math.Min(target, v + dt / LiftMs) : Math.Max(target, v - dt / LiftMs);
                if (v <= 0 && target == 0) lifts.Remove(key); else { lifts[key] = v; if (v != target) busy = true; }
            }
            double pt = pressKey != null ? 1 : 0;
            if (press != pt) { press = pt > press ? Math.Min(pt, press + dt / PressMs) : Math.Max(pt, press - dt / PressMs); if (press != pt) busy = true; }
            invalidatedDisks.Clear(); invalidatedChips.Clear();
            var drawRoots = new HashSet<string>(diskArrived.Keys);              // 이번 틱에 그려야 할 줄 = 아직 도는 줄 + 방금 끝난 줄(최종 숫자·막대)
            foreach (string root in new List<string>(diskArrived.Keys))
                if (ArrivalOf(root) >= 1) diskArrived.Remove(root); else busy = true;
            foreach (Item item in items)
            {
                if (item.Kind == Kind.Chip && (drawChips.Contains(item.Text) || item.Text == pressKey)) { Invalidate(Rectangle.Inflate(OnScreen(item, item.Box), S(3), S(5))); invalidatedChips.Add(item.Text); }
                else if (item.Kind == Kind.Disk && item.Disk != null && drawRoots.Contains(item.Disk.Root)) { Invalidate(OnScreen(item, item.Box)); invalidatedDisks.Add(item.Disk.Root); }
            }
            if (!busy)
            {
                Update();                                                       // 타이머를 멈추기 전에 마지막 모양을 먼저 그려 둔다(다음 화면 갱신까지 옛 프레임이 남지 않게)
                fxTimer.Stop(); if (pressKey == null) press = 0;                // 누르고 있는 동안은 다 눌린 모양 그대로 둠
            }
        }

        // 점검용: 마지막으로 실제 그린 디스크 줄의 차오름(0~1)·막대 비율 / 차오름을 지금 시작 / 한 틱만 돌리기
        private readonly Dictionary<string, double> paintedArrive = new Dictionary<string, double>(), paintedBar = new Dictionary<string, double>();
        private readonly List<string> invalidatedDisks = new List<string>();            // 점검용: 가장 최근 틱에 다시 그리라고 한 디스크 줄
        internal bool TestInvalidated(string root) { return invalidatedDisks.Contains(root); }
        private readonly List<string> invalidatedChips = new List<string>();            // 점검용: 가장 최근 틱에 다시 그리라고 한 즐겨찾기 칩
        internal bool TestChipInvalidated(string key) { return invalidatedChips.Contains(key); }
        internal double TestPaintedArrive(string root) { double v; return paintedArrive.TryGetValue(root, out v) ? v : -1; }
        internal double TestPaintedBar(string root) { double v; return paintedBar.TryGetValue(root, out v) ? v : -1; }
        internal void TestBeginArrival(string root, double ageMs) { diskArrived[root] = Stopwatch.GetTimestamp() - (long)(ageMs * Stopwatch.Frequency / 1000.0); StartFx(); }
        internal void TestFxStep() { FxStep(); }
        internal bool TestFxOk { get { return FxOk && !Fx.Hidden(this); } }

        internal TodayPanel(MainForm owner)
        {
            form = owner;
            fxTimer.Tick += delegate { FxStep(); };
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleName = L.T("오늘 판");
            TabStop = false;
            AllowDrop = true;   // 12/7: 머리글 '휴지통'에 파일을 끌어 놓으면 휴지통으로
        }

        // ── 12/7 휴지통 칸: 머리글 ✕ 왼쪽 · 누르면 휴지통 열기 · 파일을 끌어 놓으면 휴지통으로 보냄(묻고 나서) ──
        private bool trashHot;
        internal bool TrashHot { get { return trashHot; } }      // 점검용
        private static bool Fixed(Item item) { return item.Kind == Kind.Close || item.Kind == Kind.Trash; }
        internal Item TrashItem { get { return items.LastOrDefault(i => i.Kind == Kind.Trash); } }

        internal static string[] DroppedPaths(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] paths = data.GetData(DataFormats.FileDrop) as string[];
            return paths != null && paths.Length > 0 ? paths : null;
        }

        private bool OverTrash(int screenX, int screenY)
        {
            Item trash = TrashItem;
            return trash != null && trash.Box.Contains(PointToClient(new Point(screenX, screenY)));
        }

        private void SetTrashHot(bool hot)
        {
            if (hot == trashHot) return;
            trashHot = hot;
            Item trash = TrashItem;
            if (trash != null) Invalidate(Rectangle.Inflate(trash.Box, S(2), S(2)));
        }

        private bool Droppable(DragEventArgs e)
        {
            return DroppedPaths(e.Data) != null && OverTrash(e.X, e.Y) && (e.AllowedEffect & DragDropEffects.Copy) != 0;
        }

        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); OnDragOver(e); }
        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            // 고침1(12/7 검토): 끌어 온 프로그램에 '이동'을 돌려주면 그쪽이 확인('예') 전에 원본을 지울 수 있음
            //   → 늘 '복사'로만 받고, 확인 뒤 칸칸이 직접 휴지통으로 보냄. '복사'를 허용하지 않는 끌기는 받지 않음.
            bool hot = Droppable(e);
            e.Effect = hot ? DragDropEffects.Copy : DragDropEffects.None;
            SetTrashHot(hot);
            if (hot) form.Tip.SetToolTip(this, L.T("여기에 놓으면 휴지통으로 보내요(한 번 물어봐요)"));
        }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); SetTrashHot(false); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            bool hot = Droppable(e);
            SetTrashHot(false);
            string[] paths = DroppedPaths(e.Data);
            e.Effect = hot ? DragDropEffects.Copy : DragDropEffects.None;   // 놓기 결과도 '이동'은 절대 돌려주지 않음
            if (!hot || paths == null) return;
            // 끌기가 끝난 뒤에 묻는다(끌기 도중 창을 띄우면 끌어 온 쪽이 멈춘 듯 보임)
            form.BeginInvoke((MethodInvoker)delegate { form.RecycleDropped(paths); });
        }

        internal IList<Item> Items { get { return items; } }
        internal int ScrollOffset { get { return scroll; } }
        internal int ContentHeight { get { return contentHeight; } }

        private int S(int px) { return (int)Math.Round(px * unit); }

        private void EnsureFonts()
        {
            using (var g = CreateGraphics()) unit = g.DpiX / 96f * Math.Max(1f, ExplorerTheme.Zoom);
            string key = ExplorerTheme.Palette.FontName + "|" + ExplorerTheme.Zoom;
            if (key == fontKey) return;
            fontKey = key;
            body = ExplorerTheme.UiFont(9.5f); bold = ExplorerTheme.UiFont(9.5f, FontStyle.Bold);
            small = ExplorerTheme.UiFont(8.5f); title = ExplorerTheme.UiFont(11f, FontStyle.Bold);
            letter = ExplorerTheme.UiFont(8.5f, FontStyle.Bold);
        }

        internal static string WhenText(DateTime when, DateTime now)
        {
            if (when.Date == now.Date) return L.F("오늘 {0}", when.ToString("H:mm"));
            if (when.Date == now.Date.AddDays(-1)) return L.F("어제 {0}", when.ToString("H:mm"));
            return when.ToString(L.T("M월 d일"));
        }

        private static string ParentName(string path)
        {
            try { return Places.ShortName(System.IO.Path.GetDirectoryName(path) ?? path); }
            catch (ArgumentException) { return ""; }
        }

        private static string NameOf(string path) { try { return System.IO.Path.GetFileName(path); } catch (ArgumentException) { return path; } }
        private static string ExtensionOf(string path) { try { return System.IO.Path.GetExtension(path); } catch (ArgumentException) { return ""; } }

        // 내용 배치를 다시 계산한다(그리기·누르기·점검이 같은 목록을 쓴다).
        internal void Rebuild()
        {
            if (!IsHandleCreated) return;
            EnsureFonts();
            string hoverKey = hover == null ? null : hover.Kind + "|" + hover.Text;
            items.Clear();
            int pad = S(14), width = Math.Max(S(120), ClientSize.Width - pad * 2), y = 0;
            int line = body.Height, sub = small.Height;
            headHeight = title.Height + S(18);

            Action<string, string, string> keyed = (text, tip, key) =>
            {
                y += S(10);
                items.Add(new Item { Kind = Kind.Section, Text = text, Tip = tip, Right = key, Box = new Rectangle(pad, y, width, bold.Height + S(4)) });
                y += bold.Height + S(8);
            };
            Action<string, string> section = (text, tip) => keyed(text, tip, "");
            Action<string, string> note = (text, tip) =>
            {
                int h = TextRenderer.MeasureText(text, small, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + S(6);
                items.Add(new Item { Kind = Kind.Note, Text = text, Tip = tip, Box = new Rectangle(pad, y, width, h) });
                y += h;
            };

            // 방금 옮긴 곳(이번에 켠 뒤 옮긴 게 있을 때만 · 메모리에만)
            MovedInfo moved = LastMove.Value;
            if (moved != null)
            {
                const string movedTip = "방금 옮긴 파일이 잘 갔는지 볼 때 써요";
                section(L.T("방금 옮긴 곳"), movedTip);
                int h = line + sub + S(12);
                var item = new Item
                {
                    Kind = Kind.Moved, Box = new Rectangle(pad - S(6), y, width + S(12), h), Text = Places.ShortName(moved.Folder),
                    Sub = L.F("{0}개 · {1}", moved.Files.Length, WhenText(moved.When, DateTime.Now)),
                    Tip = L.F("{0}\n누르면 그 폴더를 열고 옮긴 파일을 골라 둬요", moved.Folder), ButtonText = L.T("열기"), ButtonTip = movedTip,
                    Click = form.OpenMovedPlace, ButtonClick = form.OpenMovedPlace
                };
                int bw = TextRenderer.MeasureText(item.ButtonText, small).Width + S(18), bh = sub + S(10);
                item.Button = new Rectangle(item.Box.Right - bw - S(6), item.Box.Top + (h - bh) / 2, bw, bh);
                items.Add(item);
                y += h + S(2);
            }

            const string openedTip = "닫아 버린 파일을 다시 열 때 써요";
            keyed(L.T("방금 연 파일"), openedTip, Shortcuts.Text(Shortcuts.Reopen));
            if (!RecentOpened.Enabled) note(L.T("기록을 꺼 두었어요. 설정의 파일 작업에서 켤 수 있어요."), openedTip);
            else if (Opened.Count == 0) note(OpenedRead ? L.T("칸칸에서 파일을 열면 여기에 남아요.") : L.T("기록을 읽는 중…"), openedTip);
            else
                foreach (OpenedFile file in Opened.Take(5))
                {
                    OpenedFile f = file;
                    int h = line + sub + S(12);
                    var item = new Item
                    {
                        Kind = Kind.File, Box = new Rectangle(pad - S(6), y, width + S(12), h), Text = NameOf(f.Path), Extension = ExtensionOf(f.Path),
                        Missing = f.Exists == false,
                        Sub = (f.Exists == false ? L.T("없어졌어요") : ParentName(f.Path)) + " · " + WhenText(f.When, DateTime.Now),
                        Tip = L.F("{0}\n누르면 이 파일이 있는 곳으로 가요", f.Path),
                        ButtonText = f.CanReopen ? L.T("다시 열기") : L.T("위치 보기"),
                        ButtonTip = f.CanReopen ? L.T("닫아 버린 파일을 다시 열 때") : L.T("이 기록은 바로 열지 않고 파일이 있는 곳만 보여 줘요"),
                        Click = () => form.GoToFile(f.Path), ButtonClick = () => form.ReopenFile(f)
                    };
                    int bw = TextRenderer.MeasureText(item.ButtonText, small).Width + S(14), bh = sub + S(10);
                    item.Button = new Rectangle(item.Box.Right - bw - S(6), item.Box.Top + (h - bh) / 2, bw, bh);
                    items.Add(item);
                    y += h + S(2);
                }

            const string arrivedTip = "방금 받은 파일이 어디 갔는지 찾을 때 써요";
            section(L.T("최근 30분에 받은 파일"), arrivedTip);
            if (!ArrivalsKnown) note(L.T("찾는 중…"), arrivedTip);
            else if (Arrivals.Count == 0) note(L.T("30분 안에 받은 파일이 없어요. 다운로드·바탕화면·열어 둔 폴더를 봐요."), arrivedTip);
            else
            {
                foreach (Arrival arrival in Arrivals.Take(RecentArrivals.Show))
                {
                    Arrival a = arrival;
                    int h = line + sub + S(12);
                    items.Add(new Item
                    {
                        Kind = Kind.Arrived, Box = new Rectangle(pad - S(6), y, width + S(12), h), Text = NameOf(a.Path), Extension = ExtensionOf(a.Path),
                        Sub = L.F("{0} · {1}에 받음", ParentName(a.Path), a.Created.ToString("H:mm")),
                        Tip = L.F("{0}\n누르면 이 파일이 있는 곳으로 가요", a.Path), Click = () => form.GoToFile(a.Path)
                    });
                    y += h + S(2);
                }
                if (Arrivals.Count > RecentArrivals.Show) note(L.F("그 밖에 {0}개가 더 있어요.", (Arrivals.Count - RecentArrivals.Show)), arrivedTip);
            }

            const string favoriteTip = "자주 가는 폴더로 바로 갈 때 써요";
            section(L.T("★ 즐겨찾기"), favoriteTip);
            List<string[]> favorites = form.TodayFavorites;
            if (favorites.Count == 0) note(L.T("Ctrl+D 로 지금 폴더를 넣으면 여기에 보여요."), favoriteTip);
            else
            {
                int x = pad, chip = sub + S(12);
                foreach (string[] favorite in favorites.Take(12))
                {
                    string[] f = favorite;
                    int w = Math.Min(width, TextRenderer.MeasureText(f[0], small, Size.Empty, TextFormatFlags.NoPrefix).Width + S(34));
                    if (x > pad && x + w > pad + width) { x = pad; y += chip + S(6); }
                    items.Add(new Item
                    {
                        Kind = Kind.Chip, Box = new Rectangle(x, y, w, chip), Text = f[0],
                        Tip = L.F("{0}\n누르면 지금 칸에서 열어요 · Ctrl+누르면 새 탭", f[1]), Click = () => form.OpenTodayFavorite(f[1])
                    });
                    x += w + S(6);
                }
                y += chip + S(6);
                if (favorites.Count > 12) note(L.F("그 밖의 {0}개는 즐겨찾기 메뉴에 있어요.", (favorites.Count - 12)), favoriteTip);
            }

            const string diskTip = "저장할 자리가 남았는지 볼 때 써요";
            section(L.T("디스크 여유"), diskTip);
            foreach (DiskRow disk in Disks)
            {
                DiskRow d = disk;
                int h = sub + S(10);
                int seen;
                if (diskSeen.TryGetValue(d.Root, out seen) && seen == 0 && d.State == 1 && FxOk && Visible && Fill >= 1)
                {
                    diskArrived[d.Root] = Stopwatch.GetTimestamp();      // 늦게 도착한 숫자만 0.4초 차오름 (처음 열 때는 기존 열림 움직임)
                    StartFx();
                }
                diskSeen[d.Root] = d.State;
                items.Add(new Item
                {
                    Kind = Kind.Disk, Box = new Rectangle(pad - S(6), y, width + S(12), h), Text = d.Letter, Right = d.Right, Disk = d,
                    Tip = d.State == 1 ? L.F("{0} 전체 {1} 중 {2} 남음 ({3}% 씀)\n누르면 그 드라이브를 열어요", d.Letter, DiskRow.SizeText(d.Total), DiskRow.SizeText(d.Free), (int)Math.Round(d.Used * 100))
                        : d.State == 2 ? L.F("{0} 네트워크 드라이브는 느릴 수 있어서 재지 않아요", d.Letter) : L.F("{0} 답을 기다리는 중이에요", d.Letter),
                    Click = d.State == 1 ? (Action)(() => form.OpenTodayFavorite(d.Root)) : null
                });
                y += h + S(2);
            }
            contentHeight = y + S(14);
            scroll = Math.Max(0, Math.Min(scroll, contentHeight - (ClientSize.Height - headHeight)));

            // 머리글의 닫기 버튼은 스크롤과 상관없이 고정(Box.Y 는 화면 좌표)
            int side = title.Height + S(6);
            var closeBox = new Rectangle(ClientSize.Width - side - S(8), (headHeight - side) / 2, side, side);
            items.Add(new Item { Kind = Kind.Close, Box = closeBox, Text = "✕", Tip = L.F("오늘 판 닫기{0}", form.TodayKeyTail), Click = form.CloseToday });
            int trashWidth = S(16) + S(6) + TextRenderer.MeasureText(L.T("휴지통"), small).Width + S(16);
            items.Add(new Item { Kind = Kind.Trash, Box = new Rectangle(closeBox.Left - S(6) - trashWidth, closeBox.Top, trashWidth, side), Text = L.T("휴지통"),
                Tip = L.T("파일을 여기로 끌어 놓으면 휴지통으로 보내요(한 번 물어봐요)\n누르면 휴지통을 열어요"), Click = form.OpenRecycleBin });
            hover = hoverKey == null ? null : items.FirstOrDefault(i => i.Kind + "|" + i.Text == hoverKey);
            Invalidate();
        }

        private Rectangle OnScreen(Item item, Rectangle box)
        {
            return Fixed(item) ? box : new Rectangle(box.X, box.Y + headHeight - scroll, box.Width, box.Height);
        }

        internal Rectangle ScreenBox(Item item) { return OnScreen(item, item.Box); }
        internal Rectangle ScreenButton(Item item) { return OnScreen(item, item.Button); }

        private Item Hit(Point point, out bool button)
        {
            button = false;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                Item item = items[i];
                if (!Fixed(item) && point.Y < headHeight) continue;
                if (!OnScreen(item, item.Box).Contains(point)) continue;
                button = item.ButtonClick != null && OnScreen(item, item.Button).Contains(point);
                return item;
            }
            return null;
        }

        internal void HoverAt(Point point)
        {
            bool button;
            Item next = Hit(point, out button);
            if (next == hover && button == hoverButton) return;
            Item old = hover;
            hover = next; hoverButton = button;
            if (old != null) Invalidate(Rectangle.Inflate(OnScreen(old, old.Box), 2, 2));
            if (next != null) Invalidate(Rectangle.Inflate(OnScreen(next, next.Box), 2, 2));
            if ((next != null && next.Kind == Kind.Chip) || (old != null && old.Kind == Kind.Chip))
            {
                if (next != null && next.Kind == Kind.Chip && !lifts.ContainsKey(next.Text)) lifts[next.Text] = 0;
                if (FxOk) StartFx();
                else { lifts.Clear(); }
            }
            Cursor = next != null && (next.Click != null || button) ? Cursors.Hand : Cursors.Default;
            string tip = next == null ? L.T("당장 이어서 할 일을 한곳에서 볼 때 써요") : button ? next.ButtonTip : next.Tip;
            form.Tip.SetToolTip(this, tip);
        }

        internal bool ClickAt(Point point)
        {
            bool button;
            Item item = Hit(point, out button);
            if (item == null) return false;
            Action act = button ? item.ButtonClick : item.Click;
            if (act == null) return false;
            act();
            return true;
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); HoverAt(e.Location); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); HoverAt(new Point(-1, -1)); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            bool button;
            Item hit = e.Button == MouseButtons.Left ? Hit(e.Location, out button) : null;
            if (hit != null && hit.Kind == Kind.Chip && FxOk) { pressKey = hit.Text; StartFx(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressKey != null) { pressKey = null; if (FxOk) StartFx(); else press = 0; }
            if (e.Button == MouseButtons.Left) ClickAt(e.Location);
        }

        internal void ScrollTop() { smoothTimer.Stop(); smoothRem = 0; scroll = 0; }      // 다시 열 때는 맨 위부터

        internal bool ScrollBy(int delta)
        {
            int next = Math.Max(0, Math.Min(scroll + delta, Math.Max(0, contentHeight - (ClientSize.Height - headHeight))));
            if (next == scroll) return false;
            scroll = next;
            Invalidate();
            return true;
        }

        private void EnsureSmoothWheel()
        {
            if (smoothTimer.Tag != null) return;
            smoothTimer.Tag = this;
            smoothTimer.Tick += delegate
            {
                if (Math.Abs(smoothRem) < 1.5)
                {
                    ScrollBy((int)Math.Round(smoothRem));
                    smoothRem = 0;
                    smoothTimer.Stop();
                    return;
                }
                double move = smoothRem * 0.42;
                if (Math.Abs(move) < 1) move = Math.Sign(smoothRem);
                int dy = (int)Math.Round(move);
                smoothRem -= dy;
                if (!ScrollBy(dy)) { smoothRem = 0; smoothTimer.Stop(); }
            };
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int delta = -e.Delta / 120 * S(48);
            if (SkinFileList.SmoothScrollOn && !Motion.Reduced && !SystemInformation.HighContrast)
            {
                EnsureSmoothWheel();
                if (smoothRem * delta < 0) smoothRem = 0;
                smoothRem = Math.Max(-S(360), Math.Min(S(360), smoothRem + delta));
                if (!smoothTimer.Enabled) smoothTimer.Start();
                return;
            }
            ScrollBy(delta);
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Rebuild(); }

        private static GraphicsPath Round(Rectangle r, int radius) { return RoundedChrome.Path(r, radius); }

        private static void FillRound(Graphics g, Rectangle r, int radius, Color fill, Color edge)
        {
            if (r.Width < 2 || r.Height < 2) return;
            using (var path = Round(r, radius))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (edge != Color.Empty) using (var pen = new Pen(edge)) g.DrawPath(pen, path);
            }
        }

        private void Words(Graphics g, string text, Font font, Rectangle box, Color ink, TextFormatFlags more = TextFormatFlags.Default)
        {
            TextRenderer.DrawText(g, text, font, box, ink, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding |
                TextFormatFlags.PreserveGraphicsClipping | more);
        }

        internal void InvalidateDisks()
        {
            foreach (Item item in items)
                if (item.Kind == Kind.Disk) Invalidate(OnScreen(item, item.Box));
        }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            Paints++;
            if (body == null) return;
            TodayColors c = TodayColors.Current();
            Graphics g = e.Graphics;
            g.Clear(c.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var view = new Rectangle(0, headHeight, ClientSize.Width, Math.Max(0, ClientSize.Height - headHeight));
            g.SetClip(view);
            foreach (Item item in items)
            {
                if (Fixed(item)) continue;
                Rectangle box = OnScreen(item, item.Box);
                if (box.Bottom < view.Top || box.Top > view.Bottom || !e.ClipRectangle.IntersectsWith(box)) continue;
                bool over = item == hover;
                switch (item.Kind)
                {
                    case Kind.Section:
                        Words(g, item.Text, bold, box, c.Heading, TextFormatFlags.VerticalCenter);
                        if (!String.IsNullOrEmpty(item.Right)) Words(g, item.Right, small, box, c.Sub, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                        break;
                    case Kind.Note:
                        TextRenderer.DrawText(g, item.Text, small, box, c.Sub, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
                        break;
                    case Kind.File:
                    case Kind.Arrived:
                    case Kind.Moved:
                    {
                        if (over) FillRound(g, box, S(6), c.Hover, c.Accent);
                        Color back = over ? c.Hover : c.Back;
                        var icon = new Rectangle(box.Left + S(6), box.Top + (box.Height - S(26)) / 2, S(22), S(26));
                        Color tone = c.Kind(item.Kind == Kind.Moved ? "" : item.Extension, back);
                        FillRound(g, icon, S(4), back, tone);
                        string mark = item.Kind == Kind.Moved ? "→" : item.Extension != null && item.Extension.Length > 1 ? item.Extension.Substring(1, 1).ToUpperInvariant() : "·";
                        Words(g, mark, letter, icon, tone, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        int left = icon.Right + S(8);
                        int right = item.ButtonClick != null ? OnScreen(item, item.Button).Left - S(6) : box.Right - S(18);
                        int top = box.Top + (box.Height - bold.Height - small.Height - S(2)) / 2;
                        Words(g, item.Text, bold, new Rectangle(left, top, Math.Max(10, right - left), bold.Height), c.Text);
                        Words(g, item.Sub, small, new Rectangle(left, top + bold.Height + S(2), Math.Max(10, right - left), small.Height), item.Missing ? (over ? c.SubOnHover : c.Low) : over ? c.SubOnHover : c.Sub);
                        if (item.Kind == Kind.Arrived)
                            using (var dot = new SolidBrush(c.Dot)) g.FillEllipse(dot, box.Right - S(14), box.Top + box.Height / 2 - S(4), S(8), S(8));
                        if (item.ButtonClick != null)
                        {
                            Rectangle button = OnScreen(item, item.Button);
                            bool primary = over;
                            FillRound(g, button, S(5), primary ? c.Accent : c.Back, primary ? (hoverButton ? c.Text : c.Accent) : c.Edge);
                            Words(g, item.ButtonText, small, button, primary ? c.OnAccent : c.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        }
                        break;
                    }
                    case Kind.Chip:
                    {
                        // 12/7 올림 2px(0.15초) · 누름(0.08초): 눌린 칸은 올린 만큼 도로 내려가고 살짝 작아짐
                        double up = FxOk ? LiftOf(item.Text) : 0, down = item.Text == pressKey ? press : 0;
                        if (up > 0 || down > 0)
                        {
                            int dy = -(int)Math.Round(S(2) * up * (1 - down));
                            int shrink = (int)Math.Round(S(1) * down);
                            box = new Rectangle(box.X + shrink, box.Y + dy + shrink, box.Width - 2 * shrink, box.Height - 2 * shrink);
                        }
                        FillRound(g, box, box.Height / 2, over ? c.Hover : c.Back, over ? c.Accent : c.Edge);
                        var folder = new Rectangle(box.Left + S(10), box.Top + box.Height / 2 - S(5), S(12), S(10));
                        using (var brush = new SolidBrush(c.Accent))
                        {
                            g.FillRectangle(brush, folder.Left, folder.Top - S(2), S(5), S(3));
                            g.FillRectangle(brush, folder);
                        }
                        Words(g, item.Text, small, new Rectangle(folder.Right + S(5), box.Top, box.Right - folder.Right - S(11), box.Height), c.Text, TextFormatFlags.VerticalCenter);
                        break;
                    }
                    case Kind.Disk:
                    {
                        if (over) FillRound(g, box, S(6), c.Hover, Color.Empty);
                        int letterWidth = TextRenderer.MeasureText("W:", bold).Width + S(2);
                        int rightWidth = Math.Min(box.Width / 2, Math.Max(S(96), TextRenderer.MeasureText(item.Right, small).Width + S(4)));
                        Words(g, item.Text, bold, new Rectangle(box.Left + S(6), box.Top, letterWidth, box.Height), c.Text, TextFormatFlags.VerticalCenter);
                        var label = new Rectangle(box.Right - rightWidth - S(6), box.Top, rightWidth, box.Height);
                        double arrive = item.Disk.State == 1 ? ArrivalOf(item.Disk.Root) : 1;
                        string rightText = arrive >= 1 ? item.Right : L.F("{0}{1} 남음", item.Disk.Low ? L.T("부족 · ") : "", DiskRow.SizeText((long)(item.Disk.Free * arrive)));
                        Words(g, rightText, small, label, item.Disk.Low ? c.Low : over ? c.SubOnHover : c.Sub, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                        if (item.Disk.State == 1)
                        {
                            var track = new Rectangle(box.Left + S(8) + letterWidth, box.Top + box.Height / 2 - S(over ? 6 : 4), Math.Max(S(20), label.Left - box.Left - S(16) - letterWidth), S(over ? 12 : 8));
                            FillRound(g, track, track.Height / 2, c.Track, c.Edge);
                            paintedArrive[item.Disk.Root] = arrive; paintedBar[item.Disk.Root] = item.Disk.Used * Fill * arrive;
                            int filled = (int)Math.Round(track.Width * item.Disk.Used * Fill * arrive);
                            if (filled > 0) FillRound(g, new Rectangle(track.Left, track.Top, Math.Max(track.Height, filled), track.Height), track.Height / 2, item.Disk.Low ? c.BarLow : c.BarOk, Color.Empty);
                        }
                        break;
                    }
                }
            }
            g.ResetClip();
            // 머리글
            string head = L.T("▦ 오늘 판");
            int headWidth = TextRenderer.MeasureText(head, title, Size.Empty, TextFormatFlags.NoPadding).Width;
            Words(g, head, title, new Rectangle(S(14), 0, headWidth + S(4), headHeight), c.Heading, TextFormatFlags.VerticalCenter);
            Item close = items.LastOrDefault(i => i.Kind == Kind.Close);
            if (close != null)
            {
                string keys = form.TodayKeyHint;
                Item trash = TrashItem;
                int keysRight = trash != null ? trash.Box.Left : close.Box.Left;
                Words(g, keys, small, new Rectangle(S(24) + headWidth, 0, Math.Max(0, keysRight - S(28) - headWidth), headHeight), c.Sub, TextFormatFlags.VerticalCenter);
                if (trash != null) DrawTrash(g, c, trash);
                if (close == hover) FillRound(g, close.Box, S(5), c.Hover, c.Accent);
                Words(g, close.Text, body, close.Box, c.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            using (var pen = new Pen(c.Line)) g.DrawLine(pen, 0, headHeight - 1, ClientSize.Width, headHeight - 1);
            using (var pen = new Pen(c.Edge)) g.DrawLine(pen, 0, 0, 0, ClientSize.Height);
            PaintEnd(g, c, view);
        }

        private void DrawTrash(Graphics g, TodayColors c, Item trash)
        {
            bool over = trash == hover, hot = trashHot;
            Rectangle box = trash.Box;
            FillRound(g, box, box.Height / 2, hot ? c.Accent : over ? c.Hover : c.Back, hot || over ? c.Accent : c.Edge);
            Color ink = hot ? c.OnAccent : c.Text;
            int s = S(14), x = box.Left + S(9), y = box.Top + (box.Height - s) / 2;
            using (var pen = new Pen(ink, Math.Max(1f, unit * 1.3f)))
            {
                g.DrawLine(pen, x, y + S(3), x + s, y + S(3));                                   // 뚜껑
                g.DrawLine(pen, x + S(5), y + S(1), x + s - S(5), y + S(1));                     // 손잡이
                g.DrawLines(pen, new[] { new Point(x + S(2), y + S(4)), new Point(x + S(3), y + s), new Point(x + s - S(3), y + s), new Point(x + s - S(2), y + S(4)) });
                g.DrawLine(pen, x + s / 2, y + S(6), x + s / 2, y + s - S(2));
            }
            Words(g, trash.Text, small, new Rectangle(x + s + S(6), box.Top, Math.Max(0, box.Right - x - s - S(10)), box.Height), ink, TextFormatFlags.VerticalCenter);
        }

        private void PaintEnd(Graphics g, TodayColors c, Rectangle view)
        {
            // 내용이 넘치면 가는 위치 표시
            if (contentHeight > view.Height && view.Height > 0)
            {
                int size = Math.Max(S(24), view.Height * view.Height / contentHeight);
                int at = view.Top + (view.Height - size) * scroll / Math.Max(1, contentHeight - view.Height);
                FillRound(g, new Rectangle(ClientSize.Width - S(6), at, S(4), size), S(2), c.Edge, Color.Empty);
            }
        }
    }

    // 창 쪽: 열고 닫기·미끄러짐·내용 모으기
    public partial class MainForm
    {
        internal const int SlideMs = 250, FillMs = 400;   // 12/7: 막대·숫자 차오름 0.6초 → 0.4초(모션 적용표)
        // 옛 설정 값(todayKey): 0 = F12 · 1 = Ctrl+Shift+O · 2 = 없음. 그 밖의 키는 keys.today 에 저장되고 여기선 0.
        internal int TodayKeyChoice { get { Keys k = Shortcuts.Of(Shortcuts.Today); return k == TodayKeys(1) ? 1 : k == Keys.None ? 2 : 0; } }
        internal bool TodayEffectsOff;
        private TodayPanel today;
        private bool todayShown;                     // 열려 있거나 열리는 중
        private Timer todayAnimation, todaySettle, todayExpiry;
        private readonly Stopwatch todayClock = new Stopwatch();
        private bool todayClosing;
        private FolderWatch todayWatch;
        private string todayWatched = "";
        private ToolStripButton todayButton;
        internal int TodayTicks;                     // 점검용: 패널 타이머가 깨어난 횟수
        private string[] todayRoots = new string[0];

        internal TodayPanel TestToday { get { return today; } }
        internal bool TodayOpen { get { return todayShown; } }
        internal bool TodayAnimating { get { return todayAnimation != null && todayAnimation.Enabled; } }
        // 오늘 판 열림·닫힘도 공통 규칙(Fx.Allowed = 메뉴 애니메이션 · 0x1042 · 고대비 · 끄기 스위치)을 그대로 따른다
        internal bool TodayInstant { get { return TodayEffectsOff || !Fx.Allowed || Fx.Off || Motion.Reduced || SystemInformation.HighContrast; } }
        // 점검용: 지금 켜져 있는 패널 타이머(움직임 · 모아서 다시 읽기 · 30분 지남 알람)
        internal int TodayLiveTimers(out int animation)
        {
            animation = TodayAnimating ? 1 : 0;
            return animation + (todaySettle != null && todaySettle.Enabled ? 1 : 0) + (todayExpiry != null && todayExpiry.Enabled ? 1 : 0);
        }
        internal int TodayWatcherCount { get { return todayWatch == null ? 0 : todayWatch.Count; } }

        internal string TodayKeyHint { get { string k = Shortcuts.Text(Shortcuts.Today); return k.Length == 0 ? "" : L.F("{0}로 열고 닫기", k); } }
        internal string TodayKeyTail { get { string k = Shortcuts.Text(Shortcuts.Today); return k.Length == 0 ? "" : " (" + k + ")"; } }
        internal List<string[]> TodayFavorites { get { return favorites; } }

        internal static Keys TodayKeys(int choice)
        {
            return choice == 0 ? Keys.F12 : choice == 1 ? Keys.Control | Keys.Shift | Keys.O : Keys.None;
        }

        internal bool IsTodayKey(Keys pressed) { return Shortcuts.Is(pressed, Shortcuts.Today); }

        internal string SetTodayKey(int choice)
        {
            string reason = Shortcuts.Set(Shortcuts.Today, TodayKeys(choice < 0 || choice > 2 ? 0 : choice));
            ShortcutsChanged();
            return reason;     // null = 바뀜 · 글 = 못 바꾼 까닭
        }

        internal const string TodayKeyHelp = "기능 키를 손에 편하게 바꿀 때 써요. 아래 단추 → [바꾸기] → 새 키 누르기.";
        internal string TodayKeyWarning;   // 설정 창 '기본값으로 되돌리기'가 키를 못 되돌린 까닭
        internal void RestoreTodayKey()
        {
            string reason = SetTodayKey(0);
            TodayKeyWarning = reason == null ? null : L.F("⚠ 오늘 판 키는 F12로 못 되돌렸어요: {0}. 아래 단추에서 바꿔 주세요.", reason);
        }

        // F5·F6 설정이 켜져 있으면 파일을 고른 채 F5는 옆 칸 복사라서, 메뉴 표시에 조건을 적는다.
        internal string RefreshKeyText { get { return "F5"; } }

        // 메뉴 오른쪽 단축키 글(바꾸면 같이 바뀜)
        private readonly List<KeyValuePair<ToolStripMenuItem, string>> shortcutItems = new List<KeyValuePair<ToolStripMenuItem, string>>();
        private ToolStripButton searchButton;

        private ToolStripMenuItem ShortcutItem(string text, string id, EventHandler click)
        {
            var item = new ToolStripMenuItem(text, null, click) { ShortcutKeyDisplayString = Shortcuts.Text(id) };
            shortcutItems.Add(new KeyValuePair<ToolStripMenuItem, string>(item, id));
            return item;
        }

        private static string ShortcutLabel(string id) { string k = Shortcuts.Text(id); return k.Length > 0 ? k : L.T("단축키 없음"); }

        // 단축키를 바꾸거나 설정을 읽은 뒤: 메뉴·툴팁·윗줄 버튼·오늘 판 표시를 새로 적는다.
        internal void ShortcutsChanged()
        {
            foreach (var pair in shortcutItems) { pair.Key.ShortcutKeyDisplayString = Shortcuts.Text(pair.Value); HelpTable.Retip(pair.Key); }
            if (searchButton != null) { HelpTable.Retip(searchButton); searchButton.AccessibleName = searchButton.ToolTipText; }
            SyncTodayButton();
            if (today != null && todayShown) today.Rebuild();
        }

        private void SyncTodayButton()
        {
            if (todayButton == null) return;
            HelpEntry entry = HelpTable.Find(L.T("오늘 판"));
            todayButton.ToolTipText = entry == null ? L.T("오늘 판") : entry.Tip;
            todayButton.AccessibleName = todayButton.ToolTipText;
            todayButton.Text = L.T("오늘 판") + TodayKeyTail;                     // 버튼 옆에 지금 단축키
            todayButton.Checked = todayShown;
        }

        internal void ToggleToday() { if (todayShown) CloseToday(); else OpenToday(); }

        private int TodayWidth
        {
            get
            {
                float scale;
                using (var g = CreateGraphics()) scale = g.DpiX / 96f * Math.Max(1f, ExplorerTheme.Zoom);
                return Math.Max(240, Math.Min((int)(340 * scale), ClientSize.Width * 45 / 100));
            }
        }

        private void CreateToday()
        {
            today = new TodayPanel(this) { Visible = false };
            Controls.Add(today);
            RecentOpened.Changed += TodayOpenedChanged;
            RecentDownload.Changed += TodayDownloadsChanged;
            Activated += delegate { if (todayShown) RefreshToday(); };
            Resize += delegate { if (todayShown && !TodayAnimating && today.Dock == DockStyle.Right) today.Width = TodayWidth; };
        }

        // 창 닫기(FormClosed)와 직접 Dispose 가 같은 정리를 한 번만 한다: 감시·타이머·팝업·정적 구독.
        private bool extrasReleased;
        internal bool TestExtrasReleased { get { return extrasReleased; } }

        private void ReleaseExtras()
        {
            if (extrasReleased) return;
            extrasReleased = true;
            DisposeToday();
            ReleaseMoved();
            ReleaseFx();
            if (reopenPopup != null) { reopenPopup.Dispose(); reopenPopup = null; }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            ReleaseExtras();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseExtras();
            base.Dispose(disposing);
        }

        private void DisposeToday()
        {
            RecentOpened.Changed -= TodayOpenedChanged;
            RecentDownload.Changed -= TodayDownloadsChanged;
            StopTodayWatching();
            if (todayWatch != null) todayWatch.Dispose();
            if (todayAnimation != null) { todayAnimation.Dispose(); todayAnimation = null; }
            if (todaySettle != null) { todaySettle.Dispose(); todaySettle = null; }
            if (todayExpiry != null) { todayExpiry.Dispose(); todayExpiry = null; }
            todayShown = false;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessage")] private static extern IntPtr TodayRedrawMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "RedrawWindow")] private static extern bool TodayRedraw(IntPtr h, IntPtr rect, IntPtr region, uint flags);

#if KANKAN_TESTS
        internal static double LastQuietLayoutMs, LastQuietDrawMs;
#endif
        // 칸 너비를 바꾸는 동안에는 칸 영역 그리기를 잠깐 끄고, 다 바뀐 뒤 한 번만 그린다.
        // (켜 둔 채면 목록마다 배치 도중에 몇 번씩 다시 그려서 버벅이고 깜빡였다 · 12/3)
        private void ResizeContentQuietly(Action change)
        {
            if (!content.IsHandleCreated || !content.Visible) { change(); return; }
            TodayRedrawMessage(content.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);          // WM_SETREDRAW 끔
#if KANKAN_TESTS
            var watch = System.Diagnostics.Stopwatch.StartNew();
#endif
            try { change(); }
            finally
            {
#if KANKAN_TESTS
                LastQuietLayoutMs = watch.Elapsed.TotalMilliseconds; watch.Restart();
#endif
                TodayRedrawMessage(content.Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
                TodayRedraw(content.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0400);   // 다시 그릴 것만 표시: 목록마다 따로 그려 한 번에 오래 안 막힘
#if KANKAN_TESTS
                LastQuietDrawMs = watch.Elapsed.TotalMilliseconds;
#endif
            }
        }

        // 화면에 붙은 모양: 내용(칸들) 옆 오른쪽. 윗줄과 아래 상태 줄은 그대로.
        private void DockToday()
        {
            ResizeContentQuietly(() =>
            {
                SuspendLayout();
                RemoveTodayHolder();                                // 닫다가 다시 연 경우: 자리와 맞바꿔 칸은 안 흔들림
                today.Dock = DockStyle.Right;
                today.Width = TodayWidth;
                Controls.SetChildIndex(today, Controls.GetChildIndex(content) > Controls.GetChildIndex(today) ? Controls.GetChildIndex(content) : Controls.GetChildIndex(content) + 1);
                ResumeLayout(true);
            });
        }

        // 닫는 동안 판이 있던 자리를 지키는 빈 판. 칸 다시 배치(0.1초쯤)를 움직임이 끝난 뒤로 미뤄, 누르면 바로 빠져나가게 한다.
        private Panel todayHolder;

        private void HoldTodayPlace(Rectangle docked)
        {
            SuspendLayout();
            RemoveTodayHolder();
            todayHolder = new Panel { Width = docked.Width, Dock = DockStyle.Right, BackColor = ExplorerTheme.Surface };
            Controls.Add(todayHolder);
            Controls.SetChildIndex(todayHolder, Controls.GetChildIndex(today));
            today.Dock = DockStyle.None;
            today.Bounds = docked;
            ResumeLayout(true);
        }

        private void RemoveTodayHolder()
        {
            if (todayHolder == null) return;
            Panel holder = todayHolder;
            todayHolder = null;
            Controls.Remove(holder);
            holder.Dispose();
        }

        // 미끄러지는 동안은 칸 위에 겹쳐 띄운다(프레임마다 칸을 다시 짜지 않게). offset = 오른쪽 밖으로 나간 정도
        private void FloatToday(Rectangle area, int width, int offset)
        {
            today.Bounds = new Rectangle(area.Right - width + offset, area.Top, width, area.Height);
        }

        private Rectangle todayArea;

        internal void OpenToday()
        {
            if (todayShown) return;
            if (today == null) CreateToday();
            todayShown = true; todayClosing = false;
            StopTodayAnimation();
            today.ScrollTop();
            int width = TodayWidth;
            today.Dock = DockStyle.None;
            todayArea = todayHolder == null ? content.Bounds : Rectangle.Union(content.Bounds, todayHolder.Bounds);
            bool instant = TodayInstant;
            today.Fill = instant ? 1 : 0;
            FloatToday(todayArea, width, instant ? 0 : width);
            today.Visible = true;
            today.BringToFront();
            SyncTodayButton();
            RefreshToday();
            if (instant) { DockToday(); today.Rebuild(); return; }
            StartTodayAnimation();
        }

        internal void CloseToday()
        {
            if (!todayShown || today == null) return;
            todayShown = false;
            StopTodayWatching();
            if (todayExpiry != null) todayExpiry.Stop();
            if (todaySettle != null) todaySettle.Stop();
            StopTodayAnimation();
            SyncTodayButton();
            if (TodayInstant) { ResizeContentQuietly(() => { today.Visible = false; today.Dock = DockStyle.None; RemoveTodayHolder(); PerformLayout(); }); return; }
            Rectangle docked = today.Bounds;
            if (today.Dock == DockStyle.Right) { HoldTodayPlace(docked); todayArea = docked; }   // 붙어 있었으면 칸은 그대로 두고 먼저 빠져나감
            else todayArea = todayHolder == null ? content.Bounds : Rectangle.Union(content.Bounds, todayHolder.Bounds);
            FloatToday(todayArea, docked.Width, 0);
            today.BringToFront();
            todayClosing = true;
            StartTodayAnimation();
        }

        private void StartTodayAnimation()
        {
            if (todayAnimation == null) { todayAnimation = new Timer { Interval = 15 }; todayAnimation.Tick += delegate { TodayFrame(todayClock.Elapsed.TotalMilliseconds); }; }
            todayClock.Reset(); todayClock.Start();
            todayAnimation.Start();
        }

        private void StopTodayAnimation()
        {
            if (todayAnimation != null) todayAnimation.Stop();
            todayClock.Stop();
        }

        private static double EaseOut(double t) { t = Math.Max(0, Math.Min(1, t)); return 1 - Math.Pow(1 - t, 3); }

        internal void TodayFrame(double ms)
        {
            TodayTicks++;
            // 움직이는 도중 움직임 줄이기·Windows 애니메이션 끄기·고대비로 바뀌었거나 창이 숨겨/최소화됐으면 이 틱에서 바로 마지막 상태로 끝낸다
            Fx.Recheck();
            if (TodayInstant || Fx.Hidden(this)) ms = double.MaxValue;
            int width = today.Width;
            if (todayClosing)
            {
                if (ms >= SlideMs)
                {
                    StopTodayAnimation(); todayClosing = false; today.Visible = false;
                    if (todayHolder != null) ResizeContentQuietly(() => { RemoveTodayHolder(); PerformLayout(); });   // 다 나간 뒤 한 번만 칸을 넓힌다
                    return;
                }
                FloatToday(todayArea, width, (int)(width * EaseOut(ms / SlideMs)));
                today.Update();
                return;
            }
            if (ms < SlideMs) { FloatToday(todayArea, width, (int)(width * (1 - EaseOut(ms / SlideMs)))); today.Update(); return; }
            bool docking = today.Dock != DockStyle.Right;
            if (docking)                                            // 다 나온 뒤 한 번만 칸을 줄인다
            {
                bool running = todayClock.IsRunning;
                todayClock.Stop(); DockToday(); if (running) todayClock.Start();   // 칸 배치에 걸린 시간은 막대 움직임에서 뺀다(중간이 건너뛰지 않게)
            }
            today.Fill = Fx.Ease((ms - SlideMs) / FillMs);
            if (docking) today.Invalidate(); else today.InvalidateDisks();   // 차오르는 건 디스크 막대뿐
            if (ms >= SlideMs + FillMs) { today.Fill = 1; StopTodayAnimation(); }
        }

        // PreFilterMessage 에서 부른다: 바꿀 수 있는 단축키 전부(KanKanKeys.cs)
        internal bool HandleExtraKey(Keys pressed)
        {
            if (IsTodayKey(pressed)) { ToggleToday(); return true; }
            if (Shortcuts.Is(pressed, Shortcuts.Reopen)) { ShowReopenPopup(); return true; }
            if (Shortcuts.Is(pressed, Shortcuts.Font)) { ShowFontPreview(null); return true; }
            if (Shortcuts.Is(pressed, Shortcuts.Compare)) { ToggleCompare(); return true; }
            if (Shortcuts.Is(pressed, Shortcuts.Search)) { ShowPcSearch(); return true; }
            if (Shortcuts.Is(pressed, Shortcuts.CopyPath)) { CopyPath(); return true; }
            if (Shortcuts.Is(pressed, Shortcuts.Invert)) { return Active.Current.InvertSelection(); }
            if (Shortcuts.Is(pressed, Shortcuts.Swap) && !Native.FocusIsEdit()) { SwapFolder(); return true; }
            if (Shortcuts.Is(pressed, Shortcuts.ReopenTab) && ReopenTabs) { Active.ReopenClosed(); return true; }
            return false;
        }

        // 열어 둔 폴더가 바뀌면 받은 파일 목록도 다시 본다.
        internal void TodayFoldersMaybeChanged()
        {
            if (todayShown && today != null && String.Join("|", RecentArrivals.Folders(OpenPaneFolders()).ToArray()) != todayWatched) RefreshToday();
        }

        private void TodayOpenedChanged() { OnUi(RefreshToday); }
        private void TodayDownloadsChanged() { OnUi(RefreshToday); }

        private void OnUi(Action act)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) act(); }); }
            catch (InvalidOperationException) { }
        }

        private List<string> OpenPaneFolders()
        {
            var list = new List<string>();
            for (int i = 0; i < PaneCount; i++)
            {
                BrowserHost h = panes[i].Current;
                if (h != null) list.Add(h.ParsingName);
            }
            return list;
        }

        // 패널 내용을 다시 모은다. 기록 읽기·드라이브 목록까지 모두 뒤에서 — 화면은 알던 내용으로 바로 그린다.
        internal void RefreshToday()
        {
            if (!todayShown || today == null) return;
            if (!RecentOpened.Enabled) today.Opened = new List<OpenedFile>();
            today.Disks = DiskScan.Snapshot(todayRoots);
            today.Rebuild();
            List<string> folders = RecentArrivals.Folders(OpenPaneFolders());
            WatchToday(folders);
            ReadTodayOpened();
            ReadTodayDisks();
            ScanArrivals(folders);
        }

        // 연 파일 기록 읽기는 한 번에 하나만(도는 중에 또 부르면 끝난 뒤 한 번 더). 파일이 아직 있는지는 그다음에 따로.
        private bool openedRunning, openedAgain;

        private void ReadTodayOpened()
        {
            if (openedRunning) { openedAgain = true; return; }
            openedRunning = true; openedAgain = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<OpenedFile> opened = null;
                try { opened = RecentOpened.List(); }
                catch (Exception ex) { Program.Log("오늘 판 읽기: " + ex.Message); }
                OpenedFile[] read = opened == null ? new OpenedFile[0] : opened.ToArray();
                OnUi(() =>
                {
                    openedRunning = false;
                    if (opened != null && today != null)
                    {
                        if (!RecentOpened.Enabled) opened.Clear();
                        foreach (OpenedFile f in opened)   // 이미 확인한 '있음/없음'은 이어받아 깜빡이지 않게
                        {
                            OpenedFile old = today.Opened.FirstOrDefault(o => String.Equals(o.Path, f.Path, StringComparison.OrdinalIgnoreCase));
                            if (old != null) f.Exists = old.Exists;
                        }
                        today.Opened = opened;
                        today.OpenedRead = true;
                        if (todayShown) today.Rebuild();
                    }
                    if (openedAgain && todayShown) ReadTodayOpened();
                });
                try
                {
                    // 화면에 넘긴 뒤 확인한다(드라이브가 답이 없어도 다음 읽기는 안 막힘)
                    var found = read.Select(f => new { File = f, There = RecentOpened.Exists(f.Path) }).ToList();
                    OnUi(() =>
                    {
                        foreach (var x in found) x.File.Exists = x.There;
                        if (todayShown && today != null && today.Opened == opened) today.Rebuild();
                    });
                }
                catch (Exception ex) { Program.Log("오늘 판 읽기: " + ex.Message); }
            });
        }

        private bool rootsRunning;

        private void ReadTodayDisks()
        {
            if (rootsRunning) return;
            rootsRunning = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string[] roots = null;
                try { roots = DiskScan.Refresh(() => OnUi(UpdateTodayDisks)); }
                catch (Exception ex) { Program.Log("오늘 판 드라이브: " + ex.Message); }
                OnUi(() => { rootsRunning = false; if (roots != null) { todayRoots = roots; UpdateTodayDisks(); } });
            });
        }

        // 받은 파일 조회는 한 번에 하나만. 도는 중에 또 부르면 끝난 뒤 최신 폴더로 한 번 더(작업이 쌓이지 않게).
        private bool arrivalsRunning, arrivalsAgain;
        private List<string> arrivalsWanted;
        internal static int ArrivalFolderMs = 2000;   // 폴더 하나가 이보다 늦으면 그 폴더만 빼고 보여 줌
        internal int TodayArrivalScans;               // 점검용: 실제로 시작한 조회 수

        private int arrivalRound;    // 조회 세대: 지난 조회의 늦은 결과는 버림(새 조회가 같은 작업을 이어 기다림)
        private readonly Dictionary<string, List<Arrival>> arrivalLate = new Dictionary<string, List<Arrival>>(StringComparer.OrdinalIgnoreCase);

        private void ScanArrivals(List<string> folders)
        {
            arrivalsWanted = folders;
            if (arrivalsRunning) { arrivalsAgain = true; return; }
            arrivalsRunning = true; arrivalsAgain = false;
            TodayArrivalScans++;
            int round = ++arrivalRound;
            arrivalLate.Clear();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Arrival> arrivals = null;
                var pending = new List<string>();
                try { arrivals = RecentArrivals.ScanEach(folders, ArrivalFolderMs, pending, (folder, found) => OnUi(() => LateArrivals(round, folder, found))); }
                catch (Exception ex) { Program.Log("오늘 판 받은 파일: " + ex.Message); }
                OnUi(() =>
                {
                    arrivalsRunning = false;
                    if (!todayShown || today == null) return;
                    if (arrivals != null)
                    {
                        // 아직 읽는 중인 폴더는 알던 줄을 그대로 두고, 그새 늦게 도착한 폴더는 그 결과로 바꿈
                        arrivals.AddRange(today.Arrivals.Where(a => a.Until > DateTime.UtcNow && pending.Any(p => !arrivalLate.ContainsKey(p) && RecentArrivals.IsIn(a, p))));
                        arrivals.RemoveAll(a => arrivalLate.Keys.Any(p => RecentArrivals.IsIn(a, p)));   // 다시 읽은 폴더는 새 결과만
                        arrivals.AddRange(arrivalLate.Values.SelectMany(x => x));
                        ShowArrivals(arrivals);
                    }
                    if (arrivalsAgain) { arrivalsAgain = false; ScanArrivals(arrivalsWanted); }
                });
            });
        }

        // 시간 한도를 넘긴 폴더의 결과가 뒤늦게 옴 → 지금 조회에 끼워 넣음(다시 읽지는 않음)
        private void LateArrivals(int round, string folder, List<Arrival> found)
        {
            if (round != arrivalRound) return;
            arrivalLate[folder] = found;
            if (arrivalsRunning || !todayShown || today == null) return;   // 본 결과가 아직이면 거기서 합침
            ShowArrivals(today.Arrivals.Where(a => !RecentArrivals.IsIn(a, folder)).Concat(found).ToList());
        }

        private void ShowArrivals(List<Arrival> arrivals)
        {
            today.Arrivals = arrivals.OrderByDescending(a => a.Created).ToList();
            today.ArrivalsKnown = true;
            today.Rebuild();
            ArmTodayExpiry(today.Arrivals);
        }

        private void UpdateTodayDisks()
        {
            if (!todayShown || today == null) return;
            today.Disks = DiskScan.Snapshot(todayRoots);
            today.Rebuild();
        }

        // 가장 먼저 30분이 지나는 때 한 번만 깨어나 그 줄을 지운다.
        private void ArmTodayExpiry(List<Arrival> arrivals)
        {
            if (todayExpiry != null) todayExpiry.Stop();
            if (arrivals.Count == 0) return;
            if (todayExpiry == null) { todayExpiry = new Timer(); todayExpiry.Tick += delegate { TodayTicks++; todayExpiry.Stop(); RefreshToday(); }; }
            todayExpiry.Interval = (int)Math.Max(500, Math.Min(31 * 60000, (arrivals.Min(a => a.Until) - DateTime.UtcNow).TotalMilliseconds + 300));
            todayExpiry.Start();
        }

        // 폴더에 파일이 생기거나 이름·내용이 바뀌면 Windows 가 알려 준다(기다리는 동안 CPU 0). C: 와 다른 고정 디스크만.
        private void WatchToday(List<string> folders)
        {
            string key = String.Join("|", folders.ToArray());
            if (key == todayWatched) return;
            todayWatched = key;
            if (todayWatch == null) todayWatch = new FolderWatch(() => OnUi(SettleToday));
            todayWatch.Want(folders.Where(f => SlowGuard.IsSystemPath(f) || PreviewPanel.DriveProbe.Peek(SlowGuard.RootOf(f)) == 1));
        }

        private void StopTodayWatching()
        {
            if (todayWatch != null) todayWatch.Want(new string[0]);
            todayWatched = "";
        }

        // 알림이 몰려오면 잠깐 모았다가 한 번만 다시 읽는다(한 번 돌고 꺼지는 타이머).
        private void SettleToday()
        {
            if (!todayShown) return;
            if (todaySettle == null) { todaySettle = new Timer { Interval = 700 }; todaySettle.Tick += delegate { TodayTicks++; todaySettle.Stop(); RefreshToday(); }; }
            todaySettle.Stop();
            todaySettle.Start();
        }

        internal static Action<Form, string> TodayMessage = (owner, text) => MessageBox.Show(owner, text, L.T("칸칸 탐색기"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        internal static int ReopenCheckMs = 2000;   // 파일 확인을 이보다 오래 기다리지 않음(USB·네트워크가 답이 없을 때)
        private int reopenTicket, goTicket;

        private static string NameOnly(string path) { try { return Path.GetFileName(path); } catch (ArgumentException) { return path; } }

        // 다시 열기: 허용 종류 + 기록 때와 같은 파일일 때만 연다. 확인은 뒤에서, 화면은 바로 '확인 중'.
        internal void ReopenFile(OpenedFile f)
        {
            if (f == null) return;
            if (!f.CanReopen)
            {
                string why = !RecentOpened.Allowed(f.Path) ? L.T("바로 열지 않는 종류(실행·바로가기·스크립트 등)라")
                    : RecentOpened.IsShare(f.Path) ? L.T("네트워크에 있는 파일이라")
                    : f.Stamp == null ? L.T("예전 방식 기록이라") : L.T("파일 번호를 확인할 수 없는 곳이라");
                GoToFile(f.Path, L.F("  {0} 있는 곳만 보여 줘요: {1}", why, NameOnly(f.Path)));
                return;
            }
            int ticket = ++reopenTicket;
            status.Text = L.F("  확인 중이에요: {0}", NameOnly(f.Path));
            RecentOpened.Reopen(f, IsHandleCreated ? Handle : IntPtr.Zero, ReopenCheckMs, () => ticket == reopenTicket && !IsDisposed, verdict => OnUi(() =>
            {
                if (ticket != reopenTicket) return;
                switch (verdict)
                {
                    case RecentOpened.Verdict.Same:
                        status.Text = L.F("  다시 열었어요: {0}", NameOnly(f.Path));
                        break;
                    case RecentOpened.Verdict.Cancelled:
                        status.Text = L.F("  열기를 취소했어요: {0}", NameOnly(f.Path));
                        break;
                    case RecentOpened.Verdict.NotLocal:
                        GoToFile(f.Path, L.F("  네트워크·USB·ReFS·FAT·온라인 전용 파일은 바로 열지 않아요(이 PC의 NTFS 디스크만). 있는 곳을 골라 두었어요: {0}", NameOnly(f.Path)));
                        break;
                    case RecentOpened.Verdict.Missing:
                        status.Text = "";
                        TodayMessage(this, L.F("그 파일이 지금은 없어요.\n옮겼거나 지웠거나 이름을 바꾼 것 같아요.\n\n{0}\n\n목록에서는 뺄게요.", f.Path));
                        RecentOpened.Remove(f.Path);
                        break;
                    case RecentOpened.Verdict.Changed:
                        TodayMessage(this, L.F("기록한 뒤로 이 파일이 바뀌었어요(고쳐 저장했거나, 같은 이름의 다른 파일이에요).\n안전을 위해 바로 열지 않고 있는 곳을 보여 드릴게요.\n거기서 열면 새로 기록돼요.\n\n{0}", f.Path));
                        GoToFile(f.Path, L.F("  바뀐 파일이라 바로 열지 않았어요. 있는 곳을 골라 두었어요: {0}", NameOnly(f.Path)));
                        break;
                    case RecentOpened.Verdict.NotPinned:
                        TodayMessage(this, L.F("지금은 이 파일을 안전하게 붙잡아 확인할 수 없어요(다른 프로그램이 쓰는 중이거나, 연결 폴더를 거치는 경로예요).\n안전을 위해 바로 열지 않고 있는 곳을 보여 드릴게요.\n\n{0}", f.Path));
                        GoToFile(f.Path, L.F("  바로 열지 않았어요. 있는 곳을 골라 두었어요: {0}", NameOnly(f.Path)));
                        break;
                    case RecentOpened.Verdict.NotLaunched:
                        TodayMessage(this, L.F("Windows가 이 파일을 열지 못했어요(연결 프로그램이 없거나 깨졌을 수 있어요).\n있는 곳을 보여 드릴게요. 거기서 열면 연결 프로그램을 고를 수 있어요.\n\n{0}", f.Path));
                        GoToFile(f.Path, L.F("  열지 못했어요. 있는 곳을 골라 두었어요: {0}", NameOnly(f.Path)));
                        break;
                    default:
                        status.Text = "";
                        TodayMessage(this, L.F("지금은 그 파일을 확인하지 못했어요(USB·네트워크가 답이 없어요).\n안전을 위해 열지 않았어요. 잠시 뒤 다시 해 보세요.\n\n{0}", f.Path));
                        break;
                }
            }));
        }

        internal void GoToFile(string path, string note = null)
        {
            string folder;
            try { folder = Path.GetDirectoryName(path); } catch (ArgumentException) { return; }
            if (String.IsNullOrEmpty(folder)) return;
            int ticket = ++goTicket;
            status.Text = L.F("  확인 중이에요: {0}", NameOnly(path));
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool? there = RecentOpened.Timed<bool?>(() => File.Exists(path), 1000, null);
                OnUi(() =>
                {
                    if (ticket != goTicket) return;
                    if (there == false)
                    {
                        status.Text = "";
                        TodayMessage(this, L.F("그 파일이 지금은 없어요.\n옮겼거나 지웠거나 이름을 바꾼 것 같아요.\n\n{0}", path));
                        RefreshToday();
                        return;
                    }
                    if (there == null)
                    {   // 답이 늦은 경로를 화면(목록·Windows 보기)에 넘기면 칸칸이 멈출 수 있어 안내만
                        status.Text = "";
                        TodayMessage(this, L.F("지금은 그 파일이 있는 곳을 확인하지 못했어요(USB·네트워크가 답이 없어요).\n잠시 뒤 다시 해 보세요.\n\n{0}", path));
                        return;
                    }
                    RevealFiles(folder, new[] { path });
                    status.Text = note ?? L.F("  파일이 있는 곳을 열고 골라 두었어요: {0}", NameOnly(path));
                });
            });
        }

        internal void OpenTodayFavorite(string path) { OpenPlace(path); }

        // '방금 연 파일 다시 열기' 목록: 메뉴와 단축키가 같이 쓴다.
        internal void FillReopenMenu(ToolStripItemCollection items)
        {
            items.Clear();
            if (!RecentOpened.Enabled)
            {
                items.Add(new ToolStripMenuItem(RecentOpened.LastEraseFailed ? L.T("(기록을 껐지만 기록 파일을 다 지우지 못했어요 · 칸칸을 다시 켠 뒤 설정에서 지우기)") : L.T("(기록을 꺼 두었어요 · 설정의 파일 작업)")) { Enabled = false });
                if (RecentOpened.LastEraseFailed) items.Add(new ToolStripMenuItem(L.F("이유: {0}", RecentOpened.LastEraseError.Replace("&", "&&"))) { Enabled = false });
                return;
            }
            List<OpenedFile> list = RecentOpened.List();
            if (RecentOpened.LastEraseFailed)
            {
                items.Add(new ToolStripMenuItem(L.T("⚠ 지난번에 기록 파일을 다 지우지 못했어요")) { Enabled = false });
                items.Add(new ToolStripMenuItem(L.F("이유: {0}", RecentOpened.LastEraseError.Replace("&", "&&"))) { Enabled = false });
            }
            if (list.Count == 0) { items.Add(new ToolStripMenuItem(L.T("(칸칸에서 연 파일이 아직 없어요)")) { Enabled = false }); return; }
            int n = 0;
            foreach (OpenedFile file in list)
            {
                OpenedFile f = file;
                string caption = (++n < 10 ? "&" + n + "  " : "") + NameOnly(f.Path).Replace("&", "&&") + (f.CanReopen ? "" : L.T("  (위치만)"));
                var item = new ToolStripMenuItem(caption, null, delegate { ReopenFile(f); });
                item.ShortcutKeyDisplayString = TodayPanel.WhenText(f.When, DateTime.Now);
                item.ToolTipText = f.Path + (f.CanReopen ? "" : L.T("\n바로 열지 않고 있는 곳만 보여 줘요"));
                items.Add(item);
            }
            items.Add(new ToolStripSeparator());
            items.Add(new ToolStripMenuItem(L.T("이 기록 지우기"), null, delegate
            {
                status.Text = RecentOpened.Clear() ? L.T("  연 파일 기록을 지웠어요") : L.F("  ⚠ 연 파일 기록을 다 지우지 못했어요: {0}", RecentOpened.LastEraseError);
            }) { ToolTipText = L.T("목록을 비우고 싶을 때 써요") });
        }

        private ContextMenuStrip reopenPopup;
        internal ContextMenuStrip TestReopenPopup { get { return reopenPopup; } }

        internal void ShowReopenPopup()
        {
            if (reopenPopup == null)
            {
                reopenPopup = new SafeMenu { ShowItemToolTips = true };
                if (!SystemInformation.HighContrast) reopenPopup.Renderer = new ExplorerMenuRenderer();
            }
            reopenPopup.BackColor = ExplorerTheme.Surface; reopenPopup.ForeColor = ExplorerTheme.Text;
            FillReopenMenu(reopenPopup.Items);
            reopenPopup.Items.Insert(0, new ToolStripLabel(L.T("방금 연 파일 다시 열기")) { Font = ExplorerTheme.UiFont(9.5f, FontStyle.Bold) });
            BrowserHost host = Active.Current;
            Point at = host != null && host.IsHandleCreated ? host.PointToScreen(new Point(24, 40)) : PointToScreen(new Point(80, 120));
            reopenPopup.Show(at);
            ToolStripItem first = reopenPopup.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Enabled);
            if (first != null) first.Select();     // 단축키 → Enter 로 가장 최근 파일(위치만인 기록은 위치만)
        }
    }
}
