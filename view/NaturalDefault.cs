// 이름순에서 숫자를 크기대로(1, 2, 10 · 1-1, 1-2) 항상 켠다.
// v1.18.2 고침: v1.18.1 은 '처음 한 번만 켬(naturalsort=done)'이었다. 그런데 칸칸은 켤 때 session.txt 의 naturalSort= 값을 다시 읽는다(LoadSession).
//   저장해 둔 설정(.kankan-settings)을 불러오면 그 안의 옛 session.txt(값 없음 = 꺼짐)로 바뀌고, done 표시 때문에 다시 켜지지 않아 1, 10, 2 로 섞였다.
// → 켤 때마다, 그리고 1초마다 Merge10.NaturalSort 를 보고 꺼져 있으면 켜고 다시 정렬한다. (naturalsort=0 이면 손대지 않음)
using System;
using System.Windows.Forms;

namespace KanKanView
{
    static class NaturalDefault
    {
        static Timer timer;
        static System.Reflection.FieldInfo field;

        public static void Install()
        {
            if (Prefs.Get("naturalsort", "") == "0") return;
            field = View.KK.GetType("KanKan.Merge10").GetField("NaturalSort", View.All);
            if (field == null) { View.Log("NaturalSort 없음"); return; }
            Ensure("켤 때");
            timer = new Timer { Interval = 1000 };
            timer.Tick += (s, e) => View.Try("NaturalSort", () => Ensure("다시 꺼져 있어서"));
            timer.Start();
        }

        static void Ensure(string why)
        {
            if ((bool)field.GetValue(null)) return;
            field.SetValue(null, true);
            try { View.Call(View.Main, "ResortForNaturalSort"); } catch (Exception e) { View.Log("natural resort: " + e.Message); }
            View.Log("이름순 숫자 크기대로 켬 (" + why + ")");
        }
    }
}
