// KanKanView v1.35.2 (켠 직후·폴더 열 때 멈칫 줄이기 Light) / v1.35.1 (이름 바꾸기 계획 RenameMore) / v1.35.0 (엑셀 시트 골라 보기 SheetTabs) / v1.34.5 (옆 폴더 단추 설명) / v1.34.4 (옆 폴더 단추 Neighbor.Side) / v1.34.3 (한꺼번에 PDF로 창 다듬기 BatchPdf·켜는 시간 Fast) / v1.34.2 (켤 때 멈춤 줄임 Live·Deep) / v1.34.1 (서식 사본 이름의 kV 숫자 FormCopy) / v1.34.0 (같은 이름 구별하기 SameName) / v1.33.0 (똑같은 파일 찾기 Twins) / v1.32.0 (칸 머리 [기능] PaneTools·숨은 탭 목록 오른쪽 클릭·열 너비 자동) / v1.31.0 (옆 폴더로 넘기기 Neighbor·서식은 사본으로 FormCopy·속까지 펼쳐 보기 Deep·서류표 DocTable) / v1.30.0 (한꺼번에 PDF로 BatchPdf) / v1.29.0 (윗줄 [화면 ▾] 단추 하나 Screen·아래 단추 줄 SmartBar·이전 판 접기 Fold·속 제목으로 이름 짓기 TitleName) / v1.28.0 (많은 파일 빨리 열기 Bulk·테마 되묻기 ThemeAsk) / v1.27.0 (이름 바꾸기에 사업명 붙이기·한글식 찾아 바꾸기 RenameMore) / v1.26.3 (정렬 점검·날짜순 윈도우처럼 SortFix·되돌리기 빠진 것 UndoFix·엑셀 숫자 모양 NumFmt·나머지 불편 Rest·많은 목록 천천히 채우기 Dress) / v1.26.2 (설정 저장 안전하게 SafeFile·SafeSave) / v1.26.1 (압축 덮어쓰기 안전하게 SafeUnzip) / v1.26.0 (아쉬운 점 10가지: 되돌리기 UndoMore·보던 자리와 경로 붙여넣기 Place·긴 이름과 미리보기 폭 Names·끌어 놓기와 탭 지키기 DropIn·큰 사진 Photo·엑셀 60줄씩 Blocks·바뀐 내용 Notes) / v1.25.0 (켜는 시간·버벅임 줄이기 Fast) / v1.24.0 (더보기 자주 쓰는 기능·윗줄 순서 MoreTop·공유폴더 색인 자리 NetIndex·복사 실패 문구 CopyNote·최근 검색어 목록 RecentPop) / v1.23.0 (뒤로·앞으로 없어진 폴더 건너뛰기 NavSkip·새 파일·수정 알림 NewFiles·TabAlert·뒤로 묶음 단추 NavBtns·옛날식 부품 모양 Dress) / v1.22.0 (새 스킨 13개 Skins·지난 판 설정 가져오기 Import·폴더 열기 연결 FolderLink) / v1.21.0 (엑셀 제목 줄 고정 Freeze·보던 쪽만 뽑기 PageOut·쪽 표시 Marks·설정 묶음 Settings) / v1.20.0 (파일 속 글자로 찾기 PdfText·사진 회전/체크무늬/휠 쪽 넘기기 PicTools·창으로 보기 고정/두 쪽/전체 화면/비교 BigWin·Diff) / v1.19.1 (미리보기 도구 모음 Strip·그림 유지 글 찾기 PicFind·창으로 보기 BigWin 추가) / v1.18.6 (PDF 자동 다시 그리기·큰 [다시 시도]·엑셀 셀 서식 추가): 칸칸 v1.18.0 추가 모듈 (rhwp 내장·원래 보기 확대·다른 칸과 비교·이름순 숫자 항상 켬·한글 불러오는 중 카드)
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

[assembly: AssemblyFileVersion(KanKanView.Notes.Number + ".0")]

