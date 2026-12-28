using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace KanKanView
{
    // v1.24.0 공유폴더 색인(KanKanEdge 의 activeedge-net-index.bin)도 PC 색인과 같은 규칙으로 원드라이브 밖에 둔다.
    // 칸칸 폴더가 원드라이브 밖이면 아무것도 안 바꾼다. KanKanEdge 는 자리를 바꿀 길이 없어, data 에 같은 이름의 빈 폴더(….bin.tmp)를 두어 거기에는 못 쓰게 하고 여기서 대신 읽고 쓴다. 옛 색인은 지우지 않는다.
    static class NetIndex
    {
        const string File_ = "activeedge-net-index.bin"; static Type net; static string where = "";
        public static void Install()
        {
            var edge = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "KanKanEdge"); if (edge == null) return; net = edge.GetType("KanKanEdge.NetSearch"); if (net == null || !(bool)Field("Enabled")) return;
            new Thread(() => { try { Work(); } catch (Exception e) { View.Log("공유폴더 색인: " + e); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "KanKanView.netindex" }.Start();
        }
        static object Field(string n) { return net.GetField(n, View.All).GetValue(null); }
        static void Put(string n, object v) { net.GetField(n, View.All).SetValue(null, v); }
        static void Work()
        {
            var places = View.KK.GetType("KanKan.SearchPlaces"); string old = (string)net.GetProperty("CachePath", View.All).GetValue(null, null);
            string pc = (string)View.Call(places, "MovedIndexPath", Path.GetDirectoryName(old), View.Call(places, "OneDriveRoots"), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)); if (pc == null) return;      // 원드라이브 밖
            string now = Path.Combine(Path.GetDirectoryName(pc), File_); where = now; string wall = old + ".tmp"; if (!File.Exists(wall)) Directory.CreateDirectory(wall);
            bool had = File.Exists(old); if (!File.Exists(now) && had) File.Copy(old, now);
            if (!(bool)View.Call(net, "Init")) return;
            if (had) for (int i = 0; i < 120 && (int)Field("netVersion") == 0; i++) Thread.Sleep(500);                          // KanKanEdge 가 옛 색인을 다 올린 다음에 덮음
            if (File.Exists(now) && !(bool)Field("scanning")) { try { View.Call(net, "Publish", Read(now), true); Put("lastScan", File.GetLastWriteTime(now)); View.Log("공유폴더 색인: 원드라이브 밖에서 읽음"); } catch (Exception e) { View.Log("공유폴더 색인 읽기: " + e.Message); } }
            var seen = (DateTime)Field("lastScan");
            while (true)
            {
                Thread.Sleep(2000); if ((bool)Field("scanning")) continue; var at = (DateTime)Field("lastScan"); if (at == seen) continue; seen = at;
                if ((bool)Field("stop") && !(bool)Field("capped")) continue;                                                      // 도중에 멈춘 것은 저장하지 않음
                try { Save(now, (Array)Field("netArray")); View.Log("공유폴더 색인: 원드라이브 밖에 저장"); } catch (Exception e) { View.Log("공유폴더 색인 저장: " + e.Message); }
            }
        }
        static IList Read(string path)
        {
            var make = (System.Reflection.ConstructorInfo)Field("entryCtor"); var list = new List<object>();
            using (var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8)) { if (r.ReadInt32() != 1) throw new Exception("모르는 형식"); int n = r.ReadInt32(); for (int i = 0; i < n; i++) { string p = r.ReadString(); long size = r.ReadInt64(), t = r.ReadInt64(); list.Add(make.Invoke(new object[] { p, size, t == 0 ? DateTime.MinValue : DateTime.FromBinary(t) })); } }
            return list;
        }
        static void Save(string path, Array all)
        {
            var type = (Type)Field("entryType"); var p = type.GetField("Path"); var size = type.GetField("Size"); var time = type.GetField("ModifiedUtc"); string tmp = path + ".new";
            using (var w = new BinaryWriter(File.Create(tmp), Encoding.UTF8)) { w.Write(1); w.Write(all.Length); foreach (object e in all) { w.Write((string)p.GetValue(e)); w.Write((long)size.GetValue(e)); var t = (DateTime)time.GetValue(e); w.Write(t == DateTime.MinValue ? 0L : t.ToBinary()); } }
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
        public static string TestState() { return "자리=" + where + " 개수=" + (net == null || Field("netArray") == null ? -1 : ((Array)Field("netArray")).Length) + " 훑는중=" + Field("scanning") + " 마지막=" + Field("lastScan"); }
    }
}