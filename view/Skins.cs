using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.22.0 새 스킨 13개(47~59). 본체의 스킨 표를 칸칸이 켜지는 순간 늘려 준다. 기존 0~46은 번호·이름·색 그대로.
    // 본체의 어두운 색 표는 번호별로 박혀 있어(없는 번호 = 야간·흑연 색) 54~59는 팔레트를 만들 때만 그 표를 잠깐 바꿨다가 되돌린다.
    static class Skins
    {
        public const int First = 47;
        sealed class Skin
        {
            public string Name, Note; public int Back, Accent; public int[] Dark;
            public Skin(string name, string note, int back, int accent, params int[] dark) { Name = name; Note = note; Back = back; Accent = accent; Dark = dark.Length == 0 ? null : new[] { back, dark[0], dark[1], dark[2], dark[3], accent, accent }; }
        }
        // 어두운 스킨: 위 띠, 입력칸, 선, 고른 탭
        static readonly Skin[] List = {
            new Skin("청자 · 비취 항아리", "진한 비취색 · 흙갈색 강조", 0x84BDA2, 0x3E220C),
            new Skin("전시장 · 콘크리트", "중간 회색 · 적갈색 강조", 0xA6A8AB, 0x5E1800),
            new Skin("수국 · 장마철", "진한 청보라 · 남보라 강조", 0xA3AEF0, 0x2A1C80),
            new Skin("대나무 · 담양 숲길", "대나무 연두 · 자주 강조", 0xA3C255, 0x5A1236),
            new Skin("산호 · 바닷가", "진한 산호색 · 바다 청록 강조", 0xFF9E85, 0x063F4A),
            new Skin("개나리 · 파란 접시", "개나리 노랑 · 파랑 강조", 0xFFD03F, 0x16328F),
            new Skin("타일 · 옛날 목욕탕", "청록 타일색 · 붉은 강조", 0x66C8CE, 0x6E120C),
            new Skin("에메랄드 · 보석함", "선명한 에메랄드 · 금빛 강조", 0x00664A, 0xFFD67A, 0x147258, 0x004734, 0x6CA599, 0x00503A),
            new Skin("벽돌 · 골목길", "붉은 벽돌 · 가로등빛 강조", 0xA0412A, 0xFFEDB8, 0xA8503B, 0x702E1D, 0xC49188, 0x7D3321),
            new Skin("공작새 · 깃털", "선명한 청록 · 분홍 강조", 0x0A5F78, 0xFFC6E9, 0x1E6C83, 0x074254, 0x72A2B2, 0x084A5E),
            new Skin("밀크초콜릿 · 간식", "초콜릿 갈색 · 민트 강조", 0x5A4034, 0xA9F0D8, 0x674F44, 0x3F2D24, 0x9E918D, 0x463229),
            new Skin("밤기차 · 남보라", "선명한 남보라 · 창문 불빛 강조", 0x41379F, 0xFFCF73, 0x5047A7, 0x2E266F, 0x908CC8, 0x332B7C),
            new Skin("석류 · 가을", "석류 빨강 · 금빛 강조", 0x8C1239, 0xFFE0A0, 0x952549, 0x620D28, 0xB97790, 0x6D0E2C)
        };
        static readonly Color LightInk = Color.FromArgb(0x22, 0x31, 0x3D), DarkInk = Color.FromArgb(0xF1, 0xF3, 0xFA);
        static Type settings, palette, theme; static int[] night, nightOwn; static bool on;

        // 칸칸 본체가 막 불려 왔을 때(설정을 읽기 전, 화면 쓰레드에서) 부른다
        public static void Extend(Assembly kk)
        {
            settings = kk.GetType("KanKan.SkinSettings"); palette = kk.GetType("KanKan.SkinPalette"); theme = kk.GetType("KanKan.ExplorerTheme");
            var picker = kk.GetType("KanKan.SkinPicker");
            FieldInfo names = settings.GetField("Presets", View.All), notes = picker.GetField("Concepts", View.All), backs = palette.GetField("Surfaces", View.All), which = palette.GetField("PresetAccents", View.All), tones = palette.GetField("AccentColors", View.All);
            var n = (string[])names.GetValue(null); var c = (string[])notes.GetValue(null); var b = (int[])backs.GetValue(null); var w = (int[])which.GetValue(null); var t = (int[])tones.GetValue(null);
            night = (int[])palette.GetField("NightDark", View.All).GetValue(null);
            if (n.Length != First || c.Length != First || b.Length != First || w.Length != First || night.Length != 7) { View.Log("스킨 수가 예상과 달라 새 스킨을 넣지 않음: " + n.Length + "/" + c.Length + "/" + b.Length + "/" + w.Length); return; }
            nightOwn = (int[])night.Clone();
            // 색 표를 먼저, 이름(= 스킨 수)은 맨 나중에: 중간에 잘못돼도 없는 칸을 읽지 않게
            tones.SetValue(null, t.Concat(List.Select(s => s.Dark == null ? s.Accent : s.Back)).ToArray());
            which.SetValue(null, w.Concat(List.Select((s, i) => t.Length + i)).ToArray());
            backs.SetValue(null, b.Concat(List.Select(s => s.Back)).ToArray());
            notes.SetValue(null, c.Concat(List.Select(s => s.Note)).ToArray());
            names.SetValue(null, n.Concat(List.Select(s => s.Name)).ToArray());
            on = true;
            try { Night(Saved()); } catch { }                  // 켜질 때 첫 화면부터 맞는 색으로
            ToolStripManager.RendererChanged += (s, e) => { try { Fix(); } catch (Exception x) { View.Log("스킨: " + x); } };     // 본체가 스킨을 바꿀 때 색을 칠하기 바로 앞에서 울린다
        }

        static int Saved()
        {
            string path = Path.Combine(View.DataDir, "appearance.txt"); if (!File.Exists(path)) return 0;
            var line = File.ReadAllLines(path).FirstOrDefault(x => x.StartsWith("preset=")); int v; return line != null && int.TryParse(line.Substring(7), out v) ? v : 0;
        }
        static Skin Of(int preset) { return on && preset >= First && preset < First + List.Length ? List[preset - First] : null; }
        static void Night(int preset) { var s = Of(preset); Array.Copy(s != null && s.Dark != null ? s.Dark : nightOwn, night, 7); }

        public static object Build(object set)
        {
            int preset = (int)View.Get(set, "Preset"); var keep = (int[])night.Clone(); object p;
            try { Night(preset); p = Activator.CreateInstance(palette, View.All, null, new[] { set }, null); } finally { Array.Copy(keep, night, 7); }
            var skin = Of(preset);
            if (skin != null && (int)View.Get(set, "Background") == 0)
            {
                Color ink = skin.Dark == null ? LightInk : DarkInk, back = (Color)View.Get(p, "Surface"); palette.GetField("Text", View.All).SetValue(p, ink);
                foreach (string part in new[] { "Tab", "Hover" })          // 진한 바탕에서는 고른 탭·올린 줄의 글자가 흐려짐 → 4.6 이상이 될 때까지 바탕 쪽으로
                {
                    var f = palette.GetField(part, View.All); var c = (Color)f.GetValue(p);
                    for (int i = 0; i < 20 && Convert.ToDouble(View.Call(theme, "Contrast", ink, c)) < 4.6; i++) c = (Color)View.Call(palette, "Mix", c, back, .1);
                    f.SetValue(p, c);
                }
            }
            return p;
        }

        static void Fix()
        {
            var field = theme.GetField("Palette", View.All); var now = field.GetValue(null);
            if (now != null && Of((int)View.Get(now, "Preset")) != null)
            {
                object set = View.Main != null ? View.Get(View.Main, "skin") : null;
                if (set == null || (int)View.Get(set, "Preset") != (int)View.Get(now, "Preset")) set = View.Call(settings, "Load", Path.Combine(View.DataDir, "appearance.txt"));
                if ((int)View.Get(set, "Preset") == (int)View.Get(now, "Preset")) field.SetValue(null, Build(set));
            }
            Night(0);
        }

        // 스킨 고르는 창: 카드 작은 그림과 오른쪽 미리보기
        static readonly HashSet<Form> done = new HashSet<Form>(); static Timer timer;
        public static void Install()
        {
            if (!on) return;
            timer = new Timer { Interval = 30 };
            timer.Tick += (s, e) =>
            {
                try { foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) if (f.GetType().FullName == "KanKan.SkinDialog" && done.Add(f)) Dress(f); }
                catch (Exception x) { View.Log("스킨 창: " + x); }
            };
            timer.Start();
        }
        static void Dress(Form dialog)
        {
            var picker = (Control)View.Get(dialog, "Picker"); var show = (Control)View.Get(dialog, "preview");
            foreach (Control card in (Array)View.Get(picker, "Cards"))
            {
                int i = (int)View.Get(card, "Preset"); if (Of(i) == null) continue;
                object set = Activator.CreateInstance(settings, true); View.Set(set, "Preset", i); View.Set(card, "look", Build(set)); card.Invalidate();
            }
            Action follow = () => { Night((int)View.Get(picker, "selected")); show.Invalidate(); };
            picker.GetType().GetEvent("SelectedIndexChanged", View.All).GetAddMethod(true).Invoke(picker, new object[] { (EventHandler)((s, e) => follow()) });
            dialog.FormClosed += (s, e) => { done.Remove(dialog); Night(0); };
            follow();
        }

        // 시험용: 스킨마다 실제 색과 대비
        public static string TestTable()
        {
            Func<Color, string> hex = v => "#" + (v.ToArgb() & 0xFFFFFF).ToString("X6"); Func<Color, Color, string> con = (a, b) => ((double)Convert.ToDouble(View.Call(theme, "Contrast", a, b))).ToString("0.00");
            var o = new StringBuilder("번호,이름,바탕,도구줄,글자,흐린글자,선,강조,표시선,입력칸,고른탭,글자:바탕,글자:도구줄,글자:입력칸,글자:고른탭,글자:올린줄,흐린글자:바탕,흐린글자:도구줄,흐린글자:입력칸,표시선:바탕,강조글자:바탕,강조 위 흰검\r\n");
            var names = (string[])settings.GetField("Presets", View.All).GetValue(null);
            for (int i = 0; i < names.Length; i++)
            {
                object set = Activator.CreateInstance(settings, true); View.Set(set, "Preset", i); object p = Build(set); Func<string, Color> g = k => (Color)View.Get(p, k);
                Color tx = g("Text"), sf = g("Surface"), tb = g("Toolbar"), fd = g("Field"), mu = g("Muted"), ac = g("Accent");
                double white = Convert.ToDouble(View.Call(theme, "Contrast", Color.White, ac)), black = Convert.ToDouble(View.Call(theme, "Contrast", Color.Black, ac));
                o.AppendLine(string.Join(",", new[] { i.ToString(), names[i], hex(sf), hex(tb), hex(tx), hex(mu), hex(g("Divider")), hex(ac), hex(g("Mark")), hex(fd), hex(g("Tab")), con(tx, sf), con(tx, tb), con(tx, fd), con(tx, g("Tab")), con(tx, g("Hover")), con(mu, sf), con(mu, tb), con(mu, fd), con(g("Mark"), sf), con(g("AccentText"), sf), Math.Max(white, black).ToString("0.00") }));
            }
            return o.ToString();
        }
        public static void TestPick(int preset) { var f = Application.OpenForms.Cast<Form>().First(x => x.GetType().Name == "SkinDialog"); var cards = (Array)View.Get(View.Get(f, "Picker"), "Cards"); var card = (RadioButton)cards.GetValue(preset); card.Checked = true; ((ScrollableControl)View.Get(f, "Picker")).ScrollControlIntoView(card); }
    }
}
