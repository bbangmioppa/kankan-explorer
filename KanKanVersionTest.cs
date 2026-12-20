// 시험 전용: 모든 스킨에서 제목 줄 버전 글자·'바뀐 내용' 메뉴와 단추·창이 보이는지
using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void VersionShots()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic;
            var applySkin = typeof(MainForm).GetMethod("ApplySelectedSkin", inner);
            Session("layout=2", "welcome=0", "dashboard=0", "pane0=0\t" + work, "pane1=0\t" + work);
            string changes = AppVersion.Changes();
            Check("바뀐 내용이 exe 안에 있고 맨 위가 지금 번호", changes.IndexOf("## " + AppVersion.Label, StringComparison.Ordinal) >= 0 && changes.IndexOf("## " + AppVersion.Label, StringComparison.Ordinal) == changes.IndexOf("## v", StringComparison.Ordinal), AppVersion.Label);
            int top = changes.IndexOf("## v", StringComparison.Ordinal);
            int next = top < 0 ? -1 : changes.IndexOf("\n## v", top + 4, StringComparison.Ordinal);
            string entry = top < 0 ? "" : (next < 0 ? changes.Substring(top) : changes.Substring(top, next - top));
            Check("패치 내용 갱신 확인 (맨 위 판에 새로 생긴 것/고친 것·확인할 곳이 적혀 있음)", (entry.Contains("### 새로 생긴 것") || entry.Contains("### 고친 것")) && entry.Contains("### 확인") && entry.Contains("\n- "), entry.Length.ToString());
            Check("exe 파일 버전이 같은 번호", Application.ProductVersion == AppVersion.Number + ".0", Application.ProductVersion);
            using (var form = Open())
            {
                var help = form.MainMenuStrip == null ? null : form.MainMenuStrip.Items.Cast<ToolStripItem>().OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith("도움말"));
                if (help == null) help = form.Controls.OfType<MenuStrip>().First().Items.Cast<ToolStripItem>().OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith("도움말"));
                Check("도움말 메뉴에 '바뀐 내용'", help.DropDownItems.Cast<ToolStripItem>().Any(i => i.Text == "바뀐 내용 · " + AppVersion.Label), "");
                for (int preset = 0; preset < SkinSettings.Presets.Length; preset++)
                {
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = preset } });
                    Pump(500);
                    string name = SkinSettings.Presets[preset];
                    Check(name + " · 제목 줄에 버전", form.Text.EndsWith(AppVersion.Label), form.Text);
                    Shot(form, "version_main_" + preset);
                    using (var dialog = new HelpDialog(form.Font, new System.Drawing.Rectangle(0, 0, 1920, 1080)))
                    {
                        dialog.Quiet = true; Offscreen(dialog, dialog.Width, dialog.Height); dialog.Show(); Pump(500);
                        var button = dialog.Controls.OfType<RoundedButton>().FirstOrDefault(b => b.Text == "바뀐 내용 · " + AppVersion.Label);
                        Check(name + " · F1 창에 '바뀐 내용' 단추", button != null && button.Visible && dialog.ClientRectangle.Contains(button.Bounds) && TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, button == null ? "없음" : button.Bounds.ToString());
                        Shot(dialog, "version_help_" + preset);
                        dialog.Close();
                    }
                    using (var dialog = new ChangesDialog(form.Font, new System.Drawing.Rectangle(0, 0, 1920, 1080)))
                    {
                        Offscreen(dialog, dialog.Width, dialog.Height); dialog.Show(); Pump(500);
                        Check(name + " · 바뀐 내용 창에 글", dialog.Body.Visible && dialog.Body.Text.Contains(AppVersion.Label) && dialog.Body.ForeColor != dialog.Body.BackColor, "");
                        dialog.Refresh(); Pump(300);
                        Shot(dialog, "version_changes_" + preset);
                        dialog.Close();
                    }
                }
                form.Close();
            }
        }
    }
}
