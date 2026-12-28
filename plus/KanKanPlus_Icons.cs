// v1.4 파일 종류별 아이콘 (item 605·608): 칸칸 화면에서만 바뀜. Windows 아이콘·연결 프로그램·레지스트리는 건드리지 않음.
// 그림은 모두 여기서 직접 그림. 고른 값은 data\kankanplus.txt 에 남음. C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace KanKanPlus
{
    // '아이콘·색' 설정 값 (없으면 켜짐 · 아이콘은 채움 네모)
    static class Look
    {
        public static bool FuncBar { get { return Prefs.Value("funcbar", "1") != "0"; } }
        public static bool PaneColor { get { return Prefs.Value("panecolor", "1") != "0"; } }
        public static bool PreviewBar { get { return Prefs.Value("previewbuttons", "1") != "0"; } }
        public static bool Dashboard { get { return Prefs.Value("newlayout", "1") != "0"; } }
        public static bool Filled { get { return Prefs.Value("filledicons", "1") != "0"; } }
        public static int Style(string id)
        {
            int v;
            if (!Filled) return 0;
            return int.TryParse(Prefs.Value("icon_" + id, "1"), out v) && v >= 0 && v <= 3 ? v : 1;
        }
    }

    sealed class Kind_
    {
        public string Id, Name, Glyph;
        public int Rgb;
        public string[] Ext;   // 비어 있으면 폴더
        public Color Color { get { return System.Drawing.Color.FromArgb(255, System.Drawing.Color.FromArgb(Rgb)); } }
    }

    static class Icons
    {
        public static readonly string[] StyleNames = { "원래대로", "채움 네모", "채움 동그라미", "채움 서류" };

        public static readonly Kind_[] Kinds = {
            K("folder", "폴더", "folder", 0xC18A00),
            K("hwp", "한글", "han", 0x2477BD, ".hwp", ".hwpx"),
            K("xls", "엑셀·표", "sheet", 0x1C8C5E, ".xls", ".xlsx", ".xlsm", ".csv"),
            K("pdf", "PDF", "pdf", 0xD9443B, ".pdf"),
            K("ppt", "PPT", "slide", 0xD2662A, ".ppt", ".pptx", ".pps", ".ppsx"),
            K("image", "그림", "image", 0x8A5BD6, ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic"),
            K("zip", "압축", "zip", 0x8B6F47, ".zip", ".7z", ".rar", ".alz", ".egg", ".tar", ".gz"),
            K("video", "영상", "play", 0xC4467E, ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".m4v", ".flv")
        };
        static Kind_ K(string id, string name, string glyph, int rgb, params string[] ext)
        {
            return new Kind_ { Id = id, Name = name, Glyph = glyph, Rgb = rgb, Ext = ext };
        }

        public static Kind_ Of(string path, bool folder)
        {
            if (folder) return Kinds[0];
            string e = System.IO.Path.GetExtension(path).ToLowerInvariant();
            return Kinds.FirstOrDefault(k => k.Ext.Contains(e));
        }

        public static Bitmap Make(Kind_ k, int style, int size)
        {
            Bitmap b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b)) Tile(g, new RectangleF(0, 0, size, size), style, k.Glyph, k.Color);
            return b;
        }

        // 색 바탕(네모·동그라미·서류) + 흰 그림
        public static void Tile(Graphics g, RectangleF r, int style, string glyph, Color color)
        {
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 16f, r.Height / 16f);   // 아래 좌표는 16×16 기준
            RectangleF inner = new RectangleF(2.8f, 2.8f, 10.4f, 10.4f);
            using (SolidBrush fill = new SolidBrush(color))
            {
                if (style == 2) { g.FillEllipse(fill, 0, 0, 16, 16); inner = new RectangleF(3.2f, 3.2f, 9.6f, 9.6f); }
                else if (style == 3)
                {
                    g.FillPolygon(fill, new[] { new PointF(1.5f, 0), new PointF(10.5f, 0), new PointF(14.5f, 4), new PointF(14.5f, 16), new PointF(1.5f, 16) });
                    using (SolidBrush fold = new SolidBrush(Color.FromArgb(120, Color.White)))
                        g.FillPolygon(fold, new[] { new PointF(10.5f, 0), new PointF(14.5f, 4), new PointF(10.5f, 4) });
                    inner = new RectangleF(3.3f, 5, 9.4f, 9.4f);
                }
                else using (GraphicsPath p = Pal.Round(new RectangleF(0, 0, 16, 16), 3.6f)) g.FillPath(fill, p);
            }
            g.TranslateTransform(inner.X, inner.Y);
            g.ScaleTransform(inner.Width / 10f, inner.Height / 10f);   // 그림 좌표는 10×10 기준
            Glyph(g, glyph, Color.White, color);
            g.Restore(st);
        }

        static void Glyph(Graphics g, string name, Color ink, Color back)
        {
            using (SolidBrush b = new SolidBrush(ink))
            using (SolidBrush hole = new SolidBrush(back))
            using (Pen p = new Pen(ink, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (name)
                {
                    case "folder": g.FillPolygon(b, P(0, 1.5f, 3.8f, 1.5f, 5, 3, 10, 3, 10, 9, 0, 9)); break;
                    case "newfolder":
                        g.FillPolygon(b, P(0, 1.5f, 3.8f, 1.5f, 5, 3, 10, 3, 10, 9, 0, 9));
                        using (Pen q = new Pen(back, 1.3f)) { g.DrawLine(q, 5, 4.2f, 5, 7.8f); g.DrawLine(q, 3.2f, 6, 6.8f, 6); }
                        break;
                    case "han": Letter(g, "한", b, 10.2f); break;
                    case "pdf": Letter(g, "P", b, 11.5f); break;
                    case "sheet":
                        g.DrawRectangle(p, 0.7f, 1.2f, 8.6f, 7.6f);
                        g.DrawLine(p, 0.7f, 4, 9.3f, 4); g.DrawLine(p, 0.7f, 6.4f, 9.3f, 6.4f); g.DrawLine(p, 4, 1.2f, 4, 8.8f);
                        break;
                    case "slide":
                        g.FillRectangle(b, 0.4f, 1, 9.2f, 6.2f);
                        g.FillRectangle(hole, 2.2f, 4, 1.4f, 2); g.FillRectangle(hole, 4.3f, 2.4f, 1.4f, 3.6f); g.FillRectangle(hole, 6.4f, 3.2f, 1.4f, 2.8f);
                        g.DrawLine(p, 5, 7.4f, 5, 9.2f);
                        break;
                    case "image":
                        g.FillEllipse(b, 6.2f, 0.8f, 2.6f, 2.6f);
                        g.FillPolygon(b, P(0, 9.2f, 3.4f, 3.8f, 5.6f, 7, 7, 5.4f, 10, 9.2f));
                        break;
                    case "zip":
                        g.DrawRectangle(p, 1.2f, 0.6f, 7.6f, 8.8f);
                        for (int i = 0; i < 4; i++) g.FillRectangle(b, i % 2 == 0 ? 3.6f : 5, 1.2f + i * 1.5f, 1.4f, 1.5f);
                        g.FillRectangle(b, 3.6f, 7, 2.8f, 1.8f);
                        break;
                    case "play": g.FillPolygon(b, P(2.2f, 0.8f, 9.4f, 5, 2.2f, 9.2f)); break;
                    case "send":
                        g.DrawLine(p, 0.8f, 5, 8.6f, 5); g.DrawLines(p, P(5.6f, 1.8f, 8.8f, 5, 5.6f, 8.2f));
                        break;
                    case "move":
                        g.DrawLine(p, 0.8f, 1.2f, 0.8f, 8.8f); g.DrawLine(p, 3, 5, 9, 5); g.DrawLines(p, P(6.2f, 2, 9.2f, 5, 6.2f, 8));
                        break;
                    case "pen":
                        g.FillPolygon(b, P(0.6f, 9.4f, 1.4f, 6.6f, 6.8f, 1.2f, 8.8f, 3.2f, 3.4f, 8.6f));
                        g.DrawLine(p, 7.6f, 1, 9, 2.4f);
                        break;
                    case "compare":
                        g.DrawLine(p, 2.8f, 9, 2.8f, 1.4f); g.DrawLines(p, P(0.8f, 3.4f, 2.8f, 1.2f, 4.8f, 3.4f));
                        g.DrawLine(p, 7.2f, 1, 7.2f, 8.6f); g.DrawLines(p, P(5.2f, 6.6f, 7.2f, 8.8f, 9.2f, 6.6f));
                        break;
                    case "copy": g.DrawRectangle(p, 0.8f, 2.8f, 5.6f, 6.4f); g.DrawLines(p, P(3.4f, 0.8f, 9.2f, 0.8f, 9.2f, 7)); break;
                    case "trash":
                        g.DrawLine(p, 0.8f, 2.2f, 9.2f, 2.2f); g.DrawLine(p, 3.6f, 0.8f, 6.4f, 0.8f);
                        g.DrawLines(p, P(2, 2.4f, 2.6f, 9.2f, 7.4f, 9.2f, 8, 2.4f));
                        break;
                    case "paste": g.DrawRectangle(p, 1.2f, 1.8f, 7.6f, 7.4f); g.FillRectangle(b, 3.2f, 0.6f, 3.6f, 2.4f); g.DrawLine(p, 3, 5.2f, 7, 5.2f); g.DrawLine(p, 3, 7.2f, 6, 7.2f); break;
                    case "print": g.DrawRectangle(p, 0.8f, 3.6f, 8.4f, 3.8f); g.DrawRectangle(p, 2.6f, 0.8f, 4.8f, 2.8f); g.FillRectangle(b, 2.6f, 6.2f, 4.8f, 2.8f); break;
                    case "tail": Letter(g, "T", b, 11.5f); break;
                    case "pdfdown": g.DrawRectangle(p, 1.6f, 0.6f, 6.8f, 8.8f); g.DrawLine(p, 5, 2.4f, 5, 6.4f); g.DrawLines(p, P(3.2f, 4.8f, 5, 6.7f, 6.8f, 4.8f)); break;
                    case "more": g.FillEllipse(b, 0.4f, 4f, 2f, 2f); g.FillEllipse(b, 4f, 4f, 2f, 2f); g.FillEllipse(b, 7.6f, 4f, 2f, 2f); break;
                    case "open": g.DrawLines(p, P(4, 1, 0.8f, 1, 0.8f, 9.2f, 9, 9.2f, 9, 6)); g.DrawLine(p, 4.6f, 5.4f, 9, 1); g.DrawLines(p, P(5.6f, 0.9f, 9.1f, 0.9f, 9.1f, 4.4f)); break;
                }
            }
        }
        static PointF[] P(params float[] v)
        {
            PointF[] a = new PointF[v.Length / 2];
            for (int i = 0; i < a.Length; i++) a[i] = new PointF(v[i * 2], v[i * 2 + 1]);
            return a;
        }
        static void Letter(Graphics g, string s, Brush b, float em)
        {
            using (Font f = new Font("맑은 고딕", em, FontStyle.Bold, GraphicsUnit.Pixel))
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddString(s, f.FontFamily, (int)FontStyle.Bold, em, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF box = path.GetBounds();
                using (Matrix m = new Matrix()) { m.Translate(5 - box.X - box.Width / 2, 5 - box.Y - box.Height / 2); path.Transform(m); }
                g.FillPath(b, path);
            }
        }

        // ───── 목록·폴더 나무에 입히기 ─────
        const string Mark = "kkplus.mark";
        static readonly Dictionary<ImageList, string> applied = new Dictionary<ImageList, string>();
        static readonly Dictionary<Control, Dictionary<string, Bitmap>> big = new Dictionary<Control, Dictionary<string, Bitmap>>();

        static string State { get { return string.Join("", Kinds.Select(k => Look.Style(k.Id).ToString()).ToArray()); } }

        public static void Sync()
        {
            foreach (Control c in Ui.AllControls(Plus.Main))
            {
                string type = c.GetType().Name;
                if (type == "FileRows") { List(c, (ImageList)Plus.Get(c, "icons")); Big(c); }
            }
            foreach (Form f in Application.OpenForms)
            {
                if (f.GetType().Name == "ZipBrowser") List(f, (ImageList)Plus.Get(f, "icons"));
                else if (f.GetType().Name == "SearchWindow") Search(f);
            }
            Tree();
        }

        static Image Original(string ext, bool folder)
        {
            using (Icon icon = (Icon)Plus.Call(Plus.KK.GetType("KanKan.Native"), "FileTypeIcon", ext, folder))
                return (icon ?? SystemIcons.Application).ToBitmap();
        }

        static void List(Control owner, ImageList icons)
        {
            if (icons == null) return;
            string state = State + "|" + icons.ImageSize.Width, had;
            bool known = applied.TryGetValue(icons, out had);
            if (known && had == state && icons.Images.ContainsKey(Mark)) return;
            if (!known && Kinds.All(k => Look.Style(k.Id) == 0)) return;   // 모두 원래면 손대지 않음
            IntPtr handle = icons.Handle;
            foreach (Kind_ k in Kinds)
            {
                int style = Look.Style(k.Id);
                foreach (string ext in k.Ext.Length == 0 ? new[] { "" } : k.Ext)
                {
                    string key = k.Ext.Length == 0 ? "<folder>" : "type" + ext;
                    int at = icons.Images.IndexOfKey(key);
                    if (style == 0 && (at < 0 || !known)) continue;
                    Image img = style == 0 ? Original(ext, k.Ext.Length == 0) : Make(k, style, icons.ImageSize.Width);
                    if (at < 0) icons.Images.Add(key, img); else icons.Images[at] = img;
                    img.Dispose();
                }
            }
            if (!icons.Images.ContainsKey(Mark)) using (Bitmap dot = new Bitmap(icons.ImageSize.Width, icons.ImageSize.Height)) icons.Images.Add(Mark, dot);
            applied[icons] = state;
            foreach (Control c in Ui.AllControls(owner)) if (c is ListView) c.Invalidate();
            owner.Invalidate(true);
        }

        // 큰 아이콘·타일 보기: 그림·영상은 실제 썸네일 그대로, 나머지는 고른 아이콘
        static void Big(Control rows)
        {
            ListView list = Plus.Get(rows, "list") as ListView;
            if (list == null) return;
            var thumbs = Plus.Get(rows, "thumbs") as Dictionary<string, Bitmap>;
            var pending = Plus.Get(rows, "thumbPending") as Dictionary<string, ListViewItem>;
            if (thumbs == null || pending == null) return;
            string look = Convert.ToString(Plus.Get(rows, "look"));
            bool large = list.View == View.LargeIcon || look == "Tiles" || look == "Content";
            Dictionary<string, Bitmap> mine;
            if (!big.TryGetValue(rows, out mine)) big[rows] = mine = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            string state = State;
            if (mine.Count > 0 && Convert.ToString(rows.Tag) != state)
            {
                // 설정이 바뀜: 내가 넣은 것만 빼서 다시 만들게
                foreach (var pair in mine) { Bitmap b; if (thumbs.TryGetValue(pair.Key, out b) && b == pair.Value) { thumbs.Remove(pair.Key); b.Dispose(); } }
                mine.Clear();
                list.Invalidate();
            }
            rows.Tag = state;
            if (!large) return;
            int size = (int)Plus.Get(rows, "thumbSize"), changed = 0;
            foreach (ListViewItem item in list.Items)
            {
                string path = item.Tag as string;
                if (path == null) continue;
                Kind_ k = Of(path, item.ImageKey == "<folder>");
                if (k == null || k.Id == "image" || k.Id == "video" || Look.Style(k.Id) == 0) continue;
                Bitmap now;
                thumbs.TryGetValue(path, out now);
                Bitmap ours;
                if (mine.TryGetValue(path, out ours) && ours == now) continue;
                Bitmap made = Make(k, Look.Style(k.Id), size);
                if (now != null) now.Dispose();
                thumbs[path] = made;
                mine[path] = made;
                pending.Remove(path);
                changed++;
            }
            if (changed > 0) list.Invalidate();
        }

        // PC 전체 검색 결과의 아이콘 (확장자별 그림 모음에 내 그림을 넣거나 뺌)
        static readonly HashSet<Bitmap> searchMine = new HashSet<Bitmap>();
        static void Search(Form window)
        {
            var cache = Plus.Get(window, "iconCache") as Dictionary<string, Bitmap>;
            if (cache == null) return;
            bool changed = false;
            foreach (Kind_ k in Kinds)
            {
                int style = Look.Style(k.Id);
                foreach (string key in k.Ext.Length == 0 ? new[] { "<folder>" } : k.Ext)
                {
                    Bitmap now;
                    bool has = cache.TryGetValue(key, out now), ours = has && now != null && searchMine.Contains(now);
                    if (style == 0) { if (ours) { cache.Remove(key); searchMine.Remove(now); changed = true; } continue; }
                    if (ours && Convert.ToString(now.Tag) == style.ToString()) continue;
                    if (ours) searchMine.Remove(now);
                    Bitmap made = Make(k, style, Math.Max(16, (int)(16 * window.DeviceDpi / 96f)));
                    made.Tag = style.ToString();
                    cache[key] = made;
                    searchMine.Add(made);
                    changed = true;
                }
            }
            if (changed) window.Invalidate(true);
        }

        static void Tree()
        {
            TreeView tree = Plus.Get(Plus.Main, "tree") as TreeView;
            ImageList icons = Plus.Get(Plus.Main, "treeIcons") as ImageList;
            if (tree == null || icons == null) return;
            int at = icons.Images.IndexOfKey("folder");
            if (at < 0) return;
            string state = Look.Style("folder") + "|" + icons.ImageSize.Width, had;
            bool known = applied.TryGetValue(icons, out had);
            if (known && had == state && icons.Images.ContainsKey(Mark)) return;
            int style = Look.Style("folder");
            if (style == 0 && !known) return;
            Image img;
            if (style == 0)
            {
                using (Icon icon = (Icon)Plus.Call(Plus.KK.GetType("KanKan.Native"), "FileTypeIcon", "", true)) img = (icon ?? SystemIcons.Application).ToBitmap();
            }
            else img = Make(Kinds[0], style, icons.ImageSize.Width);
            icons.Images[at] = img;
            img.Dispose();
            if (!icons.Images.ContainsKey(Mark)) using (Bitmap dot = new Bitmap(icons.ImageSize.Width, icons.ImageSize.Height)) icons.Images.Add(Mark, dot);
            applied[icons] = state;
            tree.Invalidate();
        }
    }

    // ───────────────────────────── '아이콘·색' 설정 창 ─────────────────────────────
    sealed class LookDialog : Form
    {
        public const string Title = "아이콘·색 설정";
        readonly Dictionary<string, RadioButton[]> picks = new Dictionary<string, RadioButton[]>();
        readonly CheckBox layout, filled, bar, pane, preview;

        public static void Open(IWin32Window owner)
        {
            using (LookDialog d = new LookDialog()) d.ShowDialog(owner);
        }

        public LookDialog()
        {
            float k = Plus.Main.DeviceDpi / 96f;
            Func<int, int> S = v => (int)(v * k);
            Text = Title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = Plus.Main.Font;
            ToolTip tip = new ToolTip { AutoPopDelay = 15000 };
            SkinEverywhere.PaintTip(tip);

            int y = S(12);
            Label help = new Label { Left = S(16), Top = y, Width = S(640), Height = S(40),
                Text = "종류가 한눈에 안 들어올 때 고르세요. 칸칸 안에서만 바뀌고, Windows의 아이콘·연결 프로그램은 그대로예요." };
            Controls.Add(help);
            y += S(44);
            foreach (Kind_ kind in Icons.Kinds)
            {
                Panel row = new Panel { Left = S(16), Top = y, Width = S(640), Height = S(34) };
                Label name = new Label { Text = kind.Name, Left = 0, Top = S(8), Width = S(76), Height = S(20) };
                tip.SetToolTip(name, kind.Ext.Length == 0 ? "폴더 아이콘" : string.Join(" ", kind.Ext));
                row.Controls.Add(name);
                RadioButton[] r = new RadioButton[4];
                for (int i = 0; i < 4; i++)
                {
                    Image img = i == 0 ? Win(kind) : Icons.Make(kind, i, S(20));
                    r[i] = new RadioButton { Text = Icons.StyleNames[i], Image = img, Left = S(80) + i * S(140), Top = S(3), Width = S(134), Height = S(28),
                        Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, TextImageRelation = TextImageRelation.ImageBeforeText,
                        TextAlign = ContentAlignment.MiddleLeft, ImageAlign = ContentAlignment.MiddleLeft, Tag = i };
                    int saved;
                    r[i].Checked = (int.TryParse(Prefs.Value("icon_" + kind.Id, "1"), out saved) && saved >= 0 && saved <= 3 ? saved : 1) == i;
                    r[i].CheckedChanged += delegate { Paint_(r); };
                    row.Controls.Add(r[i]);
                }
                picks[kind.Id] = r;
                Controls.Add(row);
                y += S(36);
            }
            y += S(4);
            string[] all = { "모두 원래대로", "모두 채움 네모", "모두 채움 동그라미", "모두 채움 서류" };
            for (int i = 0; i < 4; i++)
            {
                int style = i;
                Button b = new Button { Text = all[i], Left = S(96) + i * S(140), Top = y, Width = S(134), Height = S(28), FlatStyle = FlatStyle.Flat };
                b.Click += delegate { foreach (RadioButton[] r in picks.Values) r[style].Checked = true; };
                Controls.Add(b);
            }
            y += S(40);
            layout = Check("새 배치 (위 도구줄 1층 · 왼쪽 즐겨찾기와 드라이브 남은 공간 · 오른쪽 미리보기 · 끄면 예전 모양)", Look.Dashboard, ref y, S);
            filled = Check("채움 아이콘 (위에서 고른 모양을 써요 · 끄면 Windows 원래 아이콘)", Look.Filled, ref y, S);
            bar = Check("아래 기능 줄 보이기 (복사·이동·새 폴더 같은 일을 마우스로 바로 할 때)", Look.FuncBar, ref y, S);
            pane = Check("칸마다 색 다르게 (여러 칸을 열고 어느 칸인지 바로 알고 싶을 때 · 1번 칸은 스킨 색)", Look.PaneColor, ref y, S);
            preview = Check("미리보기 아래 단추 보이기 (파일을 보고 바로 열기·복사할 때)", Look.PreviewBar, ref y, S);
            y += S(10);
            Button cancel = new Button { Text = "취소", Left = S(448), Top = y, Width = S(100), Height = S(32), FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
            Button save = new Button { Text = "저장", Left = S(556), Top = y, Width = S(100), Height = S(32), FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.OK, Name = "kkplusSave" };
            save.Click += delegate { Save(); };
            Controls.Add(cancel);
            Controls.Add(save);
            AcceptButton = save; CancelButton = cancel;
            ClientSize = new Size(S(672), y + S(44));

            try { Plus.Call(Plus.KK.GetType("KanKan.MainForm"), "ApplySkinTo", (Control)this); }
            catch (Exception e) { Plus.Log("아이콘 창 스킨: " + e.Message); }
            foreach (RadioButton[] r in picks.Values) Paint_(r);
            save.BackColor = Pal.C("Accent"); save.ForeColor = Pal.Ink(Pal.C("Accent"));
            help.ForeColor = Pal.C("Muted");
        }

        CheckBox Check(string text, bool on, ref int y, Func<int, int> S)
        {
            CheckBox c = new CheckBox { Text = text, Checked = on, Left = S(16), Top = y, Width = S(640), Height = S(26) };
            Controls.Add(c);
            y += S(28);
            return c;
        }

        static Image Win(Kind_ kind)
        {
            using (Icon icon = (Icon)Plus.Call(Plus.KK.GetType("KanKan.Native"), "FileTypeIcon", kind.Ext.Length == 0 ? "" : kind.Ext[0], kind.Ext.Length == 0))
                return (icon ?? SystemIcons.Application).ToBitmap();
        }

        static void Paint_(RadioButton[] r)
        {
            foreach (RadioButton b in r)
            {
                b.BackColor = b.Checked ? Pal.Mix(Pal.C("Field"), Pal.C("Accent"), .28) : Pal.C("Field");
                b.ForeColor = Pal.C("Text");
                b.FlatAppearance.BorderColor = b.Checked ? Pal.C("Mark") : Pal.C("Divider");
                b.FlatAppearance.CheckedBackColor = b.BackColor;
            }
        }

        void Save()
        {
            foreach (var pair in picks)
                Prefs.Extra["icon_" + pair.Key] = ((int)pair.Value.First(r => r.Checked).Tag).ToString();
            Prefs.Extra["newlayout"] = layout.Checked ? "1" : "0";
            Prefs.Extra["filledicons"] = filled.Checked ? "1" : "0";
            Prefs.Extra["funcbar"] = bar.Checked ? "1" : "0";
            Prefs.Extra["panecolor"] = pane.Checked ? "1" : "0";
            Prefs.Extra["previewbuttons"] = preview.Checked ? "1" : "0";
            Prefs.Save();
            Ui.LookChanged();
        }
    }
}