namespace KanKanView
{
    public sealed class Manager : AppDomainManager
    {
        static int started;
        public override void InitializeNewDomain(AppDomainSetup appDomainInfo)
        {
            base.InitializeNewDomain(appDomainInfo);
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            Lap.At("모듈"); try { if (Startup.HandOffToRunning()) Environment.Exit(0); } catch { }
            try { Warm.Start(); } catch { }
            try { ThemeAsk.Start(); } catch { }
            try { SafeSave.Recover(); } catch (Exception e) { View.Log("되살리기: " + e.Message); }
            try { Import.Run(); } catch (Exception e) { View.Log("지난 판 설정: " + e); }
            try { Profile.Start(); } catch { }
            try { View.Boot(); } catch (Exception e) { View.Log("Boot: " + e); }
            Lap.At("준비"); try
            {
                string plus = Path.Combine(View.AppDir, "KanKanPlus.dll");
                if (File.Exists(plus))
                {
                    var t = Assembly.LoadFrom(plus).GetType("KanKanPlus.Manager"); SafeSave.Share(Assembly.LoadFrom(plus));
                    if (t != null) ((AppDomainManager)Activator.CreateInstance(t)).InitializeNewDomain(appDomainInfo);
                }
            }
            catch (Exception e) { View.Log("Plus: " + e); }
            Lap.At("덧붙임");
        }
    }

    static partial class View
    {
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        public static Assembly KK;
        public static Form Main;
        public const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static string DataDir { get { return Path.Combine(AppDir, "data"); } }

        public static void Boot()
        {
            AppDomain.CurrentDomain.AssemblyLoad += (s, e) => { Found(e.LoadedAssembly); if (e.LoadedAssembly.GetName().Name == "KanKanEdge") Try("공유폴더 목록 늦게", () => LateIndex.Hook(e.LoadedAssembly)); }; Bench();
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) Found(a);
            // 한글 미리보기용 rhwp 를 미리 풀어 둔다(처음 한글을 고르기 전에 끝나도록 따로 쓰레드에서)
            new Thread(() => { try { RhwpEmbed.Prepare(); } catch (Exception e) { Log("rhwp: " + e.Message); } }) { IsBackground = true, Name = "KanKanView.rhwp" }.Start();
            Startup.ShowSplash();
            var th = new Thread(WaitForMain) { IsBackground = true, Name = "KanKanView" };
            th.Start();
        }

        static partial void Bench();      // 시험 판에만 있음(Bench.cs)
        static void Found(Assembly a)
        {
            if (KK != null) return;
            try { if (a.GetType("KanKan.MainForm", false) != null) { KK = a; Lap.At("본체읽음"); Try("SafeSave", () => SafeSave.Hook(a)); try { Skins.Extend(a); } catch (Exception e) { Log("스킨: " + e); } bool fast = Startup.ReadPref("fast") != "0", ready = false; if (fast) { Try("그림 미리", () => Pics.Hook(a)); Try("그림 늦게", () => LateIcon.Hook(a)); try { ready = Fonts.Hook(a); } catch (Exception e) { Log("Fonts: " + e.Message); } try { KanKanView.Boot.Start(); } catch (Exception e) { Log("Boot: " + e.Message); } } if (!ready) Startup.Prewarm(a); if (fast) Fonts.CheckLater(); } } catch { }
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
            Try("SafeSave", SafeSave.Shown);
            if (Main == null || Startup.ReadPref("fast") == "0") Startup.MainShown();
            if (Main == null) return;
            Try("SafeUnzip", SafeUnzip.Install);      // 창이 뜨자마자(아래 기다림보다 먼저)
            // 칸칸·Plus 가 자리 잡을 시간을 조금 준다
            Thread.Sleep(Startup.ReadPref("fast") != "0" ? 4000 : 1500);
            try { if (!installed) Main.BeginInvoke(new Action(() => { InstallOnce(); KanKanView.Boot.Release(); })); } catch (Exception e) { Log("Install: " + e); }
        }

