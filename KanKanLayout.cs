// v1.9.7: 화면 배치 바꾸기(미리보기 왼쪽·오른쪽·아래·따로 창) · 미리보기 로딩 카드 · 내장 미디어 미리보기(동영상·소리)
// C# 5 (.NET Framework 4 + 내장 WPF PresentationFramework/WindowsFormsIntegration, 추가 설치 없음)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using WpfMediaElement = System.Windows.Controls.MediaElement;
using WpfMediaState = System.Windows.Controls.MediaState;
using WpfStretch = System.Windows.Media.Stretch;

namespace KanKan
{
    // ───────────────────────────── 화면 배치 상태 · 대화상자 ─────────────────────────────
    internal sealed class ScreenLayoutState
    {
        internal string Preview = "right";   // left · right · bottom · float · sidebar
        internal string Tree = "show";       // show(left) · right · hide
        internal string Func = "bottom";     // bottom · top · hide
        internal string Status = "show";     // show · hide
        internal string Icons = "text";      // text · icon

        internal ScreenLayoutState Copy() { return (ScreenLayoutState)MemberwiseClone(); }
        internal bool Same(ScreenLayoutState o)
        {
            return o != null && Preview == o.Preview && Tree == o.Tree && Func == o.Func && Status == o.Status && Icons == o.Icons;
        }
    }

    internal sealed class LayoutDialog : Form
    {
        private readonly ScreenLayoutState start;
        private ScreenLayoutState cur;
        private readonly Action<ScreenLayoutState, bool> apply;
        private readonly MiniMap map;
        private readonly List<Action> syncs = new List<Action>();
        private readonly Label presetTip;
        private bool saved;

