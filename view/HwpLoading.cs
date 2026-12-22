// v1.18.2: 한글 쪽 그림을 만드는 동안 1218 판의 '불러오는 중' 카드(도는 점·한 배지·단계·남은 시간·[그만 보기])를 미리보기 위에 띄운다.
// 칸칸 v1.18 은 이 동안 미리보기 아래에 "한글 쪽 그림 만드는 중…" 글자만 보여 준다(PreviewPanel.hwpBusyKey == key).
// 칸칸 자체 로딩 카드(loadingOverlay)가 보이는 동안에는 띄우지 않는다(두 번 겹치지 않게).
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KanKanView
{
    static class HwpLoading
    {
        static Control preview, details, bar, overlay;
        static Timer timer;
        static LoadingCard card;
        static string shownKey, cancelledKey;
        static DateTime busyAt;
        static string busyKey;

        public static void Install()
        {
            if (!Prefs.On("hwploading")) return;
            preview = (Control)View.Get(View.Main, "preview");
            details = View.Get(preview, "details") as Control;
            bar = View.Get(preview, "bar") as Control;
            try { overlay = View.Get(preview, "loadingOverlay") as Control; } catch { }
            card = new LoadingCard { Visible = false, Name = "kkviewHwpLoading", HwpStage = true };
            card.Cancel += Cancel;
            card.Retry += () => { card.Visible = false; };
            preview.Controls.Add(card);
            timer = new Timer { Interval = 50 };
            timer.Tick += (s, e) => { try { Tick(); } catch (Exception ex) { timer.Stop(); View.Log("hwp loading: " + ex.Message); } };
            timer.Start();
        }

        static string Key { get { return View.Get(preview, "key") as string; } }

        static void Tick()
        {
            if (!preview.Visible || !View.Main.Visible) { if (card.Visible) card.Visible = false; return; }
            string key = Key;
            string hk = View.Get(preview, "hwpBusyKey") as string;
            bool busy = key != null && hk != null && string.Equals(key, hk, StringComparison.OrdinalIgnoreCase);
            if (busy && busyKey != key) { busyKey = key; busyAt = DateTime.Now; }
            if (!busy && busyKey != null)
            {
                // 끝남: 걸린 시간을 기억해 다음 예상에 씀
                if (busyKey == key && cancelledKey != key) Estimate.Remember(key, (DateTime.Now - busyAt).TotalMilliseconds);
                busyKey = null;
            }
            if (key != cancelledKey) cancelledKey = null;
            bool own = overlay != null && overlay.Visible;   // 칸칸 자체 로딩 카드가 떠 있으면 비켜 줌
            bool show = busy && cancelledKey == null && !own && (DateTime.Now - busyAt).TotalMilliseconds > 200;
            if (show)
            {
                if (!card.Visible || shownKey != key)
                {
                    shownKey = key;
                    card.Begin(key, false, busyAt);
                    string why; card.EstimateMs = Estimate.Guess(key, out why); card.EstimateWhy = why;
                    Place();
                    card.Visible = true;
                    card.BringToFront();
                }
                else Place();
                card.Step();
            }
            else if (card.Visible) { card.Visible = false; shownKey = null; }
        }

        static void Place()
        {
            int top = details != null && details.Visible ? details.Bottom : 0;
            if (bar != null && bar.Visible) top = Math.Max(top, bar.Bottom);
            int bottom = preview.ClientSize.Height;
            foreach (Control c in preview.Controls)
                if (c.Visible && c.Dock == DockStyle.Bottom && c != card) bottom = Math.Min(bottom, c.Top);
            var r = new Rectangle(0, top, preview.ClientSize.Width, Math.Max(60, bottom - top));
            if (card.Bounds != r) card.Bounds = r;
        }

        // [그만 보기]: 쪽 그림을 기다리지 않고 칸칸이 이미 보여 주는 글 미리보기로 돌아감(만들던 것은 캐시에만 남음)
        static void Cancel()
        {
            string key = Key;
            cancelledKey = key;
            // 칸칸은 늦게 온 쪽 그림을 generation 번호로 거른다 → 번호를 올려 이번 결과는 버리게 함(글 미리보기는 이미 떠 있음)
            try { View.Set(preview, "generation", (int)View.Get(preview, "generation") + 1); } catch { }
            try { View.Set(preview, "hwpBusyKey", null); } catch { }
            try { var nav = View.Get(preview, "pdfNavigation") as Control; if (nav != null) nav.Visible = false; } catch { }
            card.Visible = false;
            View.Log("한글 쪽 그림 그만 보기: " + Path.GetFileName(key ?? ""));
        }
    }
}
