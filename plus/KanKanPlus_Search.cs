// v1.4.2 파일 찾기 '이 폴더 안에서만' 속도 (item 636): 본체(KanKan.exe)가 한 줄로 훑기 시작하면 멈추게 하고
// 같은 자리에 여러 일꾼이 훑은 결과를 채움. 훑는 코드는 ..\KanKanFolderWalk.cs (본체 소스와 같음).
// 본체 모양이 다르면(필드를 못 찾으면) 아무것도 안 하고 원래대로 둠. C# 5 로만 씀.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using KanKan;

namespace KanKanPlus
{
    static class FastSearch
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        static object last;
        internal static int Taken;   // 점검용: 대신 훑은 횟수

        internal static void Install() { Application.Idle += OnIdle; }

        static void OnIdle(object sender, EventArgs e)
        {
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    if (f.GetType().Name != "SearchWindow") continue;
                    FieldInfo field = f.GetType().GetField("scan", All);
                    object scan = field == null ? null : field.GetValue(f);
                    if (scan == null || scan == last) continue;
                    last = scan;
                    TakeOver(f, field, scan);
                }
            }
            catch (Exception ex) { Application.Idle -= OnIdle; Plus.Log("FastSearch: " + ex.Message); }
        }

        static FieldInfo Need(Type type, string name)
        {
            FieldInfo f = type.GetField(name, All);
            if (f == null) throw new MissingFieldException(type.Name, name);
            return f;
        }

        static void TakeOver(Form window, FieldInfo current, object scan)
        {
            Type type = scan.GetType();
            FieldInfo folder = Need(type, "Folder"), snapshot = Need(type, "snapshot"), seen = Need(type, "seen"),
                failed = Need(type, "failed"), done = Need(type, "done"), stopped = Need(type, "stopped"), finished = Need(type, "Finished");
            if ((bool)done.GetValue(scan)) return;
            Type entry = snapshot.FieldType.GetElementType();
            ConstructorInfo create = entry.GetConstructor(All, null, new[] { typeof(string), typeof(long), typeof(DateTime) }, null);
            MethodInfo link = type.Assembly.GetType("KanKan.ZipWork").GetMethod("IsLink", All);
            int limit = (int)Need(type, "Limit").GetRawConstantValue();
            var isLink = (Func<DirectoryInfo, bool>)Delegate.CreateDelegate(typeof(Func<DirectoryInfo, bool>), link);
            if (create == null) throw new MissingMethodException(entry.Name, ".ctor");

            stopped.SetValue(scan, true);   // 본체의 한 줄 훑기는 여기서 끝
            Taken++;
            // 사용자가 다른 폴더를 고르거나 창을 닫으면 그만둠
            Func<bool> stop = () => window.IsDisposed || current.GetValue(window) != scan;
            var worker = new Thread(delegate()
            {
                try
                {
                    var found = new List<object>();
                    int misses = 0;
                    DateTime publishAt = DateTime.UtcNow.AddMilliseconds(300);
                    Action publish = delegate
                    {
                        Array items = Array.CreateInstance(entry, found.Count);
                        for (int i = 0; i < found.Count; i++) items.SetValue(found[i], i);
                        snapshot.SetValue(scan, items);
                    };
                    var walk = new FolderWalk<object>(limit, stop, (path, size, time) => create.Invoke(new object[] { path, size, time }), isLink);
                    walk.Run((string)folder.GetValue(scan), found, failures =>
                    {
                        misses += failures;
                        failed.SetValue(scan, misses);
                        seen.SetValue(scan, found.Count);
                        if (DateTime.UtcNow < publishAt) return;
                        publish();
                        publishAt = DateTime.UtcNow.AddMilliseconds(Math.Max(500, found.Count / 200));
                    });
                    if (stop()) return;
                    publish();
                    seen.SetValue(scan, found.Count);
                    finished.SetValue(scan, DateTime.UtcNow);
                    done.SetValue(scan, true);
                }
                catch (Exception ex) { Plus.Log("FastSearch: " + ex.Message); done.SetValue(scan, true); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }
    }
}
