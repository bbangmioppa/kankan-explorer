using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace KanKanView
{
    // v1.24.0 복사·옮기기를 못 했을 때 윈도우 문구(영어일 때가 많음)를 쉬운 우리말로. 칸칸이 "그 밖의 오류: …"로 알리는 것만 바꾼다.
    static class CopyNote
    {
        const string Denied = "이 폴더나 파일에 권한이 없어요. 폴더 관리자에게 물어보세요";
        static readonly Dictionary<int, string> Known = new Dictionary<int, string> {
            { 2, "파일이 없어졌어요" }, { 3, "폴더를 찾을 수 없어요" }, { 5, Denied }, { 19, "쓰기가 막힌 디스크예요" }, { 21, "드라이브가 준비되지 않았어요" }, { 23, "파일이 깨져서 읽지 못했어요" },
            { 53, "공유폴더에 연결되지 않아요. 네트워크를 확인해 주세요" }, { 59, "네트워크가 잠깐 끊겼어요. 다시 해 보세요" }, { 64, "공유폴더 연결이 끊겼어요. 다시 해 보세요" }, { 65, Denied }, { 67, "공유폴더 이름을 찾을 수 없어요" }, { 71, "공유폴더에 들어온 사람이 너무 많아요. 잠시 뒤 다시 해 보세요" },
            { 80, "같은 이름의 파일이 이미 있어요" }, { 87, "윈도우가 이 파일을 다루지 못했어요" }, { 121, "공유폴더가 대답하지 않아요. 다시 해 보세요" }, { 123, "파일 이름에 쓸 수 없는 글자가 있어요" }, { 183, "같은 이름의 파일이 이미 있어요" }, { 223, "파일이 너무 커서 이 드라이브에 넣을 수 없어요" }, { 225, "백신이 막은 파일이에요" },
            { 1223, "취소했어요" }, { 1231, "네트워크에 연결되지 않아요" }, { 1314, Denied }, { 1326, "공유폴더 아이디나 비밀번호가 맞지 않아요" } };
        // 알림 창(폴더 만들기·이름 바꾸기·열기 실패)에 섞여 나오는 윈도우·닷넷 문구. 경로가 든 것은 길어서 두 문장, 짧은 것은 짧게(창 크기가 원래 글에 맞춰져 있음)
        static readonly string[][] Raw = {
            new[] { @"Access to the path '[^']*' is denied\.?|'[^']*' 경로에 대한 액세스가 거부되었습니다\.?|'[^']*' 경로에 액세스할 수 없습니다\.?", "이 폴더에 넣거나 바꿀 권한이 없어요. 폴더 관리자에게 물어보세요." },
            new[] { @"Access is denied\.?|액세스가 거부되었습니다\.?", "권한이 없어요." },
            new[] { @"The process cannot access the file '[^']*' because it is being used by another process\.?|다른 프로세스에서 사용 중이므로 프로세스에서 '[^']*' 파일에 액세스할 수 없습니다\.?", "다른 프로그램이 쓰고 있는 파일이에요." },
            new[] { @"Could not find a part of the path '[^']*'\.?|'[^']*' 경로의 일부를 찾을 수 없습니다\.?|경로 '[^']*'의 일부를 찾을 수 없습니다\.?", "폴더를 찾을 수 없어요." },
            new[] { @"The network path was not found\.?|네트워크 경로를 찾지 못했습니다\.?", "공유폴더에 연결되지 않아요." },
            new[] { @"The specified network name is no longer available\.?|지정된 네트워크 이름을 더 이상 사용할 수 없습니다\.?", "공유폴더 연결이 끊겼어요." } };
        public static string Easy(string t) { if (!string.IsNullOrEmpty(t)) foreach (var r in Raw) t = Regex.Replace(t, r[0], r[1]); return t; }
        static Dictionary<string, string> words;
        public static void Install()
        {
            var ops = View.KK.GetType("KanKan.FileOps"); var f = ops.GetField("UndoSkipped", View.All); var was = (Action<string, bool>)f.GetValue(null); if (was == null) throw new Exception("UndoSkipped 없음");
            f.SetValue(null, (Action<string, bool>)((text, link) => { try { text = Easy(Plain(text)); } catch (Exception e) { View.Log("복사 문구: " + e); } was(text, link); }));
        }
        // 칸칸이 다듬는 것과 똑같이(줄바꿈 → 빈칸, " (" 앞까지, 50자)
        static string Trim(string m) { m = (m ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim(); int i = m.IndexOf(" ("); if (i > 0) m = m.Substring(0, i).Trim(); return m.Length > 50 ? m.Substring(0, 47) + "…" : m; }
        public static string Plain(string text)
        {
            return text == null ? null : Regex.Replace(text, @"그 밖의 오류: (?<m>.*?) \(", m =>
            {
                string said = m.Groups["m"].Value.Trim(), easy;
                if (words == null) { words = new Dictionary<string, string>(); foreach (var k in Known) foreach (int hr in new[] { unchecked((int)0x80070000) | k.Key, unchecked((int)0x80030000) | k.Key }) { var ex = Marshal.GetExceptionForHR(hr, new IntPtr(-1)); string w = Trim(ex == null ? "" : ex.Message); if (w.Length > 0 && !words.ContainsKey(w)) words[w] = k.Value; } }
                if (words.TryGetValue(said, out easy)) return easy + " (";
                var code = Regex.Match(said, "0x([0-9A-Fa-f]{8})"); int c = code.Success ? unchecked((int)Convert.ToUInt32(code.Groups[1].Value, 16)) : 0;
                if (code.Success && ((c >> 16) & 0x7fff) == 7 && Known.TryGetValue(c & 0xffff, out easy)) return easy + " (";
                if (!said.Contains("HRESULT") && said.Any(x => x >= '가' && x <= '힣')) return m.Value;                       // 이미 우리말
                View.Log("복사 문구(원래 글): " + said); return "윈도우가 막아서 못 했어요" + (code.Success ? ". 오류 번호 " + code.Value : "") + " (";
            });
        }
    }
}