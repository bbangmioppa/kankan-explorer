// 움직임 효과 R (12/19 항목 9) — 휴지통에서 되돌린 줄이 펼쳐지며 나타나요.
// 높이 0 → 원래 0.2초 · 그 뒤 글이 0.1초 동안 또렷해짐 · 강조색 18% 배경이 1초 머문 뒤 0.4초 동안 사라짐
// 여러 줄은 0.03초 간격으로 차례로 · 11개 이상은 효과 없이 바로 나타남 · 화면 밖이면 첫 줄로 이동
// 켜짐 조건은 다른 움직임 효과와 같음(Fx.Allowed: Windows 애니메이션·고대비·'움직임 효과 모두 끄기') — 따로 설정 없음
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace KanKan
{
    // 되돌리기가 끝난 파일 경로를 잠깐 적어 둔다. 폴더가 새로 읽히면서 그 줄이 보일 때 효과를 한 번 준다.
    internal static class FxReveal
    {
        internal const int HeightMs = 200, FadeMs = 100, HoldMs = 1000, WashOutMs = 400, StepMs = 30, MaxRows = 10;
        private static readonly Dictionary<string, DateTime> pending = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        internal static int Notes;   // 점검용

        internal static void Note(IEnumerable<string> paths)
        {
            lock (pending)
            {
                DateTime now = DateTime.UtcNow;
                foreach (string p in paths) if (!String.IsNullOrEmpty(p)) pending[p.TrimEnd('\\', '/')] = now;
                Notes++;
            }
        }

        // 아직 효과를 안 준 되돌린 파일이면 true(한 번만). 20초 지난 건 버림.
        internal static bool Take(string path)
        {
            if (path == null) return false;
            lock (pending)
            {
                if (pending.Count == 0) return false;
                DateTime at;
                string key = path.TrimEnd('\\', '/');
                if (!pending.TryGetValue(key, out at)) return false;
                pending.Remove(key);
                return (DateTime.UtcNow - at).TotalSeconds < 20;
            }
        }
        internal static bool Any { get { lock (pending) return pending.Count > 0; } }
        internal static void Forget() { lock (pending) pending.Clear(); }
    }

    internal sealed partial class FileRows
    {
        private readonly Dictionary<ListViewItem, long> revealStart = new Dictionary<ListViewItem, long>();
        private readonly Stopwatch revealClock = Stopwatch.StartNew();
        private readonly FxRun revealRun = new FxRun();
        internal int RevealStarts, RevealRedraws;     // 점검용
        internal bool RevealAnimating { get { return revealRun.Running; } }
        internal int RevealPending { get { return revealStart.Count; } }

        // 폴더를 다 읽은 뒤(FinishFill): 방금 되돌린 파일이 들어 있으면 그 줄에 효과를 준다.
        private void RevealCheck()
        {
            if (!FxReveal.Any || list.Items.Count == 0 || fillRows != null) return;
            var found = new List<ListViewItem>();
            foreach (ListViewItem item in list.Items) if (FxReveal.Take(item.Tag as string)) found.Add(item);
            if (found.Count == 0) return;
            if (!Fx.Allowed || Fx.Hidden(list) || found.Count > FxReveal.MaxRows)
            {   // 효과 없이 바로 나타남(그래도 화면 밖이면 첫 줄로)
                RevealScrollTo(found[0]);
                return;
            }
            found.Sort((a, b) => a.Index.CompareTo(b.Index));
            long now = revealClock.ElapsedMilliseconds;
            revealStart.Clear();
            for (int i = 0; i < found.Count; i++) revealStart[found[i]] = now + (long)i * FxReveal.StepMs;
            RevealScrollTo(found[0]);
            RevealStarts++;
            double total = FxReveal.HeightMs + FxReveal.HoldMs + FxReveal.WashOutMs + (found.Count - 1) * FxReveal.StepMs;
            revealRun.Start(list, total, RevealFrame, RevealDone);
        }

        private void RevealScrollTo(ListViewItem item)
        {
            try { if (!list.ClientRectangle.IntersectsWith(item.Bounds)) item.EnsureVisible(); }
            catch (InvalidOperationException) { }
        }

        private void RevealFrame(double k)
        {
            ListViewItem[] items = new ListViewItem[revealStart.Count];
            revealStart.Keys.CopyTo(items, 0);
            RevealRedraw(items);
        }

        private void RevealDone()
        {
            ListViewItem[] items = new ListViewItem[revealStart.Count];
            revealStart.Keys.CopyTo(items, 0);
            revealStart.Clear();
            RevealRedraw(items);
        }

        private void RevealRedraw(ListViewItem[] items)
        {
            foreach (ListViewItem item in items)
            {
                int i = item.Index;
                if (i < 0 || item.ListView != list) continue;
                RevealRedraws++;
                list.RedrawItems(i, i, true);
            }
        }

        // 이 줄이 지금 효과 중이면 흐른 시간(ms, 차례를 기다리는 중이면 음수)
        private bool RevealMs(ListViewItem item, out double ms)
        {
            ms = 0;
            long start;
            if (revealStart.Count == 0 || !revealStart.TryGetValue(item, out start)) return false;
            ms = revealClock.ElapsedMilliseconds - start;
            return true;
        }

        // 줄(또는 칸) 하나를 효과대로 그린다. 효과 중이 아니면 false(보통 그리기로).
        private bool RevealPaint(Graphics g, ListViewItem item, Rectangle b, Action normal)
        {
            double ms;
            if (!RevealMs(item, out ms)) return false;
            if (b.Width < 1 || b.Height < 1) return true;
            using (var back = new SolidBrush(list.BackColor)) g.FillRectangle(back, b);
            if (ms < 0) return true;                       // 아직 차례가 아님: 비어 있음
            if (ms < FxReveal.HeightMs)
            {
                int h = Math.Max(1, (int)Math.Round(b.Height * Fx.Ease(ms / FxReveal.HeightMs)));
                RevealWash(g, new Rectangle(b.Left, b.Top, b.Width, h), ms);
                return true;                               // 높이가 자라는 동안엔 글 없이 배경만
            }
            normal();
            double fade = (ms - FxReveal.HeightMs) / FxReveal.FadeMs;
            if (fade < 1)                                  // 글이 또렷해짐: 배경색 막을 걷어 낸다
                using (var veil = new SolidBrush(Color.FromArgb((int)Math.Round(255 * (1 - Math.Max(0, fade))), list.BackColor))) g.FillRectangle(veil, b);
            RevealWash(g, b, ms);
            return true;
        }

        private static void RevealWash(Graphics g, Rectangle r, double ms)
        {
            double level = ms < FxReveal.HoldMs ? 1 : 1 - (ms - FxReveal.HoldMs) / FxReveal.WashOutMs;
            if (level <= 0) return;
            using (var wash = new SolidBrush(Color.FromArgb((int)Math.Round(255 * 0.18 * level), FxBd.Accent()))) g.FillRectangle(wash, r);
        }

        // ── 12/19 13시 #5: 정렬 변경 시 보이는 줄만 위에서부터 차르르 다시 깔기 (0.2초 이내 · 끄기 가능) ──
        internal static bool SortCascadeOn = true;
        internal const int SortCascadeDurMs = 120, SortCascadeStepMs = 10, SortCascadeMaxStagger = 8, SortCascadeMaxRows = 300, SortCascadeOffsetY = 6;
        private readonly Dictionary<ListViewItem, long> sortCascadeStart = new Dictionary<ListViewItem, long>();
        private readonly FxRun sortCascadeRun = new FxRun();
        internal int SortCascadeStarts;
        internal bool SortCascadeAnimating { get { return sortCascadeRun.Running; } }
        internal int SortCascadeRows { get { return sortCascadeStart.Count; } }

        private void StartSortCascade()
        {
            StopSortCascade();
            if (!SortCascadeOn || !Fx.Allowed || Fx.Hidden(list) || SystemInformation.HighContrast) return;
            if (list.Items.Count == 0 || list.Items.Count > SortCascadeMaxRows) return;
            Rectangle viewRect = list.ClientRectangle;
            if (viewRect.Width <= 0 || viewRect.Height <= 0) return;
            var visible = new List<ListViewItem>();
            int first = 0;
            try
            {
                if ((list.View == System.Windows.Forms.View.Details || list.View == System.Windows.Forms.View.List) && list.TopItem != null)
                    first = Math.Max(0, list.TopItem.Index);
            }
            catch (InvalidOperationException) { }
            for (int i = first; i < list.Items.Count; i++)
            {
                ListViewItem item = list.Items[i];
                Rectangle bounds;
                try { bounds = item.Bounds; }
                catch (InvalidOperationException) { continue; }
                if (bounds.Height <= 0) continue;
                if (bounds.Top >= viewRect.Bottom)
                {
                    if (list.View == System.Windows.Forms.View.Details || list.View == System.Windows.Forms.View.List) break;
                    continue;
                }
                if (bounds.Bottom <= viewRect.Top) continue;
                visible.Add(item);
            }
            if (visible.Count == 0) return;
            long now = revealClock.ElapsedMilliseconds;
            int maxDelay = 0;
            for (int i = 0; i < visible.Count; i++)
            {
                int delay = Math.Min(i, SortCascadeMaxStagger - 1) * SortCascadeStepMs;
                if (delay > maxDelay) maxDelay = delay;
                sortCascadeStart[visible[i]] = now + delay;
            }
            SortCascadeStarts++;
            sortCascadeRun.Start(list, SortCascadeDurMs + maxDelay, SortCascadeFrame, SortCascadeDone);
        }

        private void StopSortCascade()
        {
            bool had = sortCascadeRun.Running || sortCascadeStart.Count > 0;
            sortCascadeRun.Stop();
            if (!had) return;
            ListViewItem[] items = new ListViewItem[sortCascadeStart.Count];
            sortCascadeStart.Keys.CopyTo(items, 0);
            sortCascadeStart.Clear();
            SortCascadeRedraw(items);
        }

        private void DisposeSortCascade()
        {
            sortCascadeRun.Dispose();
            sortCascadeStart.Clear();
        }

        private void SortCascadeFrame(double k)
        {
            if (sortCascadeStart.Count == 0) return;
            ListViewItem[] items = new ListViewItem[sortCascadeStart.Count];
            sortCascadeStart.Keys.CopyTo(items, 0);
            SortCascadeRedraw(items);
        }

        private void SortCascadeDone()
        {
            if (sortCascadeStart.Count == 0) return;
            ListViewItem[] items = new ListViewItem[sortCascadeStart.Count];
            sortCascadeStart.Keys.CopyTo(items, 0);
            sortCascadeStart.Clear();
            SortCascadeRedraw(items);
        }

        private void SortCascadeRedraw(ListViewItem[] items)
        {
            foreach (ListViewItem item in items)
            {
                int i = item.Index;
                if (i < 0 || item.ListView != list) continue;
                list.RedrawItems(i, i, true);
            }
        }

        private bool SortCascadePaint(Graphics g, ListViewItem item, Rectangle b, Action normal)
        {
            long start;
            if (sortCascadeStart.Count == 0 || !sortCascadeStart.TryGetValue(item, out start)) return false;
            if (b.Width < 1 || b.Height < 1) return true;
            double ms = revealClock.ElapsedMilliseconds - start;
            using (var back = new SolidBrush(list.BackColor)) g.FillRectangle(back, b);
            if (ms <= 0) return true;
            double k = Math.Min(1.0, ms / SortCascadeDurMs);
            double ease = Fx.Ease(k);
            int dy = (int)Math.Round(SortCascadeOffsetY * (1.0 - ease));
            var state = g.Save();
            try
            {
                g.SetClip(b, System.Drawing.Drawing2D.CombineMode.Intersect);
                if (dy != 0) g.TranslateTransform(0, dy);
                normal();
            }
            finally { g.Restore(state); }
            int alpha = (int)Math.Round(255 * (1.0 - ease));
            if (alpha > 0)
                using (var veil = new SolidBrush(Color.FromArgb(alpha, list.BackColor))) g.FillRectangle(veil, b);
            return true;
        }
    }
}
