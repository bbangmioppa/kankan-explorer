using System;
using System.IO;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.0 엑셀 미리보기를 60줄씩 넘겨 끝까지 본다(예전에는 60줄까지만 그리고 '나머지는 엑셀에서'였다). 60줄보다 긴 시트에서만 단추가 보인다. 끄기: xlsxmore=0
    sealed class Blocks
    {
        readonly Strip strip; public readonly Control Back, Next;
        public Blocks(Strip s)
        {
            strip = s;
            Back = s.MakeButton("앞 60줄", "엑셀 표의 앞쪽 60줄을 보여요. 제목 줄 고정은 그대로 따라와요.", () => Go(-1));
            Next = s.MakeButton("다음 60줄", "엑셀 표의 다음 60줄을 보여요. 파일은 바뀌지 않아요.", () => Go(1));
        }
        XlsxStyle.Layout Now { get { return strip.Find.CanSheet ? XlsxStyle.LayoutOf(strip.Find.SheetFile, strip.Find.Page) : null; } }
        static bool More(XlsxStyle.Layout l) { return l.More || l.Last > l.From + XlsxStyle.Block - 1; }

        public void Track()
        {
            var l = Prefs.On("xlsxmore") && Prefs.On("xlsxstyle") ? Now : null; bool pair = strip.Find.Buddy != null || strip.Find.Lead != null, on = l != null && !pair && (l.From > 1 || More(l));      // 두 파일 비교는 첫 60줄끼리만(다른 곳 표시가 어긋나지 않게)
            if (pair && l != null && XlsxStyle.StartOf(strip.Find.SheetFile, strip.Find.Page) > 1) XlsxStyle.GoTo(strip.Find.SheetFile, strip.Find.Page, 1);
            if (Back.Visible != on) Back.Visible = on;
            if (Next.Visible != on) Next.Visible = on;
        }
        public string OffBack() { var l = Now; return l != null && l.From > 1 ? null : "여기가 맨 앞이에요."; }
        public string OffNext() { var l = Now; return l != null && More(l) ? null : "여기가 마지막 줄이에요."; }

        void Go(int by)
        {
            var l = Now; if (l == null || by > 0 && !More(l) || by < 0 && l.From <= 1) return;
            XlsxStyle.GoTo(strip.Find.SheetFile, strip.Find.Page, Math.Max(1, l.From + by * XlsxStyle.Block));
            strip.Flash("표를 그리는 중이에요…", 20);
        }
        // 새 표 그림이 끼워진 뒤(XlsxStyle 이 부름). fail = 더 읽을 줄이 없음
        public void Came(bool fail)
        {
            var l = Now; if (l == null) return;
            strip.Flash(fail ? "여기서부터는 엑셀에서 봐 주세요. 파일이 너무 커서 더 읽지 못했어요." : Say(l), 5);
            strip.Find.Renew();
        }
        public static string Say(XlsxStyle.Layout l) { return l.From + "~" + l.Rows + "줄" + (l.More ? "" : " · 전체 " + l.Last + "줄"); }
    }
}
