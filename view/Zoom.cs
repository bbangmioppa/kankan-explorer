using System;
using System.Windows.Forms;

namespace KanKanView
{
    // 한글·엑셀 등을 'Windows 화면(원래 보기)'으로 볼 땐 칸칸의 −/+ 단추가 숨는다(Windows 화면은 확대가 안 됨).
    // 그때도 [−][+] 단추를 보여 주고, 누르면 칸칸 보기로 바꾼 뒤 확대·축소한다.
    static class Zoom
    {
        static Control preview, docHost, minus, plus;
        static Timer timer;

        public static void Install()
        {
            preview = (Control)View.Get(View.Main, "preview");
            docHost = (Control)View.Get(preview, "docHost");
            minus = Make("작게", "minus", -1);
            plus = Make("크게", "plus", +1);
            var bar = (Control)View.Get(preview, "bar");
            // 맨 앞에 둔다
            bar.Controls.SetChildIndex(plus, 0);
            bar.Controls.SetChildIndex(minus, 0);
            timer = new Timer { Interval = 200 };
            timer.Tick += (s, e) => { try { Sync(); } catch (Exception ex) { timer.Stop(); View.Log("zoom sync: " + ex.Message); } };
            timer.Start();
        }

        static Control Make(string text, string icon, int delta)
        {
            var b = (Control)View.Call(preview, "BarButton", text, icon,
                (delta > 0 ? "크게" : "작게") + " — Windows 화면은 확대가 안 돼서, 칸칸 보기로 바꿔 보여 줘요 ([원래 보기]로 되돌려요)",
                (Action)(() => Step(delta)));
            b.Name = "kkviewZoom" + (delta > 0 ? "In" : "Out");
            b.Visible = false;
            return b;
        }

        static bool OriginalShown
        {
            get { return docHost.Visible && View.Get(preview, "document") != null; }
        }

        static void Sync()
        {
            bool show = preview.Visible && OriginalShown;
            if (minus.Visible != show) { minus.Visible = show; plus.Visible = show; }
        }

        public static void Step(int delta)
        {
            if (OriginalShown)
            {
                View.Call(preview, "SwitchView");
                // 칸칸 보기가 자리를 잡은 뒤 한 단계 확대·축소
                var t = new Timer { Interval = 250 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); try { View.Call(preview, "ZoomStep", delta); } catch (Exception ex) { View.Log("zoom step: " + ex.Message); } };
                t.Start();
            }
            else View.Call(preview, "ZoomStep", delta);
            Sync();
        }
    }
}
