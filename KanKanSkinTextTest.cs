#if KANKAN_TESTS
// 12/8 '이름 바꾸기 표 글씨가 안 보임' 뒤: 창마다·스킨마다 글자색과 바탕색 대비를 재는 시험. KANKAN_TEST_IDEAS_PART=skintext
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static Color BackOf(Control c)
        {
            while (c != null && c.BackColor.A < 255) c = c.Parent;
            return c == null ? SystemColors.Control : c.BackColor;
        }

        // 못 읽는 것(대비 3 미만)을 found 에 모음. 본 글자 칸 수를 돌려줌
        private static int Scan(Control c, string where, List<string> found)
        {
            int seen = 0;
            Action<string, Color, Color> look = (what, fore, back) =>
            {
                seen++;
                double d = Contrast(fore, back);
                if (d < 3.0) found.Add(where + " · " + what + " " + d.ToString("0.0"));
            };
            if (!c.Enabled) return 0;
            var list = c as ListView;
            var grid = c as DataGridView;
            if (list != null)
            {
                look("표(ListView)", list.ForeColor, list.BackColor);
                foreach (ListViewItem item in list.Items.Cast<ListViewItem>().Take(30)) look("표 줄 '" + item.Text + "'", item.ForeColor, item.BackColor.A < 255 ? list.BackColor : item.BackColor);
            }
            else if (grid != null)
            {
                Color back = grid.DefaultCellStyle.BackColor, fore = grid.DefaultCellStyle.ForeColor;
                look("표(DataGridView)", fore.IsEmpty ? grid.ForeColor : fore, back.IsEmpty ? SystemColors.Window : back);
                if (!grid.EnableHeadersVisualStyles) look("표 머리", grid.ColumnHeadersDefaultCellStyle.ForeColor, grid.ColumnHeadersDefaultCellStyle.BackColor);
            }
            else if (c is TextBoxBase || c is ListBox || c is ComboBox || c is UpDownBase || c is TreeView) look(c.GetType().Name, c.ForeColor, BackOf(c));
            else if (c is LinkLabel) { if (c.Text.Length > 0) look("링크 '" + c.Text + "'", ((LinkLabel)c).LinkColor, BackOf(c)); }
            else if (c is Label || c is CheckBox || c is RadioButton || c is GroupBox) { if (c.Text.Trim().Length > 0) look("글 '" + (c.Text.Length > 20 ? c.Text.Substring(0, 20) : c.Text) + "'", c.ForeColor, BackOf(c)); }
            if (list == null && grid == null && !(c is UpDownBase))
                foreach (Control child in c.Controls) if (child.Visible) seen += Scan(child, where, found);
            return seen;
        }

        private static void SkinText()
        {
            string folder = Path.Combine(work, "시험 자료"), other = Path.Combine(work, "둘째");
            foreach (string p in new[] { folder, other, Path.Combine(folder, "하위") }) Directory.CreateDirectory(p);
            var files = new List<string>();
            foreach (string n in new[] { "메모장.txt", "칸칸 메모.txt", "자재 목록.csv" }) { string p = Path.Combine(folder, n); File.WriteAllText(p, n, Encoding.UTF8); files.Add(p); }
            string zip = Path.Combine(folder, "보낸 자료.zip");
            using (var stream = File.Create(zip))
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(archive.CreateEntry("안의 파일.txt").Open())) w.Write("x");
            Session("layout=1", "welcome=0", "tip=0", "welcomed=1", "pane=" + folder);
            FileNotes.SetMemo(new[] { Path.Combine(work, "없어진 파일.txt") }, "옛 메모");
            SkinPalette saved = ExplorerTheme.Palette;
            var found = new List<string>();
            var opened = new HashSet<string>();
            int total = 0;
            using (var form = Open())
            {
                var makers = new List<KeyValuePair<string, Func<Form>>>();
                Action<string, Func<Form>> add = (n, f) => makers.Add(new KeyValuePair<string, Func<Form>>(n, f));
                add("이름바꾸기", () => new RenameDialog(files.ToArray()) { Quiet = true });
                add("압축내용", () => new ZipBrowser(zip, folder));
                add("폴더크기", () => new FolderSizeDialog(work));
                add("사진정리", () => new PhotoDateDialog(folder));
                add("깨진바로가기", () => form.NewBrokenLinkDialog());
                add("사용중파일", () => new OpenFilesDialog(folder));
                add("인쇄목록", () => { BatchPrint.Add(files); return (Form)Activator.CreateInstance(typeof(PrintListForm), true); });
                add("설정", () => new SettingsDialog(delegate { }));
                add("스킨", () => new SkinDialog(new SkinSettings()));
                add("표시열", () => new ColumnChooser(FileColumns.Active));
                add("단축키", () => new ShortcutDialog(delegate { }));
                add("도움말", () => new HelpDialog(form.Font, new Rectangle(0, 0, 1920, 1080)));
                add("즐겨찾기", () => new FavoritesDialog(new List<string[]> { new[] { "자료", folder } }));
                add("묶음저장", () => new BundleSaveDialog(new[] { folder, other }, "묶음 1"));
                add("검색", () => new SearchWindow(new PcFileIndex(Path.Combine(work, "index.cache"), new[] { folder }), delegate { }, () => false));
                add("설정저장묻기", () => SaveAsk.Box());
                add("찾기고정제외", () => new SearchPlacesDialog(form.Font, folder) { Quiet = true });   // v1.5.0 item 641
                for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset });
                    string skin = SkinSettings.Presets[preset];
                    bool shots = preset == 0 || ExplorerTheme.IsDark;
                    Action<Form, string> check = (dialog, name) =>
                    {
                        var rename = dialog as RenameDialog;
                        Pump(rename != null ? 700 : 150);
                        total += Scan(dialog, skin + " · " + name, found);
                        opened.Add(name);
                        if (rename != null)
                        {
                            Color field = ((ListView)dialog.Controls.OfType<ListView>().First()).BackColor;
                            foreach (Color c in new[] { Color.FromArgb(0xe5, 0x53, 0x4b), Color.FromArgb(0xe0, 0xa1, 0x00) })
                                if (Contrast(TodayColors.Ensure(c, field, 4.5), field) < 4.4) found.Add(skin + " · " + name + " · 상태 색 " + c.Name);
                        }
                        if (shots && name != "본창") Shot(dialog, "skin" + preset + "_" + name);
                    };
                    // 띄우면 기다리는 창(모달)
                    Action<string, Action> modal = (name, open) =>
                    {
                        var timer = new System.Windows.Forms.Timer { Interval = 300 };
                        timer.Tick += delegate
                        {
                            Form f = Application.OpenForms.Cast<Form>().LastOrDefault(x => x != form && x.Visible && x.Modal);
                            if (f == null) return;
                            timer.Stop();
                            try { check(f, name); } catch (Exception ex) { Note(name + " 못 잼: " + ex.Message); }
                            f.Close();
                        };
                        timer.Start();
                        try { open(); } catch (Exception ex) { Note(skin + " " + name + " 못 엶: " + ex.Message); }
                        timer.Dispose();
                    };
                    // 본 창(왼쪽 목록·파일 목록·미리보기)과 진짜 설정 창: 칸칸이 스킨을 바꿀 때와 같은 길로
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    typeof(MainForm).GetField("skin", flags).SetValue(form, new SkinSettings { Preset = preset });
                    typeof(MainForm).GetMethod("ApplySkin", flags).Invoke(form, null);
                    check(form, "본창");
                    foreach (SettingsGroup group in Enum.GetValues(typeof(SettingsGroup)))
                        modal("설정-" + group, () => form.ShowSettings(group));
                    foreach (var maker in makers)
                    {
                        try
                        {
                            using (Form dialog = maker.Value())
                            {
                                Offscreen(dialog, dialog.Width, dialog.Height);
                                dialog.Show(form);
                                check(dialog, maker.Key);
                                dialog.Hide();
                            }
                        }
                        catch (Exception ex) { Note(skin + " " + maker.Key + " 못 엶: " + ex.Message); }
                    }
                    modal("못찾은메모", () => MissingNotesDialog.Show(form));
                    modal("메뉴순서", () => MenuOrderDialog.Show(form));
                    modal("글자입력", () => InputBox.Show(form, "새 이름을 넣어 주세요", "이름", "가나다"));
                }
                form.Close();
            }
            ExplorerTheme.Palette = saved;
            Note("연 창: " + String.Join(", ", opened.ToArray()));
            Note("잰 글자 칸 " + total + "곳 · 못 읽는 곳 " + found.Count);
            foreach (var group in found.GroupBy(f => f.Substring(f.IndexOf(" · ", StringComparison.Ordinal) + 3)).Take(60))
                Note("  - " + group.Key + "  [스킨: " + String.Join(", ", group.Select(f => f.Substring(0, f.IndexOf(" · ", StringComparison.Ordinal))).Distinct().ToArray()) + "]");
            Check("창 " + opened.Count + "개 × 스킨 " + SkinSettings.Presets.Length + "개: 글자와 바탕 대비 3 이상", found.Count == 0 && opened.Count >= 17, found.Count + "곳" + (found.Count > 0 ? " · " + found[0] : ""));
        }
    }
}
#endif
