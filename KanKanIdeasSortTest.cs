#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKan
{
    public partial class BrowserHost { internal FileRows TestRows { get { return fileRows; } } }

    internal sealed partial class FileRows
    {
        internal string TestShown { get { return String.Join(",", list.Items.Cast<ListViewItem>().Select(i => Path.GetFileNameWithoutExtension(i.Text)).ToArray()); } }
        internal void TestHeaderClick(int column)
        {
            typeof(ListView).GetMethod("OnColumnClick", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(list, new object[] { new ColumnClickEventArgs(column) });
        }
    }

    internal static partial class IdeasTest
    {
        private static string Rows(Pane pane) { return pane.Current.TestRows == null ? "" : pane.Current.TestRows.TestShown; }

        private static void Pick(Pane pane, string start)
        {
            using (var menu = pane.BuildSortMenu())
                menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith(start)).PerformClick();
            Pump(300);
        }

        private static string Chosen(Pane pane)
        {
            using (var menu = pane.BuildSortMenu())
                return String.Join(" | ", menu.Items.OfType<ToolStripMenuItem>().Where(i => i.Checked).Select(i => i.Text).ToArray());
        }

        private static bool ShortTip(string tip) { var lines = (tip ?? "").Split('\n'); return lines.Length == 2 && lines.All(l => l.Length > 0 && l.Length <= 30); }

        private static void ShotControl(Control c, string name)
        {
            string dir = Path.Combine(work, "shots");
            Directory.CreateDirectory(dir);
            using (var bmp = new Bitmap(c.Width, c.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(c.Handle, dc, 2); g.ReleaseHdc(dc); }
                bmp.Save(Path.Combine(dir, name + ".png"));
            }
        }

        // 단추가 글을 다 담고, 칸 막대 안에 있고, 주소 줄이 남아 있는지
        private static string Layout(MainForm form, int panes)
        {
            var bad = new List<string>();
            for (int i = 0; i < panes; i++)
            {
                Button b = form.TestPane(i).SortButton;
                int text = TextRenderer.MeasureText(b.Text, b.Font).Width;
                Control rest = b.Parent.Controls.Cast<Control>().First(c => c.Dock == DockStyle.Fill && c.Visible);
                if (!b.Visible || b.Width < text || b.Right > b.Parent.Width || b.Left < 0 || rest.Width < 60 || rest.Bounds.IntersectsWith(b.Bounds))
                    bad.Add((i + 1) + "번 칸: 단추 " + b.Width + "px, 글 " + text + "px, 주소 줄 " + rest.Width + "px");
            }
            return String.Join(" / ", bad.ToArray());
        }

        private static void Sort()
        {
            string a = Path.Combine(work, "a"), b = Path.Combine(work, "b");
            Directory.CreateDirectory(a); Directory.CreateDirectory(b);
            // 이름 순: 가,나,다 · 날짜 순(옛것부터): 다,가,나 · 크기 순: 나,다,가
            foreach (var f in new[] { new object[] { "가", 3000, 2 }, new object[] { "나", 10, 3 }, new object[] { "다", 200, 1 } })
                foreach (string folder in new[] { a, b })
                {
                    string path = Path.Combine(folder, f[0] + ".txt");
                    File.WriteAllText(path, new string('x', (int)f[1]));
                    File.SetLastWriteTime(path, new DateTime(2025, 1, (int)f[2]));
                }
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "rememberFolderViews=0", "pane0=0\t" + a, "pane1=0\t" + b);

            using (var form = Open())
            {
                Pane one = form.TestPane(0), two = form.TestPane(1);
                WaitFor(() => Rows(one) == "가,나,다" && Rows(two) == "가,나,다", 5000);
                Check("두 칸에 정렬 단추가 보이고 지금 기준 '이름 ▲'", one.SortButton.Visible && two.SortButton.Visible && one.SortButton.Text == "이름 ▲" && two.SortButton.Text == "이름 ▲", one.SortButton.Text + " / " + two.SortButton.Text);
                string tip = form.Tip.GetToolTip(one.SortButton);
                Check("단추에 마우스 설명 2줄(30자 이내) · 화면 낭독 이름", ShortTip(tip) && one.SortButton.AccessibleName.StartsWith("정렬"), tip.Replace("\n", " ⏎ "));
                using (var menu = one.BuildSortMenu())
                {
                    var items = menu.Items.OfType<ToolStripMenuItem>().ToList();
                    var usable = items.Where(i => i.Enabled).ToList();
                    Check("메뉴: 이름·수정한 날짜·크기·종류 / 오름·내림 / 이 칸만·모든 칸",
                        String.Join("|", usable.Select(i => i.Text.Split(' ')[0]).ToArray()) == "이름|수정한|크기|종류|오름차순|내림차순|이|모든", String.Join("|", usable.Select(i => i.Text).ToArray()));
                    Check("고를 수 있는 항목마다 마우스 설명 2줄(30자 이내)", usable.All(i => ShortTip(i.ToolTipText)), String.Join(" / ", usable.Where(i => !ShortTip(i.ToolTipText)).Select(i => i.Text).ToArray()));
                    menu.Show(one.SortButton, new Point(0, one.SortButton.Height)); Pump(500);
                    ShotControl(menu, "sort_menu");
                    menu.Close(); Pump(200);
                }

                Pick(one, "수정한 날짜");
                Check("1번 칸만 날짜 순 · 2번 칸은 그대로", Rows(one) == "다,가,나" && Rows(two) == "가,나,다" && one.SortButton.Text == "날짜 ▲" && two.SortButton.Text == "이름 ▲", Rows(one) + " / " + Rows(two) + " · " + one.SortButton.Text);
                Pick(one, "내림차순");
                Check("내림차순 → 최근 것 먼저 · '날짜 ▼'", Rows(one) == "나,가,다" && one.SortButton.Text == "날짜 ▼" && Chosen(one).Contains("수정한 날짜") && Chosen(one).Contains("내림차순") && Chosen(one).Contains("이 칸만"), Rows(one) + " · " + Chosen(one));
                one.Current.TestRows.TestHeaderClick(0); Pump(300);
                Check("목록 제목을 눌러도 단추 글이 같이 바뀜", one.SortButton.Text == "이름 ▲" && Rows(one) == "가,나,다", one.SortButton.Text);
                Pick(one, "크기");
                Pick(two, "수정한 날짜"); Pick(two, "내림차순");
                Check("칸마다 따로: 1번 크기 순 · 2번 최근 순", Rows(one) == "나,다,가" && Rows(two) == "나,가,다", Rows(one) + " / " + Rows(two));
                Shot(form, "sort_two");
                form.Close(); Pump(500);
            }

            using (var form = Open())
            {
                Pane one = form.TestPane(0), two = form.TestPane(1);
                WaitFor(() => Rows(one) == "나,다,가" && Rows(two) == "나,가,다", 5000);
                Check("다시 켜도 칸별 정렬 유지(단추 글 포함)", Rows(one) == "나,다,가" && Rows(two) == "나,가,다" && one.SortButton.Text == "크기 ▲" && two.SortButton.Text == "날짜 ▼", one.SortButton.Text + " / " + two.SortButton.Text);
                Pick(two, "모든 칸 똑같이");
                Check("'모든 칸 똑같이' → 고른 칸 순서가 모든 칸에", Rows(one) == "나,가,다" && one.SortButton.Text == "날짜 ▼" && form.Tip.GetToolTip(one.SortButton).Contains("모든 칸"), Rows(one) + " · " + one.SortButton.Text);
                Pick(one, "이름");
                Check("그 상태에서 한 칸에서 바꾸면 둘 다 바뀜", one.SortButton.Text == "이름 ▼" && two.SortButton.Text == "이름 ▼" && Rows(two) == "다,나,가", one.SortButton.Text + " / " + two.SortButton.Text);
                form.Close(); Pump(500);
            }

            using (var form = Open())
            {
                Pane one = form.TestPane(0), two = form.TestPane(1);
                WaitFor(() => Rows(one) == "다,나,가", 5000);
                Check("다시 켜도 '모든 칸 똑같이' 유지", Rows(one) == "다,나,가" && Rows(two) == "다,나,가" && Chosen(one).Contains("모든 칸"), Rows(one) + " / " + Rows(two));
                Pick(one, "이 칸만");
                Check("'이 칸만' → 보던 칸은 그대로 · 다른 칸은 자기 순서로", one.SortButton.Text == "이름 ▼" && two.SortButton.Text == "날짜 ▼" && Chosen(one).Contains("이 칸만"), one.SortButton.Text + " / " + two.SortButton.Text);

                // 열을 숨겨도 기본 네 기준은 정렬됨
                int[] columns = FileColumns.Active;
                FileColumns.Active = new[] { 0 };
                one.Current.ApplyColumns(); Pick(one, "크기"); Pick(one, "오름차순");
                Check("'크기' 열을 숨겨도 크기로 정렬", Rows(one) == "나,다,가" && one.SortButton.Text == "크기 ▲", Rows(one) + " · " + one.SortButton.Text);
                FileColumns.Active = columns; one.Current.ApplyColumns(); Pump(300);

                one.ChangeLook(FolderLook.Windows); Pump(1500);
                using (var menu = one.BuildSortMenu())
                {
                    var items = menu.Items.OfType<ToolStripMenuItem>().ToList();
                    Check("Windows 기본 보기: 단추는 '정렬' · 안내 + '칸칸 목록 보기로 바꾸기'", one.SortButton.Text == "정렬" && items.Count == 2 && !items[0].Enabled && items[1].Text.Contains("칸칸 목록"), one.SortButton.Text + " · " + String.Join(" | ", items.Select(i => i.Text).ToArray()));
                }
                Pick(one, "칸칸 목록"); WaitFor(() => one.SortButton.Text == "크기 ▲", 3000);
                Check("바꾸기를 누르면 칸칸 목록 + 원래 정렬", one.Look == FolderLook.Details && one.SortButton.Text == "크기 ▲" && Rows(one) == "나,다,가", one.Look + " · " + one.SortButton.Text);
                form.Close(); Pump(500);
            }

            // 좁은 4칸과 글자 크기: 단추가 안 잘리고 주소 줄이 남는지
            foreach (string zoom in new[] { "보통", "크게", "아주 크게" })
            {
                Session("layout=4", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "uiZoom=" + zoom, "pane0=0\t" + a, "pane1=0\t" + b, "pane2=0\t" + a, "pane3=0\t" + b);
                using (var form = Open())
                {
                    Pump(800);
                    string bad = Layout(form, 4);
                    Check("4칸 · 글자 " + zoom + " · 창 1280×720: 단추 안 잘림 · 주소 줄 남음", bad == "", bad == "" ? "단추 " + form.TestPane(0).SortButton.Width + "px, DPI " + form.DeviceDpi : bad);
                    Shot(form, "sort_four_" + zoom.Replace(" ", ""));
                    form.Close(); Pump(300);
                }
            }
        }
    }
}
#endif
