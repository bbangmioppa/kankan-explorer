// 버전 번호는 여기 한 곳. 새 판을 낼 때 Number·Date를 올리고 CHANGELOG.md 맨 위에 같은 번호로 적기.
// CHANGELOG.md는 exe 안에 넣어(build.bat /resource) 설치판·공유판이 같은 글을 보여 줘요.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion(KanKan.AppVersion.Number + ".0")]

namespace KanKan
{
    internal static class AppVersion
    {
        internal const string Number = "1.10.4";
        internal const string Date = "2026-12-20";
        internal const string Label = "v" + Number + " (" + Date + ")";

        internal static string Changes()
        {
            using (var s = typeof(AppVersion).Assembly.GetManifestResourceStream("CHANGELOG.md"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                return r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
        }
    }

    internal sealed class ChangesDialog : Form
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);

        internal readonly TextBox Body = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, AccessibleName = "바뀐 내용" };

        internal ChangesDialog(Font font, Rectangle screen)
        {
            Text = L.T("칸칸 탐색기 · 바뀐 내용 · ") + AppVersion.Label;
            Font = font;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; ShowIcon = false;
            ClientSize = new Size(Math.Min((int)(720 * ExplorerTheme.Zoom), screen.Width - 55), Math.Min((int)(620 * ExplorerTheme.Zoom), screen.Height - 85));
            Padding = new Padding(14, 10, 14, 10);
            var close = new RoundedButton { Text = L.T("닫기"), Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.OK, Kind = Kind.Normal };
            CancelButton = close;
            Body.Text = AppVersion.Changes().Replace("\n### ", "\n◆ ").Replace("\n## ", "\n■ ").Replace("# ", "");
            Controls.Add(Body);
            Controls.Add(close);
            MainForm.ApplySkinTo(this);
            Body.BackColor = ExplorerTheme.Surface;
            Body.ForeColor = ExplorerTheme.Text;
            Shown += delegate
            {
                Body.Select(0, 0);
                if (ExplorerTheme.IsDark && !SystemInformation.HighContrast) try { SetWindowTheme(Body.Handle, "DarkMode_Explorer", null); } catch { }
            };
        }
    }
}
