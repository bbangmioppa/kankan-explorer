// KanKanView v1.24.0 (더보기 자주 쓰는 기능·윗줄 순서 MoreTop·공유폴더 색인 자리 NetIndex·복사 실패 문구 CopyNote·최근 검색어 목록 RecentPop) / v1.23.0 (뒤로·앞으로 없어진 폴더 건너뛰기 NavSkip·새 파일·수정 알림 NewFiles·TabAlert·뒤로 묶음 단추 NavBtns·옛날식 부품 모양 Dress) / v1.22.0 (새 스킨 13개 Skins·지난 판 설정 가져오기 Import·폴더 열기 연결 FolderLink) / v1.21.0 (엑셀 제목 줄 고정 Freeze·보던 쪽만 뽑기 PageOut·쪽 표시 Marks·설정 묶음 Settings) / v1.20.0 (파일 속 글자로 찾기 PdfText·사진 회전/체크무늬/휠 쪽 넘기기 PicTools·창으로 보기 고정/두 쪽/전체 화면/비교 BigWin·Diff) / v1.19.1 (미리보기 도구 모음 Strip·그림 유지 글 찾기 PicFind·창으로 보기 BigWin 추가) / v1.18.6 (PDF 자동 다시 그리기·큰 [다시 시도]·엑셀 셀 서식 추가): 칸칸 v1.18.0 추가 모듈 (rhwp 내장·원래 보기 확대·다른 칸과 비교·이름순 숫자 항상 켬·한글 불러오는 중 카드)
// KanKan.exe.config 의 appDomainManager 가 KanKanView.Manager 를 부르고, 여기서 KanKanPlus.Manager 를 이어 부른다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyFileVersion("1.24.0.0")]

namespace KanKanView
{
    public sealed class Manager : AppDomainManager
    {
        static int started;
        public override void InitializeNewDomain(AppDomainSetup appDomainInfo)
        {
            base.InitializeNewDomain(appDomainInfo);
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            try { if (Startup.HandOffToRunning()) Environment.Exit(0); } catch { }
            try { Import.Run(); } catch (Exception e) { View.Log("지난 판 설정: " + e); }
            try { Profile.Start(); } catch { }
            try { View.Boot(); } catch (Exception e) { View.Log("Boot: " + e); }
            try
            {
                string plus = Path.Combine(View.AppDir, "KanKanPlus.dll");
                if (File.Exists(plus))
                {
                    var t = Assembly.LoadFrom(plus).GetType("KanKanPlus.Manager");
                    if (t != null) ((AppDomainManager)Activator.CreateInstance(t)).InitializeNewDomain(appDomainInfo);
                }
            }
            catch (Exception e) { View.Log("Plus: " + e); }
        }
    }

    static class View
    {
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        public static Assembly KK;
        public static Form Main;
        public const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static string DataDir { get { return Path.Combine(AppDir, "data"); } }

        public static void Boot()
        {
            AppDomain.CurrentDomain.AssemblyLoad += (s, e) => Found(e.LoadedAssembly);
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) Found(a);
            // 한글 미리보기용 rhwp 를 미리 풀어 둔다(처음 한글을 고르기 전에 끝나도록 따로 쓰레드에서)
            new Thread(() => { try { RhwpEmbed.Prepare(); } catch (Exception e) { Log("rhwp: " + e.Message); } }) { IsBackground = true, Name = "KanKanView.rhwp" }.Start();
            Startup.ShowSplash();
            var th = new Thread(WaitForMain) { IsBackground = true, Name = "KanKanView" };
            th.Start();
        }

        static void Found(Assembly a)
        {
            if (KK != null) return;
            try { if (a.GetType("KanKan.MainForm", false) != null) { KK = a; try { Skins.Extend(a); } catch (Exception e) { Log("스킨: " + e); } Startup.Prewarm(a); } } catch { }
        }

        static void WaitForMain()
        {
            for (int i = 0; i < 1200 && Main == null; i++)
            {
                Thread.Sleep(100);
                if (KK == null) continue;
                try
                {
                    var t = KK.GetType("KanKan.MainForm");
                    foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
                        if (t.IsInstanceOfType(f) && f.IsHandleCreated) { Main = f; break; }
                }
                catch { }
            }
            Startup.MainShown();
            if (Main == null) return;
            // 칸칸·Plus 가 자리 잡을 시간을 조금 준다
            Thread.Sleep(1500);
            try { Main.BeginInvoke(new Action(Install)); } catch (Exception e) { Log("Install: " + e); }
        }

