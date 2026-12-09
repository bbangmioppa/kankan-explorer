// 오늘 판 열고 닫기 속도 재기(12/3 버벅임). KANKAN_TEST_TODAY 폴더에 speed.flag 가 있을 때만 → speed.txt
// 화면 밖 창 · 진짜 입력 없음. 고치기 전/후를 같은 방법으로 잰다.
#if KANKAN_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class TodaySelfTest
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern int timeBeginPeriod(int ms);

        // 메시지 하나를 꺼낼 때마다 불린다 → 두 번 사이 = 화면 스레드가 한 일 하나에 묶인 시간. 프레임 간격도 여기서 잰다.
        // (DoEvents 한 번 안에서 움직임 타이머가 여러 번 돌 수 있어 DoEvents 시간으로 재면 틀린다)
        private sealed class PaintCounter : IMessageFilter
        {
            internal int Count;
            internal MainForm Form; internal readonly Stopwatch Clock = Stopwatch.StartNew();
            internal double Last, Worst, Gap, FrameAt; internal int Tick;
            internal void Mark()
            {
                double now = Clock.Elapsed.TotalMilliseconds;
                Worst = Math.Max(Worst, now - Last); Last = now;
                if (Form.TodayTicks != Tick) { Gap = Math.Max(Gap, now - FrameAt); FrameAt = now; Tick = Form.TodayTicks; }
            }
            public bool PreFilterMessage(ref Message m) { Mark(); if (m.Msg == 0x000F) Count++; return false; }
        }

        private sealed class Counts { internal int Resizes, Paints; }

        private sealed class Run1
        {
            internal double Call, Worst, Total, Frames, Gap, Settle, SettleWorst;
            internal int Resizes, Paints, PanelPaints;
        }

        private static void Hook(Control c, Control skip, Counts n, List<Action> undo)
        {
            if (c == skip) return;
            EventHandler size = (s, e) => n.Resizes++;
            PaintEventHandler paint = (s, e) => n.Paints++;
            c.SizeChanged += size; c.Paint += paint;
            undo.Add(() => { c.SizeChanged -= size; c.Paint -= paint; });
            foreach (Control child in c.Controls) Hook(child, skip, n, undo);
        }

        // act 부터 움직임이 끝날 때까지 + 그 뒤 1.5초(뒤에서 읽은 결과가 들어오는 동안)
        private static Run1 Measure(MainForm form, Action act)
        {
            var r = new Run1();
            var content = (Control)typeof(MainForm).GetField("content", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
            var n = new Counts(); var undo = new List<Action>();
            Hook(content, form.TestToday, n, undo);
            var counter = new PaintCounter { Form = form, Tick = form.TodayTicks }; Application.AddMessageFilter(counter);
            int panelBefore = form.TestToday == null ? 0 : form.TestToday.Paints, ticks = form.TodayTicks;
            var all = Stopwatch.StartNew();
            counter.FrameAt = counter.Clock.Elapsed.TotalMilliseconds;
            act(); form.Update();
            r.Call = all.Elapsed.TotalMilliseconds;
            r.Worst = r.Total = r.Call;
            var step = new Stopwatch();
            while (form.TodayAnimating && all.ElapsedMilliseconds < 8000)
            {
                step.Restart(); counter.Last = counter.Clock.Elapsed.TotalMilliseconds; Application.DoEvents(); counter.Mark(); double ms = step.Elapsed.TotalMilliseconds;
                if (ms > 1) r.Total += ms;
                Thread.Sleep(1);
            }
            r.Worst = Math.Max(r.Worst, counter.Worst); r.Gap = counter.Gap;
            r.Frames = form.TodayTicks - ticks;
            double end = all.Elapsed.TotalMilliseconds;
            counter.Worst = 0;
            while (all.Elapsed.TotalMilliseconds - end < 1500)
            {
                step.Restart(); counter.Last = counter.Clock.Elapsed.TotalMilliseconds; Application.DoEvents(); counter.Mark(); double ms = step.Elapsed.TotalMilliseconds;
                if (ms > 1) r.Settle += ms;
                Thread.Sleep(1);
            }
            r.SettleWorst = counter.Worst;
            Application.RemoveMessageFilter(counter);
            foreach (Action a in undo) a();
            r.Resizes = n.Resizes; r.Paints = counter.Count;
            r.PanelPaints = (form.TestToday == null ? 0 : form.TestToday.Paints) - panelBefore;
            return r;
        }

        private static double Median(IEnumerable<double> values) { var v = values.OrderBy(x => x).ToArray(); return v.Length == 0 ? 0 : v[v.Length / 2]; }

        private static void Report(string name, List<Run1> runs)
        {
            Note(String.Format("| {0} | {1:0} | {2:0} / {3:0} | {4:0} | {5:0} | {6:0} | {7:0} / {8:0} | {9:0} | {10:0} | {11:0} |", name,
                Median(runs.Select(r => r.Call)), Median(runs.Select(r => r.Worst)), runs.Max(r => r.Worst), Median(runs.Select(r => r.Total)),
                Median(runs.Select(r => r.Frames)), Median(runs.Select(r => r.Gap)),
                Median(runs.Select(r => r.SettleWorst)), runs.Max(r => r.SettleWorst),
                Median(runs.Select(r => (double)r.Resizes)), Median(runs.Select(r => (double)r.Paints)), Median(runs.Select(r => (double)r.PanelPaints))));
        }

        private static double Time(Action act, int times = 15)
        {
            var v = new List<double>();
            for (int i = 0; i < times; i++) { var t = Stopwatch.StartNew(); act(); v.Add(t.Elapsed.TotalMilliseconds); }
            return Median(v);
        }

        // 칸 너비 바꾸기에서 시간이 어디 가는지: 단계별 시간 + 화면 스레드 스택 표본(시험 빌드 전용)
#pragma warning disable 0618
        private static IEnumerable<Control> Under(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (var g in Under(k)) yield return g; } }

        private static void Profile(MainForm form)
        {
            timeBeginPeriod(1);
            form.OpenToday(); Pump(1800);
            Thread ui = Thread.CurrentThread; bool run = true, sampling = false;
            var self = new Dictionary<string, int>(); var incl = new Dictionary<string, int>(); int total = 0;
            var sampler = new Thread(() =>
            {
                while (Volatile.Read(ref run))
                {
                    Thread.Sleep(2);
                    if (!Volatile.Read(ref sampling)) continue;
                    StackTrace st = null;
                    ui.Suspend();
                    try { st = new StackTrace(ui, false); } catch { } finally { ui.Resume(); }
                    if (st == null || st.FrameCount == 0) continue;
                    var names = st.GetFrames().Select(f => f.GetMethod()).Where(m => m != null && m.DeclaringType != null).Select(m => new { Ns = m.DeclaringType.Namespace ?? "", N = m.DeclaringType.Name + "." + m.Name }).ToArray();
                    if (names.Length == 0) continue;
                    total++;
                    string own = names.Where(x => x.Ns == "KanKan" && !x.N.StartsWith("TodaySelfTest")).Select(x => x.N).FirstOrDefault() ?? "-";
                    string key = names[0].N + "  <  " + (names.Length > 1 ? names[1].N : "") + "  [" + own + "]";
                    int c; self.TryGetValue(key, out c); self[key] = c + 1;
                    foreach (string n in names.Where(x => !x.N.StartsWith("TodaySelfTest")).Select(x => x.N).Distinct()) { incl.TryGetValue(n, out c); incl[n] = c + 1; }
                }
            }) { IsBackground = true };
            sampler.Start();
            var content = (Control)typeof(MainForm).GetField("content", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
            Note("판 폭 " + form.TestToday.Width + " · 내용 폭 " + content.Width);
            foreach (ListView l in Under(content).OfType<ListView>()) Note("목록 " + l.GetType().Name + " " + l.View + " 항목 " + (l.VirtualMode ? l.VirtualListSize : l.Items.Count) + " 보임 " + l.Visible + " " + l.Size);
            var lay = new List<double>(); var draw = new List<double>();
            Volatile.Write(ref sampling, true);
            for (int i = 0; i < 12; i++)
            {
                if (form.TestToday.Dock != DockStyle.Right) { form.OpenToday(); Pump(1800); }
                Volatile.Write(ref sampling, true);
                form.CloseToday();
                Volatile.Write(ref sampling, false);
                lay.Add(MainForm.LastQuietLayoutMs); draw.Add(MainForm.LastQuietDrawMs); Pump(700);
            }
            Note("닫기 순간 칸 넓히기 " + form.Width + ": 배치 " + Median(lay).ToString("0") + " · 한 번 그리기 " + Median(draw).ToString("0"));
            sampling = false;
            Note("표본 " + total); foreach (var kv in self.OrderByDescending(k => k.Value).Take(14)) Note("  " + (100 * kv.Value / Math.Max(1, total)) + "% " + kv.Key);
            foreach (var kv in incl.OrderByDescending(k => k.Value).Where(k => k.Key.Contains("OnResize") || k.Key.Contains("Paint") || k.Key.Contains("Fit") || k.Key.Contains("Draw") || k.Key.Contains("SizeChanged") || k.Key.Contains("Layout")).Take(40)) Note("  포함 " + (100 * kv.Value / Math.Max(1, total)) + "% " + kv.Key);
            self.Clear(); incl.Clear(); total = 0;
            // 닫기 움직임 프레임마다 걸린 시간 + 그동안의 스택 표본
            var steps = new List<string>();
            for (int i = 0; i < 8; i++)
            {
                if (!(form.TestToday.Visible && form.TestToday.Dock == DockStyle.Right)) { form.OpenToday(); Pump(1800); }
                var all = Stopwatch.StartNew(); form.CloseToday(); form.Update();
                steps.Add("누름 " + all.Elapsed.TotalMilliseconds.ToString("0"));
                Volatile.Write(ref sampling, true);
                while (form.TodayAnimating && all.ElapsedMilliseconds < 4000)
                {
                    int tick = form.TodayTicks; var one = Stopwatch.StartNew(); Application.DoEvents();
                    if (one.Elapsed.TotalMilliseconds > 3) steps.Add(one.Elapsed.TotalMilliseconds.ToString("0") + "(" + all.ElapsedMilliseconds + "ms, 프레임 " + (form.TodayTicks - tick) + ")");
                    Thread.Sleep(1);
                }
                Volatile.Write(ref sampling, false);
                Note("닫기 걸음: " + String.Join(" ", steps)); steps.Clear();
                Pump(600);
            }
            form.OpenToday(); Pump(1800);
            Volatile.Write(ref run, false); sampler.Join();
            Note("표본 " + total + "개 · 스택 맨 위");
            foreach (var kv in self.OrderByDescending(k => k.Value).Take(25)) Note("  " + (100 * kv.Value / Math.Max(1, total)) + "% " + kv.Key);
            Note("포함(어디를 거쳤나)");
            foreach (var kv in incl.OrderByDescending(k => k.Value).Take(60)) Note("  " + (100 * kv.Value / Math.Max(1, total)) + "% " + kv.Key);
            form.CloseToday(); Pump(800);
        }
#pragma warning restore 0618

        private static void Speed(string work)
        {
            string[] folders = Enumerable.Range(1, 4).Select(i => Path.Combine(work, "칸" + i)).ToArray();
            foreach (string f in folders)
            {
                Fresh(f);
                for (int i = 0; i < 300; i++) File.WriteAllText(Path.Combine(f, "자료 " + i.ToString("000") + (i % 3 == 0 ? ".xlsx" : i % 3 == 1 ? ".pdf" : ".dwg")), "x");
            }
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllText(Path.Combine(Store.Dir, "새소식.json"), "[]", Encoding.UTF8);
            var session = new List<string> { "layout=4", "welcome=0", "preview=1", "dashboard=0", "browserFolderCatch=0", "todayFxOff=0" };
            for (int i = 0; i < 4; i++) { session.Add("pane" + i + "=0\t" + folders[i]); session.Add("paneLook" + i + "=Grid"); }
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), session.ToArray(), Encoding.UTF8);
            File.WriteAllLines(Path.Combine(Store.Dir, "favorites.txt"), folders.Select((f, i) => "즐겨 " + (i + 1) + "\t" + f).ToArray(), Encoding.UTF8);
            RecentArrivals.TestFolders = new[] { folders[0], folders[1] };
            Motion.TestReduced = false;
            Func<string[]> roots = DiskScan.Roots; Func<string, DiskRow> query = DiskScan.Query;
            Func<string, List<Arrival>> scanOne = RecentArrivals.ScanOne; Func<string, Action, FileSystemWatcher> connect = FolderWatch.Connect;
            Note("# 오늘 판 열고 닫기 속도 (ms · 5번 가운데값)");
            foreach (var size in new[] { new Size(1280, 760), new Size(1920, 1040) })
            {
                using (var form = new MainForm())
                {
                    form.TestQuiet = true; form.ShowInTaskbar = false;
                    bool screen = File.Exists(Path.Combine(work, "screen.flag"));   // 화면 안(맨 뒤·초점 안 뺏음)에 두어야 그리기까지 재짐
                    form.StartPosition = FormStartPosition.Manual; form.Bounds = new Rectangle(screen ? 0 : -32000, screen ? 0 : -32000, size.Width, size.Height);
                    form.Show(); if (screen) SetWindowPos(form.Handle, (IntPtr)1, 0, 0, 0, 0, 0x13);
                    Pump(3000);
                    foreach (string folder in folders) RecentOpened.Add(Path.Combine(folder, "자료 000.xlsx"));
                    form.OpenToday(); Pump(1800); form.CloseToday(); Pump(1200);     // 첫 번째(만들기)는 따로
                    foreach (int kind in new[] { 0, 1, 2 })   // 0 보통 · 1 느린 드라이브 · 2 기록만 느림(디스크 결과는 바로)
                    {
                        bool slow = kind == 1;
                        if (kind == 2) RecentOpened.TestReadDelay = 1500;
                        if (slow)
                        {
                            DiskScan.Roots = () => { Thread.Sleep(300); return roots(); };
                            DiskScan.Query = root => { Thread.Sleep(800); return query(root); };
                            RecentArrivals.ScanOne = f => { Thread.Sleep(1200); return scanOne(f); };
                            FolderWatch.Connect = (f, changed) => { Thread.Sleep(1500); return connect(f, changed); };
                            RecentOpened.TestReadDelay = 300;
                        }
                        DiskScan.Reset();
                        Note("\r\n## 창 " + size.Width + "×" + size.Height + " · 4칸 · 파일 300개씩" + (slow ? " · 느린 드라이브 흉내(목록 0.3초·기록 읽기 0.3초·디스크 0.8초·받은 파일 1.2초·감시 1.5초)" : kind == 2 ? " · 기록 읽기 1.5초 + 디스크 즉시" : ""));
                        Note("| 동작 | 누른 직후 멈춤 | 가장 긴 멈춤(가운데/최대) | 움직이는 동안 바쁜 합 | 프레임 수 | 가장 긴 프레임 간격 | 뒤 결과 반영 멈춤(가운데/최대) | 칸 크기 바뀜 | WM_PAINT | 판 다시 그림 |");
                        Note("|---|---|---|---|---|---|---|---|---|---|");
                        var opens = new List<Run1>(); var closes = new List<Run1>();
                        for (int i = 0; i < 5; i++)
                        {
                            DiskScan.Reset();
                            opens.Add(Measure(form, form.OpenToday)); Pump(kind > 0 ? 1500 : 200);
                            closes.Add(Measure(form, form.CloseToday)); Pump(kind > 0 ? 1500 : 200);
                        }
                        Report("열기", opens); Report("닫기", closes);
                        DiskScan.Roots = roots; DiskScan.Query = query; RecentArrivals.ScanOne = scanOne; FolderWatch.Connect = connect; RecentOpened.TestReadDelay = 0;
                    }
                    Motion.TestReduced = true;
                    DiskScan.Reset();
                    var a = new List<Run1>(); var b = new List<Run1>();
                    for (int i = 0; i < 5; i++) { a.Add(Measure(form, form.OpenToday)); b.Add(Measure(form, form.CloseToday)); }
                    Note("\r\n## 창 " + size.Width + "×" + size.Height + " · 효과 끔");
                    Note("| 동작 | 누른 직후 멈춤 | 가장 긴 멈춤(가운데/최대) | 바쁜 합 | 프레임 | 간격 | 뒤 결과 반영 멈춤 | 칸 크기 바뀜 | WM_PAINT | 판 다시 그림 |");
                    Note("|---|---|---|---|---|---|---|---|---|---|");
                    Report("열기", a); Report("닫기", b);
                    Motion.TestReduced = false;

                    if (File.Exists(Path.Combine(work, "profile.flag"))) { Profile(form); form.Close(); continue; }
                    Note("\r\n## 화면 스레드에서 도는 조각 하나씩(ms)");
                    var content = (Control)typeof(MainForm).GetField("content", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                    Note("방금 연 파일 기록 읽기(RecentOpened.List) " + Time(() => RecentOpened.List()).ToString("0.00"));
                    RecentArrivals.TestFolders = null;
                    Note("살필 폴더 고르기(RecentArrivals.Folders) " + Time(() => RecentArrivals.Folders(folders)).ToString("0.00"));
                    RecentArrivals.TestFolders = new[] { folders[0], folders[1] };
                    Note("드라이브 목록(DriveInfo.GetDrives) " + Time(() => DriveInfo.GetDrives()).ToString("0.00"));
                    int full = content.Width, margin = content.Margin.Right;
                    var split = new List<double>();
                    form.OpenToday(); Pump(1800);
                    for (int i = 0; i < 5; i++)
                    {
                        var t = Stopwatch.StartNew(); form.TestToday.Dock = DockStyle.None; form.PerformLayout(); form.Update(); Application.DoEvents(); split.Add(t.Elapsed.TotalMilliseconds);
                        Pump(300);
                        t.Restart(); form.TestToday.Dock = DockStyle.Right; form.PerformLayout(); form.Update(); Application.DoEvents(); split.Add(t.Elapsed.TotalMilliseconds);
                        Pump(300);
                    }
                    Note("칸 4개 너비 한 번 바꾸기(다시 배치+그리기) " + Median(split).ToString("0"));
                    Note("판 다시 배치(Rebuild) " + Time(() => form.TestToday.Rebuild()).ToString("0.00"));
                    Note("판 한 장 그리기 " + Time(() => Paint(form.TestToday)).ToString("0.0"));
                    form.CloseToday(); Pump(800);
                    form.Close();
                }
            }
            Check("재기 끝", true);
        }
    }
}
#endif
