// 한꺼번에 PDF로(item 1017)의 한글 도우미: KanKanView.dll 안에 넣어 두고, 칸칸이 '숨은 바탕화면'에서 이 exe 를 켠다.
//  한글은 부르는 프로세스의 바탕화면에 켜지므로, 이 도우미 안에서 한글을 부르면 한글 창이 사용자 화면에 뜨지도 맨 앞을 뺏지도 않는다.
//  하는 일은 칸칸 엔진(KanKanView.PdfCom.Runner.HwpChild)을 불러 주는 것뿐이다. 빌드: tools26\pbuild.ps1 이 먼저 만들어 dll 에 넣는다.
//  쓰는 법: KanKanHwpPdf.exe <엔진 dll> <복사본> <PDF> <결과 파일>
// C# 5.
using System;
using System.Reflection;

static class KanKanHwpPdf
{
    [STAThread]
    static int Main(string[] a)
    {
        try
        {
            if (a.Length < 4) return 2;
            var t = Assembly.UnsafeLoadFrom(a[0]).GetType("KanKanView.PdfCom+Runner", true);
            return Convert.ToInt32(t.GetMethod("HwpChild", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, new object[] { a[1], a[2], a[3] }));
        }
        catch (Exception) { return 3; }
    }
}
