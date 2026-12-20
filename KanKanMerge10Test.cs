#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed partial class PreviewPanel
    {
        internal static string TestParagraphs(byte[] xml) { var sb = new StringBuilder(); AppendParagraphText(xml, sb); return sb.ToString(); }
        internal static string TestPreviewBody(string path) { PreviewData d = ReadPreview(path, false, null); return d == null ? null : d.Body; }
        internal static bool TestPreviewHex(string path) { PreviewData d = ReadPreview(path, false, null); return d != null && d.Hex; }
    }

    // 자연 정렬 및 미리보기 통합 기능 시험 (KANKAN_TEST_IDEAS=폴더 · KANKAN_TEST_IDEAS_PART=merge10)
    internal static partial class IdeasTest
    {
        private static void Merge10Test()
        {
            // 1) 이름순 숫자 크기대로
            var names = new List<string> { "10", "2", "1-1", "3-4", "1-2", "0", "00", "0-1", "11월", "8월" };
            names.Sort(NaturalNameComparer.Instance);
            string got = String.Join(",", names.ToArray());
            Check("이름순(숫자 크기대로): 0,0-1,00,1-1,1-2,2,3-4,8월,10,11월", got == "0,0-1,00,1-1,1-2,2,3-4,8월,10,11월", got);
            Merge10.NaturalSort = false;
            Check("설정 끔이면 원래 글자 비교(10이 2 앞)", Merge10.Names.Compare("10", "2") < 0, Merge10.Names.Compare("10", "2").ToString());
            Merge10.NaturalSort = true;
            Check("설정 켬이면 2가 10 앞", Merge10.Names.Compare("2", "10") < 0, "");
            Merge10.NaturalSort = false;

            // 2) 한글(hwp) 표 줄 정리
            string hwp = Merge10.HwpRows("<가><나>\r\n본문  글\r\n<  ><  >\r\n<다\r\n라>");
            Check("hwp 표 줄: '가 │ 나' · 빈 칸 줄 삭제 · 칸 안 줄바꿈 이어 붙임", hwp == "가 │ 나\r\n본문  글\r\n다 라", hwp.Replace("\r\n", "⏎"));
            string titles = Merge10.HwpRows("<표 1> 개요\r\n첫 줄\r\n<첨부 서류\r\n둘째 줄\r\n<가><나>\r\n<다><라");
            Check("hwp 제목 줄 '<표 1> …'은 그대로(뒤 본문과 안 뭉침) · 잘린 표 줄은 정리", titles == "<표 1> 개요\r\n첫 줄\r\n<첨부 서류\r\n둘째 줄\r\n가 │ 나\r\n다 │ 라", titles.Replace("\r\n", "⏎"));

            // 3) docx·pptx·hwpx 문단·표
            string w = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";
            string docXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document " + w + "><w:body>" +
                "<w:p><w:r><w:t>목</w:t></w:r><w:r><w:t>차</w:t></w:r></w:p>" +
                "<w:tbl><w:tr><w:tc><w:p><w:r><w:t>이름</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>값</w:t></w:r></w:p></w:tc></w:tr>" +
                "<w:tr><w:tc><w:p><w:r><w:t>글상자 한 칸</w:t></w:r></w:p></w:tc></w:tr></w:tbl>" +
                "<w:p><w:r><w:t xml:space=\"preserve\">끝 </w:t></w:r><w:r><w:tab/><w:t>줄</w:t></w:r></w:p></w:body></w:document>";
            string para = PreviewPanel.TestParagraphs(Encoding.UTF8.GetBytes(docXml));
            Check("docx 문단·표: 목차 / 이름 │ 값 / 글상자 한 칸 / 끝  줄", para == "목차\r\n이름 │ 값\r\n글상자 한 칸\r\n끝  줄\r\n", para.Replace("\r\n", "⏎"));

            string docx = Path.Combine(work, "문단.docx");
            using (var file = new FileStream(docx, FileMode.Create))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                using (var s = new StreamWriter(zip.CreateEntry("[Content_Types].xml").Open(), new UTF8Encoding(false))) s.Write("<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
                using (var s = new StreamWriter(zip.CreateEntry("word/document.xml").Open(), new UTF8Encoding(false))) s.Write(docXml);
            }
            string body = PreviewPanel.TestPreviewBody(docx) ?? "";
            Check("미리보기(docx 파일): '목차'가 한 줄 · 표는 '이름 │ 값'", body.Contains("목차") && body.Contains("이름 │ 값") && !body.Contains("목\r\n차"), body.Replace("\r\n", "⏎"));

            // 4) 16진수 대신 '미리보기 없음'
            string db = Path.Combine(work, "자료.db");
            File.WriteAllBytes(db, new byte[] { 0, 1, 2, 3, 0xFF, 0xFE, 0, 0, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 });
            Merge10.NoPreviewHex = false;
            Check("설정 끔: .db는 원래처럼 16진수", PreviewPanel.TestPreviewHex(db) && !Merge10.HideHex(".db"), "");
            Merge10.NoPreviewHex = true;
            string hidden = PreviewPanel.TestPreviewBody(db) ?? "";
            Check("설정 켬: .db는 '미리보기 없음'(16진수 숨김)", !PreviewPanel.TestPreviewHex(db) && hidden.Length > 0 && hidden.Length < 300 && !hidden.Contains("00 01 02 03"), hidden.Split('\n')[0]);
            Check("설정 켬이어도 .txt는 숨기지 않음", !Merge10.HideHex(".txt"), "");
            Merge10.NoPreviewExts = "db, XYZ ;.abc";
            Check("확장자 목록 고치기: 'db, XYZ ;.abc' → .db .xyz .abc", Merge10.NoPreviewExts == ".db .xyz .abc" && Merge10.HideHex(".xyz") && !Merge10.HideHex(".lnk"), Merge10.NoPreviewExts);
            Merge10.NoPreviewExts = null;
            Check("빈 목록이면 기본 목록(27개)", Merge10.NoPreviewExts == Merge10.DefaultNoPreview, Merge10.NoPreviewExts.Split(' ').Length + "개");
            Merge10.NoPreviewHex = false;

            // 5) 바로 가기(.lnk) → 대상
            string target = Path.Combine(work, "대상 문서.txt");
            File.WriteAllText(target, "바로 가기 대상", Encoding.UTF8);
            string link = Path.Combine(work, "대상 바로 가기.lnk");
            MakeLink(link, target);
            string[] resolved = Merge10.ResolveLinks(new[] { link }, null);
            Check("바로 가기 미리보기는 대상 파일로", resolved.Length == 1 && String.Equals(resolved[0], target, StringComparison.OrdinalIgnoreCase), resolved[0]);
            string gone = Path.Combine(work, "없어진 파일.txt");
            File.WriteAllText(gone, "x");
            string brokenLink = Path.Combine(work, "끊긴 바로 가기.lnk");
            MakeLink(brokenLink, gone);
            File.Delete(gone);
            string[] broken = Merge10.ResolveLinks(new[] { brokenLink }, null);
            Check("끊긴 바로 가기(본창)는 그대로 둠", broken[0] == brokenLink, broken[0]);
            string brokenLink2 = Path.Combine(work, "끊긴 바로 가기2.lnk");
            File.WriteAllText(gone, "x"); MakeLink(brokenLink2, gone); File.Delete(gone);
            string[] same = Merge10.ResolveLinks(new[] { brokenLink2 }, n => n == "없어진 파일.txt" ? target : null);
            Check("끊긴 바로 가기(검색 창)는 같은 이름 결과로", same[0] == target, same[0]);
            Check("여러 개를 골랐으면 그대로", Merge10.ResolveLinks(new[] { link, target }, null).Length == 2, "");
            Check("검색 미리보기 폭: 120→300 · 131→131", SearchWindow.FixNarrowPreview(120) == 300 && SearchWindow.FixNarrowPreview(131) == 131, "");

            // 6) 화면: 이름순 · 탭 두 번 누르기 · ↻ 단추 · 설정 저장
            string a = Path.Combine(work, "nat"), b2 = Path.Combine(work, "nat2");
            Directory.CreateDirectory(a); Directory.CreateDirectory(b2);
            foreach (string n in new[] { "1", "2", "10" }) { File.WriteAllText(Path.Combine(a, n + ".txt"), "x"); File.WriteAllText(Path.Combine(b2, n + ".txt"), "x"); }
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "rememberFolderViews=0", "naturalSort=1", "pane0=0\t" + a, "pane1=0\t" + b2);
            using (var form = Open())
            {
                Pane one = form.TestPane(0), two = form.TestPane(1);
                bool natural = WaitFor(() => Rows(one) == "1,2,10", 5000);
                Check("설정 naturalSort=1: 목록이 1, 2, 10", natural && Merge10.NaturalSort, Rows(one));
                Merge10.NaturalSort = false;
                typeof(MainForm).GetMethod("ResortForNaturalSort", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
                bool plain = WaitFor(() => Rows(one) == "1,10,2", 5000);
                Check("설정 끄면 바로 원래 순서(1, 10, 2)", plain, Rows(one));

                MethodInfo dbl = typeof(Pane).GetMethod("TabDoubleClicked", BindingFlags.Instance | BindingFlags.NonPublic);
                int before = one.Tabs.TabCount;
                Merge10.TabDoubleClick = 0;
                dbl.Invoke(one, new object[] { 0, Point.Empty }); Pump(600);
                Check("탭 두 번 누르기 기본(0): 같은 폴더로 새 탭", one.Tabs.TabCount == before + 1, before + "→" + one.Tabs.TabCount);
                Merge10.TabDoubleClick = 1;
                one.SetTabPinned(0, true);
                int pinnedCount = one.Tabs.TabCount;
                dbl.Invoke(one, new object[] { 0, Point.Empty }); Pump(300);
                Check("닫기(1): 고정 탭은 안 닫힘", one.Tabs.TabCount == pinnedCount, pinnedCount + "→" + one.Tabs.TabCount);
                one.SetTabPinned(0, false);
                dbl.Invoke(one, new object[] { one.Tabs.TabCount - 1, Point.Empty }); Pump(300);
                Check("닫기(1): 두 번 누른 탭이 닫힘", one.Tabs.TabCount == pinnedCount - 1, pinnedCount + "→" + one.Tabs.TabCount);
                dbl.Invoke(one, new object[] { 0, Point.Empty }); Pump(300);
                Check("닫기(1): 마지막 탭은 안 닫힘", one.Tabs.TabCount == 1, one.Tabs.TabCount.ToString());
                Merge10.TabDoubleClick = 0;

                FieldInfo rf = typeof(Pane).GetField("refreshButton", BindingFlags.Instance | BindingFlags.NonPublic);
                var refresh = (Button)rf.GetValue(one);
                Check("↻ 단추 기본은 숨김", refresh != null && !refresh.Visible, "");
                form.Width = 1900; Pump(500);   // 칸이 560px 넘게
                Merge10.RefreshButton = true;
                typeof(MainForm).GetMethod("FitRefreshButtons", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null); Pump(300);
                var up = refresh.Parent.Controls.OfType<Button>().FirstOrDefault(x => x.AccessibleName != null && x.AccessibleName.Contains("Alt+↑"));
                Check("↻ 켜면 넓은 칸(" + one.Width + "px)에 보이고 ↑ 오른쪽", refresh.Visible && up != null && refresh.Left > up.Left, "↻=" + refresh.Left + " ↑=" + (up == null ? -1 : up.Left) + " · 막대 " + refresh.Parent.Width);
                Shot(form, "merge10_refresh");
                form.Width = 900; Pump(500);
                Check("좁은 칸(560px 미만)에선 ↻ 숨김", one.Width >= 560 || !refresh.Visible, "칸 " + one.Width + "px · 보임=" + refresh.Visible);
                form.Width = 1280; Pump(300);
                File.WriteAllText(Path.Combine(a, "새 파일.txt"), "x");
                refresh.PerformClick();
                Check("↻ 누르면 목록 새로 고침", WaitFor(() => Rows(one).Contains("새 파일"), 5000), Rows(one));

                Merge10.TabDoubleClick = 2; Merge10.NoPreviewHex = true;
                typeof(MainForm).GetMethod("SaveSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
                string saved = File.ReadAllText(Path.Combine(Store.Dir, "session.txt"));
                Check("설정 저장: naturalSort·tabDoubleClick·refreshButton·noPreviewHex·noPreviewExts",
                    saved.Contains("naturalSort=0") && saved.Contains("tabDoubleClick=2") && saved.Contains("refreshButton=1") && saved.Contains("noPreviewHex=1") && saved.Contains("noPreviewExts=.lnk"), "");
                Merge10.TabDoubleClick = 0; Merge10.NoPreviewHex = false; Merge10.RefreshButton = false;
                form.Close(); Pump(500);
            }
            // 처음 켜는 사람(설정에 새 키 없음)은 모두 이전 동작
            Session("layout=2", "welcome=0", "preview=0", "dashboard=0", "browserFolderCatch=0", "pane0=0\t" + a, "pane1=0\t" + b2);
            Merge10.NaturalSort = true; Merge10.TabDoubleClick = 1; Merge10.RefreshButton = true; Merge10.NoPreviewHex = true;
            using (var form = Open())
            {
                Check("새 키가 없으면 기본값 = 이전 동작(모두 끔 · 탭 두 번=새 탭)", !Merge10.NaturalSort && Merge10.TabDoubleClick == 0 && !Merge10.RefreshButton && !Merge10.NoPreviewHex, "");
                form.Close(); Pump(500);
            }
        }
    }
}
#endif
