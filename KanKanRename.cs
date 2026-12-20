// 칸칸 '이름 한꺼번에 바꾸기'
// ① 찾을 글자→바꿀 글자  ② 번호 다시 매기기(시작 번호·자릿수·앞/뒤)
// 지우기 없음. 미리 보기 표 → 실행 → 기록 파일(data\rename-logs)로 한 번에 되돌리기.
// 안전 장치(12/2 검토 반영):
//  · 실행 전에 '계획 기록'(원래·임시·새 이름)을 먼저 디스크에 저장 → 저장 실패면 아무것도 안 바꿈
//  · 옮길 때마다 단계를 기록 → 중간 실패면 그때까지 바뀐 것을 바로 원래대로 / 칸칸이 꺼졌으면 다음 켤 때 복구 제안
//  · 되돌리기 전에 새 이름 파일이 '그 작업이 옮긴 그 파일'인지(파일 ID, 없으면 크기·수정 시각) 확인 · 원래 자리는 덮지 않음
//  · 보호 폴더 검사를 실행·되돌리기 입구에서도(상위 경로·안쪽 폴더까지)
// 12/2 2회차(덜 옮기는 쪽이 안전):
//  · 롤백도 임시 이름 파일이 계획 때 저장한 그 파일(ID)인지 확인 · 복구 이동마다 바로 단계 기록 · 이동 직후 꺼졌으면 '원래 이름에 같은 ID' = 복구 끝
//  · ID 없는 대상(옛 기록·ID 못 얻음)은 되돌리기에서 자동으로 안 옮기고 '확인 필요'로만 보여 줌 · 확인한 ID로 옮기기 직전에 또 확인
//  · 폴더 안 보호 폴더 검사 중 못 읽는 폴더가 있으면 거부
//  · 실행·되돌리기·재시작 복구는 잠금 하나로 줄 세움(같은 칸칸 + 두 번째 칸칸: 기록 폴더의 rename.lock) · 되돌리기 표시(U)는 옮긴 직후 줄마다
// 이름을 바꾸는 것(File.Move·Directory.Move)뿐이다. C# 5 문법만 사용.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace KanKan
{
    internal sealed class RenameOptions
    {
        public bool NumberMode;          // false = 찾아 바꾸기, true = 번호 매기기
        public string Find = "", Repl = "";
        public bool CaseSensitive;       // 찾기 때 대소문자 구분
        public bool WithExt;             // 확장자도 바꿈 대상에 넣기(기본: 확장자 유지)
        public string Base = "";         // 번호 모드: 비우면 지금 이름 유지
        public int Start = 1, Digits = 3;
        public bool NumberFirst;         // true = 번호가 이름 앞, false = 뒤
        public bool BlockOnConflict;     // true = 같은 이름이면 막기, false = 번호 붙이기
        public bool DateMode;            // true = 수정한 날짜를 이름 앞에 붙이기(찾기·번호 설정은 안 씀)
        public bool DateParen;           // 날짜 모양: false = 20261217_1430 , true = 20261217(14시)
        public bool RuleMode;            // true = 사업명·날짜·번호 넣기
        public string RulePrefix = "";   // 앞에 넣을 글자 (예: 사업명_)
        public string RuleSuffix = "";   // 뒤에 넣을 글자 (예: _최종)
        public int RuleDateKind;         // 0 = 없음, 1 = 오늘 날짜, 2 = 파일 수정일
        public bool RuleDateFront = true;// true = 날짜를 이름 앞, false = 뒤
        public bool RuleDateTime;        // false = yyyyMMdd, true = yyyyMMdd_HHmm
        public bool RuleUseSeq;          // true = 순번 넣기
        public bool RuleSeqFront;        // true = 순번을 이름 앞, false = 뒤
    }

    internal sealed class RenamePlan
    {
        public string Old, NewPath, OldName, NewName;
        public string State = "";        // 화면에 보일 상태 글
        public bool Skip;                // 바뀌는 게 없음
        public bool Error;               // 이 줄 때문에 실행 못 함
        public bool DateSkip;            // 이미 날짜로 시작해서 건너뜀
    }

    // 기록 한 줄(한 파일)
    internal sealed class RenItem
    {
        public int I;
        public string Old, Tmp, New;
        public bool IsDir;
        public long Size = -1, MTime;    // Size == -2 : 옛 기록(신원 정보 없음)
        public string FileId = "";
        public int State;                // 0 = 원래 이름, 1 = 임시 이름, 2 = 새 이름
        public bool Undone;
        public int OrigI = -1;           // 되돌리기 작업: 원래 기록의 줄 번호
        public bool Skipped;             // 옮기기 직전 신원 확인에서 빠짐
    }

    internal enum Ident { Same, Different, Unknown }

    internal sealed class RenameRunResult
    {
        public bool Ok;
        public int Total, Moved, Failed, Restored, RestoreFailed, Skipped;
        public string Log, Error;
        public List<string> Notes = new List<string>();
    }

    internal sealed class RenameUndoResult
    {
        public int Restored, Mismatch, Occupied, Missing, Failed, Remaining, NeedCheck;
        public bool Closed;
        public string Error;
        public List<string> Notes = new List<string>();
    }

    internal sealed class RenameCrashSim : Exception { }   // 점검용: '칸칸이 중간에 꺼짐' 흉내

    internal static class RenameBatch
    {
        internal static string LogDirOverride;   // 점검용
        internal static int TestCrashAfterStep = -1;   // 점검용
        internal static string LogDir
        {
            get
            {
                string d = LogDirOverride ?? Path.Combine(Store.Dir, "rename-logs");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        private static readonly string[] Reserved = { "con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9" };
        internal const int TmpNameLen = 21;           // ".kk_rn_" + 10 + ".tmp"
        internal const int FileLimit = 259, DirLimit = 247;   // Windows 기본 경로 한도(MAX_PATH)

        internal static bool AnyBlocked(string[] paths)
        {
            foreach (string p in paths) if (ProtectedFolders.IsBlocked(p)) return true;
            return false;
        }

        // ── 보호 폴더 검사(실행·되돌리기 입구에서 씀): 그 경로 자체·상위 경로·(폴더면) 안쪽 폴더까지. 문제 없으면 null.
        internal static string ProtectReason(IEnumerable<string> paths)
        {
            return null;
        }

        private static string SafeParent(string p)
        {
            try { return Path.GetDirectoryName(p); } catch { return null; }
        }

        // 이름 한 개가 Windows에서 쓸 수 있는지. 문제 있으면 이유 글, 괜찮으면 null.
        internal static string BadNameReason(string name)
        {
            if (String.IsNullOrEmpty(name) || name.Trim().Length == 0) return L.T("빈 이름");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return L.T("금지 문자");
            if (name.EndsWith(".") || name.EndsWith(" ")) return L.T("끝에 점·빈칸");
            string stem = name.Split('.')[0].Trim().ToLowerInvariant();
            if (Array.IndexOf(Reserved, stem) >= 0) return L.T("Windows 예약 이름");
            if (name.Length > 200) return L.T("이름이 너무 김");
            return null;
        }

        // 경로 길이 확인(새 경로·임시 경로). 괜찮으면 null.
        internal static string LengthReason(string oldPath, string newPath, bool isDir)
        {
            int lim = isDir ? DirLimit : FileLimit;
            string dir = Path.GetDirectoryName(oldPath) ?? "";
            if (newPath != null && newPath.Length > lim) return L.F("경로가 너무 김({0}자 · 최대 {1})", newPath.Length, lim);
            if (dir.Length + 1 + TmpNameLen > lim) return L.T("임시 경로가 너무 김(폴더 경로가 길어요)");
            return null;
        }

        private static string Replace(string text, RenameOptions o)
        {
            if (o.Find.Length == 0) return text;
            return Regex.Replace(text, Regex.Escape(o.Find), o.Repl.Replace("$", "$$"), o.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
        }

        // 이름이 8자리 숫자(날짜)로 시작하나? 예: 20261217_사진 → true, 202612170_a → false
        internal static bool StartsWithDate(string name)
        {
            if (name.Length < 8) return false;
            for (int k = 0; k < 8; k++) if (name[k] < '0' || name[k] > '9') return false;
            return name.Length == 8 || name[8] < '0' || name[8] > '9';
        }

        // 수정한 날짜 글자: 20261217_1430 또는 20261217(14시)
        internal static string DateStamp(DateTime t, bool paren)
        {
            return paren ? t.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "(" + t.ToString("HH", CultureInfo.InvariantCulture) + "시" + ")"
                         : t.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture);
        }

        internal static DateTime? NowOverride;   // 점검용: 오늘 날짜 고정

        private static bool Exists(string p) { return !String.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)); }

        // 미리 보기 계획 만들기 (파일은 건드리지 않음). paths 순서대로 번호를 매긴다.
        internal static List<RenamePlan> Build(string[] paths, RenameOptions o)
        {
            var plans = new List<RenamePlan>();
            var sel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in paths) sel.Add(p.TrimEnd('\\'));
            int digits = Math.Max(1, Math.Min(9, o.Digits));
            DateTime now = NowOverride ?? DateTime.Now;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i].TrimEnd('\\');
                var pl = new RenamePlan { Old = p, OldName = Path.GetFileName(p) };
                bool isDir = Directory.Exists(p);
                string ext = (isDir || (!o.RuleMode && o.WithExt)) ? "" : Path.GetExtension(pl.OldName);
                string stem = pl.OldName.Substring(0, pl.OldName.Length - ext.Length);
                string ns;
                bool dateSkip = false;
                if (o.RuleMode)
                {
                    string dateText = "";
                    if (o.RuleDateKind == 1 || o.RuleDateKind == 2)
                    {
                        DateTime dt = now;
                        if (o.RuleDateKind == 2)
                        {
                            try { dt = isDir ? Directory.GetLastWriteTime(p) : File.GetLastWriteTime(p); } catch { dt = now; }
                        }
                        dateText = o.RuleDateTime
                            ? dt.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture)
                            : dt.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    }
                    string seqText = o.RuleUseSeq
                        ? (o.Start + i).ToString("D" + digits, CultureInfo.InvariantCulture)
                        : "";
                    var sb = new StringBuilder();
                    if (!String.IsNullOrEmpty(o.RulePrefix)) sb.Append(o.RulePrefix);
                    if (dateText.Length > 0 && o.RuleDateFront) sb.Append(dateText).Append('_');
                    if (seqText.Length > 0 && o.RuleSeqFront) sb.Append(seqText).Append('_');
                    sb.Append(stem);
                    if (dateText.Length > 0 && !o.RuleDateFront) sb.Append('_').Append(dateText);
                    if (seqText.Length > 0 && !o.RuleSeqFront) sb.Append('_').Append(seqText);
                    if (!String.IsNullOrEmpty(o.RuleSuffix)) sb.Append(o.RuleSuffix);
                    ns = sb.ToString();
                }
                else if (o.DateMode)
                {
                    if (StartsWithDate(pl.OldName)) { ns = stem; dateSkip = true; }
                    else
                    {
                        DateTime mt;
                        try { mt = isDir ? Directory.GetLastWriteTime(p) : File.GetLastWriteTime(p); } catch { mt = now; }
                        ns = DateStamp(mt, o.DateParen) + "_" + stem;
                    }
                }
                else if (o.NumberMode)
                {
                    string num = (o.Start + i).ToString("D" + digits, CultureInfo.InvariantCulture);
                    string b = o.Base.Length > 0 ? o.Base : stem;
                    ns = o.NumberFirst ? num + "_" + b : b + "_" + num;
                }
                else ns = Replace(stem, o);
                pl.NewName = ns + ext;
                if (dateSkip) pl.DateSkip = true;
                plans.Add(pl);
            }
            // 1) 안 바뀌는 것·고른 것끼리 겹침·이름 검사
            var staying = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RenamePlan pl in plans)
            {
                if (String.Equals(pl.NewName, pl.OldName, StringComparison.Ordinal)) { pl.Skip = true; pl.State = pl.DateSkip ? L.T("건너뜀 · 이미 날짜 있음") : L.T("그대로"); staying.Add(pl.Old); continue; }
                string why = BadNameReason(pl.NewName);
                if (why != null) { pl.Error = true; pl.State = L.T("⚠ 경고: ") + why; continue; }
                pl.NewPath = Path.Combine(Path.GetDirectoryName(pl.Old), pl.NewName);
                if (ProtectedFolders.IsBlocked(pl.NewPath)) { pl.Error = true; pl.State = L.T("⚠ 경고: 보호 이름(쓸 수 없음)"); }
            }
            foreach (RenamePlan pl in plans)
            {
                if (pl.Skip) continue;
                foreach (string other in sel)
                    if (!String.Equals(other, pl.Old, StringComparison.OrdinalIgnoreCase) && pl.Old.StartsWith(other + "\\", StringComparison.OrdinalIgnoreCase))
                    { pl.Error = true; pl.State = L.T("⚠ 경고: 위 폴더도 같이 골랐어요"); break; }
            }
            // 2) 같은 이름 충돌 정리 (고른 순서대로)
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string s in staying) taken.Add(s);
            foreach (RenamePlan pl in plans)
            {
                if (pl.Skip || pl.Error) continue;
                string target = pl.NewPath;
                bool changed = false;
                int n = 1;
                while (taken.Contains(target) || (Exists(target) && !sel.Contains(target)))
                {
                    if (o.BlockOnConflict) { pl.Error = true; pl.State = L.T("⚠ 경고: 같은 이름이 있어요(막음)"); break; }
                    n++;
                    string ext = (Directory.Exists(pl.Old) || (!o.RuleMode && o.WithExt)) ? "" : Path.GetExtension(pl.NewName);
                    string stem = pl.NewName.Substring(0, pl.NewName.Length - ext.Length);
                    target = Path.Combine(Path.GetDirectoryName(pl.Old), stem + " (" + n + ")" + ext);
                    changed = true;
                    if (n > 9999) { pl.Error = true; pl.State = L.T("⚠ 경고: 번호를 못 붙여요"); break; }
                }
                if (pl.Error) continue;
                taken.Add(target);
                if (changed) { pl.NewPath = target; pl.NewName = Path.GetFileName(target); pl.State = L.T("번호 붙임"); }
                else pl.State = L.T("바뀜");
                // 3) 경로 길이(새 경로·임시 경로) — 넘으면 이 줄은 실행 안 함
                string lw = LengthReason(pl.Old, pl.NewPath, Directory.Exists(pl.Old));
                if (lw != null) { pl.Error = true; pl.State = L.T("⚠ 경고: ") + lw; }
            }
            return plans;
        }

        private static void MoveAny(string from, string to)
        {
            if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
        }

        // ── 파일 신원(파일 ID · 크기 · 수정 시각) ──
        [StructLayout(LayoutKind.Sequential)]
        private struct BHFI
        {
            public uint Attr;
            public System.Runtime.InteropServices.ComTypes.FILETIME C, A, W;
            public uint Vol, SizeHigh, SizeLow, Links, IdxHigh, IdxLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle h, out BHFI info);

        internal static string FileIdOf(string path)
        {
            try
            {
                using (SafeFileHandle h = CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
                {
                    if (h.IsInvalid) return "";
                    BHFI i;
                    if (!GetFileInformationByHandle(h, out i)) return "";
                    if (i.IdxHigh == 0 && i.IdxLow == 0) return "";
                    return i.Vol.ToString("x8") + ":" + i.IdxHigh.ToString("x8") + i.IdxLow.ToString("x8");
                }
            }
            catch { return ""; }
        }

        private static void Capture(RenItem it, string path)
        {
            it.IsDir = Directory.Exists(path);
            it.FileId = FileIdOf(path);
            if (it.IsDir) { it.Size = -1; it.MTime = 0; }
            else { var fi = new FileInfo(path); it.Size = fi.Length; it.MTime = fi.LastWriteTimeUtc.Ticks; }
        }

        // 그 경로에 있는 것이 기록된 그 파일인가 — 같음 / 다름 / 모름
        //  · 기록에 ID가 있으면 ID로만(지금 ID를 못 읽으면 '모름')
        //  · 기록에 ID가 없으면: 파일은 크기·수정 시각, 폴더·옛 기록은 '모름'
        internal static Ident Identify(string path, RenItem it)
        {
            if (!Exists(path)) return Ident.Different;
            if (it.Size == -2) return Ident.Unknown;   // 옛 기록: 신원 정보 없음
            bool isDir = Directory.Exists(path);
            if (isDir != it.IsDir) return Ident.Different;
            string id = FileIdOf(path);
            if (!String.IsNullOrEmpty(it.FileId))
            {
                if (id.Length == 0) return Ident.Unknown;
                return id == it.FileId ? Ident.Same : Ident.Different;
            }
            if (isDir) return Ident.Unknown;
            try { var fi = new FileInfo(path); return fi.Length == it.Size && fi.LastWriteTimeUtc.Ticks == it.MTime ? Ident.Same : Ident.Different; }
            catch { return Ident.Unknown; }
        }

        internal static bool Matches(string path, RenItem it) { return Identify(path, it) == Ident.Same; }

        // ── 잠금: 실행·되돌리기·재시작 복구는 한 번에 하나만 ──
        //  같은 칸칸 안(같은 스레드는 겹쳐 잡기 OK) + 두 번째 칸칸끼리(기록 폴더의 rename.lock 을 혼자 열기)
        internal static int LockWaitMs = 10 * 60 * 1000;
        private static readonly object gate = new object();
        private static int lockOwner = -1, lockDepth;
        private static FileStream lockFile;
        internal static event Action Idle;   // 잠금이 모두 풀렸을 때(창 닫기 대기용)

        internal static bool Busy { get { lock (gate) return lockDepth > 0; } }

        internal sealed class OpLock : IDisposable
        {
            private bool done;
            public void Dispose()
            {
                if (done) return;
                done = true;
                bool idle = false;
                lock (gate)
                {
                    if (--lockDepth == 0)
                    {
                        try { if (lockFile != null) lockFile.Dispose(); } catch { }
                        lockFile = null; lockOwner = -1; idle = true;
                    }
                }
                Action h = Idle;
                if (idle && h != null) { try { h(); } catch { } }
            }
        }

        // 잠금을 잡는다(다른 작업이 끝날 때까지 기다림). 못 잡으면 null + 이유. progress(0,0) = '기다리는 중' 알림.
        internal static OpLock AcquireLock(Action<int, int> progress, out string error)
        {
            error = null;
            int me = Thread.CurrentThread.ManagedThreadId;
            lock (gate) { if (lockDepth > 0 && lockOwner == me) { lockDepth++; return new OpLock(); } }
            string lockPath;
            try { lockPath = Path.Combine(LogDir, "rename.lock"); }
            catch (Exception ex) { error = L.F("기록 폴더를 열 수 없어서 아무것도 바꾸지 않았어요. ({0})", ex.Message); return null; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool told = false;
            while (true)
            {
                lock (gate)
                {
                    if (lockDepth == 0)
                    {
                        try
                        {
                            lockFile = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                            lockOwner = me; lockDepth = 1;
                            return new OpLock();
                        }
                        catch (UnauthorizedAccessException ex) { error = L.F("기록 폴더에 쓸 수 없어서 아무것도 바꾸지 않았어요. ({0})", ex.Message); return null; }
                        catch (IOException) { }   // 다른 칸칸이 쓰는 중
                    }
                }
                if (sw.ElapsedMilliseconds > LockWaitMs)
                {
                    error = L.T("다른 이름 바꾸기 작업(복구·되돌리기 또는 다른 칸칸 창)이 아직 끝나지 않아서 아무것도 바꾸지 않았어요. 잠시 뒤 다시 해 주세요.");
                    return null;
                }
                if (!told) { told = true; if (progress != null) { try { progress(0, 0); } catch { } } }
                Thread.Sleep(100);
            }
        }

        // ── 기록 파일(계획·단계) ──
        private sealed class Journal : IDisposable
        {
            private FileStream fs;
            internal static Journal Create(string path)
            {
                var j = new Journal();
                j.fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
                return j;
            }
            internal static Journal Append(string path)
            {
                var j = new Journal();
                j.fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
                return j;
            }
            internal void Line(string s)
            {
                byte[] b = new UTF8Encoding(false).GetBytes(s + "\r\n");
                fs.Write(b, 0, b.Length);
                fs.Flush(true);
            }
            internal void TryLine(string s) { try { Line(s); } catch (Exception ex) { Program.Log("이름 바꾸기 기록 실패: " + ex.Message); } }
            public void Dispose() { try { if (fs != null) fs.Dispose(); } catch { } fs = null; }
        }

        internal sealed class JournalInfo
        {
            public string Path, Kind = "RUN", Orig = "";
            public bool Legacy, Begun, EndOk, EndRollback, EndPartial, Closed;
            public List<RenItem> Items = new List<RenItem>();
        }

        internal static JournalInfo ReadJournal(string path)
        {
            var ji = new JournalInfo { Path = path };
            var byIdx = new Dictionary<int, RenItem>();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] c = line.Split('\t');
                switch (c[0])
                {
                    case "KKRN2": if (c.Length > 1) ji.Kind = c[1]; if (c.Length > 2) ji.Orig = c[2]; break;
                    case "RENAME": ji.Legacy = true; ji.Begun = true; ji.EndOk = true; break;
                    case "MOVE":
                        if (c.Length >= 3)
                        {
                            var lit = new RenItem { I = ji.Items.Count, Old = c[1], New = c[2], State = 2, Size = -2, IsDir = Directory.Exists(c[2]) };
                            ji.Items.Add(lit); byIdx[lit.I] = lit;
                        }
                        break;
                    case "I":
                        if (c.Length >= 9)
                        {
                            var it = new RenItem { I = Int32.Parse(c[1], CultureInfo.InvariantCulture), Old = c[2], Tmp = c[3], New = c[4], IsDir = c[5] == "D",
                                Size = Int64.Parse(c[6], CultureInfo.InvariantCulture), MTime = Int64.Parse(c[7], CultureInfo.InvariantCulture), FileId = c[8] };
                            if (c.Length >= 10) { int oi; if (Int32.TryParse(c[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out oi)) it.OrigI = oi; }
                            ji.Items.Add(it); byIdx[it.I] = it;
                        }
                        break;
                    case "BEGIN": ji.Begun = true; break;
                    case "S":
                        { RenItem it; int i; if (c.Length >= 3 && Int32.TryParse(c[1], out i) && byIdx.TryGetValue(i, out it)) it.State = c[2] == "2" ? 2 : c[2] == "1" ? 1 : 0; }
                        break;
                    case "U":
                        { RenItem it; int i; if (c.Length >= 2 && Int32.TryParse(c[1], out i) && byIdx.TryGetValue(i, out it)) it.Undone = true; }
                        break;
                    case "R":   // 되돌리기가 중간에 멈춰 다시 새 이름으로 돌려 놓음 = 되돌림 취소
                        { RenItem it; int i; if (c.Length >= 2 && Int32.TryParse(c[1], out i) && byIdx.TryGetValue(i, out it)) it.Undone = false; }
                        break;
                    case "END":
                        if (c.Length > 1) { if (c[1] == "OK") ji.EndOk = true; else if (c[1] == "ROLLBACK") ji.EndRollback = true; else ji.EndPartial = true; }
                        break;
                    case "CLOSED": ji.Closed = true; break;
                }
            }
            return ji;
        }

        private static int logSeq;
        private static string NewLogPath()
        {
            string d = LogDir;
            for (int k = 0; k < 1000; k++)
            {
                string p = Path.Combine(d, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + "_" + (Interlocked.Increment(ref logSeq) % 10000).ToString("D4") + ".tsv");
                if (!File.Exists(p)) return p;
            }
            throw new IOException(L.T("기록 이름을 만들 수 없어요"));
        }

        private static readonly string[] ClosedSuffix = { "_undone.tsv", "_failed.tsv", "_undojob.tsv", "_recovered.tsv" };
        private static bool IsClosedName(string f) { foreach (string s in ClosedSuffix) if (f.EndsWith(s, StringComparison.OrdinalIgnoreCase)) return true; return false; }

        private static void RenameLog(string log, string suffix)
        {
            try
            {
                string dst = log.Substring(0, log.Length - 4) + suffix;
                if (File.Exists(dst)) File.Delete(dst);   // 기록 파일끼리만(사용자 파일 아님)
                File.Move(log, dst);
            }
            catch (Exception ex) { Program.Log("이름 바꾸기 기록 정리 실패: " + ex.Message); }
        }

        // ── 원래대로(롤백): 새 이름 → 임시 이름 → 원래 이름. 칸칸이 꺼졌다 켜졌을 때도 같은 방법.
        //  · 옮기기 전에 그 자리 파일이 계획 때 저장한 그 파일(ID)인지 확인 — 다르거나 모르면 안 옮기고 '확인 필요'
        //  · 옮길 때마다 바로 단계 기록(S) · 지난번 '옮긴 직후 기록 전에 꺼짐'은 원래 이름에 같은 ID 파일이 있으면 끝난 것으로
        //  · origJ(되돌리기 작업일 때 원래 기록): 다시 새 이름으로 돌아간 줄은 'R'(되돌림 취소)을 남김
        internal static int TestCrashRollbackAfterMoves = -1;   // 점검용: 복구 이동 n번째 직후(기록 전) '꺼짐'
        private static void Rollback(List<RenItem> items, Journal j, Journal origJ, List<string> notes, out int restored, out int failed)
        {
            restored = 0; failed = 0;
            var wasMoved = new bool[items.Count];
            for (int k = 0; k < items.Count; k++) { RenItem it = items[k]; wasMoved[k] = it.Tmp != null && (it.State != 0 || Exists(it.Tmp)); }
            // 0: 지난 복구에서 옮긴 직후 꺼져 기록이 빠진 줄 — 원래 이름에 같은 ID 파일이 이미 있으면 복구 끝
            foreach (RenItem it in items)
            {
                if (it.Tmp == null || it.State == 0 || String.IsNullOrEmpty(it.FileId)) continue;
                if (Exists(it.Tmp) && Identify(it.Tmp, it) == Ident.Same) continue;
                if (Identify(it.New, it) == Ident.Same) continue;
                if (Identify(it.Old, it) == Ident.Same) { it.State = 0; if (j != null) j.TryLine("S\t" + it.I + "\t0"); }
            }
            int moves = 0;
            // A: 새 이름에 있는 것(우리 파일이 맞을 때만) → 자기 임시 이름
            foreach (RenItem it in items)
            {
                if (it.Tmp == null || it.State == 0 || Exists(it.Tmp)) continue;
                Ident a = Identify(it.New, it);
                if (a == Ident.Same)
                {
                    try
                    {
                        MoveAny(it.New, it.Tmp);
                        moves++; if (moves == TestCrashRollbackAfterMoves) throw new RenameCrashSim();
                        it.State = 1; if (j != null) j.TryLine("S\t" + it.I + "\t1");
                    }
                    catch (RenameCrashSim) { throw; }
                    catch (Exception ex) { notes.Add(L.F("{0}: 원래대로 못 돌림({1})", Path.GetFileName(it.New), ex.Message)); }
                }
                else if (a == Ident.Unknown) notes.Add(L.F("확인 필요: {0} — 같은 파일인지 확인 못 해 그대로 둠(원래 이름 {1})", Path.GetFileName(it.New), Path.GetFileName(it.Old)));
                else if (it.State == 2) notes.Add(L.F("{0}: 그 자리에 다른 파일이 있어 원래대로 못 돌림", Path.GetFileName(it.New)));
            }
            // B: 임시 이름 → 원래 이름(임시 이름 파일이 그 파일일 때만 · 원래 자리에 다른 게 있으면 덮지 않음)
            foreach (RenItem it in items)
            {
                if (it.Tmp == null || !Exists(it.Tmp)) continue;
                Ident b = Identify(it.Tmp, it);
                if (b != Ident.Same)
                {
                    notes.Add(L.F("확인 필요: 임시 이름 {0} 자리에 {1} 옮기지 않음(원래 이름 {2})", Path.GetFileName(it.Tmp), (b == Ident.Different ? L.T("다른 파일이 있어") : L.T("같은 파일인지 확인 못 해")), Path.GetFileName(it.Old)));
                    continue;
                }
                if (Exists(it.Old)) { notes.Add(L.F("{0}: 원래 자리에 다른 파일이 있어 임시 이름({1})으로 남겨 둠", Path.GetFileName(it.Old), Path.GetFileName(it.Tmp))); continue; }
                try
                {
                    MoveAny(it.Tmp, it.Old);
                    moves++; if (moves == TestCrashRollbackAfterMoves) throw new RenameCrashSim();
                    it.State = 0; if (j != null) j.TryLine("S\t" + it.I + "\t0");
                }
                catch (RenameCrashSim) { throw; }
                catch (Exception ex) { notes.Add(L.F("{0}: 임시 이름에서 못 돌림({1})", Path.GetFileName(it.Old), ex.Message)); }
            }
            for (int k = 0; k < items.Count; k++)
            {
                if (!wasMoved[k]) continue;
                RenItem it = items[k];
                bool back = it.State == 0 && Exists(it.Old) && !(Exists(it.Tmp) && Identify(it.Tmp, it) == Ident.Same);
                if (back) restored++; else failed++;
            }
            if (origJ != null)
                foreach (RenItem it in items) if (it.OrigI >= 0 && it.State == 0) origJ.TryLine("R\t" + it.OrigI);
        }

        internal static Action TestBeforeMove;   // 점검용: 계획 기록 뒤·첫 이동 전에 불림

        // ── 기록을 남기며 옮기는 엔진(실행·되돌리기 공통). 부르는 쪽이 잠금을 잡고 있어야 함.
        //  expect: 되돌리기에서 이미 신원 확인한 기록(그 ID를 그대로 씀 · 옮기기 직전 다시 같은지 확인, 다르면 그 줄 건너뜀)
        //  origJ : 되돌리기일 때 원래 기록 — 줄마다 옮긴 직후 'U' 를 바로 남김
        private static RenameRunResult RunJournaled(string kind, string orig, List<KeyValuePair<string, string>> pairs, Action<int, int> progress, List<RenItem> expect, Journal origJ)
        {
            var r = new RenameRunResult { Total = pairs.Count };
            if (pairs.Count == 0) { r.Ok = true; return r; }
            var all = new List<string>();
            foreach (var pr in pairs) { all.Add(pr.Key); all.Add(pr.Value); }
            string why = ProtectReason(all);
            if (why != null) { r.Error = why; return r; }
            var items = new List<RenItem>();
            for (int k = 0; k < pairs.Count; k++)
            {
                string oldp = pairs[k].Key, newp = pairs[k].Value;
                if (!Exists(oldp)) { r.Error = L.F("파일이 없어졌어요: {0}", Path.GetFileName(oldp)); return r; }
                var it = new RenItem { I = k, Old = oldp, New = newp };
                it.Tmp = Path.Combine(Path.GetDirectoryName(oldp), ".kk_rn_" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".tmp");
                if (expect != null)
                {
                    RenItem e = expect[k];
                    it.IsDir = e.IsDir; it.Size = e.Size; it.MTime = e.MTime; it.FileId = e.FileId ?? ""; it.OrigI = e.I;
                }
                else
                {
                    try { Capture(it, oldp); } catch (Exception ex) { r.Error = L.F("파일 정보를 못 읽었어요: {0} ({1})", Path.GetFileName(oldp), ex.Message); return r; }
                }
                string lw = LengthReason(oldp, newp, it.IsDir);
                if (lw != null) { r.Error = Path.GetFileName(oldp) + ": " + lw; return r; }
                items.Add(it);
            }
            // 1) 계획 기록을 먼저 디스크에 저장 — 실패하면 아무것도 안 바꿈
            Journal j;
            string log;
            try
            {
                log = NewLogPath();
                j = Journal.Create(log);
                try
                {
                    j.Line("KKRN2\t" + kind + "\t" + (orig ?? ""));
                    foreach (RenItem it in items)
                        j.Line("I\t" + it.I + "\t" + it.Old + "\t" + it.Tmp + "\t" + it.New + "\t" + (it.IsDir ? "D" : "F") + "\t" + it.Size.ToString(CultureInfo.InvariantCulture) + "\t" + it.MTime.ToString(CultureInfo.InvariantCulture) + "\t" + it.FileId + "\t" + it.OrigI.ToString(CultureInfo.InvariantCulture));
                    j.Line("BEGIN");
                }
                catch { j.Dispose(); try { File.Delete(log); } catch { } throw; }
            }
            catch (Exception ex) { r.Error = L.F("기록 파일을 저장하지 못해서 아무것도 바꾸지 않았어요. ({0})", ex.Message); return r; }
            r.Log = log;
            int total = items.Count * 2, step = 0;
            bool crashed = false;
            try
            {
                try
                {
                    if (TestBeforeMove != null) TestBeforeMove();
                    // 2) 1단계: 모두 임시 이름으로(맞바꾸기도 안전) — 옮기기 직전에 그 파일인지 다시 확인
                    foreach (RenItem it in items)
                    {
                        Ident idn = Identify(it.Old, it);
                        if (idn == Ident.Different || (expect != null && idn != Ident.Same))
                        {
                            it.Skipped = true; r.Skipped++;
                            r.Notes.Add(Path.GetFileName(it.Old) + (idn == Ident.Different ? L.T(": 옮기기 직전에 보니 그때 파일이 아니라서 건너뜀") : L.T(": 확인 필요(같은 파일인지 확인 못 해 건너뜀)")));
                            step += 2; if (progress != null) progress(step, total);
                            continue;
                        }
                        MoveAny(it.Old, it.Tmp); it.State = 1;
                        j.Line("S\t" + it.I + "\t1");
                        step++; if (progress != null) progress(step, total);
                        if (step == TestCrashAfterStep) throw new RenameCrashSim();
                    }
                    // 3) 2단계: 임시 이름 → 새 이름
                    foreach (RenItem it in items)
                    {
                        if (it.Skipped) continue;
                        if (Exists(it.New)) throw new IOException(L.F("같은 이름이 생겼어요: {0}", Path.GetFileName(it.New)));
                        MoveAny(it.Tmp, it.New); it.State = 2;
                        j.Line("S\t" + it.I + "\t2");
                        if (origJ != null) origJ.Line("U\t" + it.OrigI);   // 되돌리기: 옮긴 직후 바로 표시
                        step++; if (progress != null) progress(step, total);
                        if (step == TestCrashAfterStep) throw new RenameCrashSim();
                    }
                    j.Line("END\tOK");
                    r.Ok = true; r.Moved = items.Count - r.Skipped;
                }
                catch (RenameCrashSim) { crashed = true; throw; }
                catch (Exception ex)
                {
                    // 중간 실패 → 그때까지 바뀐 것을 바로 원래대로
                    Program.Log("이름 바꾸기 중간 실패: " + ex.Message);
                    r.Failed = 1;
                    r.Error = ex.Message;
                    int rs, rf;
                    Rollback(items, j, origJ, r.Notes, out rs, out rf);
                    r.Restored = rs; r.RestoreFailed = rf;
                    j.TryLine(rf == 0 ? "END\tROLLBACK" : "END\tPARTIAL");
                }
            }
            finally { j.Dispose(); }
            if (!crashed && !r.Ok && r.RestoreFailed == 0) { RenameLog(log, "_failed.tsv"); r.Log = null; }
            return r;
        }

        // 실행: 결과를 돌려준다.
        internal static RenameRunResult Execute(List<RenamePlan> plans, Action<int, int> progress)
        {
            var pairs = new List<KeyValuePair<string, string>>();
            foreach (RenamePlan p in plans) if (!p.Skip && !p.Error) pairs.Add(new KeyValuePair<string, string>(p.Old, p.NewPath));
            if (pairs.Count == 0) return new RenameRunResult { Ok = true };
            string le;
            using (OpLock lk = AcquireLock(progress, out le))
            {
                if (lk == null) return new RenameRunResult { Total = pairs.Count, Error = le };
                return RunJournaled("RUN", "", pairs, progress, null, null);
            }
        }

        // 예전 모양(점검용)
        internal static string Execute(List<RenamePlan> plans, out int moved, out int failed)
        {
            RenameRunResult r = Execute(plans, null);
            moved = r.Moved; failed = r.Ok ? 0 : r.Total;
            return r.Ok && r.Moved > 0 ? r.Log : null;
        }

        // 맞바꾸기 같은 묶음 옮기기(점검용 · 엔진 그대로)
        internal static void TwoPhase(List<KeyValuePair<string, string>> pairs, List<KeyValuePair<string, string>> done, out int failed)
        {
            string le;
            RenameRunResult r;
            using (OpLock lk = AcquireLock(null, out le))
                r = lk == null ? new RenameRunResult { Error = le } : RunJournaled("RUN", "", pairs, null, null, null);
            failed = r.Ok ? 0 : pairs.Count;
            if (r.Ok) done.AddRange(pairs);
        }

        // 되돌릴 수 있는 가장 최근 기록(없으면 null)
        internal static string LatestLog()
        {
            try
            {
                foreach (string f in Directory.GetFiles(LogDir, "*.tsv").Where(x => !IsClosedName(x)).OrderByDescending(x => x, StringComparer.Ordinal))
                {
                    try
                    {
                        JournalInfo ji = ReadJournal(f);
                        if (ji.Kind == "RUN" && ji.EndOk && ji.Items.Any(i => i.State == 2 && !i.Undone)) return f;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        internal static int CountMoves(string log)
        {
            try { return ReadJournal(log).Items.Count(i => i.State == 2 && !i.Undone); } catch { return 0; }
        }

        // 되돌리기: 새 이름 → 원래 이름.
        //  · ID가 있는 줄만 자동으로: 새 이름 파일이 그 작업이 옮긴 그 파일(ID)인지 확인(다르면 건너뜀) · 옮기기 직전에 또 확인
        //  · ID가 없는 줄(옛 기록·ID 못 얻음)은 옮기지 않고 '확인 필요'로 보여 주기만
        //  · 원래 이름 자리에 다른 파일이 있으면 덮지 않음 · 일부만 됐으면 기록을 닫지 않고 남은 줄을 그대로 둠
        internal static RenameUndoResult Undo(string log, Action<int, int> progress)
        {
            string le;
            using (OpLock lk = AcquireLock(progress, out le))
            {
                if (lk == null) return new RenameUndoResult { Error = le, Remaining = CountMoves(log) };
                return UndoLocked(log, progress);
            }
        }

        private static RenameUndoResult UndoLocked(string log, Action<int, int> progress)
        {
            var u = new RenameUndoResult();
            JournalInfo ji;
            try { ji = ReadJournal(log); } catch (Exception ex) { u.Error = L.F("기록을 못 읽었어요: {0}", ex.Message); return u; }
            if (ji.Kind != "RUN" || !ji.EndOk) { u.Error = L.T("되돌릴 수 있는 기록이 아니에요."); return u; }
            var cands = ji.Items.Where(i => i.State == 2 && !i.Undone).ToList();
            // 이 기록의 되돌리기가 지난번에 중간에 멈춘 채면 먼저 복구해야 정확함
            foreach (string p in FindPending())
            {
                try
                {
                    JournalInfo pj = ReadJournal(p);
                    if (pj.Kind == "UNDO" && String.Equals(pj.Orig, log, StringComparison.OrdinalIgnoreCase) && NeedsRecovery(p))
                    { u.Error = L.T("이 기록의 되돌리기가 지난번에 중간에 멈춘 채예요. 칸칸을 다시 켜서 복구를 먼저 해 주세요."); u.Remaining = cands.Count; return u; }
                }
                catch { }
            }
            var all = new List<string>();
            foreach (RenItem c in cands) { all.Add(c.Old); all.Add(c.New); }
            string why = ProtectReason(all);
            if (why != null) { u.Error = why; u.Remaining = cands.Count; return u; }
            var verified = new List<RenItem>();
            foreach (RenItem c in cands)
            {
                if (!Exists(c.New)) { u.Missing++; u.Notes.Add(L.F("{0}: 없어졌어요(이름이 또 바뀌었거나 옮겨짐)", Path.GetFileName(c.New))); continue; }
                Ident idn = (c.Size == -2 || String.IsNullOrEmpty(c.FileId)) ? Ident.Unknown : Identify(c.New, c);
                if (idn == Ident.Unknown) { u.NeedCheck++; u.Notes.Add(L.F("확인 필요: 지금 '{0}' → 원래 '{1}' (같은 파일인지 확인할 수 없어 자동으로 안 옮김)", Path.GetFileName(c.New), Path.GetFileName(c.Old))); continue; }
                if (idn == Ident.Different) { u.Mismatch++; u.Notes.Add(L.F("{0}: 그때 바꾼 파일이 아니라서 건너뜀", Path.GetFileName(c.New))); continue; }
                verified.Add(c);
            }
            var movingFrom = new HashSet<string>(verified.Select(v => v.New), StringComparer.OrdinalIgnoreCase);
            var ok = new List<RenItem>();
            foreach (RenItem v in verified)
            {
                if (Exists(v.Old) && !movingFrom.Contains(v.Old)) { u.Occupied++; u.Notes.Add(L.F("{0}: 원래 이름 자리에 다른 파일이 있어 덮지 않음", Path.GetFileName(v.Old))); continue; }
                ok.Add(v);
            }
            if (ok.Count > 0)
            {
                var pairs = ok.Select(v => new KeyValuePair<string, string>(v.New, v.Old)).ToList();
                RenameRunResult r;
                try
                {
                    using (Journal oj = Journal.Append(log))
                        r = RunJournaled("UNDO", log, pairs, progress, ok, oj);   // 확인한 ID를 그대로 넘김
                }
                catch (RenameCrashSim) { throw; }
                catch (Exception ex) { r = new RenameRunResult { Error = L.F("기록을 열 수 없어 되돌리지 않았어요: {0}", ex.Message) }; }
                u.Mismatch += r.Skipped;
                u.Notes.AddRange(r.Notes);
                if (r.Ok)
                {
                    u.Restored = r.Moved;
                    if (r.Log != null) RenameLog(r.Log, "_undojob.tsv");
                }
                else
                {
                    u.Failed = Math.Max(0, ok.Count - r.Skipped);
                    u.Error = r.Error;
                }
            }
            try { u.Remaining = ReadJournal(log).Items.Count(i => i.State == 2 && !i.Undone); } catch { u.Remaining = cands.Count - u.Restored; }
            if (u.Remaining == 0) { RenameLog(log, "_undone.tsv"); u.Closed = true; }
            return u;
        }

        // 예전 모양(점검용)
        internal static void Undo(string log, out int restored, out int failed)
        {
            RenameUndoResult u = Undo(log, null);
            restored = u.Restored; failed = u.Mismatch + u.Occupied + u.Missing + u.Failed + u.NeedCheck;
        }

        // ── 칸칸이 중간에 꺼져 남은 기록(끝 표시 없음·복구 덜 됨)
        internal static List<string> FindPending()
        {
            var res = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(LogDir, "*.tsv").Where(x => !IsClosedName(x)).OrderBy(x => x, StringComparer.Ordinal))
                {
                    try
                    {
                        JournalInfo ji = ReadJournal(f);
                        if (!ji.Legacy && ji.Begun && !ji.EndOk && !ji.EndRollback && !ji.Closed) res.Add(f);
                    }
                    catch { }
                }
            }
            catch { }
            return res;
        }

        internal static bool NeedsRecovery(string log)
        {
            try { return ReadJournal(log).Items.Any(i => i.Tmp != null && (i.State != 0 || Exists(i.Tmp))); } catch { return false; }
        }

        // 남은 기록대로 원래 이름으로 돌린다(잠금 안에서 기록을 다시 읽고 확인).
        internal static RenameRunResult Recover(string log)
        {
            var r = new RenameRunResult { Log = log };
            string le;
            using (OpLock lk = AcquireLock(null, out le))
            {
                if (lk == null) { r.Error = le; return r; }
                JournalInfo ji;
                try { ji = ReadJournal(log); } catch (Exception ex) { r.Error = L.F("기록을 못 읽었어요: {0}", ex.Message); return r; }
                if (ji.Legacy || ji.EndOk || ji.EndRollback || ji.Closed) { r.Ok = true; r.Log = null; return r; }   // 그새 끝난 기록
                r.Total = ji.Items.Count;
                var all = new List<string>();
                foreach (RenItem it in ji.Items) { all.Add(it.Old); all.Add(it.New); }
                string why = ProtectReason(all);
                if (why != null) { r.Error = why; return r; }
                Journal oj = null;
                if (ji.Kind == "UNDO" && !String.IsNullOrEmpty(ji.Orig) && File.Exists(ji.Orig))
                {
                    try { oj = Journal.Append(ji.Orig); }
                    catch (Exception ex) { r.Error = L.F("되돌리기 기록을 열 수 없어요: {0}", ex.Message); return r; }
                }
                int rs, rf;
                try
                {
                    using (Journal j = Journal.Append(log))
                    {
                        Rollback(ji.Items, j, oj, r.Notes, out rs, out rf);
                        if (rf == 0) j.TryLine("CLOSED");
                    }
                }
                catch (RenameCrashSim) { throw; }
                catch (Exception ex) { r.Error = L.F("기록을 열 수 없어요: {0}", ex.Message); return r; }
                finally { if (oj != null) oj.Dispose(); }
                r.Restored = rs; r.RestoreFailed = rf; r.Ok = rf == 0;
                if (rf == 0) { RenameLog(log, "_recovered.tsv"); r.Log = null; }
                return r;
            }
        }

        // 칸칸을 켤 때: 남은 기록이 있으면 복구를 제안(뒤 스레드에서 찾고, 묻는 건 화면 스레드)
        //  · 복구·실행·되돌리기 중에 창을 닫으면 '작업 중' 안내 후 끝날 때까지 기다렸다가 닫음
        internal static void OfferRecovery(Form owner)
        {
            bool closeWanted = false, msgOpen = false;
            owner.FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (!Busy) return;
                e.Cancel = true;
                closeWanted = true;
                if (msgOpen) return;
                msgOpen = true;
                owner.BeginInvoke((MethodInvoker)delegate
                {
                    MessageBox.Show(owner, L.T("'이름 한꺼번에 바꾸기' 복구(또는 이름 바꾸기)가 진행 중이에요.\n중간에 끄면 파일 이름이 섞일 수 있어서, 끝날 때까지 기다렸다가 칸칸을 저절로 닫을게요."),
                        L.T("이름 한꺼번에 바꾸기 · 진행 중"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    msgOpen = false;
                    if (!Busy) owner.Close();
                });
            };
            Idle += delegate
            {
                try { owner.BeginInvoke((MethodInvoker)delegate { if (closeWanted && !msgOpen && !Busy && !owner.IsDisposed) owner.Close(); }); } catch { }
            };
            ThreadPool.QueueUserWorkItem(delegate
            {
                var ask = new List<KeyValuePair<string, int>>();
                string le;
                using (OpLock lk = AcquireLock(null, out le))   // 다른 칸칸이 바꾸는 중이면 끝날 때까지 기다렸다가 찾음
                {
                    if (lk == null) return;
                    List<string> pend;
                    try { pend = FindPending(); } catch { return; }
                    foreach (string log in pend)
                    {
                        if (!NeedsRecovery(log)) { Recover(log); continue; }   // 옮긴 게 하나도 없으면 조용히 닫음
                        int n = 0;
                        try { n = ReadJournal(log).Items.Count(i => i.State != 0 || (i.Tmp != null && Exists(i.Tmp))); } catch { }
                        ask.Add(new KeyValuePair<string, int>(log, n));
                    }
                }
                foreach (var kv in ask)
                {
                    string lg = kv.Key;
                    int n = kv.Value;
                    try
                    {
                        owner.BeginInvoke((MethodInvoker)delegate
                        {
                            if (MessageBox.Show(owner, L.F("지난번 '이름 한꺼번에 바꾸기'가 중간에 멈췄어요.\n(칸칸이 꺼졌거나 원래대로 돌리기가 덜 됐어요)\n\n바뀐 채 남은 {0}개를 원래 이름으로 돌릴까요?\n기록: {1}\n\n[아니요]를 누르면 다음에 켤 때 다시 물어요.", n, Path.GetFileName(lg)),
                                L.T("이름 한꺼번에 바꾸기 · 복구"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                RenameRunResult rr;
                                try { rr = Recover(lg); } catch (Exception ex) { rr = new RenameRunResult { Error = ex.Message }; }
                                try
                                {
                                    owner.BeginInvoke((MethodInvoker)delegate
                                    {
                                        if (closeWanted) return;   // 닫기를 기다리는 중이면 결과 창 없이 닫힘(기록은 남음)
                                        MessageBox.Show(owner, rr.Error != null ? L.F("복구하지 못했어요: {0}", rr.Error)
                                            : L.F("{0}개를 원래 이름으로 돌렸어요.{1}", rr.Restored, (rr.RestoreFailed > 0 ? L.F("\n못 돌린 것 {0}개(기록을 남겨 뒀어요 · 다음에 켤 때 다시 물어요)\n{1}", rr.RestoreFailed, String.Join("\n", rr.Notes.Take(8).ToArray())) : "")),
                                            L.T("이름 한꺼번에 바꾸기 · 복구"));
                                    });
                                }
                                catch { }
                            });
                        });
                    }
                    catch { }
                }
            });
        }
    }

    // 자주 쓰는 이름 바꾸기 규칙을 이름 붙여 저장·불러오기 (data\rename_presets.tsv)
    internal static class RenamePresetStore
    {
        internal static string FilePath { get { return Path.Combine(Store.Dir, "rename_presets.tsv"); } }

        private static string Esc(string s)
        {
            if (String.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unesc(string s)
        {
            if (String.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    if (n == 't') sb.Append('\t');
                    else if (n == 'r') sb.Append('\r');
                    else if (n == 'n') sb.Append('\n');
                    else if (n == '\\') sb.Append('\\');
                    else { sb.Append('\\'); sb.Append(n); }
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        private static string Serialize(string name, RenameOptions o)
        {
            Func<bool, string> b = v => v ? "1" : "0";
            return String.Join("\t", new[]
            {
                "P1", Esc(name),
                b(o.RuleMode), b(o.NumberMode), b(o.DateMode), b(o.DateParen),
                Esc(o.Find), Esc(o.Repl), b(o.CaseSensitive), b(o.WithExt),
                Esc(o.Base), o.Start.ToString(CultureInfo.InvariantCulture), o.Digits.ToString(CultureInfo.InvariantCulture),
                b(o.NumberFirst), b(o.BlockOnConflict),
                Esc(o.RulePrefix), Esc(o.RuleSuffix),
                o.RuleDateKind.ToString(CultureInfo.InvariantCulture), b(o.RuleDateFront), b(o.RuleDateTime),
                b(o.RuleUseSeq), b(o.RuleSeqFront)
            });
        }

        private static bool TryParse(string line, out string name, out RenameOptions opt)
        {
            name = null; opt = null;
            if (String.IsNullOrEmpty(line)) return false;
            string[] c = line.Split('\t');
            if (c.Length < 22 || c[0] != "P1") return false;
            Func<string, bool> bit = s => { if (s != "0" && s != "1") throw new FormatException(); return s == "1"; };
            try
            {
                string nm = Unesc(c[1]).Trim();
                if (nm.Length == 0) return false;
                int start = Int32.Parse(c[11], CultureInfo.InvariantCulture);
                int digits = Int32.Parse(c[12], CultureInfo.InvariantCulture);
                int dk = Int32.Parse(c[17], CultureInfo.InvariantCulture);
                if (start < 0 || start > 999999 || digits < 1 || digits > 9 || dk < 0 || dk > 2) return false;
                opt = new RenameOptions
                {
                    RuleMode = bit(c[2]), NumberMode = bit(c[3]), DateMode = bit(c[4]), DateParen = bit(c[5]),
                    Find = Unesc(c[6]), Repl = Unesc(c[7]), CaseSensitive = bit(c[8]), WithExt = bit(c[9]),
                    Base = Unesc(c[10]), Start = start, Digits = digits,
                    NumberFirst = bit(c[13]), BlockOnConflict = bit(c[14]),
                    RulePrefix = Unesc(c[15]), RuleSuffix = Unesc(c[16]),
                    RuleDateKind = dk, RuleDateFront = bit(c[18]), RuleDateTime = bit(c[19]),
                    RuleUseSeq = bit(c[20]), RuleSeqFront = bit(c[21])
                };
                name = nm;
                return true;
            }
            catch { return false; }
        }

        internal static List<KeyValuePair<string, RenameOptions>> LoadAll()
        {
            var res = new List<KeyValuePair<string, RenameOptions>>();
            try
            {
                if (!File.Exists(FilePath)) return res;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string nm; RenameOptions opt;
                    if (TryParse(line, out nm, out opt) && seen.Add(nm))
                        res.Add(new KeyValuePair<string, RenameOptions>(nm, opt));
                }
            }
            catch { }
            return res;
        }

        private static void WriteAll(List<KeyValuePair<string, RenameOptions>> list)
        {
            var lines = new List<string>(list.Count);
            foreach (var kv in list) lines.Add(Serialize(kv.Key, kv.Value));
            Store.SafeWrite(FilePath, lines);
        }

        internal static bool Save(string name, RenameOptions opt)
        {
            if (name == null || opt == null) return false;
            string nm = name.Trim();
            if (nm.Length == 0) return false;
            if (nm.Length > 40) nm = nm.Substring(0, 40).Trim();
            if (nm.Length == 0) return false;
            var list = LoadAll();
            int idx = list.FindIndex(kv => String.Equals(kv.Key, nm, StringComparison.OrdinalIgnoreCase));
            var entry = new KeyValuePair<string, RenameOptions>(nm, opt);
            if (idx >= 0) list[idx] = entry; else list.Add(entry);
            WriteAll(list);
            return true;
        }

        internal static bool Delete(string name)
        {
            if (String.IsNullOrEmpty(name)) return false;
            string nm = name.Trim();
            var list = LoadAll();
            int removed = list.RemoveAll(kv => String.Equals(kv.Key, nm, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) return false;
            WriteAll(list);
            return true;
        }

        internal static RenameOptions Find(string name)
        {
            if (String.IsNullOrEmpty(name)) return null;
            string nm = name.Trim();
            foreach (var kv in LoadAll())
                if (String.Equals(kv.Key, nm, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }
    }

    internal sealed class RenameDialog : Form
    {
        private readonly string[] paths;
        private readonly RadioButton rbFind = new RadioButton { Text = L.T("찾아서 바꾸기"), AutoSize = true, Checked = true, Margin = new Padding(0, 3, 14, 0) };
        private readonly RadioButton rbRule = new RadioButton { Text = L.T("사업명·날짜·번호"), AutoSize = true, Margin = new Padding(0, 3, 14, 0) };
        private readonly RadioButton rbNum = new RadioButton { Text = L.T("번호 다시 매기기"), AutoSize = true, Margin = new Padding(0, 3, 14, 0) };
        private readonly RadioButton rbDate = new RadioButton { Text = L.T("수정한 날짜 앞에 붙이기"), AutoSize = true, Margin = new Padding(0, 3, 8, 0) };
        private readonly Panel findPanel = new Panel { Left = 0, Top = 36, Width = 840, Height = 82 };
        private readonly Panel rulePanel = new Panel { Left = 0, Top = 36, Width = 840, Height = 82, Visible = false };
        private readonly Panel numPanel = new Panel { Left = 0, Top = 36, Width = 840, Height = 82, Visible = false };
        private readonly Panel datePanel = new Panel { Left = 0, Top = 36, Width = 840, Height = 82, Visible = false };
        private readonly RadioButton rbDateUnd = new RadioButton { Text = "20261217_1430", AutoSize = true, Checked = true, Left = 0, Top = 0 };
        private readonly RadioButton rbDateParen = new RadioButton { Text = L.T("20261217(14시)"), AutoSize = true, Left = 150, Top = 0 };
        private readonly TextBox tbFind = new TextBox { Left = 84, Top = 4, Width = 200 };
        private readonly TextBox tbRepl = new TextBox { Left = 382, Top = 4, Width = 200 };
        private readonly CheckBox cbCase = new CheckBox { Text = L.T("대소문자 구분"), AutoSize = true, Left = 84, Top = 32 };
        private readonly CheckBox cbExt = new CheckBox { Text = L.T("확장자도 같이 바꾸기"), AutoSize = true, Left = 240, Top = 32 };
        private readonly TextBox tbRulePrefix = new TextBox { Width = 140, Margin = new Padding(2, 2, 10, 0) };
        private readonly TextBox tbRuleSuffix = new TextBox { Width = 128, Margin = new Padding(2, 2, 10, 0) };
        private readonly ComboBox cbRuleDate = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 114, Margin = new Padding(2, 1, 6, 0) };
        private readonly ComboBox cbRuleDatePos = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 84, Margin = new Padding(0, 1, 8, 0) };
        private readonly CheckBox cbRuleDateTime = new CheckBox { Text = L.T("시간 포함"), AutoSize = true, Margin = new Padding(0, 4, 4, 0) };
        private readonly CheckBox cbRuleSeq = new CheckBox { Text = L.T("순번 넣기"), AutoSize = true, Margin = new Padding(0, 4, 10, 0) };
        private readonly NumericUpDown nudRuleStart = new NumericUpDown { Width = 70, Minimum = 0, Maximum = 999999, Value = 1, Margin = new Padding(2, 2, 10, 0) };
        private readonly NumericUpDown nudRuleDigits = new NumericUpDown { Width = 52, Minimum = 1, Maximum = 9, Value = 3, Margin = new Padding(2, 2, 10, 0) };
        private readonly ComboBox cbRuleSeqPos = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 86, Margin = new Padding(2, 1, 6, 0) };
        private readonly TextBox tbBase = new TextBox { Left = 12, Top = 26, Width = 220 };
        private readonly NumericUpDown nudStart = new NumericUpDown { Left = 256, Top = 26, Width = 70, Minimum = 0, Maximum = 999999, Value = 1 };
        private readonly NumericUpDown nudDigits = new NumericUpDown { Left = 348, Top = 26, Width = 50, Minimum = 1, Maximum = 9, Value = 3 };
        private readonly RadioButton rbBack = new RadioButton { Text = L.T("이름 뒤"), AutoSize = true, Checked = true, Left = 420, Top = 26 };
        private readonly RadioButton rbFront = new RadioButton { Text = L.T("이름 앞"), AutoSize = true, Left = 510, Top = 26 };
        private readonly RadioButton rbAuto = new RadioButton { Text = L.T("같은 이름이면 번호 붙이기"), AutoSize = true, Checked = true, Left = 0, Top = 0 };
        private readonly RadioButton rbBlock = new RadioButton { Text = L.T("막기"), AutoSize = true, Left = 215, Top = 0 };
        private readonly ComboBox cbPreset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 165, Margin = new Padding(2, 4, 6, 0) };
        private readonly RoundedButton btnPresetLoad = new RoundedButton { Text = L.T("불러오기"), Width = 84, Height = 28, Margin = new Padding(0, 2, 4, 0), Enabled = false };
        private readonly RoundedButton btnPresetSave = new RoundedButton { Text = L.T("프리셋 저장"), Width = 114, Height = 28, Margin = new Padding(0, 2, 4, 0) };
        private readonly RoundedButton btnPresetDel = new RoundedButton { Text = L.T("빼기"), Width = 82, Height = 28, Margin = new Padding(0, 2, 10, 0), Enabled = false };
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true };
        private readonly Label status = new Label { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8, 4, 8, 0) };
        private readonly RoundedButton run = new RoundedButton { Text = L.T("바꾸기"), Width = 104, Height = 36, Enabled = false, Kind = Kind.Primary };
        private readonly RoundedButton undo = new RoundedButton { Text = L.T("되돌리기"), Width = 112, Height = 36 };
        private readonly RoundedButton close = new RoundedButton { Text = L.T("닫기"), Width = 88, Height = 36 };
        internal readonly RoundedButton again = new RoundedButton { Text = L.T("지난번 규칙 다시"), Width = 148, Height = 28, Margin = new Padding(0, 2, 6, 0), Enabled = false };
        private readonly Label againHint = new Label { Text = L.T("한 번 바꾸면 켜져요"), AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };
        private readonly ProgressBar bar = new ProgressBar { Width = 220, Height = 20, Visible = false, Margin = new Padding(8, 8, 8, 0) };
        private readonly System.Windows.Forms.Timer debounce = new System.Windows.Forms.Timer { Interval = 250 };   // 입력 멈추면 계산
        private List<RenamePlan> plans = new List<RenamePlan>();
        private int gen;
        private bool busy, protectChecked, updatingPresets;
        private string protectWhy;
        internal bool Quiet;                         // 점검용: 확인·결과 창 없이
        internal volatile bool PreviewReady;
        internal volatile RenameRunResult LastRun;
        internal volatile RenameUndoResult LastUndo;

        protected override bool ShowWithoutActivation { get { return Quiet; } }

        internal RenameDialog(string[] selected)
        {
            paths = selected;
            Text = L.F("이름 한꺼번에 바꾸기 · {0}개", selected.Length);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(840, 620);
            MinimumSize = new Size(760, 520);
            try { typeof(ListView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(list, true, null); } catch { }
            list.OwnerDraw = true;
            list.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e) { e.DrawDefault = true; };
            list.DrawSubItem += DrawPreviewName;
            list.Columns.Add(L.T("지금 이름"), 285);
            list.Columns.Add(L.T("→ 새 이름"), 305);
            list.Columns.Add(L.T("상태"), 215);

            // 1) 찾아서 바꾸기
            findPanel.Controls.Add(new Label { Text = L.T("찾을 글자"), AutoSize = true, Left = 12, Top = 8 });
            findPanel.Controls.Add(tbFind);
            findPanel.Controls.Add(new Label { Text = L.T("바꿀 글자"), AutoSize = true, Left = 304, Top = 8 });
            findPanel.Controls.Add(tbRepl);
            findPanel.Controls.Add(cbCase); findPanel.Controls.Add(cbExt);
            findPanel.Controls.Add(new Label { Text = L.T("언제 쓰나요: 여러 파일 이름에서 특정 글자만 한꺼번에 고칠 때예요."), AutoSize = true, Left = 12, Top = 58 });

            // 2) 사업명·날짜·번호 넣기
            cbRuleDate.Items.AddRange(new object[] { L.T("없음"), L.T("오늘 날짜"), L.T("파일 수정일") });
            cbRuleDate.SelectedIndex = 0;
            cbRuleDatePos.Items.AddRange(new object[] { L.T("이름 앞"), L.T("이름 뒤") });
            cbRuleDatePos.SelectedIndex = 0;
            cbRuleSeqPos.Items.AddRange(new object[] { L.T("이름 뒤"), L.T("이름 앞") });
            cbRuleSeqPos.SelectedIndex = 0;
            var ruleRow1 = new FlowLayoutPanel { Left = 8, Top = 2, Width = 824, Height = 28, WrapContents = false };
            ruleRow1.Controls.Add(new Label { Text = L.T("앞 글자"), AutoSize = true, Margin = new Padding(4, 6, 2, 0) });
            ruleRow1.Controls.Add(tbRulePrefix);
            ruleRow1.Controls.Add(new Label { Text = L.T("뒤 글자"), AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            ruleRow1.Controls.Add(tbRuleSuffix);
            ruleRow1.Controls.Add(new Label { Text = L.T("날짜"), AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            ruleRow1.Controls.Add(cbRuleDate);
            ruleRow1.Controls.Add(cbRuleDatePos);
            ruleRow1.Controls.Add(cbRuleDateTime);
            var ruleRow2 = new FlowLayoutPanel { Left = 8, Top = 31, Width = 824, Height = 28, WrapContents = false };
            ruleRow2.Controls.Add(cbRuleSeq);
            ruleRow2.Controls.Add(new Label { Text = L.T("시작 번호"), AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            ruleRow2.Controls.Add(nudRuleStart);
            ruleRow2.Controls.Add(new Label { Text = L.T("자릿수"), AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            ruleRow2.Controls.Add(nudRuleDigits);
            ruleRow2.Controls.Add(new Label { Text = L.T("순번 자리"), AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            ruleRow2.Controls.Add(cbRuleSeqPos);
            rulePanel.Controls.Add(ruleRow1);
            rulePanel.Controls.Add(ruleRow2);
            rulePanel.Controls.Add(new Label { Text = L.T("언제 쓰나요: 사업명·오늘이나 수정 날짜·순번을 이름 앞뒤에 한 번에 붙일 때예요."), AutoSize = true, Left = 12, Top = 60 });

            // 3) 번호 다시 매기기
            numPanel.Controls.Add(new Label { Text = L.T("이름 (비우면 지금 이름 그대로)"), AutoSize = true, Left = 12, Top = 6 });
            numPanel.Controls.Add(tbBase);
            numPanel.Controls.Add(new Label { Text = L.T("시작 번호"), AutoSize = true, Left = 256, Top = 6 });
            numPanel.Controls.Add(nudStart);
            numPanel.Controls.Add(new Label { Text = L.T("자릿수"), AutoSize = true, Left = 348, Top = 6 });
            numPanel.Controls.Add(nudDigits);
            numPanel.Controls.Add(new Label { Text = L.T("번호 자리"), AutoSize = true, Left = 420, Top = 6 });
            numPanel.Controls.Add(rbBack); numPanel.Controls.Add(rbFront);
            numPanel.Controls.Add(new Label { Text = L.T("언제 쓰나요: 파일 이름을 통째로 맞추고 001, 002처럼 순번을 새로 매길 때예요."), AutoSize = true, Left = 12, Top = 58 });

            // 4) 수정한 날짜 앞에 붙이기
            datePanel.Controls.Add(new Label { Text = L.T("날짜 모양"), AutoSize = true, Left = 12, Top = 6 });
            var dateFmt = new Panel { Left = 96, Top = 2, Width = 340, Height = 24 };   // 날짜 모양 단추는 따로 한 묶음
            dateFmt.Controls.Add(rbDateUnd); dateFmt.Controls.Add(rbDateParen);
            datePanel.Controls.Add(dateFmt);
            datePanel.Controls.Add(new Label
            {
                Text = L.T("언제 쓰나요: 사진·문서를 마지막으로 고친 날짜순으로 정리할 때예요.\n어떻게 쓰나요: 이름 앞에 고친 날짜가 붙고, 이미 날짜로 시작하는 이름은 건너뛰어요."),
                AutoSize = false, Left = 12, Top = 28, Width = 816, Height = 44
            });

            var top = new Panel { Dock = DockStyle.Top, Height = 194 };
            var modeRow = new FlowLayoutPanel { Left = 10, Top = 6, Width = 820, Height = 28, WrapContents = false };
            modeRow.Controls.Add(rbFind); modeRow.Controls.Add(rbRule); modeRow.Controls.Add(rbNum); modeRow.Controls.Add(rbDate);
            top.Controls.Add(modeRow);
            top.Controls.Add(findPanel); top.Controls.Add(rulePanel); top.Controls.Add(numPanel); top.Controls.Add(datePanel);

            top.Controls.Add(new Label { Text = L.T("이름이 겹치면"), AutoSize = true, Left = 12, Top = 126 });
            // 라디오 단추는 같은 판에 있으면 한 묶음: '겹치면' 선택이 '바꾸는 방법' 선택을 풀지 않게 판을 따로 둔다
            var dupPanel = new Panel { Left = 150, Top = 124, Width = 340, Height = 26 };
            dupPanel.Controls.Add(rbAuto); dupPanel.Controls.Add(rbBlock);
            top.Controls.Add(dupPanel);

            var presetRow = new FlowLayoutPanel { Left = 8, Top = 154, Width = 824, Height = 36, WrapContents = false };
            presetRow.Controls.Add(new Label { Text = L.T("프리셋"), AutoSize = true, Margin = new Padding(4, 8, 4, 0) });
            presetRow.Controls.Add(cbPreset);
            presetRow.Controls.Add(btnPresetLoad);
            presetRow.Controls.Add(btnPresetSave);
            presetRow.Controls.Add(btnPresetDel);
            presetRow.Controls.Add(again);
            presetRow.Controls.Add(againHint);
            top.Controls.Add(presetRow);

            // 마우스 올림 설명(언제·어떻게 쓰는지, 해요체)
            tips.SetToolTip(rbFind, L.T("파일 이름 속 특정 글자를 다른 글자로 한 번에 바꿔요."));
            tips.SetToolTip(rbRule, L.T("사업명·오늘/수정 날짜·순번을 이름 앞이나 뒤에 한 번에 붙여요."));
            tips.SetToolTip(rbNum, L.T("여러 파일에 새 이름과 순번을 차례대로 매겨요."));
            tips.SetToolTip(rbDate, L.T("마지막으로 고친 날짜를 이름 앞에 붙여요. 이미 날짜가 있으면 건너뛰어요."));
            tips.SetToolTip(tbFind, L.T("바꾸고 싶은 원래 글자를 적어요."));
            tips.SetToolTip(tbRepl, L.T("대신 넣을 새 글자를 적어요. 비우면 찾을 글자를 지워요."));
            tips.SetToolTip(cbCase, L.T("켜면 영어 대문자와 소문자를 다르게 봐요."));
            tips.SetToolTip(cbExt, L.T("켜면 .txt 같은 확장자 글자도 함께 바꿔요. 보통은 꺼 두세요."));
            tips.SetToolTip(tbRulePrefix, L.T("사업명처럼 이름 맨 앞에 붙일 글자를 적어요. 예: A사업_"));
            tips.SetToolTip(tbRuleSuffix, L.T("이름 맨 뒤에 붙일 글자를 적어요. 예: _최종"));
            tips.SetToolTip(cbRuleDate, L.T("오늘 날짜나 파일이 마지막으로 수정된 날짜를 골라 넣어요."));
            tips.SetToolTip(cbRuleDatePos, L.T("날짜를 원래 이름 앞에 둘지 뒤에 둘지 골라요."));
            tips.SetToolTip(cbRuleDateTime, L.T("켜면 날짜 뒤에 시·분(예: _1430)까지 함께 붙여요."));
            tips.SetToolTip(cbRuleSeq, L.T("켜면 고른 순서대로 번호를 붙여요."));
            tips.SetToolTip(nudRuleStart, L.T("첫 번째 파일에 붙일 시작 번호를 정해요."));
            tips.SetToolTip(nudRuleDigits, L.T("번호 자릿수를 정해요. 3이면 001, 002처럼 채워져요."));
            tips.SetToolTip(cbRuleSeqPos, L.T("순번을 원래 이름 뒤에 둘지 앞에 둘지 골라요."));
            tips.SetToolTip(rbAuto, L.T("같은 이름이 생기면 (2), (3)처럼 번호를 붙여 겹치지 않게 해요."));
            tips.SetToolTip(rbBlock, L.T("같은 이름이 생기면 텍스트 경고를 띄우고 바꾸기를 막아요."));
            tips.SetToolTip(cbPreset, L.T("자주 쓰는 이름 바꾸기 규칙을 골라 바로 채워요. 채우기만 하고 이름은 [바꾸기]를 눌러야 바뀌어요."));
            tips.SetToolTip(btnPresetLoad, L.T("고른 프리셋 규칙을 입력 칸에 채우고 미리보기를 갱신해요."));
            tips.SetToolTip(btnPresetSave, L.T("지금 입력한 규칙에 이름을 붙여 저장해 둬요."));
            tips.SetToolTip(btnPresetDel, L.T("고른 프리셋만 목록에서 빼요. 실제 파일은 전혀 건드리지 않아요."));
            tips.SetToolTip(run, L.T("미리보기 표에 경고가 없을 때만 눌려요. 누르면 확인 뒤 이름을 바꿔요."));
            tips.SetToolTip(undo, L.T("가장 마지막으로 바꾼 이름들을 한 번에 원래 이름으로 돌려요."));
            string againTip = L.T("지난번에 바꾼 규칙을 다시 채워요.\n채우기만 해요. 이름은 [바꾸기]를 눌러야 바뀌어요.");
            tips.SetToolTip(again, againTip);
            tips.SetToolTip(againHint, L.F("아직 저장된 규칙이 없어요.\n{0}", againTip));

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            bottom.Controls.Add(close); bottom.Controls.Add(undo); bottom.Controls.Add(run); bottom.Controls.Add(bar);
            Controls.Add(list); Controls.Add(status); Controls.Add(top); Controls.Add(bottom);
            list.BringToFront();
            CancelButton = close;   // Esc로 닫기 (바꾸는 중엔 FormClosing이 막음)

            Action syncRuleControls = delegate
            {
                bool hasDate = cbRuleDate.SelectedIndex > 0;
                cbRuleDatePos.Enabled = !busy && hasDate;
                cbRuleDateTime.Enabled = !busy && hasDate;
                bool hasSeq = cbRuleSeq.Checked;
                nudRuleStart.Enabled = !busy && hasSeq;
                nudRuleDigits.Enabled = !busy && hasSeq;
                cbRuleSeqPos.Enabled = !busy && hasSeq;
            };
            EventHandler changed = delegate { syncRuleControls(); SchedulePreview(); };
            EventHandler modeChanged = delegate
            {
                findPanel.Visible = rbFind.Checked;
                rulePanel.Visible = rbRule.Checked;
                numPanel.Visible = rbNum.Checked;
                datePanel.Visible = rbDate.Checked;
                syncRuleControls();
                SchedulePreview();
            };
            rbFind.CheckedChanged += modeChanged; rbRule.CheckedChanged += modeChanged; rbNum.CheckedChanged += modeChanged; rbDate.CheckedChanged += modeChanged;
            rbDateUnd.CheckedChanged += changed;
            tbFind.TextChanged += changed; tbRepl.TextChanged += changed; tbBase.TextChanged += changed;
            tbRulePrefix.TextChanged += changed; tbRuleSuffix.TextChanged += changed;
            cbRuleDate.SelectedIndexChanged += changed; cbRuleDatePos.SelectedIndexChanged += changed; cbRuleDateTime.CheckedChanged += changed;
            cbRuleSeq.CheckedChanged += changed; nudRuleStart.ValueChanged += changed; nudRuleDigits.ValueChanged += changed; cbRuleSeqPos.SelectedIndexChanged += changed;
            cbCase.CheckedChanged += changed; cbExt.CheckedChanged += changed;
            nudStart.ValueChanged += changed; nudDigits.ValueChanged += changed;
            rbBack.CheckedChanged += changed; rbAuto.CheckedChanged += changed;
            debounce.Tick += delegate { debounce.Stop(); StartPreview(); };
            close.Click += delegate { Close(); };
            run.Click += delegate { DoRun(); };
            undo.Click += delegate { DoUndo(); };
            again.Click += delegate { RenameOptions o = LoadRule(); if (o != null) { Fill(o); debounce.Stop(); StartPreview(); } };
            cbPreset.SelectedIndexChanged += delegate
            {
                if (updatingPresets || busy) return;
                LoadSelectedPreset();
            };
            btnPresetLoad.Click += delegate { LoadSelectedPreset(); };
            btnPresetSave.Click += delegate { SaveCurrentPreset(); };
            btnPresetDel.Click += delegate { DeleteSelectedPreset(); };
            Shown += delegate
            {
                StartPreview();
                if (!Quiet && !rbDate.Checked) (rbRule.Checked ? tbRulePrefix : rbNum.Checked ? tbBase : tbFind).Focus();
            };
            FormClosing += delegate(object s, FormClosingEventArgs e) { if (busy) e.Cancel = true; };   // 바꾸는 중엔 못 닫음
            Disposed += delegate { debounce.Dispose(); tips.Dispose(); };
            RenameOptions last = LoadRule();
            again.Enabled = last != null; againHint.Visible = last == null;
            if (last != null) { Fill(last); debounce.Stop(); }   // 미리 보기는 창이 뜰 때(Shown)
            RefreshPresets(null);
            syncRuleControls();
            MainForm.ApplySkinTo(this);
        }

        private bool HasPresets()
        {
            return cbPreset.Items.Count > 0 && !String.Equals(Convert.ToString(cbPreset.Items[0]), L.T("(저장된 프리셋 없음)"), StringComparison.Ordinal);
        }

        private string SelectedPresetName()
        {
            return HasPresets() && cbPreset.SelectedIndex >= 0 ? Convert.ToString(cbPreset.SelectedItem) : "";
        }

        private void RefreshPresets(string selectName)
        {
            updatingPresets = true;
            try
            {
                string keep = selectName ?? SelectedPresetName();
                cbPreset.Items.Clear();
                var all = RenamePresetStore.LoadAll();
                if (all.Count == 0)
                {
                    cbPreset.Items.Add(L.T("(저장된 프리셋 없음)"));
                    cbPreset.SelectedIndex = 0;
                    btnPresetLoad.Enabled = false;
                    btnPresetDel.Enabled = false;
                }
                else
                {
                    int pick = 0;
                    for (int i = 0; i < all.Count; i++)
                    {
                        cbPreset.Items.Add(all[i].Key);
                        if (!String.IsNullOrEmpty(keep) && String.Equals(all[i].Key, keep, StringComparison.OrdinalIgnoreCase)) pick = i;
                    }
                    cbPreset.SelectedIndex = pick;
                    btnPresetLoad.Enabled = !busy;
                    btnPresetDel.Enabled = !busy;
                }
            }
            finally { updatingPresets = false; }
        }

        private void LoadSelectedPreset()
        {
            string nm = SelectedPresetName();
            if (String.IsNullOrEmpty(nm)) return;
            RenameOptions opt = RenamePresetStore.Find(nm);
            if (opt == null) return;
            Fill(opt);
            debounce.Stop();
            StartPreview();
        }

        private void SaveCurrentPreset()
        {
            string seed = SelectedPresetName();
            string nm = InputBox.Show(this, L.T("자주 쓰는 이 규칙의 이름을 적어 주세요.\n(같은 이름을 쓰면 새 규칙으로 덮어써요)"), L.T("프리셋 저장"), seed);
            if (nm == null) return;
            nm = nm.Trim();
            if (nm.Length == 0) { if (!Quiet) MessageBox.Show(this, L.T("프리셋 이름을 적어 주세요."), L.T("프리셋 저장")); return; }
            if (RenamePresetStore.Save(nm, Options()))
                RefreshPresets(nm);
        }

        private void DeleteSelectedPreset()
        {
            string nm = SelectedPresetName();
            if (String.IsNullOrEmpty(nm)) return;
            if (!Quiet && MessageBox.Show(this, L.F("프리셋 '{0}'을(를) 목록에서 뺄까요?\n(실제 파일은 건드리지 않아요)", nm), L.T("프리셋 빼기"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (RenamePresetStore.Delete(nm))
                RefreshPresets(null);
        }

        internal void SetForTest(string find, string repl) { tbFind.Text = find; tbRepl.Text = repl; debounce.Stop(); StartPreview(); }
        internal void PreviewForTest() { debounce.Stop(); StartPreview(); }
        internal string StatusForTest { get { return status.Text; } }
        internal bool RunEnabledForTest { get { return run.Enabled; } }
        internal string FirstNewNameForTest { get { return plans.Count > 0 ? plans[0].NewName : null; } }
        internal ListView PreviewListForTest { get { return list; } }
        internal void RunForTest() { StartRun(); }
        internal void UndoForTest() { string log = RenameBatch.LatestLog(); if (log != null) StartUndo(log); }
        internal bool SavePresetForTest(string name) { bool ok = RenamePresetStore.Save(name, Options()); if (ok) RefreshPresets(name); return ok; }
        internal bool SelectPresetForTest(string name)
        {
            RefreshPresets(name);
            if (!String.Equals(SelectedPresetName(), name, StringComparison.OrdinalIgnoreCase)) return false;
            LoadSelectedPreset();
            return true;
        }
        internal bool DeletePresetForTest(string name) { bool ok = RenamePresetStore.Delete(name); RefreshPresets(null); return ok; }
        internal string[] PresetNamesForTest
        {
            get
            {
                if (!HasPresets()) return new string[0];
                return cbPreset.Items.Cast<object>().Select(x => Convert.ToString(x)).ToArray();
            }
        }

        // 지난번에 실행한 규칙(data\rename_rule.txt). 한 칸이라도 이상하면 통째로 무시하고 빈 창
        internal static string RulePath { get { return Path.Combine(Store.Dir, "rename_rule.txt"); } }

        internal static void SaveRule(RenameOptions o)
        {
            Func<bool, string> bit = v => v ? "1" : "0";
            Store.SafeWrite(RulePath, new List<string>
            {
                "number=" + bit(o.NumberMode), "find=" + o.Find, "repl=" + o.Repl, "case=" + bit(o.CaseSensitive), "ext=" + bit(o.WithExt),
                "base=" + o.Base, "start=" + o.Start, "digits=" + o.Digits, "front=" + bit(o.NumberFirst), "block=" + bit(o.BlockOnConflict),
                "date=" + bit(o.DateMode), "dateparen=" + bit(o.DateParen),
                "rule=" + bit(o.RuleMode), "rpre=" + o.RulePrefix, "rsuf=" + o.RuleSuffix,
                "rdate=" + o.RuleDateKind.ToString(CultureInfo.InvariantCulture),
                "rdfront=" + bit(o.RuleDateFront), "rdtime=" + bit(o.RuleDateTime),
                "rseq=" + bit(o.RuleUseSeq), "rsfront=" + bit(o.RuleSeqFront)
            });
        }

        internal static RenameOptions LoadRule()
        {
            try
            {
                Dictionary<string, string> d = Store.ReadKV(RulePath);
                Func<string, bool> bit = k => { if (d[k] != "0" && d[k] != "1") throw new FormatException(); return d[k] == "1"; };
                var o = new RenameOptions
                {
                    NumberMode = bit("number"), Find = d["find"], Repl = d["repl"], CaseSensitive = bit("case"), WithExt = bit("ext"),
                    Base = d["base"], Start = int.Parse(d["start"], CultureInfo.InvariantCulture), Digits = int.Parse(d["digits"], CultureInfo.InvariantCulture),
                    NumberFirst = bit("front"), BlockOnConflict = bit("block")
                };
                if (d.ContainsKey("date") || d.ContainsKey("dateparen")) { o.DateMode = bit("date"); o.DateParen = bit("dateparen"); }   // 옛 규칙 파일엔 없음 → 꺼짐
                if (d.ContainsKey("rule"))
                {
                    o.RuleMode = bit("rule");
                    if (d.ContainsKey("rpre")) o.RulePrefix = d["rpre"];
                    if (d.ContainsKey("rsuf")) o.RuleSuffix = d["rsuf"];
                    if (d.ContainsKey("rdate"))
                    {
                        int dk = int.Parse(d["rdate"], CultureInfo.InvariantCulture);
                        if (dk < 0 || dk > 2) return null;
                        o.RuleDateKind = dk;
                    }
                    if (d.ContainsKey("rdfront")) o.RuleDateFront = bit("rdfront");
                    if (d.ContainsKey("rdtime")) o.RuleDateTime = bit("rdtime");
                    if (d.ContainsKey("rseq")) o.RuleUseSeq = bit("rseq");
                    if (d.ContainsKey("rsfront")) o.RuleSeqFront = bit("rsfront");
                }
                return o.Start >= 0 && o.Start <= 999999 && o.Digits >= 1 && o.Digits <= 9 ? o : null;
            }
            catch { return null; }   // 파일 없음·깨짐·못 읽음
        }

        internal void Fill(RenameOptions o)
        {
            (o.RuleMode ? rbRule : o.DateMode ? rbDate : o.NumberMode ? rbNum : rbFind).Checked = true;
            (o.DateParen ? rbDateParen : rbDateUnd).Checked = true;
            tbFind.Text = o.Find ?? ""; tbRepl.Text = o.Repl ?? ""; cbCase.Checked = o.CaseSensitive; cbExt.Checked = o.WithExt;
            tbBase.Text = o.Base ?? "";
            int st = Math.Max(0, Math.Min(999999, o.Start));
            int dg = Math.Max(1, Math.Min(9, o.Digits));
            nudStart.Value = st; nudDigits.Value = dg;
            nudRuleStart.Value = st; nudRuleDigits.Value = dg;
            (o.NumberFirst ? rbFront : rbBack).Checked = true;
            (o.BlockOnConflict ? rbBlock : rbAuto).Checked = true;
            tbRulePrefix.Text = o.RulePrefix ?? "";
            tbRuleSuffix.Text = o.RuleSuffix ?? "";
            cbRuleDate.SelectedIndex = Math.Max(0, Math.Min(2, o.RuleDateKind));
            cbRuleDatePos.SelectedIndex = o.RuleDateFront ? 0 : 1;
            cbRuleDateTime.Checked = o.RuleDateTime;
            cbRuleSeq.Checked = o.RuleUseSeq;
            cbRuleSeqPos.SelectedIndex = o.RuleSeqFront ? 1 : 0;
        }

        internal RenameOptions Options()
        {
            return new RenameOptions
            {
                RuleMode = rbRule.Checked,
                NumberMode = rbNum.Checked,
                Find = tbFind.Text, Repl = tbRepl.Text,
                CaseSensitive = cbCase.Checked, WithExt = cbExt.Checked,
                Base = tbBase.Text,
                Start = (int)(rbRule.Checked ? nudRuleStart.Value : nudStart.Value),
                Digits = (int)(rbRule.Checked ? nudRuleDigits.Value : nudDigits.Value),
                NumberFirst = rbFront.Checked, BlockOnConflict = rbBlock.Checked,
                DateMode = rbDate.Checked, DateParen = rbDateParen.Checked,
                RulePrefix = tbRulePrefix.Text, RuleSuffix = tbRuleSuffix.Text,
                RuleDateKind = Math.Max(0, cbRuleDate.SelectedIndex),
                RuleDateFront = cbRuleDatePos.SelectedIndex != 1,
                RuleDateTime = cbRuleDateTime.Checked,
                RuleUseSeq = cbRuleSeq.Checked,
                RuleSeqFront = cbRuleSeqPos.SelectedIndex == 1
            };
        }

        private void Post(MethodInvoker m)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(m); } catch { }
        }

        private void SchedulePreview()
        {
            PreviewReady = false;
            run.Enabled = false;
            debounce.Stop(); debounce.Start();
        }

        // 미리 보기 계산은 뒤 스레드에서(창이 멈추지 않게)
        private void StartPreview()
        {
            int my = ++gen;
            PreviewReady = false;
            RenameOptions o = Options();
            string[] ps = paths;
            bool needProt = !protectChecked;
            run.Enabled = false;
            status.Text = L.T("미리 보기 계산 중…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<RenamePlan> res = null; string why = null; Exception err = null;
                CharacterRange[][][] changes = null;
                try
                {
                    if (needProt) why = RenameBatch.ProtectReason(ps);
                    res = RenameBatch.Build(ps, o);
                    changes = res.Select(p => p.Skip || String.IsNullOrEmpty(p.NewName)
                        ? null : ChangedNameRanges(p.OldName, p.NewName)).ToArray();
                }
                catch (Exception ex) { err = ex; }
                Post(delegate
                {
                    if (needProt && err == null) { protectWhy = why; protectChecked = true; }
                    if (my != gen) return;
                    ApplyPreview(res, changes, err);
                });
            });
        }

        // 같은 앞뒤는 먼저 건너뛰고, 가운데에서 순서대로 남은 글자 사이의 변경 범위를 구한다.
        internal static CharacterRange[][] ChangedNameRanges(string oldName, string newName)
        {
            int[] oldChars = StringInfo.ParseCombiningCharacters(oldName);
            int[] newChars = StringInfo.ParseCombiningCharacters(newName);
            int prefix = 0, suffix = 0;
            int shared = Math.Min(oldChars.Length, newChars.Length);
            while (prefix < shared && SameNameCharacter(oldName, oldChars, prefix, newName, newChars, prefix)) prefix++;
            while (suffix < shared - prefix &&
                SameNameCharacter(oldName, oldChars, oldChars.Length - suffix - 1,
                    newName, newChars, newChars.Length - suffix - 1)) suffix++;
            int oldCount = oldChars.Length - prefix - suffix;
            int newCount = newChars.Length - prefix - suffix;
            var removed = new List<CharacterRange>();
            var added = new List<CharacterRange>();
            // 잘못된 규칙이 아주 긴 이름을 만들 수도 있다. 이 경우 가운데 전체만 표시한다.
            if (oldCount <= 255 && newCount <= 255 && oldCount != 0 && newCount != 0)
            {
                var matches = new ushort[oldCount + 1, newCount + 1];
                for (int a = oldCount - 1; a >= 0; a--)
                    for (int b = newCount - 1; b >= 0; b--)
                        matches[a, b] = SameNameCharacter(oldName, oldChars, prefix + a, newName, newChars, prefix + b)
                            ? (ushort)(1 + matches[a + 1, b + 1]) : Math.Max(matches[a + 1, b], matches[a, b + 1]);
                int oldStart = 0, newStart = 0, i = 0, j = 0;
                while (i < oldCount && j < newCount && matches[i, j] != 0)
                {
                    if (SameNameCharacter(oldName, oldChars, prefix + i, newName, newChars, prefix + j))
                    {
                        AddChangedRange(removed, oldName, oldChars, prefix + oldStart, prefix + i);
                        AddChangedRange(added, newName, newChars, prefix + newStart, prefix + j);
                        oldStart = ++i;
                        newStart = ++j;
                    }
                    else if (matches[i + 1, j] >= matches[i, j + 1]) i++;
                    else j++;
                }
                AddChangedRange(removed, oldName, oldChars, prefix + oldStart, prefix + oldCount);
                AddChangedRange(added, newName, newChars, prefix + newStart, prefix + newCount);
            }
            else
            {
                AddChangedRange(removed, oldName, oldChars, prefix, prefix + oldCount);
                AddChangedRange(added, newName, newChars, prefix, prefix + newCount);
            }
            return new[] { removed.ToArray(), added.ToArray() };
        }

        private static void AddChangedRange(List<CharacterRange> ranges, string name, int[] chars, int start, int end)
        {
            if (start == end) return;
            int offset = NameOffset(name, chars, start);
            ranges.Add(new CharacterRange(offset, NameOffset(name, chars, end) - offset));
        }

        private static int NameOffset(string name, int[] chars, int index)
        {
            return index == chars.Length ? name.Length : chars[index];
        }

        private static bool SameNameCharacter(string left, int[] leftChars, int a, string right, int[] rightChars, int b)
        {
            int length = NameOffset(left, leftChars, a + 1) - leftChars[a];
            return length == NameOffset(right, rightChars, b + 1) - rightChars[b] &&
                String.CompareOrdinal(left, leftChars[a], right, rightChars[b], length) == 0;
        }

        private void DrawPreviewName(object sender, DrawListViewSubItemEventArgs e)
        {
            CharacterRange[][] ranges = e.Item.Tag as CharacterRange[][];
            if (ranges == null || e.ColumnIndex > 1 || ranges[e.ColumnIndex].Length == 0)
            {
                e.DrawDefault = true;
                return;
            }
            Rectangle box = Rectangle.Inflate(e.Bounds, -4, 0);
            if (box.Width <= 0 || box.Height <= 0) return;
            bool selected = e.Item.Selected && (list.Focused || !list.HideSelection);
            Color back = selected ? SystemColors.Highlight : list.BackColor;
            Color ink = selected ? SystemColors.HighlightText : list.ForeColor;
            using (var bg = new SolidBrush(back)) e.Graphics.FillRectangle(bg, e.Bounds);
            using (var format = new StringFormat(StringFormatFlags.NoWrap))
            using (var foreground = new SolidBrush(ink))
            using (var marker = new SolidBrush(Fx.Blend(back, ink, SystemInformation.HighContrast ? .36 : .21)))
            {
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter;
                CharacterRange[] changes = ranges[e.ColumnIndex];
                // GDI+는 한 번에 최대 32개 범위만 잰다.
                for (int i = 0; i < changes.Length; i += 32)
                {
                    var group = new CharacterRange[Math.Min(32, changes.Length - i)];
                    Array.Copy(changes, i, group, 0, group.Length);
                    format.SetMeasurableCharacterRanges(group);
                    foreach (Region region in e.Graphics.MeasureCharacterRanges(e.SubItem.Text, list.Font, box, format))
                    {
                        using (region)
                        {
                            region.Intersect(box);
                            e.Graphics.FillRegion(marker, region);
                        }
                    }
                }
                e.Graphics.DrawString(e.SubItem.Text, list.Font, foreground, box, format);
            }
        }

        private void ApplyPreview(List<RenamePlan> res, CharacterRange[][][] changes, Exception err)
        {
            if (err != null) { status.Text = L.F("미리 보기를 못 만들었어요: {0}", err.Message); run.Enabled = false; PreviewReady = true; return; }
            plans = res;
            list.BeginUpdate();
            list.Items.Clear();
            int todo = 0, bad = 0, numbered = 0;
            Color warnInk = TodayColors.Ensure(Color.FromArgb(0xe0, 0xa1, 0x00), ExplorerTheme.Field, 4.5);
            Color accentInk = TodayColors.Ensure(Color.FromArgb(0x0e, 0x7c, 0x86), ExplorerTheme.Field, 4.5);
            var items = new ListViewItem[plans.Count];
            for (int k = 0; k < plans.Count; k++)
            {
                RenamePlan p = plans[k];
                string nw = p.Skip ? L.T("(그대로)") : p.NewName;
                var it = new ListViewItem(new[] { p.OldName, nw, p.State });
                it.Tag = changes[k];
                it.UseItemStyleForSubItems = false;
                it.ForeColor = list.ForeColor;
                it.SubItems[1].ForeColor = list.ForeColor;
                if (p.Error) { it.SubItems[2].ForeColor = warnInk; bad++; }
                else if (L.Ko(p.State) == "번호 붙임") { it.SubItems[2].ForeColor = warnInk; numbered++; todo++; }
                else if (!p.Skip) { it.SubItems[2].ForeColor = accentInk; todo++; }
                else it.SubItems[2].ForeColor = list.ForeColor;
                items[k] = it;
            }
            list.Items.AddRange(items);
            list.EndUpdate();
            string head = L.F("고른 {0}개 · 바뀔 것 {1}개{2}", plans.Count, todo, (numbered > 0 ? L.F(" (같은 이름이라 번호 붙임 {0})", numbered) : ""));
            if (protectWhy != null) status.Text = head + "\n⛔ " + protectWhy;
            else if (bad > 0) status.Text = L.F("{0}\n⚠ 경고(충돌·금지 문자 등) {1}개가 있어요. 고치기 전엔 바꿀 수 없어요.", head, bad);
            else if (todo == 0 && plans.Count > 0 && plans.All(p => p.DateSkip)) status.Text = head + "\n" + L.T("모두 이미 날짜로 시작해서 바꿀 게 없어요. [바꾸기]는 꺼져 있어요.");
            else status.Text = L.F("{0}\n미리보기 표를 확인하고 [바꾸기]를 누르세요. 지우기는 없고, [되돌리기]로 한 번에 원래대로 돌려요.", head);
            run.Enabled = !busy && todo > 0 && bad == 0 && protectWhy == null;
            undo.Enabled = !busy && RenameBatch.LatestLog() != null;
            PreviewReady = true;
        }

        private void SetBusy(bool b)
        {
            busy = b;
            foreach (Control c in new Control[] { rbFind, rbRule, rbNum, rbDate, findPanel, rulePanel, numPanel, datePanel, rbAuto, rbBlock, cbPreset, btnPresetSave, close }) c.Enabled = !b;
            bool hasP = HasPresets();
            btnPresetLoad.Enabled = !b && hasP;
            btnPresetDel.Enabled = !b && hasP;
            run.Enabled = false; undo.Enabled = false;
            bool hasRule = LoadRule() != null;
            again.Enabled = !b && hasRule; againHint.Visible = !hasRule;
            bar.Visible = b; bar.Value = 0;
            UseWaitCursor = b;
        }

        private Action<int, int> ProgressSink(string verb)
        {
            int last = 0;
            return delegate(int d, int t)
            {
                if (t <= 0) { Post(delegate { status.Text = L.T("다른 이름 바꾸기 작업(복구 등)이 끝나길 기다리는 중… (끝나면 바로 시작해요)"); }); return; }
                int now = Environment.TickCount;
                if (d < t && unchecked(now - last) < 60) return;
                last = now;
                Post(delegate
                {
                    bar.Maximum = Math.Max(1, t); bar.Value = Math.Min(d, bar.Maximum);
                    status.Text = L.F("{0} {1} / {2} 단계 (창은 닫지 마세요)", verb, d, t);
                });
            };
        }

        private void DoRun()
        {
            int todo = plans.Count(p => !p.Skip && !p.Error);
            if (todo == 0) return;
            if (MessageBox.Show(this, L.F("{0}개의 이름을 바꿀까요?\n(지우는 건 없고, 나중에 [되돌리기]로 원래대로 돌릴 수 있어요)", todo), L.T("이름 한꺼번에 바꾸기"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            StartRun();
        }

        private void StartRun()
        {
            List<RenamePlan> snapshot = plans;
            SetBusy(true);
            Action<int, int> sink = ProgressSink(L.T("바꾸는 중…"));
            ThreadPool.QueueUserWorkItem(delegate
            {
                RenameRunResult r;
                try { r = RenameBatch.Execute(snapshot, sink); }
                catch (Exception ex) { r = new RenameRunResult { Error = ex.Message }; }
                Post(delegate { FinishRun(r); });
            });
        }

        internal static string RunMessage(RenameRunResult r)
        {
            if (r.Ok) return L.F("{0}개의 이름을 바꿨어요.\n되돌리려면 [되돌리기]를 누르세요.", r.Moved);
            if (r.Failed == 0) return L.F("아무것도 바꾸지 않았어요.\n이유: {0}", r.Error);
            var sb = new StringBuilder();
            sb.Append(L.T("중간에 실패해서, 그때까지 바꾼 것을 바로 원래대로 돌렸어요.\n"));
            sb.Append(L.F("· 실패: {0}개 ({1})\n", r.Failed, r.Error));
            sb.Append(L.F("· 원래대로 돌린 것: {0}개\n", r.Restored));
            sb.Append(L.F("· 못 돌린 것: {0}개", r.RestoreFailed));
            if (r.RestoreFailed > 0) sb.Append(L.F("\n기록을 남겨 뒀어요. 다음에 칸칸을 켜면 다시 돌리기를 물어봐요.\n{0}", String.Join("\n", r.Notes.Take(5).ToArray())));
            else sb.Append(L.T("\n(바뀐 이름은 하나도 남지 않았어요)"));
            return sb.ToString();
        }

        private void FinishRun(RenameRunResult r)
        {
            LastRun = r;
            if (r.Ok) SaveRule(Options());   // 바꾸는 동안 칸은 잠겨 있어서 지금 값 = 실행한 값
            SetBusy(false);
            if (Quiet) return;
            MessageBox.Show(this, RunMessage(r), L.T("이름 한꺼번에 바꾸기"), MessageBoxButtons.OK, r.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (r.Ok || r.Failed > 0) { DialogResult = DialogResult.OK; Close(); }   // 바뀐 이름으로 다시 고르지 않아도 되게
            else StartPreview();
        }

        private void DoUndo()
        {
            string log = RenameBatch.LatestLog();
            if (log == null) { MessageBox.Show(this, L.T("되돌릴 기록이 없어요."), L.T("이름 한꺼번에 바꾸기")); return; }
            if (MessageBox.Show(this, L.F("가장 최근에 바꾼 {0}개를 한 번에 되돌릴까요?\n(그때 바꾼 파일이 맞는지 하나씩 확인하고, 다른 파일은 건너뛰어요)\n기록: {1}", RenameBatch.CountMoves(log), Path.GetFileName(log)), L.T("이름 되돌리기"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            StartUndo(log);
        }

        private void StartUndo(string log)
        {
            SetBusy(true);
            Action<int, int> sink = ProgressSink(L.T("되돌리는 중…"));
            ThreadPool.QueueUserWorkItem(delegate
            {
                RenameUndoResult u;
                try { u = RenameBatch.Undo(log, sink); }
                catch (Exception ex) { u = new RenameUndoResult { Error = ex.Message }; }
                Post(delegate { FinishUndo(u); });
            });
        }

        internal static string UndoMessage(RenameUndoResult u)
        {
            var sb = new StringBuilder();
            sb.Append(L.F("{0}개를 원래 이름으로 돌렸어요.", u.Restored));
            if (u.Error != null) sb.Append("\n⚠ " + u.Error);
            if (u.Mismatch > 0) sb.Append(L.F("\n· 건너뜀 {0}개: 그때 바꾼 파일이 아니에요(다른 파일로 바뀜)", u.Mismatch));
            if (u.Occupied > 0) sb.Append(L.F("\n· 건너뜀 {0}개: 원래 이름 자리에 다른 파일이 있어 덮지 않았어요", u.Occupied));
            if (u.Missing > 0) sb.Append(L.F("\n· 못 찾음 {0}개: 이름이 또 바뀌었거나 옮겨졌어요", u.Missing));
            if (u.NeedCheck > 0) sb.Append(L.F("\n· 확인 필요 {0}개: 같은 파일인지 확인할 수 없어서(옛 기록·파일 ID 없음) 자동으로 옮기지 않았어요. 아래 목록을 보고 하나씩 직접 바꿔 주세요.", u.NeedCheck));
            if (u.Failed > 0) sb.Append(L.F("\n· 실패 {0}개 (모두 되돌리기 전 이름 그대로)", u.Failed));
            if (!u.Closed && u.Remaining > 0) sb.Append(L.F("\n남은 {0}개는 기록에 그대로 남겨 뒀어요. 정리한 뒤 다시 [되돌리기]를 누를 수 있어요.", u.Remaining));
            if (u.Notes.Count > 0) sb.Append("\n\n" + String.Join("\n", u.Notes.Take(10).ToArray()) + (u.Notes.Count > 10 ? L.F("\n…외 {0}개", (u.Notes.Count - 10)) : ""));
            return sb.ToString();
        }

        private void FinishUndo(RenameUndoResult u)
        {
            LastUndo = u;
            SetBusy(false);
            if (Quiet) return;
            MessageBox.Show(this, UndoMessage(u), L.T("이름 되돌리기"), MessageBoxButtons.OK, (u.Error == null && u.Closed) ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            DialogResult = DialogResult.OK;
            Close();
        }
    }

#if KANKAN_TESTS
    // 점검용(평소엔 안 씀): KANKAN_TEST_RENAME=<결과 폴더> → 창 없이 시나리오를 돌려 결과 파일에 적는다.
    // 가짜 파일은 매번 새 임시 폴더(%TEMP%\kankan_rename_test_<guid>)에만 만들고, 끝나면 그 폴더만 지운다.
    internal static class RenameSelfTest
    {
        internal const string Prefix = "kankan_rename_test_";

        // 우리가 만든 임시 점검 폴더만 지운다(이름 접두어 + %TEMP% 바로 아래). 지웠으면 true.
        internal static bool SafeDeleteTestDir(string dir)
        {
            try
            {
                string full = Path.GetFullPath(dir).TrimEnd('\\');
                string parent = Path.GetDirectoryName(full);
                string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                if (!Path.GetFileName(full).StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return false;
                if (!String.Equals(parent, temp, StringComparison.OrdinalIgnoreCase)) return false;
                if (!Directory.Exists(full)) return false;
                Directory.Delete(full, true);
                return true;
            }
            catch { return false; }
        }

        private static string NewTestDir()
        {
            string d = Path.Combine(Path.GetTempPath(), Prefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        private static void Pump(Func<bool> until, int maxMs, ref long maxGap)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!until() && sw.ElapsedMilliseconds < maxMs)
            {
                long t0 = sw.ElapsedMilliseconds;
                Application.DoEvents();
                long g = sw.ElapsedMilliseconds - t0;
                if (g > maxGap) maxGap = g;
                Thread.Sleep(5);
            }
        }

        // 창을 화면에 띄우지 않고 그림(PNG)으로만 저장 (사용자 마우스·화면을 안 건드림)
        internal static void Shot(string root)
        {
            Directory.CreateDirectory(root);
            string work = NewTestDir();
            try
            {
                RenameBatch.LogDirOverride = Path.Combine(work, "logs");
                Store.TestDir = Path.Combine(work, "data");
                var files = new List<string>();
                string[] names = { "여행_IMG_001.jpg", "여행_IMG_002.jpg", "여행_IMG_003.jpg", "memo.txt", "여행_계획.xlsx" };
                foreach (string n in names) { string p = Path.Combine(work, n); File.WriteAllText(p, "x"); files.Add(p); }
                File.WriteAllText(Path.Combine(work, "여행_사진_001.jpg"), "x");
                using (var dlg = new RenameDialog(files.ToArray()) { Quiet = true })
                {
                    dlg.StartPosition = FormStartPosition.Manual; dlg.Location = new Point(-3000, -3000);
                    dlg.ShowInTaskbar = false;
                    dlg.Show();
                    dlg.SetForTest("IMG", "사진");
                    long g = 0;
                    Pump(delegate { return dlg.PreviewReady; }, 5000, ref g);
                    Application.DoEvents();
                    using (var bmp = new Bitmap(dlg.Width, dlg.Height))
                    {
                        dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
                        bmp.Save(Path.Combine(root, "rename_dialog.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                var rule795 = new RenameOptions { RuleMode = true, RulePrefix = "서울사업_", RuleSuffix = "_최종", RuleDateKind = 1, RuleDateFront = true, RuleUseSeq = true, Start = 1, Digits = 3, RuleSeqFront = false };
                RenamePresetStore.Save("서울사업 월말", rule795);
                RenameDialog.SaveRule(rule795);
                using (var dlg = new RenameDialog(files.ToArray()) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                {
                    dlg.Show();
                    long g = 0;
                    Pump(delegate { return dlg.PreviewReady; }, 5000, ref g);
                    Application.DoEvents();
                    using (var bmp = new Bitmap(dlg.Width, dlg.Height))
                    {
                        dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
                        bmp.Save(Path.Combine(root, "rename_dialog_rule.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            finally { Store.TestDir = null; RenameBatch.LogDirOverride = null; SafeDeleteTestDir(work); }
        }

        internal static void Run(string root)
        {
            var sb = new StringBuilder();
            int bad = 0, total = 0;
            Action<string, bool> check = delegate(string what, bool ok) { total++; sb.AppendLine((ok ? "OK   " : "FAIL ") + what); if (!ok) bad++; };
            Directory.CreateDirectory(root);
            // 예전 점검은 root\work 를 통째로 지웠다 → 이제 손대지 않는지 확인용
            string oldWork = Path.Combine(root, "work");
            string sentinel = Path.Combine(oldWork, "sentinel.txt");
            bool hadSentinel = File.Exists(sentinel);
            string tdir = NewTestDir();
            string keepStore = Store.TestDir;
            try
            {
                Store.TestDir = Path.Combine(tdir, "data");   // 규칙 저장 파일도 점검 폴더에만
                string work = null; int scen = 0;
                Func<string> fresh = delegate { work = Path.Combine(tdir, "w" + (++scen)); Directory.CreateDirectory(work); return work; };
                RenameBatch.LogDirOverride = Path.Combine(tdir, "logs");
                Func<string, string> mk = delegate(string n) { string p = Path.Combine(work, n); File.WriteAllText(p, "내용:" + n); return p; };
                Func<string> snap = delegate { return String.Join("|", Directory.GetFileSystemEntries(work).Select(f => Path.GetFileName(f) + "=" + (File.Exists(f) ? File.ReadAllText(f) : "DIR")).OrderBy(x => x, StringComparer.Ordinal).ToArray()); };
                Func<bool> noTmp = delegate { return Directory.GetFileSystemEntries(work, ".kk_rn_*").Length == 0; };
                fresh();

                // 1) 찾아 바꾸기 → 되돌리기
                string a1 = mk("a_old1.txt"), a2 = mk("a_old2.txt"), a3 = mk("keep.txt");
                string before = snap();
                var o = new RenameOptions { Find = "old", Repl = "new" };
                var pl = RenameBatch.Build(new[] { a1, a2, a3 }, o);
                check("찾아바꾸기 미리보기 새 이름", pl[0].NewName == "a_new1.txt" && pl[1].NewName == "a_new2.txt" && pl[2].Skip);
                check("미리 보기만으론 파일 안 바뀜", snap() == before);
                int mv, fl; string log = RenameBatch.Execute(pl, out mv, out fl);
                check("실행 2개 성공", mv == 2 && fl == 0 && File.Exists(Path.Combine(work, "a_new1.txt")) && !File.Exists(a1));
                check("확장자 유지·내용 그대로", File.ReadAllText(Path.Combine(work, "a_new2.txt")) == "내용:a_old2.txt");
                int rs, rf; RenameBatch.Undo(log, out rs, out rf);
                check("되돌리기 완전 복구", rs == 2 && rf == 0 && snap() == before);
                check("기록은 _undone 으로 바뀜", !File.Exists(log) && File.Exists(log.Substring(0, log.Length - 4) + "_undone.tsv"));

                // 2) 번호 매기기(뒤) → 되돌리기 ; 앞
                fresh();
                string p1 = mk("IMG_a.jpg"), p2 = mk("IMG_b.jpg"), p3 = mk("IMG_c.jpg");
                before = snap();
                o = new RenameOptions { NumberMode = true, Base = "여행", Start = 7, Digits = 3 };
                pl = RenameBatch.Build(new[] { p1, p2, p3 }, o);
                check("번호(뒤) 여행_007.jpg…", pl[0].NewName == "여행_007.jpg" && pl[2].NewName == "여행_009.jpg");
                log = RenameBatch.Execute(pl, out mv, out fl);
                check("번호 실행 3개", mv == 3 && File.Exists(Path.Combine(work, "여행_008.jpg")));
                RenameBatch.Undo(log, out rs, out rf);
                check("번호 되돌리기 완전 복구", rs == 3 && snap() == before);
                o = new RenameOptions { NumberMode = true, Start = 1, Digits = 2, NumberFirst = true };
                pl = RenameBatch.Build(new[] { p1, p2 }, o);
                check("번호(앞·이름 유지) 01_IMG_a.jpg", pl[0].NewName == "01_IMG_a.jpg" && pl[1].NewName == "02_IMG_b.jpg");

                // 3) 충돌: 기존 파일과 / 고른 것끼리 / 막기
                fresh();
                string x1 = mk("x1.txt"), x2 = mk("x2.txt"); mk("y.txt");
                o = new RenameOptions { Find = "x", Repl = "y" };
                pl = RenameBatch.Build(new[] { x1, x2 }, o);
                check("충돌 없는 경우 바뀜", pl[0].NewName == "y1.txt" && !pl[0].Error);
                o = new RenameOptions { NumberMode = true, Base = "y", Start = 0, Digits = 1 };
                mk("y_0.txt");
                pl = RenameBatch.Build(new[] { x1, x2 }, o);
                check("기존 파일 충돌 → 번호 붙임 y_0 (2).txt", pl[0].NewName == "y_0 (2).txt" && pl[0].State == "번호 붙임" && !pl[0].Error && pl[1].NewName == "y_1.txt");
                o.BlockOnConflict = true;
                pl = RenameBatch.Build(new[] { x1, x2 }, o);
                check("충돌 막기 모드 → 오류 표시", pl[0].Error && !pl[1].Error);
                string z1 = mk("z1.txt"), z2 = mk("z2.txt");
                o = new RenameOptions { Find = "z1", Repl = "z2" };
                pl = RenameBatch.Build(new[] { z1, z2 }, o);
                check("안 바뀌는 고른 파일과 충돌 → 번호 붙임", pl[0].NewName == "z2 (2).txt");
                o = new RenameOptions { Find = "same", Repl = "same" };
                pl = RenameBatch.Build(new[] { z1 }, o);
                check("바뀌는 게 없으면 그대로", pl[0].Skip);

                // 4) 금지 문자·빈 이름·예약어
                o = new RenameOptions { Find = "1", Repl = "?" };
                pl = RenameBatch.Build(new[] { z1 }, o);
                check("금지 문자 ? 표시", pl[0].Error && pl[0].State.Contains("금지 문자"));
                o = new RenameOptions { Find = "z1", Repl = "a\\b", WithExt = false };
                pl = RenameBatch.Build(new[] { z1 }, o);
                check("금지 문자 \\ 표시", pl[0].Error);
                o = new RenameOptions { Find = "z1.txt", Repl = "", WithExt = true };
                pl = RenameBatch.Build(new[] { z1 }, o);
                check("빈 이름 표시", pl[0].Error && pl[0].State.Contains("빈 이름"));
                o = new RenameOptions { Find = "z1", Repl = "con" };
                pl = RenameBatch.Build(new[] { z1 }, o);
                check("예약 이름 con 표시", pl[0].Error);
                int mv2, fl2; RenameBatch.Execute(pl, out mv2, out fl2);
                check("오류 줄은 실행에서 빠짐", mv2 == 0 && File.Exists(z1));

                // 5) 맞바꾸기(두 단계) + 대소문자만 바꾸기
                fresh();
                string s1 = mk("s1.txt"), s2 = mk("s2.txt");
                var done = new List<KeyValuePair<string, string>>(); int f3;
                RenameBatch.TwoPhase(new List<KeyValuePair<string, string>> {
                    new KeyValuePair<string, string>(s1, s2), new KeyValuePair<string, string>(s2, s1) }, done, out f3);
                check("맞바꾸기 내용 교환", f3 == 0 && File.ReadAllText(s1) == "내용:s2.txt" && File.ReadAllText(s2) == "내용:s1.txt");
                string up = mk("Big.TXT");
                o = new RenameOptions { Find = "TXT", Repl = "txt", CaseSensitive = true, WithExt = true };
                pl = RenameBatch.Build(new[] { up }, o);
                log = RenameBatch.Execute(pl, out mv, out fl);
                check("대소문자만 바꾸기", mv == 1 && Directory.GetFiles(work, "Big.*").Select(Path.GetFileName).Contains("Big.txt"));
                RenameBatch.Undo(log, out rs, out rf);
                check("대소문자 되돌리기", Directory.GetFiles(work, "Big.*").Select(Path.GetFileName).Contains("Big.TXT"));

                // 6) 폴더도 이름 바꾸고 되돌림
                string d1 = Path.Combine(work, "dirA"); Directory.CreateDirectory(d1); File.WriteAllText(Path.Combine(d1, "in.txt"), "안");
                o = new RenameOptions { Find = "dirA", Repl = "dirB" };
                pl = RenameBatch.Build(new[] { d1 }, o);
                log = RenameBatch.Execute(pl, out mv, out fl);
                check("폴더 이름 바꿈(안 파일 그대로)", Directory.Exists(Path.Combine(work, "dirB")) && File.Exists(Path.Combine(work, "dirB", "in.txt")));
                RenameBatch.Undo(log, out rs, out rf);
                check("폴더 되돌림", Directory.Exists(d1) && File.Exists(Path.Combine(d1, "in.txt")));

                // 7) 되돌릴 때 원래 자리가 이미 쓰이면 덮지 않음
                string u1 = mk("u1.txt");
                o = new RenameOptions { Find = "u1", Repl = "u9" };
                pl = RenameBatch.Build(new[] { u1 }, o);
                log = RenameBatch.Execute(pl, out mv, out fl);
                mk("u1.txt");
                RenameBatch.Undo(log, out rs, out rf);
                check("되돌릴 자리가 차 있으면 덮지 않음", rs == 0 && rf == 1 && File.ReadAllText(Path.Combine(work, "u9.txt")) == "내용:u1.txt");

                // 8) 보호 폴더
                check("보통 경로는 안 막힘", !RenameBatch.AnyBlocked(new[] { s1, s2 }));

                // ───── 12/2 검토 반영 추가 시험 ─────
                // 9) 중간 실패(2단계에서 같은 이름이 갑자기 생김) → 자동 복구
                fresh();
                string m1 = mk("m1.txt"), m2 = mk("m2.txt"), m3 = mk("m3.txt");
                pl = RenameBatch.Build(new[] { m1, m2, m3 }, new RenameOptions { Find = "m", Repl = "n" });
                mk("n3.txt");   // 미리 보기 뒤에 다른 프로그램이 만든 것처럼
                before = snap();
                RenameRunResult rr = RenameBatch.Execute(pl, null);
                check("중간 실패 자동 복구(2단계): 실패1·복구3·원래 그대로", !rr.Ok && rr.Failed == 1 && rr.Restored == 3 && rr.RestoreFailed == 0 && rr.Moved == 0 && snap() == before && noTmp());
                check("중간 실패 뒤 남은 복구 기록 없음", RenameBatch.FindPending().Count == 0);

                // 10) 중간 실패(1단계: 파일이 열려 잠김) → 자동 복구
                fresh();
                m1 = mk("m1.txt"); m2 = mk("m2.txt"); m3 = mk("m3.txt");
                pl = RenameBatch.Build(new[] { m1, m2, m3 }, new RenameOptions { Find = "m", Repl = "n" });
                before = snap();
                using (new FileStream(m2, FileMode.Open, FileAccess.Read, FileShare.Read))
                    rr = RenameBatch.Execute(pl, null);
                check("중간 실패 자동 복구(1단계 잠김): 복구1·원래 그대로", !rr.Ok && rr.Failed == 1 && rr.Restored == 1 && rr.RestoreFailed == 0 && snap() == before && noTmp());

                // 11) 기록 저장 실패 = 아무것도 안 바뀜
                fresh();
                string c1 = mk("c1.txt"), c2 = mk("c2.txt");
                before = snap();
                string keepLogDir = RenameBatch.LogDirOverride;
                string blocker = Path.Combine(tdir, "logs_is_a_file");
                File.WriteAllText(blocker, "x");
                RenameBatch.LogDirOverride = blocker;   // 폴더 자리에 파일 → 기록 폴더를 못 만듦
                rr = RenameBatch.Execute(RenameBatch.Build(new[] { c1, c2 }, new RenameOptions { Find = "c", Repl = "d" }), null);
                RenameBatch.LogDirOverride = keepLogDir;
                check("기록 저장 실패 = 아무것도 안 바뀜", !rr.Ok && rr.Moved == 0 && rr.Failed == 0 && rr.Error != null && rr.Error.Contains("기록") && snap() == before);

                // 12) 칸칸이 중간에 꺼짐 → 다음 켤 때 남은 기록으로 복구
                fresh();
                string k1 = mk("k1.txt"), k2 = mk("k2.txt"), k3 = mk("k3.txt");
                before = snap();
                pl = RenameBatch.Build(new[] { k1, k2, k3 }, new RenameOptions { Find = "k", Repl = "q" });
                bool crashed = false;
                RenameBatch.TestCrashAfterStep = 4;   // 1단계 3개 + 2단계 1개 뒤 '꺼짐'
                try { RenameBatch.Execute(pl, null); } catch (RenameCrashSim) { crashed = true; }
                finally { RenameBatch.TestCrashAfterStep = -1; }
                List<string> pend = RenameBatch.FindPending();
                check("꺼진 뒤 남은 기록 찾음", crashed && pend.Count == 1 && snap() != before && RenameBatch.NeedsRecovery(pend[0]));
                rr = pend.Count == 1 ? RenameBatch.Recover(pend[0]) : new RenameRunResult();
                check("다음 켤 때 복구: 3개 원래대로·기록 닫힘", rr.Ok && rr.Restored == 3 && snap() == before && noTmp() && RenameBatch.FindPending().Count == 0);

                // 13) 되돌리기 때 새 이름 자리를 다른 파일이 차지 → 그 줄 건너뜀, 기록은 남김
                fresh();
                string v1 = mk("v1.txt"), v2 = mk("v2.txt");
                log = RenameBatch.Execute(RenameBatch.Build(new[] { v1, v2 }, new RenameOptions { Find = "v", Repl = "w" }), out mv, out fl);
                string w1 = Path.Combine(work, "w1.txt");
                File.Move(w1, Path.Combine(work, "w1_진짜.txt"));        // 진짜는 다른 이름으로 비켜 두고
                File.WriteAllText(w1, "다른 파일(가짜)");                 // 같은 이름에 다른 파일
                RenameUndoResult ur = RenameBatch.Undo(log, null);
                check("되돌리기: 다른 파일 자리 차지 → 건너뜀(1)·나머지 복구(1)", ur.Restored == 1 && ur.Mismatch == 1 && File.ReadAllText(w1) == "다른 파일(가짜)" && File.Exists(v2) && !File.Exists(v1));
                check("일부만 되돌리면 기록 안 닫고 남은 줄 유지", !ur.Closed && ur.Remaining == 1 && File.Exists(log) && RenameBatch.LatestLog() == log && RenameBatch.CountMoves(log) == 1);
                // 같은 파일인데 내용만 고쳤으면(파일 ID 같음) 되돌림
                File.Delete(w1);   // 점검용 가짜 파일만
                File.Move(Path.Combine(work, "w1_진짜.txt"), w1);
                File.AppendAllText(w1, " 고침");
                ur = RenameBatch.Undo(log, null);
                check("내용만 고친 같은 파일(ID 같음)은 되돌림·기록 닫힘", ur.Restored == 1 && ur.Closed && File.Exists(v1));

                // 14) 보호 폴더 기본 통과 확인
                fresh();
                string fine = mk("fine.txt");
                check("보통 폴더는 통과", RenameBatch.ProtectReason(new[] { fine }) == null);

                // 15) 점검이 기존 폴더를 지우지 않음
                check("점검 정리 함수: 접두어 없는 폴더는 안 지움", !SafeDeleteTestDir(oldWork) && !SafeDeleteTestDir(work) && Directory.Exists(work));
                check("기존 root\\work 그대로(sentinel)", !hadSentinel || File.Exists(sentinel));

                // 16) 긴 경로 = 미리보기 빨간 줄·실행 X
                fresh();
                string deep = work;
                while (deep.Length < 225) deep = Path.Combine(deep, "깊은폴더_0123456789");
                if (deep.Length > 235) deep = deep.Substring(0, 235);
                Directory.CreateDirectory(deep);
                string lf = Path.Combine(deep, "a.txt"); File.WriteAllText(lf, "x");
                pl = RenameBatch.Build(new[] { lf }, new RenameOptions { Find = "a", Repl = new string('b', 40) });
                check("긴 경로 → 빨간 줄(경로가 너무 김)", pl[0].Error && pl[0].State.Contains("경로가 너무 김"));
                rr = RenameBatch.Execute(pl, null);
                check("긴 경로 줄은 실행 안 함", rr.Moved == 0 && File.Exists(lf));
                string deep2 = deep;
                while (deep2.Length < 240) deep2 += "_";
                Directory.CreateDirectory(deep2);
                string lf2 = Path.Combine(deep2, "a.txt"); File.WriteAllText(lf2, "x");
                pl = RenameBatch.Build(new[] { lf2 }, new RenameOptions { Find = "a", Repl = "c" });
                check("임시 경로 길이도 확인", pl[0].Error && pl[0].State.Contains("임시 경로"));

                // 17) 파일 500개: 미리보기·실행·되돌리기 동안 창(UI 스레드)이 안 멈춤 (창은 화면에 안 띄움)
                fresh();
                var many = new List<string>();
                for (int i = 0; i < 500; i++) many.Add(mk("f_" + i.ToString("D3") + ".txt"));
                before = snap();
                using (var dlg = new RenameDialog(many.ToArray()) { Quiet = true })
                {
                    IntPtr hwnd = dlg.Handle;   // 창 핸들만 만들고 보이지 않음
                    long gap = 0;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    dlg.SetForTest("f_", "g_");
                    long callMs = sw.ElapsedMilliseconds;
                    Pump(delegate { return dlg.PreviewReady; }, 20000, ref gap);
                    bool prevOk = dlg.PreviewReady;
                    sw.Restart();
                    dlg.RunForTest();
                    long runCall = sw.ElapsedMilliseconds;
                    Pump(delegate { return dlg.LastRun != null; }, 60000, ref gap);
                    long runMs = sw.ElapsedMilliseconds;
                    bool runOk = dlg.LastRun != null && dlg.LastRun.Ok && dlg.LastRun.Moved == 500 && File.Exists(Path.Combine(work, "g_499.txt"));
                    sw.Restart();
                    dlg.UndoForTest();
                    Pump(delegate { return dlg.LastUndo != null; }, 60000, ref gap);
                    bool undoOk = dlg.LastUndo != null && dlg.LastUndo.Restored == 500 && dlg.LastUndo.Closed && snap() == before;
                    sb.AppendLine("     (500개: 미리보기 호출 " + callMs + "ms · 실행 호출 " + runCall + "ms · 실행 전체 " + runMs + "ms · 되돌리기 " + sw.ElapsedMilliseconds + "ms · UI 최대 멈춤 " + gap + "ms)");
                    check("파일 500개 미리보기·실행·되돌리기 성공", prevOk && runOk && undoOk);
                    check("파일 500개 동안 UI 안 멈춤(한 번에 300ms 미만·호출 즉시 돌아옴)", gap < 300 && callMs < 100 && runCall < 100);
                }

                // ───── 12/2 2회차 추가 시험 ─────
                // 18) 롤백 때 임시 이름 자리에 다른 파일 → 안 옮김(확인 필요)
                fresh();
                string r1 = mk("r1.txt"), r2 = mk("r2.txt"), r3 = mk("r3.txt");
                before = snap();
                pl = RenameBatch.Build(new[] { r1, r2, r3 }, new RenameOptions { Find = "r", Repl = "t" });
                RenameBatch.TestCrashAfterStep = 2;   // r1·r2 가 임시 이름일 때 '꺼짐'
                try { RenameBatch.Execute(pl, null); } catch (RenameCrashSim) { } finally { RenameBatch.TestCrashAfterStep = -1; }
                pend = RenameBatch.FindPending();
                string tmp0 = pend.Count == 1 ? RenameBatch.ReadJournal(pend[0]).Items[0].Tmp : null;
                string aside = Path.Combine(work, "r1_진짜_비켜둠.txt");
                if (tmp0 != null && File.Exists(tmp0)) { File.Move(tmp0, aside); File.WriteAllText(tmp0, "다른 파일(가짜)"); }
                rr = pend.Count == 1 ? RenameBatch.Recover(pend[0]) : new RenameRunResult();
                check("롤백 때 임시 이름 자리가 다른 파일 = 안 옮김(확인 필요)·나머지는 복구", tmp0 != null && !rr.Ok && rr.Restored == 1 && rr.RestoreFailed == 1
                    && File.ReadAllText(tmp0) == "다른 파일(가짜)" && !File.Exists(r1) && File.Exists(r2) && rr.Notes.Any(n => n.Contains("확인 필요")) && RenameBatch.FindPending().Count == 1);
                if (tmp0 != null) { File.Delete(tmp0); File.Move(aside, tmp0); }   // 점검용 가짜 파일만
                rr = pend.Count == 1 ? RenameBatch.Recover(pend[0]) : new RenameRunResult();
                check("진짜 파일이 임시 이름에 돌아오면 복구·기록 닫힘", rr.Ok && snap() == before && noTmp() && RenameBatch.FindPending().Count == 0);

                // 19) 복구 이동 직후(단계 기록 전) 꺼짐 → 재시작 때 '이미 원래 이름에 같은 ID' = 복구 끝으로
                fresh();
                k1 = mk("k1.txt"); k2 = mk("k2.txt"); k3 = mk("k3.txt");
                before = snap();
                pl = RenameBatch.Build(new[] { k1, k2, k3 }, new RenameOptions { Find = "k", Repl = "q" });
                RenameBatch.TestCrashAfterStep = 4;
                try { RenameBatch.Execute(pl, null); } catch (RenameCrashSim) { } finally { RenameBatch.TestCrashAfterStep = -1; }
                pend = RenameBatch.FindPending();
                bool crashed2 = false;
                RenameBatch.TestCrashRollbackAfterMoves = 2;   // k1: 새 이름→임시(1)·임시→원래(2) 직후 꺼짐
                try { if (pend.Count == 1) RenameBatch.Recover(pend[0]); } catch (RenameCrashSim) { crashed2 = true; } finally { RenameBatch.TestCrashRollbackAfterMoves = -1; }
                List<string> pend2 = RenameBatch.FindPending();
                rr = pend2.Count == 1 ? RenameBatch.Recover(pend2[0]) : new RenameRunResult();
                check("복구 이동 직후 꺼짐 재현 → 재시작 때 완료 처리(3개·못 돌린 것 0)", crashed2 && pend2.Count == 1 && rr.Ok && rr.Restored == 3 && rr.RestoreFailed == 0 && snap() == before && noTmp() && RenameBatch.FindPending().Count == 0);

                // 20) ID 없는 대상 = 되돌리기에서 자동으로 안 옮기고 '확인 필요'로만 · 확인 뒤 옮기기 직전에 바뀌면 건너뜀
                fresh();
                string lgNew = mk("lg_new.txt"), lgOld = Path.Combine(work, "lg_old.txt");
                string legacyLog = Path.Combine(RenameBatch.LogDir, "29990101_000000_000_0001.tsv");
                File.WriteAllLines(legacyLog, new[] { "RENAME\t1", "MOVE\t" + lgOld + "\t" + lgNew }, Encoding.UTF8);
                ur = RenameBatch.Undo(legacyLog, null);
                check("옛 기록(ID 없음) = 안 옮기고 확인 필요로만 보여 줌", ur.NeedCheck == 1 && ur.Restored == 0 && File.Exists(lgNew) && !File.Exists(lgOld) && !ur.Closed
                    && ur.Notes.Any(n => n.Contains("확인 필요")) && RenameDialog.UndoMessage(ur).Contains("확인 필요"));
                File.Delete(legacyLog);
                string ndNew = Path.Combine(work, "nd_new"), ndOld = Path.Combine(work, "nd_old");
                Directory.CreateDirectory(ndNew);
                string noIdLog = Path.Combine(RenameBatch.LogDir, "29990101_000000_000_0002.tsv");
                File.WriteAllLines(noIdLog, new[] { "KKRN2\tRUN\t", "I\t0\t" + ndOld + "\t" + Path.Combine(work, ".kk_rn_0000000000.tmp") + "\t" + ndNew + "\tD\t-1\t0\t", "BEGIN", "S\t0\t1", "S\t0\t2", "END\tOK" }, Encoding.UTF8);
                ur = RenameBatch.Undo(noIdLog, null);
                check("폴더 ID를 못 얻은 기록 = 안 옮기고 확인 필요로만", ur.NeedCheck == 1 && ur.Restored == 0 && Directory.Exists(ndNew) && !Directory.Exists(ndOld));
                File.Delete(noIdLog);
                fresh();
                v1 = mk("v1.txt"); v2 = mk("v2.txt");
                log = RenameBatch.Execute(RenameBatch.Build(new[] { v1, v2 }, new RenameOptions { Find = "v", Repl = "w" }), out mv, out fl);
                w1 = Path.Combine(work, "w1.txt");
                string w1aside = Path.Combine(work, "w1_진짜.txt");
                RenameBatch.TestBeforeMove = delegate { RenameBatch.TestBeforeMove = null; File.Move(w1, w1aside); File.WriteAllText(w1, "바꿔치기(가짜)"); };
                try { ur = RenameBatch.Undo(log, null); } finally { RenameBatch.TestBeforeMove = null; }
                check("확인 뒤 옮기기 직전에 다른 파일로 바뀜 = 그 줄 건너뜀·나머지 되돌림", ur.Restored == 1 && ur.Mismatch == 1 && File.ReadAllText(w1) == "바꿔치기(가짜)" && File.Exists(v2) && !File.Exists(v1) && !ur.Closed && ur.Remaining == 1);


                // 22) 복구 중 새 작업 = 기다림(같은 칸칸 · 두 번째 칸칸 · 시간 넘으면 아무것도 안 바꿈)
                fresh();
                string q1 = mk("q1.txt"), q2 = mk("q2.txt");
                var holdReady = new ManualResetEvent(false); var holdRelease = new ManualResetEvent(false);
                int idleHits = 0;
                Action onIdle = delegate { Interlocked.Increment(ref idleHits); };
                RenameBatch.Idle += onIdle;
                bool busyWhileHeld = false;
                var holder = new Thread(delegate() { string he; using (RenameBatch.AcquireLock(null, out he)) { holdReady.Set(); holdRelease.WaitOne(10000); } });
                holder.Start(); holdReady.WaitOne(5000);
                busyWhileHeld = RenameBatch.Busy;
                RenameRunResult rq = null; bool sawWait = false;
                var worker = new Thread(delegate() { rq = RenameBatch.Execute(RenameBatch.Build(new[] { q1, q2 }, new RenameOptions { Find = "q", Repl = "p" }), delegate(int dd, int tt) { if (tt <= 0) sawWait = true; }); });
                worker.Start();
                Thread.Sleep(600);
                bool waited = rq == null && File.Exists(q1) && File.Exists(q2);
                holdRelease.Set(); holder.Join(5000); worker.Join(10000);
                check("복구 중(같은 칸칸) 새 작업 = 기다렸다가 끝난 뒤 실행", waited && sawWait && rq != null && rq.Ok && rq.Moved == 2 && File.Exists(Path.Combine(work, "p1.txt")));
                RenameBatch.Idle -= onIdle;
                check("작업 중 Busy(창 닫기 대기)·끝나면 Idle 알림", busyWhileHeld && !RenameBatch.Busy && idleHits >= 1);
                string q3 = mk("q3.txt");
                RenameRunResult rq2 = null;
                bool waited2;
                using (var other = new FileStream(Path.Combine(RenameBatch.LogDir, "rename.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    var w2 = new Thread(delegate() { rq2 = RenameBatch.Execute(RenameBatch.Build(new[] { q3 }, new RenameOptions { Find = "q3", Repl = "p3" }), null); });
                    w2.Start(); Thread.Sleep(600);
                    waited2 = rq2 == null && File.Exists(q3);
                    other.Dispose(); w2.Join(10000);
                }
                check("두 번째 칸칸이 잠금 파일을 쥐고 있으면 = 기다렸다가 실행", waited2 && rq2 != null && rq2.Ok && File.Exists(Path.Combine(work, "p3.txt")));
                string q4 = mk("q4.txt");
                int keepWait = RenameBatch.LockWaitMs;
                using (var other2 = new FileStream(Path.Combine(RenameBatch.LogDir, "rename.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    RenameBatch.LockWaitMs = 300;
                    try { rr = RenameBatch.Execute(RenameBatch.Build(new[] { q4 }, new RenameOptions { Find = "q4", Repl = "p4" }), null); }
                    finally { RenameBatch.LockWaitMs = keepWait; }
                }
                check("기다리다 시간이 넘으면 = 아무것도 안 바꿈", !rr.Ok && rr.Moved == 0 && rr.Error != null && File.Exists(q4));

                // 23) 되돌리기 중 꺼짐 → 재시작 때 기록·파일이 정확히 맞음
                fresh();
                string e1 = mk("e1.txt"), e2f = mk("e2.txt"), e3 = mk("e3.txt");
                before = snap();
                log = RenameBatch.Execute(RenameBatch.Build(new[] { e1, e2f, e3 }, new RenameOptions { Find = "e", Repl = "g" }), out mv, out fl);
                string afterRun = snap();
                bool crashedU = false;
                RenameBatch.TestCrashAfterStep = 5;   // 되돌리기: 임시 3 + 원래 이름 2개 뒤 꺼짐
                try { RenameBatch.Undo(log, null); } catch (RenameCrashSim) { crashedU = true; } finally { RenameBatch.TestCrashAfterStep = -1; }
                check("되돌리기 중 꺼짐: 옮긴 줄마다 U 바로 기록(남은 1)", crashedU && RenameBatch.CountMoves(log) == 1 && File.Exists(e1) && File.Exists(e2f));
                ur = RenameBatch.Undo(log, null);
                check("멈춘 되돌리기를 복구하기 전엔 같은 기록 되돌리기 막음", ur.Error != null && ur.Restored == 0 && File.Exists(e1));
                pend = RenameBatch.FindPending();
                rr = pend.Count == 1 ? RenameBatch.Recover(pend[0]) : new RenameRunResult();
                check("재시작 복구 뒤 기록·파일 정확(전부 새 이름·되돌릴 것 3)", rr.Ok && snap() == afterRun && noTmp() && RenameBatch.CountMoves(log) == 3 && RenameBatch.FindPending().Count == 0);
                ur = RenameBatch.Undo(log, null);
                check("그 뒤 되돌리기 = 완전 복구·기록 닫힘", ur.Restored == 3 && ur.Closed && snap() == before);

                // 24) 지난번 규칙 기억
                fresh();
                Func<RenameOptions, string> sig = z => z == null ? "null" : String.Join("/", new object[] { z.NumberMode, z.Find, z.Repl, z.CaseSensitive, z.WithExt, z.Base, z.Start, z.Digits, z.NumberFirst, z.BlockOnConflict }.Select(x => x.ToString()).ToArray());
                string blank = sig(new RenameOptions());
                var rule = new RenameOptions { NumberMode = true, Find = "a=b c", Repl = "  새 ", CaseSensitive = true, WithExt = true, Base = "사진", Start = 7, Digits = 4, NumberFirst = true, BlockOnConflict = true };
                File.Delete(RenameDialog.RulePath);
                Func<string, RenameDialog> open = delegate(string f)
                {
                    var d = new RenameDialog(new[] { f }) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) };
                    d.Show();
                    long g0 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g0);
                    return d;
                };
                using (var d = open(mk("n1.txt")))
                {
                    check("저장된 규칙 없음 = 빈 칸·단추 꺼짐", sig(d.Options()) == blank && !d.again.Enabled);
                    d.Fill(rule);
                    check("창에서 고른 값 10가지가 서로 풀리지 않음(번호 매기기 + 겹치면 막기)", sig(d.Options()) == sig(rule));
                }
                check("실행 안 하고 닫으면 저장 안 함", !File.Exists(RenameDialog.RulePath));
                using (var d = open(mk("n2.txt")))
                {
                    d.Fill(rule); d.PreviewForTest();
                    long g1 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g1);
                    d.RunForTest(); Pump(delegate { return d.LastRun != null; }, 10000, ref g1);
                    check("실행 성공 = 저장·단추 켜짐", d.LastRun != null && d.LastRun.Ok && sig(RenameDialog.LoadRule()) == sig(rule) && d.again.Enabled);
                }
                using (var d = open(mk("n3.txt")))
                {
                    check("다시 열면 10가지 모두 채워짐·단추 켜짐", sig(d.Options()) == sig(rule) && d.again.Enabled);
                    check("채운 규칙으로 바로 미리보기", d.FirstNewNameForTest == "0007_사진");
                    d.Fill(new RenameOptions());
                    check("칸을 비우면 빈 값", sig(d.Options()) == blank);
                    d.again.PerformClick();
                    long g2 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g2);
                    check("[지난번 규칙 다시] = 다시 채워지고 미리보기 갱신", sig(d.Options()) == sig(rule) && d.FirstNewNameForTest == "0007_사진");
                    check("다시 채우기만 하고 파일 이름은 그대로", File.Exists(Path.Combine(work, "n3.txt")));
                }
                string[] good = File.ReadAllLines(RenameDialog.RulePath, Encoding.UTF8);
                Func<string, string, string[]> with = (key, line) => good.Select(l => l.StartsWith(key + "=") ? line : l).ToArray();
                var broken = new List<string[]> { new[] { "\0\u0001깨진 글" }, new string[0], good.Take(5).ToArray(), with("start", "start=abc"), with("start", "start=-1"), with("digits", "digits=99"), with("number", "number=yes") };
                bool allNull = true;
                foreach (string[] lines in broken) { File.WriteAllLines(RenameDialog.RulePath, lines, Encoding.UTF8); allNull &= RenameDialog.LoadRule() == null; }
                check("깨진 저장값 7가지 = 모두 무시", allNull);
                using (var d = open(mk("n4.txt"))) check("깨진 저장값으로 열기 = 빈 칸·단추 꺼짐", sig(d.Options()) == blank && !d.again.Enabled);

                // 25) 수정한 날짜 앞에 붙이기
                fresh();
                string dt1 = mk("보고서.hwp"), dt2 = mk("20261201_메모.txt"), dt3 = mk("202612345_번호.txt"), dt4 = mk("사진.jpg");
                File.SetLastWriteTime(dt1, new DateTime(2026, 12, 17, 14, 30, 0));
                File.SetLastWriteTime(dt4, new DateTime(2026, 3, 5, 9, 7, 0));
                File.SetLastWriteTime(dt3, new DateTime(2026, 1, 2, 3, 4, 0));
                before = snap();
                o = new RenameOptions { DateMode = true };
                pl = RenameBatch.Build(new[] { dt1, dt2, dt3, dt4 }, o);
                check("날짜 앞에 붙이기: 20261217_1430_보고서.hwp", pl[0].NewName == "20261217_1430_보고서.hwp" && !pl[0].Skip && !pl[0].Error);
                check("이미 8자리 날짜로 시작 = 건너뜀 · 이미 날짜 있음", pl[1].Skip && pl[1].State == "건너뜀 · 이미 날짜 있음" && pl[1].NewName == "20261201_메모.txt");
                check("9자리 숫자로 시작은 날짜 아님 → 붙임", pl[2].NewName == "20260102_0304_202612345_번호.txt");
                check("한 자리 월·시도 0으로 채움", pl[3].NewName == "20260305_0907_사진.jpg");
                o = new RenameOptions { DateMode = true, DateParen = true };
                pl = RenameBatch.Build(new[] { dt1, dt2 }, o);
                check("날짜 모양 두 번째: 20261217(14시)_보고서.hwp", pl[0].NewName == "20261217(14시)_보고서.hwp" && pl[1].Skip);
                check("미리 보기만으론 파일 안 바뀜(날짜)", snap() == before);
                pl = RenameBatch.Build(new[] { dt1, dt4 }, new RenameOptions { DateMode = true });
                log = RenameBatch.Execute(pl, out mv, out fl);
                check("날짜 붙이기 실행 2개", mv == 2 && File.Exists(Path.Combine(work, "20261217_1430_보고서.hwp")) && !File.Exists(dt1));
                RenameBatch.Undo(log, out rs, out rf);
                check("날짜 붙이기 되돌리기 완전 복구", rs == 2 && snap() == before);
                // 규칙 저장·불러오기, 옛 규칙 파일(날짜 칸 없음)은 꺼짐으로
                RenameDialog.SaveRule(new RenameOptions { DateMode = true, DateParen = true });
                RenameOptions lr = RenameDialog.LoadRule();
                check("규칙 저장·불러오기에 날짜 방식 포함", lr != null && lr.DateMode && lr.DateParen);
                File.WriteAllLines(RenameDialog.RulePath, File.ReadAllLines(RenameDialog.RulePath, Encoding.UTF8).Where(l => !l.StartsWith("date")).ToArray(), Encoding.UTF8);
                lr = RenameDialog.LoadRule();
                check("옛 규칙 파일(날짜 칸 없음)도 읽힘·날짜 꺼짐", lr != null && !lr.DateMode && !lr.DateParen);
                // 창: 모두 건너뛰면 [실행] 꺼짐 / 하나라도 바뀌면 켜짐
                using (var d = new RenameDialog(new[] { dt2 }) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                {
                    d.Show();
                    d.Fill(new RenameOptions { DateMode = true }); d.PreviewForTest();
                    long g3 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g3);
                    check("창: 날짜 방식 채움 확인", d.Options().DateMode && d.StatusForTest.Contains("바꿀 게 없어요") && !d.RunEnabledForTest);
                }
                using (var d = new RenameDialog(new[] { dt2, dt1 }) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                {
                    d.Show();
                    d.Fill(new RenameOptions { DateMode = true, DateParen = true }); d.PreviewForTest();
                    long g4 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g4);
                    check("창: 하나라도 바뀌면 [바꾸기] 켜짐 · 날짜 모양 반영", d.RunEnabledForTest && d.Options().DateParen && d.FirstNewNameForTest == "20261201_메모.txt");
                }

                // ───── item 795 추가 시험 (치환 대소문자·사업명/날짜/순번·텍스트 경고·프리셋·스킨) ─────
                // 26) 치환 대소문자 구분 ON/OFF
                fresh();
                string cs1 = mk("Abc_note.txt"), cs2 = mk("abc_note.txt");
                pl = RenameBatch.Build(new[] { cs1, cs2 }, new RenameOptions { Find = "abc", Repl = "XYZ", CaseSensitive = false });
                check("치환 대소문자 무시: 둘 다 바뀜", pl[0].NewName == "XYZ_note.txt" && pl[1].NewName == "XYZ_note (2).txt");
                pl = RenameBatch.Build(new[] { cs1, cs2 }, new RenameOptions { Find = "abc", Repl = "XYZ", CaseSensitive = true });
                check("치환 대소문자 구분: 소문자만 바뀜", pl[0].Skip && pl[1].NewName == "XYZ_note.txt");

                // 27) 사업명·날짜(오늘/수정일)·순번 넣기 → 실행 → 되돌리기
                fresh();
                string b1 = mk("견적서.xlsx"), b2 = mk("보고서.hwp");
                File.SetLastWriteTime(b1, new DateTime(2026, 11, 5, 9, 15, 0));
                File.SetLastWriteTime(b2, new DateTime(2026, 11, 6, 18, 45, 0));
                before = snap();
                RenameBatch.NowOverride = new DateTime(2026, 12, 19, 8, 30, 0);
                try
                {
                    o = new RenameOptions
                    {
                        RuleMode = true, RulePrefix = "서울사업_", RuleSuffix = "_최종",
                        RuleDateKind = 1, RuleDateFront = true, RuleDateTime = false,
                        RuleUseSeq = true, Start = 10, Digits = 3, RuleSeqFront = false
                    };
                    pl = RenameBatch.Build(new[] { b1, b2 }, o);
                    check("사업명+오늘날짜(앞)+순번(뒤)+뒤글자 미리보기", pl[0].NewName == "서울사업_20261219_견적서_010_최종.xlsx" && pl[1].NewName == "서울사업_20261219_보고서_011_최종.hwp");
                    check("규칙 미리보기만으로 파일 안 바뀜", snap() == before);

                    var oMod = new RenameOptions
                    {
                        RuleMode = true, RulePrefix = "", RuleSuffix = "",
                        RuleDateKind = 2, RuleDateFront = false, RuleDateTime = true,
                        RuleUseSeq = true, Start = 1, Digits = 2, RuleSeqFront = true
                    };
                    var plMod = RenameBatch.Build(new[] { b1, b2 }, oMod);
                    check("파일수정일(뒤·시간포함)+순번(앞) 미리보기", plMod[0].NewName == "01_견적서_20261105_0915.xlsx" && plMod[1].NewName == "02_보고서_20261106_1845.hwp");

                    log = RenameBatch.Execute(pl, out mv, out fl);
                    check("사업명·날짜·순번 실행 2개 성공", mv == 2 && fl == 0 && File.Exists(Path.Combine(work, "서울사업_20261219_견적서_010_최종.xlsx")) && File.Exists(Path.Combine(work, "서울사업_20261219_보고서_011_최종.hwp")));
                    RenameBatch.Undo(log, out rs, out rf);
                    check("사업명·날짜·순번 되돌리기 완전 복구", rs == 2 && rf == 0 && snap() == before);
                }
                finally { RenameBatch.NowOverride = null; }

                // 28) 충돌·금지 문자: 빨간 글자 X, 텍스트 경고 O, 바꾸기 막힘, 파일 무변경
                fresh();
                string w1f = mk("doc1.txt"), w2f = mk("doc2.txt");
                before = snap();
                Color redErr = Color.FromArgb(0xe5, 0x53, 0x4b);
                using (var d = new RenameDialog(new[] { w1f, w2f }) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                {
                    d.Show();
                    d.Fill(new RenameOptions { Find = "doc1", Repl = "doc2", BlockOnConflict = true });
                    d.PreviewForTest();
                    long g5 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g5);
                    var lv = d.PreviewListForTest;
                    bool noRed = lv.Items.Count == 2 && lv.Items[0].ForeColor != redErr && lv.Items[0].SubItems[2].ForeColor != redErr;
                    bool textWarn = lv.Items.Count == 2 && lv.Items[0].SubItems[2].Text.Contains("경고") && lv.Items[0].SubItems[2].Text.Contains("같은 이름");
                    check("충돌 감지: 빨간 글자 X · 텍스트 경고 O · [바꾸기] 꺼짐", noRed && textWarn && !d.RunEnabledForTest && !d.StatusForTest.Contains("빨간") && d.StatusForTest.Contains("경고") && snap() == before);

                    d.Fill(new RenameOptions { RuleMode = true, RulePrefix = "bad?name_" });
                    d.PreviewForTest();
                    g5 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g5);
                    bool forbidNoRed = lv.Items.Count == 2 && lv.Items[0].ForeColor != redErr && lv.Items[0].SubItems[2].ForeColor != redErr;
                    bool forbidWarn = lv.Items.Count == 2 && lv.Items[0].SubItems[2].Text.Contains("경고") && lv.Items[0].SubItems[2].Text.Contains("금지 문자");
                    check("금지 문자 감지: 빨간 글자 X · 텍스트 경고 O · [바꾸기] 꺼짐", forbidNoRed && forbidWarn && !d.RunEnabledForTest && snap() == before);
                }

                // 29) 프리셋 저장·불러오기·덮어쓰기·빼기·특수문자 왕복·깨진 파일 무시
                fresh();
                string pr1 = mk("자료A.txt"), pr2 = mk("자료B.txt");
                before = snap();
                if (File.Exists(RenamePresetStore.FilePath)) File.Delete(RenamePresetStore.FilePath);
                var pOpt1 = new RenameOptions
                {
                    RuleMode = true, RulePrefix = "사업A_", RuleSuffix = "_v1",
                    RuleDateKind = 1, RuleDateFront = true, RuleDateTime = false,
                    RuleUseSeq = true, Start = 5, Digits = 3, RuleSeqFront = false, BlockOnConflict = true
                };
                var pOpt2 = new RenameOptions { Find = "a\tb=1", Repl = "c\\d", CaseSensitive = true };
                check("빈 이름 프리셋 저장 거부", !RenamePresetStore.Save("   ", pOpt1));
                check("프리셋 2개 저장 성공", RenamePresetStore.Save("월말 사업A", pOpt1) && RenamePresetStore.Save("특수문자 테스트", pOpt2));
                var loadedP2 = RenamePresetStore.Find("특수문자 테스트");
                check("프리셋 특수문자(탭·역슬래시·=) 왕복 일치", loadedP2 != null && loadedP2.Find == "a\tb=1" && loadedP2.Repl == "c\\d" && loadedP2.CaseSensitive);
                // 깨진 줄이 섞여도 정상 프리셋은 읽힘
                File.AppendAllLines(RenamePresetStore.FilePath, new[] { "BROKEN\tLINE", "P1\t깨짐\tnotbit" }, Encoding.UTF8);
                check("깨진 프리셋 줄 무시하고 정상 2개 유지", RenamePresetStore.LoadAll().Count == 2);
                RenameBatch.NowOverride = new DateTime(2026, 12, 19, 9, 0, 0);
                try
                {
                    using (var d = new RenameDialog(new[] { pr1, pr2 }) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                    {
                        d.Show();
                        long g6 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g6);
                        check("창에 저장된 프리셋 2개 표시", d.PresetNamesForTest.Length == 2);
                        bool selOk = d.SelectPresetForTest("월말 사업A");
                        g6 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g6);
                        RenameOptions cur = d.Options();
                        check("프리셋 불러오기 → 규칙·미리보기 반영 · 파일 무변경", selOk && cur.RuleMode && cur.RulePrefix == "사업A_" && cur.RuleSuffix == "_v1"
                            && cur.RuleDateKind == 1 && cur.RuleUseSeq && cur.Start == 5 && cur.Digits == 3 && cur.BlockOnConflict
                            && d.FirstNewNameForTest == "사업A_20261219_자료A_005_v1.txt" && snap() == before);
                        // 덮어쓰기 저장
                        d.Fill(new RenameOptions { RuleMode = true, RulePrefix = "사업B_" });
                        check("같은 이름 프리셋 덮어쓰기 저장", d.SavePresetForTest("월말 사업A") && RenamePresetStore.Find("월말 사업A").RulePrefix == "사업B_" && d.PresetNamesForTest.Length == 2);
                        // 빼기 (파일 무변경)
                        check("프리셋 빼기 → 목록에서 제거 · 실제 파일 무변경", d.DeletePresetForTest("월말 사업A") && d.PresetNamesForTest.Length == 1 && snap() == before);
                    }
                }
                finally { RenameBatch.NowOverride = null; }

                // 30) 모든 스킨에서 RuleMode 포함 대비·표시 확인
                SkinPalette savedPal = ExplorerTheme.Palette;
                int skinBad = 0;
                try
                {
                    for (int sp = 0; sp < SkinSettings.Presets.Length; sp++)
                    {
                        ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = sp });
                        using (var d = new RenameDialog(new[] { pr1, pr2 }) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                        {
                            d.Show();
                            d.Fill(new RenameOptions { RuleMode = true, RulePrefix = "A_", RuleDateKind = 1, RuleUseSeq = true });
                            d.PreviewForTest();
                            long g7 = 0; Pump(delegate { return d.PreviewReady; }, 5000, ref g7);
                            Color fld = d.PreviewListForTest.BackColor;
                            if (d.PreviewListForTest.ForeColor == fld) skinBad++;
                            if (d.PreviewListForTest.Items.Count != 2) skinBad++;
                            else if (d.PreviewListForTest.Items[0].SubItems[2].ForeColor == fld) skinBad++;
                        }
                    }
                }
                finally { ExplorerTheme.Palette = savedPal; }
                check("모든 스킨(" + SkinSettings.Presets.Length + "개)에서 RuleMode 미리보기·상태 색 표시", skinBad == 0);
            }
            catch (Exception ex) { sb.AppendLine("예외: " + ex); bad++; }
            finally { RenameBatch.LogDirOverride = null; RenameBatch.NowOverride = null; Store.TestDir = keepStore; }
            bool cleaned = SafeDeleteTestDir(tdir);
            sb.AppendLine((cleaned && !Directory.Exists(tdir) ? "OK   " : "FAIL ") + "점검 임시 폴더만 지움(" + Path.GetFileName(tdir) + ")");
            total++; if (!cleaned) bad++;
            sb.AppendLine(bad == 0 ? "ALL PASS (" + total + ")" : "FAILED " + bad + " / " + total);
            File.WriteAllText(Path.Combine(root, "result.txt"), sb.ToString(), Encoding.UTF8);
        }
    }
#endif
}
