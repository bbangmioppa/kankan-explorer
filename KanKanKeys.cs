// 바꿀 수 있는 단축키(12/3): 키 목록·겹침/Windows 키 검사·저장·'단축키 바꾸기' 창. C# 5 문법만 사용.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed class Shortcut
    {
        public string Id, Name, HelpName, When;
        public Keys Default, Keys;
    }

    // 메뉴·툴팁·사용법·오늘 판이 모두 여기서 지금 키를 읽는다.
    internal static class Shortcuts
    {
        internal const string Today = "today", Reopen = "reopen", Font = "font", Compare = "compare",
            Search = "search", CopyPath = "copypath", ReopenTab = "reopentab", Invert = "invert", Swap = "swapfolder";

        internal static readonly List<Shortcut> All = new List<Shortcut>();

        private const Keys C = System.Windows.Forms.Keys.Control, S = System.Windows.Forms.Keys.Shift, A = System.Windows.Forms.Keys.Alt;

        static Shortcuts()
        {
            Add(Today, L.T("오늘 판 열고 닫기"), L.T("오늘 판"), L.T("연 파일·받은 파일을 옆에 볼 때"), System.Windows.Forms.Keys.F12);
            Add(Reopen, L.T("방금 연 파일 다시 열기"), L.T("방금 연 파일 다시 열기"), L.T("파일을 닫아 버렸을 때"), C | S | System.Windows.Forms.Keys.R);
            Add(Font, L.T("글꼴 크게 미리보기"), L.T("글꼴 크게 미리보기"), L.T("서류 글꼴을 고를 때"), C | S | System.Windows.Forms.Keys.G);
            Add(Compare, L.T("두 폴더 비교 / 해제"), L.T("두 폴더 비교 / 해제"), L.T("복사가 다 됐는지 볼 때"), C | S | System.Windows.Forms.Keys.D);
            Add(Search, L.T("PC 전체에서 파일 검색"), L.T("PC 전체에서 파일 검색"), L.T("둔 곳을 잊었을 때"), C | S | System.Windows.Forms.Keys.F);
            Add(CopyPath, L.T("폴더 경로 복사"), L.T("폴더 경로 복사"), L.T("폴더 주소를 붙여 넣을 때"), C | S | System.Windows.Forms.Keys.C);
            Add(ReopenTab, L.T("닫은 탭 되살리기"), L.T("닫은 탭 되살리기"), L.T("탭을 실수로 닫았을 때"), C | S | System.Windows.Forms.Keys.T);
            Add(Invert, L.T("선택 뒤집기"), L.T("선택 뒤집기"), L.T("몇 개만 빼고 다 고를 때"), C | S | System.Windows.Forms.Keys.I);
            Add(Swap, L.T("이전 폴더로 돌아가기"), L.T("이전 폴더로 돌아가기"), L.T("방금 있던 폴더와 지금 폴더를 오갈 때"), A | System.Windows.Forms.Keys.Back);
        }

        private static void Add(string id, string name, string helpName, string when, Keys key)
        {
            All.Add(new Shortcut { Id = id, Name = L.T(name), HelpName = helpName, When = L.T(when), Default = key, Keys = key });
        }

        // 설정 [취소]용: 지금 키를 통째로 적어 두고 그대로 되돌린다(하나씩 바꾸면 겹침 검사에 걸림)
        internal static string Snapshot() { return String.Join(",", All.Select(x => ((int)x.Keys).ToString()).ToArray()); }
        internal static void Restore(string snapshot)
        {
            string[] keys = snapshot.Split(',');
            for (int i = 0; i < All.Count && i < keys.Length; i++) All[i].Keys = (Keys)int.Parse(keys[i]);
        }

        internal static Shortcut Get(string id) { return All.First(x => x.Id == id); }
        internal static Shortcut ForHelp(string name) { return All.FirstOrDefault(x => x.HelpName == name); }
        internal static Keys Of(string id) { return Get(id).Keys; }
        internal static string Text(string id) { return KeyText(Of(id)); }   // 단축키가 없으면 ""
        internal static bool Is(Keys pressed, string id) { Keys k = Of(id); return k != System.Windows.Forms.Keys.None && pressed == k; }

        internal static string KeyText(Keys k)
        {
            if (k == System.Windows.Forms.Keys.None) return "";
            string s = "";
            if ((k & C) != 0) s += "Ctrl+";
            if ((k & S) != 0) s += "Shift+";
            if ((k & A) != 0) s += "Alt+";
            return s + KeyName(k & System.Windows.Forms.Keys.KeyCode);
        }

        private static string KeyName(Keys code)
        {
            if (code >= System.Windows.Forms.Keys.D0 && code <= System.Windows.Forms.Keys.D9) return ((int)(code - System.Windows.Forms.Keys.D0)).ToString();
            if (code >= System.Windows.Forms.Keys.NumPad0 && code <= System.Windows.Forms.Keys.NumPad9) return L.F("숫자판 {0}", (int)(code - System.Windows.Forms.Keys.NumPad0));
            switch ((int)code)
            {
                case 186: return ";";
                case 187: return "=";
                case 188: return ",";
                case 189: return "-";
                case 190: return ".";
                case 191: return "/";
                case 192: return "`";
                case 219: return "[";
                case 220: return "\\";
                case 221: return "]";
                case 222: return "'";
                case 8: return "Backspace";
                case 13: return "Enter";
                case 27: return "Esc";
                case 33: return "PageUp";
                case 34: return "PageDown";
            }
            return code.ToString();
        }

        // 이미 칸칸·Windows 가 쓰는 키: 바꿀 수 없다(이유를 알려 준다).
        private static string Reserved(Keys pressed)
        {
            Keys code = pressed & System.Windows.Forms.Keys.KeyCode, mods = pressed & System.Windows.Forms.Keys.Modifiers;
            bool navigation = code == System.Windows.Forms.Keys.Left || code == System.Windows.Forms.Keys.Right || code == System.Windows.Forms.Keys.Up || code == System.Windows.Forms.Keys.Down
                || code == System.Windows.Forms.Keys.Home || code == System.Windows.Forms.Keys.End || code == System.Windows.Forms.Keys.PageUp || code == System.Windows.Forms.Keys.PageDown;
            if (code == System.Windows.Forms.Keys.Tab) return L.T("Tab은 칸·탭을 옮겨 다닐 때 써요");
            if (code == System.Windows.Forms.Keys.Escape) return L.T("Esc는 닫기·취소에 써요");
            if (code == System.Windows.Forms.Keys.Enter) return L.T("Enter는 열기·확인에 써요");
            if (code == System.Windows.Forms.Keys.Space) return L.T("스페이스는 고르기·입력에 써요");
            if (code == System.Windows.Forms.Keys.Back && mods == System.Windows.Forms.Keys.None) return L.T("Backspace는 지우기·위 폴더에 써요");
            if (code == System.Windows.Forms.Keys.Delete) return L.T("Delete는 파일 지우기에 써요");
            if (code == System.Windows.Forms.Keys.Insert) return L.T("Insert는 복사·붙여넣기에 써요");
            if (code == System.Windows.Forms.Keys.PrintScreen || code == System.Windows.Forms.Keys.Apps) return L.T("Windows가 쓰는 키예요");
            if (navigation) return L.T("화살표·Home·End·PageUp·PageDown은 이동에 써요");
            if (code == System.Windows.Forms.Keys.F1) return L.T("F1은 사용법 창이에요");
            if (code == System.Windows.Forms.Keys.F2) return L.T("F2는 이름 바꾸기예요");
            if (code == System.Windows.Forms.Keys.F4) return mods == A ? L.T("Alt+F4는 창 닫기(Windows)예요") : L.T("F4는 주소 쓰기·창 닫기에 써요");
            if (code == System.Windows.Forms.Keys.F5 || code == System.Windows.Forms.Keys.F6) return L.T("F5·F6은 새로 고침·옆 칸 복사/이동이에요");
            if (code >= System.Windows.Forms.Keys.F7 && code <= System.Windows.Forms.Keys.F9 && mods == System.Windows.Forms.Keys.None) return L.T("F7·F8·F9는 미리보기·줄 구분·폴더 목록이에요");
            if (code == System.Windows.Forms.Keys.F10) return L.T("F10은 Windows 메뉴 키예요");
            if (mods == A) return code == System.Windows.Forms.Keys.D ? L.T("Alt+D는 주소 쓰기예요") : (code >= System.Windows.Forms.Keys.F1 && code <= System.Windows.Forms.Keys.F24 ? null : L.T("Alt+글자는 위 메뉴를 여는 키예요"));
            if (mods == C)
            {
                switch (code)
                {
                    case System.Windows.Forms.Keys.C: case System.Windows.Forms.Keys.X: case System.Windows.Forms.Keys.V:
                        return L.T("복사·잘라내기·붙여넣기 키예요");
                    case System.Windows.Forms.Keys.Z: case System.Windows.Forms.Keys.Y: return L.T("되돌리기·다시 하기 키예요");
                    case System.Windows.Forms.Keys.A: return L.T("모두 고르기 키예요");
                    case System.Windows.Forms.Keys.T: return L.T("Ctrl+T는 새 탭이에요");
                    case System.Windows.Forms.Keys.W: return L.T("Ctrl+W는 탭 닫기예요");
                    case System.Windows.Forms.Keys.D: return L.T("Ctrl+D는 즐겨찾기 추가예요");
                    case System.Windows.Forms.Keys.F: return L.T("Ctrl+F는 이름 찾기예요");
                    case System.Windows.Forms.Keys.L: return L.T("Ctrl+L은 주소 쓰기예요");
                    case System.Windows.Forms.Keys.D1: case System.Windows.Forms.Keys.D2: case System.Windows.Forms.Keys.D3: case System.Windows.Forms.Keys.D4:
                        return L.T("Ctrl+1~4는 칸 고르기예요");
                }
            }
            if (pressed == (C | S | System.Windows.Forms.Keys.N)) return L.T("Ctrl+Shift+N은 Windows의 새 폴더 키예요");
            return null;
        }

        private static bool IsModifierOnly(Keys code)
        {
            return code == System.Windows.Forms.Keys.None || code == System.Windows.Forms.Keys.ControlKey || code == System.Windows.Forms.Keys.ShiftKey || code == System.Windows.Forms.Keys.Menu
                || code == System.Windows.Forms.Keys.LControlKey || code == System.Windows.Forms.Keys.RControlKey || code == System.Windows.Forms.Keys.LShiftKey || code == System.Windows.Forms.Keys.RShiftKey
                || code == System.Windows.Forms.Keys.LMenu || code == System.Windows.Forms.Keys.RMenu;
        }

        // 이 키를 id 에 써도 되나: 되면 null, 안 되면 사람이 읽을 이유
        internal static string Check(Keys pressed, string id)
        {
            if (pressed == System.Windows.Forms.Keys.None) return null;     // '단축키 없음'
            Keys code = pressed & System.Windows.Forms.Keys.KeyCode;
            if (code == System.Windows.Forms.Keys.LWin || code == System.Windows.Forms.Keys.RWin) return L.T("Windows 키는 Windows가 써요");
            if (IsModifierOnly(code)) return L.T("Ctrl·Shift·Alt만으로는 안 돼요. 글자나 F키를 함께 누르세요");
            // 한/영·한자·IME 같은 특수 키
            if ((int)code == 21 || (int)code == 25 || (int)code == 229 || (int)code == 231) return L.T("한/영·한자 키는 글자 입력에 써요");
            string reason = Reserved(pressed);
            if (reason != null) return reason;
            bool function = code >= System.Windows.Forms.Keys.F1 && code <= System.Windows.Forms.Keys.F24;
            if (!function && (pressed & C) == 0) return L.T("글자·숫자는 Ctrl과 함께 눌러야 해요(F키는 혼자도 돼요)");
            Shortcut other = All.FirstOrDefault(x => x.Id != id && x.Keys == pressed);
            if (other != null) return L.F("「{0}」가 이미 쓰는 키예요", other.Name);
            return null;
        }

        internal static string Set(string id, Keys key)
        {
            string reason = Check(key, id);
            if (reason == null) Get(id).Keys = key;
            return reason;
        }

        internal static string Reset(string id) { return Set(id, Get(id).Default); }
        internal static void ResetAll() { foreach (Shortcut s in All) s.Keys = s.Default; }

        // 설정 파일: 바꾼 것만 "keys.<id>=<숫자>" 로 남긴다.
        internal static IEnumerable<string> Lines()
        {
            return All.Where(s => s.Keys != s.Default).Select(s => "keys." + s.Id + "=" + (int)s.Keys).ToList();
        }

        // 옛 설정(todayKey 0/1/2)도 읽는다. 겹치거나 막힌 값은 버리고 기본값(그것도 겹치면 '없음').
        internal static void Load(IDictionary<string, string> kv)
        {
            ResetAll();
            var wanted = new Dictionary<string, Keys>();
            foreach (Shortcut s in All)
            {
                string text; int value;
                if (kv.TryGetValue("keys." + s.Id, out text) && int.TryParse(text, out value)) wanted[s.Id] = (Keys)value;
                else if (s.Id == Today && kv.TryGetValue("todayKey", out text))
                {
                    if (text == "1") wanted[s.Id] = C | S | System.Windows.Forms.Keys.O;
                    else if (text == "2") wanted[s.Id] = System.Windows.Forms.Keys.None;
                }
            }
            foreach (string id in wanted.Keys) Get(id).Keys = System.Windows.Forms.Keys.None;     // 서로 맞바꾼 키도 읽히게 먼저 비운다
            foreach (var pair in wanted) Set(pair.Key, pair.Value);
            foreach (Shortcut s in All) if (wanted.ContainsKey(s.Id) && wanted[s.Id] != System.Windows.Forms.Keys.None && s.Keys == System.Windows.Forms.Keys.None) Set(s.Id, s.Default);
        }
    }

    // '새 키 누르기' 작은 창
    internal sealed class KeyCaptureDialog : Form
    {
        private readonly string id;
        internal readonly Label Message = new Label();
        internal Keys Chosen;

        internal KeyCaptureDialog(string id)
        {
            this.id = id;
            Text = L.T("새 단축키 누르기");
            FormBorderStyle = FormBorderStyle.FixedDialog; MinimizeBox = MaximizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(430, 190);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = ExplorerTheme.UiFont(9.5f);
            Shortcut s = Shortcuts.Get(id);
            var head = new Label { Text = L.F("「{0}」에 쓸 키를 지금 누르세요.\n예: F3, Ctrl+Shift+O, Ctrl+Alt+H  ·  Esc = 취소", s.Name), UseMnemonic = false };
            head.SetBounds(16, 16, 398, 52);
            Message.Text = L.T("지금 키: ") + (s.Keys == Keys.None ? L.T("단축키 없음") : Shortcuts.KeyText(s.Keys));
            Message.UseMnemonic = false;
            Message.SetBounds(16, 76, 398, 52);
            var none = new RoundedButton { Text = L.T("단축키 없음으로"), TabStop = false }; none.SetBounds(16, 142, 170, 36);
            none.Click += delegate { Chosen = Keys.None; DialogResult = DialogResult.OK; };
            var cancel = new RoundedButton { Text = L.T("취소"), TabStop = false, DialogResult = DialogResult.Cancel }; cancel.SetBounds(310, 142, 104, 36);
            Controls.AddRange(new Control[] { head, Message, none, cancel });
            CancelButton = cancel;
            MainForm.ApplySkinTo(this);
        }

        // 눌린 키 하나를 처리: 쓸 수 있으면 true(창을 닫음), 아니면 이유를 보여 주고 계속 기다림
        internal bool Take(Keys pressed)
        {
            Keys code = pressed & Keys.KeyCode;
            if (pressed == Keys.Escape) { DialogResult = DialogResult.Cancel; return false; }
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu) return false;   // 아직 누르는 중
            string reason = Shortcuts.Check(pressed, id);
            if (reason != null) { Message.Text = "⚠ " + Shortcuts.KeyText(pressed) + L.T(" 은(는) 못 써요\n") + reason; return false; }
            Chosen = pressed; DialogResult = DialogResult.OK;
            return true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Alt | Keys.F4)) return base.ProcessCmdKey(ref msg, keyData);
            Take(keyData);
            return true;
        }
    }

    // 설정 > '단축키 바꾸기' 창
    internal sealed class ShortcutDialog : Form
    {
        private readonly Action changed;
        internal readonly Dictionary<string, Label> KeyLabels = new Dictionary<string, Label>();
        internal readonly Label Result = new Label();

        internal ShortcutDialog(Action changed)
        {
            this.changed = changed;
            Text = L.T("단축키 바꾸기");
            FormBorderStyle = FormBorderStyle.FixedDialog; MinimizeBox = MaximizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = ExplorerTheme.UiFont(9.5f);
            var intro = new Label {
                Text = L.T("자주 쓰는 기능을 내 손에 편한 키로 바꿀 때 써요.\n[바꾸기]를 누르고 새 키를 누르면 바로 보이고(메뉴·툴팁·오늘 판), [저장]해야 남아요.\n겹치는 키와 복사·붙여넣기 같은 Windows·필수 키는 막아 둬요.") };
            intro.SetBounds(16, 12, 628, 62);
            Controls.Add(intro);
            int y = 82;
            foreach (Shortcut item in Shortcuts.All)
            {
                Shortcut s = item;
                var name = new Label { Text = s.Name + "\n" + s.When, UseMnemonic = false };
                name.SetBounds(16, y + 1, 250, 40);
                var key = new Label { TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
                key.SetBounds(270, y + 4, 156, 32);
                var change = new RoundedButton { Text = L.T("바꾸기"), AccessibleName = s.Name + L.T(" 단축키 바꾸기") };
                change.SetBounds(430, y + 6, 90, 28);
                change.Click += delegate
                {
                    using (var capture = new KeyCaptureDialog(s.Id))
                        if (capture.ShowDialog(this) == DialogResult.OK) Apply(s.Id, capture.Chosen);
                };
                var back = new RoundedButton { Text = L.T("기본값"), AccessibleName = s.Name + L.T(" 단축키 기본값") };
                back.SetBounds(526, y + 6, 118, 28);
                back.Text = L.T("기본 ") + Shortcuts.KeyText(s.Default);
                back.Click += delegate { Apply(s.Id, s.Default); };
                KeyLabels[s.Id] = key;
                Controls.AddRange(new Control[] { name, key, change, back });
                y += 46;
            }
            Result.UseMnemonic = false;
            Result.SetBounds(16, y + 6, 628, 24);
            var all = new RoundedButton { Text = L.T("모두 기본값으로") }; all.SetBounds(16, y + 36, 170, 36);
            all.Click += delegate { Shortcuts.ResetAll(); changed(); ShowKeys(); Result.Text = L.T("모두 처음 단축키로 되돌렸어요."); };
            var store = new RoundedButton { Text = L.T("저장"), DialogResult = DialogResult.OK, Kind = Kind.Primary }; store.SetBounds(430, y + 36, 104, 36);
            var close = new RoundedButton { Text = L.T("취소"), DialogResult = DialogResult.Cancel }; close.SetBounds(540, y + 36, 104, 36);
            Controls.AddRange(new Control[] { Result, all, store, close });
            string was = Shortcuts.Snapshot();
            SaveAsk.Attach(this, close, () => Shortcuts.Snapshot() != was);
            FormClosed += delegate { if (DialogResult != DialogResult.OK && Shortcuts.Snapshot() != was) { Shortcuts.Restore(was); changed(); } };
            ClientSize = new Size(660, y + 82);
            MainForm.ApplySkinTo(this);
            mono = new Font("Consolas", KeyLabels[Shortcuts.All[0].Id].Font.Size);
            ShowKeys();
        }

        private readonly Font mono;

        internal bool Apply(string id, Keys key)
        {
            Shortcut s = Shortcuts.Get(id);
            string reason = Shortcuts.Set(id, key);
            if (reason != null) { Result.Text = L.T("⚠ 못 바꿨어요: ") + reason; return false; }
            changed(); ShowKeys();
            Result.Text = "「" + s.Name + "」 → " + (key == Keys.None ? L.T("단축키 없음") : Shortcuts.KeyText(key));
            return true;
        }

        private void ShowKeys()
        {
            foreach (Shortcut s in Shortcuts.All)
            {
                KeyLabels[s.Id].Font = s.Keys == Keys.None ? Font : mono;   // C안: 키 이름은 Consolas
                KeyLabels[s.Id].Text = s.Keys == Keys.None ? L.T("없음") : Shortcuts.KeyText(s.Keys);
            }
        }
    }
}
