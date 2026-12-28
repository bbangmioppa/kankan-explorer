using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.27.0 '이름 한꺼번에 바꾸기' 첫 화면을 한글의 '찾아 바꾸기'처럼: 찾을 내용·바꿀 내용·띄어쓰기 무시 + 이름 맨 뒤에 사업명 붙이기.
    //  순서는 늘 1) 찾아 바꾸기 → 2) 사업명 붙이기. 미리보기와 실제 바꾸기가 같은 계획(Build)을 쓰므로 결과가 어긋나지 않는다.
    //  규칙 파일·프리셋 모양은 그대로 두고, 이 화면에서는 안 쓰는 RuleSuffix 칸에 표시(Mark)를 붙여 같이 적는다(옛 판은 그냥 무시).
    static class RenameMore
    {
        const char Mark = '\u2063'; const string Sep = "_";
        sealed class Extra { public TextBox Tail; public CheckBox Loose; public bool Took, Setting; }
        sealed class Info { public int Hits, Files, Already; public List<string> Open = new List<string>(); }
        static readonly ConditionalWeakTable<object, Extra> extras = new ConditionalWeakTable<object, Extra>();
        static readonly ConditionalWeakTable<object, Info> infos = new ConditionalWeakTable<object, Info>();
        static Type batch, dialog, plan, options; static MethodInfo badName, tooLong, blocked, stamp; static FieldInfo nowField;
        static bool wantTail, saying; internal static List<string> LastOpen = new List<string>();

        public static void Install()
        {
            batch = Live.Kind("RenameBatch"); dialog = Live.Kind("RenameDialog"); plan = Live.Kind("RenamePlan"); options = Live.Kind("RenameOptions");
            badName = batch.GetMethod("BadNameReason", View.All); tooLong = batch.GetMethod("LengthReason", View.All); stamp = batch.GetMethod("DateStamp", View.All); nowField = batch.GetField("NowOverride", View.All); blocked = Live.Kind("ProtectedFolders").GetMethods(View.All).Single(m => m.Name == "IsBlocked" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string));
            var build = batch.GetMethods(View.All).Single(m => m.Name == "Build"); var opt = dialog.GetMethod("Options", View.All); var run = dialog.GetMethod("DoRun", View.All);
            if (badName == null || tooLong == null || stamp == null || nowField == null || build.GetParameters().Length != 2 || !build.IsStatic || opt == null || opt.IsStatic || opt.GetParameters().Length != 0 || run == null || run.IsStatic || run.GetParameters().Length != 0 || plan.IsValueType || options.IsValueType) throw new Exception("이름 바꾸기 모양이 달라요");
            foreach (var n in new[] { "tbFind", "tbRepl", "cbCase", "cbExt", "tbRuleSuffix", "findPanel", "rbFind", "status", "plans", "cbPreset", "btnPresetLoad", "again" }) if (dialog.GetField(n, View.All) == null) throw new Exception("이름 바꾸기 창에 " + n + " 이 없어요");
            Func<string, MethodInfo> mine = n => typeof(RenameMore).GetMethod(n, View.All);
            SafeUnzip.Detour.Put(build, mine("Build")); SafeUnzip.Detour.Put(opt, mine("Options")); SafeUnzip.Detour.Put(run, mine("DoRun"));
            Menu(); Help();
        }
        static string T(string s) { return (string)View.Call(Live.Kind("L"), "T", s); }

        // ── 규칙 읽기 ──
        sealed class Rule
        {
            public bool Rul, Num, Date, Paren, Case, Ext, First, Block, DFront, DTime, Seq, SFront, Loose; public string Find, Repl, Base, Pre, Suf, Tail = ""; public int Start, Digits, DKind;
            public Rule(object o)
            {
                Func<string, bool> b = n => (bool)View.Get(o, n); Func<string, string> s = n => (string)View.Get(o, n) ?? "";
                Rul = b("RuleMode"); Num = b("NumberMode"); Date = b("DateMode"); Paren = b("DateParen"); Case = b("CaseSensitive"); Ext = b("WithExt"); First = b("NumberFirst"); Block = b("BlockOnConflict"); DFront = b("RuleDateFront"); DTime = b("RuleDateTime"); Seq = b("RuleUseSeq"); SFront = b("RuleSeqFront");
                Find = s("Find"); Repl = s("Repl"); Base = s("Base"); Pre = s("RulePrefix"); Suf = s("RuleSuffix"); Start = (int)View.Get(o, "Start"); Digits = Math.Max(1, Math.Min(9, (int)View.Get(o, "Digits"))); DKind = (int)View.Get(o, "RuleDateKind");
                if (!Rul && !Num && !Date) Unpack(Suf, out Tail, out Loose);
            }
        }
        static string Pack(string tail, bool loose) { return Mark + (loose ? "1" : "0") + tail; }
        static bool Unpack(string s, out string tail, out bool loose) { tail = ""; loose = false; if (string.IsNullOrEmpty(s) || s[0] != Mark || s.Length < 2) return false; loose = s[1] == '1'; tail = s.Substring(2); return true; }

        // ── 찾아 바꾸기: 적은 글자 그대로(괄호·점·별표도 글자). 띄어쓰기 무시면 '보고서'로 '보고 서'도 찾는다 ──
        internal static string Swap(string text, string find, string repl, bool match, bool loose, ref int hits)
        {
            if (find.Length == 0) return text; string tight = loose ? Regex.Replace(find, @"\s+", "") : find; string pat = tight.Length > 0 && loose ? string.Join(@"\s*", tight.Select(c => Regex.Escape(c.ToString())).ToArray()) : Regex.Escape(find);
            var re = new Regex(pat, match ? RegexOptions.None : RegexOptions.IgnoreCase); int n = re.Matches(text).Count;
            if (n == 0 && !text.IsNormalized()) { string whole = text.Normalize(); n = re.Matches(whole).Count; if (n > 0) text = whole; }      // 맥에서 온 풀린 한글 이름
            hits += n; return n == 0 ? text : re.Replace(text, repl.Replace("$", "$$"));
        }
        // 사업명 앞에 구분 글자를 안 적었으면 '_' 로 잇는다(날짜·번호 붙이기와 같은 방식)
        internal static string Tailed(string tail) { tail = tail.TrimEnd(); return tail.Trim().Length == 0 ? "" : "_-. ([{".IndexOf(tail[0]) >= 0 ? tail : Sep + tail; }
        // 이름 속에 사업명이 이미 따로 들어 있나? 'A사업'은 'AA사업'이나 'A사업부'와 다르다
        internal static bool Has(string stem, string tail)
        {
            string key = tail.Trim().TrimStart('_', '-', '.', ' ').Normalize(), s = stem.Normalize(); if (key.Length == 0) return false;
            for (int i = s.IndexOf(key, StringComparison.OrdinalIgnoreCase); i >= 0; i = s.IndexOf(key, i + 1, StringComparison.OrdinalIgnoreCase))
            {
                int e = i + key.Length; bool head = i == 0 || !char.IsLetterOrDigit(s[i - 1]) || !char.IsLetterOrDigit(key[0]), foot = e == s.Length || !char.IsLetterOrDigit(s[e]) || !char.IsLetterOrDigit(key[key.Length - 1]);
                if (head && foot) return true;
            }
            return false;
        }

        // ── 다른 프로그램이 열어 둔 파일 ──
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr like);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static readonly Dictionary<string, KeyValuePair<int, bool>> held = new Dictionary<string, KeyValuePair<int, bool>>(StringComparer.OrdinalIgnoreCase);
        static bool Held(string path)
        {
            int now = Environment.TickCount; KeyValuePair<int, bool> v; lock (held) if (held.TryGetValue(path, out v) && unchecked(now - v.Key) >= 0 && unchecked(now - v.Key) < 4000) return v.Value;
            bool on = false; var h = CreateFileW(path, 0x10000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero); if (h == new IntPtr(-1)) on = Marshal.GetLastWin32Error() == 32; else CloseHandle(h);      // 이름을 바꿀 권리로 열어만 보고 닫는다
            lock (held) held[path] = new KeyValuePair<int, bool>(now, on); return on;
        }

        // ── RenameBatch.Build 자리: 본체와 같은 차례·같은 말. 다른 것은 찾아 바꾸기 화면(사업명·띄어쓰기)과 열린 파일 건너뛰기, 빈 이름 막기뿐 ──
        [MethodImpl(MethodImplOptions.NoInlining)]
        static object Build(string[] paths, object o)
        {
            var r = new Rule(o); var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(plan)); var info = new Info(); infos.Add(list, info); var all = new List<P>();
            var sel = new HashSet<string>(paths.Select(p => p.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase); DateTime now = (DateTime?)nowField.GetValue(null) ?? DateTime.Now; string tail = Tailed(r.Tail);
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i].TrimEnd('\\'); var x = new P { Old = p, OldName = Path.GetFileName(p), Dir = Directory.Exists(p) }; bool whole = x.Dir || !r.Rul && r.Ext; string ext = whole ? "" : Path.GetExtension(x.OldName), stem = x.OldName.Substring(0, x.OldName.Length - ext.Length), ns;
                Func<DateTime> changed = () => { try { return x.Dir ? Directory.GetLastWriteTime(p) : File.GetLastWriteTime(p); } catch { return now; } };
                if (r.Rul)
                {
                    string date = r.DKind == 1 || r.DKind == 2 ? (r.DKind == 2 ? changed() : now).ToString(r.DTime ? "yyyyMMdd_HHmm" : "yyyyMMdd", CultureInfo.InvariantCulture) : "", seq = r.Seq ? (r.Start + i).ToString("D" + r.Digits, CultureInfo.InvariantCulture) : "";
                    ns = r.Pre + (date != "" && r.DFront ? date + "_" : "") + (seq != "" && r.SFront ? seq + "_" : "") + stem + (date != "" && !r.DFront ? "_" + date : "") + (seq != "" && !r.SFront ? "_" + seq : "") + r.Suf;
                }
                else if (r.Date) { if (Dated(x.OldName)) { ns = stem; x.DateSkip = true; } else ns = (string)stamp.Invoke(null, new object[] { changed(), r.Paren }) + "_" + stem; }
                else if (r.Num) { string num = (r.Start + i).ToString("D" + r.Digits, CultureInfo.InvariantCulture), b = r.Base.Length > 0 ? r.Base : stem; ns = r.First ? num + "_" + b : b + "_" + num; }
                else
                {
                    if (tail != "" && stem == "" && ext != "") { stem = ext; ext = ""; }      // '.설정'처럼 점으로 시작하는 이름
                    int was = info.Hits; ns = Swap(stem, r.Find, r.Repl, r.Case, r.Loose, ref info.Hits); if (info.Hits > was) info.Files++;
                    string end = ext; if (r.Ext && !x.Dir) { end = Path.GetExtension(ns); ns = ns.Substring(0, ns.Length - end.Length); }
                    if (ns.Trim().Length == 0 && stem.Trim().Length > 0) x.Empty = true;
                    if (tail != "" && !x.Empty) { if (Has(ns, tail)) { x.Already = true; info.Already++; } else ns += tail; }
                    ext = end;
                }
                x.NewName = ns + ext; all.Add(x);
            }
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in all)
            {
                if (x.NewName == x.OldName) { x.Skip = true; x.State = x.DateSkip ? T("건너뜀 · 이미 날짜 있음") : x.Already ? "건너뜀 · 이미 붙어 있음" : T("그대로"); taken.Add(x.Old); continue; }
                string why = x.Empty ? T("빈 이름") : (string)badName.Invoke(null, new object[] { x.NewName }); if (why != null) { x.Error = true; x.State = T("⚠ 경고: ") + why; continue; }
                x.NewPath = Path.Combine(Path.GetDirectoryName(x.Old), x.NewName);
                if ((bool)blocked.Invoke(null, new object[] { x.NewPath })) { x.Error = true; x.State = T("⚠ 경고: 보호 이름(쓸 수 없음)"); continue; }
                if (!x.Dir && Held(x.Old)) { x.Skip = true; x.State = "건너뜀 · 열려 있는 파일"; x.NewPath = null; info.Open.Add(x.OldName); taken.Add(x.Old); }
            }
            foreach (var x in all.Where(x => !x.Skip)) for (string up = Path.GetDirectoryName(x.Old); !string.IsNullOrEmpty(up); up = Path.GetDirectoryName(up)) if (sel.Contains(up)) { x.Error = true; x.State = T("⚠ 경고: 위 폴더도 같이 골랐어요"); break; }
            // v1.35.1 못 바꾸는 파일은 그 자리에 그대로 남아요. 전에는 비는 자리로 셈해서, 다른 파일을 그 이름으로 바꾸려다 전체가 실패했어요.
            // 못 바꾸는 것이 새로 나오면 처음부터 다시 정해요(나올 때마다 하나씩 줄어 꼭 끝나요)
            foreach (var x in all) { x.WantName = x.NewName; x.WantPath = x.NewPath; }
            var stay = taken; for (bool again = true; again; )
            {
            again = false; taken = new HashSet<string>(stay, StringComparer.OrdinalIgnoreCase); foreach (var x in all.Where(x => x.Error)) taken.Add(x.Old);
            foreach (var x in all.Where(x => !x.Skip && !x.Error).ToList())
            {
                x.NewName = x.WantName; x.NewPath = x.WantPath; string target = x.NewPath; bool numbered = false; int n = 1;
                while (taken.Contains(target) || (File.Exists(target) || Directory.Exists(target)) && !sel.Contains(target))
                {
                    if (r.Block) { x.Error = true; x.State = T("⚠ 경고: 같은 이름이 있어요(막음)"); break; }
                    n++; string ext = x.Dir || !r.Rul && r.Ext ? "" : Path.GetExtension(x.NewName), stem = x.NewName.Substring(0, x.NewName.Length - ext.Length); target = Path.Combine(Path.GetDirectoryName(x.Old), stem + " (" + n + ")" + ext); numbered = true;
                    if (n > 9999) { x.Error = true; x.State = T("⚠ 경고: 번호를 못 붙여요"); break; }
                }
                if (x.Error) { again = true; break; } taken.Add(target); if (numbered) { x.NewPath = target; x.NewName = Path.GetFileName(target); x.State = T("번호 붙임"); } else x.State = T("바뀜");
                string lw = (string)tooLong.Invoke(null, new object[] { x.Old, x.NewPath, x.Dir }); if (lw != null) { x.Error = true; x.State = T("⚠ 경고: ") + lw; again = true; break; }
            }
            }
            foreach (var x in all)
            {
                var y = Activator.CreateInstance(plan, true); View.Set(y, "Old", x.Old); View.Set(y, "OldName", x.OldName); View.Set(y, "NewPath", x.NewPath); View.Set(y, "NewName", x.NewName); View.Set(y, "State", x.State); View.Set(y, "Skip", x.Skip); View.Set(y, "Error", x.Error); View.Set(y, "DateSkip", x.DateSkip); list.Add(y);
            }
            return list;
        }
        sealed class P { public string Old, OldName, NewName, NewPath, WantName, WantPath, State = ""; public bool Dir, Skip, Error, DateSkip, Already, Empty; }
        static bool Dated(string n) { return n.Length >= 8 && n.Take(8).All(c => c >= '0' && c <= '9') && (n.Length == 8 || n[8] < '0' || n[8] > '9'); }

        // ── RenameDialog.Options 자리 ──
        [MethodImpl(MethodImplOptions.NoInlining)]
        static object Options(object self)
        {
            Extra x = null; View.Try("이름 바꾸기 화면", () => x = Dress((Form)self)); Func<string, Control> c = n => (Control)View.Get(self, n); Func<string, bool> on = n => { var q = View.Get(self, n); return q is CheckBox ? ((CheckBox)q).Checked : ((RadioButton)q).Checked; };
            Func<string, int> num = n => (int)((NumericUpDown)c(n)).Value, at = n => ((ComboBox)c(n)).SelectedIndex; bool rul = on("rbRule"), find = on("rbFind"); var o = Activator.CreateInstance(options, true); Action<string, object> put = (n, v) => View.Set(o, n, v);
            put("RuleMode", rul); put("NumberMode", on("rbNum")); put("Find", c("tbFind").Text); put("Repl", c("tbRepl").Text); put("CaseSensitive", on("cbCase")); put("WithExt", on("cbExt")); put("Base", c("tbBase").Text);
            put("Start", num(rul ? "nudRuleStart" : "nudStart")); put("Digits", num(rul ? "nudRuleDigits" : "nudDigits")); put("NumberFirst", on("rbFront")); put("BlockOnConflict", on("rbBlock")); put("DateMode", on("rbDate")); put("DateParen", on("rbDateParen"));
            string suf = c("tbRuleSuffix").Text; if (find && x != null && (x.Tail.Text.Trim() != "" || x.Loose.Checked)) suf = Pack(x.Tail.Text, x.Loose.Checked);
            put("RulePrefix", c("tbRulePrefix").Text); put("RuleSuffix", suf); put("RuleDateKind", Math.Max(0, at("cbRuleDate"))); put("RuleDateFront", at("cbRuleDatePos") != 1); put("RuleDateTime", on("cbRuleDateTime")); put("RuleUseSeq", on("cbRuleSeq")); put("RuleSeqFront", at("cbRuleSeqPos") == 1); return o;
        }

        // 창이 처음 규칙을 읽을 때(보이기 직전) 한 번 꾸민다
        static Extra Dress(Form f)
        {
            Extra x; if (extras.TryGetValue(f, out x)) return x; x = new Extra(); extras.Add(f, x); var me = x;
            var panel = (Panel)View.Get(f, "findPanel"); var find = (TextBox)View.Get(f, "tbFind"); var repl = (TextBox)View.Get(f, "tbRepl"); var suffix = (TextBox)View.Get(f, "tbRuleSuffix"); var mode = (RadioButton)View.Get(f, "rbFind"); var tips = (ToolTip)View.Get(f, "tips"); float k = f.CurrentAutoScaleDimensions.Width > 0 ? f.CurrentAutoScaleDimensions.Width / 96f : 1; Func<int, int> px = v => (int)Math.Round(v * k);
            mode.Text = "찾아 바꾸기 · 사업명 붙이기"; tips.SetToolTip(mode, "이름 속 글자를 다른 글자로 바꾸고, 이름 맨 뒤에 사업명을 붙여요.");
            foreach (var l in panel.Controls.OfType<Label>().ToList()) { if (l.Text == T("찾을 글자")) l.Text = "찾을 내용"; else if (l.Text == T("바꿀 글자")) l.Text = "바꿀 내용"; else { panel.Controls.Remove(l); l.Dispose(); } }
            x.Loose = new CheckBox { Text = "띄어쓰기 무시", AutoSize = true, Left = px(440), Top = px(32) }; x.Tail = new TextBox { Left = px(84), Top = px(58), Width = px(200) };
            var name = new Label { Text = "사업명", AutoSize = true, Left = px(12), Top = px(62) }; var eg = new Label { Text = "이름 맨 뒤, 확장자 앞에 붙어요. 예: 설계내역서_○○사업.xlsx", AutoSize = true, Left = px(304), Top = px(62) };
            panel.Controls.AddRange(new Control[] { x.Loose, name, x.Tail, eg }); panel.Height = Math.Max(panel.Height, px(86)); x.Tail.TabIndex = 90; x.Loose.TabIndex = 80;
            tips.SetToolTip(find, "바꾸고 싶은 글자를 적어요. 괄호·점·별표도 적은 그대로 찾아요."); tips.SetToolTip(x.Loose, "켜면 '보고서'로 '보고 서'도 찾아요."); tips.SetToolTip(x.Tail, "이름 맨 뒤에 붙일 사업명이에요. '_'로 이어 붙여요. 이미 붙은 파일은 건너뛰어요.");
            View.Call(Live.Kind("MainForm"), "ApplySkinTo", panel);
            Action again = () => { if (!me.Setting) View.Call(f, "SchedulePreview"); }; Take(f, x, suffix);
            x.Tail.TextChanged += (s, e) => again(); x.Loose.CheckedChanged += (s, e) => again(); suffix.TextChanged += (s, e) => { if (Take(f, me, suffix)) again(); };
            // 프리셋·지난번 규칙을 채운 뒤: 그 규칙에 사업명이 없으면 비운다
            Action filled = () => { bool took = me.Took; me.Took = false; if (took || !mode.Checked || (me.Tail.Text == "" && !me.Loose.Checked)) return; me.Setting = true; me.Tail.Text = ""; me.Loose.Checked = false; me.Setting = false; ((System.Windows.Forms.Timer)View.Get(f, "debounce")).Stop(); View.Call(f, "StartPreview"); };      // 바로 다시 계산해야 옛 규칙으로 만든 표가 잠깐도 안 보인다
            var preset = (ComboBox)View.Get(f, "cbPreset"); preset.SelectedIndexChanged += (s, e) => { if (!(bool)View.Get(f, "updatingPresets") && !(bool)View.Get(f, "busy") && preset.SelectedIndex >= 0) filled(); };
            ((Button)View.Get(f, "btnPresetLoad")).Click += (s, e) => { if (preset.SelectedIndex >= 0) filled(); }; ((Button)View.Get(f, "again")).Click += (s, e) => filled(); x.Took = false;
            var status = (Label)View.Get(f, "status"); status.TextChanged += (s, e) => View.Try("이름 바꾸기 안내", () => Say(f, status));
            Rest.Presets(f);      // 불러오지 않은 프리셋이 고른 것처럼 보이지 않게
            if (wantTail)
            {
                wantTail = false; me.Setting = true; mode.Checked = true; find.Text = ""; repl.Text = ""; me.Loose.Checked = false; me.Setting = false; f.BeginInvoke((Action)(() => { me.Tail.Focus(); me.Tail.SelectAll(); }));
            }
            return x;
        }
        static bool Take(Form f, Extra x, TextBox suffix)
        {
            string tail; bool loose; if (!Unpack(suffix.Text, out tail, out loose)) return false; x.Setting = true; x.Took = true; x.Tail.Text = tail; x.Loose.Checked = loose; suffix.Text = ""; x.Setting = false; return true;
        }
        static void Say(Form f, Label status)
        {
            string t = status.Text; if (saying || !t.StartsWith("고른 ")) return; Info i; if (!infos.TryGetValue(View.Get(f, "plans"), out i)) return;
            string more = (((RadioButton)View.Get(f, "rbFind")).Checked && ((TextBox)View.Get(f, "tbFind")).Text != "" ? " · 찾은 곳 " + i.Hits + "군데(파일 " + i.Files + "개)" : "") + (i.Already > 0 ? " · 이미 붙어 있음 " + i.Already + "개" : "") + (i.Open.Count > 0 ? " · 열려 있어 건너뜀 " + i.Open.Count + "개" : ""); if (more == "") return;
            int at = t.IndexOf('\n'); saying = true; try { status.Text = at < 0 ? t + more : t.Substring(0, at) + more + t.Substring(at); } finally { saying = false; }
        }

        // ── RenameDialog.DoRun 자리: 누르는 순간 새로 열린 파일이 있으면 표를 먼저 고쳐 보여 준다 ──
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void DoRun(object self)
        {
            var f = (Form)self; var plans = (IList)View.Get(f, "plans"); var go = plans.Cast<object>().Where(p => !(bool)View.Get(p, "Skip") && !(bool)View.Get(p, "Error")).Select(p => (string)View.Get(p, "Old")).ToList(); if (go.Count == 0) return; string title = T("이름 한꺼번에 바꾸기");
            lock (held) held.Clear(); var fresh = go.Where(p => !Directory.Exists(p) && Held(p)).Select(Path.GetFileName).ToList();
            if (fresh.Count > 0) { View.Call(f, "StartPreview"); MessageBox.Show(f, "다른 프로그램에서 열려 있는 파일이 있어요. 이 파일은 건너뛰게 표를 고쳤어요.\n" + Few(fresh) + "\n\n표를 보고 [바꾸기]를 다시 눌러 주세요.", title, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Info i; LastOpen = infos.TryGetValue(plans, out i) ? i.Open : new List<string>();
            string ask = string.Format(T("{0}개의 이름을 바꿀까요?\n(지우는 건 없고, 나중에 [되돌리기]로 원래대로 돌릴 수 있어요)"), go.Count) + (LastOpen.Count > 0 ? "\n\n열려 있는 파일 " + LastOpen.Count + "개는 건너뛰어요.\n" + Few(LastOpen) : "");
            if (MessageBox.Show(f, ask, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return; View.Call(f, "StartRun");
        }
        static string Few(List<string> n) { return string.Join("\n", n.Take(5).Select(x => "· " + x).ToArray()) + (n.Count > 5 ? "\n· 그 밖에 " + (n.Count - 5) + "개" : ""); }
        internal static string Skipped() { return LastOpen.Count == 0 ? "" : "\n\n열려 있어서 건너뛴 파일 " + LastOpen.Count + "개:\n" + Few(LastOpen); }

        // ── 오른쪽 클릭: '이름 한꺼번에 바꾸기…' 바로 아래에 '이름 뒤에 사업명 붙이기…' ──
        static void Menu()
        {
            string body = T("이름 한꺼번에 바꾸기…"), mine = "이름 뒤에 사업명 붙이기…";
            Live.RowsCame += r =>
            {
                var menu = r.List.ContextMenuStrip; if (menu == null || menu.Items.Cast<ToolStripItem>().Any(i => i.Text == mine)) return; var item = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == body); if (item == null) return;
                var add = new ToolStripMenuItem(mine) { Visible = false }; add.Click += (s, e) => { wantTail = true; try { View.Call(r.Box, "OpenBatchRename"); } finally { wantTail = false; } }; menu.Items.Insert(menu.Items.IndexOf(item) + 1, add);
                menu.Opening += (s, e) => add.Visible = item.Available; item.AvailableChanged += (s, e) => add.Visible = item.Available;
            };
        }
        static void Help()
        {
            var all = (IList)View.Get(Live.Kind("HelpTable"), "All"); var h = all.Cast<object>().FirstOrDefault(x => (string)View.Get(x, "Name") == "이름 한꺼번에 바꾸기"); if (h == null) return;
            View.Set(h, "how", (string)View.Get(h, "how") + "\n사업명만 붙일 때는 오른쪽 클릭 → [이름 뒤에 사업명 붙이기…]예요. 설계내역서.xlsx → 설계내역서_○○사업.xlsx\n찾아 바꾸기는 '바꿀 내용'을 비우면 찾은 글자를 지워요.");
        }
    }
}
