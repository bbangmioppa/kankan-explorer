// v1.9.8 미리보기 넘겨 보기: 엑셀 시트 전환 · 한글(hwp·hwpx) 쪽 넘기기 · PDF 쪽 다시 그리기(넉넉히 기다림)
// 한글 쪽 그림 변환과 PDF 재시도 처리.
// rhwp.exe(MIT · 칸칸 옆 또는 rhwp 폴더)가 한글을 PDF로 바꾸고, 칸칸의 PDF 보기(쪽 넘김·확대)에 넣는다.
// rhwp.exe가 없으면 예전처럼 글로만 보여 준다. 바꾼 PDF는 %TEMP%\KanKan\hwppdf 에 14일 보관. C# 5.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed partial class PreviewPanel
    {
        private const int PdfPatientMs = 25000;        // 사람이 누른 쪽 넘기기: 25초까지 기다림
        private const long HwpPagesLimit = 40L * 1024 * 1024;
        private const int HwpConvertMs = 45000;

        private string hwpBusyKey;
        private int hwpPagesGen = -1, pdfAutoGen = -1;   // 이 미리보기(generation)에서 이미 해 봤으면 다시 안 함

        // ── 엑셀 시트 ──
        private bool SheetMode { get { return direct != null && direct.PdfBytes == null && direct.SheetNames != null && direct.SheetNames.Length > 1; } }

        private void PagingTips(string back, string forward)
        {
            tips.SetToolTip(pdfPrevious, back);
            tips.SetToolTip(pdfNext, forward);
            pdfPrevious.AccessibleName = back;
            pdfNext.AccessibleName = forward;
        }

        private void UpdateSheetNavigation()
        {
            int count = direct.SheetNames.Length, at = Math.Max(0, Math.Min(count - 1, direct.SheetIndex));
            string name = direct.SheetNames[at];
            if (name.Length > 14) name = name.Substring(0, 13) + "…";
            pdfNavigation.Text = pdfBusy ? L.T("시트를 불러오는 중…") : L.F("시트 {0} / {1} · {2}", at + 1, count, name);
            pdfNavigation.Size = new Size(TextRenderer.MeasureText(pdfNavigation.Text, pdfNavigation.Font).Width + 6, pdfPrevious.Height);
            pdfNavigation.Show();
            PagingTips(L.T("이전 시트"), L.T("다음 시트"));
            tips.SetToolTip(pdfNavigation, L.F("이 엑셀 파일의 시트: {0}", String.Join(", ", direct.SheetNames)));
            pdfPrevious.Visible = pdfNext.Visible = true;
            pdfPrevious.Enabled = !pdfBusy && at > 0;
            pdfNext.Enabled = !pdfBusy && at + 1 < count;
            pdfRetry.Visible = false;
        }

        internal void MoveSheet(int index)
        {
            if (!SheetMode || pdfBusy || useWindowsThumbnail) return;
            if (index < 0 || index >= direct.SheetNames.Length || index == direct.SheetIndex) return;
            int version = generation;
            string path = key;
            pdfBusy = true;
            UpdatePdfNavigation();
            details.Text = L.F("{0}\n시트 '{1}'을(를) 불러오는 중…", Path.GetFileName(path), direct.SheetNames[index]);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                PreviewData sheet = null;
                try { sheet = ReadSheet(path, index); } catch (Exception) { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (version != generation || IsDisposed || direct == null) { if (sheet != null && sheet.Thumb != null) sheet.Thumb.Dispose(); return; }
                        pdfBusy = false;
                        if (sheet != null && sheet.Thumb != null)
                        {
                            Image old = direct.Thumb;
                            direct.Thumb = sheet.Thumb;
                            direct.SheetIndex = sheet.SheetIndex;
                            direct.Summary = sheet.Summary;
                            if (picture.Image == old) picture.Image = null;
                            if (old != null) old.Dispose();
                            ShowDirect(true);
                        }
                        else
                        {
                            ShowDirect(false);
                            details.Text += L.T("\n이 시트는 그림으로 만들지 못했어요(비었거나 너무 커요). 엑셀에서 열어 보세요.");
                        }
                    });
                }
                catch (InvalidOperationException) { if (sheet != null && sheet.Thumb != null) sheet.Thumb.Dispose(); }
            });
        }

        // 고른 시트 하나만 다시 읽어 표 그림으로(뒤 스레드)
        private static PreviewData ReadSheet(string path, int index)
        {
            var file = new FileInfo(path);
            var result = new PreviewData { Summary = Path.GetFileName(path) + "\n" + FormatSize(file.Length) + " · " + file.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), Length = file.Length };
            return TryPackage(path, file, file.Extension.ToLowerInvariant(), null, result, false, index) && result.Thumb != null ? result : null;
        }

        // ── 한글 쪽 그림 · PDF 첫 쪽 다시 그리기 ──
        private bool HwpPagesBusy { get { return hwpBusyKey != null && String.Equals(hwpBusyKey, key, StringComparison.OrdinalIgnoreCase); } }

        private void UpdateHwpBusyNavigation()
        {
            pdfNavigation.Text = L.T("한글 쪽 그림 만드는 중…");
            pdfNavigation.Size = new Size(TextRenderer.MeasureText(pdfNavigation.Text, pdfNavigation.Font).Width + 6, pdfPrevious.Height);
            pdfNavigation.Show();
            tips.SetToolTip(pdfNavigation, L.T("한글 문서를 쪽 그림으로 바꾸는 중이에요. 다 되면 ◀ ▶로 쪽을 넘길 수 있어요. 그동안은 글로 보여 드려요."));
            pdfPrevious.Visible = pdfNext.Visible = pdfRetry.Visible = false;
        }

        private void MaybeStartPages()
        {
            if (direct == null || useWindowsThumbnail || key == null || key.StartsWith("#", StringComparison.Ordinal)) return;
            string ext = Path.GetExtension(key).ToLowerInvariant();
            // 첫 쪽이 2초 안에 안 그려진 PDF → 한 번은 저절로 넉넉히(25초) 다시 그림
            if (ext == ".pdf" && direct.PdfBytes != null && direct.PdfPages == 0 && !pdfBusy && pdfAutoGen != generation)
            {
                pdfAutoGen = generation;
                BeginInvoke((MethodInvoker)delegate { MovePdfPage(0); });
                return;
            }
            if (ext != ".hwp" && ext != ".hwpx" || direct.PdfBytes != null || !DocumentPreview) return;
            // 870: 아직 이 PC에 없는(온라인 전용) 파일은 rhwp를 돌리지 않음 — 못 읽어 '.fail'이 남으면 받은 뒤에도 3일 동안 쪽 그림을 건너뛰었음
            if (direct.CloudOnly) return;
            if (hwpPagesGen == generation || HwpPagesBusy) return;   // 같은 파일을 바꾸는 중이면 겹쳐 시작하지 않음
            string rhwp = RhwpExe();
            if (rhwp == null) return;
            FileInfo file;
            try { file = new FileInfo(key); if (!file.Exists || file.Length == 0 || file.Length > HwpPagesLimit) return; }
            catch (Exception) { return; }
            hwpBusyKey = key;
            int version = hwpPagesGen = generation;
            string path = key;
            long length = file.Length;
            DateTime stamp = file.LastWriteTimeUtc;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string why = null; byte[] pdf = null; Image first = null; uint pages = 0;
                try
                {
                    pdf = HwpToPdf(rhwp, path, length, stamp, out why);
                    if (pdf != null)
                    {
                        bool gaveUp;
                        first = RenderPdfWithLimit(pdf, 0, out pages, out gaveUp, PdfPatientMs);
                        if (first == null) why = gaveUp ? L.T("첫 쪽 그림이 오래 걸려 멈췄어요") : L.T("첫 쪽을 그리지 못했어요");
                    }
                }
                catch (Exception ex) { why = L.T("쪽 그림 실패"); Log("한글 쪽 그림: " + ex.Message); }
                try { BeginInvoke((MethodInvoker)delegate { ApplyHwpPages(version, path, pdf, first, pages, why); }); }
                catch (InvalidOperationException) { if (first != null) first.Dispose(); }
            });
            UpdatePdfNavigation();
        }

        private void ApplyHwpPages(int version, string path, byte[] pdf, Image first, uint pages, string why)
        {
            if (String.Equals(hwpBusyKey, path, StringComparison.OrdinalIgnoreCase)) hwpBusyKey = null;
            bool same = !IsDisposed && version == generation && direct != null && String.Equals(key, path, StringComparison.OrdinalIgnoreCase) && !docHost.Visible;
            if (!same)
            {
                if (first != null) first.Dispose();   // 다시 고르면 새 미리보기라 다시 함(보관한 PDF라 금방)
                // 같은 파일을 새로 고친 사이에 끝났으면: 보관한 PDF로 바로 다시
                if (!IsDisposed && direct != null && String.Equals(key, path, StringComparison.OrdinalIgnoreCase)) MaybeStartPages();
                return;
            }
            if (first == null)
            {
                UpdatePdfNavigation();
                if (why != null) details.Text = direct.Summary + "\n" + L.F("※ 한글 쪽 그림을 못 만들었어요({0}) · 글로 보여 드려요", why);
                Arrange();
                return;
            }
            string head = String.Join("\n", (direct.Summary ?? Path.GetFileName(path)).Replace("\r", "").Split('\n').Take(2).ToArray());
            Image old = direct.Thumb;
            direct.PdfBytes = pdf;
            direct.PdfPages = pages;
            direct.PdfSummary = head + "\n" + L.T("한글 쪽 그림(서식 그대로) · ◀ ▶로 쪽 넘김 · 휠로 확대");
            direct.Summary = direct.PdfSummary;
            direct.Thumb = first;
            direct.Body = null;
            direct.Failed = direct.Hex = false;
            pdfPage = 0;
            if (picture.Image == old) picture.Image = null;
            if (old != null && !ReferenceEquals(old, first)) old.Dispose();
            ShowDirect(true);
        }

        // ── rhwp ──
        private static string rhwpFound;
        private static bool rhwpCleaned;
        private static Process rhwpRunning;
        private static readonly object RhwpLock = new object();

        internal static string RhwpExe()
        {
            if (rhwpFound != null && File.Exists(rhwpFound)) return rhwpFound;
            string home = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string candidate in new[] { Path.Combine(home, "rhwp.exe"), Path.Combine(home, "rhwp", "rhwp.exe") })
                if (File.Exists(candidate)) return rhwpFound = candidate;
            return null;
        }

        private static string HwpCacheDir { get { return Path.Combine(Path.GetTempPath(), "KanKan", "hwppdf"); } }

        private static byte[] HwpToPdf(string rhwp, string path, long length, DateTime stamp, out string why)
        {
            why = null;
            string dir = HwpCacheDir;
            Directory.CreateDirectory(dir);
            if (!rhwpCleaned) { rhwpCleaned = true; CleanHwpCache(dir); }
            string id;
            using (var sha = SHA1.Create())
                id = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant() + "|" + length + "|" + stamp.Ticks))).Replace("-", "").Substring(0, 24);
            string pdf = Path.Combine(dir, id + ".pdf"), fail = Path.Combine(dir, id + ".fail");
            if (File.Exists(pdf)) { try { File.SetLastWriteTime(pdf, DateTime.Now); } catch (Exception) { } return File.ReadAllBytes(pdf); }
            if (File.Exists(fail) && (DateTime.Now - File.GetLastWriteTime(fail)).TotalDays < 3) { why = L.T("예전에 바꾸지 못한 파일"); return null; }
            string temp = Path.Combine(dir, id + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp.pdf");
            var info = new ProcessStartInfo(rhwp, "export-pdf \"" + path + "\" -o \"" + temp + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = dir,
                RedirectStandardOutput = false, RedirectStandardError = false
            };
            info.EnvironmentVariables["RHWP_WEBFONT_OFFLINE"] = "1";   // 인터넷 안 씀
            Process process;
            lock (RhwpLock)
            {
                // 앞 파일을 바꾸던 중이면 그만두게 함(이미 다른 파일로 넘어갔음)
                if (rhwpRunning != null) { try { if (!rhwpRunning.HasExited) rhwpRunning.Kill(); } catch (Exception) { } }
                process = rhwpRunning = Process.Start(info);
            }
            try
            {
                try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
                if (!process.WaitForExit(HwpConvertMs))
                {
                    try { process.Kill(); } catch (Exception) { }
                    File.WriteAllText(fail, "timeout");
                    why = L.T("45초가 넘게 걸려 그만뒀어요");
                    TryDeleteFile(temp);
                    return null;
                }
                bool killed;
                lock (RhwpLock) killed = !ReferenceEquals(rhwpRunning, process);
                if (killed) { why = L.T("다른 파일로 바꿔서 그만뒀어요"); TryDeleteFile(temp); return null; }
                if (process.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length < 100)
                {
                    File.WriteAllText(fail, "exit " + process.ExitCode);
                    why = L.T("이 한글 파일은 쪽 그림으로 못 바꿨어요");
                    TryDeleteFile(temp);
                    return null;
                }
            }
            finally
            {
                lock (RhwpLock) if (ReferenceEquals(rhwpRunning, process)) rhwpRunning = null;
                process.Dispose();
            }
            try { File.Move(temp, pdf); }
            catch (IOException) { TryDeleteFile(temp); if (!File.Exists(pdf)) { why = L.T("임시 파일 저장 실패"); return null; } }
            return File.ReadAllBytes(pdf);
        }

        private static void CleanHwpCache(string dir)
        {
            try
            {
                foreach (var f in new DirectoryInfo(dir).GetFiles())
                    if ((DateTime.Now - f.LastWriteTime).TotalDays > 14 || f.Name.EndsWith(".tmp.pdf", StringComparison.OrdinalIgnoreCase) && (DateTime.Now - f.LastWriteTime).TotalHours > 1)
                        TryDeleteFile(f.FullName);
            }
            catch (Exception) { }
        }

        private static void TryDeleteFile(string f) { try { if (File.Exists(f)) File.Delete(f); } catch (Exception) { } }

        private static void Log(string text) { try { Program.Log(text); } catch (Exception) { } }
    }
}
