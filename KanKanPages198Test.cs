#if KANKAN_TESTS
// v1.9.8 시험(part=pages198): 엑셀 시트 넘기기 · 한글 쪽 그림(rhwp) 쪽 넘기기 · 다른 파일로 바꾸면 늦은 결과가 덮지 않음
// 한글 시험은 환경변수 KK_RHWP(rhwp.exe)·KK_HWPX(진짜 한글 문서)가 있을 때만(없으면 '건너뜀' 표시)
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void Pages198Test()
        {
            string dir = Path.Combine(work, "넘겨보기");
            Directory.CreateDirectory(dir);
            string xlsx = Path.Combine(dir, "세 시트.xlsx");
            Func<string, string> sheet = word => "<worksheet><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>" + word + "</v></c><c r=\"B1\"><v>7</v></c></row></sheetData></worksheet>";
            MakeZip(xlsx, "xl/workbook.xml", "<workbook><sheets><sheet name=\"자재표\" sheetId=\"1\"/><sheet name=\"인건비\" sheetId=\"2\"/><sheet name=\"요약\" sheetId=\"3\"/></sheets></workbook>",
                "xl/worksheets/sheet1.xml", sheet("첫시트"), "xl/worksheets/sheet2.xml", sheet("둘째시트"), "xl/worksheets/sheet3.xml", sheet("셋째시트"));
            string txt = Path.Combine(dir, "메모.txt");
            File.WriteAllText(txt, "그냥 메모 MEMO-198", Encoding.UTF8);

            using (var form = new Form { FormBorderStyle = FormBorderStyle.None, BackColor = ExplorerTheme.Toolbar, ForeColor = ExplorerTheme.Text, Font = ExplorerTheme.UiFont(9.5f) })
            {
                Offscreen(form, 420, 520);
                var panel = new PreviewPanel { Dock = DockStyle.Fill };
                form.Controls.Add(panel);
                form.Show();
                var nav = (Label)Field(panel, "pdfNavigation");
                var prev = (Control)Field(panel, "pdfPrevious");
                var next = (Control)Field(panel, "pdfNext");
                var details = (Label)Field(panel, "details");
                var picture = (PictureBox)Field(panel, "picture");
                var text = (Control)Field(panel, "text");
                MethodInfo moveSheet = typeof(PreviewPanel).GetMethod("MoveSheet", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo movePage = typeof(PreviewPanel).GetMethod("MovePdfPage", BindingFlags.Instance | BindingFlags.NonPublic);

                // 1) 엑셀 시트
                panel.ShowFiles(new[] { xlsx });
                bool first = WaitFor(() => nav.Visible && nav.Text.Contains("시트 1 / 3"), 8000);
                Check("엑셀: 시트가 여러 개면 위에 '시트 1 / 3 · 이름'", first && nav.Text.Contains("자재표"), nav.Text);
                Check("엑셀: 첫 시트에서는 ◀ 꺼짐 · ▶ 켜짐", prev.Visible && !prev.Enabled && next.Visible && next.Enabled, "◀=" + prev.Enabled + " ▶=" + next.Enabled);
                Image before = picture.Image;
                moveSheet.Invoke(panel, new object[] { 1 });
                bool second = WaitFor(() => nav.Text.Contains("시트 2 / 3"), 8000);
                Pump(200);
                Check("엑셀: ▶ 누르면 둘째 시트 그림으로 바뀜", second && nav.Text.Contains("인건비") && picture.Visible && picture.Image != null && !ReferenceEquals(picture.Image, before), nav.Text);
                Check("엑셀: 아래 정보에 고른 시트 이름", details.Text.Contains("인건비") || panel.Controls.OfType<Control>().Any(c => c.Text.Contains("인건비")), details.Text.Replace("\n", " / "));
                moveSheet.Invoke(panel, new object[] { 2 });
                WaitFor(() => nav.Text.Contains("시트 3 / 3"), 8000);
                Pump(200);
                Check("엑셀: 마지막 시트에서는 ▶ 꺼짐", nav.Text.Contains("요약") && prev.Enabled && !next.Enabled, nav.Text);
                Shot(form, "198_엑셀시트");

                // 시트를 넘기는 사이 다른 파일로 바꾸면 늦게 온 시트가 덮지 않음
                moveSheet.Invoke(panel, new object[] { 0 });
                panel.ShowFiles(new[] { txt });
                WaitFor(() => text.Visible && text.Text.Contains("MEMO-198"), 6000);
                Pump(1200);
                Check("엑셀: 넘기는 중 다른 파일로 바꾸면 그 파일이 그대로 보임", text.Visible && text.Text.Contains("MEMO-198") && !nav.Visible, "nav=" + nav.Visible + " " + nav.Text);

                // 2) 한글 쪽 그림
                string rhwpFrom = Environment.GetEnvironmentVariable("KK_RHWP"), hwpFrom = Environment.GetEnvironmentVariable("KK_HWPX");
                if (String.IsNullOrEmpty(rhwpFrom) || !File.Exists(rhwpFrom) || String.IsNullOrEmpty(hwpFrom) || !File.Exists(hwpFrom))
                {
                    Note("한글 쪽 그림 시험 건너뜀(KK_RHWP·KK_HWPX 없음)");
                    form.Close();
                    return;
                }
                string hwpx = Path.Combine(dir, "설명서.hwpx"), hwpx2 = Path.Combine(dir, "설명서_사본.hwpx");
                File.Copy(hwpFrom, hwpx, true);
                File.Copy(hwpFrom, hwpx2, true);
                File.SetLastWriteTime(hwpx2, DateTime.Now.AddMinutes(-3));
                Check("rhwp.exe가 없으면 쪽 그림 기능은 쉼(글로만)", PreviewPanel.RhwpExe() == null || File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rhwp.exe")), "");
                File.Copy(rhwpFrom, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rhwp.exe"), true);
                Check("칸칸 옆 rhwp.exe를 찾음", PreviewPanel.RhwpExe() != null, "" + PreviewPanel.RhwpExe());
                string cache = Path.Combine(Path.GetTempPath(), "KanKan", "hwppdf");
                if (Directory.Exists(cache)) foreach (string f in Directory.GetFiles(cache)) try { File.Delete(f); } catch (Exception) { }

                panel.ShowFiles(new[] { hwpx });
                bool busy = WaitFor(() => nav.Visible && nav.Text.Contains("쪽 그림 만드는 중"), 8000);
                Check("한글: 고르면 먼저 글이 보이고 위에 '쪽 그림 만드는 중…'", busy, nav.Text);
                Shot(form, "198_한글_만드는중");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                bool pages = WaitFor(() => nav.Text.Contains("1 / ") && nav.Text.Contains("쪽"), 90000);
                long made = clock.ElapsedMilliseconds;
                Check("한글: 쪽 그림으로 바뀌고 '1 / N쪽' 표시", pages && picture.Visible && picture.Image != null, nav.Text + " · " + made + "ms");
                Check("한글: 첫 쪽에서 ▶ 켜짐(여러 쪽)", next.Visible && next.Enabled && !prev.Enabled, nav.Text);
                Shot(form, "198_한글_1쪽");
                movePage.Invoke(panel, new object[] { 1u });
                bool page2 = WaitFor(() => nav.Text.Contains("2 / "), 30000);
                Pump(200);
                Check("한글: ▶로 2쪽 넘김", page2 && prev.Enabled, nav.Text);
                Shot(form, "198_한글_2쪽");
                Check("한글: 바꾼 PDF를 임시 폴더에 보관", Directory.Exists(cache) && Directory.GetFiles(cache, "*.pdf").Length >= 1, cache);

                panel.ShowFiles(new[] { txt });
                WaitFor(() => text.Visible && text.Text.Contains("MEMO-198"), 6000);
                clock.Restart();
                panel.ShowFiles(new[] { hwpx });
                bool again = WaitFor(() => nav.Text.Contains("1 / ") && nav.Text.Contains("쪽"), 20000);
                Check("한글: 다시 고르면 보관한 것으로 금방(10초 안)", again && clock.ElapsedMilliseconds < 10000, clock.ElapsedMilliseconds + "ms (처음 " + made + "ms)");

                // 바꾸는 도중 다른 파일로 → 늦게 끝난 쪽 그림이 덮지 않음
                panel.ShowFiles(new[] { hwpx2 });
                WaitFor(() => nav.Text.Contains("쪽 그림 만드는 중"), 6000);
                Pump(300);
                panel.ShowFiles(new[] { txt });
                WaitFor(() => text.Visible && text.Text.Contains("MEMO-198"), 6000);
                Pump(15000);
                Check("한글: 바꾸는 중 다른 파일로 바꾸면 그 파일이 그대로(늦은 결과가 안 덮음)", text.Visible && text.Text.Contains("MEMO-198") && !nav.Visible, "nav=" + nav.Visible + " " + nav.Text);
                form.Close();
            }
        }
    }
}
#endif
