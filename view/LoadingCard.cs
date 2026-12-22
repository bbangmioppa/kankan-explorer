using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace KanKanView
{
    // 미리보기 불러오는 중 카드: 도는 점·파일 종류 배지·걸린 시간·도움말·[그만 보기].
    // 칸칸은 이미 따로 쓰레드에서 읽으므로 화면은 안 멈춘다. 여기선 (1) 보이는 표시 (2) 취소 (3) 다른 파일로 바꿀 때
    // 앞 파일의 Windows 미리보기 여는 중이 새 파일을 막던 것(opening 이 남아 StartOriginal 이 그냥 돌아감)을 푼다.
    // v1.18.2: 1218 판 Loading.cs 에서 Estimate(예상 시간)·LoadingCard(불러오는 중 카드) 그림만 가져왔다. 띄우는 일은 HwpLoading.cs 가 한다.
    // 예상 대기시간: 같은 파일은 지난번 걸린 시간, 아니면 같은 종류 파일들의 기록(크기 보정), 기록이 없으면 기본값.
    static class Estimate
    {
        static System.Collections.Generic.Dictionary<string, double> files;
        static System.Collections.Generic.List<string[]> kinds; // ext|net, MB, ms
        static string FilePath { get { return Path.Combine(View.DataDir, "kankanview_times.txt"); } }

        static void Load()
        {
            if (files != null) return;
            files = new System.Collections.Generic.Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            kinds = new System.Collections.Generic.List<string[]>();
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var line in File.ReadAllLines(FilePath, System.Text.Encoding.UTF8))
                {
                    var p = line.Split('\t');
                    if (p.Length == 2 && p[0].StartsWith("F:")) files[p[0].Substring(2)] = double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture);
                    else if (p.Length == 4 && p[0] == "K") kinds.Add(new[] { p[1], p[2], p[3] });
                }
            }
            catch { }
        }

        static string FileId(string path, out string kind, out double mb)
        {
            var fi = new FileInfo(path);
            mb = fi.Length / 1048576.0;
            bool net = path.StartsWith(@"\\");
            kind = Path.GetExtension(path).ToLowerInvariant() + (net ? "|net" : "");
            return path + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
        }

        public static double Guess(string path, out string why)
        {
            why = null;
            try
            {
                Load();
                string kind; double mb;
                string id = FileId(path, out kind, out mb);
                double ms;
                if (files.TryGetValue(id, out ms)) { why = "지난번 기록"; return Math.Max(800, ms * 1.1); }
                var same = kinds.Where(k => k[0] == kind).Select(k => double.Parse(k[2], System.Globalization.CultureInfo.InvariantCulture)
                    * Math.Pow((mb + 0.2) / (double.Parse(k[1], System.Globalization.CultureInfo.InvariantCulture) + 0.2), 0.2)).OrderBy(x => x).ToList();
                if (same.Count > 0) { why = "같은 종류 " + same.Count + "개 기준"; return Clamp(same[same.Count / 2]); }
                string ext = Path.GetExtension(path).ToLowerInvariant();
                double b;
                switch (ext)
                {
                    case ".hwp": case ".hwpx": b = 3500; break;
                    case ".xls": case ".xlsx": case ".xlsm": case ".xlsb": b = 2500; break;
                    case ".doc": case ".docx": case ".ppt": case ".pptx": b = 4000; break;
                    default: b = 2000; break;
                }
                b *= Math.Min(4, Math.Max(1, Math.Sqrt(mb / 0.3)));
                if (kind.EndsWith("|net")) b *= 1.5;
                why = "처음이라 대략";
                return Clamp(b);
            }
            catch { return 0; }
        }

        static double Clamp(double ms) { return Math.Min(120000, Math.Max(1000, ms)); }

        public static void Remember(string path, double ms)
        {
            try
            {
                Load();
                string kind; double mb;
                string id = FileId(path, out kind, out mb);
                files[id] = ms;
                kinds.Add(new[] { kind, mb.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), ms.ToString("0", System.Globalization.CultureInfo.InvariantCulture) });
                // 종류마다 최근 20개, 파일은 최근 300개만
                var keep = kinds.GroupBy(k => k[0]).SelectMany(gr => gr.Skip(Math.Max(0, gr.Count() - 20))).ToList();
                kinds = keep;
                var lines = new System.Collections.Generic.List<string>();
                foreach (var p in files.Skip(Math.Max(0, files.Count - 300))) lines.Add("F:" + p.Key + "\t" + p.Value.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
                foreach (var k in kinds) lines.Add("K\t" + k[0] + "\t" + k[1] + "\t" + k[2]);
                Directory.CreateDirectory(View.DataDir);
                File.WriteAllLines(FilePath, lines.ToArray(), System.Text.Encoding.UTF8);
                View.Log(string.Format("걸린 시간 {0} {1:0}ms", Path.GetFileName(path), ms));
            }
            catch (Exception e) { View.Log("estimate: " + e.Message); }
        }
    }

    sealed class LoadingCard : Control
    {
        public event Action Cancel, Retry;
        public string FileKey;
        public bool Shell;
        public bool HwpStage;
        public double EstimateMs; public string EstimateWhy;
        DateTime started;
        int frame;
        bool cancelled;
        Rectangle buttonRect;
        bool hot, network;

        static readonly string[] Tips =
        {
            "기다리는 동안 다른 파일을 눌러도 돼요. 바로 그 파일로 넘어가요.",
            "오래 걸리면 아래 [그만 보기]를 누르세요. 칸칸은 계속 쓸 수 있어요.",
            "미리보기 위에서 Ctrl+휠을 돌리면 크게·작게 볼 수 있어요.",
            "미리보기 자리는 [설정 ▾] → 미리보기 위치에서 왼쪽·오른쪽을 골라요.",
        };

        static readonly string[] HwpTips =
        {
            "한 번 연 한글 파일은 다음부터 바로 떠요.",
            "다 뜨면 휠이나 [+]로 크게, ← → 로 쪽을 넘겨요.",
            "기다리는 동안 다른 파일을 눌러도 돼요. 바로 넘어가요.",
            "[그만 보기]를 누르면 글로 된 미리보기는 그대로 보여요.",
        };

        // ① 글 읽기 → ② 쪽 그림 만들기 → ③ 화면에 놓기
        float Steps(Graphics g, Font f, RectangleF box, float y, float z, int at, Color text, Color muted, Color accent)
        {
            string[] names = { "글 읽기", "쪽 그림 만들기", "화면에 놓기" };
            float gap = 10 * z, dot = 16 * z;
            var sizes = new Size[3]; float total = 0;
            for (int i = 0; i < 3; i++) { sizes[i] = TextRenderer.MeasureText(g, names[i], f); total += dot + 4 * z + sizes[i].Width; }
            total += gap * 2 + 14 * z * 2;
            float x = box.X + (box.Width - total) / 2f;
            if (x < box.X + 6 * z) x = box.X + 6 * z;
            float h = Math.Max(dot, sizes[0].Height);
            for (int i = 0; i < 3; i++)
            {
                var dr = new RectangleF(x, y + (h - dot) / 2f, dot, dot);
                bool done = i < at, now = i == at;
                Color col = done ? Color.FromArgb(40, 170, 90) : now ? accent : Theme.Mix(Theme.Surface, muted, 0.5);
                if (now && (frame / 6) % 2 == 1) col = Theme.Mix(col, Theme.Surface, 0.35);
                using (var b = new SolidBrush(col)) g.FillEllipse(b, dr);
                using (var sf = new Font(Theme.Ui(7.5f, FontStyle.Bold), FontStyle.Regular | Theme.Ui(7.5f, FontStyle.Bold).Style))
                    TextRenderer.DrawText(g, done ? "✓" : (i + 1).ToString(), sf, Rectangle.Round(dr), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += dot + 4 * z;
                TextRenderer.DrawText(g, names[i], f, new Point((int)x, (int)(y + (h - sizes[i].Height) / 2f)), now ? text : muted);
                x += sizes[i].Width;
                if (i < 2)
                {
                    using (var pen = new Pen(Theme.Mix(Theme.Surface, muted, 0.5), 1.2f * z)) g.DrawLine(pen, x + 3 * z, y + h / 2f, x + 14 * z + gap - 3 * z, y + h / 2f);
                    x += 14 * z + gap;
                }
            }
            return y + h;
        }

        public LoadingCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Default;
        }

        public void Begin(string key, bool shell, DateTime since)
        {
            FileKey = key; Shell = shell; started = since; cancelled = false; frame = 0;
            network = key != null && (key.StartsWith(@"\\") || IsNetworkDrive(key));
            Invalidate();
        }

        public void ShowCancelled(string key)
        {
            FileKey = key; cancelled = true; Invalidate();
        }

        public void Step() { frame++; Invalidate(); }

        static string Kind(string ext, out string badge, out Color color)
        {
            switch (ext)
            {
                case ".hwp": case ".hwpx": badge = "한"; color = Color.FromArgb(32, 120, 230); return "한글 문서를 펼치는 중이에요";
                case ".xls": case ".xlsx": case ".xlsm": case ".xlsb": case ".csv": badge = "X"; color = Color.FromArgb(24, 140, 80); return "엑셀 표를 그리는 중이에요";
                case ".doc": case ".docx": badge = "W"; color = Color.FromArgb(40, 90, 190); return "워드 문서를 읽는 중이에요";
                case ".ppt": case ".pptx": badge = "P"; color = Color.FromArgb(210, 80, 40); return "발표 자료를 여는 중이에요";
                case ".pdf": badge = "PDF"; color = Color.FromArgb(210, 45, 45); return "PDF 쪽을 그리는 중이에요";
                case ".zip": case ".7z": case ".egg": case ".alz": case ".rar": badge = "ZIP"; color = Color.FromArgb(150, 110, 40); return "압축 안 목록을 읽는 중이에요";
                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".bmp": case ".tif": case ".tiff": case ".heic": badge = "▣"; color = Color.FromArgb(140, 80, 200); return "그림을 불러오는 중이에요";
                default: badge = "≡"; color = Color.FromArgb(100, 110, 125); return "파일을 읽는 중이에요";
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = buttonRect.Contains(e.Location);
            if (h != hot) { hot = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { if (hot) { hot = false; Invalidate(); } }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (!buttonRect.Contains(e.Location)) return;
            if (cancelled) { if (Retry != null) Retry(); }
            else if (Cancel != null) Cancel();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float z = Theme.Dpi;
            Color back = Theme.Surface, text = Theme.Text, muted = Theme.Muted, accent = Theme.Accent;
            g.Clear(back);

            string ext = Path.GetExtension(FileKey ?? "").ToLowerInvariant();
            string badge; Color kindColor;
            string what = Kind(ext, out badge, out kindColor);
            if (Shell) what = "Windows 문서 화면을 여는 중이에요";
            if (HwpStage) what = "한글 쪽 그림을 만드는 중이에요";


            // 카드
            var cardR = new RectangleF(4 * z, 4 * z, Width - 8 * z, Math.Min(Height - 8 * z, 330 * z));
            cardR.Y = Math.Max(4 * z, (Height - cardR.Height) / 3f);
            using (var path = Theme.Round(cardR, 14 * z))
            using (var fill = new SolidBrush(Theme.Mix(back, accent, Theme.Dark ? 0.10 : 0.06)))
            using (var pen = new Pen(Theme.Mix(back, accent, 0.35), 1.2f * z))
            { g.FillPath(fill, path); g.DrawPath(pen, path); }

            float cx = cardR.X + cardR.Width / 2f, cy = cardR.Y + 62 * z;
            if (!cancelled)
            {
                // 도는 점 12개
                float radius = 40 * z;
                for (int i = 0; i < 12; i++)
                {
                    double a = (i * 30 + frame * 15) * Math.PI / 180.0;
                    int fade = (i + 12 - (frame % 12)) % 12;
                    int alpha = 40 + fade * 18;
                    float d = (3 + fade * 0.35f) * z;
                    using (var b = new SolidBrush(Color.FromArgb(Math.Min(255, alpha), accent)))
                        g.FillEllipse(b, cx + (float)Math.Cos(a) * radius - d, cy + (float)Math.Sin(a) * radius - d, d * 2, d * 2);
                }
            }
            // 파일 종류 배지
            var br = new RectangleF(cx - 22 * z, cy - 22 * z, 44 * z, 44 * z);
            using (var p = Theme.Round(br, 10 * z)) using (var b = new SolidBrush(cancelled ? Color.Gray : kindColor)) g.FillPath(b, p);
            using (var f = new Font(Theme.Ui(badge.Length > 1 ? 10f : 16f, FontStyle.Bold), FontStyle.Regular | Theme.Ui(badge.Length > 1 ? 10f : 16f, FontStyle.Bold).Style))
                TextRenderer.DrawText(g, badge, f, Rectangle.Round(br), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            float y = cy + 54 * z;
            int secs = (int)(DateTime.Now - started).TotalSeconds;
            string title = cancelled ? "미리보기를 그만뒀어요" : what + Dots();
            using (var f = new Font(Theme.Ui(11f, FontStyle.Bold), FontStyle.Regular | Theme.Ui(11f, FontStyle.Bold).Style))
                y = Line(g, title, f, text, cardR, y, z);
            using (var f = new Font(Theme.Ui(9f, FontStyle.Regular), FontStyle.Regular | Theme.Ui(9f, FontStyle.Regular).Style))
            {
                y = Line(g, Path.GetFileName(FileKey ?? ""), f, muted, cardR, y + 2 * z, z);
                if (!cancelled)
                {
                    double el = (DateTime.Now - started).TotalMilliseconds;
                    string eta;
                    if (EstimateMs <= 0) eta = secs < 1 ? "잠깐만요" : secs + "초째";
                    else if (el < EstimateMs)
                    {
                        int left = (int)Math.Ceiling((EstimateMs - el) / 1000.0);
                        eta = "약 " + left + "초 남음";
                    }
                    else eta = "조금만 더… 예상보다 길어지고 있어요";
                    using (var bf = new Font(Theme.Ui(10f, FontStyle.Bold), FontStyle.Regular | Theme.Ui(10f, FontStyle.Bold).Style))
                        y = Line(g, eta, bf, EstimateMs > 0 && el >= EstimateMs ? Color.FromArgb(230, 150, 40) : accent, cardR, y + 4 * z, z);
                    string sub = (secs < 1 ? "방금 시작" : secs + "초째") + (EstimateMs > 0 ? " · 예상 " + Math.Max(1, (int)Math.Round(EstimateMs / 1000.0)) + "초" : "");
                    if (!string.IsNullOrEmpty(EstimateWhy)) sub += " (" + EstimateWhy + ")";
                    if (network) sub += " · 공유폴더 파일";
                    y = Line(g, sub, f, muted, cardR, y + 2 * z, z);
                    if (ext == ".hwp" || ext == ".hwpx")
                        y = Steps(g, f, cardR, y + 8 * z, z, HwpStage ? 1 : 0, text, muted, accent);
                }
            }

            if (!cancelled)
            {
                // 움직이는 막대
                var track = new RectangleF(cardR.X + 24 * z, y + 10 * z, cardR.Width - 48 * z, 6 * z);
                using (var p = Theme.Round(track, 3 * z)) using (var b = new SolidBrush(Theme.Mix(back, accent, 0.18))) g.FillPath(b, p);
                RectangleF seg;
                double el2 = (DateTime.Now - started).TotalMilliseconds;
                if (EstimateMs > 0 && el2 < EstimateMs)
                {
                    // 예상 시간에 맞춰 차오르는 막대(끝까지는 안 감)
                    double t = el2 / EstimateMs;
                    float fill = (float)Math.Min(0.95, 1 - Math.Pow(1 - t, 1.6));
                    seg = new RectangleF(track.X, track.Y, Math.Max(track.Height, track.Width * fill), track.Height);
                }
                else
                {
                    float w = track.Width * 0.3f;
                    float pos = (float)((frame * 0.025) % 1.3 - 0.3) * track.Width;
                    seg = RectangleF.Intersect(new RectangleF(track.X + pos, track.Y, w, track.Height), track);
                }
                if (seg.Width > 1) using (var p = Theme.Round(seg, 3 * z)) using (var b = new SolidBrush(accent)) g.FillPath(b, p);
                y = track.Bottom + 8 * z;
            }

            // 단추
            string btn = cancelled ? "다시 불러오기" : "그만 보기";
            using (var f = new Font(Theme.Ui(9.5f, FontStyle.Bold), FontStyle.Regular | Theme.Ui(9.5f, FontStyle.Bold).Style))
            {
                var sz = TextRenderer.MeasureText(btn, f);
                buttonRect = new Rectangle((int)(cx - (sz.Width + 36 * z) / 2), (int)(y + 4 * z), (int)(sz.Width + 36 * z), (int)(30 * z));
                using (var p = Theme.Round(buttonRect, 8 * z))
                using (var b = new SolidBrush(hot ? accent : Theme.Mix(back, accent, 0.22)))
                    g.FillPath(b, p);
                TextRenderer.DrawText(g, btn, f, buttonRect, hot ? Color.White : text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                y = buttonRect.Bottom + 10 * z;
            }

            // 도움말 한 줄 (4초마다 바뀜)
            var tips = (ext == ".hwp" || ext == ".hwpx") ? HwpTips : Tips;
            string tip = cancelled ? "다른 파일을 누르면 그 파일을 바로 보여 줘요." : "💡 " + tips[(secs / 4) % tips.Length];
            using (var f = new Font(Theme.Ui(8.5f, FontStyle.Regular), FontStyle.Regular | Theme.Ui(8.5f, FontStyle.Regular).Style))
                Line(g, tip, f, muted, cardR, y, z);
        }

        string Dots() { return new string('.', 1 + (frame / 6) % 3); }

        static float Line(Graphics g, string s, Font f, Color c, RectangleF box, float y, float z)
        {
            var r = new Rectangle((int)(box.X + 14 * z), (int)y, (int)(box.Width - 28 * z), 400);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;
            var sz = TextRenderer.MeasureText(g, s, f, new Size(r.Width, 400), flags);
            r.Height = sz.Height;
            TextRenderer.DrawText(g, s, f, r, c, flags);
            return y + sz.Height;
        }

        static bool IsNetworkDrive(string path)
        {
            try { var root = Path.GetPathRoot(path); return root.Length >= 2 && new DriveInfo(root.Substring(0, 1)).DriveType == DriveType.Network; }
            catch { return false; }
        }
    }
}



