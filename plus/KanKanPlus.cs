// KanKanPlus: 칸칸 v1.4.2 추가 모듈 (2026-12-17)
//  1) 설정 통째로 저장하기 / 불러오기 (탭 위치·탭 색·스킨·즐겨찾기·작업 세트·추가 모듈 설정)
//     + 끌 때마다 자동 저장, 새 판을 처음 켜면 "이전 설정 불러올까요?"
//  2) 위쪽 줄 [스킨] 단추 → 스킨 조합 미리보기(대시보드) 창을 바로 엶
//  3) 새 스킨 10개(동물 그림 들어간 밝은 스킨)
// C# 5 (.NET Framework 4 csc) 로 빌드한다. 문자열 보간, ?. 같은 새 문법 쓰지 말 것.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanPlus
{
    public sealed class Manager : AppDomainManager
    {
        static int started;

        public override void InitializeNewDomain(AppDomainSetup appDomainInfo)
        {
            base.InitializeNewDomain(appDomainInfo);
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            try { Plus.Boot(); } catch (Exception e) { Plus.Log("Boot: " + e); }
            // 원래 추가 모듈(KanKanEdge)도 그대로 띄운다.
            try
            {
                string edge = Path.Combine(Plus.AppDir, "KanKanEdge.dll");
                if (File.Exists(edge))
                {
                    Assembly a = Assembly.LoadFrom(edge);
                    Type t = a.GetType("KanKanEdge.Manager");
                    if (t != null)
                    {
                        AppDomainManager m = (AppDomainManager)Activator.CreateInstance(t);
                        m.InitializeNewDomain(appDomainInfo);
                    }
                }
            }
            catch (Exception e) { Plus.Log("Edge: " + e); }
        }
    }

    static class Plus
    {
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        public static string DataDir { get { return Path.Combine(AppDir, "data"); } }
        public static Assembly KK;
        public static Form Main;

        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        public static void Boot()
        {
            // 다시 켜기로 넘어온 경우: 이전 칸칸이 완전히 꺼질 때까지 기다림 (꺼질 때 session.txt를 쓰므로)
            string wait = Environment.GetEnvironmentVariable("KANKAN_PLUS_WAITPID");
            if (!string.IsNullOrEmpty(wait))
            {
                Environment.SetEnvironmentVariable("KANKAN_PLUS_WAITPID", null);
                int pid;
                if (int.TryParse(wait, out pid))
                {
                    try { Process.GetProcessById(pid).WaitForExit(20000); } catch { }
                }
            }
            try { Backup.ApplyPending(); } catch (Exception e) { Log("Pending: " + e); }
            try { Backup.OfferOnFirstRun(); } catch (Exception e) { Log("FirstRun: " + e); }

            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) Found(a);

            Thread t = new Thread(WaitForMain);
            t.IsBackground = true;
            t.Name = "KanKanPlus";
            t.Start();
        }

        static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs e) { Found(e.LoadedAssembly); }

        static void Found(Assembly a)
        {
            if (KK != null) return;
            try
            {
                if (a.GetType("KanKan.MainForm", false) == null) return;   // exe 파일 이름이 달라도 알아보게
                KK = a;
                Skins.Extend(a);
            }
            catch (Exception e) { Log("Found: " + e); }
        }

        static void WaitForMain()
        {
            for (int i = 0; i < 1200 && Main == null; i++)
            {
                Thread.Sleep(100);
                try
                {
                    if (KK == null) continue;
                    Type mf = KK.GetType("KanKan.MainForm");
                    foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
                        if (mf.IsInstanceOfType(f) && f.IsHandleCreated) { Main = f; break; }
                }
                catch { }
            }
            if (Main == null) return;
            try { Main.BeginInvoke(new Action(Ui.Install)); } catch (Exception e) { Log("Install: " + e); }
        }

        public static object Call(object target, string name, params object[] args)
        {
            Type t = target as Type ?? target.GetType();
            object inst = target is Type ? null : target;
            foreach (MethodInfo m in t.GetMethods(All))
                if (m.Name == name && m.GetParameters().Length == args.Length)
                    return m.Invoke(inst, args);
            throw new MissingMethodException(t.Name, name);
        }

        public static object Get(object target, string name)
        {
            Type t = target as Type ?? target.GetType();
            object inst = target is Type ? null : target;
            for (Type c = t; c != null; c = c.BaseType)
            {
                FieldInfo f = c.GetField(name, All | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(inst);
                PropertyInfo p = c.GetProperty(name, All | BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(inst, null);
            }
            return null;
        }

        public static void Log(string s)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(Path.Combine(DataDir, "kankanplus.log"),
                    DateTime.Now.ToString("MM-dd HH:mm:ss ") + s + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    // ───────────────────────────── 설정 저장·불러오기 ─────────────────────────────
    static class Backup
    {
        public const string Ext = ".kankan-settings";
        const string InfoName = "칸칸설정정보.txt";
        const string PendingDir = "_plus_import";

        // 새 판으로 옮겨도 남는 곳 (사용자별). 시험할 땐 KANKAN_PLUS_HOME 으로 바꿈.
        public static string Home
        {
            get
            {
                string h = Environment.GetEnvironmentVariable("KANKAN_PLUS_HOME");
                if (string.IsNullOrEmpty(h))
                    h = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KanKanPlus");
                return h;
            }
        }
        public static string AutoDir { get { return Path.Combine(Home, "자동저장"); } }
        public static string SaveFolder
        {
            get
            {
                string h = Environment.GetEnvironmentVariable("KANKAN_PLUS_HOME");
                if (!string.IsNullOrEmpty(h)) return Path.Combine(h, "내 설정");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "칸칸 설정 저장");
            }
        }

        const string Presets = "rename_presets.tsv";      // 이름 바꾸기에 저장해 둔 규칙
        // 설정 파일만 고른다. 큰 색인(.bin)·기록(.log)·잠금·소스·백업(.bak)은 뺀다.
        public static List<string> SettingFiles(string data)
        {
            List<string> list = new List<string>();
            if (!Directory.Exists(data)) return list;
            foreach (string f in Directory.GetFiles(data))
            {
                string n = Path.GetFileName(f);
                if (n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || n == Presets) list.Add(n);
            }
            foreach (string sub in new[] { "sets", "edge_icons", "plus_pictures" })
            {
                string d = Path.Combine(data, sub);
                if (!Directory.Exists(d)) continue;
                foreach (string f in Directory.GetFiles(d))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".txt" || ext == ".ico" || ext == ".png")
                        list.Add(sub + "\\" + Path.GetFileName(f));
                }
            }
            return list;
        }

        static bool SafeName(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.Contains("..") || rel.Contains(":") || rel.StartsWith("\\") || rel.StartsWith("/")) return false;
            string[] parts = rel.Replace('/', '\\').Split('\\');
            if (parts.Length == 1) return parts[0].EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || parts[0] == Presets;
            if (parts.Length == 2 && (parts[0] == "sets" || parts[0] == "edge_icons" || parts[0] == "plus_pictures"))
            {
                string ext = Path.GetExtension(parts[1]).ToLowerInvariant();
                return ext == ".txt" || ext == ".ico" || ext == ".png";
            }
            return false;
        }

        static string Version()
        {
            try
            {
                if (Plus.Main != null) return Plus.Main.Text;
            }
            catch { }
            return "칸칸";
        }

        static string InfoText(int count)
        {
            return "칸칸 설정 묶음" + Environment.NewLine +
                   "저장한 때: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + Environment.NewLine +
                   "칸칸 판: " + Version() + Environment.NewLine +
                   "칸칸 위치: " + Plus.AppDir + Environment.NewLine +
                   "파일 수: " + count + Environment.NewLine;
        }

        public static void Export(string zipPath)
        {
            string data = Plus.DataDir;
            List<string> files = SettingFiles(data);
            string tmp = zipPath + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            using (FileStream fs = new FileStream(tmp, FileMode.CreateNew))
            using (ZipArchive z = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                foreach (string rel in files)
                {
                    byte[] bytes;
                    try { bytes = ReadShared(Path.Combine(data, rel)); } catch { continue; }
                    ZipArchiveEntry e = z.CreateEntry(rel.Replace('\\', '/'));
                    using (Stream s = e.Open()) s.Write(bytes, 0, bytes.Length);
                }
                ZipArchiveEntry info = z.CreateEntry(InfoName);
                byte[] ib = Encoding.UTF8.GetBytes(InfoText(files.Count));
                using (Stream s = info.Open()) s.Write(ib, 0, ib.Length);
            }
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(tmp, zipPath);
        }

        static byte[] ReadShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (MemoryStream ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                return ms.ToArray();
            }
        }

        // 묶음 파일을 data\_plus_import 에 풀어 둔다. 실제 덮어쓰기는 다음에 켤 때(칸칸이 읽기 전에) 한다.
        public static int StageZip(string zipPath, out string info)
        {
            info = "";
            string stage = Path.Combine(Plus.DataDir, PendingDir);
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            int n = 0;
            using (ZipArchive z = ZipFile.OpenRead(zipPath))
            {
                ZipArchiveEntry ie = z.GetEntry(InfoName);
                if (ie == null) throw new InvalidDataException("칸칸 설정 묶음 파일이 아니에요.");
                using (StreamReader r = new StreamReader(ie.Open(), Encoding.UTF8)) info = r.ReadToEnd();
                Directory.CreateDirectory(stage);
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    string rel = e.FullName.Replace('/', '\\');
                    if (rel == InfoName || e.Length == 0 && rel.EndsWith("\\")) continue;
                    if (!SafeName(rel) || e.Length > 20 * 1024 * 1024) continue;
                    string to = Path.Combine(stage, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    e.ExtractToFile(to, true);
                    n++;
                }
            }
            if (n == 0) { Directory.Delete(stage, true); throw new InvalidDataException("묶음 안에 설정 파일이 없어요."); }
            return n;
        }

        public static int StageFolder(string dir)
        {
            string stage = Path.Combine(Plus.DataDir, PendingDir);
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            int n = 0;
            foreach (string rel in SettingFiles(dir))
            {
                string to = Path.Combine(stage, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(Path.Combine(dir, rel), to, true);
                n++;
            }
            return n;
        }

        // 켜질 때(칸칸이 data를 읽기 전) 미뤄 둔 불러오기를 적용
        public static void ApplyPending()
        {
            string data = Plus.DataDir;
            string stage = Path.Combine(data, PendingDir);
            if (!Directory.Exists(stage)) return;
            string keep = Path.Combine(data, "_plus_before_import");
            try
            {
                if (Directory.Exists(keep)) Directory.Delete(keep, true);
                foreach (string rel in SettingFiles(data))
                {
                    string to = Path.Combine(keep, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Copy(Path.Combine(data, rel), to, true);
                }
            }
            catch (Exception e) { Plus.Log("keep before import: " + e.Message); }
            int n = 0;
            foreach (string rel in SettingFiles(stage))
            {
                string to = Path.Combine(data, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(Path.Combine(stage, rel), to, true);
                n++;
            }
            Directory.Delete(stage, true);
            Plus.Log("불러오기 적용: 파일 " + n + "개 (이전 설정은 data\\_plus_before_import)");
        }

        // 새 판을 처음 켰을 때: 마지막으로 끈 칸칸 설정을 불러올지 물어봄
        public static void OfferOnFirstRun()
        {
            string data = Plus.DataDir;
            if (File.Exists(Path.Combine(data, "session.txt")) || File.Exists(Path.Combine(data, "appearance.txt"))) return;
            string last = Path.Combine(AutoDir, "last");
            if (!File.Exists(Path.Combine(last, "session.txt"))) return;
            if (Environment.GetEnvironmentVariable("KANKAN_PLUS_NOASK") == "1") return;
            string info = "";
            try { info = File.ReadAllText(Path.Combine(AutoDir, "last.txt"), Encoding.UTF8); } catch { }
            string auto = Environment.GetEnvironmentVariable("KANKAN_PLUS_AUTOYES");
            DialogResult r = auto == "1" ? DialogResult.Yes : MessageBox.Show(
                "이 칸칸은 처음 켜졌어요.\n\n이전에 쓰던 칸칸 설정(탭 위치·탭 색·스킨·즐겨찾기·작업 세트)을 그대로 불러올까요?\n\n" + info.Trim(),
                "칸칸 · 이전 설정 불러오기", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            Directory.CreateDirectory(data);
            int n = 0;
            foreach (string rel in SettingFiles(last))
            {
                string to = Path.Combine(data, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(Path.Combine(last, rel), to, true);
                n++;
            }
            Plus.Log("처음 켜짐: 이전 설정 " + n + "개 불러옴");
        }

        // 끌 때마다 자동 저장. 바로 앞 것은 last_prev 로 남김. 켜고 1분 뒤에는 아직 하나도 없을 때만(전에는 이때도 밀어내서, 망가진 채 한 번만 켜도 두 자리가 다 바뀌었다).
        public static void AutoSave(string why)
        {
            try
            {
                string data = Plus.DataDir;
                List<string> files = SettingFiles(data);
                if (!files.Contains("session.txt")) return;
                string last = Path.Combine(AutoDir, "last");
                string prev = Path.Combine(AutoDir, "last_prev");
                string tmp = Path.Combine(AutoDir, "last_tmp");
                if (why == "1분" && File.Exists(Path.Combine(last, "session.txt"))) return;
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                bool same = Directory.Exists(last) && SettingFiles(last).Count == files.Count;
                foreach (string rel in files)
                {
                    string to = Path.Combine(tmp, rel), old = Path.Combine(last, rel);
                    byte[] now = Bytes(Path.Combine(data, rel)), was = Bytes(old);
                    if (Damaged(rel, now, was))      // 못 읽었거나 깨진 것은 전에 저장해 둔 온전한 것을 그대로 쓴다
                    {
                        Plus.Log("AutoSave(" + why + "): " + rel + " 이 온전하지 않아 " + (Damaged(rel, was, null) ? "뺌" : "전에 저장한 것을 씀"));
                        if (Damaged(rel, was, null)) { if (rel == "session.txt") { Directory.Delete(tmp, true); return; } same = false; continue; }
                        now = was;
                    }
                    if (same && (was == null || !now.SequenceEqual(was))) same = false;
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.WriteAllBytes(to, now);
                }
                if (same) { Directory.Delete(tmp, true); File.WriteAllText(Path.Combine(AutoDir, "last.txt"), InfoText(files.Count), Encoding.UTF8); return; }      // 바뀐 것이 없으면 앞 것을 밀어내지 않음
                if (Directory.Exists(last))
                {
                    if (Directory.Exists(prev)) Directory.Delete(prev, true);
                    Directory.Move(last, prev);
                    if (File.Exists(Path.Combine(AutoDir, "last.txt")))
                        File.Copy(Path.Combine(AutoDir, "last.txt"), Path.Combine(AutoDir, "last_prev.txt"), true);
                }
                Directory.Move(tmp, last);
                File.WriteAllText(Path.Combine(AutoDir, "last.txt"), InfoText(files.Count), Encoding.UTF8);
            }
            catch (Exception e) { Plus.Log("AutoSave(" + why + "): " + e.Message); }
        }
        static byte[] Bytes(string path) { try { return KanKanView.SafeFile.Read(path, 500); } catch { return null; } }
        static bool Damaged(string rel, byte[] b, byte[] was)
        {
            if (b == null) return true;
            if (!rel.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && rel != Presets) return b.Length == 0;
            if (b.Length == 0) return rel == "session.txt" || was != null && was.Length > 3;
            return !KanKanView.SafeFile.Healthy(rel, b);
        }

        // 메뉴에서 고를 수 있는 자동 저장: 마지막 것, 그 앞 것(있는 것만)
        public static List<KeyValuePair<string, string>> AutoSaved()
        {
            var l = new List<KeyValuePair<string, string>>();
            foreach (string n in new[] { "last", "last_prev" })
            {
                string d = Path.Combine(AutoDir, n), info = ""; if (!File.Exists(Path.Combine(d, "session.txt"))) continue;
                try { info = File.ReadAllText(d + ".txt", Encoding.UTF8).Trim(); } catch { }
                l.Add(new KeyValuePair<string, string>(d, info));
            }
            return l;
        }
    }

    // ───────────────────────────── 새 스킨 20개 (모두 밝은 바탕) ─────────────────────────────
    static class Skins
    {
        public const int First = 30;
        public static int Count;
        // 앞 10개는 v1.3까지의 색 그대로(번호 30~39가 저장돼 있을 수 있음), 이름만 색 이름으로
        public static readonly string[] Names = {
            "크림 · 귤빛", "분홍 · 딸기우유", "꿀빛 · 밤색", "연노랑 · 해바라기", "얼음 · 남색",
            "연두 · 흙갈색", "대나무 · 진초록", "살구 · 단풍", "물빛 · 바다파랑", "베이지 · 책초록",
            "색 · 청록", "색 · 하늘", "색 · 파랑", "색 · 민트", "색 · 숲",
            "색 · 노랑", "색 · 산호", "색 · 분홍", "색 · 먹", "색 · 보라"
        };
        public static readonly string[] Concepts = {
            "포근한 크림색 · 귤빛 강조", "연분홍 · 진분홍 강조", "꿀빛 노랑 · 밤색 강조", "연노랑 봄 · 주황 강조", "얼음 하늘색 · 남색 강조",
            "연두 · 흙갈색 강조", "연한 대나무색 · 짙은 초록 강조", "살구빛 · 단풍 주황 강조", "맑은 바다색 · 파랑 강조", "베이지 · 짙은 초록 강조",
            "흰 청록 · 청록 강조", "흰 하늘 · 하늘파랑 강조", "흰 파랑 · 코발트 강조", "흰 민트 · 초록 강조", "흰 연두 · 숲 초록 강조",
            "흰 노랑 · 겨자색 강조", "흰 산호 · 벽돌색 강조", "흰 분홍 · 자주 강조", "흰 회색 · 먹색 강조", "흰 보라 · 보라 강조"
        };
        static readonly int[] Surface = { 0xFFF6EA, 0xFFEEF3, 0xFFF3D6, 0xFFFBDF, 0xEAF6FC, 0xF0F7E6, 0xE9F5E8, 0xFFEEDF, 0xE4F4F7, 0xF6F0E2,
                                          0xE6F6F7, 0xE8F4FD, 0xECF0FE, 0xE6F8F1, 0xEEF5E4, 0xFFF8DC, 0xFFEEE7, 0xFDEBF3, 0xEDEFF2, 0xF2ECFC };
        static readonly int[] Accent  = { 0xD9752B, 0xD9437A, 0x9A6A2F, 0xE39B12, 0x2D5D8F, 0x8A5A3A, 0x2E7D46, 0xD4622A, 0x1F7FAE, 0x3F6B4F,
                                          0x0B7C85, 0x1C7DB5, 0x3D63C9, 0x13805F, 0x4F7A1F, 0x8A6500, 0xB8502A, 0xB03A72, 0x3F4A5A, 0x6B45B8 };

        public static void Extend(Assembly kk)
        {
            const BindingFlags S = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            Type set = kk.GetType("KanKan.SkinSettings");
            Type pal = kk.GetType("KanKan.SkinPalette");
            FieldInfo fPresets = set.GetField("Presets", S);
            FieldInfo fSurf = pal.GetField("Surfaces", S);
            FieldInfo fPAcc = pal.GetField("PresetAccents", S);
            FieldInfo fAcc = pal.GetField("AccentColors", S);
            string[] presets = (string[])fPresets.GetValue(null);
            int[] surf = (int[])fSurf.GetValue(null);
            int[] pacc = (int[])fPAcc.GetValue(null);
            int[] acc = (int[])fAcc.GetValue(null);
            if (presets.Length != First || surf.Length != First || pacc.Length != First)
            {
                Plus.Log("스킨 수가 예상과 달라 새 스킨을 넣지 않음: " + presets.Length + "/" + surf.Length + "/" + pacc.Length);
                return;
            }
            int n = Names.Length;
            string[] p2 = new string[First + n];
            int[] s2 = new int[First + n], pa2 = new int[First + n], a2 = new int[acc.Length + n];
            Array.Copy(presets, p2, First); Array.Copy(surf, s2, First); Array.Copy(pacc, pa2, First); Array.Copy(acc, a2, acc.Length);
            for (int i = 0; i < n; i++)
            {
                p2[First + i] = Names[i];
                s2[First + i] = Surface[i];
                a2[acc.Length + i] = Accent[i];
                pa2[First + i] = acc.Length + i;
            }
            fAcc.SetValue(null, a2);
            fSurf.SetValue(null, s2);
            fPAcc.SetValue(null, pa2);
            fPresets.SetValue(null, p2);
            Count = n;
        }

        // 스킨 고르기 창의 설명 글(SkinPicker.Concepts)은 창을 처음 열기 전에 늘린다.
        public static void ExtendConcepts()
        {
            if (Count == 0) return;
            FieldInfo f = Plus.KK.GetType("KanKan.SkinPicker").GetField("Concepts", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            string[] c = (string[])f.GetValue(null);
            if (c.Length != First) return;
            string[] c2 = new string[First + Count];
            Array.Copy(c, c2, First);
            for (int i = 0; i < Count; i++) c2[First + i] = Concepts[i];
            f.SetValue(null, c2);
        }

        public static Color AccentOf(int preset)
        {
            int i = preset - First;
            if (i < 0 || i >= Accent.Length) return Color.Gray;
            return Color.FromArgb(255, Color.FromArgb(Accent[i]));
        }
    }

    // ───────────────────────────── 그림 설정 (data\kankanplus.txt) ─────────────────────────────
    static class Prefs
    {
        // 아이콘·색 설정 등 이름=값 (모르는 이름도 그대로 지킴)
        public static readonly Dictionary<string, string> Extra = new Dictionary<string, string>();
        public static string Value(string key, string fallback)
        {
            if (!loaded) Load();
            string v;
            return Extra.TryGetValue(key, out v) ? v : fallback;
        }
        public static string Picture = "";   // data 아래 상대 경로 (plus_pictures\my.png)
        static Image pic;
        static bool loaded;

        static string FilePath { get { return Path.Combine(Plus.DataDir, "kankanplus.txt"); } }

        public static void Load()
        {
            loaded = true;
            try
            {
                foreach (string line in KanKanView.SafeFile.LinesOrMark(FilePath, 1500))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (k == "picture") Picture = v;
                    else if (k != "animals") Extra[k] = v;   // animals= 는 v1.3까지의 동물 그림 값
                }
            }
            catch (Exception e) { Plus.Log("Prefs.Load: " + e.Message); }
        }

        public static void Save()
        {
            try
            {
                KanKanView.SafeFile.Write(FilePath, KanKanView.SafeFile.Bytes(new[] { "picture=" + Picture }.Concat(Extra.Select(p => p.Key + "=" + p.Value)), false));
            }
            catch (Exception e) { Plus.Log("Prefs.Save: " + e.Message); }
        }

        public static Image PictureImage
        {
            get
            {
                if (!loaded) Load();
                if (pic != null || string.IsNullOrEmpty(Picture)) return pic;
                try
                {
                    string p = Path.Combine(Plus.DataDir, Picture);
                    if (!File.Exists(p)) return null;
                    using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image im = Image.FromStream(fs)) pic = new Bitmap(im);
                }
                catch (Exception e) { Plus.Log("그림 읽기: " + e.Message); }
                return pic;
            }
        }

        // 고른 그림을 data\plus_pictures 에 작게(긴 쪽 256px) 복사해 둔다 → 설정 저장 묶음에도 같이 들어감
        public static void SetPicture(string src)
        {
            Image small;
            using (FileStream fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Image im = Image.FromStream(fs))
            {
                float sc = Math.Min(1f, 256f / Math.Max(im.Width, im.Height));
                int w = Math.Max(1, (int)(im.Width * sc)), h = Math.Max(1, (int)(im.Height * sc));
                Bitmap b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(im, 0, 0, w, h);
                }
                small = b;
            }
            string dir = Path.Combine(Plus.DataDir, "plus_pictures");
            Directory.CreateDirectory(dir);
            string name = "my_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
            small.Save(Path.Combine(dir, name), System.Drawing.Imaging.ImageFormat.Png);
            // 예전 그림 파일 정리
            foreach (string old in Directory.GetFiles(dir, "my_*.png"))
                if (!old.EndsWith(name)) try { File.Delete(old); } catch { }
            pic = small;
            Picture = "plus_pictures\\" + name;
            Save();
        }

        public static void ClearPicture()
        {
            if (!string.IsNullOrEmpty(Picture)) try { File.Delete(Path.Combine(Plus.DataDir, Picture)); } catch { }
            pic = null;
            Picture = "";
            Save();
        }
    }

    // 왼쪽 폴더 나무 아래 구석: 내 그림(넣었을 때만)
    static class Corner
    {
        static readonly HashSet<TreeView> trees = new HashSet<TreeView>();
        static int lastPreset = -1;

        public static int Preset()
        {
            try { return (int)Plus.Get(Plus.Get(Plus.Main, "skin"), "Preset"); } catch { return -1; }
        }

        public static void Sync()
        {
            foreach (Control c in Ui.AllControls(Plus.Main))
            {
                TreeView tv = c as TreeView;
                if (tv == null || trees.Contains(tv)) continue;
                trees.Add(tv);
                new CornerPaint(tv);
                tv.Invalidate();
            }
            int p = Preset();
            if (p != lastPreset) { lastPreset = p; Refresh(); }
        }

        public static void Refresh()
        {
            foreach (TreeView tv in trees) try { if (!tv.IsDisposed) tv.Invalidate(); } catch { }
        }

        public static void Draw(Control c, Graphics g)
        {
            Image pic = Prefs.PictureImage;
            if (pic == null) return;
            float k = c.DeviceDpi / 96f;
            float s = Math.Min(Math.Min(c.ClientSize.Width * 0.42f, c.ClientSize.Height * 0.42f), 78f * k);
            if (s < 24) return;
            RectangleF r = new RectangleF(c.ClientSize.Width - s - 12 * k, c.ClientSize.Height - s - 14 * k, s, s);
            float sc = Math.Min(r.Width / pic.Width, r.Height / pic.Height);
            float w = pic.Width * sc, h = pic.Height * sc;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(pic, r.Right - w, r.Bottom - h, w, h);
        }

        sealed class CornerPaint : NativeWindow
        {
            readonly TreeView tv;
            public CornerPaint(TreeView tv)
            {
                this.tv = tv;
                if (tv.IsHandleCreated) AssignHandle(tv.Handle);
                tv.HandleCreated += delegate { try { AssignHandle(tv.Handle); } catch { } };
                tv.HandleDestroyed += delegate { try { ReleaseHandle(); } catch { } };
            }
            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                switch (m.Msg)
                {
                    case 0x000F: // WM_PAINT
                        try { using (Graphics g = Graphics.FromHwnd(tv.Handle)) Draw(tv, g); } catch { }
                        break;
                    case 0x0114: case 0x0115: case 0x020A: case 0x020E: case 0x0005: // 스크롤·휠·크기 → 구석 그림이 끌려가지 않게 다시 그림
                    case 0x1102: // TVM_EXPAND
                        try { tv.Invalidate(); } catch { }
                        break;
                }
            }
        }
    }

    // 창이 다 그린 뒤 위에 덧그리는 갈고리
    sealed class AfterPaint : NativeWindow
    {
        readonly Control c;
        readonly Action<Control, Graphics> draw;
        public AfterPaint(Control c, Action<Control, Graphics> draw)
        {
            this.c = c; this.draw = draw;
            if (c.IsHandleCreated) AssignHandle(c.Handle);
            c.HandleCreated += delegate { try { AssignHandle(c.Handle); } catch { } };
            c.HandleDestroyed += delegate { try { ReleaseHandle(); } catch { } };
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F) // WM_PAINT
            {
                try
                {
                    using (Graphics g = Graphics.FromHwnd(c.Handle)) draw(c, g);
                }
                catch { }
            }
        }
    }

    // ───────────────────────────── 화면 쪽 ─────────────────────────────
    // 스킨 창 "대표 색" 아래: 고른 색·글꼴이 칸칸 어디에 어떻게 보이는지 이름표 붙은 샘플로 바로 보여 줌.
    // 칸을 고르는 중(펼치거나 초점)이면 그 부분을 주황 점선으로 둘러 줌. 콤보 항목 앞에는 색 견본.
    static class SkinSample
    {
        public static object Palette(Form f, string field, int value)
        {
            object sel = Plus.Get(f, "Selection");
            if (sel == null) return null;
            if (field != null) sel.GetType().GetField(field).SetValue(sel, value);
            Type pt = Plus.KK.GetType("KanKan.SkinPalette");
            return pt.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)[0].Invoke(new[] { sel });
        }
        public static Color Col(object pal, string name) { return (Color)pal.GetType().GetField(name).GetValue(pal); }

        public static int Build(Form f, Panel side, int x, int bottom, float k)
        {
            Panel pv = Plus.Get(f, "preview") as Panel;
            Label hint = side.Controls.OfType<Label>().FirstOrDefault(l => l.Text != null && l.Text.StartsWith("카드를 고르면"));
            int top = pv != null ? pv.Top : bottom + (int)(10 * k);
            int w = side.ClientSize.Width - x - (int)(10 * k) - SystemInformation.VerticalScrollBarWidth;

            Label cap = new Label();
            cap.AutoSize = true;
            cap.Text = "▼ 샘플: 고른 색·글꼴이 이렇게 보여요";
            cap.Location = new Point(x, top);
            side.Controls.Add(cap);

            SamplePanel sp = new SamplePanel(f);
            sp.SetBounds(x, top + (int)(22 * k), w, (int)(150 * k));
            side.Controls.Add(sp);
            sp.BringToFront();
            if (pv != null) pv.Visible = false;
            try { Plus.Call(Plus.Main, "ApplySkinTo", (Control)cap); } catch { }
            int b = sp.Bottom;
            if (hint != null)
            {
                hint.AutoSize = false;
                hint.Text = "카드를 고르거나 위 칸을 바꾸면 샘플이 바로 바뀌어요.\n[저장]을 눌러야 칸칸에 적용돼요.";
                hint.SetBounds(x, sp.Bottom + (int)(6 * k), w, (int)(52 * k));
                b = hint.Bottom;
            }
            return b;
        }

        // 배경·안내 배너·선택한 탭 항목 앞에 색 견본, 글꼴 항목은 그 글꼴로
        public static void Swatches(Form f)
        {
            foreach (string[] fc in new[] { new[] { "background", "Background", "Surface" }, new[] { "banner", "Banner", "Banner" }, new[] { "tab", "Tab", "Tab" }, new[] { "font", null, null } })
            {
                ComboBox cb = Plus.Get(f, fc[0]) as ComboBox;
                if (cb == null) continue;
                if (cb.DrawMode != DrawMode.Normal) { Plus.Log("견본 건너뜀: " + fc[0] + " " + cb.DrawMode); continue; }
                string field = fc[1], col = fc[2];
                Dictionary<string, Font> fonts = new Dictionary<string, Font>();
                cb.DrawMode = DrawMode.OwnerDrawFixed;
                cb.ItemHeight = Math.Max(cb.ItemHeight, (int)(cb.Font.Height * 1.35));
                cb.DrawItem += delegate(object o, DrawItemEventArgs e)
                {
                    if (e.Index < 0) return;
                    e.DrawBackground();
                    string text = cb.Items[e.Index].ToString();
                    Rectangle r = e.Bounds;
                    int tx = r.X + 4;
                    Font font = e.Font;
                    try
                    {
                        if (field != null)
                        {
                            object pal = Palette(f, field, e.Index);
                            Color c = Col(pal, col);
                            int s = r.Height - 6;
                            Rectangle sw = new Rectangle(r.X + 4, r.Y + 3, s * 2, s);
                            using (SolidBrush br = new SolidBrush(c)) e.Graphics.FillRectangle(br, sw);
                            using (Pen p = new Pen(Color.FromArgb(120, 128, 128, 128))) e.Graphics.DrawRectangle(p, sw);
                            tx = sw.Right + 6;
                        }
                        else if (e.Index > 0 && (e.State & DrawItemState.ComboBoxEdit) == 0)
                        {
                            string fam = text.Contains(" · ") ? text.Substring(text.LastIndexOf(" · ") + 3) : text;
                            if (!fonts.TryGetValue(fam, out font))
                            {
                                try { font = new Font(fam, cb.Font.Size); } catch { font = cb.Font; }
                                fonts[fam] = font;
                            }
                        }
                    }
                    catch { }
                    TextRenderer.DrawText(e.Graphics, text, font, new Rectangle(tx, r.Y, r.Right - tx, r.Height), e.ForeColor,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    e.DrawFocusRectangle();
                };
                cb.Invalidate();
            }
        }

        class SamplePanel : Panel
        {
            readonly Form dlg;
            readonly System.Windows.Forms.Timer tm = new System.Windows.Forms.Timer();
            string sig = "";
            string focus = "";

            public SamplePanel(Form f)
            {
                dlg = f;
                DoubleBuffered = true;
                SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
                tm.Interval = 200;
                tm.Tick += delegate { Check(); };
                tm.Start();
            }
            protected override void Dispose(bool disposing) { if (disposing) tm.Dispose(); base.Dispose(disposing); }

            void Check()
            {
                try
                {
                    object sel = Plus.Get(dlg, "Selection");
                    string s = "";
                    foreach (string fn in new[] { "Preset", "Font", "Background", "Banner", "Tab" }) s += sel.GetType().GetField(fn).GetValue(sel) + ",";
                    s += sel.GetType().GetField("FontFamilyName").GetValue(sel);
                    string fo = "";
                    foreach (string n in new[] { "background", "banner", "tab", "font" })
                    {
                        ComboBox cb = Plus.Get(dlg, n) as ComboBox;
                        if (cb != null && (cb.DroppedDown || cb.Focused)) fo = n;
                    }
                    if (s != sig || fo != focus) { sig = s; focus = fo; Invalidate(); }
                }
                catch { }
            }

            static Color On(Color bg) { return bg.GetBrightness() < 0.55f ? Color.White : Color.FromArgb(0x22, 0x22, 0x22); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                object pal;
                try { pal = Palette(dlg, null, 0); } catch { g.Clear(BackColor); return; }
                Color surface = Col(pal, "Surface"), toolbar = Col(pal, "Toolbar"), text = Col(pal, "Text"), muted = Col(pal, "Muted"),
                      divider = Col(pal, "Divider"), banner = Col(pal, "Banner"), tab = Col(pal, "Tab"), field = Col(pal, "Field"), accent = Col(pal, "Accent");
                string fontName = (string)pal.GetType().GetField("FontName").GetValue(pal);
                float k = DeviceDpi / 96f;
                int W = Width - 1, H = Height - 1;
                Font body;
                try { body = (Font)Plus.Call(Plus.KK.GetType("KanKan.InstalledSkinFonts"), "Create", fontName, 9f, FontStyle.Regular); }
                catch { try { body = new Font(fontName, 9f); } catch { body = new Font(Font.FontFamily, 9f); } }
                Font small = new Font(Font.FontFamily, 7.5f, FontStyle.Bold);
                try
                {
                    g.Clear(surface);
                    // 윗줄
                    int ty = (int)(18 * k);
                    using (SolidBrush b = new SolidBrush(toolbar)) g.FillRectangle(b, 0, 0, W, ty);
                    for (int i = 0; i < 4; i++) using (SolidBrush b = new SolidBrush(Color.FromArgb(120, muted))) g.FillRectangle(b, (int)((8 + i * 26) * k), (int)(6 * k), (int)(18 * k), (int)(6 * k));
                    // 안내 배너
                    Rectangle rb = new Rectangle(0, ty, W, (int)(24 * k));
                    using (SolidBrush b = new SolidBrush(banner)) g.FillRectangle(b, rb);
                    TextRenderer.DrawText(g, "  📁 공유폴더 → 2026년", body, rb, On(banner), TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                    Tag(g, small, "안내 배너", rb, banner);
                    // 탭 줄
                    int tabY = rb.Bottom + (int)(4 * k), tabH = (int)(22 * k);
                    Rectangle t1 = new Rectangle((int)(6 * k), tabY, (int)(70 * k), tabH);
                    Rectangle t2 = new Rectangle(t1.Right + (int)(4 * k), tabY, (int)(84 * k), tabH);
                    using (SolidBrush b = new SolidBrush(field)) g.FillRectangle(b, t1);
                    using (Pen p = new Pen(divider)) g.DrawRectangle(p, t1);
                    TextRenderer.DrawText(g, "다른 탭", body, t1, muted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    using (SolidBrush b = new SolidBrush(tab)) g.FillRectangle(b, t2);
                    TextRenderer.DrawText(g, "선택한 탭", body, t2, On(tab), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    using (Pen p = new Pen(divider)) g.DrawLine(p, 0, t2.Bottom, W, t2.Bottom);
                    // 배경 + 파일 줄 (글꼴)
                    Rectangle area = new Rectangle(0, t2.Bottom + 1, W, H - t2.Bottom - 1);
                    string[] rows = { "📄 점검표(11월).hwp", "📊 수량표.csv", "가나다 ABC 123" };
                    int rh = (int)(20 * k), ry = area.Y + (int)(4 * k);
                    for (int i = 0; i < rows.Length; i++)
                    {
                        Rectangle rr = new Rectangle((int)(8 * k), ry + i * rh, W - (int)(16 * k), rh);
                        if (i == 0) using (SolidBrush b = new SolidBrush(Color.FromArgb(50, accent))) g.FillRectangle(b, rr);
                        TextRenderer.DrawText(g, rows[i], body, rr, text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                    }
                    Rectangle fontRect = new Rectangle((int)(8 * k), ry, W - (int)(16 * k), rh * rows.Length);
                    Tag(g, small, "배경", new Rectangle(0, area.Y + (int)(2 * k), W, rh), surface);
                    Tag(g, small, "글꼴", new Rectangle(0, ry + rh * 2, W - (int)(4 * k), rh), surface);

                    // 지금 고르는 칸 강조
                    Rectangle hi = Rectangle.Empty;
                    if (focus == "background") hi = area;
                    else if (focus == "banner") hi = rb;
                    else if (focus == "tab") hi = t2;
                    else if (focus == "font") hi = fontRect;
                    if (!hi.IsEmpty)
                        using (Pen p = new Pen(Color.FromArgb(0xFF, 0x8A, 0x00), 2.5f * k))
                        {
                            p.DashStyle = DashStyle.Dash;
                            hi.Inflate(-1, -1);
                            g.DrawRectangle(p, hi);
                        }
                    using (Pen p = new Pen(divider)) g.DrawRectangle(p, 0, 0, W, H);
                }
                finally { small.Dispose(); }
            }

            // 이름표(작은 둥근 딱지)를 rect 오른쪽(또는 왼쪽)에
            void Tag(Graphics g, Font f, string s, Rectangle r, Color under, bool left = false)
            {
                Size sz = TextRenderer.MeasureText(s, f);
                int pad = (int)(4 * DeviceDpi / 96f);
                Rectangle t = new Rectangle(left ? r.X : r.Right - sz.Width - pad * 3, r.Y + (r.Height - sz.Height) / 2 - 1, sz.Width + pad, sz.Height + 2);
                bool dark = under.GetBrightness() < 0.55f;
                using (SolidBrush b = new SolidBrush(dark ? Color.FromArgb(200, 255, 255, 255) : Color.FromArgb(200, 40, 40, 40)))
                using (GraphicsPath gp = Round(t, t.Height / 2)) g.FillPath(b, gp);
                TextRenderer.DrawText(g, s, f, t, dark ? Color.FromArgb(0x22, 0x22, 0x22) : Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            static GraphicsPath Round(Rectangle r, int rad)
            {
                GraphicsPath gp = new GraphicsPath();
                int d = Math.Max(2, rad * 2);
                gp.AddArc(r.X, r.Y, d, d, 180, 90); gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                gp.CloseFigure();
                return gp;
            }
        }
    }

    // 미리보기 보강
    //  ① 옛 엑셀(.xls): 칸칸이 "내용을 읽지 못했어요"를 띄우면 Xls 로 직접 읽어 시트별 표 글로 바꿔 보여 줌 (휠 확대 됨)
    //  ② 한글(hwp·hwpx): 처음 한 번 '원래 서식(Windows 화면, 확대 안 됨)' 고정을 풀어 칸칸 보기(쪽 그림, 확대 됨)로
    static class PreviewMore
    {
        static Control panel;
        static string lastKey = "";
        static int gen;
        static string wrapOff;
        const string FailMark = "이 파일의 내용을 칸칸에서 읽지 못했어요";

        public static void Install()
        {
            try { HwpOnce(); } catch (Exception e) { Plus.Log("hwp 보기: " + e.Message); }
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 250;
            t.Tick += delegate { try { Tick(); } catch (Exception e) { Plus.Log("PreviewMore: " + e.Message); } };
            t.Start();
        }

        static void HwpOnce()
        {
            string flag = Path.Combine(Plus.DataDir, "kankanplus_hwpview.txt");
            if (File.Exists(flag)) return;
            Type pp = Plus.KK.GetType("KanKan.PreviewPanel");
            HashSet<string> set = (HashSet<string>)Plus.Get(pp, "PreferOriginal");
            bool a = set.Remove(".hwp"), b = set.Remove(".hwpx");
            File.WriteAllText(flag, "한글 미리보기를 칸칸 보기(확대 되는 쪽 그림)로 한 번 바꿈 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n원래 서식으로 보려면 미리보기 위 [원래 보기] 단추를 누르세요.\r\n", Encoding.UTF8);
            Plus.Log("한글 미리보기 → 칸칸 보기 (" + a + "," + b + ")");
        }

        static void Tick()
        {
            if (panel == null || panel.IsDisposed)
            {
                panel = null;
                foreach (Control c in Ui.AllControls(Plus.Main)) if (c.GetType().FullName == "KanKan.PreviewPanel") { panel = c; break; }
                if (panel == null) return;
            }
            if (!panel.Visible) return;
            string key = Plus.Get(panel, "key") as string ?? "";
            RichTextBox txt = Plus.Get(panel, "text") as RichTextBox;
            if (txt != null && wrapOff != null && key != wrapOff) { txt.WordWrap = true; wrapOff = null; }
            if (txt == null || !txt.Visible) return;
            if (key == lastKey) return;
            string shown = txt.Text;
            bool failed = shown.StartsWith(FailMark);
            bool zipList = shown.StartsWith("META-INF/") || shown.Contains("\ncontent.xml\n") || shown.StartsWith("content.xml");
            if (!failed && !zipList) return;
            string path = PathOf(key);
            if (path == null) return;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            int kind = 0;
            if (failed && (ext == ".xls" || ext == ".xlt")) kind = 1;
            else if (failed && (ext == ".doc" || ext == ".dot")) kind = 2;
            else if (ext == ".odt" || ext == ".ods" || ext == ".odp" || ext == ".ott") kind = 3;
            if (kind == 0) return;
            lastKey = key;
            int my = ++gen;
            Control p = panel;
            int k2 = kind;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string body = null, head = null;
                int[] tabs = null;
                try
                {
                    if (k2 == 1) body = Render(path, out head, out tabs);
                    else if (k2 == 2) body = Doc.Read(path, 300000, out head);
                    else body = Odf.Read(path, 300000, out head);
                }
                catch (Exception e)
                {
                    Plus.Log("문서 읽기 실패 " + Path.GetFileName(path) + ": " + e.Message); body = null;
                    head = (k2 == 1 ? "옛 엑셀" : k2 == 2 ? "옛 워드" : "오픈 문서") + " 파일을 읽지 못했어요: " + e.Message;
                }
                try
                {
                    p.BeginInvoke(new Action(delegate
                    {
                        if (my != gen || (Plus.Get(p, "key") as string ?? "") != key) return;
                        if (body != null)
                        {
                            if (k2 == 1) { txt.WordWrap = false; wrapOff = key; }
                            txt.Text = body;
                            if (tabs != null && tabs.Length > 0) { txt.SelectAll(); txt.SelectionTabs = tabs; txt.Select(0, 0); }
                            txt.ZoomFactor = 1f;
                            float tz = (float)Plus.Get(Plus.KK.GetType("KanKan.PreviewPanel"), "TextZoom");
                            if (tz > 0.25f && tz <= 5f) txt.ZoomFactor = tz;
                        }
                        Label details = Plus.Get(p, "details") as Label;
                        if (details != null && details.Text != null)
                        {
                            int i = details.Text.IndexOf("내용을 읽지 못했어요");
                            if (i < 0) i = details.Text.IndexOf("압축 안의 이름");
                            if (i >= 0) details.Text = details.Text.Substring(0, i).TrimEnd() + "\n" + head;
                        }
                    }));
                }
                catch { }
            });
        }

        static string PathOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (File.Exists(key)) return key;
            foreach (string part in key.Split('|', '\n', '\t', '*'))
                if (part.Length > 3 && File.Exists(part)) return part;
            return null;
        }

        // 시트마다 "■ 이름" + 줄마다 칸을 탭으로 나눔 (탭 위치는 칸 너비에 맞춰 SelectionTabs 로)
        static string Render(string path, out string head, out int[] tabs)
        {
            string note;
            const int maxRows = 400, maxCols = 40;
            List<Xls.Sheet> sheets = Xls.Read(path, maxRows, out note);
            if (sheets.Any(s => !s.Hidden)) sheets.RemoveAll(s => s.Hidden);      // 숨긴 시트는 엑셀처럼 안 보여 줌
            StringBuilder sb = new StringBuilder();
            int[] widths = new int[maxCols];
            using (Bitmap bm = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bm))
            using (Font f = new Font("맑은 고딕", 9f))
            {
                foreach (Xls.Sheet s in sheets)
                {
                    int m0 = MinCol(s);
                    foreach (KeyValuePair<int, SortedDictionary<int, string>> r in s.Rows)
                        foreach (KeyValuePair<int, string> c in r.Value)
                            if (c.Key - m0 < maxCols)
                            {
                                int w = (int)Math.Min(180, g.MeasureString(Clean(c.Value), f).Width + 18);
                                if (w > widths[c.Key - m0]) widths[c.Key - m0] = w;
                            }
                }
            }
            int cells = 0;
            foreach (Xls.Sheet s in sheets)
            {
                int m1 = MinCol(s), wide = 0;
                foreach (KeyValuePair<int, SortedDictionary<int, string>> r in s.Rows) wide = Math.Max(wide, r.Value.Keys.Max() - m1 + 1);
                bool cutRows = s.LastRow >= maxRows, cutCols = wide > maxCols;
                sb.Append("■ ").Append(s.Name).Append("   (").Append(s.Rows.Count).Append("줄").Append(cutRows ? "까지만 · 파일은 " + (s.LastRow + 1).ToString("#,0") + "번째 줄까지 있어요" : "").Append(cutCols ? " · 앞 " + maxCols + "칸만, 뒤에 " + (wide - maxCols) + "칸이 더 있어요" : "").Append(")\n");
                if (s.Rows.Count == 0) sb.Append("  (빈 시트)\n");
                foreach (KeyValuePair<int, SortedDictionary<int, string>> r in s.Rows)
                {
                    int last = Math.Min(maxCols - 1, r.Value.Keys.Max() - m1);
                    for (int c = 0; c <= last; c++)
                    {
                        if (c > 0) sb.Append('\t');
                        string v;
                        if (r.Value.TryGetValue(c + m1, out v)) { sb.Append(Clean(v)); cells++; }
                    }
                    sb.Append('\n');
                    if (sb.Length > 400000) break;
                }
                sb.Append('\n');
                if (sb.Length > 400000) { sb.Append("… (너무 길어서 여기까지만)\n"); break; }
            }
            sb.Append('\n', 60);      // 마지막 시트도 맨 위로 올 수 있게(시트 고르기)
            List<int> t = new List<int>();
            int acc = 0;
            for (int i = 0; i < maxCols - 1; i++) { acc += Math.Max(24, widths[i]); t.Add(acc); }
            tabs = t.Take(31).ToArray(); // RichTextBox 탭은 32개까지
            head = "옛 엑셀 표 · 시트 " + sheets.Count + "개 · 칸칸 추가 기능으로 읽음 (Ctrl+휠 확대)";
            return sb.ToString();
        }

        static int MinCol(Xls.Sheet s)
        {
            int m = int.MaxValue;
            foreach (KeyValuePair<int, SortedDictionary<int, string>> r in s.Rows) if (r.Value.Count > 0) m = Math.Min(m, r.Value.Keys.First());
            return m == int.MaxValue ? 0 : m;
        }

        static string Clean(string v)
        {
            return v.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();
        }
    }

    // 미리보기 Ctrl+휠 확대 보강.
    // 칸칸은 WindowFromPoint 로 찾은 창이 글/그림 칸과 같을 때만 확대해서, 한글(그림)·텍스트·csv에서
    // 휠이 본창이나 다른 창으로 가면 아무 일도 안 일어났다. 칸칸이 못 받은 Ctrl+휠을
    // 마우스가 미리보기 글/그림 칸 위에 있으면 여기서 ZoomBy 로 넘긴다.
    class PreviewWheel : IMessageFilter
    {
        Control panel;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;
            long wp = m.WParam.ToInt64();
            if ((wp & 8) == 0 && (Control.ModifierKeys & Keys.Control) == 0) return false;
            if ((wp & 4) != 0) return false;
            try
            {
                if (panel == null || panel.IsDisposed)
                {
                    panel = null;
                    foreach (Control c in Ui.AllControls(Plus.Main)) if (c.GetType().FullName == "KanKan.PreviewPanel") { panel = c; break; }
                    if (panel == null) return false;
                }
                if (!panel.Visible || !panel.IsHandleCreated) return false;
                Control pic = Plus.Get(panel, "picture") as Control, txt = Plus.Get(panel, "text") as Control;
                Control target = pic != null && pic.Visible ? pic : (txt != null && txt.Visible ? txt : null);
                if (target == null || !target.IsHandleCreated) return false;
                Point pt = Cursor.Position;
                if (!target.RectangleToScreen(target.ClientRectangle).Contains(pt)) return false;
                int delta = (short)(wp >> 16);
                if (delta == 0) return false;
                Plus.Call(panel, "ZoomBy", delta, pt);
                return true;
            }
            catch (Exception e) { Plus.Log("PreviewWheel: " + e.Message); return false; }
        }
    }

    static class Ui
    {
        static System.Windows.Forms.Timer timer;
        static readonly HashSet<object> hooked = new HashSet<object>();
        static ToolStripMenuItem setMenu;

        public static void Install()
        {
            try { Skins.ExtendConcepts(); } catch (Exception e) { Plus.Log("Concepts: " + e); }
            Prefs.Load();
            try { FastSearch.Install(); } catch (Exception e) { Plus.Log("FastSearch: " + e); }
            try
            {
                setMenu = (ToolStripMenuItem)Plus.Get(Plus.Main, "setMenu");
                if (setMenu != null)
                {
                    setMenu.DropDownOpening += delegate { AddMenuItems(); };
                    AddMenuItems();
                }
            }
            catch (Exception e) { Plus.Log("setMenu: " + e); }

            Plus.Main.FormClosed += delegate { Backup.AutoSave("닫힘"); };
            System.Windows.Forms.Timer once = new System.Windows.Forms.Timer();
            once.Interval = 60000;
            once.Tick += delegate { once.Stop(); ThreadPool.QueueUserWorkItem(delegate { Backup.AutoSave("1분"); }); };
            once.Start();

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 700;
            timer.Tick += delegate { try { Sync(); } catch (Exception e) { Plus.Log("Sync: " + e.Message); } };
            timer.Start();
            try { Release.Install(); } catch (Exception e) { Plus.Log("Release: " + e.Message); }
            try { Application.AddMessageFilter(new PreviewWheel()); } catch (Exception e) { Plus.Log("PreviewWheel: " + e.Message); }
            try { PreviewMore.Install(); } catch (Exception e) { Plus.Log("PreviewMore: " + e.Message); }
            try { SkinEverywhere.Install(); } catch (Exception e) { Plus.Log("SkinEverywhere: " + e.Message); }
            Sync();
            Plus.Log("설치됨 (새 스킨 " + Skins.Count + "개)");
            Test.Start();
        }

        // ── 작업 세트 메뉴에 "설정 통째로" 항목 붙이기
        static void AddMenuItems()
        {
            ToolStripItemCollection items = setMenu.DropDownItems;
            foreach (ToolStripItem it in items) if ("kkplus".Equals(it.Tag)) return;
            ToolStripSeparator sep = new ToolStripSeparator(); sep.Tag = "kkplus";
            items.Add(sep);
            items.Add(Item("내 설정 통째로 저장하기… (탭 위치·탭 색·스킨·즐겨찾기)", delegate { ExportDialog(); }));
            items.Add(Item("저장한 설정 불러오기…", delegate { ImportDialog(); }));
            items.Add(Item("마지막으로 끌 때 자동 저장된 설정 불러오기…", delegate { ImportAuto(); }));
        }

        static ToolStripMenuItem Item(string text, EventHandler h)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.Tag = "kkplus";
            it.Click += h;
            return it;
        }

        static void SaveNow()
        {
            foreach (string m in new[] { "SaveSession", "SaveFolderViews", "SavePaneSettings" })
            {
                try { Plus.Call(Plus.Main, m); } catch (Exception e) { Plus.Log(m + ": " + e.Message); }
            }
        }

        public static void ExportDialog()
        {
            SaveNow();
            Directory.CreateDirectory(Backup.SaveFolder);
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "내 칸칸 설정 통째로 저장하기";
                d.Filter = "칸칸 설정 묶음 (*" + Backup.Ext + ")|*" + Backup.Ext;
                d.InitialDirectory = Backup.SaveFolder;
                d.FileName = "칸칸설정_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + Backup.Ext;
                if (d.ShowDialog(Plus.Main) != DialogResult.OK) return;
                try
                {
                    Backup.Export(d.FileName);
                    MessageBox.Show(Plus.Main,
                        "저장했어요.\n\n" + d.FileName + "\n\n새 판 칸칸에서 [작업 세트] → [저장한 설정 불러오기…]로 이 파일을 고르면 지금 모습 그대로 돌아와요.",
                        "칸칸 설정 저장", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception e)
                {
                    MessageBox.Show(Plus.Main, "저장하지 못했어요: " + e.Message, "칸칸 설정 저장", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        public static void ImportDialog()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "저장한 칸칸 설정 불러오기";
                d.Filter = "칸칸 설정 묶음 (*" + Backup.Ext + ")|*" + Backup.Ext;
                if (Directory.Exists(Backup.SaveFolder)) d.InitialDirectory = Backup.SaveFolder;
                if (d.ShowDialog(Plus.Main) != DialogResult.OK) return;
                string info;
                int n;
                try { n = Backup.StageZip(d.FileName, out info); }
                catch (Exception e)
                {
                    MessageBox.Show(Plus.Main, "불러오지 못했어요: " + e.Message, "칸칸 설정 불러오기", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                AskRestart(info);
            }
        }

        static void ImportAuto()
        {
            var saved = Backup.AutoSaved();
            if (saved.Count == 0)
            {
                MessageBox.Show(Plus.Main, "아직 자동 저장된 설정이 없어요. 칸칸을 한 번 끄면 저장돼요.", "칸칸 설정 불러오기", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string from = saved[0].Key;
            if (saved.Count == 1)
            {
                if (MessageBox.Show(Plus.Main, "자동 저장된 설정을 불러올까요?\n\n" + saved[0].Value, "칸칸 설정 불러오기",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            else
            {
                DialogResult r = MessageBox.Show(Plus.Main, "어느 설정을 불러올까요?\n\n[예] 마지막으로 끌 때 저장된 것\n" + saved[0].Value + "\n\n[아니요] 그 앞에 저장된 것\n" + saved[1].Value + "\n\n[취소] 불러오지 않기",
                    "칸칸 설정 불러오기", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.No) from = saved[1].Key;
            }
            // 지금 켜진 칸칸이 끌 때 자동 저장을 다시 쓰므로, 먼저 data 쪽으로 옮겨 둔다.
            Backup.StageFolder(from);
            AskRestart(null);
        }

        static void AskRestart(string info)
        {
            string msg = "설정을 받아 두었어요." + (string.IsNullOrEmpty(info) ? "" : "\n\n" + info.Trim()) +
                         "\n\n칸칸을 다시 켜면 적용돼요. 지금 다시 켤까요?\n(지금 설정은 data\\_plus_before_import 에 남겨 둬요)";
            if (MessageBox.Show(Plus.Main, msg, "칸칸 설정 불러오기", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Restart(null);
        }

        public static void Restart(string childTest)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Plus.AppDir;
                psi.EnvironmentVariables["KANKAN_PLUS_WAITPID"] = Process.GetCurrentProcess().Id.ToString();
                if (psi.EnvironmentVariables.ContainsKey("KANKAN_PLUS_TEST")) psi.EnvironmentVariables.Remove("KANKAN_PLUS_TEST");
                if (childTest != null) psi.EnvironmentVariables["KANKAN_PLUS_TEST"] = childTest;
                Process p = Process.Start(psi);
                Plus.Log("다시 켜기: 새 pid " + p.Id);
            }
            catch (Exception e) { Plus.Log("restart: " + e.Message); }
            Plus.Main.Close();
        }

        // ── 위쪽 줄 [스킨] 단추 → 스킨 조합 미리보기 창 바로 열기, 스킨 카드에 그림
        static void Sync()
        {
            object dictObj = Plus.Get(Plus.Main, "btnClick");
            System.Collections.IDictionary dict = dictObj as System.Collections.IDictionary;
            if (dict != null)
            {
                foreach (ToolStripButton b in dict.Keys.Cast<ToolStripButton>().ToList())
                {
                    if (b.Text != "스킨" || hooked.Contains(b)) continue;
                    EventHandler old = dict[b] as EventHandler;
                    if (old != null) b.Click -= old;
                    EventHandler mine = delegate { OpenSkinDashboard(); };
                    b.Click += mine;
                    dict[b] = mine;
                    b.ToolTipText = "스킨 고르기 · 스킨 조합을 미리 보며 바로 바꿔요";
                    hooked.Add(b);
                }
            }
            // 윗줄 [더보기 ▾] 안의 "스킨", [보기] 메뉴에 "스킨 고르기" 항목
            foreach (Control c in Plus.Main.Controls.Cast<Control>().Concat(AllControls(Plus.Main)).Distinct())
            {
                ToolStrip ts = c as ToolStrip;
                if (ts == null || hooked.Contains(ts)) continue;
                foreach (ToolStripItem it in ts.Items)
                {
                    ToolStripDropDownItem dd = it as ToolStripDropDownItem;
                    if (dd == null || hooked.Contains(dd)) continue;
                    if (dd.Text == "더보기" || dd.Text == "보기(&V)")
                    {
                        hooked.Add(dd);
                        ToolStripDropDownItem d2 = dd;
                        d2.DropDownOpened += delegate { FixDropDown(d2); };
                    }
                }
            }
            try { AddSkinButton(); } catch (Exception e) { Plus.Log("스킨 단추: " + e.Message); }
            try { Corner.Sync(); } catch (Exception e) { Plus.Log("Corner: " + e.Message); }
            try { Tidy.Sync(); Release.Sync(); } catch (Exception e) { Plus.Log("Tidy: " + e.Message); }
            LookChanged();
            Type dlgType = Plus.KK.GetType("KanKan.SkinDialog");
            Type cardType = Plus.KK.GetType("KanKan.SkinCard");
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
            {
                if (!dlgType.IsInstanceOfType(f) || hooked.Contains(f)) continue;
                hooked.Add(f);
                HookDialog(f, cardType);
            }
        }

        // 아이콘·색 (v1.4). [저장] 뒤에도 바로 부름
        public static void LookChanged()
        {
            try { Layout(); } catch (Exception e) { Plus.Log("새 배치: " + (e.InnerException ?? e).Message); }
            try { PaneColors.Sync(); } catch (Exception e) { Plus.Log("칸 색: " + e.Message); }
            try { FuncBar.Sync(); } catch (Exception e) { Plus.Log("기능 줄: " + e.Message); }
            try { PreviewButtons.Sync(); } catch (Exception e) { Plus.Log("미리보기 단추: " + e.Message); }
            try { Icons.Sync(); } catch (Exception e) { Plus.Log("아이콘: " + e.Message); }
            try { AddSettingsButton(); FixHelpWindow(); } catch (Exception e) { Plus.Log("설정·사용법 단추: " + e.Message); }
        }

        // 새 배치(칸칸 본체가 그림)를 설정대로 켜고 끔
        static void Layout()
        {
            Plus.Call(Plus.Main, "SetDashboard", Look.Dashboard);
            // 새 배치의 [설정] 맨 위에 바로 가는 줄
            ToolStripDropDownButton gear = Plus.Get(Plus.Main, "dashGear") as ToolStripDropDownButton;
            if (gear == null || gear.DropDownItems.Cast<ToolStripItem>().Any(i => "kkplusLook".Equals(i.Tag))) return;
            ToolStripMenuItem look = Item("새 배치·아이콘·색 켜고 끄기…", delegate { LookDialog.Open(Plus.Main); });
            look.Tag = "kkplusLook";
            look.ToolTipText = "구상안 배치·채움 아이콘·아래 기능 줄·칸 색을 하나씩 켜고 끌 때 눌러요. [저장]을 눌러야 바뀌어요.";
            gear.DropDownItems.Insert(0, look);
        }

        // 설정 창 [보기·스킨] 쪽에 "아이콘·색 설정…" 단추
        static void FixHelpWindow()
        {
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
                if (f.GetType().Name == "HelpDialog" && !hooked.Contains(f)) { hooked.Add(f); Release.FixHelp(f); }
        }

        static void AddSettingsButton()
        {
            Type type = Plus.KK.GetType("KanKan.SettingsDialog");
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
            {
                if (!type.IsInstanceOfType(f) || hooked.Contains(f)) continue;
                hooked.Add(f);
                Control page = ((Array)Plus.Get(f, "pages")).Cast<Control>().ElementAt(1);
                Form dialog = f;
                Plus.Call(f, "ActionRow", Enum.ToObject(Plus.KK.GetType("KanKan.SettingsGroup"), 1), "아이콘·색 설정… (새 배치 · 파일 종류별 아이콘 · 칸 색 · 기능 줄)",
                    (Action)delegate { LookDialog.Open(dialog); }, null, null);
                Control added = page.Controls[page.Controls.Count - 1];
                Control skin = page.Controls.Cast<Control>().FirstOrDefault(c => c != added && c is ButtonBase || c != added && c is IButtonControl);
                skin = page.Controls.Cast<Control>().FirstOrDefault(c => c != added && c.Text != null && c.Text.StartsWith("스킨")) ?? skin;
                if (skin != null) page.Controls.SetChildIndex(added, page.Controls.GetChildIndex(skin) + 1);
                Plus.Call(Plus.KK.GetType("KanKan.MainForm"), "ApplySkinTo", added);
            }
        }

        // 윗줄 오른쪽 [더보기] 앞에 늘 보이는 [🎨 스킨] 단추 → 누르면 스킨 조합 미리보기(대시보드)가 바로 열림
        static ToolStripButton skinBtn;
        static void AddSkinButton()
        {
            if (skinBtn != null && skinBtn.Owner != null && !skinBtn.IsDisposed) return;
            foreach (Control c in AllControls(Plus.Main))
            {
                ToolStrip ts = c as ToolStrip;
                if (ts == null || ts is ToolStripDropDown) continue;
                ToolStripItem more = null;
                foreach (ToolStripItem it in ts.Items) if (it.Text == "더보기") more = it;
                if (more == null) continue;
                ToolStripButton b = new ToolStripButton("스킨");
                b.Tag = "kkplus";
                float dpi = 96; using (Graphics dg = Plus.Main.CreateGraphics()) dpi = dg.DpiX;
                b.Image = PaletteIcon(Math.Max(16, (int)Math.Round(16 * dpi / 96.0)));
                b.ImageScaling = ToolStripItemImageScaling.None;
                b.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
                b.Alignment = more.Alignment;
                b.Font = more.Font;
                b.ForeColor = more.ForeColor;
                b.ToolTipText = "스킨 고르기 · 스킨 조합을 미리 보면서 바로 바꿔요";
                b.Click += delegate { OpenSkinDashboard(); };
                int at = ts.Items.IndexOf(more);
                // 오른쪽 정렬 항목은 순서가 거꾸로 놓이므로 [더보기] 바로 왼쪽에 오도록 뒤에 넣음
                ts.Items.Insert(more.Alignment == ToolStripItemAlignment.Right ? at + 1 : at, b);
                skinBtn = b;
                Plus.Log("윗줄에 [스킨] 단추 넣음");
                return;
            }
        }

        static Image PaletteIcon(int n)
        {
            Bitmap bm = new Bitmap(n, n);
            using (Graphics g = Graphics.FromImage(bm))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(n / 16f, n / 16f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(0xF3, 0xD9, 0xB1))) g.FillEllipse(b, 1, 1.5f, 14, 13);
                using (Pen p = new Pen(Color.FromArgb(0xA8, 0x74, 0x3F), 1f)) g.DrawEllipse(p, 1, 1.5f, 14, 13);
                using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, 9.2f, 9, 3.6f, 3.4f);
                Color[] cs = { Color.FromArgb(0xE5, 0x48, 0x4D), Color.FromArgb(0xF5, 0xA6, 0x23), Color.FromArgb(0x2E, 0x9D, 0x5B), Color.FromArgb(0x2F, 0x7F, 0xD8), Color.FromArgb(0xD9, 0x43, 0x7A) };
                PointF[] at = { new PointF(4.2f, 5), new PointF(7.6f, 3.4f), new PointF(11, 4.6f), new PointF(3.6f, 8.6f), new PointF(6.2f, 11.2f) };
                for (int i = 0; i < cs.Length; i++) using (SolidBrush b = new SolidBrush(cs[i])) g.FillEllipse(b, at[i].X - 1.5f, at[i].Y - 1.5f, 3, 3);
            }
            return bm;
        }

        public static void FixDropDown(ToolStripDropDownItem dd)
        {
            try
            {
                ToolStripItem looks = null;
                bool have = false;
                foreach (ToolStripItem it in dd.DropDownItems)
                {
                    if ("kkplus".Equals(it.Tag)) { have = true; continue; }
                    if (it.Text == "스킨" && !hooked.Contains(it)) { ReplaceClick(it, delegate { OpenSkinDashboard(); }); hooked.Add(it); }
                    if (it.Text != null && it.Text.StartsWith("모양 설정")) looks = it;
                }
                if (looks != null && !have)
                {
                    ToolStripMenuItem mi = Item("스킨 고르기… (스킨 조합 미리보기)", delegate { OpenSkinDashboard(); });
                    dd.DropDownItems.Insert(dd.DropDownItems.IndexOf(looks), mi);
                    dd.DropDownItems.Insert(dd.DropDownItems.IndexOf(looks), Item("아이콘·색 설정… (파일 종류별 아이콘 · 칸 색)", delegate { LookDialog.Open(Plus.Main); }));
                }
            }
            catch (Exception e) { Plus.Log("FixDropDown: " + e.Message); }
        }

        // 항목에 붙은 Click 처리기를 모두 떼고 새 것만 붙임
        public static void ReplaceClick(ToolStripItem it, EventHandler h)
        {
            System.ComponentModel.EventHandlerList list = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component)
                .GetProperty("Events", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(it, null);
            object key = typeof(ToolStripItem).GetField("EventClick", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Delegate old = list[key];
            if (old != null) list.RemoveHandler(key, old);
            it.Click += h;
        }

        public static void OpenSkinDashboard()
        {
            try
            {
                if (Application.OpenForms.Cast<Form>().Any(x => x.GetType().Name == "SkinDialog")) return;
                Plus.Call(Plus.Main, "ShowSkinSettings", (IWin32Window)Plus.Main);
            }
            catch (Exception e)
            {
                Plus.Log("스킨 창: " + e);
                try { Plus.Call(Plus.Main, "ShowSettings", Enum.ToObject(Plus.KK.GetType("KanKan.SettingsGroup"), 1)); } catch { }
            }
        }

        static void HookDialog(Form f, Type cardType)
        {
            try { AddPicturePanel(f); } catch (Exception e) { Plus.Log("그림 칸: " + e); }
            try
            {
                Panel pk = AllControls(f).FirstOrDefault(x => x.GetType().Name == "SkinPicker") as Panel;
                if (pk != null)
                {
                    FixPickerGap(pk);
                    f.Resize += delegate { f.BeginInvoke(new Action(delegate { FixPickerGap(pk); })); };
                    f.Shown += delegate { FixPickerGap(pk); };
                }
            }
            catch (Exception e) { Plus.Log("카드 빈칸: " + e.Message); }
        }

        // 스킨 카드 목록 맨 위 빈 공간 없애기.
        // 칸칸 스킨 창은 고른 카드까지 목록을 내려 둔 채 카드 자리를 잡아서, 카드가 스크롤만큼 아래로 밀려
        // 맨 위로 올리면 큰 빈 공간이 생겼다. 맨 위 카드가 0 근처에서 시작하도록 모두 올리고, 고른 카드를 다시 보여 줌.
        static void FixPickerGap(Panel pk)
        {
            List<Control> cs = pk.Controls.Cast<Control>().Where(c => c.Visible).ToList();
            if (cs.Count == 0) return;
            int scroll = -pk.AutoScrollPosition.Y;
            int minTop = cs.Min(c => c.Top) + scroll;   // 스크롤과 상관없는 실제 자리
            int want = (int)(4 * pk.DeviceDpi / 96f);
            if (minTop - want < 8) return;
            int shift = minTop - want;
            pk.SuspendLayout();
            foreach (Control c in cs) c.Top -= shift;
            pk.ResumeLayout(true);
            pk.PerformLayout();
            try { Plus.Call(pk, "Reveal"); } catch { }
            Plus.Log("스킨 카드 위 빈 공간 " + shift + "px 없앰");
        }

        // 스킨 창 오른쪽(글꼴 아래 빈 곳)에 "그림" 묶음
        static void AddPicturePanel(Form f)
        {
            Panel side = Plus.Get(f, "side") as Panel;
            if (side == null) return;
            float k = f.DeviceDpi / 96f;
            int bottom = 0;
            ComboBox last = null;
            foreach (Control c in side.Controls)
                if (c is ComboBox && c.Bottom > bottom) { bottom = c.Bottom; last = (ComboBox)c; }
            if (last == null) return;
            Label head = null;
            foreach (Control c in side.Controls)
                if (c is Label && c.Text == "대표 색") head = (Label)c;
            int x = head != null ? head.Left : 8;
            try { bottom = SkinSample.Build(f, side, x, bottom, k); } catch (Exception e) { Plus.Log("샘플: " + e); }
            try { SkinSample.Swatches(f); } catch (Exception e) { Plus.Log("색 견본: " + e); }
            side.AutoScroll = true;

            Panel box = new Panel();
            box.BackColor = side.BackColor;
            box.ForeColor = side.ForeColor;
            box.Font = side.Font;
            box.SetBounds(x, bottom + (int)(14 * k), side.ClientSize.Width - x - (int)(8 * k) - SystemInformation.VerticalScrollBarWidth, (int)(90 * k));

            Label title = new Label();
            title.Text = "그림";
            title.AutoSize = true;
            title.Font = head != null ? head.Font : new Font(side.Font, FontStyle.Bold);
            title.ForeColor = head != null ? head.ForeColor : side.ForeColor;
            title.Location = new Point(0, 0);
            box.Controls.Add(title);

            PictureBox thumb = new PictureBox();
            thumb.SizeMode = PictureBoxSizeMode.Zoom;
            int ts = (int)(44 * k);
            thumb.SetBounds(box.Width - ts - 2, (int)(18 * k), ts, ts);
            thumb.Image = Prefs.PictureImage;
            box.Controls.Add(thumb);

            Button add = new Button();
            add.Text = "내 그림 넣기…";
            add.AutoSize = true;
            add.Location = new Point(0, (int)(28 * k));
            Button remove = new Button();
            remove.Text = "그림 빼기";
            remove.AutoSize = true;
            remove.Enabled = Prefs.PictureImage != null;
            box.Controls.Add(add);
            box.Controls.Add(remove);
            add.FlatStyle = remove.FlatStyle = FlatStyle.Flat;
            add.BackColor = remove.BackColor = side.BackColor;
            add.ForeColor = remove.ForeColor = side.ForeColor;

            Label note = new Label();
            note.AutoSize = false;
            note.Text = "내 그림은 왼쪽 폴더 나무 구석에 보여요.";
            note.ForeColor = Color.FromArgb(160, side.ForeColor);
            note.SetBounds(0, (int)(64 * k), box.Width, (int)(22 * k));
            box.Controls.Add(note);

            add.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Title = "칸칸에 넣을 그림 고르기";
                    d.Filter = "그림 (*.png;*.jpg;*.jpeg;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp";
                    if (d.ShowDialog(f) != DialogResult.OK) return;
                    try
                    {
                        Prefs.SetPicture(d.FileName);
                        thumb.Image = Prefs.PictureImage;
                        remove.Enabled = true;
                        Corner.Refresh();
                    }
                    catch (Exception e)
                    {
                        MessageBox.Show(f, "그림을 넣지 못했어요: " + e.Message, "칸칸", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            };
            remove.Click += delegate
            {
                Prefs.ClearPicture();
                thumb.Image = null;
                remove.Enabled = false;
                Corner.Refresh();
            };
            // [그림 빼기]는 [내 그림 넣기] 오른쪽
            add.SizeChanged += delegate { remove.Location = new Point(add.Right + (int)(6 * k), add.Top); };
            remove.Location = new Point(add.Right + (int)(6 * k), add.Top);
            side.Controls.Add(box);
            box.BringToFront();
            try { Plus.Call(Plus.Main, "ApplySkinTo", (Control)box); } catch { }
            title.ForeColor = head != null ? head.ForeColor : side.ForeColor;
        }

        public static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (Control d in AllControls(c)) yield return d;
            }
        }
    }

    // ───────────────────────────── 탭 여러 개 고르기 · 고정 탭 빼고 전부 닫기 (v1.3 · 본체는 ..\KanKanTabPick.cs)
    static class TabPicking
    {
        static readonly HashSet<Control> done = new HashSet<Control>();
        static readonly Dictionary<Control, int> waited = new Dictionary<Control, int>();

        // KanKanEdge(탭 더블클릭 메뉴)가 탭 줄에 먼저 붙은 뒤에 붙어야 Ctrl+빠른 두 번 누름을 먼저 받음. 10번 기다려도 없으면 그냥 붙음
        static bool EdgeHooked(TabControl tabs)
        {
            Assembly edge = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "KanKanEdge");
            if (edge == null) return true;
            var hooks = Plus.Get(edge.GetType("KanKanEdge.Edge"), "tabHooks") as System.Collections.IDictionary;
            return hooks == null || hooks.Contains(tabs);
        }

        public static void Hook(Control pane)
        {
            if (done.Contains(pane) || Plus.KK.GetType("KanKanTabs.TabPick") != null) return;   // 본체(소스판)에 이미 있으면 두 번 걸지 않음
            int tries;
            waited.TryGetValue(pane, out tries);
            waited[pane] = tries + 1;
            if (tries < 10 && !EdgeHooked((TabControl)Plus.Get(pane, "Tabs"))) return;
            done.Add(pane);
            Type theme = Plus.KK.GetType("KanKan.ExplorerTheme");
            KanKanTabs.TabPick.Attach(new KanKanTabs.Host
            {
                Pane = pane,
                Tabs = (TabControl)Plus.Get(pane, "Tabs"),
                Badge = (Control)Plus.Get(pane, "number"),
                Bar = (Control)Plus.Get(pane, "paneBar"),
                Tip = (ToolTip)Plus.Get(Plus.Main, "Tip"),
                Number = () => (int)Plus.Get(pane, "Index") + 1,
                IsPinned = i => (bool)Plus.Call(pane, "TabIsPinned", i),
                CloseOthers = i => Plus.Call(pane, "CloseOthers", i),
                MoveHere = (page, i) => Plus.Call(pane, "MoveTabHere", page, i),
                Status = text => Plus.Call(Plus.Main, "ShowStatus", text),
                Ink = () => (Color)Plus.Get(theme, "Text"),
                TabMenu = i => (ContextMenuStrip)Plus.Call(pane, "BuildTabMenu", i),
                PaneMenu = () => (ContextMenuStrip)Plus.Call(pane, "BuildPaneMenu")
            });
        }
    }

    // ───────────────────────────── 화면 정리 4건 (2026-12-16 개발회의 · v13l) ─────────────────────────────
    //  ① 탭이 1개면 탭 줄 숨김 ② 이름 열을 남는 자리만큼 ③ 좁은 칸은 정렬 단추 숨김 ④ '이름 찾기' 안내를 입력칸 안에
    static class Tidy
    {
        internal const int SortHideWidth = 560;   // 96dpi 기준 칸 머리 너비. ↻ 새로 고침을 숨기는 기준과 같음
        static readonly HashSet<Control> seen = new HashSet<Control>();
        static readonly List<Action> updates = new List<Action>();

        public static void Sync()
        {
            foreach (Control c in Ui.AllControls(Plus.Main))
            {
                string type = c.GetType().FullName;
                if (type == "KanKan.Pane") try { TabPicking.Hook(c); } catch (Exception e) { Plus.Log("TabPick: " + e.Message); }
                if (type != "KanKan.Pane" && type != "KanKan.FileRows" || !seen.Add(c)) continue;
                try
                {
                    if (type == "KanKan.Pane") { HookTabs(c); HookSort(c); }
                    else { HookName(c); HookFilter(c); }
                }
                catch (Exception e) { Plus.Log("Tidy " + type + ": " + e.Message); }
            }
            foreach (Action a in updates) try { a(); } catch (Exception e) { Plus.Log("Tidy: " + e.Message); }
            try { Readable(); } catch (Exception e) { Plus.Log("Tidy 흐린 글씨: " + e.Message); }
        }

        // 일부 밝은 색 스킨에서 위쪽 막대 위 흐린 글씨가 4.5:1에 모자람 → 지금 스킨의 흐린 색만 조금 진하게
        static void Readable()
        {
            object palette = Plus.Get(Plus.KK.GetType("KanKan.ExplorerTheme"), "Palette");
            Color muted = (Color)Plus.Get(palette, "Muted"), bar = (Color)Plus.Get(palette, "Toolbar"), text = (Color)Plus.Get(palette, "Text");
            if (Contrast(muted, bar) >= 4.5) return;
            Color better = text;
            for (int i = 1; i <= 20; i++)
            {
                Color c = Color.FromArgb(muted.R + (text.R - muted.R) * i / 20, muted.G + (text.G - muted.G) * i / 20, muted.B + (text.B - muted.B) * i / 20);
                if (Contrast(c, bar) >= 4.55) { better = c; break; }
            }
            palette.GetType().GetField("Muted", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(palette, better);
            foreach (Control c in Ui.AllControls(Plus.Main))   // 이미 옛 색을 받아 둔 글씨도 바꿈
            {
                if (c.ForeColor.ToArgb() == muted.ToArgb()) c.ForeColor = better;
                c.Invalidate();
            }
        }

        // ── ① 탭 줄
        sealed class TabRow : NativeWindow
        {
            [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
            readonly TabControl tabs;
            public TabRow(TabControl tabs)
            {
                this.tabs = tabs;
                if (tabs.IsHandleCreated) AssignHandle(tabs.Handle);
                tabs.HandleCreated += delegate { try { AssignHandle(tabs.Handle); } catch { } };
                tabs.HandleDestroyed += delegate { try { ReleaseHandle(); } catch { } };
            }

            // 색을 칠했거나 고정한 탭은 그 표시를 봐야 하므로 1개여도 탭 줄을 남김
            public bool Hide
            {
                get
                {
                    if (tabs.TabCount != 1) return false;
                    TabPage page = tabs.TabPages[0];
                    if (page.Tag is int && (int)page.Tag > 0) return false;
                    object pinned = page.Controls.Count > 0 ? Plus.Get(page.Controls[0], "IsPinned") : null;
                    return !(pinned is bool && (bool)pinned);
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg != 0x1328 || m.WParam != IntPtr.Zero || !Hide) { base.WndProc(ref m); return; }   // TCM_ADJUSTRECT: 창 → 내용 자리
                RECT before = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                base.WndProc(ref m);
                Marshal.StructureToPtr(before, m.LParam, false);   // 내용이 탭 컨트롤 전체를 덮음(머리 조각이 비치지 않게)
            }

            public void Apply()
            {
                if (tabs.IsDisposed || !tabs.IsHandleCreated) return;
                FieldInfo cache = typeof(TabControl).GetField("cachedDisplayRect", BindingFlags.NonPublic | BindingFlags.Instance);
                if (cache != null) cache.SetValue(tabs, Rectangle.Empty);
                Rectangle area = tabs.DisplayRectangle;
                foreach (TabPage page in tabs.TabPages) if (page.Bounds != area) page.Bounds = area;
            }
        }

        static void HookTabs(Control pane)
        {
            TabControl tabs = (TabControl)Plus.Get(pane, "Tabs");
            TabRow row = new TabRow(tabs);
            Action later = delegate { if (tabs.IsHandleCreated) tabs.BeginInvoke(new Action(row.Apply)); };
            tabs.ControlAdded += delegate { later(); };
            tabs.ControlRemoved += delegate { later(); };
            tabs.SelectedIndexChanged += delegate { later(); };
            tabs.SizeChanged += delegate { later(); };
            updates.Add(row.Apply);

            Button add = Plus.Get(pane, "addTabButton") as Button;
            ToolTip tip = Plus.Get(Plus.Main, "Tip") as ToolTip;
            if (add == null || tip == null) return;
            string old = tip.GetToolTip(add);
            tip.SetToolTip(add, (old == "" ? "새 탭" : old) + "\n탭 줄은 탭이 2개부터 보여요 (색 칠한 탭·고정 탭은 1개여도 보여요)");
        }

        // ── ③ 정렬 단추. 목록 제목이 보일 때만 숨김(제목을 눌러 정렬할 수 있게). 아이콘 보기에는 남김
        static void HookSort(Control pane)
        {
            Panel bar = Plus.Get(pane, "paneBar") as Panel;
            Button sort = Plus.Get(pane, "SortButton") as Button;
            if (bar == null || sort == null) return;
            bool hidden = false;
            Action apply = delegate
            {
                int level = (int)Plus.Get(pane, "BarLevel");
                bool want = bar.ClientSize.Width < SortHideWidth * pane.DeviceDpi / 96 && level < 2 && HasHeadings(pane);
                if (want) { hidden = true; if (sort.Visible) sort.Visible = false; }
                else if (hidden) { hidden = false; sort.Visible = level < 2; }
            };
            bar.SizeChanged += delegate { apply(); };
            sort.TextChanged += delegate { apply(); };
            sort.VisibleChanged += delegate { if (sort.Visible) apply(); };
            updates.Add(apply);
        }

        static bool HasHeadings(Control pane)
        {
            TabControl tabs = (TabControl)Plus.Get(pane, "Tabs");
            if (tabs.SelectedTab == null) return true;
            foreach (Control c in Ui.AllControls(tabs.SelectedTab))
            {
                if (c.GetType().FullName != "KanKan.FileRows") continue;
                ListView list = Plus.Get(c, "list") as ListView;
                return list == null || list.View == View.Details;
            }
            return true;
        }

        // ── ② 이름 열
        static void HookName(Control rows)
        {
            ListView list = Plus.Get(rows, "list") as ListView;
            FieldInfo guard = rows.GetType().GetField("fittingColumns", BindingFlags.NonPublic | BindingFlags.Instance);
            if (list == null || guard == null) return;
            int chosen = 0, mine = -1;   // chosen: 칸칸·사용자가 정한 이름 열 폭, mine: 여기서 늘려 놓은 폭
            string last = "";
            Action fit = delegate
            {
                int[] fields = (int[])Plus.Get(rows, "detailColumns");
                if (list.View != View.Details || (bool)guard.GetValue(rows) || list.Columns.Count != fields.Length + 1) return;
                int at = Array.IndexOf(fields, 0);
                if (at < 0 || list.ClientSize.Width <= 0) return;
                int others = 0;
                for (int i = 0; i < fields.Length; i++) if (i != at) others += list.Columns[i].Width;
                // 칸 너비·다른 열·폴더가 그대로면 다시 손대지 않음(사용자가 끌어 줄인 폭을 바로 되돌리지 않게)
                string now = list.ClientSize.Width + "|" + others + "|" + Plus.Get(rows, "currentFolder") + "|" + list.Columns[at].GetHashCode();
                if (now == last) return;
                last = now;
                if (list.Columns[at].Width != mine) chosen = list.Columns[at].Width;
                mine = Math.Max(chosen, list.ClientSize.Width - others);
                guard.SetValue(rows, true);   // 늘린 폭이 '사용자가 정한 폭'으로 저장되지 않게
                try
                {
                    list.Columns[at].Width = mine;
                    list.Columns[fields.Length].Width = Math.Max(0, list.ClientSize.Width - others - mine);
                }
                finally { guard.SetValue(rows, false); }
            };
            list.ClientSizeChanged += delegate { fit(); };
            list.ColumnWidthChanged += delegate { fit(); };
            updates.Add(fit);
        }

        // ── ④ '이름 찾기' 안내
        internal const string Cue = "이름 찾기";

        internal static Color CueColor(Color back)
        {
            Color muted = Color.FromArgb(128, 128, 128);
            try { muted = (Color)Plus.Get(Plus.KK.GetType("KanKan.ExplorerTheme"), "MutedText"); } catch { }
            // 흐린 글씨가 바탕에 묻히는 스킨에서는 검정·흰색 쪽으로 당겨 4.5:1 이상으로
            Color to = Contrast(Color.Black, back) > Contrast(Color.White, back) ? Color.Black : Color.White;
            Color c = muted;
            for (int i = 1; i <= 10 && Contrast(c, back) < 4.5; i++)
                c = Color.FromArgb(muted.R + (to.R - muted.R) * i / 10, muted.G + (to.G - muted.G) * i / 10, muted.B + (to.B - muted.B) * i / 10);
            return c;
        }

        internal static double Contrast(Color a, Color b)
        {
            double x = Light(a) + 0.05, y = Light(b) + 0.05;
            return x > y ? x / y : y / x;
        }

        static double Light(Color c) { return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B); }
        static double Part(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }

        static void HookFilter(Control rows)
        {
            TextBox filter = Plus.Get(rows, "filter") as TextBox;
            Label label = Plus.Get(rows, "filterLabel") as Label;
            if (filter == null || label == null) return;
            label.Visible = false;
            new AfterPaint(filter, delegate(Control c, Graphics g)
            {
                if (filter.TextLength > 0) return;
                TextRenderer.DrawText(g, Cue, filter.Font, filter.ClientRectangle, CueColor(filter.BackColor),
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            });
            EventHandler redraw = delegate { filter.Invalidate(); };
            filter.TextChanged += redraw;
            filter.GotFocus += redraw;
            filter.LostFocus += redraw;
            ToolTip tip = Plus.Get(Plus.Main, "Tip") as ToolTip;
            if (tip != null) tip.SetToolTip(filter, "이 폴더에서 이름 찾기 (Ctrl+F)\n일부만 쳐도 걸러 줘요 · Esc로 지워요");
            filter.Invalidate();
        }
    }

    // ───────────────────────────── 판 이름·바뀐 내용 ─────────────────────────────
    static class Release
    {
        const string Old = "v1.1 (2026-12-16)";
        internal const string Label = "v1.6.0 (2026-12-17)";
        static ToolStripItem menu;

        internal const string Notes =
            "■ v1.6.0 (2026-12-17)\r\n\r\n" +
            "- 🔧 설치판에서 꺼져 있던 아래 기능 줄·칸 색·종류별 아이콘을 되살렸어요.\r\n" +
            "- 🧭 새 배치: 윗줄 1층, 왼쪽 즐겨찾기·드라이브 남은 공간, 오른쪽 미리보기. 예전 메뉴는 [설정] 안에 있어요.\r\n" +
            "- ⚙ [아이콘·색 설정…]에서 새 배치·채움 아이콘·기능 줄·칸 색·미리보기 단추를 각각 켜고 꺼요.\r\n" +
            "\r\n" +
            "■ v1.4.2 (2026-12-17)\r\n\r\n" +
            "◆ 빨라진 것\r\n" +
            "- 🔎 파일 찾기에서 [지금 폴더만]·[폴더 고르기…]로 찾을 때, 폴더가 많은 곳을 훨씬 빨리 훑어요. 찾는 결과는 같아요. 확인: 파일 찾기 → 폴더 고르기…\r\n" +
            "\r\n" +
            "■ v1.4.1 (2026-12-17)\r\n\r\n" +
            "◆ 고친 것\r\n" +
            "- Ctrl·Shift+클릭으로 탭을 고르다가 탭 줄 밖에서 손을 떼면, 그 뒤로 탭 줄이 마우스 움직임을 계속 무시하던 것. 확인: 탭을 Ctrl+누른 채 아래로 끌어 떼고 탭 위에서 움직이기\r\n" +
            "\r\n" +
            "■ v1.4 (2026-12-16)\r\n\r\n" +
            "◆ 새로 생긴 것\r\n" +
            "- 🧰 아래 기능 줄: 옆 칸 복사·이동, 새 폴더, 이름 바꾸기, 압축, 두 칸 비교, 경로 복사, 휴지통을 단추로 눌러요. 복사·이동·휴지통은 한 번 더 물어봐요. 확인: 창 맨 아래\r\n" +
            "- 👀 미리보기 아래 단추: 파일을 고르면 [열기]·[복사]·[경로]·[이름]이 나와요. 확인: 파일 한 번 누르고 미리보기 아래\r\n" +
            "- 🎨 칸마다 색: 1번 칸은 스킨 색, 다른 칸은 서로 다른 색 띠와 번호. 확인: 칸 배치를 2칸 이상으로\r\n" +
            "- 🗂 파일 종류별 아이콘(폴더·한글·엑셀·PDF·PPT·그림·압축·영상): 네모·동그라미·서류 모양이나 원래대로를 골라요. 칸칸 안에서만 바뀌어요. 확인: 설정 → 보기·스킨 → [아이콘·색 설정…]\r\n" +
            "- 🌈 색 스킨 10개 추가(청록·하늘·파랑·민트·숲·노랑·산호·분홍·먹·보라). 확인: 위쪽 [스킨]\r\n" +
            "\r\n" +
            "◆ 바뀐 것\r\n" +
            "- 동물 그림을 모두 뺐어요. 동물 이름이던 스킨 10개는 색은 그대로 두고 이름만 색 이름으로 바꿨어요. '내 그림 넣기'는 그대로예요.\r\n" +
            "\r\n" +
            "◆ 고친 것\r\n" +
            "- 어두운 스킨에서 설정·스킨 창의 제목 줄, 표 머리글, 고르기 상자, 스크롤 막대가 하얗게 남던 것을 스킨 색으로. 확인: 게임·네온 스킨 → 설정\r\n" +
            "- 사용법 창의 [바뀐 내용] 단추가 옛 판을 보여 주던 것. 확인: F1 → 아래 [바뀐 내용]\r\n" +
            "\r\n" +
            "■ v1.3 (2026-12-16)\r\n\r\n" +
            "◆ 탭 여러 개 한 번에\r\n" +
            "- Shift+클릭은 지금 보는 탭부터 누른 탭까지, Ctrl+클릭은 하나씩 더하거나 빼요. 그냥 누르면 풀려요.\r\n" +
            "- 고른 탭은 끌어 놓거나, 오른쪽 클릭 → [선택한 탭 N개 옮기기]로 같은 칸의 맨 앞·맨 뒤나 다른 칸으로 옮겨요. 탭이 1개뿐이라 탭 줄이 숨은 칸에는 이 메뉴로 옮기세요.\r\n\r\n" +
            "◆ 고정 탭 빼고 전부 닫기\r\n" +
            "- 탭이나 칸 번호를 오른쪽 클릭해요. 고정한 탭이 없으면 지금 보는 탭 하나는 남아요. 닫은 탭은 Ctrl+Shift+T로 되살려요.\r\n\r\n" +
            "■ v1.2 (2026-12-16)\r\n\r\n" +
            "◆ 동물 그림 새로\r\n" +
            "- v1.2 · 동물 그림 새로: 열 마리 모두 폴더 뒤에서 빼꼼 내다보는 모습이에요(폴더 나무 구석·스킨 카드).\r\n\r\n" +
            "◆ 화면 정리\r\n" +
            "- 탭이 1개뿐인 칸은 탭 줄을 숨겨서 목록이 한 줄 더 보여요. 색 칠한 탭·고정 탭은 1개여도 보여요. 새 탭은 [+ 탭] 또는 Ctrl+T.\r\n" +
            "- 이름 열이 남는 자리만큼 넓어져서 긴 파일 이름이 덜 잘려요.\r\n" +
            "- 칸이 좁으면 정렬 단추를 숨겨요. 목록 제목(이름·수정한 날짜·종류·크기)을 누르면 정렬돼요.\r\n" +
            "- '이름 찾기' 글씨를 입력칸 안으로 옮겨 입력칸이 넓어졌어요.\r\n" +
            "- 귤·하늘·체리 같은 밝은 색 스킨에서 위쪽 막대의 흐린 글씨를 조금 진하게 해 더 잘 보여요.\r\n\r\n";

        public static void Install()
        {
            Form main = Plus.Main;
            EventHandler rename = delegate { if (main.Text.Contains(Old)) main.Text = main.Text.Replace(Old, Label); };
            main.TextChanged += rename;
            rename(null, null);
        }

        // 사용법 창의 [바뀐 내용] 단추도 지금 판 번호와 새 내용으로
        public static void FixHelp(Form help)
        {
            Button b = Ui.AllControls(help).OfType<Button>().FirstOrDefault(x => x.Text != null && x.Text.StartsWith("바뀐 내용"));
            if (b == null) return;
            b.Text = "바뀐 내용 · " + Label;
            var events = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component)
                .GetProperty("Events", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(b, null);
            object key = typeof(Control).GetField("EventClick", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Delegate old = events[key];
            if (old != null) events.RemoveHandler(key, old);
            b.Click += delegate { Show(); };
        }

        public static void Sync()
        {
            if (menu != null) return;
            foreach (Control c in Ui.AllControls(Plus.Main))
            {
                MenuStrip strip = c as MenuStrip;
                if (strip == null) continue;
                foreach (ToolStripMenuItem top in strip.Items.OfType<ToolStripMenuItem>())
                    foreach (ToolStripItem it in top.DropDownItems)
                        if (it.Text != null && it.Text.StartsWith("바뀐 내용"))
                        {
                            menu = it;
                            it.Text = "바뀐 내용 · " + Label;
                            Ui.ReplaceClick(it, delegate { Show(); });
                            return;
                        }
            }
        }

        internal static Form CreateDialog()
        {
            Type type = Plus.KK.GetType("KanKan.ChangesDialog");
            Form d = (Form)Activator.CreateInstance(type, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null,
                new object[] { Plus.Main.Font, Screen.FromControl(Plus.Main).WorkingArea }, null);
            d.Text = "칸칸 탐색기 · 바뀐 내용 · " + Label;
            TextBox body = (TextBox)Plus.Get(d, "Body");
            int first = body.Text.IndexOf("■ ", StringComparison.Ordinal);   // 머리말 바로 아래, 예전 판들 위
            body.Text = body.Text.Insert(Math.Max(0, first), Notes);
            return d;
        }

        static void Show()
        {
            try { using (Form d = CreateDialog()) d.ShowDialog(Plus.Main); }
            catch (Exception e)
            {
                Plus.Log("바뀐 내용 창: " + e);
                MessageBox.Show(Plus.Main, Notes, "칸칸 · 바뀐 내용", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    // 시험용 (KANKAN_PLUS_TEST 환경 변수가 있을 때만)
    static class Test
    {
        [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int f);
        [DllImport("user32")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        public static void Start()
        {
            string t = Environment.GetEnvironmentVariable("KANKAN_PLUS_TEST");
            if (string.IsNullOrEmpty(t)) return;
            string outDir = Environment.GetEnvironmentVariable("KANKAN_PLUS_OUT") ?? Plus.DataDir;
            System.Windows.Forms.Timer tm = new System.Windows.Forms.Timer();
            int step = 0;
            tm.Interval = 2500;
            tm.Tick += delegate
            {
                step++;
                try
                {
                    if (t == "dump")
                    {
                        StringBuilder sb = new StringBuilder();
                        foreach (Control c in Ui.AllControls(Plus.Main))
                        {
                            ToolStrip ts = c as ToolStrip;
                            if (ts == null) continue;
                            sb.AppendLine("## " + ts.GetType().Name + " " + ts.Name);
                            foreach (ToolStripItem it in ts.Items) DumpItem(sb, it, 1);
                        }
                        File.WriteAllText(Path.Combine(outDir, "dump.txt"), sb.ToString(), Encoding.UTF8);
                        tm.Stop(); Plus.Log("TEST dump done");
                    }
                    else if (t == "tabs") { tm.Stop(); TabsTest(outDir); Plus.Main.Close(); }
                    else if (t == "check" || t == "check2" || t == "screens") { tm.Stop(); FeatureCheck.Start(t, outDir); }
                    else if (t == "look") { tm.Stop(); LookTest(outDir); Plus.Main.Close(); }
                    else if (t == "main") { Shot(Plus.Main, Path.Combine(outDir, "main.png")); tm.Stop(); Plus.Log("TEST main done"); }
                    else if (t == "dash")
                    {
                        if (step == 1)
                        {
                            // 윗줄 [더보기 ▾] → [스킨] 을 실제로 누른 것처럼
                            ToolStripItem b = null;
                            foreach (Control c in Ui.AllControls(Plus.Main))
                            {
                                ToolStrip ts = c as ToolStrip; if (ts == null) continue;
                                foreach (ToolStripItem it in ts.Items)
                                {
                                    ToolStripDropDownItem dd = it as ToolStripDropDownItem;
                                    if (dd == null || dd.Text != "더보기") continue;
                                    dd.ShowDropDown();
                                    foreach (ToolStripItem x in dd.DropDownItems) if (x.Text == "스킨") b = x;
                                }
                            }
                            Plus.Log("TEST 더보기>스킨 " + (b == null ? "없음" : "있음"));
                            ToolStripItem bb = b;
                            Plus.Main.BeginInvoke(new Action(delegate { if (bb != null) bb.PerformClick(); else Ui.OpenSkinDashboard(); }));
                        }
                        else if (step == 2)
                        {
                            Form d = Application.OpenForms.Cast<Form>().FirstOrDefault(x => x.GetType().Name == "SkinDialog");
                            Plus.Log("TEST dialog " + (d != null));
                            if (d != null)
                            {
                                object picker = Ui.AllControls(d).First(x => x.GetType().Name == "SkinPicker");
                                Shot(d, Path.Combine(outDir, "dash_top.png"));
                                int want;
                                if (!int.TryParse(Environment.GetEnvironmentVariable("KANKAN_PLUS_PICK") ?? "31", out want)) want = 31;
                                picker.GetType().GetProperty("SelectedIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(picker, want, null);
                                try { Plus.Call(picker, "Reveal"); } catch { }
                            }
                        }
                        else if (step == 3)
                        {
                            Form d = Application.OpenForms.Cast<Form>().FirstOrDefault(x => x.GetType().Name == "SkinDialog");
                            if (d != null)
                            {
                                Shot(d, Path.Combine(outDir, "dash_pick.png"));
                                d.DialogResult = DialogResult.OK; // [저장]
                            }
                        }
                        else if (step == 5) { Shot(Plus.Main, Path.Combine(outDir, "main_after.png")); tm.Stop(); Plus.Log("TEST dash done"); }
                    }
                    else if (t == "pic")
                    {
                        if (step == 1) { Prefs.SetPicture(Environment.GetEnvironmentVariable("KANKAN_PLUS_IMG")); Corner.Refresh(); }
                        else if (step == 2) { Shot(Plus.Main, Path.Combine(outDir, "pic.png")); Prefs.ClearPicture(); tm.Stop(); Plus.Log("TEST pic done"); }
                    }
                    else if (t == "tidy") { if (!TidyStep(step, outDir)) { tm.Stop(); Plus.Main.Close(); } }
                    else if (t == "dashdump")
                    {
                        if (step == 1) { Plus.Main.BeginInvoke(new Action(Ui.OpenSkinDashboard)); return; }
                        Form d = Application.OpenForms.Cast<Form>().FirstOrDefault(x => x.GetType().Name == "SkinDialog");
                        if (d == null) return;
                        if (step == 3)
                        {
                            string sc = Environment.GetEnvironmentVariable("KANKAN_PLUS_SCROLL");
                            Control side = (Control)Plus.Get(d, "side");
                            if (sc != null) { ScrollableControl sp = side as ScrollableControl; if (sp != null) sp.AutoScrollPosition = new Point(0, int.Parse(sc)); }
                            string cb = Environment.GetEnvironmentVariable("KANKAN_PLUS_COMBO");
                            if (cb != null) { string[] kv = cb.Split('='); ComboBox c = (ComboBox)Plus.Get(d, kv[0]); c.SelectedIndex = int.Parse(kv[1]); }
                            return;
                        }
                        StringBuilder sb = new StringBuilder();
                        Panel pk = (Panel)Ui.AllControls(d).First(x => x.GetType().Name == "SkinPicker");
                        sb.AppendLine("picker scroll=" + pk.AutoScrollPosition + " disp=" + pk.DisplayRectangle + " client=" + pk.ClientSize + " min=" + pk.AutoScrollMinSize + " pad=" + pk.Padding);
                        if (Environment.GetEnvironmentVariable("KANKAN_PLUS_PTOP") == "1") { pk.AutoScrollPosition = new Point(0, 0); Application.DoEvents(); sb.AppendLine("after top scroll=" + pk.AutoScrollPosition); }
                        foreach (Control c in Ui.AllControls(d))
                        {
                            int depth = 0; for (Control q = c.Parent; q != null && q != d; q = q.Parent) depth++;
                            sb.AppendLine(new string(' ', depth * 2) + c.GetType().Name + " [" + c.Name + "] " + c.Bounds + " vis=" + c.Visible + " txt=" + (c.Text ?? "").Replace("\n", "/"));
                            ComboBox cbx = c as ComboBox;
                            if (cbx != null) sb.AppendLine(new string(' ', depth * 2 + 2) + "items: " + string.Join(" | ", cbx.Items.Cast<object>().Select(o => o.ToString())));
                        }
                        foreach (string fn in new[] { "preset", "font", "background", "banner", "tab", "preview", "side" })
                        {
                            Control c = Plus.Get(d, fn) as Control;
                            sb.AppendLine("field " + fn + " = " + (c == null ? "null" : c.GetType().Name + " " + c.Bounds + " parent=" + (c.Parent == null ? "-" : c.Parent.GetType().Name)));
                        }
                        File.WriteAllText(Path.Combine(outDir, "dashdump.txt"), sb.ToString(), Encoding.UTF8);
                        Shot(d, Path.Combine(outDir, "dash_full.png"));
                        tm.Stop(); Plus.Log("TEST dashdump done");
                    }
                    else if (t == "wheelinfo")
                    {
                        tm.Interval = 1000;
                        Control pp = Ui.AllControls(Plus.Main).FirstOrDefault(x => x.GetType().Name == "PreviewPanel");
                        if (pp == null) return;
                        object pic = Plus.Get(pp, "picture"), txt = Plus.Get(pp, "text");
                        Control vis = ((Control)pic).Visible ? (Control)pic : (Control)txt;
                        Point c = vis.PointToScreen(new Point(vis.Width / 2, vis.Height / 2));
                        File.WriteAllText(Path.Combine(outDir, "center.txt"), c.X + "," + c.Y);
                        IntPtr h = WindowFromPoint(c); StringBuilder cn = new StringBuilder(256); GetClassName(h, cn, 256);
                        string chain = "";
                        Control uc = Control.FromChildHandle(h);
                        for (Control q = uc; q != null && chain.Length < 400; q = q.Parent) chain += q.GetType().FullName + "[" + q.Name + "," + q.Bounds + "] < ";
                        if (step == 3) Shot(Plus.Main, Path.Combine(outDir, "real.png"));
                        string line = chain + "\r\n" + DateTime.Now.ToString("HH:mm:ss") + " pic=" + ((Control)pic).Visible + " txt=" + ((Control)txt).Visible + " zf=" + ((RichTextBox)txt).ZoomFactor + " picZoom=" + Plus.Get(pic, "zoom") + " under=" + cn + (h == vis.Handle ? " (same)" : "") + "\r\n";
                        File.AppendAllText(Path.Combine(outDir, "wheel.txt"), line, Encoding.UTF8);
                    }
                    else if (t == "prev")
                    {
                        Control pp = Ui.AllControls(Plus.Main).FirstOrDefault(x => x.GetType().Name == "PreviewPanel");
                        if (step < 3) return;
                        if (step == 3)
                        {
                            Point c = pp.PointToScreen(new Point(pp.Width / 2, pp.Height / 2));
                            IntPtr h = WindowFromPoint(c);
                            StringBuilder cn = new StringBuilder(256); GetClassName(h, cn, 256);
                            Plus.Log("TEST wheel target " + h + " class=" + cn);
                            IntPtr lp = (IntPtr)(((c.Y & 0xFFFF) << 16) | (c.X & 0xFFFF));
                            PostMessage(h, 0x020A, (IntPtr)((120 << 16) | 8), lp);
                            PostMessage(h, 0x020A, (IntPtr)((120 << 16) | 8), lp);
                            return;
                        }
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("after ctrl+wheel x2 zf=" + ((RichTextBox)Plus.Get(pp, "text")).ZoomFactor + " picZoom=" + Plus.Get(Plus.Get(pp, "picture"), "zoom"));
                        foreach (Control c in Ui.AllControls(pp))
                            if (c.Visible && c.Width > 30 && c.Height > 30) sb.AppendLine(c.GetType().FullName + " " + c.Name + " " + c.Bounds + " h=" + c.Handle);
                        object pic = Plus.Get(pp, "picture"), txt = Plus.Get(pp, "text");
                        sb.AppendLine("picture.Visible=" + ((Control)pic).Visible + " text.Visible=" + ((Control)txt).Visible + " zf=" + ((RichTextBox)txt).ZoomFactor);
                        Shot(Plus.Main, Path.Combine(outDir, "prev_0.png"));
                        Plus.Call(pp, "ZoomStep", 120); Plus.Call(pp, "ZoomStep", 120); Plus.Call(pp, "ZoomStep", 120);
                        sb.AppendLine("after ZoomStep x3 zf=" + ((RichTextBox)txt).ZoomFactor + " picZoom=" + Plus.Get(pic, "zoom"));
                        Application.DoEvents();
                        Shot(Plus.Main, Path.Combine(outDir, "prev_1.png"));
                        File.WriteAllText(Path.Combine(outDir, "prev.txt"), sb.ToString(), Encoding.UTF8);
                        tm.Stop(); Plus.Log("TEST prev done");
                    }
                    else if (t == "close") { tm.Stop(); Plus.Main.Close(); }
                    else if (t == "import")
                    {
                        string info; int n = Backup.StageZip(Environment.GetEnvironmentVariable("KANKAN_PLUS_ZIP"), out info);
                        Plus.Log("TEST staged " + n); tm.Stop(); Ui.Restart("main");
                    }
                    else if (t == "export")
                    {
                        string z = Path.Combine(outDir, "test" + Backup.Ext);
                        SaveNow(); Backup.Export(z); tm.Stop(); Plus.Log("TEST export done " + new FileInfo(z).Length);
                    }
                }
                catch (Exception e) { Plus.Log("TEST: " + e); tm.Stop(); }
            };
            tm.Start();
        }

        // ── 탭 여러 개 고르기 점검: 결과는 tabs.txt (창은 화면 밖)
        static void TabsTest(string outDir)
        {
            log = new StringBuilder();
            logPath = Path.Combine(outDir, "tabs.txt");
            Plus.Main.StartPosition = FormStartPosition.Manual;
            Plus.Main.WindowState = FormWindowState.Normal;
            Plus.Main.Bounds = new Rectangle(-32000, -32000, 1500, 800);
            Action<int> pump = ms => { var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); } };
            pump(1000);
            for (int i = 0; i < 100 && KanKanTabs.TabPick.Hosts.Count < 2; i++) pump(100);
            try
            {
                new KanKanTabs.Probe
                {
                    Work = Path.Combine(outDir, "work"), ShotDir = outDir, Pump = pump, Check = Check,
                    NewTab = (h, path) => Plus.Call(h.Pane, "NewTab", path, true),
                    Pin = (h, i, on) => Plus.Call(h.Pane, "SetTabPinned", i, on),
                    TabMenu = (h, i) => { var m = h.TabMenu(i); KanKanTabs.TabPick.AddTabItems(m, h, i, 4); return m; },
                    PaneMenu = h => { var m = h.PaneMenu(); m.Items.Add(KanKanTabs.TabPick.CloseItem(h)); return m; }
                }.Run();
                TabsSkins(outDir);
            }
            catch (Exception e) { Check("시험이 끝까지 돎", false, e.ToString()); }
            Check("SUMMARY tabs", true, "");
        }

        // 모든 스킨: 고른 탭(옅은 글자색 바탕) 위 글씨 대비 4.5 이상 + 스킨마다 탭 줄 그림 한 장
        static void TabsSkins(string outDir)
        {
            Type theme = Plus.KK.GetType("KanKan.ExplorerTheme"), settings = Plus.KK.GetType("KanKan.SkinSettings"), palette = Plus.KK.GetType("KanKan.SkinPalette");
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            object saved = Plus.Get(theme, "Palette");
            FieldInfo keep = theme.GetField("Palette", any);
            PropertyInfo prop = theme.GetProperty("Palette", any);
            Action<object> set = v => { if (keep != null) keep.SetValue(null, v); else prop.SetValue(null, v, null); };
            var pane = KanKanTabs.TabPick.Hosts.First(x => !x.Pane.IsDisposed && x.Pane.Visible && x.Number() == 1);
            TabControl tabs = pane.Tabs;
            while (tabs.TabCount < 3) Plus.Call(pane.Pane, "NewTab", Path.Combine(outDir, "work", "C"), true);
            tabs.SelectedIndex = 0;
            var names = (string[])Plus.Get(settings, "Presets");
            var sheet = new List<Bitmap>();
            double worst = 99; string at = "";
            for (int i = 0; i < names.Length; i++)
            {
                object s = Activator.CreateInstance(settings, true);
                FieldInfo f = settings.GetField("Preset", any);
                if (f != null) f.SetValue(s, i); else settings.GetProperty("Preset", any).SetValue(s, i, null);
                set(Activator.CreateInstance(palette, any, null, new[] { s }, null));
                Color ink = (Color)Plus.Get(theme, "Text");
                foreach (string key in new[] { "Tab", "Toolbar" })
                {
                    Color back = (Color)Plus.Get(theme, key);
                    Color mixed = Color.FromArgb(back.R + (ink.R - back.R) * KanKanTabs.TabPick.Shade / 255, back.G + (ink.G - back.G) * KanKanTabs.TabPick.Shade / 255, back.B + (ink.B - back.B) * KanKanTabs.TabPick.Shade / 255);
                    double ratio = Tidy.Contrast(ink, mixed);
                    if (ratio < worst) { worst = ratio; at = i + "번 " + names[i] + " " + key; }
                }
                // Shift+클릭으로 두 번째 탭까지 고른 그림
                KanKanTabs.TabPick.Clear();
                Rectangle r = tabs.GetTabRect(1);
                SendMessage(tabs.Handle, 0x201, (IntPtr)5, (IntPtr)(((r.Top + r.Height / 2) << 16) | (r.Left + r.Width / 2)));
                SendMessage(tabs.Handle, 0x202, IntPtr.Zero, IntPtr.Zero);
                Application.DoEvents();
                var strip = new Bitmap(tabs.Width, tabs.Height);
                tabs.DrawToBitmap(strip, new Rectangle(Point.Empty, strip.Size));
                var cut = new Bitmap(360, r.Bottom + 2);
                using (var g = Graphics.FromImage(cut))
                {
                    g.DrawImage(strip, 0, 0);
                    using (var font = new Font("Malgun Gothic", 8f)) TextRenderer.DrawText(g, i + " " + names[i], font, new Point(tabs.GetTabRect(tabs.TabCount - 1).Right + 6, 4), ink);
                }
                sheet.Add(cut);
                strip.Dispose();
            }
            set(saved);
            KanKanTabs.TabPick.Clear();
            Check("모든 스킨에서 고른 탭 글씨 대비 4.5 이상", worst >= 4.5, "스킨 " + names.Length + "개 · 가장 낮은 것 " + at + " " + worst.ToString("0.00"));
            int h = sheet[0].Height, rows = (sheet.Count + 2) / 3;
            using (var all = new Bitmap(1090, rows * (h + 4)))
            {
                using (var g = Graphics.FromImage(all))
                {
                    g.Clear(Color.Gray);
                    for (int i = 0; i < sheet.Count; i++) g.DrawImage(sheet[i], (i % 3) * 364, (i / 3) * (h + 4));
                }
                all.Save(Path.Combine(outDir, "tabs_skins.png"));
            }
        }

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        // ── 화면 정리 4건 점검: 결과는 tidy.txt
        static StringBuilder log;
        static string logPath;
        // 새 배치·채움 아이콘·기능 줄·칸 색·미리보기 단추를 설정 창에서 하나씩 끄고 켬 (취소=그대로 · 저장=바뀌고 파일에 남음)
        static void LookTest(string outDir)
        {
            log = new StringBuilder(); logPath = Path.Combine(outDir, "look_test.txt");
            string[] boxes = { "layout", "filled", "bar", "pane", "preview" };
            string[] keys = { "newlayout", "filledicons", "funcbar", "panecolor", "previewbuttons" };
            Func<bool> layoutOn = () => (bool)Plus.Get(Plus.Main, "newLayout");
            Func<string> file = () => File.Exists(Path.Combine(Plus.DataDir, "kankanplus.txt")) ? File.ReadAllText(Path.Combine(Plus.DataDir, "kankanplus.txt")) : "";
            Func<bool> strips = () => Ui.AllControls(Plus.Main).Any(c => c.Name == "kkplusStrip" && c.Visible);
            Action<string, bool, bool> set = (box, on, save) =>
            {
                using (LookDialog d = new LookDialog())
                {
                    d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-3000, 0); d.Show(Plus.Main);
                    foreach (string name in box == "*" ? boxes : new[] { box }) ((CheckBox)Plus.Get(d, name)).Checked = on;
                    Application.DoEvents();
                    if (box == "*" && !on && !save) Shot(d, Path.Combine(outDir, "look_dialog.png"));
                    Button b = Ui.AllControls(d).OfType<Button>().First(x => x.Text == (save ? "저장" : "취소"));
                    b.PerformClick(); Application.DoEvents();
                    d.Close();
                }
                for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
            };
            Check("처음 값은 모두 켜짐", Look.Dashboard && Look.Filled && Look.FuncBar && Look.PaneColor && Look.PreviewBar && layoutOn(), "");
            Check("켜진 상태: 기능 줄 보임 · 칸 색 띠", FuncBar.Bar.Visible && strips(), "");
            Shot(Plus.Main, Path.Combine(outDir, "look_on.png"));
            set("*", false, false);
            Check("[취소]면 그대로", layoutOn() && FuncBar.Bar.Visible && Look.Filled && !file().Contains("newlayout=0"), "");
            for (int i = 0; i < boxes.Length; i++)
            {
                set(boxes[i], false, true);
                bool others = true;
                for (int j = 0; j < keys.Length; j++) if (j != i && Prefs.Value(keys[j], "1") == "0") others = false;
                Check(boxes[i] + " 끄고 [저장] → 파일에 남고 다른 것은 그대로", file().Contains(keys[i] + "=0") && others, "");
                Check(boxes[i] + " 끔이 화면에 반영", i == 0 ? !layoutOn() && FuncBar.Bar.Visible : i == 1 ? Look.Style("folder") == 0 && layoutOn() : i == 2 ? !FuncBar.Bar.Visible : i == 3 ? !strips() : !Look.PreviewBar, "");
                Shot(Plus.Main, Path.Combine(outDir, "look_off_" + boxes[i] + ".png"));
                set(boxes[i], true, true);
                Check(boxes[i] + " 다시 켜기", file().Contains(keys[i] + "=1") && layoutOn() && FuncBar.Bar.Visible && Look.Style("folder") != 0, "");
            }
            set("*", false, true);
            Check("모두 끔: 예전 배치 · 기능 줄·칸 색 없음", !layoutOn() && !FuncBar.Bar.Visible && !strips() && Look.Style("xls") == 0, "");
            Shot(Plus.Main, Path.Combine(outDir, "look_alloff.png"));
        }

        static void Check(string name, bool ok, string more)
        {
            log.AppendLine((ok ? "[통과] " : "[실패] ") + name + (more == "" ? "" : " · " + more));
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
        }

        static List<Control> Of(string type)
        {
            return Ui.AllControls(Plus.Main).Where(c => c.GetType().FullName == type).ToList();
        }

        static Control Rows(Control pane)
        {
            TabControl tabs = (TabControl)Plus.Get(pane, "Tabs");
            return Ui.AllControls(tabs.SelectedTab).First(c => c.GetType().FullName == "KanKan.FileRows");
        }

        static bool TidyStep(int step, string outDir)
        {
            if (log == null) { log = new StringBuilder(); logPath = Path.Combine(outDir, "tidy.txt"); }
            List<Control> panes = Of("KanKan.Pane").Where(c => c.Visible).ToList();
            Control pane = panes[0];
            TabControl tabs = (TabControl)Plus.Get(pane, "Tabs");
            int top = tabs.SelectedTab.Top;
            Control rows = Rows(pane);
            ListView list = (ListView)Plus.Get(rows, "list");
            Button sort = (Button)Plus.Get(pane, "SortButton");
            Control bar = (Control)Plus.Get(pane, "paneBar");
            int limit = Tidy.SortHideWidth * pane.DeviceDpi / 96;
            string size = "칸 머리 " + bar.Width + "px";
            int others = 0;
            int[] fields = (int[])Plus.Get(rows, "detailColumns");
            for (int i = 1; i < fields.Length && list.Columns.Count > fields.Length; i++) others += list.Columns[i].Width;
            string widths = list.Columns.Count > 0 ? "이름 " + list.Columns[0].Width + " · 나머지 " + others + " · 칸 " + list.ClientSize.Width : "";

            if (step == 1)
            {
                Check("판 이름", Plus.Main.Text.Contains("v1.6"), Plus.Main.Text);
                foreach (Control p in panes)
                {
                    TabControl pt = (TabControl)Plus.Get(p, "Tabs");
                    Check("① 탭 1개 → 탭 줄 숨김", pt.TabCount == 1 && pt.SelectedTab.Top <= 8, "탭 " + pt.TabCount + " · 내용 위 " + pt.SelectedTab.Top);
                    Control r = Rows(p);
                    ListView l = (ListView)Plus.Get(r, "list");
                    int all = 0; foreach (ColumnHeader h in l.Columns) all += h.Width;
                    Check("② 이름 열 채움(빈 열 0)", l.Columns[l.Columns.Count - 1].Width == 0 || all <= l.ClientSize.Width, "열 합 " + all + " · 칸 " + l.ClientSize.Width + " · 이름 " + l.Columns[0].Width);
                    Check("④ 왼쪽 '이름 찾기' 글씨 없음", !((Label)Plus.Get(r, "filterLabel")).Visible, "");
                }
                Check("② 다른 열까지 남는 자리 없음", list.Columns[0].Width + others >= list.ClientSize.Width, widths);
                Check("④ 입력칸에는 글자가 없음(안내는 그려서 보임)", ((TextBox)Plus.Get(rows, "filter")).Text == "", "");
                Shot(Plus.Main, Path.Combine(outDir, "tidy_main.png"));
                TextBox box = (TextBox)Plus.Get(rows, "filter");
                box.Text = "메모"; Application.DoEvents();
                Check("④ 입력칸에 치면 걸러짐", list.Items.Count == 1, list.Items.Count + "개");
                Shot(Plus.Main, Path.Combine(outDir, "tidy_typed.png"));
                box.Text = ""; Application.DoEvents();
                ToolStripItem menu = null;
                foreach (MenuStrip ms in Ui.AllControls(Plus.Main).OfType<MenuStrip>())
                    foreach (ToolStripMenuItem m in ms.Items.OfType<ToolStripMenuItem>())
                        foreach (ToolStripItem it in m.DropDownItems) if (it.Text != null && it.Text.StartsWith("바뀐 내용")) menu = it;
                Check("도움말 > 바뀐 내용 메뉴 판 이름", menu != null && menu.Text.Contains("v1.6"), menu == null ? "메뉴 없음" : menu.Text);
                using (Form d = Release.CreateDialog())
                {
                    d.StartPosition = FormStartPosition.Manual; d.Show(Plus.Main);
                    TextBox body = (TextBox)Plus.Get(d, "Body");
                    Check("바뀐 내용 창: 새 판이 맨 위 + 예전 기록 유지", body.Text.IndexOf("■ v1.6") >= 0 && body.Text.IndexOf("■ v1.6") == body.Text.IndexOf("■ ") && body.Text.Length > Release.Notes.Length + 200, "");
                    body.Select(0, 0); Application.DoEvents();
                    Shot(d, Path.Combine(outDir, "tidy_changes.png"));
                }
                Plus.Call(pane, "NewTab", Plus.Get(pane, "CurrentPath"), true);
            }
            else if (step == 2)
            {
                Check("① 탭 2개 → 탭 줄 보임", tabs.TabCount == 2 && top > 16, "내용 위 " + top);
                Shot(Plus.Main, Path.Combine(outDir, "tidy_two.png"));
                Plus.Call(pane, "CloseTab", tabs.SelectedIndex);
            }
            else if (step == 3)
            {
                Check("① 닫아서 1개 → 다시 숨김", tabs.TabCount == 1 && top <= 8, "탭 " + tabs.TabCount + " · 내용 위 " + top);
                Plus.Call(pane, "SetTabColor", 0, 2);
            }
            else if (step == 4)
            {
                Check("① 색 칠한 탭 1개 → 보임", top > 16, "내용 위 " + top);
                Plus.Call(pane, "SetTabColor", 0, 0);
                Plus.Call(pane, "SetTabPinned", 0, true);
            }
            else if (step == 5)
            {
                Check("① 고정 탭 1개 → 보임", top > 16, "내용 위 " + top);
                Plus.Call(pane, "SetTabPinned", 0, false);
            }
            else if (step == 6)
            {
                Check("① 색·고정 풀면 → 숨김", top <= 8, "내용 위 " + top);
                Plus.Main.WindowState = FormWindowState.Normal;
                Plus.Main.Size = new Size(1100, 800);
            }
            else if (step == 7)
            {
                Check("③ 좁은 칸 → 정렬 단추 숨김", bar.Width < limit && !sort.Visible, size + " · 보임 " + sort.Visible);
                Check("② 좁아도 이름 열은 남는 자리 이상", list.Columns[0].Width >= list.ClientSize.Width - others, widths);
                Shot(Plus.Main, Path.Combine(outDir, "tidy_narrow.png"));
                list.View = View.Tile;
                bar.Width -= 1;   // 크기가 바뀌면 다시 정함
            }
            else if (step == 8)
            {
                Check("③ 아이콘 보기(목록 제목 없음)에서는 정렬 단추 남김", sort.Visible || (int)Plus.Get(pane, "BarLevel") >= 2, size + " · 보임 " + sort.Visible + " · 단계 " + Plus.Get(pane, "BarLevel"));
                list.View = View.Details;
                Plus.Main.Size = new Size(2000, 800);
            }
            else if (step == 9)
            {
                Check("③ 넓은 칸 → 정렬 단추 다시 보임", bar.Width < limit || sort.Visible, size + " · 보임 " + sort.Visible);
                Check("② 넓어지면 이름 열도 넓어짐", list.Columns[0].Width + others >= list.ClientSize.Width && list.Columns[0].Width > 300, widths);
                Shot(Plus.Main, Path.Combine(outDir, "tidy_wide.png"));
                list.Columns[0].Width = 180;   // 사용자가 끌어 줄인 것처럼
            }
            else if (step == 10)
            {
                Check("② 직접 줄인 이름 열은 바로 되돌리지 않음", list.Columns[0].Width == 180, widths);
                Plus.Main.Size = new Size(1500, 800);
            }
            else if (step == 11)
            {
                Check("② 창 크기가 바뀌면 다시 채움", list.Columns[0].Width + others >= list.ClientSize.Width, widths);
                Type theme = Plus.KK.GetType("KanKan.ExplorerTheme"), settings = Plus.KK.GetType("KanKan.SkinSettings"), palette = Plus.KK.GetType("KanKan.SkinPalette");
                const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                object saved = Plus.Get(theme, "Palette");
                FieldInfo keep = theme.GetField("Palette", any);
                PropertyInfo prop = theme.GetProperty("Palette", any);
                Action<object> set = delegate(object v) { if (keep != null) keep.SetValue(null, v); else prop.SetValue(null, v, null); };
                int count = ((string[])Plus.Get(settings, "Presets")).Length;
                double worst = 99; int at = -1;
                for (int i = 0; i < count; i++)
                {
                    object s = Activator.CreateInstance(settings, true);
                    FieldInfo f = settings.GetField("Preset", any);
                    if (f != null) f.SetValue(s, i); else settings.GetProperty("Preset", any).SetValue(s, i, null);
                    set(Activator.CreateInstance(palette, any, null, new[] { s }, null));
                    Color back = (Color)Plus.Get(theme, "Field");
                    double ratio = Tidy.Contrast(Tidy.CueColor(back), back);
                    if (ratio < worst) { worst = ratio; at = i; }
                }
                double low = 99; int lowAt = -1;
                for (int i = 0; i < count; i++)
                {
                    object s = Activator.CreateInstance(settings, true);
                    FieldInfo f = settings.GetField("Preset", any);
                    if (f != null) f.SetValue(s, i); else settings.GetProperty("Preset", any).SetValue(s, i, null);
                    object made = Activator.CreateInstance(palette, any, null, new[] { s }, null);
                    set(made);
                    Tidy.Sync();
                    double ratio2 = Tidy.Contrast((Color)Plus.Get(made, "Muted"), (Color)Plus.Get(made, "Toolbar"));
                    if (ratio2 < low) { low = ratio2; lowAt = i; }
                }
                Check("모든 스킨에서 위쪽 막대의 흐린 글씨 대비 4.5 이상", low >= 4.5, "가장 낮은 것 " + lowAt + "번 " + low.ToString("0.00"));
                set(saved);
                Check("④ 모든 스킨에서 안내 글씨 대비 4.5 이상", worst >= 4.5, "스킨 " + count + "개 · 가장 낮은 것 " + at + "번 " + worst.ToString("0.00"));
                return false;
            }
            return true;
        }

        static void DumpItem(StringBuilder sb, ToolStripItem it, int depth)
        {
            sb.AppendLine(new string(' ', depth * 2) + it.GetType().Name + " [" + it.Text + "] avail=" + it.Available + " tip=" + it.ToolTipText);
            ToolStripDropDownItem dd = it as ToolStripDropDownItem;
            if (dd == null || depth > 3) return;
            try { dd.ShowDropDown(); dd.HideDropDown(); } catch { }
            foreach (ToolStripItem c in dd.DropDownItems) DumpItem(sb, c, depth + 1);
        }

        static void SaveNow()
        {
            foreach (string m in new[] { "SaveSession", "SaveFolderViews" })
                try { Plus.Call(Plus.Main, m); } catch { }
        }

        static void Shot(Form f, string path)
        {
            using (Bitmap b = new Bitmap(Math.Max(1, f.Width), Math.Max(1, f.Height)))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    IntPtr dc = g.GetHdc();
                    PrintWindow(f.Handle, dc, 2);
                    g.ReleaseHdc(dc);
                }
                b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
}
