// 시험용 (KANKAN_PLUS_TEST=check / check2): 설치판에서 미리보기·이동·스킨·설정 저장/취소를 실제로 눌러 봐요.
// 시험 재료 폴더(data\session.txt 의 첫 칸)에서만 읽어요. C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanPlus
{
    static partial class FeatureCheck
    {
        [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int f);

        static readonly StringBuilder log = new StringBuilder();
        static string outDir, logPath;
        static Form main;

        public static void Start(string mode, string dir)
        {
            outDir = dir;
            logPath = Path.Combine(dir, mode + ".txt");
            main = Plus.Main;
            Thread t = new Thread(delegate()
            {
                try
                {
                    Sleep(1500);
                    UI(delegate { main.StartPosition = FormStartPosition.Manual; main.WindowState = FormWindowState.Normal; main.Bounds = new Rectangle(0, 0, 1500, 900); });
                    Sleep(2000);
                    if (mode == "check2") Second(); else if (mode == "screens") Screens(); else First();
                }
                catch (Exception e) { Ok("시험 중 예외 없음", false, e.ToString()); }
                try { UI(delegate { main.Close(); }); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ── 도구
        static void Sleep(int ms) { Thread.Sleep(ms); }
        static void UI(Action a) { main.Invoke(a); }
        static T UI<T>(Func<T> f) { return (T)main.Invoke(f); }

        static void Ok(string name, bool ok, string detail = null)
        {
            log.AppendLine((ok ? "[통과] " : "[실패] ") + name + (string.IsNullOrEmpty(detail) ? "" : " — " + detail));
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
        }
        static void Note(string s) { log.AppendLine("  · " + s); File.WriteAllText(logPath, log.ToString(), Encoding.UTF8); }

        static bool Wait(Func<bool> until, int ms)
        {
            for (int i = 0; i < ms / 100; i++)
            {
                try { if (UI<bool>(until)) return true; } catch { }
                Sleep(100);
            }
            return false;
        }

        static Type Ty(string name) { return Plus.KK.GetType("KanKan." + name); }
        static object G(object o, string name) { return Plus.Get(o, name); }
        static object Pane0 { get { return ((Array)G(main, "panes")).GetValue(0); } }
        static object Host { get { return G(Pane0, "Current"); } }
        static object Rows { get { return G(Host, "fileRows"); } }
        static ListView List { get { return Rows == null ? null : (ListView)G(Rows, "list"); } }
        static string PathNow { get { return (string)G(Pane0, "CurrentPath"); } }
        static string Work { get { return Path.Combine(Plus.AppDir, "work"); } }
        static Control Preview { get { return (Control)G(main, "preview"); } }
        static int PresetNow { get { return (int)G(G(Ty("ExplorerTheme"), "Palette"), "Preset"); } }
        static string ReadData(string name)
        {
            string p = Path.Combine(Plus.DataDir, name);
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : "";
        }

        static Bitmap Grab(Form f)
        {
            Bitmap b = new Bitmap(Math.Max(1, f.Width), Math.Max(1, f.Height));
            using (Graphics g = Graphics.FromImage(b))
            {
                IntPtr dc = g.GetHdc();
                PrintWindow(f.Handle, dc, 2);
                g.ReleaseHdc(dc);
            }
            return b;
        }
        static void Shot(Form f, string name) { UI(delegate { using (Bitmap b = Grab(f)) b.Save(Path.Combine(outDir, name), ImageFormat.Png); }); }
        static void ShotPart(Control c, string name)
        {
            UI(delegate
            {
                using (Bitmap all = Grab(main))
                {
                    Point p = c.PointToScreen(Point.Empty);
                    Rectangle r = Rectangle.Intersect(new Rectangle(p.X - main.Left, p.Y - main.Top, c.Width, c.Height), new Rectangle(Point.Empty, all.Size));
                    if (r.Width < 2 || r.Height < 2) return;
                    using (Bitmap part = all.Clone(r, all.PixelFormat)) part.Save(Path.Combine(outDir, name), ImageFormat.Png);
                }
            });
        }

        static bool Select(string name)
        {
            return UI<bool>(delegate
            {
                ListView list = List;
                if (list == null) return false;
                list.SelectedItems.Clear();
                foreach (ListViewItem it in list.Items)
                    if (string.Equals(Path.GetFileName((string)it.Tag), name, StringComparison.OrdinalIgnoreCase))
                    { it.Selected = true; it.Focused = true; it.EnsureVisible(); return true; }
                return false;
            });
        }

        static Form WaitForm(string typeName, int ms)
        {
            Form found = null;
            Wait(delegate { found = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.GetType().Name == typeName && f.Visible); return found != null; }, ms);
            return found;
        }

        static Button ButtonText(Control root, string text) { return Ui.AllControls(root).OfType<Button>().FirstOrDefault(b => b.Text == text); }

        static void Press(Form f, string text)
        {
            f.BeginInvoke(new Action(delegate { Button b = ButtonText(f, text); if (b != null) b.PerformClick(); }));
        }

        // ── 모든 화면 찍기: 고른 스킨이 화면마다 먹는지 눈으로 확인하는 용도
        static void Screens()
        {
            Wait(delegate { return List != null && List.Items.Count >= 12; }, 15000);
            Select("통계.xlsx");
            Sleep(2500);
            Shot(main, "s00_main.png");
            UI(delegate { Plus.Call(main, "ApplyLayout", 4); });
            Sleep(1500);
            UI(delegate { Array ps = (Array)G(main, "panes"); for (int i = 1; i < 4; i++) Plus.Call(ps.GetValue(i), "OpenFolder", Path.Combine(Work, "하위폴더"), false); Plus.Call(main, "SetActive", Pane0, false); });
            Sleep(2000);
            Shot(main, "s01_main4.png");
            UI(delegate { Plus.Call(main, "ApplyLayout", 2); });
            Sleep(1500);
            Shot(main, "s02_main2.png");

            // 위 메뉴 펼침
            int n = 0;
            foreach (ToolStripMenuItem top in UI<List<ToolStripMenuItem>>(delegate { return main.Controls.OfType<MenuStrip>().First().Items.OfType<ToolStripMenuItem>().ToList(); }))
            {
                ToolStripMenuItem item = top;
                string name = "m" + (n++).ToString("00");
                try
                {
                    UI(delegate { item.ShowDropDown(); });
                    Sleep(700);
                    if (UI<bool>(delegate { return item.DropDown.Visible && item.DropDownItems.Count > 0; })) Snap(item.DropDown, name + "_menu.png");
                    UI(delegate { item.HideDropDown(); });
                }
                catch (Exception e) { Ok("메뉴 " + name, false, e.Message); }
            }
            // 오른쪽 클릭 메뉴
            Context("c0_file", delegate { return (ContextMenuStrip)G(Host, "TestFileMenu"); });
            Context("c1_tab", delegate { return (ContextMenuStrip)Plus.Call(Pane0, "BuildTabMenu", 0); });
            Context("c2_pane", delegate { return (ContextMenuStrip)Plus.Call(Pane0, "BuildPaneMenu"); });

            // 설정 창 (갈래마다)
            foreach (object g in Enum.GetValues(Ty("SettingsGroup")))
            {
                object group = g;
                main.BeginInvoke(new Action(delegate { Plus.Call(main, "ShowSettings", group); }));
                Form d = WaitForm("SettingsDialog", 15000);
                Sleep(1200);
                if (d == null) { Ok("설정 " + group, false); continue; }
                Shot(d, "d_settings_" + Convert.ToInt32(group) + ".png");
                Press(d, "취소");
                Closed(d);
                Sleep(500);
            }
            main.BeginInvoke(new Action(delegate { Plus.Call(main, "ShowSkinSettings", (IWin32Window)main); }));
            Form skin = WaitForm("SkinDialog", 15000);
            Sleep(1500);
            if (skin != null) { Shot(skin, "d_skin.png"); Press(skin, "취소"); Closed(skin); Sleep(500); }

            string work = Work, zip = Path.Combine(Work, "압축.zip");
            string[] files = { Path.Combine(work, "메모.txt"), Path.Combine(work, "표.csv") };
            Action nothing = delegate { };
            Dialog("rename", "RenameDialog", new object[] { files });
            Dialog("zip", "ZipBrowser", zip, work);
            Dialog("size", "FolderSizeDialog", work);
            Dialog("photo", "PhotoDateDialog", work);
            Dialog("openfiles", "OpenFilesDialog", work);
            Dialog("columns", "ColumnChooser", G(Ty("FileColumns"), "Active"));
            Dialog("keys", "ShortcutDialog", nothing);
            Dialog("help", "HelpDialog", main.Font, new Rectangle(0, 0, 1920, 1080));
            Dialog("changes", "ChangesDialog", main.Font, new Rectangle(0, 0, 1920, 1080));
            Dialog("fav", "FavoritesDialog", new List<string[]> { new[] { "자료", work } });
            Dialog("bundle", "BundleSaveDialog", new[] { work }, "묶음 1");
            Dialog("print", "PrintListForm");
            Modal("d_inputbox.png", delegate { Plus.Call(Ty("InputBox"), "Show", (IWin32Window)main, "새 이름을 입력하세요.", "이름 바꾸기", "메모"); });
            Modal("d_saveask.png", delegate { using (Form ask = (Form)Plus.Call(Ty("SaveAsk"), "Box")) ask.ShowDialog(main); });
            Modal("d_look.png", delegate { LookDialog.Open(main); });
            Modal("d_search.png", delegate { Plus.Call(main, "ShowPcSearch"); });
            Ok("화면 찍기 끝", true);
        }
        static void Snap(Control c, string name)
        {
            UI(delegate
            {
                using (Bitmap b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height)))
                {
                    using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(c.Handle, dc, 2); g.ReleaseHdc(dc); }
                    b.Save(Path.Combine(outDir, name), ImageFormat.Png);
                }
            });
        }
        static void Context(string name, Func<ContextMenuStrip> make)
        {
            try
            {
                ContextMenuStrip m = null;
                UI(delegate { m = make(); m.Show(main, new Point(500, 200)); });
                Sleep(800);
                Snap(m, name + ".png");
                UI(delegate { m.Close(); });
            }
            catch (Exception e) { Ok("메뉴 " + name, false, e.Message); }
        }
        static void Dialog(string name, string type, params object[] args)
        {
            try
            {
                Form f = null;
                UI(delegate
                {
                    f = (Form)Activator.CreateInstance(Ty(type), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, args, null);
                    f.Show(main);
                });
                Sleep(1300);
                Shot(f, "d_" + name + ".png");
                UI(delegate { f.Close(); });
                Ok("화면 " + name, true);
            }
            catch (Exception e) { Ok("화면 " + name, false, (e.InnerException ?? e).Message); }
        }
        // 모달 창: 띄워 놓고 새로 생긴 창을 찍은 뒤 닫음
        static void Modal(string file, Action open)
        {
            List<Form> before = UI<List<Form>>(delegate { return Application.OpenForms.Cast<Form>().ToList(); });
            Exception failed = null;
            main.BeginInvoke(new Action(delegate { try { open(); } catch (Exception e) { failed = e; } }));
            Form f = null;
            Wait(delegate { f = Application.OpenForms.Cast<Form>().FirstOrDefault(x => !before.Contains(x) && x.Visible && x.Width > 120); return f != null || failed != null; }, 8000);
            Sleep(1500);
            if (f == null) { Ok("화면 " + file, false, failed == null ? "창이 안 뜸" : (failed.InnerException ?? failed).Message); return; }
            Shot(f, file);
            UI(delegate { f.Close(); });
            Sleep(500);
            Ok("화면 " + file, true);
        }

        // ── 첫 실행
        static void First()
        {
            Ok("칸칸이 뜨고 추가 모듈이 붙음", UI<bool>(delegate { return main.Visible; }), UI<string>(delegate { return main.Text; }));
            Ok("목록에 시험 폴더가 보임", Wait(delegate { return List != null && List.Items.Count >= 12; }, 15000), UI<string>(delegate { return List == null ? "목록 없음" : List.Items.Count + "개"; }));
            Shot(main, "main_start.png");
            PreviewAll();
            Navigate();
            Skins_();
            Settings();
            Contrast_();
            Extra();
        }

        // ── 미리보기: 파일마다 골라 보고 글·그림이 나오는지
        static void PreviewAll()
        {
            string[][] cases = {
                new[] { "메모.txt", "KKMARK" }, new[] { "표.csv", "KKMARK" }, new[] { "보고서.docx", "KKMARK" }, new[] { "통계.xlsx", "" },
                new[] { "공문.hwpx", "KKMARK" }, new[] { "발표.pptx", "" }, new[] { "도면3쪽.pdf", "" }, new[] { "사진.png", "" }, new[] { "그림.jpg", "" },
                new[] { "압축.zip", "KKMARK-inside" }, new[] { "묶음.7z", "" }, new[] { "영상.mp4", "" }, new[] { "빈파일.xlsx", "" }, new[] { "하위폴더", "" }
            };
            int n = 0;
            foreach (string[] c in cases)
            {
                n++;
                if (!Select(c[0])) { Ok("미리보기 " + c[0], false, "목록에서 못 찾음"); continue; }
                Sleep(3500);
                string shown = UI<string>(delegate
                {
                    object p = Preview;
                    Control text = (Control)G(p, "text"), title = (Control)G(p, "title"), details = (Control)G(p, "details"), note = (Control)G(p, "note"),
                        picture = (Control)G(p, "picture"), doc = (Control)G(p, "docHost"), pages = (Control)G(p, "pdfNavigation");
                    return "제목=" + title.Text + " | 설명=" + details.Text.Replace("\r", "").Replace("\n", " ") + " | 안내=" + note.Text.Replace("\r", "").Replace("\n", " ") +
                        " | 그림=" + (picture.Visible ? "보임" : "-") + " | 문서화면=" + (doc.Visible ? "보임" : "-") + " | 쪽=" + (pages.Visible ? pages.Text : "-") +
                        " | 글=" + (text.Visible ? text.Text.Replace("\r", "").Replace("\n", " ⏎ ") : "-");
                });
                if (shown.Length > 420) shown = shown.Substring(0, 420) + "…";
                bool titled = shown.Contains("| 설명=" + Path.GetFileNameWithoutExtension(c[0])) || c[0] == "하위폴더";   // 폴더는 안의 목록을 따로 그림(캡처로 확인)
                bool body = c[1].Length == 0 || shown.Contains(c[1]) || shown.Contains("문서화면=보임");
                Ok("미리보기 " + c[0], titled && body, shown);
                ShotPart(Preview, "preview_" + n.ToString("00") + "_" + Path.GetExtension("x" + c[0]).TrimStart('.') + ".png");
            }
            // PDF 다음·이전 쪽
            Select("도면3쪽.pdf");
            Sleep(3000);
            Button next = (Button)G(Preview, "pdfNext"), prev = (Button)G(Preview, "pdfPrevious");
            Func<uint> page = delegate { return UI<uint>(delegate { return (uint)G(Preview, "pdfPage"); }); };
            uint p0 = page();
            UI(delegate { next.PerformClick(); });
            Sleep(2500);
            uint p1 = page();
            ShotPart(Preview, "preview_pdf_next.png");
            UI(delegate { prev.PerformClick(); });
            Sleep(2500);
            uint p2 = page();
            Ok("PDF [다음 쪽]·[이전 쪽]", p1 == p0 + 1 && p2 == p0, "쪽 " + p0 + " → " + p1 + " → " + p2 + " (다음 단추 보임=" + UI<bool>(delegate { return next.Visible; }) + ")");
        }

        // ── 뒤로·앞으로·위로
        static void Navigate()
        {
            string sub = Path.Combine(Work, "하위폴더");
            Func<string, bool> at = delegate(string want) { return Wait(delegate { return string.Equals(PathNow.TrimEnd('\\'), want, StringComparison.OrdinalIgnoreCase); }, 8000); };
            UI(delegate { Plus.Call(Pane0, "OpenFolder", sub, false); });
            Ok("폴더 열기", at(sub), UI<string>(delegate { return PathNow; }));
            Sleep(800);
            UI(delegate { ((Button)G(Pane0, "backButton")).PerformClick(); });
            Ok("[뒤로] 단추", at(Work), UI<string>(delegate { return PathNow; }));
            Sleep(800);
            UI(delegate { ((Button)G(Pane0, "forwardButton")).PerformClick(); });
            Ok("[앞으로] 단추", at(sub), UI<string>(delegate { return PathNow; }));
            Sleep(800);
            UI(delegate { Plus.Call(Host, "Up"); });
            Ok("[위로] (상위 폴더)", at(Work), UI<string>(delegate { return PathNow; }));
            Sleep(800);
        }

        // ── 스킨: 취소하면 그대로, 저장하면 바뀌고 파일에 남음
        static Form OpenSkin()
        {
            main.BeginInvoke(new Action(delegate { Plus.Call(main, "ShowSkinSettings", (IWin32Window)main); }));
            Form d = WaitForm("SkinDialog", 15000);
            Sleep(1500);
            return d;
        }
        static void PickSkin(Form d, int preset) { UI(delegate { object picker = G(d, "Picker"); picker.GetType().GetProperty("SelectedIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(picker, preset, null); }); }
        static bool Closed(Form f) { return Wait(delegate { return !f.Visible; }, 8000); }

        static void Skins_()
        {
            int before = UI<int>(delegate { return PresetNow; });
            Form d = OpenSkin();
            if (d == null) { Ok("스킨 창 열기", false); return; }
            int cards = UI<int>(delegate { return ((Array)G(G(d, "Picker"), "Cards")).Length; });
            int count = ((string[])G(Ty("SkinSettings"), "Presets")).Length;
            Ok("스킨 창 카드 수 = 스킨 수", cards == count, "카드 " + cards + " · 스킨 " + count);
            Shot(d, "skin_picker.png");
            PickSkin(d, 22);
            Sleep(600);
            Press(d, "취소");
            Closed(d);
            Sleep(800);
            Ok("스킨 [취소] → 그대로", UI<int>(delegate { return PresetNow; }) == before, before + " → " + UI<int>(delegate { return PresetNow; }));
            d = OpenSkin();
            PickSkin(d, count - 1);
            Sleep(800);
            Shot(d, "skin_picker_last.png");
            Press(d, "저장");
            Closed(d);
            Sleep(1500);
            Ok("스킨 [저장] → 바뀜", UI<int>(delegate { return PresetNow; }) == count - 1, "지금 " + UI<int>(delegate { return PresetNow; }));
            Ok("스킨이 파일에 남음", ReadData("appearance.txt").Contains("preset=" + (count - 1)), ReadData("appearance.txt").Replace("\r\n", " "));
            Shot(main, "main_last_skin.png");
        }

        // ── 설정 창: 취소 = 되돌림, 저장 = 남음
        static Form OpenSettings()
        {
            main.BeginInvoke(new Action(delegate { Plus.Call(main, "ShowSettings", Enum.ToObject(Ty("SettingsGroup"), 1)); }));
            Form d = WaitForm("SettingsDialog", 15000);
            Sleep(1800);
            return d;
        }
        static void FlipExtensions(Form d) { UI(delegate { CheckBox c = Ui.AllControls(d).OfType<CheckBox>().First(x => x.Text == "파일 확장자 표시"); c.Checked = !c.Checked; }); }
        static bool Extensions { get { return UI<bool>(delegate { return (bool)G(main, "ShowExtensions"); }); } }

        static void Settings()
        {
            bool before = Extensions;
            Form d = OpenSettings();
            if (d == null) { Ok("설정 창 열기", false); return; }
            Shot(d, "settings.png");
            FlipExtensions(d);
            Sleep(500);
            bool live = Extensions;
            Press(d, "취소");
            Closed(d);
            Sleep(800);
            Ok("설정 [취소] → 바꾼 값 되돌림", live != before && Extensions == before, "처음 " + before + " · 바꾼 순간 " + live + " · 취소 뒤 " + Extensions);
            d = OpenSettings();
            FlipExtensions(d);
            Sleep(500);
            Press(d, "저장");
            Closed(d);
            Sleep(800);
            Ok("설정 [저장] → 남음", Extensions != before && ReadData("session.txt").Contains("showExtensions=" + (before ? "0" : "1")), "지금 " + Extensions);
            d = OpenSettings();
            FlipExtensions(d);
            Press(d, "저장");
            Closed(d);
            Sleep(800);
        }

        // ── 스킨마다 글자 대비
        static void Contrast_()
        {
            string[] names = (string[])G(Ty("SkinSettings"), "Presets");
            List<string> weak = new List<string>();
            double lowest = 99;
            UI(delegate
            {
                for (int i = 0; i < names.Length; i++)
                {
                    object s = Activator.CreateInstance(Ty("SkinSettings"), true);
                    s.GetType().GetField("Preset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(s, i);
                    object p = Ty("SkinPalette").GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)[0].Invoke(new[] { s });
                    Color surface = (Color)G(p, "Surface"), text = (Color)G(p, "Text"), muted = (Color)G(p, "Muted"), field = (Color)G(p, "Field");
                    double a = Math.Min(Tidy.Contrast(text, surface), Math.Min(Tidy.Contrast(muted, surface), Tidy.Contrast(text, field)));
                    lowest = Math.Min(lowest, a);
                    if (a < 4.5) weak.Add(names[i] + " " + a.ToString("0.00"));
                }
            });
            Ok("스킨 " + names.Length + "개 글자 대비 4.5 이상", weak.Count == 0, "가장 낮은 값 " + lowest.ToString("0.00") + (weak.Count == 0 ? "" : " · " + string.Join(", ", weak)));
        }


        // ── v1.4: 캐릭터 없음 · 기능 줄 · 미리보기 단추 · 칸 색 · 종류별 아이콘
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32")] static extern bool EnumThreadWindows(uint id, EnumProc cb, IntPtr l);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("kernel32")] static extern uint GetCurrentThreadId();

        static IntPtr MessageBoxWindow(uint thread, int ms)
        {
            IntPtr found = IntPtr.Zero;
            for (int i = 0; i < ms / 100 && found == IntPtr.Zero; i++)
            {
                EnumThreadWindows(thread, delegate(IntPtr h, IntPtr l)
                {
                    StringBuilder c = new StringBuilder(64); GetClassName(h, c, 64);
                    if (c.ToString() == "#32770") found = h;
                    return true;
                }, IntPtr.Zero);
                if (found == IntPtr.Zero) Sleep(100);
            }
            return found;
        }

        static Color TypeColor(string key)
        {
            return UI<Color>(delegate
            {
                ImageList icons = (ImageList)G(Rows, "icons");
                if (!icons.Images.ContainsKey(key)) return Color.Empty;
                using (Bitmap b = new Bitmap(icons.Images[key])) return b.GetPixel(1, b.Height / 2);
            });
        }
        static bool Near(Color a, Color b) { return a.A > 200 && Math.Abs(a.R - b.R) < 24 && Math.Abs(a.G - b.G) < 24 && Math.Abs(a.B - b.B) < 24; }
        static Color KindColor(string id) { return Icons.Kinds.First(k => k.Id == id).Color; }
        static ColorButton BarButton(string starts) { return FuncBar.Bar.Controls.OfType<ColorButton>().First(b => b.Text.StartsWith(starts) || b.Text.EndsWith(starts)); }

        static Form OpenLook()
        {
            main.BeginInvoke(new Action(delegate { LookDialog.Open(main); }));
            Form d = WaitForm("LookDialog", 15000);
            Sleep(900);
            return d;
        }
        static void PickAll(Form d, string text) { UI(delegate { ButtonText(d, text).PerformClick(); }); }

        static void Extra()
        {
            UI(delegate { Plus.Call(main, "ApplyLayout", 1); });
            Sleep(800);
            Ok("동물 그림 코드가 없음", typeof(FeatureCheck).Assembly.GetType("KanKanPlus.Mascot") == null);
            Form skin = OpenSkin();
            if (skin != null)
            {
                Ok("스킨 창에 '동물' 글이 없음", UI<bool>(delegate { return !Ui.AllControls(skin).Any(c => (c.Text ?? "").Contains("동물")); }) &&
                    !((string[])G(Ty("SkinSettings"), "Presets")).Any(n => new[] { "고양이", "토끼", "곰돌", "병아리", "펭귄", "강아지", "판다", "여우", "고래", "부엉이" }.Any(n.Contains)));
                Press(skin, "취소"); Closed(skin); Sleep(500);
            }

            // 기능 줄
            Ok("아래 기능 줄이 보임", UI<bool>(delegate { return FuncBar.Bar != null && FuncBar.Bar.Visible; }));
            Ok("기능 줄 단추 8개가 창 안에 다 보임", UI<bool>(delegate { var bs = FuncBar.Bar.Controls.OfType<ColorButton>().ToList(); return bs.Count == 8 && bs.All(b => b.Right <= FuncBar.Bar.Width && b.Bottom <= FuncBar.Bar.Height && b.Width > 20); }),
                UI<string>(delegate { return string.Join(" / ", FuncBar.Bar.Controls.OfType<ColorButton>().Select(b => b.Text + (b.Key.Length > 0 ? " " + b.Key : "")).ToArray()); }));

            // 새 폴더 → 이름 창이 뜨고 취소
            string[] dirs = Directory.GetDirectories(Work);
            Modal("barnew_input.png", delegate { BarButton("새 폴더").PerformClick(); });
            Ok("기능 줄 [새 폴더] → 이름 창 뜨고 닫으면 안 만듦", Directory.GetDirectories(Work).Length == dirs.Length);

            // 옆 칸에 복사: 2칸, 두 번째 칸 = 하위폴더, 확인 창에서 [예]
            string sub = Path.Combine(Work, "하위폴더");
            uint ui = UI<uint>(delegate { return GetCurrentThreadId(); });
            UI(delegate { Plus.Call(main, "ApplyLayout", 2); });
            Sleep(800);
            UI(delegate { object p1 = ((Array)G(main, "panes")).GetValue(1); Plus.Call(p1, "OpenFolder", sub, false); });
            Sleep(1500);
            UI(delegate { Plus.Call(main, "SetActive", Pane0, false); });
            Select("메모.txt");
            Sleep(1200);
            Ok("기능 줄 복사 단추 이름에 받는 칸 번호", UI<bool>(delegate { return BarButton("칸으로 복사").Text == "2번 칸으로 복사"; }), UI<string>(delegate { return BarButton("칸으로 복사").Text; }));
            Color strip1 = UI<Color>(delegate { return ((Control)G(Pane0, "number")).BackColor; });
            Color strip2 = UI<Color>(delegate { return PaneColors.Of(1); });
            Ok("칸 색: 1번(스킨 색)과 2번이 다름", strip1.ToArgb() != strip2.ToArgb() && strip1.ToArgb() == UI<Color>(delegate { return Pal.C("Mark"); }).ToArgb(), "1번 " + strip1 + " · 2번 " + strip2);
            Shot(main, "bar_2panes.png");
            string copied = Path.Combine(sub, "메모.txt");
            main.BeginInvoke(new Action(delegate { BarButton("칸으로 복사").PerformClick(); }));
            IntPtr box = MessageBoxWindow(ui, 6000);
            if (box != IntPtr.Zero) PostMessage(box, 0x111, (IntPtr)6, IntPtr.Zero);
            bool done = false;
            for (int i = 0; i < 80 && !done; i++) { done = File.Exists(copied); Sleep(100); }
            Ok("기능 줄 [2번 칸으로 복사] → 확인 뒤 실제 복사", box != IntPtr.Zero && done);
            Sleep(1500);

            // 옆 칸으로 이동 → [예], 휴지통 → [아니요], 압축, 이름 바꾸기
            UI(delegate { Plus.Call(main, "SetActive", Pane0, false); });
            Select("그림.jpg");
            Sleep(1200);
            main.BeginInvoke(new Action(delegate { BarButton("칸으로 이동").PerformClick(); }));
            box = MessageBoxWindow(ui, 6000);
            if (box != IntPtr.Zero) PostMessage(box, 0x111, (IntPtr)6, IntPtr.Zero);
            for (int i = 0; i < 80 && !File.Exists(Path.Combine(sub, "그림.jpg")); i++) Sleep(100);
            Ok("기능 줄 [2번 칸으로 이동] → 확인 뒤 실제 이동", box != IntPtr.Zero && File.Exists(Path.Combine(sub, "그림.jpg")) && !File.Exists(Path.Combine(Work, "그림.jpg")));
            Sleep(1500);
            Select("표.csv");
            Sleep(1200);
            List<Form> had = UI<List<Form>>(delegate { return Application.OpenForms.Cast<Form>().ToList(); });
            main.BeginInvoke(new Action(delegate { BarButton("휴지통").PerformClick(); }));
            box = MessageBoxWindow(ui, 4000);
            Form asked = UI<Form>(delegate { return Application.OpenForms.Cast<Form>().FirstOrDefault(f => !had.Contains(f) && f.Visible && f.Width > 150); });
            if (box != IntPtr.Zero) PostMessage(box, 0x111, (IntPtr)7, IntPtr.Zero);
            else if (asked != null) UI(delegate { asked.DialogResult = DialogResult.Cancel; asked.Close(); });
            Sleep(1500);
            Ok("기능 줄 [휴지통] → 먼저 물어보고, 안 한다고 하면 그대로", (box != IntPtr.Zero || asked != null) && File.Exists(Path.Combine(Work, "표.csv")));
            Select("메모.txt");
            Sleep(800);
            int zips = Directory.GetFiles(Work, "*.zip").Length;
            had = UI<List<Form>>(delegate { return Application.OpenForms.Cast<Form>().ToList(); });
            main.BeginInvoke(new Action(delegate { BarButton("압축").PerformClick(); }));
            Sleep(2500);
            asked = UI<Form>(delegate { return Application.OpenForms.Cast<Form>().FirstOrDefault(f => !had.Contains(f) && f.Visible && f.Width > 150); });
            if (asked != null) { Note("압축 창: " + asked.GetType().Name); Shot(asked, "bar_zip.png"); UI(delegate { AcceptOrClose(asked); }); Sleep(2500); }
            Ok("기능 줄 [압축] → zip 생김(또는 압축 창)", Directory.GetFiles(Work, "*.zip").Length > zips || asked != null, "zip " + zips + " → " + Directory.GetFiles(Work, "*.zip").Length);
            UI(delegate { BarButton("두 칸 비교").PerformClick(); });
            Sleep(2000);
            Shot(main, "bar_compare.png");
            bool compared = UI<bool>(delegate { return (bool)G(G(main, "compareBar"), "Active"); });
            UI(delegate { BarButton("두 칸 비교").PerformClick(); });
            Ok("기능 줄 [두 칸 비교] → 비교 켜짐", compared);
            Sleep(1000);

            // 미리보기 아래 단추
            UI(delegate { Plus.Call(main, "ApplyLayout", 1); });
            Sleep(800);
            Select("통계.xlsx");
            Sleep(2500);
            if (UI<bool>(delegate { object four = Plus.Get(main, "dashA"); return four is bool && (bool)four; }))
                Ok("4칸 대시보드: 본체 [열기][★ 고정][경로 복사]가 대신 · 추가 모듈 단추는 숨김", UI<bool>(delegate { var own = Plus.Get(main, "dashActions") as Control; return !PreviewButtons.Box.Visible && own != null && own.Visible; }));
            else
            Ok("파일을 고르면 미리보기 아래 단추 4개", UI<bool>(delegate { return PreviewButtons.Box.Visible && PreviewButtons.Box.Controls.OfType<ColorButton>().Count() == 4 && PreviewButtons.Box.Bottom <= Preview.Height + 1; }),
                UI<string>(delegate { return PreviewButtons.Box.Bounds + " / 미리보기 " + Preview.Size; }));
            ShotPart(Preview, "preview_buttons.png");
            UI(delegate { List.SelectedItems.Clear(); });
            Sleep(1500);
            Ok("고른 것이 없으면 미리보기 단추 숨김", UI<bool>(delegate { return !PreviewButtons.Box.Visible; }));
            UI(delegate { BarButton("이름 바꾸기").PerformClick(); });
            Ok("안 고르고 누르면 안내만", UI<bool>(delegate { return ((ToolStripItem)G(main, "status")).Text.Contains("먼저 목록에서"); }));

            // 아이콘: 처음 = 채움 네모
            Sleep(800);
            Ok("처음 아이콘 = 채움 (한글·PDF·압축·영상)", Near(TypeColor("type.hwpx"), KindColor("hwp")) && Near(TypeColor("type.pdf"), KindColor("pdf")) && Near(TypeColor("type.zip"), KindColor("zip")) && Near(TypeColor("type.mp4"), KindColor("video")),
                "hwpx " + TypeColor("type.hwpx") + " · pdf " + TypeColor("type.pdf"));
            Shot(main, "icons_square.png");
            Form d = OpenLook();
            if (d == null) { Ok("아이콘·색 설정 창 열기", false); return; }
            Shot(d, "look_dialog.png");
            PickAll(d, "모두 원래대로");
            Press(d, "취소"); Closed(d); Sleep(1200);
            Ok("아이콘 설정 [취소] → 그대로", Near(TypeColor("type.pdf"), KindColor("pdf")) && !ReadData("kankanplus.txt").Contains("icon_"));
            d = OpenLook();
            PickAll(d, "모두 원래대로");
            UI(delegate { Ui.AllControls(d).OfType<CheckBox>().First(c => c.Text.StartsWith("아래 기능 줄")).Checked = false; Ui.AllControls(d).OfType<CheckBox>().First(c => c.Text.StartsWith("칸마다 색")).Checked = false; });
            Press(d, "저장"); Closed(d); Sleep(1500);
            Ok("[저장] 원래대로 → Windows 아이콘으로 돌아옴", TypeColor("type.pdf").ToArgb() != KindColor("pdf").ToArgb() && TypeColor("type.zip").ToArgb() != KindColor("zip").ToArgb(), "pdf " + TypeColor("type.pdf"));
            Ok("[저장] 기능 줄·칸 색 끔", UI<bool>(delegate { return !FuncBar.Bar.Visible; }));
            Shot(main, "icons_original.png");
            d = OpenLook();
            PickAll(d, "모두 채움 동그라미");
            UI(delegate { Ui.AllControls(d).OfType<CheckBox>().First(c => c.Text.StartsWith("아래 기능 줄")).Checked = true; Ui.AllControls(d).OfType<CheckBox>().First(c => c.Text.StartsWith("칸마다 색")).Checked = true; });
            Press(d, "저장"); Closed(d); Sleep(1500);
            Ok("[저장] 동그라미 → 바로 바뀌고 파일에 남음", Near(TypeColor("type.pdf"), KindColor("pdf")) && ReadData("kankanplus.txt").Contains("icon_pdf=2") && UI<bool>(delegate { return FuncBar.Bar.Visible; }), ReadData("kankanplus.txt").Replace("\r\n", " "));
            Shot(main, "icons_circle.png");
            UI(delegate { Plus.Call(Rows, "SetLook", Enum.Parse(Ty("FolderLook"), "Large")); });
            Sleep(3000);
            Shot(main, "icons_large.png");
            UI(delegate { Plus.Call(Rows, "SetLook", Enum.Parse(Ty("FolderLook"), "Details")); });
            Sleep(800);

            // 0바이트 문서: 문서 화면이 계속 "불러오는 중"에 머무는지
            Select("빈파일.xlsx");
            Sleep(20000);
            Note("빈파일.xlsx 20초 뒤: " + UI<string>(delegate { return ((Control)G(Preview, "details")).Text.Replace("\r", "").Replace("\n", " "); }));
            ShotPart(Preview, "preview_empty_20s.png");

            // PC 전체 검색 창도 같은 아이콘
            main.BeginInvoke(new Action(delegate { Plus.Call(main, "ShowPcSearch"); }));
            Form find = WaitForm("SearchWindow", 15000);
            Sleep(2000);
            Ok("PC 전체 검색 창도 고른 아이콘", find != null && UI<bool>(delegate { var cache = (Dictionary<string, Bitmap>)G(find, "iconCache"); return cache.ContainsKey(".pdf") && Near(cache[".pdf"].GetPixel(1, cache[".pdf"].Height / 2), KindColor("pdf")); }));
            if (find != null) { UI(delegate { find.Close(); }); Sleep(800); }

            // 색 스킨 (마지막 = 색 · 보라) 화면
            Shot(main, "main_color_skin.png");
        }

        static void AcceptOrClose(Form f)
        {
            if (f.AcceptButton != null) f.AcceptButton.PerformClick(); else f.Close();
        }

        static void Second()
        {
            Ok("다시 켠 뒤 목록", Wait(delegate { return List != null && List.Items.Count >= 12; }, 15000));
            Sleep(2500);
            Ok("다시 켠 뒤 고른 아이콘 유지 (동그라미)", ReadData("kankanplus.txt").Contains("icon_pdf=2") && Near(TypeColor("type.pdf"), KindColor("pdf")));
            Ok("다시 켠 뒤 고른 스킨 유지", ReadData("appearance.txt").Contains("preset=" + UI<int>(delegate { return PresetNow; })), "preset " + UI<int>(delegate { return PresetNow; }));
            Shot(main, "main_restart.png");
        }
    }
}
