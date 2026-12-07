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
            File.WriteAllText(txt, String.Join("\r\n", Enumerable.Range(1, 30).Select(i => i + "번 접지 저항 측정 · 분전반 점검")), Encoding.UTF8);
            MakeHwp(hwp, "분전반 점검 결과를 적습니다.", 1);
            MakeZip(xlsx, "xl/workbook.xml", "<workbook><sheets><sheet name=\"자재표\" sheetId=\"1\"/></sheets></workbook>",
                "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>품명</v></c><c r=\"B1\" t=\"str\"><v>수량</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>전선관</v></c><c r=\"B2\"><v>12</v></c></row></sheetData></worksheet>");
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
    }
}
