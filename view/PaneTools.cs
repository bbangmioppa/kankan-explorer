// v1.32.0 칸 머리 [기능] 단추: v1.31.0의 새 기능 네 가지가 정하기 전에는 안 보여서 "빠졌나?" 싶던 것을 한곳에서 바로 켠다.
//  - 못 쓰는 것은 흐리게 두고 이유를 적는다. 누르기 전에는 아무것도 바뀌지 않는다.
//  - 설명이 없던 단추에는 커서를 대면 나오는 설명을 붙인다(Tips).
//  끄기: data\kankanview.txt 에 panetools=0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKanView
{
    static class PaneTools
    {
        public static bool Enabled { get { return Prefs.On("panetools") && (Deep.Enabled || DocTable.Enabled || Neighbor.Enabled || FormCopy.Enabled || Twins.Enabled || SameName.Enabled); } }
        static void Row(ContextMenuStrip m, string text, string tip, bool on, Action click)
        {
            var i = Menus.Add(m, text, click); i.ToolTipText = tip; i.Checked = on;
        }
        static string off;      // 방금 끈 모음: 안쪽 폴더에서 다시 켜면 그 모음으로 되돌린다
        public static ContextMenuStrip Build(Control pane)
        {
            var host = Live.Current(pane); var r = Live.All.FirstOrDefault(x => x.Host == host); var m = Menus.New(); if (r == null) { Menus.Add(m, "폴더를 열면 쓸 수 있어요", null); return m; }
            string here = View.Get(r.Box, "currentFolder") as string; bool real = here != null && !here.StartsWith("::"); var spot = real ? Hubs.Find(here) : null; bool hub = real && Hubs.Is(here);
            if (Deep.Enabled) Row(m, "속까지 펼쳐 보기  ·  안쪽 폴더 파일까지 한 목록에", "안쪽 폴더를 하나씩 열지 않아도, 들어 있는 파일을 모두 날짜순으로 보여 줘요. 파일은 옮기지 않아요. 다시 누르면 원래대로 돌아와요.", Deep.Is(r), real ? () => Deep.Press(pane) : (Action)null);
            if (Neighbor.Enabled)
            {
                string up = real ? Path.GetDirectoryName(Hubs.Trim(here)) : null; const string tip = "이 폴더와 나란히 있는 폴더들을 위로 단추 옆의 ‹ › 폴더 단추로 하나씩 넘겨 봐요.";
                if (real && off != null && Hubs.Trim(here).StartsWith(Hubs.Trim(off).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) up = off;
                var side = Neighbor.Of(pane); if (side != null && side.Tight && real) for (int k = 0; k < 2; k++) { int way = k; Row(m, (k == 0 ? "‹ " : "› ") + side.Say[k].Split('\n')[0], side.Say[k], false, side.Can[k] ? () => side.Press(way) : (Action)null); }      // 좁은 칸은 단추 대신 여기서
                if (spot != null) Row(m, "옆 폴더로 넘기기  ·  ‘" + Hubs.NameOf(spot.Hub) + "’ 사업 모음에서 빼기", tip + (DocTable.Enabled ? "\n끄면 이 묶음의 서류표 단추도 같이 사라져요." : "") + " 폴더와 파일은 그대로예요.", true, () => { off = spot.Hub; Neighbor.Choose(host, spot.Hub, false); });
                else if (hub && !Prefs.On("hubauto")) Row(m, "옆 폴더로 넘기기  ·  안쪽 폴더에 들어가면 ‹ ›가 보여요", tip, true, null);
                else if (Prefs.On("hubauto")) Row(m, "옆 폴더로 넘기기  ·  ‹ › 폴더 단추 보이기", tip + "\n‹ ›를 오른쪽 클릭하면 위 폴더를 넘기게 바꿀 수 있어요. 여기를 누르면 ‹ ›를 숨겨요.", true, () => { Prefs.Put("hubauto", "0"); Neighbor.Refresh(); });
                else if (real) Row(m, "옆 폴더로 넘기기  ·  ‹ › 폴더 단추 보이기", tip, false, () => { Prefs.Put("hubauto", "1"); Neighbor.Refresh(); });
                else Row(m, "옆 폴더로 넘기기  ·  주소 줄에 ‹ › 켜기", tip + (string.IsNullOrEmpty(up) ? "" : "\n켜면 ‘" + Hubs.NameOf(up) + "’ 안의 폴더들을 넘겨 봐요."), false, string.IsNullOrEmpty(up) ? (Action)null : () => { off = null; Neighbor.Choose(host, up, true); });
            }
            if (DocTable.Enabled)
            {
                const string tip = "이 폴더 바로 아래 폴더마다 착공계·준공계 같은 서류가 있는지 표로 보여 줘요. 있으면 날짜, 없으면 [없음]이에요. 볼 서류는 직접 정해요.";
                if (spot != null) Row(m, "서류표  ·  ‘" + Hubs.NameOf(spot.Hub) + "’ 폴더에서 볼 수 있어요", tip, false, null);
                else Row(m, "서류표  ·  폴더마다 서류가 있는지 표로 보기", tip, DocTable.Showing(r), !real ? (Action)null : () => { if (!Hubs.Is(here)) Neighbor.Choose(host, here, true); DocTable.Toggle(r); });
            }
            if (Twins.Enabled) Row(m, "똑같은 파일 찾기  ·  이름이 달라도 내용이 같은 파일 모으기", Twins.Tip, false, real ? () => Twins.Open(here) : (Action)null);
            if (SameName.Enabled) Row(m, "같은 이름 구별하기  ·  이름은 같고 내용이 다른 문서에 사업 이름 붙이기", SameName.Tip, false, real ? () => SameName.Open(here) : (Action)null);
            if (FormCopy.Enabled)
            {
                var rows = r.List.SelectedItems.Cast<ListViewItem>().ToList(); bool files = rows.Count > 0 && rows.All(i => View.Get(i, "Entry") is FileInfo) && !DocTable.Showing(r); var sel = files ? (string[])View.Call(r.Box, "SelectedPaths") : new string[0]; bool on = files && sel.All(FormCopy.Is);
                Row(m, !files ? "서식으로 표시  ·  파일을 먼저 골라 주세요" : on ? "서식 표시 지우기" : "서식으로 표시  ·  열 때 사본 만들기", "서식 파일을 실수로 덮어쓰지 않게, 열 때마다 사본을 만들어 열지 물어봐요.", on, files ? () => { FormCopy.Set(sel, !on); Neighbor.Say(host, on ? "서식 표시를 지웠어요 · 이제 바로 열려요" : "서식으로 표시했어요 · 열면 사본을 만들지 먼저 물어봐요"); } : (Action)null);
            }
            return m;
        }
        public static void Open(Control pane, Control at) { var m = Build(pane); m.Show(at, new Point(0, at.Height + 2)); }

        // ── 설명이 없는 단추 찾기(시험) ──
        public static string Bare()
        {
            var tips = (ToolTip)View.Get(View.Main, "Tip"); var l = new List<string>(); Walk(View.Main, tips, l); return string.Join("\r\n", l.Distinct().ToArray());
        }
        static void Walk(Control c, ToolTip tips, List<string> l)
        {
            foreach (Control x in c.Controls)
            {
                if (!x.Visible) continue; var s = x as ToolStrip;
                if (s != null) { foreach (ToolStripItem i in s.Items) if (i.Available && !(i is ToolStripSeparator)) l.Add("  줄 [" + i.Text + "] " + i.Name + " → " + (i.ToolTipText ?? "없음").Replace("\n", "/")); }
                else if (x is ButtonBase || x is TextBox || x is ComboBox || x.Cursor == Cursors.Hand) l.Add("  " + x.GetType().Name + " [" + x.Text + "] " + x.Name + " → " + (tips.GetToolTip(x).Length == 0 ? "없음 / " + x.AccessibleName : tips.GetToolTip(x).Replace("\n", "/")));
                Walk(x, tips, l);
            }
        }
    }
}
