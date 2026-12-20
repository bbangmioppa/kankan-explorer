// 시험 전용(v1.5.0): 파일 찾기 고정 폴더·제외 폴더·저장/취소·색인 자리 옮기기. 숨은 창만 쓰고 진짜 마우스·키보드는 안 씀.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        private static void SearchPlacesTest()
        {
            var inner = BindingFlags.Instance | BindingFlags.NonPublic;
            string tree = Path.Combine(work, "places_tree");
            string keep = Path.Combine(tree, "업무"), skip = Path.Combine(tree, "백업"), deep = Path.Combine(keep, "옛자료");
            foreach (string d in new[] { keep, skip, deep }) Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(keep, "보고서_찾기.txt"), "x");
            File.WriteAllText(Path.Combine(skip, "보고서_찾기_백업.txt"), "x");
            File.WriteAllText(Path.Combine(deep, "보고서_찾기_옛날.txt"), "x");
            string settings = Path.Combine(Store.Dir, SearchPlaces.FileName);
            if (File.Exists(settings)) File.Delete(settings);
            SearchPlaces.Load();
            Check("처음엔 고정·제외 없음", SearchPlaces.Fixed == null && SearchPlaces.Excluded.Length == 0, "");

            // 1) 경로 비교
            Check("제외: 폴더 자신", SearchPlaces.IsUnder(skip, new[] { skip }), "");
            Check("제외: 아래 파일", SearchPlaces.IsUnder(Path.Combine(skip, "a.txt"), new[] { skip }), "");
            Check("제외: 이름만 비슷한 옆 폴더는 아님", !SearchPlaces.IsUnder(skip + "2\\a.txt", new[] { skip }), "");
            Check("제외: 대소문자 상관없음", SearchPlaces.IsUnder(skip.ToUpperInvariant() + "\\A.TXT", new[] { skip }), "");

            // 2) 설정 창: 취소하면 안 바뀌고, 저장하면 바뀌고, 다시 읽어도 그대로
            using (var dialog = new SearchPlacesDialog(new System.Drawing.Font("맑은 고딕", 9.5f), keep) { Quiet = true })
            {
                Offscreen(dialog, 640, 560); dialog.Show(); Pump(300);
                dialog.UseNowButton.PerformClick();
                dialog.AddExcluded(skip);
                Pump(100);
                Check("창: 바꾸면 '바뀜' 표시", dialog.Dirty && dialog.FixedValue == keep && dialog.ExcludeList.Items.Count == 1, "");
                Check("창: 저장 전에는 실제 값 그대로", SearchPlaces.Fixed == null && SearchPlaces.Excluded.Length == 0 && !File.Exists(settings), "");
                Shot(dialog, "places_dialog");
                dialog.CancelButton_.PerformClick(); Pump(200);
                Check("창: [취소] 뒤 값 그대로", SearchPlaces.Fixed == null && SearchPlaces.Excluded.Length == 0 && !File.Exists(settings), "");
            }
            using (var dialog = new SearchPlacesDialog(new System.Drawing.Font("맑은 고딕", 9.5f), keep) { Quiet = true })
            {
                Offscreen(dialog, 640, 560); dialog.Show(); Pump(300);
                Check("창: 취소한 것은 다시 열어도 없음", dialog.FixedValue == null && dialog.ExcludeList.Items.Count == 0, "");
                dialog.SetFixed(keep);
                dialog.AddExcluded(skip);
                dialog.AddExcluded(deep);
                dialog.ExcludeList.SelectedIndex = 1;
                dialog.RemoveSelected();
                dialog.AddExcluded(skip);   // 같은 것 두 번은 한 줄
                Check("창: 빼기·겹침 막기", dialog.ExcludeList.Items.Count == 1, dialog.ExcludeList.Items.Count.ToString());
                dialog.SaveButton.PerformClick(); Pump(200);
                Check("창: [저장] 뒤 닫힘", dialog.DialogResult == DialogResult.OK, dialog.DialogResult.ToString());
            }
            Check("저장: 값 바뀜", keep.Equals(SearchPlaces.Fixed) && SearchPlaces.Excluded.Length == 1 && SearchPlaces.Excluded[0] == skip, "");
            SearchPlaces.Load();   // 다시 켠 것처럼
            Check("저장: 다시 읽어도 그대로(다음 실행 유지)", keep.Equals(SearchPlaces.Fixed) && SearchPlaces.Excluded.Length == 1 && SearchPlaces.Excluded[0] == skip, File.ReadAllText(settings));

            // 3) 폴더 안 찾기에서 제외 폴더 건너뛰기
            var scan = new FolderScan(tree);
            WaitFor(() => scan.Done, 20000);
            string[] seen = scan.Snapshot.Select(e => e.Path).ToArray();
            Check("폴더 훑기: 제외 폴더 아래 파일 없음", !seen.Any(p => p.StartsWith(skip, StringComparison.OrdinalIgnoreCase)), String.Join(" | ", seen));
            Check("폴더 훑기: 다른 파일은 그대로", seen.Contains(Path.Combine(keep, "보고서_찾기.txt")) && seen.Contains(Path.Combine(deep, "보고서_찾기_옛날.txt")), "");

            // 4) 문서 안 글자 찾기도 건너뜀
            File.WriteAllText(Path.Combine(skip, "내용.txt"), "특별한낱말");
            File.WriteAllText(Path.Combine(keep, "내용.txt"), "특별한낱말");
            var content = new ContentSearch(tree, "특별한낱말", null);
            content.Start();
            WaitFor(() => content.Done, 20000);
            var hits = content.Hits.Select(h => h.Path).ToArray();
            Check("문서 안 찾기: 제외 폴더 건너뜀", hits.Length == 1 && hits[0] == Path.Combine(keep, "내용.txt"), String.Join(" | ", hits));

            // 5) 색인 자리: OneDrive 안이면 LocalAppData 로, 밖이면 그대로
            string fakeOne = Path.Combine(work, "OneDriveFake"), fakeLocal = Path.Combine(work, "LocalFake");
            string moved = SearchPlaces.MovedIndexPath(Path.Combine(fakeOne, @"Desktop\칸칸탐색기\data"), new[] { fakeOne }, fakeLocal);
            Check("색인 자리: OneDrive 안이면 LocalAppData 아래", moved != null && moved.StartsWith(Path.Combine(fakeLocal, "KanKanExplorer") + "\\", StringComparison.OrdinalIgnoreCase) && moved.EndsWith(SearchPlaces.IndexName), moved);
            Check("색인 자리: OneDrive 밖이면 그대로(data)", SearchPlaces.MovedIndexPath(Path.Combine(work, "data2"), new[] { fakeOne }, fakeLocal) == null, "");
            Check("색인 자리: OneDrive 정보가 없으면 그대로", SearchPlaces.MovedIndexPath(Path.Combine(fakeOne, "data"), new string[0], fakeLocal) == null, "");
            Check("색인 자리: 같은 data 면 같은 자리", moved == SearchPlaces.MovedIndexPath(Path.Combine(fakeOne, @"Desktop\칸칸탐색기\data"), new[] { fakeOne }, fakeLocal), "");

            // 6) 옛 색인을 새 자리에서 처음 읽어도 결과 같음 · 옛 파일 안 지움
            string oldIndex = Path.Combine(work, "old-index.bin"), newIndex = Path.Combine(fakeLocal, "new-index.bin");
            string[] first;
            using (var a = new PcFileIndex(oldIndex, new[] { tree }))
            {
                WaitFor(() => !a.Indexing && File.Exists(oldIndex), 60000);
                first = a.Snapshot.Select(e => e.Path).OrderBy(p => p).ToArray();
            }
            Pump(500);
            long oldSize = File.Exists(oldIndex) ? new FileInfo(oldIndex).Length : -1;
            Directory.CreateDirectory(fakeLocal);
            using (var b = new PcFileIndex(newIndex, new[] { tree }, oldIndex))
            {
                WaitFor(() => b.Snapshot.Length > 0, 20000);
                string[] second = b.Snapshot.Select(e => e.Path).OrderBy(p => p).ToArray();
                Check("색인 옮김: 옛 색인을 읽어 결과 같음", first.Length > 0 && first.SequenceEqual(second), first.Length + " / " + second.Length);
                WaitFor(() => !b.Indexing && File.Exists(newIndex), 60000);
                Check("색인 옮김: 새 자리에 저장됨", File.Exists(newIndex), "");
            }
            Check("색인 옮김: 옛 파일은 그대로 남음", File.Exists(oldIndex) && new FileInfo(oldIndex).Length == oldSize, "");

            // 7) 검색 창: 열면 고정 폴더 · 이름 찾기에서 제외 폴더 빠짐 · PC 전체(색인)에서도 빠짐
            Session("layout=2", "welcome=0", "dashboard=0", "pane0=0\t" + work, "pane1=0\t" + work);
            using (var index = new PcFileIndex(Path.Combine(work, "index3.bin"), new[] { tree }))
            {
                WaitFor(() => !index.Indexing, 60000);
                var window = new SearchWindow(index, delegate { }, () => false, () => tree);
                Offscreen(window, 1000, 620); window.Show(); Pump(500);
                string nameFolder = (string)typeof(SearchWindow).GetField("nameFolder", inner).GetValue(window);
                Label label = (Label)typeof(SearchWindow).GetField("folderLabel", inner).GetValue(window);
                Check("검색 창: 열면 고정 폴더에서 찾음", keep.Equals(nameFolder), nameFolder);
                Check("검색 창: 폴더 줄에 '고정'·'제외 1곳'", label.Text.Contains("고정") && label.Text.Contains("제외 1곳"), label.Text);
                Check("검색 창: [고정·제외 폴더…] 단추 보임", window.PlacesButton.Visible && window.PlacesButton.Parent != null, "");
                var query = (TextBox)typeof(SearchWindow).GetField("query", inner).GetValue(window);
                Func<string[]> shown = () =>
                {
                    var list = (System.Collections.Generic.List<SearchEntry>)typeof(SearchWindow).GetField("results", inner).GetValue(window);
                    return list.Select(e => e.Path).ToArray();
                };
                query.Text = "보고서_찾기";
                WaitFor(() => shown().Length >= 2, 15000); Pump(500);
                Check("검색 창(고정 폴더): 고정 폴더 안 결과", shown().Length == 2 && shown().All(p => p.StartsWith(keep)), String.Join(" | ", shown()));
                Shot(window, "places_search_fixed");
                window.SetNameFolder(null);   // PC 전체(색인)
                query.Text = ""; query.Text = "보고서_찾기";
                WaitFor(() => shown().Length >= 2, 15000); Pump(500);
                Check("검색 창(PC 전체 색인): 제외 폴더 결과 빠짐", shown().Length == 2 && !shown().Any(p => p.StartsWith(skip)), String.Join(" | ", shown()));
                // 제외를 풀면 다시 나옴(설정 저장 → 바로 적용)
                SearchPlaces.Save(keep, new string[0]);
                window.ApplyPlaces(keep);
                query.Text = ""; query.Text = "보고서_찾기";
                WaitFor(() => shown().Length >= 3, 15000); Pump(300);
                Check("검색 창: 제외를 풀고 저장하면 다시 나옴", shown().Length == 3, String.Join(" | ", shown()));
                window.Close();
            }

            // 7-2) 최근 검색어 기억(12/18): 저장·중복·15개 제한·창 목록
            string recentFile = Path.Combine(Store.Dir, RecentSearch.FileName);
            if (File.Exists(recentFile)) File.Delete(recentFile);
            Check("최근 검색어: 처음엔 비어 있음", RecentSearch.Load().Length == 0, "");
            RecentSearch.Add("보고서"); RecentSearch.Add("계약서"); RecentSearch.Add(" 보고서 "); RecentSearch.Add("가"); RecentSearch.Add("두 줄\n말");
            string[] recent = RecentSearch.Load();
            Check("최근 검색어: 같은 말은 한 줄·최근 것이 앞·한 글자와 여러 줄은 안 담음", recent.Length == 2 && recent[0] == "보고서" && recent[1] == "계약서", String.Join("|", recent));
            for (int i = 0; i < 20; i++) RecentSearch.Add("말" + i);
            recent = RecentSearch.Load();
            Check("최근 검색어: 15개까지만", recent.Length == RecentSearch.Max && recent[0] == "말19", recent.Length + " " + recent[0]);
            Check("최근 검색어: 파일은 data 안에만", File.Exists(recentFile) && Path.GetDirectoryName(recentFile) == Store.Dir, recentFile);
            using (var index = new PcFileIndex(Path.Combine(work, "index5.bin"), new[] { tree }))
            {
                var window = new SearchWindow(index, delegate { }, () => false, () => tree);
                Offscreen(window, 1000, 620); window.Show(); Pump(400);
                var query = (TextBox)typeof(SearchWindow).GetField("query", inner).GetValue(window);
                Check("검색창: 열면 최근 검색어 목록이 입력칸에 붙음", query.AutoCompleteMode == AutoCompleteMode.Suggest && query.AutoCompleteSource == AutoCompleteSource.CustomSource &&
                      query.AutoCompleteCustomSource.Contains("말19"), query.AutoCompleteMode.ToString());
                query.Text = "새로찾은말";
                window.RememberQuery(); Pump(100);
                Check("검색창: 친 말이 기억 목록 맨 앞에 들어감", RecentSearch.Load()[0] == "새로찾은말" && query.AutoCompleteCustomSource.Contains("새로찾은말"), "");
                window.Close();
            }
            using (var index = new PcFileIndex(Path.Combine(work, "index6.bin"), new[] { tree }))
            {
                var window = new SearchWindow(index, delegate { }, () => false, () => tree);
                Offscreen(window, 1000, 620); window.Show(); Pump(400);
                var query = (TextBox)typeof(SearchWindow).GetField("query", inner).GetValue(window);
                Check("검색창: 다시 열어도 이전 검색어가 목록에 있음", query.AutoCompleteCustomSource.Contains("새로찾은말"), "");
                Shot(window, "recent_search");
                window.Close();
            }

            // 8) 고정 폴더가 없어졌으면 PC 전체 + 알림(멈추지 않음)
            SearchPlaces.Save(Path.Combine(work, "없는폴더"), new string[0]);
            using (var index = new PcFileIndex(Path.Combine(work, "index4.bin"), new[] { tree }))
            {
                var window = new SearchWindow(index, delegate { }, () => false, () => tree);
                Offscreen(window, 1000, 620); window.Show(); Pump(400);
                string nameFolder = (string)typeof(SearchWindow).GetField("nameFolder", inner).GetValue(window);
                Label status = (Label)typeof(SearchWindow).GetField("status", inner).GetValue(window);
                Check("없어진 고정 폴더: PC 전체로 + 알림", nameFolder == null && status.Text.Contains("고정 폴더를 찾을 수 없어"), status.Text);
                window.Close();
            }
            SearchPlaces.Save(null, new string[0]);
            Check("도움말 표에 새 항목", HelpTable.All.Any(h => h.Name == "고정·제외 폴더…"), "");
        }
    }
}
