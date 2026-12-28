using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKanView
{
    // v1.26.1 압축 풀기 '덮어쓰기'를 안전하게. 본체의 세 함수(ZipWork.MergeInto · ZipBrowser.ExtractTo · ZipBrowser.ReportExtract)를 여기 것으로 바꿔 끼운다.
    //  - 본체는 옛 파일 위에 바로 복사해서, 복사가 끊기면 옛 파일이 사라졌다 → 새 파일을 다 만들어 둔 뒤 자리만 바꾼다. 실패하면 옛 파일을 제자리로.
    //  - 읽기 전용이거나 다른 프로그램이 쓰는 파일은 그대로 두고 나머지를 푼 뒤, 어느 파일인지 알린다. 도중에 멈추면 바뀐 것·안 바뀐 것을 그대로 적는다.
    static class SafeUnzip
    {
        sealed class Tally
        {
            public readonly List<string> Replaced = new List<string>(), Added = new List<string>(), ReadOnly = new List<string>(), Busy = new List<string>(), OldLeft = new List<string>(), Spare = new List<string>();
            public int NewLeft; public bool Gone;
        }
        const char Mark = '\u2063';      // 본체가 앞에 붙이는 "'…' 을(를) 풀지 않았어요."를 나중에 바꾸려고 남기는 안 보이는 표시
        public static bool Ready;
#pragma warning disable 649
        static bool TestFar, TestMid; static string TestFail;      // 시험: 다른 드라이브인 척 · 두 걸음 사이 실패 · 이 파일에서 디스크 가득 참
#pragma warning restore 649

        public static void Install()
        {
            var zip = View.KK.GetType("KanKan.ZipWork"); var peek = View.KK.GetType("KanKan.ZipBrowser"); var rows = View.KK.GetType("KanKan.FileRows");
            var pairs = new[] {
                new[] { zip.GetMethod("MergeInto", View.All), Mine("Merge") },
                new[] { peek.GetMethod("ExtractTo", View.All), Mine("ExtractTo") },
                new[] { peek.GetMethod("ReportExtract", View.All), Mine("Report") } };
            foreach (var p in pairs) if (p[0] == null || !Same(p[0], p[1])) throw new Exception("바꿔 끼울 함수가 달라요: " + p[1].Name);
            var f = rows.GetField("ZipNotice", View.All); var was = (Action<IWin32Window, string, string>)f.GetValue(null);
            f.SetValue(null, (Action<IWin32Window, string, string>)((owner, text, title) => was(owner, Plain(text), title)));
            foreach (var p in pairs) Detour.Put(p[0], p[1]);
            Ready = true;
        }
        static MethodInfo Mine(string n) { return typeof(SafeUnzip).GetMethod(n, View.All); }
        // 받는 값의 개수와 모양이 같은지(본체 전용 형식은 object 로 받는다)
        static bool Same(MethodInfo a, MethodInfo b)
        {
            var x = a.GetParameters().Select(p => p.ParameterType).ToList(); if (!a.IsStatic) x.Insert(0, a.DeclaringType); var y = b.GetParameters().Select(p => p.ParameterType).ToList();
            return a.ReturnType == b.ReturnType && x.Count == y.Count && x.Zip(y, (p, q) => p == q || q == typeof(object) && !p.IsValueType && !p.IsByRef).All(v => v);
        }

        // ── 통째 풀기: 임시 폴더에 다 푼 것을 이미 있는 폴더에 합친다 ──
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Merge(string from, string into, bool overwrite, object result)
        {
            var t = new Tally(); var plan = new List<string[]>(); int clashed = 0; Exception why = null; int at = 0;
            Plan(from, into, "", plan, ref clashed);
            try
            {
                for (; at < plan.Count; at++)
                {
                    string file = plan[at][0], target = plan[at][1], name = plan[at][2];
                    if (Directory.Exists(target)) { clashed++; continue; }
                    if (!File.Exists(target)) { Fail(name); File.Move(file, target); t.Added.Add(name); continue; }
                    if (!overwrite) { clashed++; continue; }
                    Over(file, target, name, t);
                }
            }
            catch (Exception e) { why = e; }
            Add(result, "Clashed", clashed); Add(result, "Replaced", t.Replaced.Count);
            if (why == null) { if (t.ReadOnly.Count + t.Busy.Count + t.Spare.Count > 0) Tell(result, Kept(t)); return; }
            for (; at < plan.Count; at++) if (File.Exists(plan[at][1])) t.OldLeft.Add(plan[at][2]); else t.NewLeft++;
            t.Gone = !Directory.Exists(into);
            throw new IOException(Mark + Stopped(t, why));
        }
        static void Plan(string from, string into, string under, List<string[]> plan, ref int clashed)
        {
            Directory.CreateDirectory(into);
            foreach (string dir in Directory.GetDirectories(from))
            {
                string n = Path.GetFileName(dir), target = Path.Combine(into, n); if (File.Exists(target)) { clashed++; continue; }
                Plan(dir, target, under + n + "\\", plan, ref clashed);
            }
            foreach (string file in Directory.GetFiles(from)) { string n = Path.GetFileName(file); plan.Add(new[] { file, Path.Combine(into, n), under + n }); }
        }
        static void Add(object result, string field, int n) { var f = result.GetType().GetField(field, View.All); f.SetValue(result, (int)f.GetValue(result) + n); }
        static void Tell(object result, string text) { var f = result.GetType().GetField("Error", View.All); string old = f.GetValue(result) as string; f.SetValue(result, (string.IsNullOrEmpty(old) ? "" : old + "\n\n") + Mark + text); }

        // 본체가 만든 안내 글에서 표시를 찾아 사실대로 고친다: "'자료.zip' 을(를) 풀지 않았어요.\n(표시)…" → "'자료.zip' 을(를) 풀다가 멈췄어요.\n…"
        public static string Plain(string text)
        {
            if (text == null || text.IndexOf(Mark) < 0) return text;
            return CopyNote.Easy(text.Replace("풀지 않았어요.\n" + Mark, "풀다가 멈췄어요.\n").Replace(Mark.ToString(), ""));
        }

        // ── 파일 하나 덮어쓰기 ──
        static void Over(string file, string target, string name, Tally t)
        {
            if ((File.GetAttributes(target) & FileAttributes.ReadOnly) != 0) { t.ReadOnly.Add(name); return; }
            Fail(name);
            try { string spare = Swap(file, target); t.Replaced.Add(name); if (spare != null) t.Spare.Add(spare); }
            catch (Exception e)
            {
                int c = Code(e); if (c != 5 && c != 32 && c != 33 || !File.Exists(target)) throw;
                t.Busy.Add(name);
            }
        }
        static void Fail(string name) { if (TestFail != null && TestFail == name) throw new IOException("디스크 공간이 부족합니다.", unchecked((int)0x80070070)); }
        static int Code(Exception e) { return e is UnauthorizedAccessException ? 5 : Marshal.GetHRForException(e) & 0xffff; }

        // 새 파일(file)은 이미 다 만들어져 있다. 옛 파일을 같은 폴더의 다른 이름으로 비켜 두고 → 새 파일을 그 자리에 → 옛 것을 지운다.
        // 어느 걸음에서 실패해도 옛 파일이 제자리(또는 되돌리지도 못하는 상황이면 비켜 둔 이름)로 남는다. 돌려주는 값 = 못 지운 옛 사본
        static string Swap(string file, string target)
        {
            Flush(file); string aside = Aside(target), side = null;
            try
            {
                try { if (TestFar) throw new IOException("시험", unchecked((int)0x80070011)); File.Replace(file, target, aside, true); }
                catch (Exception e)
                {
                    Back(aside, target); int c = Code(e); if (c == 5 || c == 32 || c == 33 || c == 112) throw;
                    // 폴더가 다른 드라이브로 이어져 있거나 '바꿔 넣기'를 모르는 드라이브: 먼저 같은 폴더에 다 복사해 둔 뒤 이름만 바꾼다
                    side = Path.Combine(Path.GetDirectoryName(target), "~kk" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp"); File.Copy(file, side, false); Flush(side);
                    File.Move(target, aside);
                    try { if (TestMid) throw new IOException("시험으로 낸 오류"); File.Move(side, target); } catch { Back(aside, target); throw; }
                }
            }
            finally { if (side != null) try { File.Delete(side); } catch { } }
            for (int i = 0; ; i++) try { if (File.Exists(aside)) { File.SetAttributes(aside, FileAttributes.Normal); File.Delete(aside); } return null; } catch (Exception) { if (i >= 4) return Path.GetFileName(aside); Thread.Sleep(100); }
        }
        static void Back(string aside, string target) { for (int i = 0; File.Exists(aside) && !File.Exists(target); i++) try { File.Move(aside, target); } catch (Exception e) { if (i >= 9) throw new IOException("옛 파일은 '" + Path.GetFileName(aside) + "' 이름으로 남아 있어요. " + e.Message, e); Thread.Sleep(100); } }
        static string Aside(string target) { for (int i = 1; ; i++) { string p = target + " (덮어쓰기 전" + (i == 1 ? "" : " " + i) + ")"; if (!File.Exists(p) && !Directory.Exists(p)) return p; } }
        static void Flush(string file) { using (var s = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete)) s.Flush(true); }      // 진짜로 디스크에 적힌 뒤에 바꾼다(USB·정전)

        // ── 안내 글 ──
        static string List(List<string> l) { return string.Join(", ", l.Take(5).ToArray()) + (l.Count > 5 ? " 외 " + (l.Count - 5) + "개" : ""); }
        static string Lines(Tally t)
        {
            var b = new StringBuilder();
            if (t.ReadOnly.Count > 0) b.Append("\n· 읽기 전용이라 그대로 둔 파일 " + t.ReadOnly.Count + "개: " + List(t.ReadOnly));
            if (t.Busy.Count > 0) b.Append("\n· 다른 프로그램이 쓰고 있거나 권한이 없어 그대로 둔 파일 " + t.Busy.Count + "개: " + List(t.Busy));
            if (t.Spare.Count > 0) b.Append("\n· 덮어쓴 뒤 옛 사본을 못 지운 파일 " + t.Spare.Count + "개(지워도 돼요): " + List(t.Spare));
            return b.ToString();
        }
        static string Kept(Tally t)
        {
            string s = t.ReadOnly.Count + t.Busy.Count > 0 ? "덮어쓰지 않고 그대로 둔 파일이 있어요. 나머지는 풀었어요(덮어씀 " + t.Replaced.Count + "개, 새 파일 " + t.Added.Count + "개)." : "압축은 다 풀었어요.";
            return s + Lines(t) + (t.ReadOnly.Count > 0 ? "\n바꾸려면 파일 속성에서 '읽기 전용'을 끄고 다시 풀어 주세요." : "");
        }
        static string Stopped(Tally t, Exception why)
        {
            string s = why.Message.Trim();
            if (t.Replaced.Count > 0) s += "\n· 이미 바뀐 파일 " + t.Replaced.Count + "개: " + List(t.Replaced);
            if (t.Added.Count > 0) s += "\n· 새로 들어온 파일 " + t.Added.Count + "개: " + List(t.Added);
            s += Lines(t);
            if (t.Gone) return s + "\n풀던 폴더가 지금 안 보여요(USB나 네트워크가 끊겼을 수 있어요). 나머지 파일은 다시 연결한 뒤 확인해 주세요.";
            if (t.OldLeft.Count > 0) s += "\n· 옛 그대로인 파일 " + t.OldLeft.Count + "개: " + List(t.OldLeft);
            if (t.NewLeft > 0) s += "\n· 아직 안 들어온 새 파일 " + t.NewLeft + "개";
            return s + (t.Replaced.Count + t.Added.Count == 0 ? "\n바뀐 파일은 없어요." : "");
        }

        // ── 압축 안을 보다가 골라 풀기(본체 ExtractTo 와 같은 순서. 다른 곳은 덮어쓰는 방법과 결과 기록뿐) ──
        static readonly ConditionalWeakTable<object, Tally> picked = new ConditionalWeakTable<object, Tally>();
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string[] ExtractTo(object self, List<string> chosen, string target, bool ask, out int skipped, out string error)
        {
            var form = (Control)self; var work = View.KK.GetType("KanKan.ZipWork"); var slow = View.KK.GetType("KanKan.SlowTest");
            string root = Path.GetFullPath(target).TrimEnd('\\') + "\\", zipPath = (string)View.Get(self, "zipPath"), prefix = (string)View.Get(self, "prefix");
            var written = new List<string>(); var t = new Tally(); picked.Remove(self); picked.Add(self, t);
            Func<bool> stop = () => (bool)View.Get(self, "stopExtract"); Func<string, object> namesOf = r => Activator.CreateInstance(work.GetNestedType("EntryNames", View.All), View.All, null, new object[] { r }, null);
            Func<object, string, bool> fits = (names, r) => (bool)View.Call(names, "Add", r); Func<ZipArchiveEntry, string> rel = e => e.FullName.Replace('\\', '/').Substring(prefix.Length);
            skipped = 0; error = null; View.Set(self, "SkippedEncrypted", 0); int locks = 0, at = 0, shown = Environment.TickCount - 1000; var planned = new List<ZipArchiveEntry>(); var buffer = new byte[81920];
            try
            {
                var locked = new HashSet<string>(StringComparer.Ordinal); var items = (IList)View.Get(self, "items");
                if (items.Count == 0) items = (IList)View.Get(View.Call(View.KK.GetType("KanKan.ZipPeek"), "Read", zipPath, null), "Entries");
                foreach (var i in items) if ((bool)View.Get(i, "Encrypted")) locked.Add((string)View.Get(i, "Name"));
                using (var archive = (ZipArchive)View.Call(self.GetType(), "OpenArchive", zipPath))
                {
                    var conflicts = Activator.CreateInstance(work.GetNestedType("Conflicts", View.All), true); var names = namesOf(root);
                    foreach (var entry in archive.Entries)
                    {
                        string name = entry.FullName.Replace('\\', '/');
                        if (!chosen.Any(p => p.EndsWith("/") ? name.StartsWith(p, StringComparison.OrdinalIgnoreCase) : string.Equals(name, p, StringComparison.OrdinalIgnoreCase))) continue;
                        if (stop()) return written.ToArray();
                        string r = rel(entry);
                        if (locked.Contains(name)) { View.Set(self, "SkippedEncrypted", ++locks); continue; }
                        if (!(bool)View.Call(work, "SafeName", r)) { skipped++; continue; }
                        if (!fits(names, r)) { View.Call(conflicts, "Add", r); if (r.EndsWith("/")) { skipped++; continue; } }
                        planned.Add(entry);
                    }
                    int clash = 1;      // 0 이름 바꾸기 · 1 이번만 건너뛰기 · 2 건너뛰기 · 3 덮어쓰기 (본체 ZipClash)
                    if (ask && (int)View.Get(conflicts, "Count") > 0)
                    {
                        Func<bool> confirm = () => !stop() && (bool)View.Call(View.KK.GetType("KanKan.FileRows"), "ConfirmZipConflicts", form, conflicts, "겹친 항목은 건너뛰고 나머지만 풀어요. 기존 파일은 그대로 둬요.");
                        if (!(form.InvokeRequired ? (bool)form.Invoke(confirm) : confirm())) { View.Set(self, "stopExtract", true); planned.Clear(); return written.ToArray(); }
                        clash = Convert.ToInt32(View.Get(conflicts, "Choice"));
                    }
                    for (; at < planned.Count; at++)
                    {
                        if (stop()) break;
                        var entry = planned[at]; string name = entry.FullName.Replace('\\', '/'), r = rel(entry); bool isDir = name.EndsWith("/");
                        if (form.InvokeRequired && unchecked(Environment.TickCount - shown) >= 150)
                        {
                            shown = Environment.TickCount; string progress = "푸는 중 " + (at + 1) + " / " + planned.Count + " · " + Path.GetFileName(entry.FullName);
                            form.BeginInvoke((MethodInvoker)delegate { if (View.Get(self, "extracting") != null && !stop()) ((Control)View.Get(self, "hint")).Text = progress; });
                        }
                        string destination = Path.GetFullPath(Path.Combine(root, r.Replace('/', '\\')));
                        if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { skipped++; continue; }
                        string folder = isDir ? destination : Path.GetDirectoryName(destination);
                        bool taken = File.Exists(destination) || !isDir && Directory.Exists(destination) || !fits(namesOf(root), r), overwrite = false;
                        if (taken && !isDir && (clash == 0 || clash == 3))
                        {
                            int cut = r.LastIndexOf('/'); bool parentOk = cut < 0 || fits(namesOf(root), r.Substring(0, cut + 1));
                            if (parentOk && clash == 0) { destination = (string)View.Call(work, "FreeName", folder, Path.GetFileNameWithoutExtension(destination), Path.GetExtension(destination)); taken = false; }
                            else if (parentOk && clash == 3 && File.Exists(destination)) { overwrite = true; taken = false; }
                        }
                        if (taken) { skipped++; continue; }
                        if (overwrite && (File.GetAttributes(destination) & FileAttributes.ReadOnly) != 0) { t.ReadOnly.Add(r); skipped++; continue; }
                        Directory.CreateDirectory(folder); if (isDir) continue;
                        string temp = Path.Combine(folder, "~kk" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                        try
                        {
                            using (Stream source = entry.Open())
                            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                int read; while (!stop() && (read = source.Read(buffer, 0, buffer.Length)) > 0) { output.Write(buffer, 0, read); View.Call(slow, "At", "unzip", destination); }
                            }
                            if (stop()) break;
                            try { File.SetLastWriteTime(temp, entry.LastWriteTime.LocalDateTime); } catch (Exception) { }
                            if (overwrite) { int busy = t.Busy.Count; Over(temp, destination, r, t); if (t.Busy.Count > busy || t.ReadOnly.Contains(r)) { skipped++; continue; } }
                            else
                            {
                                try { File.Move(temp, destination); } catch (IOException) { if (!File.Exists(destination) && !Directory.Exists(destination)) throw; skipped++; continue; }
                                t.Added.Add(r);
                            }
                            written.Add(destination);
                        }
                        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { } }
                    }
                }
            }
            catch (Exception e)
            {
                while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
                for (; at < planned.Count; at++) { string r = rel(planned[at]); if (r.EndsWith("/")) continue; if (File.Exists(root + r.Replace('/', '\\'))) t.OldLeft.Add(r); else t.NewLeft++; }
                t.Gone = !Directory.Exists(root); error = Stopped(t, e);
            }
            return written.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Report(object self, string[] done, string target, int skipped, string error) { MessageBox.Show((IWin32Window)self, PickedText(self, done, target, skipped, error), "압축 풀기"); }
        static string PickedText(object self, string[] done, string target, int skipped, string error)
        {
            Tally t; if (!picked.TryGetValue(self, out t)) t = new Tally(); int locks = (int)View.Get(self, "SkippedEncrypted"), other = skipped - t.ReadOnly.Count - t.Busy.Count;
            if (error != null) return CopyNote.Easy("압축을 푸는 중에 멈췄어요. (" + done.Length + "개는 풀림)\n" + error);
            return done.Length + "개 파일을 풀었어요." + (other > 0 ? " (" + other + "개 건너뜀)" : "") + Lines(t) + (t.ReadOnly.Count > 0 ? "\n바꾸려면 파일 속성에서 '읽기 전용'을 끄고 다시 풀어 주세요." : "")
                + (locks > 0 ? "\n🔒 암호가 걸린 " + locks + "개는 풀지 않았어요. 압축 프로그램에서 암호를 넣고 풀어 주세요." : "") + "\n" + target;
        }

        // 본체 함수의 첫 5바이트를 우리 함수로 가는 jmp 로 바꾼다(본체 exe 파일은 그대로, 켜져 있는 동안만)
        internal static class Detour
        {
            [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr a, UIntPtr n, uint p, out uint old);
            [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr p, IntPtr a, UIntPtr n);
            [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
            public static void Put(MethodInfo theirs, MethodInfo ours)
            {
                RuntimeHelpers.PrepareMethod(theirs.MethodHandle); RuntimeHelpers.PrepareMethod(ours.MethodHandle);
                IntPtr code = theirs.MethodHandle.GetFunctionPointer(), to = ours.MethodHandle.GetFunctionPointer();
                for (int i = 0; i < 4 && Marshal.ReadByte(code) == 0xE9; i++) code = (IntPtr)(code.ToInt64() + 5 + Marshal.ReadInt32(code, 1));      // 거쳐 가는 자리면 진짜 본문까지 따라간다
                if (IntPtr.Size == 8)
                {
                    IntPtr hop = Fonts.Near(code); if (hop == IntPtr.Zero) throw new Exception("건너갈 자리가 없어요");
                    var b = new byte[12]; b[0] = 0x48; b[1] = 0xB8; Array.Copy(BitConverter.GetBytes(to.ToInt64()), 0, b, 2, 8); b[10] = 0xFF; b[11] = 0xE0; Marshal.Copy(b, 0, hop, 12);
                    uint was; VirtualProtect(hop, (UIntPtr)12, 0x20, out was); to = hop;
                }
                var j = new byte[5]; j[0] = 0xE9; Array.Copy(BitConverter.GetBytes(unchecked((int)(to.ToInt64() - code.ToInt64() - 5))), 0, j, 1, 4);
                uint old; if (!VirtualProtect(code, (UIntPtr)5, 0x40, out old)) throw new Exception("본체 함수를 바꿀 수 없어요");
                Marshal.Copy(j, 0, code, 5); VirtualProtect(code, (UIntPtr)5, old, out old); FlushInstructionCache(GetCurrentProcess(), code, (UIntPtr)5);
            }
        }
    }
}
