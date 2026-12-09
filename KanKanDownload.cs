// 방금 내려받은 파일 색칠(12/2): 받은 지 30분 안 된 파일만 목록에 초록으로 칠한다. 파일은 읽기만 하고 안 바꾼다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace KanKan
{
    // 판정. 하나라도 애매하면 안 칠한다(틀린 색보다 안 칠하는 게 낫다). 2026-12-02 엣지·크롬·탐색기 실측 기준.
    internal static class RecentDownload
    {
        internal const int Minutes = 30;
        // 브라우저는 마지막에 다운로드 표시를 써서 고친 시각 = 바뀐 시각(실측 0초). 옮기기·이름 바꾸기는 바뀐 시각만 뒤로 간다.
        private const double MovedSeconds = 5;
        private const FileAttributes CloudOnly = (FileAttributes)0x400000 | FileAttributes.Offline;   // 원드라이브 온라인 전용은 안 연다
        private static readonly string[] Unfinished = { ".crdownload", ".part", ".partial", ".tmp", ".download" };

        internal static bool Enabled = true;
        internal static event Action Changed;
        internal static void SetEnabled(bool on) { if (Enabled == on) return; Enabled = on; if (Changed != null) Changed(); }

        // 색: 순초록. 폴더 비교의 파랑·노랑과 다른 계열. DESIGN OK(#3fb68b)는 청록빛이라 고른 줄(청록)과 비슷해서 안 씀. 왼쪽 띠는 색만으로 구분하지 않게.
        private static readonly Color LightTint = Color.FromArgb(0x22, 0xC5, 0x5E), DarkTint = Color.FromArgb(0x16, 0xA3, 0x4A);
        private static readonly Color LightStripe = Color.FromArgb(0x15, 0x80, 0x3D), DarkStripe = Color.FromArgb(0x4A, 0xDE, 0x80);
        internal static Color RowTint(Color row, bool dark) { return SkinPalette.Mix(row, dark ? DarkTint : LightTint, dark ? .22 : .24); }
        internal static Color Stripe(bool dark) { return dark ? DarkStripe : LightStripe; }
        internal static string TipFor(DateTime until) { return "30분 안에 내려받은 파일이에요(" + until.ToLocalTime().ToString("H시 m분") + "에 풀려요)"; }

        // 파일을 열지 않고 목록에 이미 있는 값만으로 거르기. 복사해 온 파일은 고친 시각이 만든 시각보다 옛것이다.
        private static bool Fresh(string path, DateTime created, DateTime written, DateTime now)
        {
            double age = (now - created).TotalMinutes;
            if (age >= Minutes || age < -2) return false;
            if (written < created || (written - now).TotalMinutes > 2) return false;
            return !Unfinished.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));
        }

        // 압축 풀기도 다운로드 표시가 따라오지만, 받은 주소 대신 내 PC의 zip 경로가 적힌다.
        private static bool FromDownload(string zone)
        {
            bool id = false, host = false, local = false;
            foreach (string raw in zone.Split('\r', '\n'))
            {
                string line = raw.Trim();
                int number;
                if (line.StartsWith("ZoneId=", StringComparison.OrdinalIgnoreCase)) id = Int32.TryParse(line.Substring(7), out number) && number >= 1;
                else if (line.StartsWith("HostUrl=", StringComparison.OrdinalIgnoreCase)) host = true;
                else if (line.StartsWith("ReferrerUrl=", StringComparison.OrdinalIgnoreCase))
                {
                    string from = line.Substring(12);
                    local = from.StartsWith("\\\\") || (from.Length > 2 && from[1] == ':' && from[2] == '\\');
                }
            }
            return id && (host || !local);
        }

        // 내려받은 것이면 색이 풀릴 시각(UTC), 아니면 MinValue. 시각은 모두 UTC, zone은 다운로드 표시 내용(없으면 null).
        internal static DateTime Until(string path, DateTime created, DateTime written, DateTime changed, string zone, DateTime now)
        {
            if (!Fresh(path, created, written, now)) return DateTime.MinValue;
            if (Math.Abs((changed - written).TotalSeconds) > MovedSeconds) return DateTime.MinValue;   // 받은 뒤 옮김·이름 바꿈
            if (zone == null || !FromDownload(zone)) return DateTime.MinValue;
            return created.AddMinutes(Minutes);
        }

        // 목록 줄 하나 확인. null = 아직 모름(드라이브 확인 중·시간 초과) → 다음에 그릴 때 다시.
        // C:는 바로, 다른 고정 디스크는 0.12초 제한, USB·네트워크는 안 본다.
        internal static DateTime? Check(FileSystemInfo entry) { return Enabled ? Judge(entry) : DateTime.MinValue; }

        // 색칠을 꺼도 '오늘 판'은 같은 기준으로 판정한다.
        internal static DateTime? Judge(FileSystemInfo entry)
        {
            if (entry is DirectoryInfo) return DateTime.MinValue;
            string path = entry.FullName;
            DateTime now = DateTime.UtcNow;
            try
            {
                if ((entry.Attributes & CloudOnly) != 0 || !Fresh(path, entry.CreationTimeUtc, entry.LastWriteTimeUtc, now)) return DateTime.MinValue;
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw;
                return DateTime.MinValue;
            }
            bool? may = MayOpen(entry);
            if (may != true) return may == null ? (DateTime?)null : DateTime.MinValue;
            return SlowGuard.Run<DateTime?>(path, () => Read(path, now), null, 120);
        }

        // 다운로드 표시를 열어 봐도 되는 곳인가: C:·다른 고정 디스크만. USB·네트워크·온라인 전용은 안 연다. null = 드라이브 확인 중
        internal static bool? MayOpen(FileSystemInfo entry)
        {
            if ((entry.Attributes & CloudOnly) != 0) return false;
            string path = entry.FullName;
            if (SlowGuard.IsSystemPath(path)) return true;
            if (path.StartsWith("\\\\")) return false;
            int kind = PreviewPanel.DriveProbe.Peek(SlowGuard.RootOf(path));
            return kind == -1 ? (bool?)null : kind == 1;
        }

        // 다운로드 표시(Zone.Identifier) 내용. 없거나 못 읽으면 null
        internal static string ReadZone(string path)
        {
            using (var h = CreateFileW(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                using (var reader = new StreamReader(new FileStream(h, FileAccess.Read), Encoding.UTF8))
                {
                    var buffer = new char[65536];
                    return new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
                }
            }
        }

        private static DateTime Read(string path, DateTime now)
        {
            BasicInfo info;
            using (var h = CreateFileW(path, 0x80, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))   // 속성만 읽기(다른 프로그램을 안 막음)
                if (h.IsInvalid || !GetFileInformationByHandleEx(h, 0, out info, Marshal.SizeOf(typeof(BasicInfo)))) return DateTime.MinValue;
            return Until(path, DateTime.FromFileTimeUtc(info.Created), DateTime.FromFileTimeUtc(info.Written), DateTime.FromFileTimeUtc(info.Changed), ReadZone(path), now);
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct BasicInfo { public long Created, Accessed, Written, Changed; public uint Attributes; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out BasicInfo info, int size);
    }

    // 파일 목록 쪽: 그릴 때(보이는 줄만) 한 번 확인해 줄에 기억하고, 칠한 줄이 있을 때만 풀릴 시각에 한 번 깨어난다.
    internal sealed partial class FileRows
    {
        private readonly Timer downloadTimer = new Timer();
        private DateTime downloadNext;

        internal FileSystemInfo OnlySelected() { return list.SelectedIndices.Count == 1 ? ((FileRow)list.SelectedItems[0]).Entry : null; }

        private void TellSelection()
        {
            var window = FindForm() as MainForm;
            if (window != null) window.QueueDownloadOrigin();
        }

        private void InitDownloadMarks()
        {
            list.SelectedIndexChanged += delegate { TellSelection(); };   // 창 아래 '받은 곳'
            downloadTimer.Tick += delegate { ExpireDownloadMarks(); };
            RecentDownload.Changed += ResetDownloadMarks;
        }

        private void CloseDownloadMarks()
        {
            RecentDownload.Changed -= ResetDownloadMarks;
            downloadTimer.Dispose();
        }

        private bool IsDownloaded(ListViewItem item)
        {
            var row = item as FileRow;
            if (row == null || !RecentDownload.Enabled) return false;
            if (!row.DownloadChecked)
            {
                DateTime? until = RecentDownload.Check(row.Entry);
                if (until == null) return false;
                row.DownloadChecked = true;
                row.DownloadUntil = until.Value;
                if (row.DownloadUntil != DateTime.MinValue) { SetRowTip(row); WakeAt(row.DownloadUntil); }
            }
            return row.DownloadUntil > DateTime.UtcNow;
        }

        private void DrawDownloadStripe(Graphics g, Rectangle row)
        {
            using (var brush = new SolidBrush(RecentDownload.Stripe(ExplorerTheme.IsDark))) g.FillRectangle(brush, row.Left, row.Top + 1, 3, Math.Max(1, row.Height - 2));
        }

        // 줄 풍선 = 메모 + (칠한 줄이면) 내려받은 파일 안내
        private void SetRowTip(ListViewItem item)
        {
            string tip = FileNotes.MemoOf(item.Tag as string);
            var row = item as FileRow;
            if (row != null && row.DownloadUntil > DateTime.UtcNow) tip = (tip.Length == 0 ? "" : tip + "\n") + RecentDownload.TipFor(row.DownloadUntil);
            item.ToolTipText = tip;
        }

        private void WakeAt(DateTime until)
        {
            if (downloadTimer.Enabled && downloadNext <= until) return;
            downloadNext = until;
            downloadTimer.Stop();
            downloadTimer.Interval = (int)Math.Max(200, (until - DateTime.UtcNow).TotalMilliseconds + 200);
            downloadTimer.Start();
        }

        private IEnumerable<FileRow> AllRows() { return (fillRows ?? list.Items.Cast<ListViewItem>().ToList()).Cast<FileRow>(); }

        private void ExpireDownloadMarks()
        {
            downloadTimer.Stop();
            DateTime now = DateTime.UtcNow;
            foreach (FileRow row in AllRows())
            {
                if (row.DownloadUntil == DateTime.MinValue) continue;
                if (row.DownloadUntil > now) { WakeAt(row.DownloadUntil); continue; }
                row.DownloadUntil = DateTime.MinValue;
                SetRowTip(row);
            }
            list.Invalidate();
        }

        // 설정을 켜고 끌 때: 기억한 결과를 버리고 다시 그린다
        private void ResetDownloadMarks()
        {
            downloadTimer.Stop();
            foreach (FileRow row in AllRows())
            {
                if (!row.DownloadChecked) continue;
                row.DownloadChecked = false;
                row.DownloadUntil = DateTime.MinValue;
                SetRowTip(row);
            }
            list.Invalidate();
        }
    }

    // '어디서 받았지?': 고른 파일의 다운로드 표시에서 사이트 이름만 뽑는다. 읽기만 하고 저장·기록·전송하지 않는다.
    internal static class DownloadOrigin
    {
        internal const string Unknown = "받은 곳: 확인 안 됨";
        private const int MaxName = 60;

        // 사이트 이름만(경로·? 뒤 꼬리표·계정·포트는 아예 안 씀). 웹 주소가 아니면 null
        private static string SiteOf(string address)
        {
            if (address.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)) address = address.Substring(5);
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https" && uri.Scheme != "ftp")) return null;
            string host = uri.Host;
            if (host.Length == 0) return null;
            // 긴 이름은 앞을 자른다: 진짜 사이트는 끝에 있다(google.com.….다른곳 같은 속임 방지)
            return host.Length <= MaxName ? host : "…" + host.Substring(host.Length - MaxName);
        }

        // 보던 페이지(ReferrerUrl)를 앞세우고, 파일이 온 서버(HostUrl)가 다르면 덧붙인다
        internal static string Line(string zone)
        {
            string page = null, server = null;
            foreach (string raw in (zone ?? "").Split('\r', '\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("ReferrerUrl=", StringComparison.OrdinalIgnoreCase)) page = SiteOf(line.Substring(12));
                else if (line.StartsWith("HostUrl=", StringComparison.OrdinalIgnoreCase)) server = SiteOf(line.Substring(8));
            }
            string site = page ?? server;
            if (site == null) return Unknown;
            return site + "에서 받음" + (server != null && server != site ? " (파일 서버 " + server + ")" : "");
        }

        // 폴더면 null(안 보임)
        internal static string LineFor(FileSystemInfo entry)
        {
            if (!(entry is FileInfo)) return null;
            string path = entry.FullName;
            try
            {
                if (RecentDownload.MayOpen(entry) != true) return Unknown;
                return SlowGuard.Run(path, () => Line(RecentDownload.ReadZone(path)), Unknown, 120);
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw;
                return Unknown;
            }
        }
    }

    // 창 아래 줄 오른쪽: 파일 하나를 고르면 받은 곳
    public partial class MainForm
    {
        private readonly ToolStripStatusLabel origin = new ToolStripStatusLabel { Visible = false };
        private readonly Timer originTimer = new Timer { Interval = 200 };

        private void InitDownloadOrigin(StatusStrip strip)
        {
            strip.ShowItemToolTips = true;
            origin.Padding = new Padding(8, 3, 8, 3);
            origin.ToolTipText = "고른 파일을 받은 사이트예요(Windows가 파일에 적어 둔 것을 읽기만 해요)\n모르는 파일이거나 같은 곳에서 다시 받을 때 써요";
            strip.Items.Add(origin);
            originTimer.Tick += delegate { ShowDownloadOrigin(); };
            FormClosed += delegate { originTimer.Dispose(); };
        }

        // 고른 것이 바뀌면 잠깐 뒤 한 번만(여러 개를 한꺼번에 고를 때 한 번)
        internal void QueueDownloadOrigin() { if (!originTimer.Enabled) originTimer.Start(); }

        private void ShowDownloadOrigin()
        {
            originTimer.Stop();
            BrowserHost current = Active == null ? null : Active.Current;
            FileSystemInfo only = current == null ? null : current.OnlySelectedEntry();
            string line = only == null ? null : DownloadOrigin.LineFor(only);
            origin.ForeColor = ExplorerTheme.SubInk(ExplorerTheme.Toolbar);
            origin.Text = line ?? "";
            origin.Visible = line != null;
        }
    }

#if KANKAN_TESTS
    // 점검(평소엔 안 씀): KANKAN_TEST_DLCOLOR="빈 작업 폴더"(그 안에 시험 exe를 둠) → dl_test.txt · 대비표 · 캡처. 진짜 입력·초점은 안 씀.
    internal static class DownloadSelfTest
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref RecentDownload.BasicInfo info, int size);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        internal const string WebZone = "[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.com/a.zip\r\n";

        internal static void Mark(string path, string zone)
        {
            using (var h = RecentDownload.CreateFileW(path + ":Zone.Identifier", 0x40000000, 7, IntPtr.Zero, 2, 0, IntPtr.Zero))
            using (var s = new FileStream(h, FileAccess.Write))
            {
                byte[] b = Encoding.ASCII.GetBytes(zone); s.Write(b, 0, b.Length);
            }
        }

        // 만든·고친·바뀐 시각을 통째로 지정(30분 경계 시험용)
        internal static void Times(string path, DateTime utc)
        {
            using (var h = RecentDownload.CreateFileW(path, 0x100, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                var info = new RecentDownload.BasicInfo { Created = utc.ToFileTimeUtc(), Written = utc.ToFileTimeUtc(), Changed = utc.ToFileTimeUtc() };
                if (!SetFileInformationByHandle(h, 0, ref info, Marshal.SizeOf(typeof(RecentDownload.BasicInfo)))) throw new IOException("시각 지정 실패 " + Marshal.GetLastWin32Error());
            }
        }

        // 브라우저가 하는 순서 그대로: 임시 이름으로 쓰기 → 진짜 이름으로 바꾸기 → 다운로드 표시
        private static string Download(string folder, string name, string zone)
        {
            string temp = Path.Combine(folder, name + ".crdownload"), done = Path.Combine(folder, name);
            File.WriteAllBytes(temp, new byte[2048]);
            File.Move(temp, done);
            if (zone != null) Mark(done, zone);
            return done;
        }

        private static IEnumerable<Control> Tree(Control c) { return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Tree(x))); }

        private static void Pump(int ms)
        {
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        }

        private static Bitmap Capture(Form form)
        {
            var bmp = new Bitmap(form.Width, form.Height);
            using (Graphics g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(form.Handle, dc, 2); g.ReleaseHdc(dc); }
            return bmp;
        }

        private static ListView List(MainForm form) { return Tree(form.TestPane(0).Current).OfType<ListView>().First(l => l.Visible && l.Items.Count > 0); }

        private static ListViewItem Row(MainForm form, string name) { return List(form).Items.Cast<ListViewItem>().FirstOrDefault(i => Path.GetFileName((string)i.Tag) == name); }

        private static bool Near(Color a, Color b) { return Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.G - b.G) <= 2 && Math.Abs(a.B - b.B) <= 2; }

        // 화면 그림에서 그 줄이 초록(바탕 + 왼쪽 띠)인지
        private static bool Painted(MainForm form, string name, out string detail)
        {
            ListView list = List(form);
            ListViewItem item = Row(form, name);
            if (item == null) { detail = "줄 없음"; return false; }
            using (Bitmap bmp = Capture(form))
            {
                Point origin = list.PointToScreen(Point.Empty);
                int x = origin.X - form.Left, y = origin.Y - form.Top;
                Rectangle r = item.Bounds;
                bool details = list.View == View.Details;
                Color fill = bmp.GetPixel(x + (details ? r.Left + list.Columns[0].Width + 2 : r.Right - 3), y + (details ? r.Top + 3 : r.Top + r.Height / 2));
                Color edge = bmp.GetPixel(x + r.Left + 1, y + r.Top + r.Height / 2);
                Color back = item.Index % 2 == 0 ? ExplorerTheme.Field : ExplorerTheme.Surface;
                Color want = RecentDownload.RowTint(back, ExplorerTheme.IsDark);
                bool tint = Near(fill, want), stripe = Near(edge, RecentDownload.Stripe(ExplorerTheme.IsDark));
                detail = "바탕=" + fill.Name + " 기대=" + want.Name + " 띠=" + edge.Name + " 풍선=" + item.ToolTipText.Replace("\n", " / ");
                return tint && stripe && want.ToArgb() != back.ToArgb();
            }
        }

        internal static void Run(string work)
        {
            var log = new StringBuilder();
            int fails = 0, count = 0;
            string outFile = Path.Combine(work, "dl_test.txt");
            Action<string, bool, string> check = delegate(string title, bool ok, string detail)
            {
                count++; if (!ok) fails++;
                log.AppendLine((ok ? "[통과] " : "[실패] ") + title + (detail.Length > 0 ? " · " + detail : ""));
                File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
            };
            if (!AppDomain.CurrentDomain.BaseDirectory.StartsWith(Path.GetFullPath(work), StringComparison.OrdinalIgnoreCase))
            { check("시험 exe는 점검 폴더 안에 두어야 함", false, ""); return; }

            // ── 1. 판정 규칙(시각·표시만) ──
            DateTime now = DateTime.UtcNow, none = DateTime.MinValue;
            Func<double, DateTime> ago = m => now.AddMinutes(-m);
            string file = @"C:\받는곳\a.zip", kakao = @"C:\s\Documents\카카오톡 받은 파일\a.jpg";
            Func<string, double, double, double, string, DateTime> judge = (p, c, w, ch, z) => RecentDownload.Until(p, ago(c), ago(w), ago(ch), z, now);
            check("내려받은 것 → 칠함(만든 지 30분에 풀림)", judge(file, 1, .98, .98, WebZone) == ago(1).AddMinutes(30), "");
            check("20분 걸린 큰 다운로드 → 칠함", judge(file, 21, 1, 1, WebZone) != none, "");
            check("탐색기 복사(고친 시각이 옛것) → 안 칠함", judge(file, 1, 11, 1, WebZone) == none, "");
            check("받자마자 2초 뒤 복사 → 안 칠함", judge(file, 1, 1 + 2 / 60.0, 1 + 2 / 60.0, WebZone) == none, "");
            check("받은 뒤 1분 지나 옮김·이름 바꿈 → 안 칠함", judge(file, 5, 5, 4, WebZone) == none, "");
            check("오래된 것(31분) → 안 칠함", judge(file, 31, 31, 31, WebZone) == none, "");
            check("경계: 29분 59초 → 칠함", judge(file, 30 - 1 / 60.0, 30 - 1 / 60.0, 30 - 1 / 60.0, WebZone) != none, "");
            check("경계: 30분 → 풀림", judge(file, 30, 30, 30, WebZone) == none, "");
            check("지난주 받은 걸 방금 고침 → 안 칠함", judge(file, 7 * 1440, .1, .1, WebZone) == none, "");
            check("다운로드 표시 없음 → 안 칠함", judge(file, 1, 1, 1, null) == none, "");
            check("ZoneId 없는 표시 → 안 칠함", judge(file, 1, 1, 1, "[ZoneTransfer]\r\n") == none, "");
            check("압축 풀기(주소 대신 내 PC의 zip 경로) → 안 칠함", judge(file, 1, 1, 1, "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=C:\\s\\a.zip\r\n") == none, "");
            check("네트워크 zip에서 푼 것 → 안 칠함", judge(file, 1, 1, 1, "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=\\\\srv\\a.zip\r\n") == none, "");
            check("브라우저(참고 주소 + 받은 주소) → 칠함", judge(file, 1, 1, 1, "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://a.kr/\r\nHostUrl=https://a.kr/a.zip\r\n") != none, "");
            check("메일 첨부(ZoneId만) → 칠함", judge(file, 1, 1, 1, "[ZoneTransfer]\r\nZoneId=3\r\n") != none, "");
            check("카톡 받은 파일 폴더(표시 없음) → 칠함", judge(kakao, 2, 1.99, 1.99, null) != none, "");
            check("카톡 폴더에 복사해 넣음 → 안 칠함", judge(kakao, 2, 90, 2, null) == none, "");
            check("카톡 폴더로 옮겨 옴 → 안 칠함", judge(kakao, 5, 5, 1, null) == none, "");
            check("시각이 미래 → 안 칠함", judge(file, -10, -10, -10, WebZone) == none && judge(file, 1, -10, -10, WebZone) == none, "");
            check("받는 중인 임시 파일(.crdownload·.part·.tmp) → 안 칠함", new[] { ".crdownload", ".part", ".tmp", ".partial" }.All(x => judge(file + x, 1, 1, 1, WebZone) == none), "");

            // ── 2. 진짜 파일 ──
            string files = Path.Combine(work, "files"), other = Path.Combine(work, "other"), kk = Path.Combine(work, "카카오톡 받은 파일");
            foreach (string d in new[] { files, other, kk }) { if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); }
            Func<string, bool> real = p => { DateTime? u = RecentDownload.Check(new FileInfo(p)); return u.HasValue && u.Value > DateTime.UtcNow; };
            string source = Download(other, "source.zip", WebZone), moving = Download(other, "moved.zip", WebZone), renaming = Download(other, "before.zip", WebZone);
            Pump(6500);
            string got = Download(files, "got.zip", WebZone);
            string copied = Path.Combine(files, "copied.zip"); File.Copy(source, copied);
            string moved = Path.Combine(files, "moved.zip"); File.Move(moving, moved);
            string renamed = Path.Combine(other, "after.zip"); File.Move(renaming, renamed);
            string plain = Path.Combine(files, "plain.txt"); File.WriteAllText(plain, "새로 만든 문서");
            string old = Download(files, "old.zip", WebZone); Times(old, DateTime.UtcNow.AddMinutes(-31));
            string nearly = Download(files, "nearly.zip", WebZone); Times(nearly, DateTime.UtcNow.AddMinutes(-29));
            string talk = Download(kk, "talk.jpg", null);
            check("실제 파일: 내려받음 → 칠함", real(got), "");
            check("실제 파일: 복사해 옴 → 안 칠함", !real(copied), "");
            check("실제 파일: 옮겨 옴 → 안 칠함", !real(moved), "");
            check("실제 파일: 받은 뒤 이름 바꿈 → 안 칠함", !real(renamed), "");
            check("실제 파일: 새로 만든 문서(표시 없음) → 안 칠함", !real(plain), "");
            check("실제 파일: 31분 전 → 안 칠함", !real(old), "");
            check("실제 파일: 29분 전 → 아직 칠함", real(nearly), "");
            check("실제 파일: 카톡 받은 파일 폴더 → 칠함", real(talk), "");
            check("폴더는 안 칠함", RecentDownload.Check(new DirectoryInfo(files)) == DateTime.MinValue, "");
            RecentDownload.SetEnabled(false);
            check("설정 끔 → 안 칠함", !real(got), "");
            RecentDownload.SetEnabled(true);

            // 줄 하나 확인하는 비용: 받은 파일(파일을 열어 봄)과 오래된 파일(목록 값만으로 거름)
            string many = Path.Combine(work, "many");
            if (Directory.Exists(many)) Directory.Delete(many, true);
            Directory.CreateDirectory(many);
            for (int i = 0; i < 1000; i++) Download(many, "f" + i + ".dat", WebZone);
            for (int i = 0; i < 1000; i++) { string f = Path.Combine(many, "o" + i + ".dat"); File.WriteAllText(f, "x"); File.SetCreationTimeUtc(f, DateTime.UtcNow.AddDays(-2)); }
            Func<string, double[]> cost = pattern =>
            {
                FileInfo[] set = new DirectoryInfo(many).GetFiles(pattern);
                var t = Stopwatch.StartNew(); int hit = 0;
                foreach (FileInfo f in set) { DateTime? u = RecentDownload.Check(f); if (u.HasValue && u.Value > DateTime.UtcNow) hit++; }
                return new[] { t.Elapsed.TotalMilliseconds * 1000 / set.Length, hit };
            };
            double[] fresh = cost("f*.dat"), stale = cost("o*.dat");
            check("확인 비용: 받은 파일 1,000개 모두 칠함 · 1개에 2ms 미만", fresh[1] == 1000 && fresh[0] < 2000, "1개 " + fresh[0].ToString("0") + "µs · 칠함 " + fresh[1]);
            check("확인 비용: 오래된 파일 1,000개는 파일을 안 열고 거름(1개에 0.05ms 미만)", stale[1] == 0 && stale[0] < 50, "1개 " + stale[0].ToString("0.0") + "µs");

            // ── 어디서 받았지: 사이트 이름만 ──
            const string unknown = "받은 곳: 확인 안 됨";
            Func<string, string> from = z => DownloadOrigin.Line(z == null ? null : "[ZoneTransfer]\r\nZoneId=3\r\n" + z);
            check("받은 곳: 보통 주소", from("HostUrl=https://example.com/files/a.zip") == "example.com에서 받음", from("HostUrl=https://example.com/files/a.zip"));
            string drive = "ReferrerUrl=https://drive.google.com/\r\nHostUrl=https://doc-0k.googleusercontent.com/securesc/ya29TOKEN/a.pdf?sig=SECRET123#frag";
            check("받은 곳: 보던 사이트 + 파일 서버", from(drive) == "drive.google.com에서 받음 (파일 서버 doc-0k.googleusercontent.com)", from(drive));
            string secret = from("HostUrl=https://id:pw@files.example.com:8443/t/FAKEPATHPART/보고서.pdf?token=SECRET123&x=1#frag");
            check("받은 곳: 긴 꼬리표·계정·토큰은 안 보임", secret == "files.example.com에서 받음", secret);
            check("받은 곳: 파일 주소 없이 보던 곳만", from("ReferrerUrl=https://www.example.kr/page?id=1") == "www.example.kr에서 받음", from("ReferrerUrl=https://www.example.kr/page?id=1"));
            check("받은 곳: 두 주소의 사이트가 같으면 한 번만", from("ReferrerUrl=https://a.kr/p\r\nHostUrl=https://a.kr/f.zip") == "a.kr에서 받음", "");
            check("받은 곳: blob 주소", from("HostUrl=blob:https://web.example.com/1b9d6bcd-bbfd") == "web.example.com에서 받음", from("HostUrl=blob:https://web.example.com/1b9d6bcd-bbfd"));
            check("받은 곳: 주소 줄 없음(ZoneId만) → 확인 안 됨", from("") == unknown, from(""));
            check("받은 곳: 다운로드 표시 없음 → 확인 안 됨", from(null) == unknown, "");
            var odd = new[] { "HostUrl=about:blank", "HostUrl=about:internet", "HostUrl=file:///C:/s/secret.zip", "ReferrerUrl=C:\\s\\secret.zip",
                "ReferrerUrl=\\\\server\\share\\a.zip", "HostUrl=data:text/plain;base64,QUJD", "HostUrl=javascript:alert(1)", "HostUrl=그냥 글자", "HostUrl=", "HostUrl=http://" };
            var leaked = odd.Where(z => from(z) != unknown).Select(z => z + " → " + from(z)).ToArray();
            check("받은 곳: about·file·내 PC 경로·data·이상한 값 → 확인 안 됨", leaked.Length == 0, String.Join(" / ", leaked));
            check("받은 곳: about:blank 파일 주소는 건너뛰고 보던 곳", from("ReferrerUrl=https://a.kr/\r\nHostUrl=about:internet") == "a.kr에서 받음", "");
            string huge = from("HostUrl=https://example.com/" + new string('A', 30000));
            string longHost = from("HostUrl=https://google.com." + String.Join(".", Enumerable.Repeat("aaaaaaaaaaaaaaaaaaaa", 5).ToArray()) + ".real-site.example/x");
            check("받은 곳: 아주 긴 값", huge == "example.com에서 받음" && longHost.Length <= 75 && longHost.StartsWith("…") && longHost.EndsWith(".real-site.example에서 받음"), longHost);

            // ── 3. 화면(창은 화면 밖) ──
            string view = Path.Combine(work, "view");
            if (Directory.Exists(view)) Directory.Delete(view, true);
            Directory.CreateDirectory(view);
            string vCopy = Path.Combine(view, "나_복사한것.zip"); File.Copy(source, vCopy);
            File.WriteAllText(Path.Combine(view, "다_내가만든문서.txt"), "x");
            string vOld = Download(view, "라_어제받은것.pdf", WebZone); Times(vOld, DateTime.UtcNow.AddDays(-1));
            Download(view, "가_방금받은것.zip", WebZone);
            Download(view, "마_받은도면.dwg", WebZone);
            string vEnd = Download(view, "바_곧풀림.xlsx", WebZone); Times(vEnd, DateTime.UtcNow.AddMinutes(-30).AddSeconds(25));
            Download(view, "아_드라이브받은것.pdf", "[ZoneTransfer]\r\nZoneId=3\r\n" + drive + "\r\n");
            Directory.CreateDirectory(Path.Combine(view, "자_폴더"));
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllText(Path.Combine(Store.Dir, "새소식.json"), "[]", Encoding.UTF8);
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), new[] { "layout=1", "welcome=0", "preview=0", "dashboard=0",
                "browserFolderCatch=0", "pane0=0\t" + view }, Encoding.UTF8);
            var clock = Stopwatch.StartNew();
            using (var form = new MainForm())
            {
                form.TestQuiet = true; form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual; form.Bounds = new Rectangle(-32000, -32000, 1100, 620);
                form.Show(); Pump(1500);
                form.TestPane(0).ChangeLook(FolderLook.Grid); Pump(1500);
                string d;
                check("화면: 방금 받은 것 → 초록 + 띠", Painted(form, "가_방금받은것.zip", out d), d);
                check("화면: 풍선 글", Row(form, "가_방금받은것.zip").ToolTipText.StartsWith("30분 안에 내려받은 파일이에요(") && Row(form, "가_방금받은것.zip").ToolTipText.EndsWith("에 풀려요)"), Row(form, "가_방금받은것.zip").ToolTipText);
                foreach (string name in new[] { "나_복사한것.zip", "다_내가만든문서.txt", "라_어제받은것.pdf" })
                    check("화면: 안 칠함 · " + name, !Painted(form, name, out d) && Row(form, name).ToolTipText.Length == 0, d);
                bool before = Painted(form, "바_곧풀림.xlsx", out d);
                check("화면: 곧 풀릴 것은 아직 초록", before, d + " · 시험 시작 뒤 " + clock.ElapsedMilliseconds + "ms");
                Pump(Math.Max(0, 27000 - (int)clock.ElapsedMilliseconds));
                bool after = Painted(form, "바_곧풀림.xlsx", out d);
                check("화면: 30분이 되면 저절로 풀림(타이머)", before && !after && Row(form, "바_곧풀림.xlsx").ToolTipText.Length == 0, d);
                check("화면: 다른 받은 파일은 계속 초록", Painted(form, "가_방금받은것.zip", out d), d);

                Download(view, "사_보는중도착.hwp", WebZone); Pump(2500);
                check("화면: 폴더를 보는 중에 도착 → 초록", Painted(form, "사_보는중도착.hwp", out d), d);

                FileNotes.SetMemo(new[] { Path.Combine(view, "가_방금받은것.zip") }, "시험 메모"); Pump(800);
                Painted(form, "가_방금받은것.zip", out d);
                check("메모와 풍선이 같이 보임", Row(form, "가_방금받은것.zip").ToolTipText.StartsWith("시험 메모\n30분 안에"), d);
                FileNotes.SetMemo(new[] { Path.Combine(view, "가_방금받은것.zip") }, ""); Pump(800);

                RecentDownload.SetEnabled(false); Pump(500);
                check("화면: 설정 끔 → 바로 안 칠함", !Painted(form, "가_방금받은것.zip", out d) && Row(form, "가_방금받은것.zip").ToolTipText.Length == 0, d);
                check("설정 끔이 저장됨", form.TestSessionLines().Contains("dlColor=0"), "");
                RecentDownload.SetEnabled(true); Pump(500);
                check("화면: 다시 켜면 초록", Painted(form, "가_방금받은것.zip", out d), d);

                form.TestPane(0).ChangeLook(FolderLook.Tiles); Pump(1500);
                check("타일 보기에서도 초록", Painted(form, "마_받은도면.dwg", out d), d);
                using (Bitmap b = Capture(form)) b.Save(Path.Combine(work, "tiles.png"));
                form.TestPane(0).ChangeLook(FolderLook.Grid); Pump(1500);
                foreach (var shot in new[] { new[] { "0", "light" }, new[] { "3", "dark" }, new[] { "4", "forest" } })
                {
                    form.TestSkinScript("1:" + shot[0]); Pump(1500);
                    List(form).SelectedItems.Clear(); Row(form, "마_받은도면.dwg").Selected = true; Pump(300);
                    check("화면: 스킨 " + shot[1] + " 초록", Painted(form, "가_방금받은것.zip", out d), d);
                    using (Bitmap b = Capture(form)) b.Save(Path.Combine(work, shot[1] + ".png"));
                }
                form.TestSkinScript("1:0"); Pump(1500);
                Func<string[], string> pick = names => { List(form).SelectedItems.Clear(); foreach (string n in names) Row(form, n).Selected = true; Pump(600); return form.TestOrigin; };
                string o = pick(new[] { "아_드라이브받은것.pdf" });
                check("화면: 받은 파일 하나 고름 → 받은 곳 한 줄", o == "drive.google.com에서 받음 (파일 서버 doc-0k.googleusercontent.com)", o ?? "(숨김)");
                using (Bitmap b = Capture(form)) b.Save(Path.Combine(work, "origin.png"));
                o = pick(new[] { "나_복사한것.zip" });
                check("화면: 복사한 받은 파일도 받은 곳은 보임", o == "example.com에서 받음", o ?? "(숨김)");
                o = pick(new[] { "다_내가만든문서.txt" });
                check("화면: 표시 없는 파일 → 확인 안 됨", o == unknown, o ?? "(숨김)");
                check("화면: 폴더를 고르면 숨김", pick(new[] { "자_폴더" }) == null, "");
                check("화면: 두 개 고르면 숨김", pick(new[] { "아_드라이브받은것.pdf", "다_내가만든문서.txt" }) == null, "");
                check("화면: 아무것도 안 고르면 숨김", pick(new string[0]) == null, "");
                pick(new[] { "아_드라이브받은것.pdf" });
                form.TestPane(0).NewTab(files, true); Pump(1500);
                check("화면: 다른 탭으로 가면 숨김", form.TestOrigin == null, form.TestOrigin ?? "(숨김)");
                form.Close();
            }
            var kept = Directory.GetFiles(Store.Dir, "*", SearchOption.AllDirectories)
                .Where(f => { string body = File.ReadAllText(f, Encoding.UTF8); return body.Contains("googleusercontent") || body.Contains("SECRET123"); }).ToArray();
            check("받은 주소를 설정·기록 파일에 남기지 않음", kept.Length == 0, String.Join(",", kept.Select(Path.GetFileName).ToArray()));

            // ── 4. 스킨 10종 × 바탕 11 대비 ──
            var table = new StringBuilder("# 내려받은 파일 색·받은 곳 글 대비 (스킨마다 기본 바탕 · 마지막 줄은 스킨 10 × 바탕 11 = 110조합의 가장 낮은 값)\n\n| 스킨 | 글/초록 바탕(4.5) | 흐린 글(4.5) | 띠/초록 바탕(3.0) | 띠/고른 줄(3.0) | 강조 겹침 글(4.5) | 받은 곳 글/아래 줄(4.5) |\n|---|---|---|---|---|---|---|\n");
            var low = new List<string>();
            SkinPalette keep = ExplorerTheme.Palette;
            double[] worst = { 99, 99, 99, 99, 99, 99 };
            for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
            {
                double[] min = { 99, 99, 99, 99, 99, 99 }, own = null;
                for (int back = 0; back < SkinSettings.BackgroundLabels.Length; back++)
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset, Background = back });
                    bool dark = ExplorerTheme.IsDark;
                    foreach (Color row in new[] { ExplorerTheme.Field, ExplorerTheme.Surface })
                    {
                        Color tint = RecentDownload.RowTint(row, dark);
                        double[] now5 = { ExplorerTheme.Contrast(ExplorerTheme.Text, tint), ExplorerTheme.Contrast(ExplorerTheme.SubInk(tint), tint),
                            ExplorerTheme.Contrast(RecentDownload.Stripe(dark), tint), ExplorerTheme.Contrast(RecentDownload.Stripe(dark), ExplorerTheme.Tab),
                            ExplorerTheme.Contrast(ExplorerTheme.Text, SkinPalette.Mix(tint, ExplorerTheme.Accent(0), .26)),
                            ExplorerTheme.Contrast(ExplorerTheme.SubInk(ExplorerTheme.Toolbar), ExplorerTheme.Toolbar) };
                        for (int i = 0; i < 6; i++) min[i] = Math.Min(min[i], now5[i]);
                    }
                    if (back == 0) own = (double[])min.Clone();
                }
                double[] need = { 4.5, 4.5, 3.0, 3.0, 4.5, 4.5 };
                for (int i = 0; i < 6; i++) { worst[i] = Math.Min(worst[i], min[i]); if (min[i] < need[i]) low.Add(SkinSettings.Presets[preset] + " 칸" + i + " " + min[i].ToString("0.00")); }
                table.Append("| " + SkinSettings.Presets[preset] + " | " + String.Join(" | ", own.Select(v => v.ToString("0.00")).ToArray()) + " |\n");
            }
            table.Append("| **110조합 최저** | " + String.Join(" | ", worst.Select(v => v.ToString("0.00")).ToArray()) + " |\n");
            ExplorerTheme.Palette = keep;
            File.WriteAllText(Path.Combine(work, "contrast.md"), table.ToString(), Encoding.UTF8);
            check("스킨 대비 110조합 기준 통과", low.Count == 0, String.Join(" / ", low.Take(12).ToArray()));

            log.AppendLine("다운로드 색 시험 " + count + "개 · " + (fails == 0 ? "모두 통과" : "실패 " + fails + "건"));
            File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
        }
    }
#endif
}