        internal LayoutDialog(ScreenLayoutState initial, Action<ScreenLayoutState, bool> onApply)
        {
            start = initial.Copy();
            cur = initial.Copy();
            apply = onApply;
            float k = Math.Max(1f, ExplorerTheme.Zoom);
            Text = "화면 배치 바꾸기";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = ExplorerTheme.Surface;
            ForeColor = ExplorerTheme.Text;
            Font = ExplorerTheme.UiFont(9.5f);
            ClientSize = new Size((int)(760 * k), (int)(505 * k));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            var head = new Label { Text = "화면 배치 바꾸기", Font = ExplorerTheme.UiFont(13f, FontStyle.Bold), AutoSize = true, Location = new Point((int)(20 * k), (int)(16 * k)), ForeColor = ExplorerTheme.Text };
            var sub = new Label { Text = "고르면 바로 바뀌어요. 마음에 들면 [저장], 아니면 [취소]로 처음대로 돌아가요.", AutoSize = true, Location = new Point((int)(21 * k), (int)(46 * k)), ForeColor = ExplorerTheme.MutedText };
            Controls.Add(head); Controls.Add(sub);

            map = new MiniMap(() => cur) { Location = new Point((int)(20 * k), (int)(80 * k)), Size = new Size((int)(300 * k), (int)(210 * k)) };
            Controls.Add(map);

            var presetLabel = new Label { Text = "한 번에 바꾸기", Font = ExplorerTheme.UiFont(9.5f, FontStyle.Bold), AutoSize = true, Location = new Point((int)(20 * k), (int)(306 * k)), ForeColor = ExplorerTheme.Text };
            Controls.Add(presetLabel);
            int py = (int)(332 * k);
            presetTip = new Label { AutoSize = false, ForeColor = ExplorerTheme.MutedText, Location = new Point((int)(20 * k), py + (int)(42 * k)), Size = new Size((int)(300 * k), (int)(44 * k)), Text = "단추에 마우스를 올리면 무엇이 바뀌는지 보여요." };
            Controls.Add(presetTip);
            AddPreset("기본", "기본: 왼쪽 목록 보임 · 미리보기 오른쪽 · 기능 줄 아래", new ScreenLayoutState(), new Point((int)(20 * k), py), k);
            AddPreset("넓게 보기", "넓게 보기: 폴더 목록·기능 줄·상태 줄을 숨기고 윗줄은 그림만", new ScreenLayoutState { Tree = "hide", Func = "hide", Status = "hide", Icons = "icon" }, new Point((int)(122 * k), py), k);
            AddPreset("미리보기 크게", "미리보기 크게: 미리보기를 아래에 넓게, 폴더 목록은 왼쪽", new ScreenLayoutState { Preview = "bottom", Tree = "show" }, new Point((int)(224 * k), py), k);

            int x = (int)(345 * k), y = (int)(80 * k);
            y = AddRow("미리보기 자리", new[] { "왼쪽", "오른쪽", "아래", "따로 창" }, new[] { "left", "right", "bottom", "float" }, () => cur.Preview, v => cur.Preview = v, x, y, k);
            y = AddRow("폴더 목록", new[] { "숨기기", "왼쪽", "오른쪽" }, new[] { "hide", "show", "right" }, () => cur.Tree, v => cur.Tree = v, x, y, k);
            y = AddRow("아래 기능 줄 (새 폴더·이름 바꾸기…)", new[] { "아래", "위", "숨기기" }, new[] { "bottom", "top", "hide" }, () => cur.Func, v => cur.Func = v, x, y, k);
            y = AddRow("맨 아래 상태 줄", new[] { "보이기", "숨기기" }, new[] { "show", "hide" }, () => cur.Status, v => cur.Status = v, x, y, k);
            y = AddRow("윗줄 단추", new[] { "그림 + 글자", "그림만 (좁게)" }, new[] { "text", "icon" }, () => cur.Icons, v => cur.Icons = v, x, y, k);

            var save = new RoundedButton { Text = "저장", Kind = Kind.Primary, Size = new Size((int)(110 * k), (int)(36 * k)), Location = new Point(ClientSize.Width - (int)(250 * k), ClientSize.Height - (int)(52 * k)) };
            var cancel = new RoundedButton { Text = "취소", Kind = Kind.Normal, Size = new Size((int)(110 * k), (int)(36 * k)), Location = new Point(ClientSize.Width - (int)(130 * k), ClientSize.Height - (int)(52 * k)) };
            save.Click += delegate { saved = true; apply(cur, true); DialogResult = DialogResult.OK; Close(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = save;
            CancelButton = cancel;
            Controls.Add(save); Controls.Add(cancel);

            FormClosed += delegate { if (!saved && !cur.Same(start)) apply(start, false); };
            MainForm.ApplySkinTo(this);
        }

        private void Changed()
        {
            apply(cur, false);
            foreach (Action a in syncs) a();
            map.Invalidate();
        }

        private void AddPreset(string name, string tip, ScreenLayoutState st, Point at, float k)
        {
            var b = new RoundedButton { Text = name, Kind = Kind.Normal, Location = at, Size = new Size((int)(96 * k), (int)(34 * k)) };
            b.MouseEnter += delegate { presetTip.Text = tip; };
            b.Click += delegate { cur = st.Copy(); Changed(); presetTip.Text = tip + " → 바꿨어요"; };
            Controls.Add(b);
        }

        private int AddRow(string title, string[] names, string[] values, Func<string> get, Action<string> set, int x, int y, float k)
        {
            Controls.Add(new Label { Text = title, Font = ExplorerTheme.UiFont(9.5f, FontStyle.Bold), AutoSize = true, Location = new Point(x, y), ForeColor = ExplorerTheme.Text });
            y += (int)(24 * k);
            int bx = x;
            var buttons = new List<RoundedButton>();
            for (int i = 0; i < names.Length; i++)
            {
                string v = values[i];
                var b = new RoundedButton { Text = names[i], Location = new Point(bx, y), Height = (int)(32 * k) };
                b.Width = TextRenderer.MeasureText(names[i], ExplorerTheme.UiFont(9.5f, FontStyle.Bold)).Width + (int)(24 * k);
                b.Click += delegate { set(v); Changed(); };
                bx += b.Width + (int)(6 * k);
                buttons.Add(b);
                Controls.Add(b);
            }
            Action sync = delegate
            {
                string current = get();
                for (int i = 0; i < buttons.Count; i++)
                {
                    buttons[i].Kind = current == values[i] ? Kind.Primary : Kind.Normal;
                    buttons[i].Invalidate();
                }
            };
            syncs.Add(sync);
            sync();
            return y + (int)(46 * k);
        }

        private sealed class MiniMap : Control
        {
            private readonly Func<ScreenLayoutState> read;
            internal MiniMap(Func<ScreenLayoutState> readState)
            {
                read = readState;
                DoubleBuffered = true;
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(ExplorerTheme.Toolbar);
                using (var pen = new Pen(ExplorerTheme.Divider)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                ScreenLayoutState st = read();
                int pad = 8, top = pad, bottom = Height - pad, left = pad, right = Width - pad;
                int barH = st.Icons == "icon" ? 18 : 24;
                Box(g, new Rectangle(left, top, right - left, barH), ExplorerTheme.Field, "윗줄");
                top += barH + 4;
                if (st.Func == "top") { Box(g, new Rectangle(left, top, right - left, 18), ExplorerTheme.Field, "기능 줄"); top += 22; }
                if (st.Status == "show") { bottom -= 18; Box(g, new Rectangle(left, bottom, right - left, 14), ExplorerTheme.Field, "상태 줄"); bottom -= 4; }
                if (st.Func == "bottom") { bottom -= 20; Box(g, new Rectangle(left, bottom, right - left, 18), ExplorerTheme.Field, "기능 줄"); bottom -= 4; }
                int h = Math.Max(30, bottom - top);
                if (st.Tree == "show") { Box(g, new Rectangle(left, top, 52, h), ExplorerTheme.SidebarBackground, "목록"); left += 56; }
                else if (st.Tree == "right") { right -= 52; Box(g, new Rectangle(right, top, 52, h), ExplorerTheme.SidebarBackground, "목록"); right -= 4; }
                if (st.Preview == "left") { Box(g, new Rectangle(left, top, 76, h), ExplorerTheme.Tab, "미리보기"); left += 80; }
                else if (st.Preview == "right") { right -= 76; Box(g, new Rectangle(right, top, 76, h), ExplorerTheme.Tab, "미리보기"); right -= 4; }
                else if (st.Preview == "bottom") { int ph = Math.Max(32, h * 4 / 10); Box(g, new Rectangle(left, top + h - ph, right - left, ph), ExplorerTheme.Tab, "미리보기"); h -= ph + 4; }
                Box(g, new Rectangle(left, top, Math.Max(30, right - left), Math.Max(24, h)), ExplorerTheme.Surface, "파일 칸");
                if (st.Preview == "float")
                {
                    var fl = new Rectangle(Width - 88, Height / 2 - 22, 74, 46);
                    Box(g, fl, ExplorerTheme.Tab, "따로 창");
                }
            }
            private static void Box(Graphics g, Rectangle r, Color fill, string label)
            {
                if (r.Width < 4 || r.Height < 4) return;
                using (var b = new SolidBrush(fill)) g.FillRectangle(b, r);
                using (var p = new Pen(ExplorerTheme.Divider)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                TextRenderer.DrawText(g, label, ExplorerTheme.UiFont(8f), r, ExplorerTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    // ───────────────────────────── 미리보기 로딩 카드 (둥근 링 + 예상 시간 + 짧은 팁) ─────────────────────────────
    internal sealed class PreviewLoadingOverlay : Panel
    {
        private static readonly string[] LoadingTips =
        {
            "팁: 설정 ▾ → 화면 배치 바꾸기에서 미리보기 위치를 왼쪽·오른쪽·아래·따로 창으로 바꿀 수 있어요.",
            "팁: 미리보기 위 [◀ 왼쪽 / 오른쪽 ▶] 단추로 미리보기 자리를 바로 옮길 수 있어요.",
            "팁: 미리보기 화면에서 마우스 휠로 확대하고, Ctrl+0으로 원래 크기에 맞춰요.",
            "팁: 파일 여러 개를 고르고 F2를 누르면 사업명·날짜·순번으로 이름을 한꺼번에 바꿔요.",
            "팁: 주소줄에 파일 이름 일부를 쓰고 Enter를 누르면 지금 폴더에서 바로 찾아요.",
            "팁: Alt+Backspace를 누르면 방금 있던 폴더와 지금 폴더를 한 번에 오가요.",
            "팁: Ctrl+Shift+I를 누르면 고른 파일과 안 고른 파일의 선택을 뒤집어요.",
            "팁: F12를 누르면 오늘 연 파일·받은 파일을 모아 보는 오늘 판이 열려요.",
            "팁: 여러 폴더의 파일을 한꺼번에 첨부할 땐 오른쪽 클릭 → 파일 바구니에 담아 보세요.",
            "팁: Ctrl+Shift+F로 PC 전체에서 파일 이름을 빠르게 찾을 수 있어요."
        };
        private static readonly Random TipRng = new Random();

        private readonly Timer spin = new Timer { Interval = 60 };
        private readonly RoundedButton cancelBtn;
        private int frame;
        private DateTime startedAt;
        private string fileName = "", kindBadge = "파일", stageText = "미리보기를 불러오는 중…", etaText = "", tipText = "";

        internal event Action CancelRequested;
        internal string TestEtaText { get { return etaText; } }
        internal string TestTipText { get { return tipText; } }

        internal PreviewLoadingOverlay()
        {
            DoubleBuffered = true;
            Dock = DockStyle.Fill;
            Visible = false;
            cancelBtn = new RoundedButton { Text = "그만 보기", Kind = Kind.Normal, Size = new Size(96, 30) };
            cancelBtn.Click += delegate { if (CancelRequested != null) CancelRequested(); };
            Controls.Add(cancelBtn);
            spin.Tick += delegate { frame = (frame + 1) % 12; Invalidate(); };
            Resize += delegate { PlaceButton(); };
        }

        internal void Begin(string path, string stage)
        {
            fileName = String.IsNullOrEmpty(path) ? "" : Path.GetFileName(path);
            kindBadge = BadgeOf(path);
            stageText = String.IsNullOrEmpty(stage) ? "미리보기를 불러오는 중…" : stage;
            etaText = EstimateText(path);
            tipText = LoadingTips[TipRng.Next(LoadingTips.Length)];
            startedAt = DateTime.UtcNow;
            frame = 0;
            BackColor = ExplorerTheme.Toolbar;
            PlaceButton();
            Visible = true;
            BringToFront();
            spin.Start();
            Invalidate();
        }

        internal void SetStage(string stage)
        {
            stageText = stage;
            if (Visible) Invalidate();
        }

        internal void End()
        {
            spin.Stop();
            Visible = false;
        }

        private void PlaceButton()
        {
            int cardW = Math.Min(Math.Max(200, Width - 24), 340);
            int cardH = 248;
            int cardTop = Math.Max(10, (Height - cardH) / 2 - 4);
            cancelBtn.Location = new Point((Width - cancelBtn.Width) / 2, Math.Min(Height - cancelBtn.Height - 12, cardTop + cardH - cancelBtn.Height - 54));
        }

        private static string EstimateText(string path)
        {
            string ext = String.IsNullOrEmpty(path) ? "" : Path.GetExtension(path).ToLowerInvariant();
            long size = 0;
            try { if (!String.IsNullOrEmpty(path) && File.Exists(path)) size = new FileInfo(path).Length; } catch { }
            double mb = size / (1024.0 * 1024.0);
            if (ext == ".hwp" || ext == ".hwpx") return mb >= 5 ? "예상 약 3~5초" : "예상 약 1~2초";
            if (ext == ".xlsx" || ext == ".xlsm" || ext == ".xls") return mb >= 3 ? "예상 약 3~5초" : "예상 약 1~2초";
            if (ext == ".pdf") return mb >= 10 ? "예상 약 3~5초" : mb >= 2 ? "예상 약 1~3초" : "예상 약 1~2초";
            if (ext == ".docx" || ext == ".doc" || ext == ".pptx" || ext == ".ppt") return mb >= 5 ? "예상 약 2~4초" : "예상 약 1~2초";
            if (ext == ".mp4" || ext == ".mov" || ext == ".mkv" || ext == ".avi" || ext == ".webm") return "예상 약 1~2초";
            if (mb >= 10) return "예상 약 2~4초";
            return "예상 약 1초 이내";
        }

        private static string BadgeOf(string path)
        {
            string ext = String.IsNullOrEmpty(path) ? "" : Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".xlsx" || ext == ".xlsm" || ext == ".xls") return "엑셀";
            if (ext == ".hwp" || ext == ".hwpx") return "한글";
            if (ext == ".pdf") return "PDF";
            if (ext == ".docx" || ext == ".doc" || ext == ".pptx" || ext == ".ppt") return "문서";
            if (ext == ".mp4" || ext == ".mov" || ext == ".mkv" || ext == ".avi" || ext == ".wmv" || ext == ".webm") return "동영상";
            if (ext == ".mp3" || ext == ".wav" || ext == ".m4a" || ext == ".flac" || ext == ".ogg") return "소리";
            return "파일";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(ExplorerTheme.Toolbar);
            int cardW = Math.Min(Math.Max(200, Width - 24), 340);
            int cardH = 248;
            var card = new Rectangle((Width - cardW) / 2, Math.Max(10, (Height - cardH) / 2 - 4), cardW, cardH);
            using (var path = RoundedChrome.Path(card, 10))
            using (var bg = new SolidBrush(ExplorerTheme.Surface))
            using (var pen = new Pen(ExplorerTheme.Divider))
            {
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }
            // 가운데 둥근 링(스피너)
            int cx = card.Left + card.Width / 2, cy = card.Top + 36, rad = 14;
            Color accent = ExplorerTheme.Accent(0);
            using (var track = new Pen(ExplorerTheme.Divider, 3f))
                g.DrawEllipse(track, cx - rad, cy - rad, rad * 2, rad * 2);
            using (var arc = new Pen(accent, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(arc, cx - rad, cy - rad, rad * 2, rad * 2, frame * 30 - 90, 105);

            // 종류 배지 + 파일 이름 + 상태 + 예상 시간
            string head = "[" + kindBadge + "] " + fileName;
            TextRenderer.DrawText(g, head, ExplorerTheme.UiFont(9.5f, FontStyle.Bold),
                new Rectangle(card.Left + 14, card.Top + 60, card.Width - 28, 22), ExplorerTheme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            double secs = Math.Max(0, (DateTime.UtcNow - startedAt).TotalSeconds);
            string sub = stageText + (secs >= 0.4 ? " (" + secs.ToString("0.0") + "초)" : "");
            TextRenderer.DrawText(g, sub, ExplorerTheme.UiFont(8.8f),
                new Rectangle(card.Left + 14, card.Top + 86, card.Width - 28, 22), ExplorerTheme.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (!String.IsNullOrEmpty(etaText))
            {
                TextRenderer.DrawText(g, etaText, ExplorerTheme.UiFont(8.8f, FontStyle.Bold),
                    new Rectangle(card.Left + 14, card.Top + 110, card.Width - 28, 20), accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            cancelBtn.Location = new Point(card.Left + (card.Width - cancelBtn.Width) / 2, card.Bottom - cancelBtn.Height - 54);

            // 아래쪽 짧은 팁 한 줄
            using (var sep = new Pen(ExplorerTheme.Divider))
                g.DrawLine(sep, card.Left + 16, card.Bottom - 44, card.Right - 16, card.Bottom - 44);
            TextRenderer.DrawText(g, tipText, ExplorerTheme.UiFont(8.2f),
                new Rectangle(card.Left + 14, card.Bottom - 40, card.Width - 28, 34), ExplorerTheme.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) spin.Dispose();
            base.Dispose(disposing);
        }
    }

    // ───────────────────────────── 내장 미디어 미리보기 (동영상·소리, 추가 설치 없음) ─────────────────────────────
    internal sealed class MediaPreviewPane : Panel
    {
        private ElementHost host;
        private WpfMediaElement player;
        private readonly PictureBox poster = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
        private readonly Label infoBanner = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false, Padding = new Padding(12) };
        private readonly Panel controlsBar = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(6, 6, 6, 6) };
        private readonly RoundedButton playBtn = new RoundedButton { Text = "▶ 재생", Kind = Kind.Primary, Width = 74, Height = 30, Dock = DockStyle.Left };
        private readonly RoundedButton muteBtn = new RoundedButton { Text = "🔊", Kind = Kind.Quiet, Width = 36, Height = 30, Dock = DockStyle.Right };
        private readonly Label timeLabel = new Label { Text = "0:00 / 0:00", AutoSize = false, Width = 88, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Right };
        private readonly SeekTrack seekBar = new SeekTrack { Dock = DockStyle.Fill };
        private readonly Timer tick = new Timer { Interval = 200 };

        private bool playing, muted, isVideo, opened, failed;
        private double totalSeconds;
        private string currentPath;

        internal bool MediaFailed { get { return failed; } }
        internal bool IsPlaying { get { return playing; } }
        internal bool HasPoster { get { return poster.Image != null; } }
        internal string StatusNote { get { return infoBanner.Text; } }

        internal MediaPreviewPane()
        {
            Dock = DockStyle.Fill;
            Visible = false;
            playBtn.Click += delegate { TogglePlay(); };
            muteBtn.Click += delegate { ToggleMute(); };
            seekBar.SeekTo += delegate(double ratio) { SeekRatio(ratio); };
            controlsBar.Controls.Add(seekBar);
            controlsBar.Controls.Add(timeLabel);
            controlsBar.Controls.Add(muteBtn);
            controlsBar.Controls.Add(playBtn);

            Controls.Add(infoBanner);
            Controls.Add(poster);
            Controls.Add(controlsBar);
            tick.Tick += delegate { UpdateClock(); };
            ApplyTheme();
        }

        internal void ApplyTheme()
        {
            BackColor = ExplorerTheme.Field;
            poster.BackColor = ExplorerTheme.Field;
            infoBanner.BackColor = ExplorerTheme.Field;
            infoBanner.ForeColor = ExplorerTheme.MutedText;
            infoBanner.Font = ExplorerTheme.UiFont(9.5f);
            controlsBar.BackColor = ExplorerTheme.Toolbar;
            timeLabel.BackColor = ExplorerTheme.Toolbar;
            timeLabel.ForeColor = ExplorerTheme.MutedText;
            timeLabel.Font = ExplorerTheme.UiFont(8.5f);
            seekBar.Invalidate();
        }

        private bool EnsurePlayer()
        {
            if (player != null) return true;
            try
            {
                player = new WpfMediaElement
                {
                    LoadedBehavior = WpfMediaState.Manual,
                    UnloadedBehavior = WpfMediaState.Manual,
                    ScrubbingEnabled = true,
                    Stretch = WpfStretch.Uniform
                };
                player.MediaOpened += delegate
                {
                    if (IsDisposed) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || currentPath == null) return;
                        opened = true;
                        failed = false;
                        totalSeconds = player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan.TotalSeconds : 0;
                        if (isVideo)
                        {
                            poster.Visible = false;
                            if (host != null) host.Visible = true;
                            // 첫 화면을 보여 주고 일시정지 상태로 대기(자동 소리 방지)
                            if (!playing) { try { player.Pause(); } catch { } }
                        }
                        else
                        {
                            if (host != null) host.Visible = false;
                            infoBanner.Text = "🎵 " + Path.GetFileName(currentPath) + "\r\n\r\n[▶ 재생]을 눌러 들어 보세요"
                                + (totalSeconds > 0 ? " (" + FormatTime(totalSeconds) + ")" : "");
                            infoBanner.Visible = true;
                        }
                        UpdateClock();
                    });
                };
                player.MediaEnded += delegate
                {
                    if (IsDisposed) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed) return;
                        playing = false;
                        try { player.Position = TimeSpan.Zero; player.Pause(); } catch { }
                        playBtn.Text = "▶ 재생";
                        tick.Stop();
                        UpdateClock();
                    });
                };
                player.MediaFailed += delegate
                {
                    if (IsDisposed) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || currentPath == null) return;
                        failed = true;
                        playing = false;
                        tick.Stop();
                        if (host != null) host.Visible = false;
                        playBtn.Enabled = false;
                        if (poster.Image != null)
                        {
                            poster.Visible = true;
                            infoBanner.Visible = false;
                        }
                        else
                        {
                            infoBanner.Text = "이 PC에 코덱이 없어 미리보기에서 재생할 수 없어요.\r\n파일을 두 번 눌러 기본 앱으로 열어 보세요.";
                            infoBanner.Visible = true;
                        }
                    });
                };
                host = new ElementHost { Dock = DockStyle.Fill, Child = player, Visible = false };
                Controls.Add(host);
                host.SendToBack();
                return true;
            }
            catch
            {
                failed = true;
                return false;
            }
        }

        internal void LoadMedia(string path, bool video, Bitmap fallbackPoster)
        {
            StopAndUnload();
            currentPath = path;
            isVideo = video;
            opened = false;
            failed = false;
            playing = false;
            totalSeconds = 0;
            ApplyTheme();
            playBtn.Text = "▶ 재생";
            playBtn.Enabled = true;
            timeLabel.Text = "0:00 / 0:00";
            seekBar.Progress = 0;

            if (fallbackPoster != null)
            {
                poster.Image = new Bitmap(fallbackPoster);
                poster.Visible = video;
            }
            if (!video)
            {
                infoBanner.Text = "🎵 " + Path.GetFileName(path) + "\r\n\r\n[▶ 재생]을 눌러 들어 보세요";
                infoBanner.Visible = true;
            }
            else if (poster.Image == null)
            {
                infoBanner.Text = "🎬 " + Path.GetFileName(path) + "\r\n\r\n첫 화면을 준비하는 중…";
                infoBanner.Visible = true;
            }
            Visible = true;
            BringToFront();
            if (EnsurePlayer())
            {
                try
                {
                    player.IsMuted = muted;
                    player.Source = new Uri(path);
                    if (video)
                    {
                        // 첫 프레임을 그려내기 위해 잠깐 Play → MediaOpened에서 Pause
                        player.Play();
                    }
                }
                catch
                {
                    failed = true;
                    playBtn.Enabled = false;
                }
            }
        }

        internal void TogglePlay()
        {
            if (player == null || failed || currentPath == null) return;
            try
            {
                if (playing)
                {
                    player.Pause();
                    playing = false;
                    playBtn.Text = "▶ 재생";
                    tick.Stop();
                }
                else
                {
                    if (isVideo && host != null) { poster.Visible = false; infoBanner.Visible = false; host.Visible = true; }
                    player.Play();
                    playing = true;
                    playBtn.Text = "⏸ 멈춤";
                    tick.Start();
                }
                UpdateClock();
            }
            catch { failed = true; playBtn.Enabled = false; }
        }

        private void ToggleMute()
        {
            muted = !muted;
            muteBtn.Text = muted ? "🔇" : "🔊";
            if (player != null) try { player.IsMuted = muted; } catch { }
        }

        private void SeekRatio(double ratio)
        {
            if (player == null || !opened || totalSeconds <= 0) return;
            try
            {
                player.Position = TimeSpan.FromSeconds(totalSeconds * Math.Max(0, Math.Min(1, ratio)));
                UpdateClock();
            }
            catch { }
        }

        private void UpdateClock()
        {
            if (player == null || !opened) return;
            double pos = 0;
            try { pos = player.Position.TotalSeconds; } catch { }
            timeLabel.Text = FormatTime(pos) + " / " + FormatTime(totalSeconds);
            seekBar.Progress = totalSeconds > 0 ? Math.Max(0, Math.Min(1, pos / totalSeconds)) : 0;
        }

        private static string FormatTime(double sec)
        {
            if (sec <= 0 || double.IsNaN(sec)) return "0:00";
            TimeSpan ts = TimeSpan.FromSeconds(sec);
            return ts.TotalHours >= 1 ? ((int)ts.TotalHours) + ":" + ts.Minutes.ToString("00") + ":" + ts.Seconds.ToString("00")
                : ((int)ts.TotalMinutes) + ":" + ts.Seconds.ToString("00");
        }

        internal void StopAndUnload()
        {
            tick.Stop();
            playing = false;
            opened = false;
            currentPath = null;
            if (player != null)
            {
                try { player.Stop(); player.Close(); player.Source = null; } catch { }
            }
            if (host != null) host.Visible = false;
            if (poster.Image != null) { Image old = poster.Image; poster.Image = null; old.Dispose(); }
            poster.Visible = false;
            infoBanner.Visible = false;
            Visible = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopAndUnload();
                tick.Dispose();
                if (host != null) host.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class SeekTrack : Control
        {
            private double progress;
            private bool dragging;
            internal event Action<double> SeekTo;
            internal double Progress { get { return progress; } set { progress = value; Invalidate(); } }

            internal SeekTrack()
            {
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                Margin = new Padding(6, 0, 6, 0);
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { dragging = true; MoveTo(e.X); }
                base.OnMouseDown(e);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (dragging) MoveTo(e.X);
                base.OnMouseMove(e);
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                dragging = false;
                base.OnMouseUp(e);
            }
            private void MoveTo(int x)
            {
                int w = Math.Max(1, Width - 16);
                double r = Math.Max(0, Math.Min(1, (x - 8) / (double)w));
                progress = r;
                Invalidate();
                if (SeekTo != null) SeekTo(r);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(ExplorerTheme.Toolbar);
                int y = Height / 2, left = 8, w = Math.Max(8, Width - 16);
                using (var bg = new SolidBrush(ExplorerTheme.Divider)) g.FillRectangle(bg, left, y - 2, w, 4);
                int fill = (int)Math.Round(w * progress);
                Color acc = ExplorerTheme.Accent(0);
                if (fill > 0) using (var fg = new SolidBrush(acc)) g.FillRectangle(fg, left, y - 2, fill, 4);
                using (var knob = new SolidBrush(acc)) g.FillEllipse(knob, left + fill - 6, y - 6, 12, 12);
            }
        }
    }

    // ───────────────────────────── MainForm 화면 배치 연결 ─────────────────────────────
    public partial class MainForm
    {
        private string layoutTree = "show";     // show(left) · right · hide
        private string layoutFunc = "bottom";   // bottom · top · hide
        private string layoutStatus = "show";   // show · hide
        private string layoutIcons = "text";    // text · icon
        private bool previewSpotExplicit;

        internal ScreenLayoutState CurrentScreenLayout()
        {
            return new ScreenLayoutState
            {
                Preview = previewSpot == "sidebar" && newLayout ? "right" : previewSpot,
                Tree = !showTree ? "hide" : (sidebar.Dock == DockStyle.Right ? "right" : "show"),
                Func = layoutFunc,
                Status = layoutStatus,
                Icons = layoutIcons
            };
        }

        internal void ShowLayoutDialog()
        {
            using (var dlg = new LayoutDialog(CurrentScreenLayout(), ApplyScreenLayout))
                dlg.ShowDialog(this);
        }

        internal void ApplyScreenLayout(ScreenLayoutState st, bool save)
        {
            if (st == null || IsDisposed) return;
            layoutTree = st.Tree;
            layoutFunc = st.Func;
            layoutStatus = st.Status;
            layoutIcons = st.Icons;
            if (st.Preview == "left" || st.Preview == "right" || st.Preview == "bottom" || st.Preview == "float" || st.Preview == "sidebar")
            {
                previewSpotExplicit = true;
                if (previewSpot != st.Preview) PlacePreview(st.Preview);
            }
            bool wantTree = st.Tree != "hide";
            if (showTree != wantTree) { showTree = wantTree; SyncSidebar(); }
            DockStyle treeDock = st.Tree == "right" ? DockStyle.Right : DockStyle.Left;
            if (sidebar.Dock != treeDock) sidebar.Dock = treeDock;
            if (treeSplit.Dock != treeDock) treeSplit.Dock = treeDock;

            Control fb = Controls.Cast<Control>().FirstOrDefault(c => c.Name == "kkplusFuncBar");
            if (fb != null)
            {
                fb.Visible = st.Func != "hide";
                DockStyle fd = st.Func == "top" ? DockStyle.Top : DockStyle.Bottom;
                if (fb.Dock != fd)
                {
                    fb.Dock = fd;
                    if (fd == DockStyle.Top && dashBar != null && dashBar.Parent == fb.Parent)
                        fb.Parent.Controls.SetChildIndex(fb, Math.Max(0, fb.Parent.Controls.GetChildIndex(dashBar) - 1));
                }
            }
            if (mainStatus != null) mainStatus.Visible = st.Status != "hide";
            ApplyDashIconStyle();
            SyncPreviewSpotButton();
            if (save) SaveSession();
        }

        private void ApplyDashIconStyle()
        {
            if (dashBar == null) return;
            var style = layoutIcons == "icon" ? ToolStripItemDisplayStyle.Image : ToolStripItemDisplayStyle.ImageAndText;
            foreach (ToolStripItem item in dashBar.Items)
            {
                if (item is ToolStripButton && item.Image != null) item.DisplayStyle = style;
            }
        }

        internal void SyncPreviewSpotButton()
        {
            if (preview != null) preview.UpdateSpotLabel(previewSpot);
        }

        private ToolStripMenuItem BuildPreviewSpotMenu()
        {
            var menu = new ToolStripMenuItem("미리보기 위치 (왼쪽·오른쪽·아래·따로 창)");
            menu.ToolTipText = "파일 미리보기 창을 왼쪽·오른쪽·아래·따로 창 중 원하는 자리에 놓아요.";
            var choices = new[]
            {
                new[] { "왼쪽에 두기", "left" },
                new[] { "오른쪽에 두기", "right" },
                new[] { "아래에 두기", "bottom" },
                new[] { "따로 창으로 띄우기", "float" },
                new[] { "왼쪽 목록 아래 (원래 자리)", "sidebar" }
            };
            var items = new List<ToolStripMenuItem>();
            foreach (string[] c in choices)
            {
                string spot = c[1];
                var mi = new ToolStripMenuItem(c[0], null, delegate
                {
                    previewSpotExplicit = true;
                    PlacePreview(spot);
                    SyncPreviewSpotButton();
                    SaveSession();
                });
                mi.Tag = spot;
                items.Add(mi);
                menu.DropDownItems.Add(mi);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add(new ToolStripMenuItem("화면 배치 바꾸기…", null, delegate { ShowLayoutDialog(); }));
            menu.DropDownOpening += delegate
            {
                foreach (ToolStripMenuItem mi in items) mi.Checked = String.Equals(previewSpot, mi.Tag as string, StringComparison.OrdinalIgnoreCase);
            };
            return menu;
        }
    }
}
