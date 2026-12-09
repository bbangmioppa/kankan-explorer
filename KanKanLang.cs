// 다국어(한국어·영어) 엔진 — 한국어 원문을 키로 쓰는 사전.
//  · 화면 글자는 L.T("한국어 원문") 으로 감싸요. 영어 모드에서 사전에 짝이 있으면 영어, 없으면 한국어 그대로 나와요.
//  · 영어 사전 = exe 안에 든 lang_en.tsv(build.bat /resource). data\lang\en.tsv 가 있으면 그쪽이 먼저예요(글자 하나만 고쳐도 됨).
//  · 파일 모양: 한 줄에 "한국어⇥English"(탭으로 나눔). 줄바꿈은 \n, 탭은 \t, 역슬래시는 \\ 로 적어요. '#'로 시작하는 줄은 설명.
//  · 어느 말로 보일지: data\lang.txt 한 줄(auto·ko·en). auto = PC 표시 언어가 한국어면 한국어, 아니면 영어. 바꾸면 다시 켠 뒤부터 적용돼요.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace KanKan
{
    internal static class L
    {
        private static Dictionary<string, string> toEnglish;    // 한국어 → 영어
        private static Dictionary<string, string> toKorean;     // 영어 → 한국어 (글자가 '이름표' 구실을 하는 곳에서 되돌려 읽을 때)
        private static volatile bool ready;
        private static bool english, initializing;
        private static readonly object initLock = new object();

        // 설정 값: "auto" · "ko" · "en"
        internal static string Setting
        {
            get
            {
                try
                {
                    string env = Environment.GetEnvironmentVariable("KANKAN_LANG");   // 점검용(평소엔 안 씀)
                    if (!String.IsNullOrEmpty(env)) return env.Trim().ToLowerInvariant();
#if KANKAN_TESTS
                    return "ko";   // 시험은 한국어 글자로 비교하니 한국어로 고정
#else
                    string f = Path.Combine(Store.Dir, "lang.txt");
                    if (File.Exists(f))
                    {
                        string v = File.ReadAllText(f, Encoding.UTF8).Trim().ToLowerInvariant();
                        if (v == "ko" || v == "en" || v == "auto") return v;
                    }
#endif
                }
                catch { }
                return "auto";
            }
        }

        // 설정 값을 파일에 적어요(다시 켠 뒤부터 적용). auto 면 파일을 지워요.
        internal static void SaveSetting(string value)
        {
            try
            {
                string f = Path.Combine(Store.Dir, "lang.txt");
                if (value == "auto") { if (File.Exists(f)) File.Delete(f); }
                else File.WriteAllText(f, value, new UTF8Encoding(false));
            }
            catch (Exception ex) { Program.Log("언어 설정 저장 실패: " + ex.Message); }
        }

        internal static readonly string[] Modes = { "auto", "ko", "en" };

        // 설정 창에 보이는 저장된 값(점검용 환경변수·시험 고정과 상관없이 파일 값)
        internal static string Saved
        {
            get
            {
                try
                {
                    string f = Path.Combine(Store.Dir, "lang.txt");
                    if (File.Exists(f)) { string v = File.ReadAllText(f, Encoding.UTF8).Trim().ToLowerInvariant(); if (v == "ko" || v == "en") return v; }
                }
                catch { }
                return "auto";
            }
        }

        internal static bool English { get { Init(); return english; } }

        private static void Init()
        {
            if (ready) return;
            lock (initLock)    // 뒤에서 도는 일도 L을 부를 수 있어요: 사전을 다 읽은 뒤에만 ready
            {
                if (ready || initializing) return;   // 사전을 읽다가 L을 다시 부르면(로그 등) 한국어로 둬요
                initializing = true;
                try { InitLocked(); } finally { initializing = false; }
                ready = true;
            }
        }

        private static void InitLocked()
        {
            try
            {
                string s = Setting;
                english = s == "en" || (s != "ko" && !String.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "ko", StringComparison.OrdinalIgnoreCase));
                if (!english) return;
                var en = new Dictionary<string, string>(StringComparer.Ordinal);    // 다 채운 뒤에 한꺼번에 내놓아요
                using (Stream st = typeof(L).Assembly.GetManifestResourceStream("lang_en.tsv"))
                    if (st != null) using (var r = new StreamReader(st, Encoding.UTF8)) Load(en, r.ReadToEnd().Split('\n'));
                try   // 내가 고친 파일이 잠겼거나 깨져도 내장 영어 사전은 그대로 써요
                {
                    string over = Path.Combine(Path.Combine(Store.Dir, "lang"), "en.tsv");
                    if (File.Exists(over)) Load(en, File.ReadAllLines(over, Encoding.UTF8));
                }
                catch (Exception ex2) { Program.Log("data\\lang\\en.tsv 읽기 실패(내장 사전만 써요): " + ex2.Message); }
                var ko = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> p in en) if (!ko.ContainsKey(p.Value)) ko[p.Value] = p.Key;
                toEnglish = en; toKorean = ko;
            }
            catch (Exception ex) { english = false; toEnglish = null; Program.Log("영어 사전 읽기 실패(한국어로 보여요): " + ex.Message); }
        }

        private static void Load(Dictionary<string, string> into, string[] lines)
        {
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0 || tab == line.Length - 1) continue;
                into[Unescape(line.Substring(0, tab))] = Unescape(line.Substring(tab + 1));
            }
        }

        internal static string Escape(string s) { return s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\t", "\\t").Replace("\r", "\\r"); }

        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var b = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[i + 1];
                    if (c == 'n') { b.Append('\n'); i++; continue; }
                    if (c == 't') { b.Append('\t'); i++; continue; }
                    if (c == 'r') { b.Append('\r'); i++; continue; }
                    if (c == '\\') { b.Append('\\'); i++; continue; }
                }
                b.Append(s[i]);
            }
            return b.ToString();
        }

        // 한국어 원문 → 지금 언어의 글자. 짝이 없으면 한국어 그대로.
        internal static string T(string ko)
        {
            if (ko == null || !English || toEnglish == null) return ko;
            string en;
            return toEnglish.TryGetValue(ko, out en) ? en : ko;
        }

        // 자리표시자가 있는 한 문장: 한국어 원문({0}…)을 사전에서 찾아 값을 끼워 넣어요(영어는 어순이 달라서 조각 이어붙이기 대신 이걸 써요).
        internal static string F(string koFormat, params object[] args)
        {
            if (koFormat == null) return null;
            if (args == null) args = new object[0];
            try { return String.Format(T(koFormat), args); }
            catch (FormatException) { }   // 사전 글에 {}가 잘못 들어 있으면 한국어 문장으로
            try { return String.Format(koFormat, args); }
            catch (FormatException) { return koFormat; }   // 한국어 틀도 깨졌으면 틀 그대로(꺼지지 않게)
        }

        // "5개" ↔ "5 items"
        internal static string Count(long n) { return English ? (n == 1 ? "1 item" : n + " items") : n + "개"; }

        // 화면에 보이는 글자 → 한국어 원문(이름표처럼 글자로 구분하는 곳용). 모르면 그대로.
        internal static string Ko(string shown)
        {
            if (shown == null || !English || toKorean == null) return shown;
            string ko;
            return toKorean.TryGetValue(shown, out ko) ? ko : shown;
        }
    }
}
