using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.0 [바뀐 내용] 창과 도움말을 지금 판에 맞춘다. 본체와 Plus 의 글은 그대로 두고 그 위에 v1.19.1 이후 내용을 붙인다.
    static class Notes
    {
        public const string Number = "1.35.2", Label = "v" + Number + " (2026-12-28)";
        static readonly HashSet<Form> done = new HashSet<Form>(); static Timer timer;

        public static void Install()
        {
            timer = new Timer { Interval = 80 };
            timer.Tick += (s, e) => { try { foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) Look(f); } catch (Exception ex) { timer.Stop(); View.Log("바뀐 내용: " + ex); } };
            timer.Start();
            foreach (var m in Dress.All(View.Main).OfType<MenuStrip>())
                foreach (var top in m.Items.OfType<ToolStripMenuItem>()) { var t = top; t.DropDownOpening += (s, e) => { foreach (ToolStripItem i in t.DropDownItems) Name(i.Text, x => i.Text = x); }; }
            View.Try("도움말", Help);
        }
        static string Text()
        {
            using (var s = typeof(Notes).Assembly.GetManifestResourceStream("KanKanView.notes.txt")) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
        }
        static void Name(string text, Action<string> set)
        {
            if (text == null || !text.Contains("바뀐 내용 · v")) return;
            string now = Regex.Replace(text, @"바뀐 내용 · v[\d.]+( \([\d-]+\))?", "바뀐 내용 · " + Label); if (now != text) set(now);
        }
        static void Look(Form f)
        {
            string kind = f.GetType().Name; if (kind != "ChangesDialog" && kind != "HelpDialog" || !f.Visible) return;
            Name(f.Text, x => f.Text = x);
            if (kind == "HelpDialog") { foreach (Control b in f.Controls) Name(b.Text, x => b.Text = x); return; }
            var body = (TextBox)View.Get(f, "Body");
            if (!done.Contains(f)) { done.Add(f); f.Disposed += (s, e) => done.Remove(f); }
            if (body.Text.Contains("■ v" + Number)) return;
            string t = body.Text; int at = t.IndexOf("■ "); if (at < 0) at = 0;
            body.Text = t.Substring(0, at) + Text() + "\r\n" + t.Substring(at); body.Select(0, 0); body.ScrollToCaret();
        }

        static void Help()
        {
            var all = (System.Collections.IList)View.Get(Live.Kind("HelpTable"), "All"); var kind = Live.Kind("HelpEntry"); int preview = -1; object skin = null;
            for (int i = 0; i < all.Count; i++) { string n = (string)View.Get(all[i], "Name"); if (n == "파일 미리보기") preview = i; else if (n == "모양 설정") skin = all[i]; }
            if (skin != null) View.Set(skin, "how", ((string)View.Get(skin, "how")).Replace("스킨 40개", "스킨 60개"));
            if (preview < 0) return;
            View.Set(all[preview], "how", "F7을 켜고 파일을 고르세요. PDF·한글은 휠 = 쪽 넘기기, Ctrl+휠 = 확대예요. 사진·엑셀은 휠 = 확대예요.\n확대한 뒤에는 끌어서 옮겨요. '원래 보기'는 이 PC의 한글·오피스 화면을 빌려 보여 줘요.\n창이 좁아지면 파일 칸을 먼저 살리고 미리보기가 줄어요.");
            Action<string, string, string, string, string> add = (name, keys, what, when, how) =>
            {
                var x = Activator.CreateInstance(kind, true); View.Set(x, "Group", View.Get(all[preview], "Group")); View.Set(x, "Name", name); View.Set(x, "Names", new[] { name });
                View.Set(x, "keys", keys); View.Set(x, "What", what); View.Set(x, "When", when); View.Set(x, "how", how); all.Insert(++preview, x);
            };
            add("미리보기에서 글 찾기", "", "문서 그림 위에서 찾은 글에 색을 칠해요", "긴 문서에서 낱말을 찾을 때", "미리보기를 한 번 누른 뒤 Ctrl+F, 또는 [글 찾기]예요.\nEnter는 다음, Shift+Enter는 이전, Esc는 닫기예요.\n엑셀은 지금 그려진 60줄 안에서 찾아요.");
            add("창으로 보기", "", "미리보기를 큰 창으로 따로 띄워요", "크게 보거나 두 파일을 견줄 때", "미리보기 위 ↗ 단추예요. F11은 전체 화면, 나갈 때는 Esc예요.\n[고정]한 창은 다른 파일을 골라도 그대로 남아요.\n[비교]는 두 파일을 나란히 보여 줘요.");
            add("엑셀 60줄씩 넘겨 보기", "", "긴 엑셀을 열지 않고 60줄씩 봐요", "60줄이 넘는 표를 볼 때", "미리보기 위 [앞 60줄]·[다음 60줄]을 누르세요.\n짧은 표에서는 단추가 안 나와요. 제목 줄 고정은 그대로 따라와요.");
            add("파일 경로로 찾아가기", "", "주소 칸에 붙인 파일을 찾아 골라 줘요", "메신저로 받은 경로를 열 때", "주소 칸을 누르고 경로를 붙여 넣은 뒤 Enter를 누르세요. 따옴표가 있어도 돼요.\n파일을 실행하지 않고 폴더만 열어요.");
            add("폴더 목록·탭에 끌어 놓기", "", "안 열어 둔 폴더로도 파일을 보내요", "파일을 옮기거나 복사할 때", "왼쪽 폴더 목록이나 다른 탭 위에 파일을 놓으세요.\n같은 드라이브는 옮기기, 다른 드라이브는 복사예요. Ctrl은 복사, Shift는 옮기기예요.\n잘못 놓았으면 Ctrl+Z로 되돌려요.");
        }
        public static string TestBody() { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "ChangesDialog"); return f.Text + " | " + string.Join(" ", ((TextBox)View.Get(f, "Body")).Lines.Where(l => l.StartsWith("■")).ToArray()); }
        public static string TestHelp() { var all = (System.Collections.IList)View.Get(Live.Kind("HelpTable"), "All"); return all.Count + "개 · " + string.Join(", ", all.Cast<object>().Select(x => (string)View.Get(x, "Name")).Where(n => n.Contains("60줄") || n.Contains("경로로") || n.Contains("끌어 놓기")).ToArray()); }
    }
}
