#if KANKAN_TESTS
// 12/9 다국어 시험: 영어 화면에서 (1) 아직 한국어로 남은 글자 (2) 영어 글자가 길어 칸을 넘치는 곳을 찾는다.
// 쓰는 법: 시험 빌드 + KANKAN_TEST_IDEAS=점검폴더 + KANKAN_TEST_IDEAS_PART=lang + KANKAN_LANG=en (한국어 기준선은 KANKAN_LANG=ko 로 한 번 더)
// 숨은 창(화면 밖)에 띄우고 PrintWindow 로만 찍어요. 진짜 마우스·키보드는 안 써요.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static readonly Regex HangulRun = new Regex("[가-힣]");

        private static void LangScan(Control c, string where, string path, List<string> korean, List<string> overflow, ref int seen)
        {
            if (!c.Visible && !(c is TabPage)) return;
            string t = c.Text ?? "";
            bool textual = c is Label || c is ButtonBase || c is GroupBox || c is TabPage || (!(c is TextBoxBase) && c.GetType().Name.IndexOf("Button", StringComparison.Ordinal) >= 0);
            if (textual && t.Trim().Length > 0)
            {
                seen++;
                if (HangulRun.IsMatch(t)) korean.Add(where + " | " + c.GetType().Name + " | " + Short(t));
                try
                {
                    var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                    Size need = TextRenderer.MeasureText(t.Replace("&", ""), c.Font, new Size(0, 0), flags);
                    Label label = c as Label;
                    bool wraps = label != null && c.Height >= need.Height * 2 - 2;     // 여러 줄을 받아줄 높이가 있으면 줄바꿈으로 본다
                    bool growing = label != null && label.AutoSize;
                    int have = c.ClientSize.Width - c.Padding.Horizontal;
                    if (!wraps && !growing && !(c is GroupBox) && c.ClientSize.Width > 0 && need.Width > have + 2 && !t.Contains("\n"))
                        overflow.Add(where + " | " + path + " | " + c.GetType().Name + " | " + Short(t) + " | 글자 " + need.Width + " > 칸 " + have);
                    if (wraps || t.Contains("\n"))
                    {
                        Size block = TextRenderer.MeasureText(t.Replace("&", ""), c.Font, new Size(Math.Max(10, have), 0), flags | TextFormatFlags.WordBreak);
                        if (!growing && block.Height > c.ClientSize.Height + 3) overflow.Add(where + " | " + path + " | " + c.GetType().Name + " | " + Short(t) + " | 줄바꿈 높이 " + block.Height + " > 칸 " + c.ClientSize.Height);
                    }
                }
                catch { }
            }
            var ts = c as ToolStrip;
            if (ts != null) LangItems(ts.Items, where + " > " + c.GetType().Name, korean, overflow, ref seen);
            var combo = c as ComboBox;
            if (combo != null) foreach (object o in combo.Items) { seen++; if (HangulRun.IsMatch(Convert.ToString(o))) korean.Add(where + " | 목록 | " + Short(Convert.ToString(o))); }
            int i = 0;
            foreach (Control child in c.Controls) LangScan(child, where, path + "/" + (i++), korean, overflow, ref seen);
        }

        private static MenuStrip FindMenu(Control c)
        {
            var m = c as MenuStrip; if (m != null) return m;
            foreach (Control k in c.Controls) { m = FindMenu(k); if (m != null) return m; }
            return null;
        }

        private static string Short(string s) { s = s.Replace("\r", "").Replace("\n", "⏎"); return s.Length > 48 ? s.Substring(0, 48) + "…" : s; }

        private static void LangItems(ToolStripItemCollection items, string where, List<string> korean, List<string> overflow, ref int seen)
        {
            foreach (ToolStripItem item in items)
            {
                if (item is ToolStripSeparator) continue;
                string t = item.Text ?? "";
                if (t.Trim().Length > 0) { seen++; if (HangulRun.IsMatch(t)) korean.Add(where + " | 메뉴 | " + Short(t)); }
                if (!String.IsNullOrEmpty(item.ToolTipText) && HangulRun.IsMatch(item.ToolTipText) && !item.ToolTipText.StartsWith("고정 탭")) korean.Add(where + " | 툴팁 | " + Short(item.ToolTipText));
                var menu = item as ToolStripDropDownItem;
                if (menu != null && menu.HasDropDownItems) LangItems(menu.DropDownItems, where + " > " + Short(t), korean, overflow, ref seen);
            }
        }

        private static void LangCheck()
        {
            string folder = Path.Combine(work, "시험 자료"), other = Path.Combine(work, "둘째");
            foreach (string p in new[] { folder, other, Path.Combine(folder, "하위") }) Directory.CreateDirectory(p);
            var files = new List<string>();
            foreach (string n in new[] { "발표 그림.txt", "칸칸 메모.txt", "자재 목록.csv" }) { string p = Path.Combine(folder, n); File.WriteAllText(p, n, Encoding.UTF8); files.Add(p); }
            string zip = Path.Combine(folder, "보낸 자료.zip");
            using (var stream = File.Create(zip))
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(archive.CreateEntry("안의 파일.txt").Open())) w.Write("x");
            Session("layout=2", "welcome=0", "tip=0", "welcomed=1", "pane0=0\t" + folder, "pane1=0\t" + other);
            SkinPalette saved = ExplorerTheme.Palette;
            var korean = new List<string>(); var overflow = new List<string>(); var opened = new HashSet<string>();
            int seen = 0;
            Note("언어: " + (L.English ? "English" : "한국어") + " · 설정=" + L.Setting);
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
                add("스킨", () => new SkinDialog(new SkinSettings()));
                add("표시열", () => new ColumnChooser(FileColumns.Active));
                add("단축키", () => new ShortcutDialog(delegate { }));
                add("즐겨찾기", () => new FavoritesDialog(new List<string[]> { new[] { "자료", folder } }));
                add("묶음저장", () => new BundleSaveDialog(new[] { folder, other }, "묶음 1"));
                add("설정저장묻기", () => SaveAsk.Box());
                for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = preset });
                    string skin = SkinSettings.Presets[preset];
                    bool first = preset == 0, shots = preset == 0 || preset == 1 || ExplorerTheme.IsDark;
                    Action<Form, string> check = (dialog, name) =>
                    {
                        Pump(dialog is RenameDialog ? 700 : 200);
                        opened.Add(name);
                        if (first || name == "본창") LangScan(dialog, name, "", korean, overflow, ref seen);
                        else LangScan(dialog, name, "", new List<string>(), overflow, ref seen);   // 한국어 남음은 첫 스킨에서만(같은 글자)
                        if (shots) Shot(dialog, "lang_" + skin + "_" + name);
                    };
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
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    typeof(MainForm).GetField("skin", flags).SetValue(form, new SkinSettings { Preset = preset });
                    typeof(MainForm).GetMethod("ApplySkin", flags).Invoke(form, null);
                    foreach (ToolStripItem top in FindMenu(form).Items.Cast<ToolStripItem>().ToList())
                    {
                        var drop = top as ToolStripDropDownItem;
                        if (drop != null) { try { drop.ShowDropDown(); Pump(60); drop.HideDropDown(); } catch { } }
                    }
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
                }
                form.Close();
            }
            ExplorerTheme.Palette = saved;
            Note("연 창: " + String.Join(", ", opened.ToArray()));
            Note("잰 글자 " + seen + "곳");
            var uk = korean.Distinct().ToList(); var uo = overflow.Distinct().ToList();
            Note("한국어로 남은 글자 " + uk.Count + "곳"); foreach (string s in uk.Take(400)) Note("  K " + s);
            Note("넘치는 곳 " + uo.Count + "곳"); foreach (string s in uo.Take(200)) Note("  O " + s);
            Check("영어 화면 검사를 끝까지 돌림(창 " + opened.Count + "개 × 스킨 " + SkinSettings.Presets.Length + "개)", opened.Count >= 12, "남은 한국어 " + uk.Count + " · 넘침 " + uo.Count);
        }
    }
}
#endif