        static void Install()
        {
            Prefs.Load();
            if (Environment.GetEnvironmentVariable("KANKAN_VIEW_OFF") == "1") { Log("시험: 기능 끔"); return; }
            // v1.18.1: 칸칸 v1.18.0 에 이미 들어간 기능(미리보기 위치·불러오는 중 카드·한글 쪽 그림·PDF 다시 그리기·화면 배치 등)은 뺐다.
            // 12/18 판에만 있던 것만 남김: rhwp 내장(RhwpEmbed), 원래 보기에서도 확대(Zoom), 다른 칸과 비교(CompareFix), 이름순 숫자 크기대로 기본 켬(NaturalDefault)
            Try("RhwpHook", RhwpEmbed.Hook);
            Try("Zoom", Zoom.Install);
            Try("CompareFix", CompareFix.Install);
            Try("NaturalDefault", NaturalDefault.Install);
            Try("HwpLoading", HwpLoading.Install);
            Try("PdfAuto", PdfAuto.Install);
            Try("XlsxStyle", XlsxStyle.Install);
            Try("Strips", Strips.Install);
            Try("Title", TitleFix);
            Try("BigWin", BigWin.Install);
            Try("Settings", Settings.Install);
            Try("Skins", Skins.Install);
            Try("NavSkip", NavSkip.Install);
            Try("Dress", Dress.Install);
            Try("NavBtns", NavBtns.Install);
            Try("NewFiles", NewFiles.Install);
            Try("TabAlert", TabAlert.Install);
            Try("TopBar", TopBar.Install);
            Try("MoreTop", MoreTop.Install);
            Try("CopyNote", CopyNote.Install);
            Try("NetIndex", NetIndex.Install);
            Try("RecentPop", RecentPop.Install);
            Try("Import", Import.Installed);
            Log("설치됨 (v1.24.0)");
            Try("Shot", Shot.Run);
        }

        // 창 제목의 판 이름을 v1.24.0 으로 (칸칸 본체 KanKan.exe 는 v1.19.0 그대로라 제목만 맞춤)
        static void TitleFix()
        {
            EventHandler fix = (s, e) =>
            {
                string t = Main.Text ?? "";
                var m = System.Text.RegularExpressions.Regex.Match(t, @"v1\.19\.0 \("); if (m.Success) Main.Text = t.Replace(m.Value, "v1.24.0 (");
            };
            Main.TextChanged += fix;
            fix(null, EventArgs.Empty);
        }

        public static void Try(string what, Action a)
        {
            try { a(); } catch (Exception e) { Log(what + ": " + e); }
        }

        public static object Get(object target, string name)
        {
            var t = target as Type ?? target.GetType();
            object inst = target is Type ? null : target;
            for (var c = t; c != null; c = c.BaseType)
            {
                var f = c.GetField(name, All | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(inst);
                var p = c.GetProperty(name, All | BindingFlags.DeclaredOnly);
                if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(inst, null);
            }
            throw new MissingMemberException(t.Name, name);
        }

        public static void Set(object target, string name, object value)
        {
            for (var c = target.GetType(); c != null; c = c.BaseType)
            {
                var f = c.GetField(name, All | BindingFlags.DeclaredOnly);
                if (f != null) { f.SetValue(target, value); return; }
            }
            throw new MissingMemberException(target.GetType().Name, name);
        }

        public static object Call(object target, string name, params object[] args)
        {
            var t = target as Type ?? target.GetType();
            object inst = target is Type ? null : target;
            for (var c = t; c != null; c = c.BaseType)
                foreach (var m in c.GetMethods(All | BindingFlags.DeclaredOnly))
                    if (m.Name == name && m.GetParameters().Length == args.Length) return m.Invoke(inst, args);
            throw new MissingMethodException(t.Name, name);
        }

        static readonly object logLock = new object();
        public static void Log(string s)
        {
            try
            {
                lock (logLock)
                    File.AppendAllText(Path.Combine(DataDir, "kankanview.log"), DateTime.Now.ToString("MM-dd HH:mm:ss ") + s + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    // data\kankanview.txt  (key=value)
    static class Prefs
    {
        static readonly Dictionary<string, string> values = new Dictionary<string, string>();
        static string FilePath { get { return Path.Combine(View.DataDir, "kankanview.txt"); } }
        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) values[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
            }
            catch { }
        }
        public static string Get(string key, string fallback)
        {
            string v; return values.TryGetValue(key, out v) ? v : fallback;
        }
        public static bool On(string key) { return Get(key, "1") != "0"; }
        public static void Put(string key, string value)
        {
            values[key] = value;
            try
            {
                Directory.CreateDirectory(View.DataDir);
                File.WriteAllLines(FilePath, values.Select(p => p.Key + "=" + p.Value).ToArray(), Encoding.UTF8);
            }
            catch (Exception e) { View.Log("Prefs: " + e.Message); }
        }
    }
}


