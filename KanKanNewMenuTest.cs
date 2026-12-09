#if KANKAN_TESTS
// 12/8 '새로 만들기' 시험. KANKAN_TEST_IDEAS_PART=newmenu
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr NewMenuSend(IntPtr window, int message, IntPtr w, IntPtr l);

        private static void NewMenu()
        {
            string made = Path.Combine(work, "만들기"), folder = Path.Combine(work, "목록");
            Directory.CreateDirectory(made); Directory.CreateDirectory(folder);
            var scan = Stopwatch.StartNew();
            List<NewType> types = NewTypes.All();
            Note("등록 형식 읽기 " + scan.ElapsedMilliseconds + "ms(뒤에서) · " + types.Count + "개: " + String.Join(", ", types.Select(t => t.Extension + " " + t.Label + (t.Template != null ? "[틀]" : t.Data != null ? "[내용 " + t.Data.Length + "B]" : "[0B]"))));
            Note("뺀 것: " + String.Join(", ", NewTypes.Left.ToArray()));
            Check("텍스트 문서가 맨 위 · 바로 가기·라이브러리·mdb(실행형)는 형식 목록에 없음", types[0].Extension == ".txt" && !types.Any(t => t.Extension == ".lnk" || t.Extension == ".library-ms" || t.Extension == ".mdb"), "");
            var broken = new List<string>();
            foreach (NewType type in types)
            {
                try
                {
                    string first = NewTypes.Create(made, type);
                    long size = new FileInfo(first).Length;
                    long want = type.Template != null ? new FileInfo(type.Template).Length : type.Data != null ? type.Data.Length : 0;
                    if (size != want) broken.Add(type.Extension + " 크기 " + size + "≠" + want);
                    string how = "크기만";
                    if (new[] { ".docx", ".xlsx", ".pptx", ".zip" }.Contains(type.Extension))
                    {
                        using (var zip = new ZipArchive(File.OpenRead(first), ZipArchiveMode.Read))
                        {
                            foreach (var entry in zip.Entries) using (var s = entry.Open()) s.CopyTo(Stream.Null);
                            if (type.Extension != ".zip" && zip.GetEntry("[Content_Types].xml") == null) broken.Add(type.Extension + " 문서 구조 없음");
                            how = "압축 구조 열림 · 항목 " + zip.Entries.Count;
                        }
                    }
                    File.AppendAllText(first, "");
                    DateTime stamp = File.GetLastWriteTimeUtc(first);
                    string second = NewTypes.Create(made, type);
                    if (!second.EndsWith(" (2)" + type.Extension) || new FileInfo(first).Length != want || File.GetLastWriteTimeUtc(first) != stamp) broken.Add(type.Extension + " 같은 이름 처리: " + Path.GetFileName(second));
                    Note("  " + Path.GetFileName(first) + " · " + size + "B · " + how);
                }
                catch (Exception ex) { broken.Add(type.Extension + " " + ex.Message); }
            }
            Check("형식마다 만들기: 틀 그대로 · 문서 구조 열림 · 같은 이름은 (2), 먼저 것 안 건드림", broken.Count == 0, String.Join(" / ", broken.ToArray()));

            File.WriteAllText(Path.Combine(folder, "원래 있던.txt"), "x");
            Session("layout=1", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + folder);
            var realAsk = FileRows.AskLinkTarget;
            using (var form = Open())
            {
                var rows = form.TestPane(0).Current.TestRows;
                var list = (ListView)typeof(FileRows).GetField("list", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(rows);
                WaitFor(() => list.Items.Count == 1, 8000);
                ContextMenuStrip menu = rows.TestMenu;
                list.SelectedItems.Clear();
                var t = Stopwatch.StartNew();
                menu.Show(new Point(40, 40));
                long openMs = t.ElapsedMilliseconds;
                Pump(150);
                var create = (ToolStripMenuItem)menu.Items.Cast<ToolStripItem>().First(i => i.Name == "새로 만들기");
                t.Restart(); create.ShowDropDown(); long firstMs = t.ElapsedMilliseconds;
                Pump(300);
                var items = create.DropDownItems.Cast<ToolStripItem>().Where(i => !(i is ToolStripSeparator)).ToList();
                Check("새로 만들기: 폴더 · 바로 가기 · 오늘 날짜 폴더 · 등록 형식", items[0].Text == "폴더" && items[1].Text.StartsWith("바로 가기") && items.Count >= 3 + types.Count, String.Join(" / ", items.Select(i => i.Text)));
                Check("항목마다 아이콘과 마우스 올림 설명", items.All(i => i.Image != null && !String.IsNullOrEmpty(i.ToolTipText)), String.Join(", ", items.Where(i => i.Image == null || String.IsNullOrEmpty(i.ToolTipText)).Select(i => i.Text)));
                Shot(create.DropDown, "new_menu");
                Shot(menu, "new_menu_parent");
                create.HideDropDown(); menu.Close();
                t.Restart(); menu.Show(new Point(40, 40)); long againMs = t.ElapsedMilliseconds;
                t.Restart(); create.ShowDropDown(); long secondMs = t.ElapsedMilliseconds;
                create.HideDropDown(); menu.Close();
                Note("메뉴 열기 " + openMs + "ms → 다시 " + againMs + "ms · '새로 만들기' 펼치기 처음 " + firstMs + "ms, 다음 " + secondMs + "ms");

                Func<bool> editing = () => NewMenuSend(list.Handle, 0x1018, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero;   // LVM_GETEDITCONTROL
                Func<string, string, bool> make = (item, expected) =>
                {
                    menu.Show(new Point(40, 40)); Pump(50); create.ShowDropDown(); Pump(50);
                    create.DropDownItems.Cast<ToolStripItem>().First(i => i.Text.StartsWith(item)).PerformClick();
                    create.HideDropDown(); menu.Close();
                    bool started = WaitFor(() => editing() && list.SelectedItems.Count == 1 && Path.GetFileName((string)list.SelectedItems[0].Tag) == expected, 5000);
                    Pump(1500);   // 폴더 감시로 다시 읽어도 이름 칸이 남아 있어야 함
                    bool stays = editing();
                    Note("  " + item + " → " + (list.SelectedItems.Count == 1 ? Path.GetFileName((string)list.SelectedItems[0].Tag) : "(고른 것 없음)") + " · 이름 칸 " + started + "/" + stays);
                    NewMenuSend(list.Handle, 0x10B3, IntPtr.Zero, IntPtr.Zero);   // LVM_CANCELEDITLABEL
                    Pump(300);
                    return started && stays;
                };
                Check("텍스트 문서: 만들고 바로 이름 바꾸기 상태", make("텍스트 문서", "새 텍스트 문서.txt"), "");
                Check("텍스트 문서 한 번 더: (2)로 만들고 이름 바꾸기", make("텍스트 문서", "새 텍스트 문서 (2).txt"), "");
                Check("폴더: '새 폴더' 만들고 이름 바꾸기", make("폴더", "새 폴더") && Directory.Exists(Path.Combine(folder, "새 폴더")), "");
                FileRows.AskLinkTarget = o => "\"" + Path.Combine(folder, "원래 있던.txt") + "\"";
                Check("바로 가기: 경로를 넣으면 .lnk 만들고 이름 바꾸기", make("바로 가기", "원래 있던.txt - 바로 가기.lnk"), "");
                FileRows.AskLinkTarget = realAsk;
                form.Close();
            }
        }
    }
}
#endif
