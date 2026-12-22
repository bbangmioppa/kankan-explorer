// v1.18.1: rhwp.exe(한글 → PDF, MIT)를 이 dll 안에 gzip 으로 넣어 두고, 칸칸 v1.18 의 한글 쪽 그림 기능이 그것을 쓰게 한다.
// 칸칸 v1.18 은 PreviewPanel.RhwpExe() 에서 정적 필드 rhwpFound 가 있고 그 파일이 있으면 그대로 쓴다.
//   → 여기서 %LOCALAPPDATA%\KanKanView\rhwp-458B496E\rhwp.exe 로 풀고(SHA256 확인) rhwpFound 에 넣는다.
// KanKan.exe 옆(또는 rhwp\ 폴더)에 rhwp.exe 가 있으면 그것을 먼저 쓴다(예전 방식과 같음, 아무것도 안 바꿈).
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace KanKanView
{
    static class RhwpEmbed
    {
        const string Sha = "458B496EE7F6E0EEF2DE977F45E13CC6E965EBF9D5C6B8C8993E65CA02DFED7F";
        const string Res = "KanKanView.rhwp.exe.gz";
        static volatile string ready;

        static string Target
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "KanKanView", "rhwp-" + Sha.Substring(0, 8), "rhwp.exe");
            }
        }

        static bool SideBySide()
        {
            return File.Exists(Path.Combine(View.AppDir, "rhwp.exe")) || File.Exists(Path.Combine(View.AppDir, "rhwp", "rhwp.exe"));
        }

        static string Hash(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
        }

        // 따로 쓰레드: 필요하면 풀고 확인. 끝나면 Hook 을 다시 불러 칸칸에 알려 준다.
        public static void Prepare()
        {
            if (SideBySide()) { View.Log("rhwp: 칸칸 옆 rhwp.exe 사용"); return; }
            string t = Target;
            // v1.18.2: 켤 때마다 38MB 를 다시 확인(SHA256)하던 것을 줄임 → 확인을 마친 파일의 크기·시각을 .ok 에 적어 두고 같으면 넘어감
            if (File.Exists(t) && Marker(t) == ReadMarker(t)) { ready = t; Hook(); return; }
            if (File.Exists(t) && string.Equals(Hash(t), Sha, StringComparison.OrdinalIgnoreCase)) { WriteMarker(t); ready = t; Hook(); return; }
            using (var src = typeof(RhwpEmbed).Assembly.GetManifestResourceStream(Res))
            {
                if (src == null) { View.Log("rhwp 내장본 없음"); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(t));
                string tmp = t + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                using (var gz = new GZipStream(src, CompressionMode.Decompress))
                using (var dst = File.Create(tmp)) gz.CopyTo(dst);
                if (!string.Equals(Hash(tmp), Sha, StringComparison.OrdinalIgnoreCase)) { File.Delete(tmp); View.Log("rhwp 준비 실패: 확인값 다름"); return; }
                try { if (File.Exists(t)) File.Delete(t); File.Move(tmp, t); }
                catch { try { File.Delete(tmp); } catch { } if (!File.Exists(t)) throw; }
            }
            WriteMarker(t);
            View.Log("rhwp 풀어 둠: " + t);
            ready = t;
            Hook();
        }

        static string Marker(string t) { var fi = new FileInfo(t); return Sha + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks; }
        static string ReadMarker(string t) { try { return File.ReadAllText(t + ".ok").Trim(); } catch { return null; } }
        static void WriteMarker(string t) { try { File.WriteAllText(t + ".ok", Marker(t)); } catch { } }

        // 칸칸 어셈블리가 잡혔고 rhwp 가 준비됐으면 PreviewPanel.rhwpFound 에 넣는다. 여러 번 불러도 됨.
        public static void Hook()
        {
            string r = ready;
            if (r == null) return;
            for (int i = 0; i < 300 && View.KK == null; i++) Thread.Sleep(100);
            if (View.KK == null) return;
            var pp = View.KK.GetType("KanKan.PreviewPanel");
            var f = pp == null ? null : pp.GetField("rhwpFound", View.All);
            if (f == null || !f.IsStatic) { View.Log("rhwp: 칸칸에 rhwpFound 없음"); return; }
            var cur = f.GetValue(null) as string;
            if (cur != null && File.Exists(cur)) return;
            f.SetValue(null, r);
            View.Log("rhwp 연결: " + r);
        }
    }
}
