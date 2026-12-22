using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace KanKanView
{
    // v1.22.0 윈도우 폴더 열기 연결(폴더를 두 번 누르면 칸칸)을 새 판으로 옮김.
    // 본체가 쓰는 자리: HKCU\Software\Classes\{Directory|Drive}\shell 의 기본값 = KanKanShareOpen(켜짐), 그 아래 KanKanShareOpen\command 의 기본값 = "칸칸 경로" "%1"
    // 켜져 있고(기본값이 우리 이름) 더 낮은 판이나 없어진 판을 가리킬 때만 command 한 줄을 바꾼다. 꺼져 있거나 다른 프로그램이면 안 건드림.
    static class FolderLink
    {
        const string Verb = "KanKanShareOpen", Mine = "KanKanViewVersion", Before = "KanKanViewBefore";
        // 시험 때는 실제 자리를 절대 안 씀: KANKAN_VIEW_CLASSES 로 준 시험용 자리만
        static string Root { get { return Import.Testing ? Environment.GetEnvironmentVariable("KANKAN_VIEW_CLASSES") : @"Software\Classes"; } }
        static IEnumerable<string> Keys { get { return string.IsNullOrEmpty(Root) ? new string[0] : new[] { Root + @"\Directory\shell", Root + @"\Drive\shell" }; } }
        static string Command { get { return "\"" + Path.Combine(View.AppDir, "KanKan.exe") + "\" \"%1\""; } }

        static string Exe(string command) { command = (command ?? "").Trim(); if (command.StartsWith("\"")) { int i = command.IndexOf('"', 1); return i > 1 ? command.Substring(1, i - 1) : ""; } int k = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); return k > 0 ? command.Substring(0, k + 4) : ""; }

        // 지금 등록된 칸칸 폴더들(켜져 있을 때만)
        public static List<string> Registered()
        {
            var r = new List<string>();
            foreach (string key in Keys)
                try { string e = Exe(Linked(key)); if (e != "") r.Add(Path.GetDirectoryName(e)); } catch { }
            return r;
        }
        static string Linked(string key)
        {
            using (var shell = Registry.CurrentUser.OpenSubKey(key))
            {
                if (shell == null || !string.Equals(shell.GetValue("") as string, Verb, StringComparison.OrdinalIgnoreCase)) return null;
                using (var c = shell.OpenSubKey(Verb + @"\command")) return c == null ? null : c.GetValue("") as string;
            }
        }
        static Version V(string text) { Version v; return Version.TryParse((text ?? "").TrimStart('v'), out v) ? v : new Version(0, 0); }

        // 바꿨으면 앞의 명령, 아니면 null
        public static string Update()
        {
            string was = null; if (!Prefs.On("folderlink")) return null;
            foreach (string key in Keys)
                try
                {
                    string now = Linked(key), exe = Exe(now); if (exe == "" || !string.Equals(Path.GetFileName(exe), "KanKan.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(Path.GetFullPath(exe), Path.GetFullPath(Path.Combine(View.AppDir, "KanKan.exe")), StringComparison.OrdinalIgnoreCase)) continue;
                    bool there = File.Exists(exe); if (there && V(Import.VersionOf(Path.GetDirectoryName(exe))) >= V(Import.VersionOf(View.AppDir))) continue;     // 같거나 더 새 판이면 그대로
                    using (var entry = Registry.CurrentUser.OpenSubKey(key + "\\" + Verb, true)) using (var c = entry.OpenSubKey("command", true))
                    {
                        entry.SetValue(Before, now); entry.SetValue(Mine, Import.VersionOf(View.AppDir)); c.SetValue("", Command);
                    }
                    was = now; View.Log("폴더 열기 연결: " + key + " " + (there ? "" : "(없어진 판) ") + now + " → " + Command);
                }
                catch (Exception e) { View.Log("폴더 열기 연결 " + key + ": " + e.Message); }
            return was;
        }

        public static void Undo()
        {
            Prefs.Put("folderlink", "0");                             // 다시 켤 때 또 바꾸지 않게
            foreach (string key in Keys)
                using (var entry = Registry.CurrentUser.OpenSubKey(key + "\\" + Verb, true))
                {
                    string old = entry == null ? null : entry.GetValue(Before) as string; if (old == null) continue;
                    using (var c = entry.OpenSubKey("command", true)) if (string.Equals(c.GetValue("") as string, Command, StringComparison.OrdinalIgnoreCase)) c.SetValue("", old);
                    entry.DeleteValue(Before, false); entry.DeleteValue(Mine, false);
                }
        }
        public static string TestState() { return string.Join(" | ", Keys.Select(k => k.Split('\\').Reverse().Skip(1).First() + "=" + (Linked(k) ?? "꺼짐")).ToArray()); }
    }
}
