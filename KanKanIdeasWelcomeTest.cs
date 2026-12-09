#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    public partial class MainForm
    {
        internal string TestSettings { get { return "layout=" + layoutMode + " ext=" + ShowExtensions + " preview=" + showPreview + " remember=" + rememberFolderViews + " undo=" + UndoBarOn; } }
        internal bool TestDashboardShown { get { return dashboard != null && !dashboard.IsDisposed && dashboard.Visible; } }
    }

    internal static partial class IdeasTest
    {
        private static void ForgetSettings()
        {
            Directory.CreateDirectory(Store.Dir);
            foreach (string name in new[] { "session.txt", "favorites.txt", "recent.txt", "appearance.txt", "folder-views.txt" })
                File.Delete(Path.Combine(Store.Dir, name));
            File.WriteAllText(Path.Combine(Store.Dir, "새소식.json"), "[]", Encoding.UTF8);
        }

        private static bool Fits(Control c)
        {
            if (c is CheckBox || c is Button) return c.GetPreferredSize(Size.Empty).Width <= c.Width + 2;
            if (c is Label) return TextRenderer.MeasureText(c.Text, c.Font, new Size(c.Width, 0), TextFormatFlags.WordBreak).Height <= c.Height + 3;
            return true;
        }

        private static IEnumerable<Control> All(Control root)
        {
            foreach (Control child in root.Controls) { yield return child; foreach (var inner in All(child)) yield return inner; }
        }

        private static void Welcome()
        {
            MainForm.WelcomeInTests = true;
            ForgetSettings();
            string before;
            using (var form = Open())
            {
                var guide = form.welcomeGuide;
                Check("설정이 하나도 없는 첫 실행 → 추천 설정 창 · 시작 화면은 이번엔 안 띄움", guide != null && guide.Visible && !form.TestDashboardShown && guide.Text.Contains("처음"), guide == null ? "창 없음" : guide.Text);
                var boxes = guide.TestBoxes;
                Check("추천 5가지 · 이미 켜진 것은 흐리게 '(지금 켜져 있어요)' · 나머지는 체크돼 있음",
                    boxes.Count == 5 && boxes.Where(b => !b.Enabled).All(b => b.Checked && b.Text.Contains("지금 켜져")) && boxes.Where(b => b.Enabled).All(b => b.Checked),
                    String.Join(" | ", boxes.Select(b => b.Text + (b.Enabled ? "" : "[흐림]")).ToArray()));
                Check("모든 항목·단추에 마우스 설명 · 항목마다 이유 한 줄", boxes.All(b => !String.IsNullOrEmpty(guide.TestTip(b))) && !String.IsNullOrEmpty(guide.TestTip(guide.TestApply)) && !String.IsNullOrEmpty(guide.TestTip(guide.TestSkip)) &&
                    guide.Controls.OfType<Label>().Count() >= 7, "");
                Check("창 안의 글이 잘리지 않음", All(guide).All(Fits), String.Join(" / ", All(guide).Where(c => !Fits(c)).Select(c => c.Text).ToArray()));
                Shot(guide, "welcome_first");
                before = form.TestSettings;
                guide.TestSkip.PerformClick(); Pump(500);
                Check("[건너뛰기] → 아무것도 안 바뀜", guide.IsDisposed && form.TestSettings == before, form.TestSettings);
                form.Close(); Pump(300);
            }
            using (var form = Open())
            {
                Check("두 번째 실행에는 안 뜸", form.welcomeGuide == null, form.TestSettings);
                form.Close(); Pump(300);
            }

            ForgetSettings();
            using (var form = Open())
            {
                var guide = form.welcomeGuide;
                guide.TestBoxes[3].Checked = false;   // 폴더마다 기억은 안 켬
                guide.TestApply.PerformClick(); Pump(800);
                var saved = Store.ReadKV(Path.Combine(Store.Dir, "session.txt"));
                Check("[고른 것 켜기] → 체크한 2칸만 켜고 체크 푼 것은 그대로 · 바로 저장", guide.IsDisposed && form.TestSettings.Contains("layout=2") && form.TestSettings.Contains("remember=False") && saved["layout"] == "2" && saved["rememberFolderViews"] == "0",
                    form.TestSettings);
                Shot(form, "welcome_applied");
                form.Close(); Pump(300);
            }

            ForgetSettings();
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), new[] { "layout=3", "showExtensions=0", "preview=0", "rememberFolderViews=0", "undoBar=0", "dashboard=0", "browserFolderCatch=0" }, Encoding.UTF8);
            using (var form = Open())
            {
                before = form.TestSettings;
                Check("쓰던 설정이 있으면 안 뜨고 그대로", form.welcomeGuide == null && before == "layout=3 ext=False preview=False remember=False undo=False", before);
                form.ShowWelcomeGuide(false); Pump(500);
                var guide = form.welcomeGuide;
                Check("[도움말 → 첫 사용 안내 다시 보기]는 아무것도 체크 안 된 채로 · 켜기 단추 꺼짐", guide.Visible && guide.TestBoxes.All(b => b.Enabled && !b.Checked) && !guide.TestApply.Enabled && !guide.Text.Contains("처음"), guide.Text);
                guide.TestBoxes[1].Checked = true;
                guide.TestApply.PerformClick(); Pump(500);
                Check("하나만 체크해 켜면 그것만 바뀜", form.TestSettings == "layout=3 ext=True preview=False remember=False undo=False", form.TestSettings);
                form.ShowWelcomeGuide(false); Pump(300);
                var again = form.welcomeGuide;
                form.ShowWelcomeGuide(false);
                Check("두 번 눌러도 창은 하나", ReferenceEquals(again, form.welcomeGuide), "");
                again.Close(); Pump(300);
                form.Close(); Pump(300);
            }

            ForgetSettings();
            File.WriteAllText(Path.Combine(Store.Dir, "favorites.txt"), "시험\t" + work + "\r\n", Encoding.UTF8);
            using (var form = Open())
            {
                Check("즐겨찾기만 있어도 첫 실행으로 안 봄", form.welcomeGuide == null, "");
                form.Close(); Pump(300);
            }

            // 글자 크기 '아주 크게'에서도 새 창 세 개의 글이 안 잘리는지
            ForgetSettings();
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), new[] { "uiZoom=아주 크게", "dashboard=0", "browserFolderCatch=0", "layout=1", "pane0=0\t" + work }, Encoding.UTF8);
            using (var form = Open())
            {
                form.ShowWelcomeGuide(false); Pump(300);
                var dialogs = new Form[] { form.welcomeGuide, new BundleSaveDialog(new[] { work }, "시험"), form.NewBrokenLinkDialog() };
                string[] shots = { "welcome_big", "bundle_big", "broken_big" };
                for (int i = 0; i < dialogs.Length; i++)
                {
                    var dialog = dialogs[i];
                    if (i > 0) { Offscreen(dialog, dialog.Width, dialog.Height); dialog.Show(form); Pump(300); }
                    var cut = All(dialog).Where(c => (c is CheckBox || c is Button || c is Label) && c.Visible && !Fits(c) && !(c is Label && ((Label)c).AutoEllipsis)).Select(c => c.Text).ToArray();
                    Check("글자 '아주 크게': " + dialog.Text + " 창의 글이 안 잘림", cut.Length == 0, String.Join(" / ", cut));
                    Shot(dialog, shots[i]);
                }
                foreach (var dialog in dialogs) dialog.Close();
                form.Close(); Pump(300);
            }
            ForgetSettings();
            MainForm.WelcomeInTests = false;
        }
    }
}
#endif
