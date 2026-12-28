using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.3 정렬 점검에서 나온 것만: 메모 순서, 확장자 순서의 폴더, 아이콘 크기를 바꾼 뒤 자리, 검색 창(5,000개 넘을 때 · 크기 화살표)
    static class SortFix
    {
        public static void Install()
        {
            View.Try("날짜순", Compares); View.Try("정렬 단추", () => Put(Live.Kind("Pane"), "ChooseOrder", "Choose"));
            Live.RowsCame += r => View.Try("정렬 점검", () => Watch(r.Box, r.List));
            var seen = new HashSet<Form>(); var t = new Timer { Interval = 200 };
            t.Tick += (s, e) => { foreach (Form f in Application.OpenForms.Cast<Form>().Where(x => x.GetType().FullName == "KanKan.SearchWindow" && x.IsHandleCreated && seen.Add(x)).ToList()) { var w = f; w.Disposed += (a, b) => seen.Remove(w); View.Try("검색 정렬", () => WatchSearch(w)); } };
            t.Start();
        }

        // ── 줄 세우는 규칙: 본체와 같고 두 가지만 다르다 ──
        //  1) 수정한 날짜 '최근 것 먼저'(v1.26.3)와 이름 거꾸로(v1.27.0)면 폴더가 파일 아래(윈도우처럼)
        //  2) 확장자 순서에서 폴더는 이름 순서(칸에 빈칸으로 보이는 것과 같게. 전에는 '자료 v1.2' 폴더의 '.2'를 확장자로 쳤음)
        interface IRule { int Two(FileSystemInfo a, FileSystemInfo b, object metas, int col, bool desc); int Metas(object a, object b, int col, bool desc, StringComparer names); }
        sealed class Rule<M> : IRule where M : class
        {
            static Func<M, T> Get<T>(string n) { var p = Expression.Parameter(typeof(M), "x"); return Expression.Lambda<Func<M, T>>(Expression.Field(p, n), p).Compile(); }
            readonly Func<M, FileSystemInfo> item = Get<FileSystemInfo>("Item"); readonly Func<M, bool> dir = Get<bool>("IsDir"); readonly Func<M, DateTime> time = Get<DateTime>("WriteLocal"); readonly Func<M, string> kind = Get<string>("KindText"); readonly Func<M, long> size = Get<long>("Length");
            readonly Func<M, FileSystemInfo, DateTime> made = (Func<M, FileSystemInfo, DateTime>)Delegate.CreateDelegate(typeof(Func<M, FileSystemInfo, DateTime>), typeof(M).GetMethod("GetCreateLocal", View.All));
            readonly Func<string, string> memo = (Func<string, string>)Delegate.CreateDelegate(typeof(Func<string, string>), View.KK.GetType("KanKan.FileNotes").GetMethod("MemoOf", View.All)); readonly ConstructorInfo make = typeof(M).GetConstructor(View.All, null, new[] { typeof(FileSystemInfo) }, null);
            public int Two(FileSystemInfo a, FileSystemInfo b, object metas, int col, bool desc)
            {
                var d = (Dictionary<FileSystemInfo, M>)metas; M x = null, y = null; if (d != null) { d.TryGetValue(a, out x); d.TryGetValue(b, out y); }
                return Rank(x ?? (M)make.Invoke(new object[] { a }), y ?? (M)make.Invoke(new object[] { b }), col, desc, (StringComparer)Names());
            }
            public int Metas(object a, object b, int col, bool desc, StringComparer names) { return Rank((M)a, (M)b, col, desc, names); }
            int Rank(M a, M b, int col, bool desc, StringComparer names)
            {
                bool da = dir(a), db = dir(b); if (da != db) return da == (col <= 1 && desc) ? 1 : -1; int r = 0; FileSystemInfo x = item(a), y = item(b); var text = StringComparer.CurrentCultureIgnoreCase;
                switch (col)
                {
                    case 1: r = time(a).CompareTo(time(b)); break;
                    case 2: r = text.Compare(kind(a), kind(b)); break;
                    case 3: r = size(a).CompareTo(size(b)); break;
                    case 4: r = made(a, x).CompareTo(made(b, y)); break;
                    case 5: if (!da) r = text.Compare(x.Extension, y.Extension); break;
                    case 6: r = text.Compare(x.FullName, y.FullName); break;
                    case 7: r = text.Compare(memo(x.FullName), memo(y.FullName)); break;
                }
                if (r == 0) r = names.Compare(x.Name, y.Name); return desc ? -r : r;
            }
        }
        static IRule rule;
        // 본체 함수와 인자 모양이 똑같아야만 바꿔 끼운다(다르면 아무것도 안 바꿈). 첫 인자 self = 본체의 this
        static void Put(Type t, string theirs, string ours)
        {
            var a = t.GetMethods(View.All | BindingFlags.DeclaredOnly).Single(m => m.Name == theirs); var b = typeof(SortFix).GetMethod(ours, View.All); var pa = (a.IsStatic ? new Type[0] : new[] { typeof(object) }).Concat(a.GetParameters().Select(p => p.ParameterType)).ToArray(); var pb = b.GetParameters().Select(p => p.ParameterType).ToArray();
            if (a.ReturnType != b.ReturnType || pa.Length != pb.Length || !pa.Zip(pb, (x, y) => x == y || y == typeof(object) && !x.IsValueType || y == typeof(long) && x.Name == "ListOrder" && Marshal.SizeOf(x) == 8).All(v => v)) throw new Exception(theirs + " 모양이 달라요");
            SafeUnzip.Detour.Put(a, b);
        }
        internal static void Compares()
        {
            var rows = View.KK.GetType("KanKan.FileRows"); names = NamesOf(); rule = (IRule)Activator.CreateInstance(typeof(Rule<>).MakeGenericType(rows.GetNestedType("EntryMeta", View.All)), true); Put(rows, "CompareWith", "CompareWith"); Put(rows, "CompareMeta", "CompareMeta");
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int CompareWith(object self, FileSystemInfo a, FileSystemInfo b, object metas, int col, bool desc) { return rule.Two(a, b, metas, col, desc); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int CompareMeta(object a, object b, int col, bool desc, StringComparer names) { return rule.Metas(a, b, col, desc, names); }

        static object Order(int field, bool desc) { return Activator.CreateInstance(View.KK.GetType("KanKan.ListOrder"), View.All, null, new object[] { field, desc }, null); }
        // 정렬 단추의 메뉴(본체 Pane.ChooseOrder 와 같음) + 다른 기준에서 '수정한 날짜'로 바꾸면 최근 것부터. ListOrder(정수, 참거짓)는 8바이트라 long 으로 받는다
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Choose(object pane, long packed)
        {
            int field = (int)packed; bool desc = (packed >> 32 & 0xFF) != 0; var host = View.Get(pane, "Current"); if (host == null) return; string path = (string)View.Get(host, "ParsingName");
            if (field == 1 && (int)View.Get(View.Call(pane, "ShownOrder", path), "Field") != 1) desc = true;
            View.Call(pane, "RememberOrder", path, Order(field, desc)); View.Call(host, "SyncListSettings"); View.Call(View.Main, "SavePaneSettings");
        }

        // ── 파일 목록 ──

        internal static void Watch(Control rows, ListView list)
        {
            var type = rows.GetType(); var column = type.GetField("sortColumn", View.All);
            var compare = (Comparison<FileSystemInfo>)Delegate.CreateDelegate(typeof(Comparison<FileSystemInfo>), rows, type.GetMethod("Compare", View.All, null, new[] { typeof(FileSystemInfo), typeof(FileSystemInfo) }, null));
            Func<List<FileSystemInfo>> entries = () => (List<FileSystemInfo>)View.Get(rows, "entries");

            // 메모 순서로 보는 중에 메모를 적거나 지우면 그 자리에서 다시 줄을 세운다(본체는 다시 그리기만 함)
            var notes = View.KK.GetType("KanKan.FileNotes").GetEvent("Changed", View.All);
            Action changed = () =>
            {
                if (rows.IsDisposed || (int)column.GetValue(rows) != 7) return; var all = entries();
                for (int i = 1; i < all.Count; i++) if (compare(all[i - 1], all[i]) > 0) { all.Sort(compare); View.Call(rows, "RenderRows"); return; }
            };
            notes.GetAddMethod(true).Invoke(null, new object[] { changed }); rows.Disposed += (s, e) => notes.GetRemoveMethod(true).Invoke(null, new object[] { changed });

            // 날짜 제목을 처음 누르면 최근 것부터(윈도우처럼). 다시 누르면 본체대로 뒤집힌다
            var slot = typeof(ListView).GetField("onColumnClick", BindingFlags.NonPublic | BindingFlags.Instance); var theirs = slot == null ? null : (ColumnClickEventHandler)slot.GetValue(list); if (theirs == null) throw new Exception("제목 누르기 자리를 못 찾음");
            slot.SetValue(list, (ColumnClickEventHandler)((s, e) =>
            {
                var shown = (int[])View.Get(rows, "detailColumns"); if (e.Column >= shown.Length || shown[e.Column] != 1 || (int)column.GetValue(rows) == 1) { theirs(s, e); return; }
                var order = Order(1, true); View.Call(rows, "ApplyOrder", order); var pane = View.Get(View.Get(rows, "browser"), "OwnerPane"); if (pane != null) View.Call(pane, "RememberOrder", View.Get(rows, "currentFolder"), order);
            }));

            // 아이콘 크기만 바꾸면(보통↔큰↔아주 큰) 윈도우가 옛 자리를 기준으로 놓아 한 칸씩 건너뛰고 순서가 섞인다 → 지금 순서대로 다시 놓는다
            Func<int, int> wide = old => list.View != System.Windows.Forms.View.LargeIcon ? 0 : list.LargeImageList == null ? old : list.LargeImageList.ImageSize.Width; int size = wide(0); bool busy = false;
            list.Invalidated += (s, e) =>
            {
                if (busy) return; int now = wide(size); if (now == size) return; int was = size; size = now;
                if (was == 0 || now == 0 || !list.IsHandleCreated) return; busy = true;
                list.BeginInvoke((Action)(() => { try { if (!list.IsDisposed && list.View == System.Windows.Forms.View.LargeIcon) View.Try("아이콘 자리", () => Lay(list)); } finally { busy = false; } }));
            };
        }
        static Func<StringComparer> names; static object Names() { return names(); }
        static Func<StringComparer> NamesOf() { var m = View.KK.GetType("KanKan.Merge10"); var p = m.GetProperty("Names", View.All); return Expression.Lambda<Func<StringComparer>>(Expression.Convert(p != null ? Expression.Property(null, p) : Expression.Field(null, m.GetField("Names", View.All)), typeof(StringComparer))).Compile(); }

        sealed class Keep : IComparer { public readonly Dictionary<object, int> At = new Dictionary<object, int>(); public int Compare(object a, object b) { return At[a].CompareTo(At[b]); } }
        static void Lay(ListView list)
        {
            var keep = new Keep(); int i = 0; foreach (ListViewItem x in list.Items) keep.At[x] = i++; if (i == 0) return; var see = list.SelectedItems.Count > 0 ? list.SelectedItems[0] : null;
            list.BeginUpdate(); try { list.ListViewItemSorter = keep; list.ListViewItemSorter = null; } finally { list.EndUpdate(); } if (see != null) see.EnsureVisible();
        }

        // ── PC 전체 검색 창 ──
        internal static void WatchSearch(Form f)
        {
            var type = f.GetType(); var box = (ComboBox)View.Get(f, "sortBox"); var grid = (DataGridView)View.Get(f, "grid"); int limit = (int)type.GetField("ResultLimit", View.All).GetValue(null);
            // 보여 줄 수 있는 수보다 많이 찾았으면, 고른 순서로 앞에 올 것을 골라 오게 다시 찾는다
            box.SelectedIndexChanged += (s, e) => View.Try("검색 다시 고르기", () =>
            {
                if ((bool)View.Get(f, "ContentMode") || (int)View.Get(f, "total") <= limit && !(bool)View.Get(f, "searching")) return;
                type.GetField("request", View.All).SetValue(f, (int)View.Get(f, "request") + 1); type.GetField("searching", View.All).SetValue(f, false); type.GetField("searched", View.All).SetValue(f, null); View.Call(f, "RefreshSearch");
            });
            // 크기 제목의 화살표만 거꾸로였다: 큰 것 먼저 = ▼ (파일 목록·날짜 제목과 같게)
            Action arrow = () =>
            {
                if (grid.Columns.Count < 3) return; string h = grid.Columns[2].HeaderText, bare = h.TrimEnd('▲', '▼', ' '); int m = box.SelectedIndex; string want = bare + (m == 5 ? " ▼" : m == 6 ? " ▲" : "");
                if (h != want) grid.Columns[2].HeaderText = want;
            };
            grid.Invalidated += (s, e) => arrow(); arrow();
        }

        // 고른 정렬(본체 sortMode)로 앞에 올 limit 개만 남긴다. 0(찾은 순)이면 null
        internal static Comparison<T> SearchOrder<T>()
        {
            var w = View.KK.GetType("KanKan.SearchWindow"); int m = (int)w.GetField("sortMode", View.All).GetValue(null); if (m < 1 || m > 8) return null; int turn = m == 2 || m == 3 || m == 5 || m == 8 ? -1 : 1;
            if (m <= 2) { var names = NamesOf()(); var name = Field<T, string>("Name"); return (a, b) => turn * names.Compare(name(a), name(b)); }
            if (m <= 4) { var time = Field<T, DateTime>("ModifiedUtc"); return (a, b) => turn * time(a).CompareTo(time(b)); }
            if (m <= 6) { var size = Field<T, long>("Size"); return (a, b) => turn * size(a).CompareTo(size(b)); }
            var path = Field<T, string>("Path"); var text = StringComparer.CurrentCultureIgnoreCase; return (a, b) => turn * text.Compare(path(a), path(b));
        }
        static Func<T, V> Field<T, V>(string n) { var p = Expression.Parameter(typeof(T), "x"); return Expression.Lambda<Func<T, V>>(Expression.Field(p, n), p).Compile(); }
        // 앞 limit 개를 추려 가며 모으는 통: 꽉 차면 줄 세워 뒤쪽을 버리므로 100만 개를 찾아도 통은 작다
        internal sealed class Best<T>
        {
            readonly Comparison<T> order; readonly int limit; bool full; T worst; public readonly List<T> Items = new List<T>();
            public Best(Comparison<T> order, int limit) { this.order = order; this.limit = limit; }
            public void Add(T x) { if (full && order(x, worst) >= 0) return; Items.Add(x); if (Items.Count >= limit * 2) Trim(); }
            public void Trim() { Items.Sort(order); if (Items.Count < limit) return; Items.RemoveRange(limit, Items.Count - limit); worst = Items[limit - 1]; full = true; }
        }
    }
}
