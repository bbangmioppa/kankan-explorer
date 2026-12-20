// 시험 전용(part=dragmagnet): v1.9.9 — 끌어 놓기 자석 테두리 · 이름 바꾸기 캡슐 · 4칸 윗줄/창 단추 호버. 숨은 화면·가짜 폴더만 · 진짜 마우스·키보드 안 씀
#if KANKAN_TESTS
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed partial class FileRows
    {
        internal SkinFileList TestMagnetList { get { return (SkinFileList)list; } }
        internal void TestStartRename() { StartRename(); }
    }

    internal static partial class IdeasTest
    {
        private static void DragMagnetTest()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic;
            MainForm.FxIntroEnabled = false;
            string a = Path.Combine(work, "magnet_a"), src = Path.Combine(work, "magnet_src");
            foreach (string d in new[] { a, src }) { if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); }
            Directory.CreateDirectory(Path.Combine(a, "dest1"));
            Directory.CreateDirectory(Path.Combine(a, "dest2"));
            Directory.CreateDirectory(Path.Combine(a, "dest3"));
            for (int i = 1; i <= 5; i++) File.WriteAllBytes(Path.Combine(a, "파일" + i + ".txt"), new byte[100]);
            File.WriteAllBytes(Path.Combine(src, "외부.txt"), new byte[10]);
            Session("layout=1", "welcome=0", "dashboard=0", "pane0=0\t" + a);
            using (var form = Open())
            {
                Fx.TestAllow = true; Fx.Off = false; Motion.TestReduced = false; Fx.Recheck();
                var pane0 = form.TestPane(0);
                WaitFor(() => pane0.Current != null && pane0.Current.TestRows != null && pane0.Current.TestRows.TestShownRows >= 8, 8000);
                var rows = pane0.Current.TestRows; var list = rows.TestMagnetList;
                Check("(준비) 줄 8개(폴더 3 + 파일 5)", rows.TestShownRows == 8, "줄 " + rows.TestShownRows);
                ListViewItem d1 = null, d2 = null, plain = null;
                foreach (ListViewItem it in list.Items)
                {
                    string p = (string)it.Tag;
                    if (p.EndsWith("dest1")) d1 = it; else if (p.EndsWith("dest2")) d2 = it; else if (!Directory.Exists(p) && plain == null) plain = it;
                }
                Check("(준비) 폴더 줄 둘과 파일 줄이 잡힘", d1 != null && d2 != null && plain != null, "");

                const DragDropEffects all = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
                MethodInfo over = typeof(Control).GetMethod("OnDragOver", inner), leave = typeof(Control).GetMethod("OnDragLeave", inner);
                Func<ListViewItem, int> dragOver = item =>
                {
                    Rectangle r = item.Bounds; Point at = list.PointToScreen(new Point(r.Left + 40, r.Top + r.Height / 2));
                    var args = new DragEventArgs(new DataObject(DataFormats.FileDrop, new[] { Path.Combine(src, "외부.txt") }), 0, at.X, at.Y, all, DragDropEffects.None);
                    over.Invoke(list, new object[] { args });
                    return (int)args.Effect;
                };

                Check("끌기 전에는 자석 테두리가 없음", !list.MagnetShown && list.MagnetStarts == 0, "");
                Check("(준비) 효과를 켠 상태", Fx.Allowed, "");

                // 1) 처음 폴더 줄 위로: 바깥에서 끌려 들어와 붙음
                int effect = dragOver(d1);
                Check("폴더 줄 위로 끌면 놓을 수 있다고 나옴", effect != (int)DragDropEffects.None, "효과 " + effect);
                Rectangle f1 = list.RowFrame(d1.Index);
                Check("자석 테두리가 켜지고 날아오는 중", list.MagnetShown && list.MagnetFlying && list.MagnetStarts == 1, "켜짐 " + list.MagnetShown + " · 날아감 " + list.MagnetFlying + " · 시작 " + list.MagnetStarts);
                Pump(60);
                Rectangle early = list.MagnetRect;
                Check("도착 전에는 줄보다 크게 둘러싸 끌려 들어오는 중(투명→진하게)", (early.Width > f1.Width || early.Height > f1.Height) && list.MagnetAlpha < 1, "자리 " + early + " · 줄 " + f1 + " · 진하기 " + list.MagnetAlpha.ToString("0.00"));
                WaitFor(() => list.MagnetLands == 1, 2000);
                Check("0.2초쯤 뒤 줄에 딱 붙음(자리·진하기 100%)", list.MagnetLands == 1 && list.MagnetRect == f1 && list.MagnetAlpha == 1 && !list.MagnetFlying, "자리 " + list.MagnetRect + " · 줄 " + f1);

                // 2) 같은 줄 위에서 계속 움직여도 다시 시작하지 않음
                for (int i = 0; i < 5; i++) dragOver(d1);
                Check("같은 줄 위에서는 다시 날지 않음", list.MagnetStarts == 1, "시작 " + list.MagnetStarts);
                WaitFor(() => !FxRun.ClockOn, 2000);
                Check("붙은 뒤 움직임 시계 멈춤(CPU 0%)", !FxRun.ClockOn, "시계 " + FxRun.ClockOn);

                // 3) 옆 폴더 줄로: 미끄러져 감
                Rectangle f2 = list.RowFrame(d2.Index);
                dragOver(d2);
                Check("옆 폴더 줄로 가면 다시 날기 시작", list.MagnetStarts == 2 && list.MagnetFlying, "시작 " + list.MagnetStarts);
                Pump(70);
                Rectangle mid = list.MagnetRect;
                int lo = Math.Min(f1.Top, f2.Top), hi = Math.Max(f1.Top, f2.Top);
                Check("가는 도중 테두리가 두 줄 사이 어딘가에 있음", f1.Top != f2.Top && mid.Top >= lo && mid.Top <= hi && mid != f1 && mid != f2, "중간 " + mid + " · " + f1 + " → " + f2);
                WaitFor(() => list.MagnetLands == 2, 2000);
                Check("옆 줄에 딱 붙음", list.MagnetRect == f2 && list.MagnetAlpha == 1, "자리 " + list.MagnetRect + " · 줄 " + f2);
                Pump(250);

                // 4) 그림으로 확인: 목록 그림 위에 테두리를 겹쳐 그려 색이 실제로 칠해졌는지
                using (var plainShot = new Bitmap(list.Width, list.Height))
                using (var shot = new Bitmap(list.Width, list.Height))
                {
                    list.DrawToBitmap(plainShot, new Rectangle(0, 0, list.Width, list.Height));
                    list.DrawToBitmap(shot, new Rectangle(0, 0, list.Width, list.Height));
                    using (Graphics g = Graphics.FromImage(shot)) list.PaintOverlays(g);
                    Point edge = new Point(f2.Left + f2.Width / 2, f2.Top + 2);
                    Color before = plainShot.GetPixel(edge.X, edge.Y), after = shot.GetPixel(edge.X, edge.Y);
                    int diff = Math.Abs(before.R - after.R) + Math.Abs(before.G - after.G) + Math.Abs(before.B - after.B);
                    Check("테두리 자리 색이 눈에 띄게 달라짐(색 차이 30 이상)", diff >= 30, "차이 " + diff + " · 전 " + before + " · 후 " + after);
                    Point far = new Point(f2.Left + f2.Width / 2, Math.Min(list.Height - 3, f2.Bottom + 60));
                    Color o1 = plainShot.GetPixel(far.X, far.Y), o2 = shot.GetPixel(far.X, far.Y);
                    Check("테두리에서 먼 곳은 그대로", o1.ToArgb() == o2.ToArgb(), o1 + " / " + o2);
                    string dir = Path.Combine(work, "shots"); Directory.CreateDirectory(dir);
                    shot.Save(Path.Combine(dir, "v1.9.9-자석-테두리.png"));
                }
                // 어두운·화려한 스킨에서도 그림으로 남김(눈으로 확인용)
                SkinPalette keep = ExplorerTheme.Palette;
                foreach (int skin in new[] { 5, 3, 14 })
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = skin });
                    list.Invalidate(); Pump(60);
                    using (var shot = new Bitmap(list.Width, list.Height))
                    {
                        list.DrawToBitmap(shot, new Rectangle(0, 0, list.Width, list.Height));
                        using (Graphics g = Graphics.FromImage(shot)) list.PaintOverlays(g);
                        shot.Save(Path.Combine(work, "shots", "v1.9.9-자석-스킨" + skin + ".png"));
                    }
                }
                ExplorerTheme.Palette = keep; list.Invalidate(); Pump(60);

                // 5) 파일 줄 위(= 이 칸 전체에 놓기) · 끌기 나감 · 놓기 → 꺼짐
                dragOver(plain);
                Check("폴더가 아닌 줄 위에서는 자석 테두리가 꺼짐(칸 전체 테두리가 대신 나옴)", !list.MagnetShown, "");
                dragOver(d1); WaitFor(() => list.MagnetLands >= 3, 2000);
                Check("다시 폴더 줄 위로 가면 다시 켜짐", list.MagnetShown, "");
                leave.Invoke(list, new object[] { EventArgs.Empty });
                Check("끌기가 칸 밖으로 나가면 꺼짐", !list.MagnetShown, "");
                WaitFor(() => !FxRun.ClockOn, 2000);
                Check("꺼진 뒤 움직임 시계 멈춤", !FxRun.ClockOn, "");

                // 6) 움직임 효과를 끄면 바로 붙어서 나타남
                Fx.TestAllow = false;
                int starts = list.MagnetStarts, lands = list.MagnetLands;
                dragOver(d2);
                Check("움직임 효과 끔: 날지 않고 바로 줄에 붙음", list.MagnetShown && !list.MagnetFlying && list.MagnetRect == list.RowFrame(d2.Index) && list.MagnetStarts == starts + 1 && list.MagnetLands == lands + 1, "자리 " + list.MagnetRect);
                leave.Invoke(list, new object[] { EventArgs.Empty });
                Fx.TestAllow = true;

                // 7) 모든 스킨에서 테두리가 바탕과 구분됨(색 대비 3:1 이상)
                SkinPalette saved = ExplorerTheme.Palette;
                var weak = new System.Collections.Generic.List<string>();
                for (int i = 0; i < SkinSettings.Presets.Length; i++)
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = i });
                    Color ring = TodayColors.Ensure(ExplorerTheme.Accent(0), ExplorerTheme.Field, 3.0);
                    if (ExplorerTheme.Contrast(ring, ExplorerTheme.Field) < 3.0) weak.Add(SkinSettings.Presets[i]);
                }
                ExplorerTheme.Palette = saved;
                Check("스킨 " + SkinSettings.Presets.Length + "개 모두 자석·캡슐 테두리 색이 바탕과 3:1 이상", weak.Count == 0, String.Join(", ", weak.ToArray()));

                // ── 이름 바꾸기 캡슐 ──
                list.SelectedItems.Clear(); plain.Selected = true; plain.Focused = true; Pump(100);
                Check("(준비) 이름 바꾸기 전에는 캡슐 없음", !list.CapsuleShown && list.CapsuleStarts == 0, "");
                rows.TestStartRename();
                WaitFor(() => list.CapsuleShown, 3000);
                Check("F2: 이름 칸이 열리면 캡슐이 나타남", list.CapsuleShown && list.CapsuleStarts == 1, "켜짐 " + list.CapsuleShown);
                Rectangle edit = list.CapsuleEditRect;
                Check("캡슐이 감쌀 이름 칸 자리가 잡힘", edit.Width > 20 && edit.Height > 8, edit.ToString());
                WaitFor(() => list.CapsuleT >= 1, 2000);
                Check("0.17초쯤 뒤 캡슐이 다 나타남(100%)", list.CapsuleT >= 1, "진행 " + list.CapsuleT.ToString("0.00"));
                using (var plainShot = new Bitmap(list.Width, list.Height))
                using (var shot = new Bitmap(list.Width, list.Height))
                {
                    list.DrawToBitmap(plainShot, new Rectangle(0, 0, list.Width, list.Height));
                    list.DrawToBitmap(shot, new Rectangle(0, 0, list.Width, list.Height));
                    using (Graphics g = Graphics.FromImage(shot)) list.PaintOverlays(g);
                    Point topEdge = new Point(edit.Left + edit.Width / 2, edit.Top - 4), inside = new Point(edit.Left + edit.Width / 2, edit.Top + edit.Height / 2);
                    Color b4 = plainShot.GetPixel(topEdge.X, topEdge.Y), af = shot.GetPixel(topEdge.X, topEdge.Y);
                    int diff = Math.Abs(b4.R - af.R) + Math.Abs(b4.G - af.G) + Math.Abs(b4.B - af.B);
                    Check("캡슐 테두리 자리 색이 눈에 띄게 달라짐(색 차이 30 이상)", diff >= 30, "차이 " + diff + " · 전 " + b4 + " · 후 " + af);
                    Color in1 = plainShot.GetPixel(inside.X, inside.Y), in2 = shot.GetPixel(inside.X, inside.Y);
                    Check("글이 쓰이는 칸 안은 건드리지 않음(글이 가려지지 않음)", in1.ToArgb() == in2.ToArgb(), in1 + " / " + in2);
                    string dir = Path.Combine(work, "shots"); Directory.CreateDirectory(dir);
                    shot.Save(Path.Combine(dir, "v1.9.9-이름-캡슐.png"));
                }
                SendMessage(list.Handle, 0x10B3, IntPtr.Zero, IntPtr.Zero); Pump(200);   // LVM_CANCELEDITLABEL = Esc 와 같음
                Check("이름 바꾸기를 마치면(Esc) 캡슐이 사라짐", !list.CapsuleShown, "");
                WaitFor(() => !FxRun.ClockOn, 2000);
                Check("사라진 뒤 움직임 시계 멈춤", !FxRun.ClockOn, "");

                // ── 버튼 호버(4칸 윗줄 · 창 단추) ──
                var hoverButtons = FindHoverButtons(form);
                Check("4칸 윗줄의 서랍·미리보기·1/2/4칸 단추가 호버 효과 단추임(HoverToolButton 6개 이상)", hoverButtons >= 6, "개수 " + hoverButtons);
                using (var basket = new FileBasket())
                {
                    int rounded = CountRounded(basket);
                    Check("파일 바구니의 [모두 복사]·[목록에서 빼기]·[목록 비우기]가 호버 효과가 있는 둥근 단추(3개)", rounded == 3, "개수 " + rounded);
                }
                Shot(form, "v1.9.9-전체-화면");
            }
        }

        private static int CountRounded(Control parent)
        {
            int n = parent is RoundedButton ? 1 : 0;
            foreach (Control child in parent.Controls) n += CountRounded(child);
            return n;
        }

        private static int FindHoverButtons(Control parent)
        {
            int n = 0;
            var strip = parent as ToolStrip;
            if (strip != null) n += strip.Items.OfType<HoverToolButton>().Count();
            foreach (Control child in parent.Controls) n += FindHoverButtons(child);
            return n;
        }
    }
}
#endif
