using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.21.0 설정 창 [미리보기] 맨 아래에 '미리보기 추가 기능' 묶음(켜고 끄기 3개).
    // 칸칸 설정 창의 Toggle 을 그대로 써서 [저장]이면 남고 [취소]면 되돌아가며 '기본값으로 되돌리기'도 같이 된다.
    static class Settings
    {
        public const string Title = "미리보기 추가 기능";
        static readonly string[][] Items = {
            new[] { "freeze", "엑셀 제목 줄 고정", "엑셀 표를 내려도 제목 줄이 맨 위에 남아요. 엑셀에서 틀 고정을 해 둔 파일은 저절로 고정돼요." },
            new[] { "pageout", "보던 쪽만 뽑기 (인쇄·PDF 저장)", "PDF·한글에서 지금 보는 쪽만 인쇄하거나 PDF로 저장하는 [이 쪽만] 단추예요. 원본은 그대로예요." },
            new[] { "pagemarks", "쪽에 표시 남기기 (별·한 줄 메모)", "쪽마다 별과 한 줄 메모를 남기고 목록에서 바로 가요. 꺼도 남겨 둔 표시는 지워지지 않아요." }
        };
        static readonly string[][] Alerts = {
            new[] { "newfiles", "새 파일·수정 탭 알림", "안 보던 탭의 폴더에 파일이 새로 오거나 바뀌면 탭이 부드럽게 밝아지고 점과 개수가 남아요. 하위 폴더 안은 빼요." },
            new[] { "newfiles_off", "꺼 둔 동안 바뀐 파일도 알리기", "칸칸을 꺼 둔 사이에 들어오거나 바뀐 파일을 다시 켰을 때 점과 개수로 알려 줘요. 기록은 이 PC에만 남아요." }
        };
        static readonly string[][] Tops = { new[] { "moretop", "더보기 맨 위에 자주 쓰는 기능 보이기", "많이 쓴 기능 3~5개를 쓴 횟수 순서로 더보기 맨 위에 보여 줘요. 지우기 같은 위험한 기능은 빼요. 횟수는 이 PC에만 남아요." } };
        static readonly string[][] Easy = {
            new[] { "place", "폴더를 드나들어도 보던 자리 기억하기", "뒤로·앞으로·위로 가면 보던 줄과 고른 파일, 이름 찾기 글자가 그대로 돌아와요. 새 폴더에서는 이름 찾기가 비워져요." },
            new[] { "midname", "긴 이름은 가운데를 줄여 끝까지 보이기", "이름 끝의 (2)·최종·날짜·확장자가 보여요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "colfit", "칸이 좁으면 덜 중요한 열부터 접기", "이름 자리를 먼저 남기고, 칸을 넓히면 열이 돌아와요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "dockfit", "창이 작아지면 미리보기가 먼저 양보하기", "파일 칸이 눌리지 않게 미리보기를 줄이고, 창을 키우면 정해 둔 크기로 돌아와요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "colauto", "날짜·종류·크기 열 너비를 글자에 맞추기", "열 경계선을 끌어 바꾸면 그 폴더에서는 바꾼 너비를 그대로 써요. 경계선을 두 번 누르면 다시 자동으로 맞춰요. 위의 [덜 중요한 열부터 접기]가 켜져 있어야 해요. 처음에는 꺼져 있어요. 바꾸면 그 칸에서 폴더를 옮기거나 칸칸을 다시 켤 때 적용돼요." },
            new[] { "optop", "'사용 중인 파일' 안내를 칸칸 앞에 보이기", "열려 있는 파일을 옮길 때 윈도우가 묻는 창이 칸칸 뒤로 숨지 않게 가운데 앞에 둬요." },
            new[] { "headroom", "주소 자리 넓게 쓰기", "정렬 단추를 '이름 찾기' 줄로 내려서 주소가 더 길게 보여요. 끄면 정렬 단추가 윗줄로 돌아가요." },
            new[] { "samename", "같은 이름 구별하기", "[기능] 단추나 오른쪽 클릭 [정리 도구]에서, 이름은 같은데 내용이 다른 문서를 묶어 보여 주고 이름 뒤에 사업 폴더 이름을 붙여 줘요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "twins", "똑같은 파일 찾기", "[기능] 단추나 오른쪽 클릭 [정리 도구]에서, 이름이 달라도 내용이 같은 파일을 묶어서 보여 줘요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "panetools", "'이름 찾기' 줄에 [기능] 단추 보이기", "속까지 펼쳐 보기·옆 폴더로 넘기기·서류표·서식을 한곳에서 켜요." },
            new[] { "hubflip", "옆 폴더로 가는 단추 보이기", "위로 단추 옆의 ‹ › 폴더 단추를 누르면 나란히 있는 옆 폴더로 바로 가요. ‹ ›를 오른쪽 클릭하면 위 폴더를 넘기고 같은 안쪽 폴더로 가게 할 수 있어요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "formcopy", "서식은 사본으로 열기", "파일을 오른쪽 클릭해 [서식으로 표시]하면, 열 때 사본을 만들지 먼저 물어봐요. 칸칸에서 열 때만 막아 줘요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "deep", "속까지 펼쳐 보기", "'이름 찾기' 줄의 [속까지]나 오른쪽 클릭 메뉴로, 안쪽 폴더의 파일까지 한 목록에 날짜순으로 봐요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "doctable", "사업별 서류표", "사업 모음 폴더에서 [서류표]를 누르면 사업마다 서류가 있는지 표로 보여요. 파일 이름으로만 찾아요. 바꾸면 칸칸을 다시 켤 때 적용돼요." },
            new[] { "foldold", "이전 판 한 줄로 모으기", "파일은 옮기거나 지우지 않아요. 목록에서만 접어요." },
            new[] { "dropin", "왼쪽 폴더 목록·탭에 파일 끌어 놓기", "안 열어 둔 폴더로도 파일을 보낼 수 있어요. 바꾸면 칸칸을 다시 켤 때 적용돼요." }
        };
        static readonly HashSet<Form> done = new HashSet<Form>();
        static readonly Dictionary<Form, int> seen = new Dictionary<Form, int>();
        static Timer timer;

        public static void Install()
        {
            timer = new Timer { Interval = 60 };
            timer.Tick += (s, e) => { try { Look(); } catch (Exception ex) { View.Log("설정 창: " + ex); } };
            timer.Start();
        }

        static void Look()
        {
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
            {
                if (f.GetType().FullName != "KanKan.SettingsDialog" || done.Contains(f)) continue;
                int n; seen.TryGetValue(f, out n); seen[f] = n + 1;
                if (!Arranged(f) && n < 50) continue;          // KanKanEdge 가 항목을 다시 줄 세운 다음에 넣어야 맨 아래로 밀리지 않음
                done.Add(f); f.FormClosed += (s, e) => { done.Remove(f); seen.Remove(f); };
                Alert(f); Fill(f, "Files", "더보기 메뉴", Tops); Fill(f, "Files", "편하게 보기·옮기기", Easy); Words(f);
                if (Prefs.On("toolbar")) Fill(f, "Preview", Title, Items);          // 단추 줄을 옛것으로 쓰면 새 단추도 없음
                View.Call(f, "RefreshValues");
            }
        }
        // 예전 동작을 적어 둔 안내 글을 지금 동작으로
        static void Words(Form f)
        {
            foreach (var l in Dress.All(f).OfType<Label>().Where(l => l.Text.Contains("한글 = 저장된 미리보기 글")).ToList())
                { l.Text = l.Text.Replace("한글 = 저장된 미리보기 글", "한글 = 쪽 그림").Replace("→ 휠로 확대, 확대한 뒤 끌어서 이동", "→ PDF·한글은 휠로 쪽 넘기기, Ctrl+휠로 확대 · 사진·엑셀은 휠로 확대, 확대한 뒤 끌어서 이동"); if (!l.AutoSize) l.Height = Math.Max(l.Height, TextRenderer.MeasureText(l.Text, l.Font, new Size(l.Width - l.Padding.Horizontal - 6, 0), TextFormatFlags.WordBreak).Height + l.Padding.Vertical + 4); }
        }
        static bool Arranged(Form f)
        {
            var edge = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "KanKanEdge"); if (edge == null) return true;
            var t = edge.GetType("KanKanEdge.SettingsLayout"); if (t == null) return true;
            foreach (string n in new[] { "Enabled", "groupsAdded" }) { var on = t.GetField(n, View.All); if (on != null && !(bool)on.GetValue(null)) return true; }      // 하나라도 꺼져 있으면 줄 세우기를 안 함
            var forms = t.GetField("done", View.All); var set = forms == null ? null : forms.GetValue(null) as HashSet<Form>;
            return set == null || set.Contains(f);
        }

        // [파일 작업]의 "눈에 띄게 표시" 묶음 끝에 넣음. 그 묶음이 없으면 맨 아래에 새 묶음
        static readonly string[] Secs = { "3", "6", "10" }, Powers = { "2", "0", "1" };
        static void Alert(Form f)
        {
            object files = Enum.Parse(View.KK.GetType("KanKan.SettingsGroup"), "Files"); var page = ((Control[])View.Get(f, "pages"))[(int)files]; var all = page.Controls.Cast<Control>().ToList(); int head = all.FindIndex(c => c is Label && c.Font.Bold && c.Text == "눈에 띄게 표시"), at = -1;
            if (head >= 0) { at = all.FindIndex(head + 1, c => c is Label && c.Font.Bold); if (at < 0) at = all.Count; }
            page.SuspendLayout(); if (head < 0) Fill(f, "Files", "눈에 띄게 표시", Alerts); else foreach (var i in Alerts) Row(f, files, i);
            Pick(f, files, "깜빡이는 시간", new[] { "짧게 (3초)", "보통 (6초)", "길게 (10초)" }, "nfsec", Secs, 1, "탭이 밝아졌다 꺼지기를 세 번 하는 데 걸리는 시간이에요.");
            Pick(f, files, "깜빡임 세기", new[] { "또렷하게", "은은하게", "점만 (안 깜빡임)" }, "nfpower", Powers, 0, "움직임 효과를 모두 끄면 세기와 상관없이 점과 개수만 보여요.");
            if (at >= 0) foreach (var c in page.Controls.Cast<Control>().Skip(all.Count).ToList()) page.Controls.SetChildIndex(c, at++);
            page.ResumeLayout(true);
        }
        static void Pick(Form f, object group, string title, string[] items, string key, string[] values, int normal, string tip)
        {
            Func<int> read = () => { int i = Array.IndexOf(values, Prefs.Get(key, values[normal])); return i < 0 ? normal : i; };
            View.Call(f, "Choice", group, title, items, read, (Action<int>)(i => Prefs.Put(key, values[i])), normal, tip);
        }
        static void Row(Form dialog, object group, string[] i) { string key = i[0]; View.Call(dialog, "Toggle", group, i[1], (Func<bool>)(() => key == "foldold" ? Fold.Enabled : Prefs.On(key)), (Action<bool>)(v => { Prefs.Put(key, v ? "1" : "0"); Strips.SyncAll(); if (key == "foldold") Fold.Apply(); }), true, null, i[2]); }

        static void Fill(Form dialog, string where, string title, string[][] items)
        {
            Type group = View.KK.GetType("KanKan.SettingsGroup"); object preview = Enum.Parse(group, where);
            var page = ((Control[])View.Get(dialog, "pages"))[(int)preview];
            var like = page.Controls.OfType<Label>().FirstOrDefault(l => l.Font.Bold);         // 있는 묶음 제목과 같은 모양으로
            page.SuspendLayout();
            var head = new Label { Text = title, AutoSize = false, Width = 441, Height = 30, TextAlign = ContentAlignment.BottomLeft, Margin = new Padding(0, 14, 0, 4), UseMnemonic = false };
            if (like != null) { head.Font = like.Font; head.ForeColor = like.ForeColor; head.Width = like.Width; head.Height = like.Height; head.AutoSize = like.AutoSize; head.Margin = new Padding(like.Margin.Left, Math.Max(14, like.Margin.Top), like.Margin.Right, like.Margin.Bottom); head.TextAlign = like.TextAlign; }
            else head.Font = Theme.Ui(9.5f, FontStyle.Bold);
            page.Controls.Add(head);
            foreach (var i in items)
            {
                string key = i[0];
                View.Call(dialog, "Toggle", preview, i[1], (Func<bool>)(() => Prefs.On(key)), (Action<bool>)(v => { Prefs.Put(key, v ? "1" : "0"); Strips.SyncAll(); }), Prefs.Usual(key), null, i[2]);
            }
            page.ResumeLayout(true);
        }

        // 시험용
        public static string TestToggle(string word)
        {
            var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SettingsDialog");
            var box = ((Control[])View.Get(f, "pages")).SelectMany(p => p.Controls.Cast<Control>()).First(c => c.GetType().Name == "ToggleSwitch" && c.Text.Contains(word));
            var pc = box.GetType().GetProperty("Checked"); pc.SetValue(box, !(bool)pc.GetValue(box, null), null);
            return box.Text + " → " + pc.GetValue(box, null) + " 바뀐 것 있음=" + View.Get(f, "Dirty");
        }
        public static void TestEnd(bool save) { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SettingsDialog"); ((Button)View.Get(f, save ? "store" : "cancel")).PerformClick(); }
        public static string TestShow()
        {
            var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SettingsDialog"); var page = (Panel)((Control[])View.Get(f, "pages"))[4];
            View.Call(f, "SelectGroup", Enum.Parse(View.KK.GetType("KanKan.SettingsGroup"), "Preview")); page.ScrollControlIntoView(page.Controls[page.Controls.Count - 1]);
            return string.Join(" / ", page.Controls.Cast<Control>().Select(c => c.Text).Skip(Math.Max(0, page.Controls.Count - 6)).ToArray());
        }
    }
}
