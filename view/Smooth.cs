// v1.34.3: 움직임 효과를 매끄럽게. 되돌리기: data\kankanview.txt 에 smoothfx=0
//  본체의 움직임 시계는 24ms 인데 윈도우가 16ms 단위로 끊어 실제로는 32ms(1초에 30장쯤)로 그렸다 → 15ms 로 바꿔 화면 주기(1초에 60장쯤)에 맞춘다.
//  움직이는 동안만 돌고, 걸리는 시간(0.2~0.4초)과 모양은 그대로다. 시계는 본체가 움직임마다 새로 만들므로, 첫 신호가 왔을 때 바꾼다.
using System;
using System.Linq.Expressions;
using System.Windows.Forms;

namespace KanKanView
{
    sealed class Smooth : IMessageFilter
    {
        readonly Func<Timer> clock; Timer seen; public static int Changed;
        Smooth(Func<Timer> c) { clock = c; }
        public static void Install()
        {
            if (!Prefs.On("smoothfx")) return;
            var f = Live.Kind("FxRun").GetField("shared", View.All); if (f == null || f.FieldType != typeof(Timer)) return;
            Application.AddMessageFilter(new Smooth(Expression.Lambda<Func<Timer>>(Expression.Field(null, f)).Compile()));
        }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x113) return false;       // WM_TIMER
            var t = clock(); if (t == null || t == seen) return false;
            seen = t; if (t.Interval == 24) { t.Interval = 15; Changed++; }
            return false;
        }
    }
}