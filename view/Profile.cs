// 시험용(환경변수 KANKAN_VIEW_PROFILE=초 가 있을 때만): 켤 때 화면 쓰레드가 무엇을 하느라 바쁜지 50ms마다 엿보고
// data\kankanview_profile.txt 에 많이 걸린 곳 순서로 적는다.
#pragma warning disable 618
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace KanKanView
{
    static class Profile
    {
        static Thread ui;
        public static void Start()
        {
            string v = Environment.GetEnvironmentVariable("KANKAN_VIEW_PROFILE");
            int secs; if (string.IsNullOrEmpty(v) || !int.TryParse(v, out secs)) return;
            ui = Thread.CurrentThread;
            new Thread(() => Run(secs)) { IsBackground = true, Name = "KanKanView.profile" }.Start();
        }

        static void Run(int secs)
        {
            var sw = Stopwatch.StartNew();
            var top = new Dictionary<string, int>(); var leaf = new Dictionary<string, int>(); var timeline = new StringBuilder();
            int n = 0; int step = 50; int.TryParse(Environment.GetEnvironmentVariable("KANKAN_VIEW_PROFILE_MS") ?? "50", out step); var raw = new StringBuilder(); double born = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;
            while (sw.Elapsed.TotalSeconds < secs)
            {
                Thread.Sleep(step);
                StackTrace st = null;
                try { ui.Suspend(); try { st = new StackTrace(ui, false); } finally { ui.Resume(); } } catch { continue; }
                n++;
                var frames = st.GetFrames() ?? new StackFrame[0];
                var names = frames.Select(f => { var m = f.GetMethod(); return m == null ? "?" : (m.DeclaringType == null ? "" : m.DeclaringType.FullName) + "::" + m.Name; }).ToList();
                bool idle = names.Count > 0 && names.Take(4).Any(x => x.Contains("RunMessageLoop") || x.Contains("FPushMessageLoop") || x.Contains("WaitMessage") || x.Contains("DispatchMessage") || x.Contains("GetMessage") || x.Contains("PeekMessage"));
                string mine = names.FirstOrDefault(x => x.StartsWith("KanKan") ) ?? "(칸칸 밖) " + names.FirstOrDefault();
                string key = idle && names.Count < 12 ? "(쉬는 중)" : mine;
                top[key] = (top.ContainsKey(key) ? top[key] : 0) + 1;
                foreach (var x in names.Where(x => x.StartsWith("KanKan")).Distinct()) leaf[x] = (leaf.ContainsKey(x) ? leaf[x] : 0) + 1;
                raw.AppendLine((born + sw.Elapsed.TotalSeconds).ToString("0.000") + "\t" + string.Join(" < ", names.Take(3).Concat(names.Skip(3).Where(x => x.StartsWith("KanKan"))).ToArray())); timeline.AppendLine(string.Format("{0,6:0.00}s {1}", sw.Elapsed.TotalSeconds, key));
            }
            var sb = new StringBuilder();
            File.WriteAllText(Path.Combine(View.DataDir, "kankanview_stacks.txt"), raw.ToString(), Encoding.UTF8); sb.AppendLine("샘플 " + n + "개 (50ms 간격). 맨 안쪽 칸칸 함수:");
            foreach (var p in top.OrderByDescending(p => p.Value).Take(25)) sb.AppendLine(string.Format("{0,4}  {1}", p.Value, p.Key));
            sb.AppendLine(); sb.AppendLine("쌓인 곳(포함):");
            foreach (var p in leaf.OrderByDescending(p => p.Value).Take(40)) sb.AppendLine(string.Format("{0,4}  {1}", p.Value, p.Key));
            sb.AppendLine(); sb.AppendLine("시간 순서:"); sb.Append(timeline);
            try { Directory.CreateDirectory(View.DataDir); File.WriteAllText(Path.Combine(View.DataDir, "kankanview_profile.txt"), sb.ToString(), Encoding.UTF8); } catch { }
        }
    }
}
