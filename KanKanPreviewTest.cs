// 12/7 미리보기 머리 부분: 화면을 찍는 시험. 고치기 전 소스에도 그대로 넣어 전/후를 같은 조건으로 찍는다.
// KANKAN_TEST_IDEAS_PART=look · 파일 종류 6개 · 스킨 10개 · 글자 크기 3개 · 칸 너비/높이 몇 가지
using System;
using System.Collections.Generic;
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
        private static object Field(object target, string name)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return field == null ? null : field.GetValue(target);
        }

        // 미리보기 칸 하나만 띄워 찍고, 그림이 그려진 높이를 돌려준다
        private static Bitmap Look(string file, int preset, float zoom, int width, int height, out float drawn)
        {
            ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset });
            ExplorerTheme.Zoom = zoom;
            drawn = 0;
            using (var form = new Form { FormBorderStyle = FormBorderStyle.None, BackColor = ExplorerTheme.Toolbar, ForeColor = ExplorerTheme.Text, Font = ExplorerTheme.UiFont(9.5f) })
            {
                Offscreen(form, width, height);
                var panel = new PreviewPanel { Dock = DockStyle.Fill };
                form.Controls.Add(panel);
                form.Show();
                form.Size = new Size(width, height);
                panel.ShowFiles(new[] { file });
                var details = (Label)Field(panel, "details");
                var picture = (Control)Field(panel, "picture");
                var text = (Control)Field(panel, "text");
                WaitFor(() => !details.Text.Contains("불러오는 중") && (picture.Visible || text.Visible), 6000);
                Pump(250);
                if (picture.Visible) drawn = ((RectangleF)picture.GetType().GetProperty("Shown", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(picture, null)).Height;
                var bar = Field(panel, "bar") as Control;
                if (bar != null && bar.Visible && file.EndsWith(".pdf") && width == 236 && preset == 5)
                    Note("단추 순서: " + String.Join(" ", bar.Controls.Cast<Control>().Where(c => c.Visible).Select(c => (c.AccessibleName ?? c.Text) + "@" + c.Left + "," + c.Top).ToArray()));
                // 숨은 화면에서는 첫 PrintWindow가 검게 나올 때가 있어 칠해질 때까지 몇 번 다시
                var bitmap = new Bitmap(width, height);
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    form.Refresh();
                    Pump(150);
                    using (Graphics g = Graphics.FromImage(bitmap)) { g.Clear(Color.Black); IntPtr dc = g.GetHdc(); PrintWindow(form.Handle, dc, (uint)(attempt % 2 == 0 ? 2 : 0)); g.ReleaseHdc(dc); }
                    int black = 0;
                    for (int x = 1; x < 12; x++) for (int y = 1; y < 12; y++) if (bitmap.GetPixel(width * x / 12, height * y / 12).ToArgb() == Color.Black.ToArgb()) black++;
                    if (black < 3) break;
                }
                return bitmap;
            }
        }

        // 여러 장을 이름표와 함께 한 장에
        private static void Sheet(string name, List<Tuple<string, Bitmap>> shots, int columns)
        {
            int w = shots.Max(s => s.Item2.Width) + 10, h = shots.Max(s => s.Item2.Height) + 26;
            using (var sheet = new Bitmap(w * columns, h * ((shots.Count + columns - 1) / columns)))
            using (Graphics g = Graphics.FromImage(sheet))
            using (var font = new Font("맑은 고딕", 9f))
            {
                g.Clear(Color.Magenta);
                for (int i = 0; i < shots.Count; i++)
                {
                    int x = i % columns * w, y = i / columns * h;
                    g.DrawString(shots[i].Item1, font, Brushes.White, x + 2, y + 3);
                    g.DrawImageUnscaled(shots[i].Item2, x + 5, y + 22);
                    shots[i].Item2.Dispose();
                }
                string dir = Path.Combine(work, "shots");
                Directory.CreateDirectory(dir);
                sheet.Save(Path.Combine(dir, name + ".png"));
            }
            shots.Clear();
        }

        private static void PreviewLook()
        {
            string dir = Path.Combine(work, "미리보기 파일");
            Directory.CreateDirectory(dir);
            string pdf = Path.Combine(dir, "이름 없는 노트북 (1) (2).pdf"), png = Path.Combine(dir, "현장 사진.png"), txt = Path.Combine(dir, "작업 메모.txt"),
                hwp = Path.Combine(dir, "점검 보고.hwp"), xlsx = Path.Combine(dir, "자재표.xlsx"), zip = Path.Combine(dir, "보낸 자료.zip");
            File.Copy(Environment.GetEnvironmentVariable("KANKAN_TEST_IDEAS_PDF"), pdf, true);
            using (var bmp = new Bitmap(480, 300))
            {
                using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.SteelBlue); g.FillEllipse(Brushes.Gold, 150, 60, 180, 180); }
                bmp.Save(png);
            }
            File.WriteAllText(txt, String.Join("\r\n", Enumerable.Range(1, 30).Select(i => i + "번 문서 내용 확인 · 목록 점검")), Encoding.UTF8);
            MakeHwp(hwp, "문서 점검 결과를 적습니다.", 1);
            MakeZip(xlsx, "xl/workbook.xml", "<workbook><sheets><sheet name=\"자재표\" sheetId=\"1\"/></sheets></workbook>",
                "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>품명</v></c><c r=\"B1\" t=\"str\"><v>수량</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>노트</v></c><c r=\"B2\"><v>12</v></c></row></sheetData></worksheet>");
            MakeZip(zip, "설계서/내역서.txt", "x", "읽어 주세요.txt", "x");

            var shots = new List<Tuple<string, Bitmap>>();
            float drawn;
            foreach (int preset in new[] { 0, 5 })
                foreach (string file in new[] { pdf, png, txt, hwp, xlsx, zip })
                    shots.Add(Tuple.Create(Path.GetExtension(file) + (preset == 0 ? " 밝음" : " 어두움"), Look(file, preset, 1f, 236, 260, out drawn)));
            Sheet("sheet_files", shots, 6);
            for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                shots.Add(Tuple.Create(SkinSettings.Presets[preset], Look(pdf, preset, 1f, 236, 238, out drawn)));
            Sheet("sheet_skins", shots, 5);
            foreach (float zoom in new[] { PhoneUi.Look.ScaleFor("보통"), PhoneUi.Look.ScaleFor("크게"), PhoneUi.Look.ScaleFor("아주 크게") })
                foreach (int width in new[] { 170, 236, 420 })
                    shots.Add(Tuple.Create("글자 " + zoom + " · 너비 " + width, Look(pdf, 5, zoom, width, 260, out drawn)));
            Sheet("sheet_sizes", shots, 3);
            float low, high;
            shots.Add(Tuple.Create("높이 238", Look(pdf, 5, 1f, 300, 238, out low)));
            shots.Add(Tuple.Create("높이 480", Look(pdf, 5, 1f, 300, 480, out high)));
            Sheet("sheet_height", shots, 2);
            Note("PDF 쪽 그림 높이: 칸 238 → " + Math.Round(low) + "px · 칸 480 → " + Math.Round(high) + "px");
            Check("칸을 키우면 PDF 그림도 커짐", high > low + 100, Math.Round(low) + " → " + Math.Round(high));
        }

        // 항목 747: 미리보기를 휠 단계로 확대한 모습 찍기(파일 종류 × 확대 단계). 고치기 전/후 같은 조건.
        private static void ZoomLook()
        {
            string dir = Path.Combine(work, "확대 파일");
            Directory.CreateDirectory(dir);
            string png = Path.Combine(dir, "현장 사진.png"), txt = Path.Combine(dir, "작업 메모.txt"), hwp = Path.Combine(dir, "점검 보고.hwp"), xlsx = Path.Combine(dir, "자재표.xlsx"), pdf = Path.Combine(dir, "문서.pdf");
            using (var bmp = new Bitmap(480, 300))
            {
                using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.SteelBlue); g.FillEllipse(Brushes.Gold, 150, 60, 180, 180); using (var f = new Font("맑은 고딕", 20f)) g.DrawString("예제 ABC 123 가나다", f, Brushes.White, 20, 10); }
                bmp.Save(png);
            }
            File.WriteAllText(txt, String.Join("\r\n", Enumerable.Range(1, 40).Select(i => i + "번 문서 내용 확인 · 목록 점검 Abc 가나다라마바사")), Encoding.UTF8);
            MakeHwp(hwp, "문서 점검 결과를 적습니다. 가나다라마바사 ABC", 1);
            MakeZip(xlsx, "xl/workbook.xml", "<workbook><sheets><sheet name=\"자재표\" sheetId=\"1\"/></sheets></workbook>",
                "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>품명</v></c><c r=\"B1\" t=\"str\"><v>수량</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>노트</v></c><c r=\"B2\"><v>12</v></c></row></sheetData></worksheet>");
            string pdfSrc = Environment.GetEnvironmentVariable("KANKAN_TEST_IDEAS_PDF");
            var files = new List<string> { png, txt, hwp, xlsx };
            if (!String.IsNullOrEmpty(pdfSrc) && File.Exists(pdfSrc)) { File.Copy(pdfSrc, pdf, true); files.Add(pdf); }
            string tag = Environment.GetEnvironmentVariable("KANKAN_TEST_ZOOM_TAG") ?? "run";
            var shots = new List<Tuple<string, Bitmap>>();
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            foreach (string file in files)
            {
                ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = 0 });
                ExplorerTheme.Zoom = 1f;
                using (var form = new Form { FormBorderStyle = FormBorderStyle.None, BackColor = ExplorerTheme.Toolbar, ForeColor = ExplorerTheme.Text, Font = ExplorerTheme.UiFont(9.5f) })
                {
                    Offscreen(form, 420, 360);
                    var panel = new PreviewPanel { Dock = DockStyle.Fill };
                    form.Controls.Add(panel);
                    form.Show();
                    form.Size = new Size(420, 360);
                    panel.ShowFiles(new[] { file });
                    var details = (Label)Field(panel, "details");
                    var picture = (Control)Field(panel, "picture");
                    var text = (Control)Field(panel, "text");
                    WaitFor(() => !details.Text.Contains("불러오는 중") && (picture.Visible || text.Visible), 6000);
                    Pump(250);
                    var zoomBy = typeof(PreviewPanel).GetMethod("ZoomBy", Any);
                    var center = form.PointToScreen(new Point(210, 180));
                    foreach (int steps in new[] { 0, 1, 3, 5, 8, 12 })
                    {
                        // 처음부터 steps번 '크게'
                        typeof(PreviewPanel).GetMethod("ResetZoom", Any).Invoke(panel, null);
                        for (int i = 0; i < steps; i++) zoomBy.Invoke(panel, new object[] { 120, center });
                        Pump(200);
                        var bitmap = new Bitmap(420, 360);
                        for (int attempt = 0; attempt < 12; attempt++)
                        {
                            form.Refresh();
                            Pump(150);
                            using (Graphics g = Graphics.FromImage(bitmap)) { g.Clear(Color.Black); IntPtr dc = g.GetHdc(); PrintWindow(form.Handle, dc, (uint)(attempt % 2 == 0 ? 2 : 0)); g.ReleaseHdc(dc); }
                            int black = 0;
                            for (int x = 1; x < 12; x++) for (int y = 1; y < 12; y++) if (bitmap.GetPixel(420 * x / 12, 360 * y / 12).ToArgb() == Color.Black.ToArgb()) black++;
                            if (black < 3) break;
                        }
                        string shown = picture.Visible ? "그림" : (text.Visible ? "글" : "없음");
                        string label = Path.GetExtension(file).TrimStart('.') + "_" + steps + "단계";
                        string dirOut = Path.Combine(work, "shots");
                        Directory.CreateDirectory(dirOut);
                        bitmap.Save(Path.Combine(dirOut, "747_" + tag + "_" + label + ".png"));
                        Note("확대 " + label + " · " + shown);
                        shots.Add(Tuple.Create(label, bitmap));
                    }
                    Sheet("747_" + tag + "_" + Path.GetExtension(file).TrimStart('.'), shots, 3);
                }
            }
            Check("확대 찍기 끝", true, files.Count + "개 파일");
        }

        // 826(12/19): 원드라이브 '온라인 전용' 파일은 고르면 저절로 내려받아 미리보기. KANKAN_TEST_IDEAS_PART=cloudauto · 온라인 전용은 흉내(TestCloud), 진짜 파일은 KANKAN_TEST_CLOUD_REAL
        private static void CloudAuto()
        {
            string dir = Path.Combine(work, "온라인 전용 시험");
            Directory.CreateDirectory(dir);
            string a = Path.Combine(dir, "받을 메모.txt"), b = Path.Combine(dir, "안 고른 메모.txt"), c = Path.Combine(dir, "실패할 메모.txt"), d = Path.Combine(dir, "도중에 바꿀 메모.txt"), e = Path.Combine(dir, "끄면 안 받을 메모.txt"), plain = Path.Combine(dir, "그냥 메모.txt");
            foreach (string f in new[] { a, b, c, d, e, plain }) File.WriteAllText(f, "내려받은 뒤 보이는 글 " + Path.GetFileName(f) + "\r\n접지 저항 측정", Encoding.UTF8);
            PreviewPanel.TestCloud.Clear(); PreviewPanel.TestCloudFail.Clear();
            foreach (string f in new[] { a, b, c, d, e }) PreviewPanel.TestCloud.Add(f);
            PreviewPanel.TestCloudFail.Add(c);
            PreviewPanel.AutoCloudFetch = true;
            ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = 0 });
            ExplorerTheme.Zoom = 1f;
            using (var form = new Form { FormBorderStyle = FormBorderStyle.None, BackColor = ExplorerTheme.Toolbar, ForeColor = ExplorerTheme.Text, Font = ExplorerTheme.UiFont(9.5f) })
            {
                Offscreen(form, 300, 340);
                var panel = new PreviewPanel { Dock = DockStyle.Fill };
                form.Controls.Add(panel);
                form.Show();
                form.Size = new Size(300, 340);
                var details = (Label)Field(panel, "details");
                var note = (Label)Field(panel, "note");
                var text = (Control)Field(panel, "text");
                var button = (Control)Field(panel, "viewMode");
                Func<string> body = () => text.Visible ? text.Text : "";
                Action<string> look = name => { form.Refresh(); Pump(250); Shot(form, "826_" + name); };

                // 1) 켜짐(기본): 파일을 고르기만 해도 저절로 받아서 내용이 보임
                Check("1 기본값은 '저절로 내려받기 켜짐'", PreviewPanel.AutoCloudFetch, "");
                panel.ShowFiles(new[] { a });
                bool progress = WaitFor(() => note.Text.Contains("내려받는 중") || body().Contains("내려받은 뒤"), 3000);
                Pump(60);
                look("1_받는중");
                bool shown = WaitFor(() => body().Contains("내려받은 뒤 보이는 글"), 6000);
                Pump(300);
                Check("2 온라인 전용 파일을 고르기만 하면 저절로 내려받고 내용이 미리보기에 뜸", shown && !PreviewPanel.TestCloud.Contains(a), "글=" + body().Replace("\r\n", " / "));
                Check("3 받는 동안 '내려받는 중…'이 보임", progress, note.Text);
                Check("4 단추 없이 자동(누르기 단추가 안 뜸)", !button.Visible || !button.Text.Contains("내려받"), button.Visible ? button.Text : "단추 없음");
                look("2_받은뒤");
                Check("5 고르지 않은 다른 온라인 전용 파일은 그대로(안 받음)", PreviewPanel.TestCloud.Contains(b) && PreviewPanel.TestCloud.Contains(c) && PreviewPanel.TestCloud.Contains(d) && PreviewPanel.TestCloud.Contains(e), "b=" + PreviewPanel.TestCloud.Contains(b));

                // 2) 실패하면 안내 글 그대로 + 이유 한 줄, 되풀이해서 받으려 하지 않음
                PreviewPanel.TestCloudTries = 0;
                panel.ShowFiles(new[] { c });
                WaitFor(() => note.Text.Contains("내려받지 못했어요"), 6000);
                Pump(1500);
                string failNote = note.Text + " | " + details.Text;
                Check("6 내려받기가 실패하면 안내 글이 남음", body().Contains("온라인 전용") && PreviewPanel.TestCloud.Contains(c), body().Replace("\r\n", " / ").Substring(0, Math.Min(50, body().Length)));
                Check("7 실패 이유가 한 줄로 보임", failNote.Contains("내려받지 못했어요"), failNote.Replace("\n", " / "));
                Check("8 실패한 파일을 끝없이 되풀이해 받으려 하지 않음(한 번만 시도)", PreviewPanel.TestCloudTries == 1, "시도=" + PreviewPanel.TestCloudTries);
                look("3_실패");

                // 3) 받는 도중 다른 파일을 고르면 그 파일이 정상으로 보이고 늦은 결과가 덮지 않음
                panel.ShowFiles(new[] { d });
                WaitFor(() => note.Text.Contains("내려받는 중") || body().Contains("온라인 전용"), 6000);
                Pump(60);
                panel.ShowFiles(new[] { plain });
                bool plainShown = WaitFor(() => body().Contains("그냥 메모.txt"), 6000);
                Pump(900);
                Check("9 받는 도중 다른 파일을 고르면 그 파일이 정상으로 보이고 늦게 끝난 받기가 화면을 덮지 않음", plainShown && body().Contains("그냥 메모.txt") && !body().Contains("도중에 바꿀"), "글=" + body().Replace("\r\n", " / "));

                // 4) 끔: 안내만, 받지 않음, 단추도 없음
                PreviewPanel.AutoCloudFetch = false;
                PreviewPanel.TestCloudTries = 0;
                panel.Reload();
                panel.ShowFiles(new[] { e });
                WaitFor(() => body().Contains("온라인 전용"), 6000);
                Pump(1500);
                Check("10 끄면 안내만 보이고 내려받지 않음", body().Contains("온라인 전용") && body().Contains("내려받지는 않아요") && PreviewPanel.TestCloud.Contains(e) && PreviewPanel.TestCloudTries == 0, "시도=" + PreviewPanel.TestCloudTries + " · 글=" + body().Replace("\r\n", " / ").Substring(0, Math.Min(70, body().Length)));
                Check("11 끄면 내려받기 단추도 없음", !button.Visible, button.Visible ? button.Text : "단추 없음");
                look("4_끔");
                PreviewPanel.AutoCloudFetch = true;

                // 5) 진짜 온라인 전용 파일(있으면): 실제로 고른 결과를 그대로 기록
                string real = Environment.GetEnvironmentVariable("KANKAN_TEST_CLOUD_REAL");
                if (!String.IsNullOrEmpty(real) && File.Exists(real))
                {
                    panel.Reload();
                    panel.ShowFiles(new[] { real });
                    WaitFor(() => body().Contains("온라인 전용"), 8000);
                    WaitFor(() => !note.Text.Contains("내려받는 중"), 60000);
                    Pump(800);
                    Note("진짜 파일 " + Path.GetFileName(real) + " · 글=" + body().Replace("\r\n", " / ").Substring(0, Math.Min(90, body().Length)) + " · 줄=" + note.Text.Replace("\n", " / "));
                    Check("12 진짜 온라인 전용 파일을 골라도 화면이 멈추지 않고 결과(미리보기 또는 안내+이유)가 나옴", note.Text.Length > 0 || body().Length > 0, "");
                }
            }
            PreviewPanel.TestCloud.Clear(); PreviewPanel.TestCloudFail.Clear();
        }

        // 826(12/19): '저절로 내려받기' 설정 — 기본 켜짐 · 설정창(미리보기)에서 끄고 [저장] → session.txt 에 남고 다시 켜도 유지. KANKAN_TEST_IDEAS_PART=cloudsetting
        private static void CloudSetting()
        {
            string path = Path.Combine(Store.Dir, "session.txt");
            const string Auto = "원드라이브 '온라인 전용' 파일은 고르면 저절로 내려받아 미리보기";
            PreviewPanel.AutoCloudFetch = true;
            Session("layout=1", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0");
            using (var form = Open())
            {
                Check("1 저장된 값이 없으면 기본은 켜짐", PreviewPanel.AutoCloudFetch, "");
                bool seen = false, was = false;
                InSettings(form, d => { var box = Switch(d, Auto); seen = true; was = box.Checked; Shot(d, "826_설정"); box.Checked = false; Press(d, "저장"); });
                Check("2 설정창에 끄기 항목이 있고 처음엔 켜져 있음", seen && was, seen + "/" + was);
                Check("3 끄고 [저장]하면 꺼짐", !PreviewPanel.AutoCloudFetch, PreviewPanel.AutoCloudFetch.ToString());
                form.Close();
            }
            Check("4 꺼 둔 값이 session.txt 에 남음", File.ReadAllText(path).Contains("autoCloudFetch=0"), "");
            PreviewPanel.AutoCloudFetch = true;
            using (var form = Open())
            {
                Check("5 다시 켜도 꺼 둔 값 그대로", !PreviewPanel.AutoCloudFetch, PreviewPanel.AutoCloudFetch.ToString());
                bool on = true;
                InSettings(form, d => { var box = Switch(d, Auto); on = box.Checked; box.Checked = true; Press(d, "저장"); });
                Check("6 설정창은 꺼진 상태로 보이고, 켜고 [저장]하면 켜짐", !on && PreviewPanel.AutoCloudFetch, on + "/" + PreviewPanel.AutoCloudFetch);
                form.Close();
            }
            Check("7 켠 값이 session.txt 에 남음", File.ReadAllText(path).Contains("autoCloudFetch=1"), "");
        }
    }
}
