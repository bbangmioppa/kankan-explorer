using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.24.0 [더보기] 맨 위에 자주 쓰는 기능 3~5개. 원래 줄은 그대로 두고 열 때만 위에 덧붙였다가 닫히면 뺀다.
    // 세는 것: 윗줄·더보기·설정 메뉴에서 누른 횟수. 아래 목록에 있는 이름만 센다(지우기·휴지통·끝내기·불러오기·닫기는 일부러 없음).
    static class MoreTop
    {
        static readonly string[] Allow = {
            "사용법", "바탕화면", "다운로드", "내 PC", "즐겨찾기 추가", "다음 칸에 열기", "폴더 목록", "미리보기", "줄 구분", "메모장", "계산기", "스킨",
            "새 탭", "폴더 경로 복사", "선택 뒤집기", "PC 전체에서 파일 검색", "문서 안의 글자로 찾기", "오늘 바뀐 파일 모아보기", "이 폴더에서 이름 찾기", "목록 새로 고침",
            "두 칸 폴더 맞바꾸기", "두 폴더 비교", "화면 배치 바꾸기", "어두운 화면", "모양 설정", "지금 칸 테두리·탭 설정", "파일 확장자 표시", "즐겨찾기 정리",
            "다른 앱에서 연 파일 찾기", "깨진 바로가기 찾기", "인쇄 목록", "글꼴 크게 미리보기" };
        const int Least = 3, Few = 3, Many = 5;                    // 3번 넘게 쓴 기능이 3개는 있어야 보임
        static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        static readonly ConditionalWeakTable<ToolStripItem, object> heard = new ConditionalWeakTable<ToolStripItem, object>();
        static readonly List<ToolStripItem> mine = new List<ToolStripItem>();
        static ToolStripDropDownItem more; static string lastName; static DateTime lastAt;
        static string FilePath { get { return Path.Combine(Import.Home, "자주쓰는기능.txt"); } }

        public static void Install()
        {
            more = (ToolStripDropDownItem)View.Get(View.Main, "moreButton");
            try { if (File.Exists(FilePath)) foreach (var l in File.ReadAllLines(FilePath, Encoding.UTF8)) { int i = l.LastIndexOf('\t'), n; if (i > 0 && int.TryParse(l.Substring(i + 1), out n) && Allow.Contains(l.Substring(0, i))) counts[l.Substring(0, i)] = n; } } catch { }
            more.DropDownOpening += (s, e) => { try { Hear(); Show(); } catch (Exception ex) { View.Log("자주 쓰는 기능: " + ex); } };
            more.DropDownClosed += (s, e) => View.Main.BeginInvoke((Action)Clear);         // 누른 단추의 일이 끝난 뒤에
            var t = new Timer { Interval = 3000 }; t.Tick += (s, e) => { t.Dispose(); try { Hear(); } catch (Exception ex) { View.Log("자주 쓰는 기능: " + ex); } }; t.Start();
        }
        // "스킨 고르기… (설명)" → 목록에 있는 이름. 없으면 null
        static string Name(ToolStripItem i)
        {
            string t = (i.Text ?? "").Replace("&", ""); int cut = t.IndexOf(" ("); if (cut > 0) t = t.Substring(0, cut); t = t.TrimEnd('…', ' ');
            int slash = t.IndexOf(" / "); if (slash > 0) t = t.Substring(0, slash); return Allow.Contains(t) ? t : null;
        }
        static IEnumerable<ToolStripItem> Bar() { return more.Owner == null ? new ToolStripItem[0] : more.Owner.Items.Cast<ToolStripItem>(); }
        static IEnumerable<ToolStripItem> Tree(ToolStripItem i) { var d = i as ToolStripDropDownItem; if (d == null || !d.HasDropDownItems) { yield return i; yield break; } foreach (ToolStripItem c in d.DropDownItems) foreach (var x in Tree(c)) yield return x; }
        static IEnumerable<ToolStripItem> Every() { return Bar().SelectMany(Tree).Where(i => !mine.Contains(i) && !(i is ToolStripSeparator)); }
        static void Hear()
        {
            foreach (var i in Every().ToList()) { object x; string n = Name(i); if (n == null || heard.TryGetValue(i, out x)) continue; heard.Add(i, i); i.Click += (s, e) => Count(n); }
        }
        static void Count(string n)
        {
            if (n == lastName && (DateTime.UtcNow - lastAt).TotalMilliseconds < 400) return; lastName = n; lastAt = DateTime.UtcNow;       // 더보기의 줄은 윗줄 단추를 대신 눌러서 두 번 들림
            int c; counts.TryGetValue(n, out c); counts[n] = c + 1;
            try { Directory.CreateDirectory(Import.Home); File.WriteAllLines(FilePath, counts.OrderByDescending(p => p.Value).Select(p => p.Key + "\t" + p.Value).ToArray(), Encoding.UTF8); } catch (Exception e) { View.Log("자주 쓰는 기능 저장: " + e.Message); }
        }
        static void Clear() { if (more.DropDown.Visible) return; foreach (var i in mine) { more.DropDownItems.Remove(i); i.Dispose(); } mine.Clear(); }
        static void Show()
        {
            foreach (var i in mine) { more.DropDownItems.Remove(i); i.Dispose(); } mine.Clear(); if (!Prefs.On("moretop")) return;
            var shown = new HashSet<string>(Bar().Where(i => i.Available && i.Placement == ToolStripItemPlacement.Main).Select(Name).Where(n => n != null));      // 윗줄에 이미 보이는 것은 뺌
            var all = Every().Where(i => i.Available || i.Owner == more.DropDown).ToList();
            var top = counts.Where(p => p.Value >= Least && !shown.Contains(p.Key)).OrderByDescending(p => p.Value).ThenBy(p => Array.IndexOf(Allow, p.Key)).Select(p => new { p.Key, Item = all.FirstOrDefault(i => Name(i) == p.Key) }).Where(p => p.Item != null).Take(Many).ToList();
            if (top.Count < Few) return;
            mine.Add(new ToolStripMenuItem("자주 쓰는 기능") { Enabled = false });
            foreach (var p in top) { var real = p.Item; mine.Add(new ToolStripMenuItem(p.Key, real.Image, (s, e) => real.PerformClick()) { ToolTipText = real.ToolTipText }); }
            mine.Add(new ToolStripSeparator()); for (int i = 0; i < mine.Count; i++) { mine[i].Font = more.DropDownItems[i].Font; mine[i].ForeColor = more.DropDownItems[mine.Count > i ? more.DropDownItems.Count - 1 : i].ForeColor; more.DropDownItems.Insert(i, mine[i]); }
        }
        public static void TestCount(string n, int times) { counts[n] = times; }
        public static void TestClick(string n) { mine.First(i => i.Text == n).PerformClick(); }
        public static string TestState() { return string.Join(", ", counts.OrderByDescending(p => p.Value).Select(p => p.Key + "=" + p.Value).ToArray()) + " | 위 줄: " + string.Join(", ", mine.Select(i => i.Text).ToArray()); }
    }

    // v1.24.0 윗줄: 창이 좁아도 [전체 검색]은 ▾ 로 안 들어가고 [스킨]·[설명서]가 먼저 들어간다. 단추가 붙는 순서가 켤 때마다 달라지던 것도 한 가지로 맞춘다.
    static class TopBar
    {
        public static void Install()
        {
            var search = (ToolStripItem)View.Get(View.Main, "searchButton"); int n = 0; var t = new Timer { Interval = 250 };
            t.Tick += (s, e) => { try { Fix(search); } catch (Exception ex) { View.Log("윗줄: " + ex); t.Stop(); } if (++n == 120) t.Interval = 3000; }; t.Start(); Fix(search);      // 다른 모듈이 단추를 늦게 붙임
        }
        static void Fix(ToolStripItem search)
        {
            var bar = search.Owner; if (bar == null) return; if (search.Overflow != ToolStripItemOverflow.Never) search.Overflow = ToolStripItemOverflow.Never;
            var tail = new[] { "설명서", "스킨" }.Select(x => bar.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == x && i.Alignment == ToolStripItemAlignment.Right)).Where(i => i != null).ToList();      // 오른쪽 단추는 뒤에 있을수록 왼쪽, ▾ 로는 뒤에 있는 것부터
            int at = bar.Items.Count - tail.Count; if (tail.Count == 0 || tail.Select((x, k) => bar.Items[at + k] == x).All(ok => ok)) return;
            bar.SuspendLayout(); foreach (var i in tail) bar.Items.Remove(i); foreach (var i in tail) bar.Items.Add(i); bar.ResumeLayout(true);
        }
    }
}