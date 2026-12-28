using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace KanKanView
{
    // v1.26.3 되돌리기에 빠진 것 채우기(되돌리기 자체를 끄려면 undomore=0)
    //  - 폴더를 옮기거나 폴더 이름을 바꾼 것, 다른 드라이브로 옮긴 것도 Ctrl+Z 로 되돌린다. 원래 있던 폴더에 합쳐진 것처럼 뺀 것이 있으면 몇 개를 뺐는지 말한다.
    //  - 되돌리기가 안 되면 그 칸을 바로 버리지 않고 한 번 더 할 수 있게 둔다. 두 번째도 안 되면 그 앞의 작업으로 넘어간다.
    //  - '이름 한꺼번에 바꾸기'도 Ctrl+Z 로 되돌린다(그 창의 [되돌리기]와 같은 기록).
    static class UndoFix
    {
        const long FolderMark = -7;      // FileStamp.Size 가 이 값이면 폴더
        static Type ops, recent, lang; static bool busy; static long failed; static readonly Dictionary<long, int> left = new Dictionary<long, int>();      // left = 되돌리기에서 뺀 개수
        static readonly Dictionary<long, string> renames = new Dictionary<long, string>();      // 되돌리기 번호 → 한꺼번에 바꾼 기록 파일
        public static bool TestFar;      // 시험: 다른 드라이브로 여김

        public static void Install()
        {
            ops = Live.Kind("FileOps"); recent = Live.Kind("RecentOpened"); lang = Live.Kind("L");
            SafeSave.Swap(ops, "MovedStamp", typeof(UndoFix), "Moved"); SafeSave.Swap(ops, "RestoreFile", typeof(UndoFix), "Back"); SafeSave.Swap(ops, "UndoLast", typeof(UndoFix), "Last");
            SafeSave.Swap(Live.Kind("RenameDialog"), "RunMessage", typeof(UndoFix), "RenameText");
            Live.Listen(ops, "UndoChanged", (Action)Count);
            Application.LeaveThreadModal += (s, e) => View.Try("이름 되돌리기 정리", Prune);
        }
        static IList Steps { get { return (IList)View.Get(ops, "undo"); } }
        static bool Taken(string p) { return File.Exists(p) || Directory.Exists(p); }
        static bool Far(string a, string b) { return TestFar || !string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase); }

        [StructLayout(LayoutKind.Sequential)] struct Info { public uint Attr, C1, C2, A1, A2, W1, W2, Volume, S1, S2, Links, I1, I2; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info i);
        // 폴더의 볼륨:번호. 링크는 링크 자체의 번호
        static string FolderId(string path)
        {
            using (var h = CreateFileW(path, 0x80, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
            { Info i; return h.IsInvalid || !GetFileInformationByHandle(h, out i) || (i.I1 | i.I2) == 0 ? null : i.Volume.ToString("X8") + ":" + i.I1.ToString("X8") + i.I2.ToString("X8"); }
        }

        // FileOps.MovedStamp 자리: 옮긴 것이 되돌릴 수 있는 것이면 그 표시를 돌려준다
        [MethodImpl(MethodImplOptions.NoInlining)]
        static object Moved(object originals, object sink, string old, string now)
        {
            try
            {
                if (Taken(old)) return null;
                if (Directory.Exists(now))
                {
                    if (Far(old, now) && (File.GetAttributes(now) & FileAttributes.ReparsePoint) != 0) return null;
                    string id = FolderId(now); if (id == null) return null;
                    var mark = Activator.CreateInstance(Live.Kind("FileStamp"), true); View.Set(mark, "Id", id); View.Set(mark, "Size", FolderMark); return mark;
                }
                var stamps = (IDictionary)View.Get(sink, "Stamps"); object a = ((IDictionary)originals).Contains(old) ? ((IDictionary)originals)[old] : null, b = stamps.Contains(now) ? stamps[now] : null;
                if (a == null || b == null) return null;
                if ((bool)View.Call(a, "Same", b)) return b;
                // 드라이브가 다르면 파일 번호가 바뀐다. 크기와 고친 시각이 같으면 그 파일(USB 는 시각을 2초 단위로 적는다)
                return Far(old, now) && (long)View.Get(a, "Size") == (long)View.Get(b, "Size") && Math.Abs((long)View.Get(a, "Written") - (long)View.Get(b, "Written")) <= 2 * TimeSpan.TicksPerSecond ? b : null;
            }
            catch (Exception e) { View.Log("되돌리기 준비: " + e.Message); return null; }
        }

        // FileOps.RestoreFile 자리: 그 파일·폴더가 맞고 원래 자리가 비었을 때만 되돌린다
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Back(string from, string to, object stamp)
        {
            try
            {
                bool folder = (long)View.Get(stamp, "Size") == FolderMark, far = Far(from, to), ok;
                if (Taken(to) || !Directory.Exists(Path.GetDirectoryName(to))) return false;
                if (folder ? FolderId(from) != (string)View.Get(stamp, "Id") : far && !(bool)View.Call(stamp, "Same", View.Call(ops, "UndoStamp", from) ?? Activator.CreateInstance(stamp.GetType(), true))) return false;
                if (far) { View.Call(ops, "Shell", (IWin32Window)View.Main, 1u, new[] { from }, to, (ushort)0x40); ok = Taken(to) && !Taken(from); }
                else if (folder) { Directory.Move(from, to); ok = true; }
                else ok = (bool)View.Call(recent, "RestoreStampedFile", from, to, stamp);
                if (ok) { View.Call(ops, "MarkOwnWrite", from); View.Call(ops, "MarkOwnWrite", to); }
                return ok;
            }
            catch (Exception e) { View.Log("되돌리기: " + e.Message); return false; }
        }

        // 되돌리기 함수가 품은 값 찾기(컴파일러가 만든 묶음 안)
        static object Held(object box, string name, int deep = 0)
        {
            if (box == null || deep > 3) return null;
            var all = box.GetType().GetFields(View.All); var f = all.FirstOrDefault(x => x.Name == name); if (f != null) return f.GetValue(box);
            return all.Where(x => x.FieldType.Name.StartsWith("<>c")).Select(x => Held(x.GetValue(box), name, deep + 1)).FirstOrDefault(x => x != null);
        }
        // 새 되돌리기가 생길 때: 옮긴 것 가운데 되돌릴 수 없는 것이 있으면 이름표에 적는다
        static void Count()
        {
            try
            {
                var step = Steps.Count == 0 ? null : Steps[Steps.Count - 1]; if (step == null) return; long id = (long)View.Get(step, "Id"); if (left.ContainsKey(id)) return;
                var undo = View.Get(step, "Undo") as Delegate; var can = undo == null ? null : Held(undo.Target, "restorable") as ICollection; var all = can == null ? null : Held(undo.Target, "movedNow") as ICollection;
                int n = all == null ? 0 : all.Count - can.Count; left[id] = n; if (n > 0) View.Set(step, "Label", View.Get(step, "Label") + "(" + n + "개는 되돌릴 수 없어 뺌)");
                if (left.Count > 200) foreach (var k in left.Keys.OrderBy(k => k).Take(100).ToList()) left.Remove(k);
            }
            catch (Exception e) { View.Log("되돌리기 이름표: " + e.Message); }
        }

        // FileOps.UndoLast 자리
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string Last(IWin32Window owner, long? expected)
        {
            if (busy) return "앞의 되돌리기를 아직 하는 중이에요.";
            Prune(); var step = Steps.Count == 0 ? null : Steps[Steps.Count - 1];
            if (expected.HasValue && (step == null || (long)View.Get(step, "Id") != expected.Value)) return T("이 알림의 작업은 지금 되돌릴 수 없어요.");
            if (step == null) return T("되돌릴 작업이 없어요.");
            long id = (long)View.Get(step, "Id"); string label = View.Get(step, "Label") as string ?? "", said = null; bool done = false; busy = true;
            try
            {
                var copied = View.Get(step, "Copied") as IDictionary; var undo = View.Get(step, "Undo") as Delegate;
                if (copied != null)
                {
                    said = (string)View.Call(ops, "UndoCopy", owner, copied);
                    // 그대로인데 휴지통으로 못 보낸 것만 다시 할 것으로 남긴다
                    foreach (var p in copied.Keys.Cast<string>().ToList()) { var now = File.Exists(p) && !p.StartsWith(@"\\") ? View.Call(ops, "UndoStamp", p) : null; if (now == null || !(bool)View.Call(copied[p], "Same", now)) copied.Remove(p); }
                    done = copied.Count == 0; if (!done) View.Set(step, "Label", copied.Count + "개 복사");
                }
                else
                {
                    var list = Held(undo.Target, "restorable") as List<Func<bool>>;
                    if (list == null) done = (bool)undo.DynamicInvoke(owner);
                    else
                    {
                        int all = list.Count; foreach (var one in list.ToArray()) if (one()) list.Remove(one);
                        done = list.Count == 0; int n; bool whole = !left.TryGetValue(id, out n) || n == 0;
                        if (done && whole) View.Call(Live.Kind("LastMove"), "Forget", Held(undo.Target, "thisMove"));
                        if (!done) { if (list.Count < all) said = "↶ " + all + "개 가운데 " + (all - list.Count) + "개만 되돌렸어요."; View.Set(step, "Label", list.Count + "개 이동"); }
                    }
                    if (done) said = F("↶ 되돌렸어요: {0}", label);
                }
            }
            catch (Exception e) { View.Log("되돌리기 실패: " + (e.InnerException ?? e)); }
            finally { busy = false; }
            if (done) { Drop(step); return said; }
            if (said == null) said = F("↶ 되돌리기를 끝내지 못했어요: {0}", label) + ".";
            if (failed != id) { failed = id; said += " 원래 자리에 같은 이름이 있거나 파일이 바뀌었는지 봐 주세요. Ctrl+Z를 누르면 한 번 더 해 봐요."; }
            else { failed = 0; Drop(step); said += " 두 번 해도 안 돼서 이 작업은 넘어가요."; }
            View.Main.BeginInvoke((Action)(() => View.Try("되돌리기 알림", () => { var bar = View.Get(View.Main, "undoBar") as Control; if (bar != null && bar.Visible) View.Call(View.Main, "ShowUndoSkipped", said, false); })));
            return said;
        }
        static void Drop(object step) { Steps.Remove(step); Live.Fire(ops, "UndoChanged"); }
        static string T(string s) { return (string)View.Call(lang, "T", s); }
        static string F(string s, params object[] a) { return string.Format(T(s), a); }

        public static void Add(string label, Func<IWin32Window, bool> undo, bool tell)
        {
            var step = Activator.CreateInstance(ops.GetNestedType("UndoStep", View.All), true); long id = (long)View.Get(ops, "nextUndoId") + 1; ops.GetField("nextUndoId", View.All).SetValue(null, id);
            View.Set(step, "Id", id); View.Set(step, "Label", label); View.Set(step, "Undo", undo); Steps.Add(step); if (Steps.Count > 30) Steps.RemoveAt(0);
            Live.Fire(ops, "UndoChanged"); if (tell) Live.Fire(ops, "UndoAdded", label, id);
        }

        // RenameDialog.RunMessage 자리: 한꺼번에 바꾼 것을 되돌리기에 넣고 알맞게 안내한다
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string RenameText(object r)
        {
            int moved = (int)View.Get(r, "Moved"), bad = (int)View.Get(r, "Failed"), lost = (int)View.Get(r, "RestoreFailed"); string log = View.Get(r, "Log") as string;
            if ((bool)View.Get(r, "Ok"))
            {
                bool kept = false; if (moved > 0 && !string.IsNullOrEmpty(log)) View.Try("한꺼번에 바꾸기 되돌리기", () => { kept = Renamed(log, moved); });
                return moved + "개의 이름을 바꿨어요.\n" + (kept ? "되돌리려면 파일 목록에서 Ctrl+Z를 누르거나, 이 창을 다시 열어 [되돌리기]를 누르세요." : "되돌리려면 이 창을 다시 열어 [되돌리기]를 누르세요.") + RenameMore.Skipped();
            }
            string why = View.Get(r, "Error") as string; if (bad == 0) return F("아무것도 바꾸지 않았어요.\n이유: {0}", why);
            return T("중간에 실패해서, 그때까지 바꾼 것을 바로 원래대로 돌렸어요.\n") + F("· 실패: {0}개 ({1})\n", bad, why) + F("· 원래대로 돌린 것: {0}개\n", View.Get(r, "Restored")) + F("· 못 돌린 것: {0}개", lost)
                + (lost > 0 ? F("\n기록을 남겨 뒀어요. 다음에 칸칸을 켜면 다시 돌리기를 물어봐요.\n{0}", string.Join("\n", ((List<string>)View.Get(r, "Notes")).Take(5))) : T("\n(바뀐 이름은 하나도 남지 않았어요)"));
        }
        static bool Renamed(string log, int moved)
        {
            var batch = Live.Kind("RenameBatch");
            Add("이름 " + moved + "개 바꾸기", w =>
            {
                var u = batch.GetMethods(View.All).Single(m => m.Name == "Undo" && m.GetParameters().Length == 2).Invoke(null, new object[] { log, null });
                bool ok = (bool)View.Get(u, "Closed") && View.Get(u, "Error") == null; if (!ok) MessageBox.Show(w, (string)View.Call(Live.Kind("RenameDialog"), "UndoMessage", u), "이름 되돌리기", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return ok;
            }, false);
            renames[(long)View.Get(ops, "LatestUndoId")] = log; return true;
        }
        // 이름 바꾸기 창의 [되돌리기]로 이미 돌린 것은 Ctrl+Z 목록에서도 뺀다
        static void Prune()
        {
            if (renames.Count == 0) return; var batch = Live.Kind("RenameBatch");
            foreach (var r in renames.ToList())
            {
                var step = Steps.Cast<object>().FirstOrDefault(s => (long)View.Get(s, "Id") == r.Key); if (step == null) { renames.Remove(r.Key); continue; }
                if (File.Exists(r.Value) && (int)View.Call(batch, "CountMoves", r.Value) > 0) continue;
                renames.Remove(r.Key); Drop(step);
            }
        }
    }
}
