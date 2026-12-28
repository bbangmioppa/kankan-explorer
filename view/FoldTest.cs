using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KanKanView
{
    // 이전 판 접기 67줄 시험표(설계서 2-3). 버리는 폴더에만 만든다.
    static class FoldTest
    {
        static readonly string[] Rows = {
        "1|보고서.hwp,보고서_수정.hwp,보고서_최종.hwp|보고서.hwp,보고서_수정.hwp",
        "2|보고서_v1.hwp,보고서_v2.hwp|보고서_v1.hwp",
        "3|보고서.hwp,보고서(2).hwp|",
        "4|보고서(1).hwp,보고서(2).hwp|",
        "5|보고서.hwp,보고서 - 복사본.hwp,보고서 - 복사본 (2).hwp|보고서 - 복사본.hwp,보고서 - 복사본 (2).hwp",
        "6|보고서_최종.hwp,보고서_최종 (2).hwp|보고서_최종.hwp",
        "7|보고서.hwp,보고서 (최종).hwp|보고서.hwp",
        "8|보고서_최종.hwp,보고서_최종2.hwp,보고서_진짜최종.hwp|보고서_최종.hwp,보고서_최종2.hwp",
        "9|내역_OO사업.xlsx,내역_oo사업_최종.xlsx|내역_OO사업.xlsx",
        "10|OO사업.hwp,OO사업부.hwp|",
        "11|공사_1차.hwp,공사_2차.hwp|",
        "12|공사_1차.hwp,공사_1차_수정.hwp,공사_2차.hwp|공사_1차.hwp",
        "13|제1호.hwp,제2호.hwp|",
        "14|붙임.hwp,붙임(1).hwp,붙임(2).hwp|",
        "15|회의록.hwp,회의록(1).hwp,회의록(2).hwp,회의록(3).hwp,회의록(4).hwp,회의록(5).hwp|",
        "16|IMG_0001.jpg,IMG_0002.jpg|",
        "17|사진(1).jpg,사진(2).jpg|",
        "18|일일보고_20261201.hwp,일일보고_20261202.hwp|",
        "19|보고서_20261201.hwp,보고서_20261201_최종.hwp|보고서_20261201.hwp",
        "20|견적서_A업체.xlsx,견적서_B업체.xlsx|",
        "21|견적서_A업체.xlsx,견적서_A업체_수정.xlsx,견적서_B업체.xlsx|견적서_A업체.xlsx",
        "22|설계서(전기).hwp,설계서(통신).hwp|",
        "23|설계서(전기).hwp,설계서(전기)_수정.hwp|설계서(전기).hwp",
        "24|최종.hwp,수정.hwp|",
        "25|최종.hwp,최종_수정.hwp|",
        "26|보고서.hwp,보고서_최종.pdf|",
        "27|보고서.hwp,보고서_수정.hwpx|",
        "28|@자료,@자료_최종|",
        "29|보고서.lnk,보고서_최종.lnk|",
        "30|~$보고서.docx,보고서.docx|",
        "31|보고서.bak,보고서_수정.bak|",
        "32|도면_1.dwg,도면_2.dwg|",
        "33|도면_rev1.dwg,도면_rev2.dwg|도면_rev1.dwg",
        "34|보고서.hwp,보고서_초안.hwp|",
        "35|보고서_v2024.hwp,보고서_v2025.hwp|",
        "36|보고서.hwp,보고서최종.hwp|",
        "37|최종보고서.hwp,중간보고서.hwp|",
        "38|새 텍스트 문서.txt,새 텍스트 문서 (2).txt|",
        "39|문서1.hwp,문서1(1).hwp|",
        "40|document.pdf,document(4).pdf|",
        "41|보고서_수정.hwp,보고서_최종.hwp|보고서_수정.hwp",
        "42|회의록.hwp,회의록(1).hwp,회의록(2).hwp|",
        "43|월간보고.hwp,월간보고(11).hwp,월간보고(12).hwp|",
        "44|견적서.pdf,견적서(1).pdf|",
        "45|평면도.dwg,평면도(1).dwg|",
        "46|붙임1.hwp,붙임1(1).hwp|",
        "47|회의록.hwp,회의록(1)_수정.hwp|",
        "48|자재 공급 확인서.pdf,자재 공급 확인서 (2).pdf|",
        "49|월간보고_11월.xlsx,월간보고_11월 - 복사본.xlsx|",
        "50|점검표 - 복사본.xlsx,점검표 - 복사본 (2).xlsx|",
        "51|단가표_v24.xlsx,단가표_v25.xlsx|",
        "52|예산서_최종25.xlsx,예산서_최종26.xlsx|",
        "53|평면도_V1.dwg,평면도_V2.dwg|평면도_V1.dwg",
        "54|문서1_수정.hwp,문서1_최종.hwp|",
        "55|20261201.hwp,20261201_수정.hwp|20261201.hwp",
        "56|20261201.hwp,20261201(1).hwp|",
        "57|최종2.hwp,최종2_수정.hwp|",
        "58|rev1.dwg,rev1_수정.dwg|",
        "59|세금계산서.pdf,세금계산서_수정.pdf|",
        "60|보고서_v1.9.hwp,보고서_v1.10.hwp|보고서_v1.9.hwp",
        "61|보고서_수정9.hwp,보고서_수정10.hwp|보고서_수정9.hwp",
        "62|도면_rev.1.dwg,도면_rev.2.dwg|도면_rev.1.dwg",
        "63|보고서_진짜최종.hwp,보고서_최종.hwp|",
        "64|보고서_최종_수정.hwp,보고서_최종.hwp|",
        "65|보고서_v3.hwp,보고서.hwp|",
        "66|보고서_수정3_최종.hwp,보고서_수정2_최종.hwp|",
        "67|보고서_최종.hwp,보고서_최종 (3).hwp,보고서_최종 (2).hwp|",
        };

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        // 버리는 폴더: 이전 판 3개(+ 다른 파일)와 filler 개의 채움 파일. 보고서.hwp < 보고서_수정.hwp < 보고서_최종.hwp (1시간씩)
        public static string Make(string dir, int filler)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); DateTime t = DateTime.UtcNow.AddDays(-2); int i = 0;
            Action<string> w = n => { string f = Path.Combine(dir, n); File.WriteAllText(f, "버리는 " + n + " " + i); File.SetLastWriteTimeUtc(f, t.AddHours(i++)); };
            w("보고서.hwp"); w("보고서_수정.hwp"); w("보고서_최종.hwp"); w("계획.hwp"); w("메모.txt"); w("도면_v1.dwg"); w("도면_v2.dwg");
            for (int k = 0; k < filler; k++) { string f = Path.Combine(dir, "자료_" + k.ToString("D5") + ".txt"); File.WriteAllText(f, "z"); File.SetLastWriteTimeUtc(f, t.AddMinutes(k)); }
            return dir;
        }
        public static Live.Rows RowsOf(object box) { return Live.All.First(r => ReferenceEquals(r.Box, box)); }
        public static string Dump(object box, int max)
        {
            var r = RowsOf(box); var sb = new StringBuilder(); int n = 0;
            foreach (System.Windows.Forms.ListViewItem it in r.List.Items) { if (n++ < max) sb.Append(it.Text + (it.Selected ? "*" : "") + " | "); }
            return "줄 " + r.List.Items.Count + " · 개수글=[" + View.Get(box, "countText") + "] · " + Fold.Last + " · " + sb;
        }
        public static string Click(object box, string name)
        {
            var r = RowsOf(box); string p = null; foreach (System.Windows.Forms.ListViewItem it in r.List.Items) if (it.Text == name) p = it.Tag as string; if (p == null) return "없음";
            var rc = Fold.BadgeRect(r, p); if (rc.IsEmpty) return "배지 없음"; var c = new System.Drawing.Point(rc.X + rc.Width / 2, rc.Y + rc.Height / 2);
            int lp = (c.Y << 16) | (c.X & 0xFFFF); SendMessage(r.List.Handle, 0x201, (IntPtr)1, (IntPtr)lp); SendMessage(r.List.Handle, 0x202, IntPtr.Zero, (IntPtr)lp); return "눌렀어요 " + rc;
        }
        public static string Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "kk_bt", "fold67"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
            int pass = 0, fail = 0; var sb = new StringBuilder(); var rnd = new Random(7); DateTime t0 = DateTime.UtcNow.AddDays(-30);
            foreach (var row in Rows)
            {
                var p = row.Split('|'); string dir = Path.Combine(root, "r" + p[0]); Directory.CreateDirectory(dir); var names = p[1].Split(','); int i = 0;
                bool same = p[0] == "5"; bool diff49 = p[0] == "49";
                foreach (var n in names)
                {
                    DateTime t = t0.AddHours(i);
                    if (n.StartsWith("@")) { Directory.CreateDirectory(Path.Combine(dir, n.Substring(1))); i++; continue; }
                    string f = Path.Combine(dir, n); File.WriteAllText(f, same ? "same" : "x" + new string('y', i + 1) + p[0]);
                    if (diff49 && i == 1) File.WriteAllText(f, "다른 크기 내용 더 길게 " + n);
                    File.SetLastWriteTimeUtc(f, same ? t0 : t); i++;
                }
                var before = Snapshot(dir);
                var plan = Fold.Plan(new DirectoryInfo(dir).GetFileSystemInfos());
                var got = new HashSet<string>(plan.SelectMany(g => g.Hidden.Select(h => h.Name)));
                var want = new HashSet<string>(p[2].Length == 0 ? new string[0] : p[2].Split(','));
                bool ok = got.SetEquals(want) && Snapshot(dir) == before;
                if (ok) pass++; else { fail++; sb.Append(" 실패#" + p[0] + "(기대 " + string.Join("/", want) + " · 실제 " + string.Join("/", got) + ")"); }
            }
            return "67줄 시험: 통과 " + pass + " · 실패 " + fail + sb;
        }
        static string Snapshot(string dir) { return string.Join(";", new DirectoryInfo(dir).GetFileSystemInfos().OrderBy(x => x.Name).Select(x => x.Name + "|" + x.LastWriteTimeUtc.Ticks + "|" + (x is FileInfo ? ((FileInfo)x).Length : -1))); }
    }
}