        static volatile bool installed;
        public static void InstallOnce() { if (installed) return; installed = Installing = true; try { Install(); } finally { Installing = false; } }
        public static bool Installing;      // 켤 때 한꺼번에 붙이는 중(화면 쓰레드만 봄)
        static void Install()
        {
            Prefs.Load(); SafeSave.Open();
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
            Try("ScreenMenu", ScreenMenu.Install);
            Try("CopyNote", CopyNote.Install);
            Try("NetIndex", NetIndex.Install);
            Try("RecentPop", RecentPop.Install);
            Try("Bulk", Bulk.Install); Try("Sizer", Sizer.Install); Try("ThemeAsk", ThemeAsk.Watch); Try("Bye", Bye.Install); Try("매끄럽게", Smooth.Install);
            Try("Import", Import.Installed);
            Try("UndoMore", UndoMore.Install); Try("Rest", Rest.Install);
            Try("Place", Place.Install);
            Try("PathPaste", PathPaste.Install);
            Try("Names", Names.Install); Try("Fold", Fold.Install); Try("TitleName", TitleName.Install); Try("BatchPdf", BatchPdf.Install); Try("똑같은 파일", Twins.Install); Try("같은 이름", SameName.Install);
            Try("DockFit", DockFit.Install); Try("안내 창 앞으로", OpTop.Install); Try("고른 탭 닫기", PickClose.Install);
            Try("DropIn", DropIn.Install);
            Try("Photo", Photo.Install);
            Try("Neighbor", Neighbor.Install);
            Try("FormCopy", FormCopy.Install);
            Try("DocTable", DocTable.Install);
            Try("Deep", Deep.Install);
            Try("Notes", Notes.Install);
            Try("Live", Live.Install);      // 위 기능들이 먼저 귀를 대고 있어야 함
            Try("Keep", Keep.Install);
            Log("설치됨 (v" + Notes.Number + ")");
            Try("Shot", Shot.Run);
        }

        // 창 제목의 판 이름을 이 판으로 (칸칸 본체 KanKan.exe 는 v1.19.0 그대로라 제목만 맞춤)
        static void TitleFix()
        {
            EventHandler fix = (s, e) =>
            {
                string t = Main.Text ?? "";
                var m = System.Text.RegularExpressions.Regex.Match(t, @"v1\.19\.0 \([\d-]+\)"); if (m.Success) Main.Text = t.Replace(m.Value, Notes.Label);
            };
            Main.TextChanged += fix;
            fix(null, EventArgs.Empty);
        }

        public static readonly List<string> Took = new List<string>();
        public static void Try(string what, Action a)
        {
            if (Environment.GetEnvironmentVariable("KANKAN_VIEW_TEST") == "1") { var w = System.Diagnostics.Stopwatch.StartNew(); try { a(); } catch (Exception e) { Log(what + ": " + e); } if (w.ElapsedMilliseconds > 2) Took.Add(what + " " + w.ElapsedMilliseconds); return; }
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
        static readonly Dictionary<string, string> values = new Dictionary<string, string>(), changed = new Dictionary<string, string>();
        static readonly object gate = new object(); static bool loaded, retrying;
        static string FilePath { get { return Path.Combine(View.DataDir, "kankanview.txt"); } }
        public static void Load() { lock (gate) if (!Read(1500)) View.Log("보기 설정이 잠겨 있어 아직 못 읽음(풀릴 때까지 덮어쓰지 않음)"); }
        // 파일에 적힌 것을 읽고, 그 사이 바꾼 것(changed)만 위에 얹는다
        static bool Read(int wait)
        {
            try
            {
                foreach (var line in SafeFile.Lines(SafeFile.Read(FilePath, wait)))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) values[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
                foreach (var p in changed) values[p.Key] = p.Value;
                return loaded = true;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return false; }
        }
        public static string Get(string key, string fallback)
        {
            lock (gate) { string v; return values.TryGetValue(key, out v) ? v : fallback; }
        }
        public static bool Usual(string key) { return key != "colauto"; }      // 처음 값. 열 너비 자동만 꺼 둔다(처음 한 칸으로 바꿀 때 더 그림) · 저장해 둔 값이 있으면 그것이 먼저
        public static bool On(string key) { return Get(key, Usual(key) ? "1" : "0") != "0"; }
        public static void Put(string key, string value)
        {
            lock (gate)
            {
                values[key] = value; if (!loaded) changed[key] = value;
                try { if (Save()) return; } catch (Exception e) { View.Log("Prefs: " + e.Message); return; }
                if (retrying) return; retrying = true;
            }
            new Thread(() => { while (true) { Thread.Sleep(1000); lock (gate) try { if (Save()) { retrying = false; return; } } catch (Exception e) { View.Log("Prefs: " + e.Message); retrying = false; return; } } }) { IsBackground = true, Name = "KanKanView.prefs" }.Start();
        }
        static bool Save()
        {
            if (!loaded && !Read(0)) return false;      // 못 읽은 채로는 적지 않는다(나머지 설정이 지워지던 것)
            Directory.CreateDirectory(View.DataDir); changed.Clear();
            SafeFile.Write(FilePath, SafeFile.Bytes(values.Select(p => p.Key + "=" + p.Value), true)); return true;
        }
    }
}
