using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.0 되돌리기를 믿을 수 있게. 끄기: undomore=0
    //  - 지우기·옮기기·이름 바꾸기 뒤에도 Ctrl+Z 가 듣는다(예전에는 '도착 안내'가 떠 있을 때만 들었다). 1분 넘게 지난 일은 무엇을 되돌리는지 먼저 묻는다.
    //  - 휴지통이 없는 곳(USB 등)에서 지웠으면 '휴지통으로 보냈어요'라고 하지 않고 되돌릴 수 없다고 알린다.
    //  - 여러 개를 지우다 멈춰 일부만 지워졌어도 그만큼은 되돌리기에 남긴다.
    static class UndoMore
    {
        static Type ops; static long known; static int added; static bool must;      // must = 방금 한 일이 되돌리기에 안 남았음 → 다음 Ctrl+Z 는 무엇을 되돌리는지 꼭 물음
        static readonly Dictionary<long, DateTime> born = new Dictionary<long, DateTime>();      // 되돌리기 하나하나가 생긴 때
        public static bool TestNoBin; static bool asking;
        const double Fresh = 60;

        public static void Install()
        {
            if (!Prefs.On("undomore")) return;
            ops = Live.Kind("FileOps"); known = Latest;
            Live.Listen(ops, "UndoChanged", (Action)Changed);
            Live.Listen(ops, "UndoSkipped", (Action<string, bool>)((text, moved) => { if (unchecked(Environment.TickCount - added) > 100 || added == 0) must = true; }));
            Live.RowsCame += Hook; View.Try("UndoFix", UndoFix.Install);
        }
        static long Latest { get { return (long)View.Get(ops, "LatestUndoId"); } }
        static double Age { get { DateTime at; return born.TryGetValue(Latest, out at) ? (DateTime.UtcNow - at).TotalSeconds : -1; } }      // -1 = 언제 한 일인지 모름
        static IList Steps { get { return (IList)View.Get(ops, "undo"); } }

        // 새 되돌리기가 쌓이는 순간(알림줄이 뜨기 바로 앞)
        static void Changed()
        {
            try
            {
                long now = Latest; if (now <= known) return;
                known = now; born[now] = DateTime.UtcNow; added = Environment.TickCount; must = false; if (born.Count > 100) foreach (var k in born.Keys.OrderBy(k => k).Take(50).ToList()) born.Remove(k);
                string label = View.Get(ops, "UndoLabel") as string ?? ""; int kept = TestNoBin ? 0 : (int)View.Get(ops, "LastRecycled");
                if (kept < 0 || !label.EndsWith("휴지통으로")) return;
                var gone = new string(label.TakeWhile(char.IsDigit).ToArray()); int count; if (!int.TryParse(gone, out count) || kept >= count) return;
                if (kept == 0) { Steps.RemoveAt(Steps.Count - 1); must = true; }
                View.Main.BeginInvoke((Action)(() => View.Try("휴지통 안내", () => NoBin(count - kept, kept))));
            }
            catch (Exception e) { View.Log("되돌리기 기록: " + e); }
        }
        static void NoBin(int lost, int kept)
        {
            if (kept == 0) foreach (var tag in View.Main.Controls.Cast<Control>().Where(c => c.GetType().Name == "MoreUndoTag").ToList()) tag.Visible = false;
            View.Call(View.Main, "ShowUndoSkipped", kept == 0 ? "휴지통이 없는 곳이라 " + lost + "개를 바로 지웠어요. 되돌릴 수 없어요."
                : lost + "개는 휴지통을 거치지 않고 지워져 되돌릴 수 없어요. 나머지 " + kept + "개는 Ctrl+Z로 되돌릴 수 있어요.", false);
        }

        static void Hook(Live.Rows r)
        {
            string[] paths = null; long before = 0; bool old = false;
            Action remember = () => { paths = (string[])View.Call(r.Box, "SelectedPaths"); before = Latest; ops.GetField("LastRecycled", View.All).SetValue(null, -1); };
            Action check = () => { var p = paths; paths = null; if (p != null) View.Try("일부만 지움", () => Partly(p, before)); };
            r.List.PreviewKeyDown += (s, e) =>
            {
                old = false;
                try
                {
                    if (e.KeyCode == Keys.Delete && !e.Control && !e.Alt) remember();
                    if (e.KeyData != (Keys.Control | Keys.Z)) return;
                    long id = Latest, shown = (long)View.Get(r.Box, "hintUndoId"); double age = Age; if (shown != 0 && shown == id && !must) return;
                    old = id == 0 || must || age < 0 || age >= Fresh;
                    View.Set(r.Box, "hintUndoId", old ? 0L : id);      // 방금 한 일이면 칸칸의 Ctrl+Z 가 그대로 이어서 되돌린다
                }
                catch (Exception ex) { View.Log("Ctrl+Z: " + ex); }
            };
            r.List.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete) check();
                if (old && e.KeyData == (Keys.Control | Keys.Z)) { old = false; View.Main.BeginInvoke((Action)(() => View.Try("Ctrl+Z", () => Ask(r)))); }
            };
            var menu = r.List.ContextMenuStrip; if (menu == null) return;
            var item = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text.StartsWith("휴지통으로 보내기")); if (item == null) return;
            menu.ItemClicked += (s, e) => { if (e.ClickedItem == item) View.Try("지우기 기억", remember); };
            item.Click += (s, e) => check();
        }
        static void Ask(Live.Rows r)
        {
            long id = Latest; if (asking || r.Box.IsDisposed) return;
            if (id == 0) { Say(r, "되돌릴 작업이 없어요."); return; }
            double age = Age; int m = (int)(age / 60); string ago = age < 0 ? "앞서" : m < 1 ? "조금 전에" : (m < 60 ? m + "분" : m / 60 + "시간") + " 전에";
            asking = true;
            try { if (MessageBox.Show(View.Main, (must ? "방금 한 일은 되돌릴 수 없어요.\n그 앞의 작업이에요: " : "") + ago + " 한 '" + View.Get(ops, "UndoLabel") + "' 작업을 되돌릴까요?", "되돌리기", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return; }
            finally { asking = false; }
            must = false; Say(r, (string)View.Call(ops, "UndoLast", View.Main, (long?)id));
        }
        static void Say(Live.Rows r, string text) { if (r.Box.IsDisposed) return; View.Set(r.Box, "notice", text); View.Set(r.Box, "noticeAt", DateTime.Now); View.Call(r.Box, "UpdateHint"); }

        static void Partly(string[] paths, long before)
        {
            int kept = (int)View.Get(ops, "LastRecycled"); if (Latest != before || kept <= 0) return;
            var gone = paths.Where(p => !p.StartsWith(@"\\") && !File.Exists(p) && !Directory.Exists(p)).ToList(); if (gone.Count == 0 || gone.Count == paths.Length && kept < gone.Count) return;
            var bin = Live.Kind("RecycleBin"); UndoFix.Add(gone.Count + "개 휴지통으로", w => (bool)View.Call(bin, "Restore", gone), true);
        }
        public static void TestPartly(string[] paths) { Partly(paths, Latest); }
        public static string TestState() { return "최근=" + (View.Get(ops, "UndoLabel") ?? "없음") + " 개수=" + Steps.Count + " 휴지통=" + View.Get(ops, "LastRecycled"); }
        public static void TestAge(int seconds) { born[Latest] = DateTime.UtcNow.AddSeconds(-seconds); }
    }
}
