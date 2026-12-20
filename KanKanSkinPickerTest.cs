#if KANKAN_TESTS
// 12/15 스킨 고르기 카드 화면 시험(숨은 창). KANKAN_TEST_IDEAS_PART=skinpick
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    internal static partial class IdeasTest
    {
        // 모달 스킨 창이 뜨면 act 를 한 번 실행
        private static void WithSkinDialog(Action open, Action<SkinDialog> act)
        {
            bool done = false;
            var timer = new System.Windows.Forms.Timer { Interval = 300 };
            timer.Tick += delegate
            {
                var f = Application.OpenForms.OfType<SkinDialog>().FirstOrDefault(x => x.Visible);
                if (f == null) return;
                timer.Stop(); done = true;
                try { act(f); } catch (Exception ex) { Check("스킨 창 시험", false, ex.ToString()); }
                if (f.Visible && f.DialogResult == DialogResult.None) { f.DialogResult = DialogResult.Abort; f.Hide(); }   // 안 누르고 남으면 닫기
            };
            timer.Start();
            open();
            timer.Dispose();
            if (!done) Check("스킨 창이 열림", false, "");
        }

        // InSettings 는 단계가 길면(안에서 또 창을 열면) 시계가 다시 울려서, 여기서는 한 번만 실행
        private static void SettingsOnce(MainForm form, Action<SettingsDialog> act)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 700 };
            timer.Tick += delegate
            {
                var f = Application.OpenForms.OfType<SettingsDialog>().FirstOrDefault();
                if (f == null) return;
                timer.Stop();
                try { act(f); } catch (Exception ex) { Check("설정 창 시험", false, ex.ToString()); }
                if (f.Visible && f.DialogResult == DialogResult.None) Press(f, L.T("취소"));
            };
            timer.Start();
            form.ShowSettings(SettingsGroup.Appearance);
            timer.Dispose();
        }

        private static void SkinPick()
        {
            int count = SkinSettings.Presets.Length;
            Check("설명 " + SkinPicker.Concepts.Length + "개 = 스킨 " + count + "개 · 서로 다름", SkinPicker.Concepts.Length == count && SkinPicker.Concepts.Distinct().Count() == count, "");
            Session("layout=1", "welcome=0", "tip=0", "welcomed=1", "preview=0", "dashboard=0", "browserFolderCatch=0");
            SkinPalette saved = ExplorerTheme.Palette;
            bool keepBackground = SkinMotion.BackgroundOn;
            var asking = SaveAsk.Answer;
            int asked = 0;
            SaveAsk.Answer = owner => { asked++; return DialogResult.No; };
            try
            {
                var weak = new List<string>(); var hidden = new List<string>(); var clipped = new List<string>(); var weakBtn = new List<string>();
                var weakSide = new List<string>(); var midBreak = new List<string>();
                // 점검 3번: 한 줄 설명은 모두 "바탕 느낌 · ○○ 강조" 한 가지 꼴
                var oddConcept = SkinPicker.Concepts.Where(c => c.Split(new[] { " · " }, StringSplitOptions.None).Length != 2 || !c.EndsWith(" 강조") || c.EndsWith("요")).ToList();
                Check("설명 " + count + "개가 모두 '바탕 · ○○ 강조' 꼴", oddConcept.Count == 0, String.Join(" / ", oddConcept.Take(6).ToArray()));
                Check("움직이는 스킨 6개는 움직임 안내가 풍선에 있음", Enumerable.Range(0, count).All(i => SkinMotion.HasEffect(i) == (SkinPicker.MotionNote(i) != null)), "");
                Check("한국어 줄바꿈은 낱말 단위('미리보기가'를 안 자름)", !SkinDialog.WrapWords("카드를 고르면 위 미리보기가 바뀌어요. [저장]해야 적용돼요.", ExplorerTheme.UiFont(9.5f), 120).Split('\n').Any(l => l.StartsWith("기가") || l.EndsWith("미리보")), "");
                for (int p = 0; p < count; p++)
                {
                    ExplorerTheme.Palette = new SkinPalette(new SkinSettings { Preset = p });
                    string skin = SkinSettings.Presets[p];
                    var palette = ExplorerTheme.Palette;
                    var effect = SkinBackgroundMotion.For(p);
                    Check(skin + " · 배경 효과 안내와 렌더링", CheckBackground(palette, effect), effect.ToString());
                    SkinMotion.BackgroundOn = true;
                    foreach (Kind kind in new[] { Kind.Primary, Kind.Normal, Kind.On, Kind.Quiet })
                    {
                        Color fill, ink, icon;
                        CButton.Tones(kind, false, false, true, out fill, out ink, out icon);
                        double ratio = Contrast(ink, fill);
                        if (ratio < 4.3) weakBtn.Add(skin + " · " + kind + " " + ratio.ToString("0.0"));
                    }
                    using (var dialog = new SkinDialog(new SkinSettings { Preset = p }))
                    {
                        Offscreen(dialog, dialog.Width, dialog.Height);
                        dialog.Show(); Pump(250);
                        var picker = dialog.Picker;
                        var card = picker.Cards[p];
                        if (!card.Checked || picker.SelectedIndex != p || !picker.ClientRectangle.Contains(card.Bounds)) hidden.Add(skin + " " + card.Bounds);
                        foreach (SkinCard one in picker.Cards)
                        {
                            double name = Contrast(one.ForeColor, one.BackColor), note = Contrast(one.NoteInk, one.BackColor);
                            if (name < 4.5 || note < 4.5) weak.Add(skin + " · " + one.Text + " 이름 " + name.ToString("0.0") + " 설명 " + note.ToString("0.0"));
                        }
                        foreach (Control side in dialog.Controls.OfType<Panel>().Where(x => x != picker).SelectMany(x => x.Controls.Cast<Control>()))
                        {
                            if (side.Right > side.Parent.ClientSize.Width) clipped.Add(skin + " · " + side.GetType().Name + " " + side.Text);
                            var label = side as Label;
                            if (label == null) continue;
                            double ink = Contrast(label.ForeColor, side.Parent.BackColor);   // 점검 5번: 오른쪽 설명 글 대비
                            if (ink < 4.5) weakSide.Add(skin + " · " + label.Text.Split('\n')[0] + " " + ink.ToString("0.0"));
                            if (label.MaximumSize.Width > 0)                                  // 점검 4번: 우리가 낱말 단위로 끊은 줄이 다시 안 끊김
                                foreach (string line in label.Text.Split('\n'))
                                    if (TextRenderer.MeasureText(line, label.Font).Width > label.MaximumSize.Width) midBreak.Add(skin + " · " + line);
                        }
                        Shot(dialog, "pick_" + p);
                        if (p == 0)
                        {
                            Check("카드 " + count + "개 · 펼침 목록 '스킨' 없음", picker.Cards.Length == count && !Inside(dialog).OfType<ComboBox>().Any(c => c.AccessibleName == picker.AccessibleName), "");
                            Control right = dialog.Controls.OfType<Panel>().First(x => x != picker);
                            Check("카드 목록이 '대표 색' 바로 왼쪽", picker.Right <= right.Left && right.Left - picker.Right <= 20 && Inside(right).OfType<Label>().Any(l => l.Text == L.T("대표 색")), picker.Right + " / " + right.Left);
                            Check("창이 화면 안", dialog.Width <= Screen.PrimaryScreen.WorkingArea.Width && dialog.Height <= Screen.PrimaryScreen.WorkingArea.Height, dialog.Size.ToString());
                            Note("창 크기 " + dialog.ClientSize + " · 카드 " + card.Size + " · 처음 보이는 카드 " + picker.Cards.Count(c => picker.ClientRectangle.Contains(c.Bounds)) + "개");
                            // 점검 6번: 오른쪽 미리보기가 고른 카드 색을 따라감(밝은 기본 → 어두운 게임·네온 → 다시 기본)
                            var preview = (Panel)Get(dialog, "preview");
                            Func<Color> previewBack = () =>
                            {
                                using (var bmp = new Bitmap(preview.Width, preview.Height))
                                {
                                    preview.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                    return bmp.GetPixel(bmp.Width - 6, 62);
                                }
                            };
                            Color light = previewBack();
                            picker.Cards[3].PerformClick(); Pump(150);
                            Color dark = previewBack();
                            Color want = new SkinPalette(new SkinSettings { Preset = 3 }).Surface;
                            Check("미리보기가 고른 카드 색을 따라감(기본 → 게임·네온 어두움)", light.GetBrightness() > .6 && dark.ToArgb() == want.ToArgb(), light + " → " + dark + " (기대 " + want + ")");
                            picker.Cards[0].PerformClick(); Pump(150);
                            Check("다시 기본 카드 → 미리보기도 밝게", previewBack().ToArgb() == light.ToArgb(), previewBack().ToString());

                            // 점검 2번: 경고는 드롭다운 바로 위 · 색·글꼴을 직접 바꿨을 때만 보임
                            var warn = (Label)Get(dialog, "warn");
                            var combos = Inside(dialog).OfType<ComboBox>().ToList();
                            int firstCombo = combos.Min(c => c.Top), previewTop = preview.Top;
                            Check("처음엔(직접 바꾼 색 없음) 경고 숨김", !dialog.WarnShown && !warn.Visible, "");
                            combos[0].SelectedIndex = 1; Pump(80);
                            int firstComboShown = combos.Min(c => c.Top);
                            Check("색을 하나 바꾸면 경고가 드롭다운 바로 위에 보임", dialog.WarnShown && warn.Visible && warn.Bottom <= firstComboShown && firstComboShown - warn.Bottom <= 16 && firstComboShown > firstCombo && preview.Top > previewTop,
                                "경고 " + warn.Top + "~" + warn.Bottom + " · 첫 칸 " + firstCombo + "→" + firstComboShown);
                            Shot(dialog, "pick_warn");
                            picker.Cards[0].PerformClick(); Pump(80);
                            Check("바꾼 칸이 그대로면 경고 유지(같은 카드)", dialog.WarnShown, "");
                            picker.Cards[2].PerformClick(); Pump(80);
                            Check("카드를 바꾸면 색이 기본으로 → 경고 다시 숨김 · 칸 제자리", !dialog.WarnShown && combos.Min(c => c.Top) == firstCombo && preview.Top == previewTop, combos.Min(c => c.Top) + " / " + firstCombo);
                            foreach (var c in combos) c.SelectedIndex = 1;
                            picker.Cards[13].PerformClick(); Pump(150);
                            var now = dialog.Selection;
                            Check("카드를 누르면 그 스킨 · 색·글꼴은 기본으로", now.Preset == 13 && now.Background == 0 && now.Banner == 0 && now.Tab == 0 && now.Font == 0 && picker.Cards.Count(c => c.Checked) == 1, now.Preset + " " + now.Background);
                            Check("고른 카드 색이 바뀜", picker.Cards[13].BackColor == ExplorerTheme.Tab && picker.Cards[0].BackColor == ExplorerTheme.Field, "");

                            picker.Cards[1].PerformClick(); picker.Cards[1].Select(); Pump(100);
                            typeof(Control).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(picker.Cards[1], new object[] { Keys.Right });
                            Pump(150);
                            Note("방향키 → 다음 카드: 고른 번호 " + picker.SelectedIndex + " (화면 밖 창이라 참고용)");

                            asked = 0; dialog.Close(); Pump(100);
                            Check("카드를 바꾼 뒤 X → 저장할지 물음", asked == 1, asked.ToString());
                        }
                        else dialog.Close();
                    }
                }
                Check("모든 스킨에서 카드 이름·설명 대비 4.5 이상", weak.Count == 0, String.Join(" / ", weak.Take(6).ToArray()));
                Check("모든 스킨에서 단추(Primary·Normal·On·Quiet) 글자 대비 4.3 이상", weakBtn.Count == 0, String.Join(" / ", weakBtn.Take(6).ToArray()));
                Check("열면 고른 카드가 보임", hidden.Count == 0, String.Join(" / ", hidden.Take(6).ToArray()));
                Check("오른쪽 칸 글자·칸이 옆으로 안 잘림", clipped.Count == 0, String.Join(" / ", clipped.Take(6).ToArray()));
                Check("모든 스킨에서 오른쪽 설명·경고 글 대비 4.5 이상", weakSide.Count == 0, String.Join(" / ", weakSide.Take(6).ToArray()));
                Check("모든 스킨에서 오른쪽 글 줄이 낱말 중간에서 안 끊김", midBreak.Count == 0, String.Join(" / ", midBreak.Take(6).ToArray()));
                int animatedCount = Enumerable.Range(0, count).Count(i => SkinMotion.HasEffect(i));
                int backgroundCount = Enumerable.Range(0, count).Select(SkinBackgroundMotion.For).Distinct().Count(k => k != SkinBackgroundMotion.Kind.None);
                Check("배경 효과 8종", backgroundCount == 8, backgroundCount.ToString());
                Check("전체 스킨 47개(v1.9.8 4칸 스킨 7개 더함 · 밝은 청록은 기본 스킨) · 움직이는 스킨 6개", count == 47 && animatedCount == 6, count + " / " + animatedCount);
                // 신규 10종(30~39) 이름·차콜 모노 기준 색(#121212 / #71717A) 확인
                var mono = new SkinPalette(new SkinSettings { Preset = 39 });
                Check("차콜 모노 기준 색(#121212 / #71717A)", mono.Surface.ToArgb() == unchecked((int)0xFF121212) && mono.Accent.ToArgb() == unchecked((int)0xFF71717A),
                    "#" + (mono.Surface.ToArgb() & 0xFFFFFF).ToString("X6") + " / #" + (mono.Accent.ToArgb() & 0xFFFFFF).ToString("X6"));
                ExplorerTheme.Palette = saved;

                // 설정 창에서 여는 길: [저장]·[취소]가 값 유지 규칙대로 + 움직이는 스킨 끄기 토글 확인
                bool keepMotionOff = SkinMotion.Off;
                bool? keepFxAllow = Fx.TestAllow;
                using (var form = Open())
                {
                    string skinFile = (string)Get(form, "skinPath");
                    Func<int> preset = () => ((SkinSettings)Get(form, "skin")).Preset;
                    Func<string> disk = () => File.Exists(skinFile) ? File.ReadAllText(skinFile) : "";
                    Func<Control, Button> openButton = d => Inside(d).OfType<Button>().First(b => b.Text.StartsWith(L.T("스킨 고르기 (카드 보기)"), StringComparison.Ordinal));
                    string was = disk(); int before = preset();
                    SettingsOnce(form, d =>
                    {
                        var button = openButton(d);
                        Check("설정에 스킨 펼침 목록 없음 · 카드 단추에 지금 스킨 이름", !Inside(d).OfType<ComboBox>().Any(c => c.AccessibleName == L.T("스킨")) && button.Text.EndsWith(SkinSettings.Presets[before]), button.Text);
                        ((ScrollableControl)button.Parent).ScrollControlIntoView(button); Pump(150);
                        Shot(d, "pick_settings");
                        WithSkinDialog(button.PerformClick, s => { s.Picker.Cards[10].PerformClick(); Press(s, L.T("취소")); });
                        Check("스킨 창 [취소] = 그대로", preset() == before && disk() == was, preset().ToString());
                        WithSkinDialog(openButton(d).PerformClick, s => { s.Picker.Cards[10].PerformClick(); Press(s, L.T("저장")); });
                        Check("스킨 창 [저장] = 바로 적용 · 파일에 씀 · 단추 이름 갱신", preset() == 10 && disk().Contains("preset=10") && openButton(d).Text.EndsWith(SkinSettings.Presets[10]), preset() + " " + openButton(d).Text);
                        Press(d, L.T("취소"));
                    });
                    Check("설정 [취소] 뒤에도 스킨 창에서 저장한 값은 남음", preset() == 10 && disk().Contains("preset=10"), preset().ToString());
                    SettingsOnce(form, d =>
                    {
                        Press(d, L.T("기본값으로 되돌리기"));
                        Check("기본값으로 되돌리기 = 기본 스킨", preset() == 0, preset().ToString());
                        Press(d, L.T("취소"));
                    });
                    Check("그 뒤 [취소] = 저장해 둔 스킨으로", preset() == 10 && disk().Contains("preset=10"), preset().ToString());

                    // 움직이는 스킨 끄기 동작·타이머 정지·세션 저장 확인
                    var applySkin = typeof(MainForm).GetMethod("ApplySelectedSkin", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    Fx.TestAllow = true;
                    SkinMotion.Off = false;
                    Check("설정이 없는 옛 파일에서 새 효과 기본값 꺼짐", !SkinMotion.BackgroundOn, "");
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = 20 } });   // 무지개 · 일곱빛
                    int ticksBefore = SkinMotion.Ticks;
                    Pump(260);
                    bool ticked = SkinMotion.ClockOn && SkinMotion.Ticks > ticksBefore;
                    Check("움직이는 스킨(일곱빛) 켜짐 → 타이머 동작", ticked, "clock=" + SkinMotion.ClockOn + " ticks=" + (SkinMotion.Ticks - ticksBefore));
                    SettingsOnce(form, d =>
                    {
                        var toggle = Inside(d).OfType<CheckBox>().First(c => c.Text == L.T("움직이는 스킨 끄기 (정적 색으로만 보기)"));
                        toggle.Checked = true; Pump(120);
                        Check("움직이는 스킨 끄기 토글 켜면 타이머 즉시 정지", SkinMotion.Off && !SkinMotion.ClockOn && !SkinMotion.ActiveFor(20), "clock=" + SkinMotion.ClockOn);
                        Press(d, L.T("저장"));
                    });
                    string sess = File.ReadAllText(Path.Combine(Store.Dir, "session.txt"));
                    Check("움직이는 스킨 끄기 설정이 session.txt에 저장됨", sess.Contains("skinMotionOff=1") && SkinMotion.Off && !SkinMotion.ClockOn, "");
                    SkinMotion.Off = false;
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = 24 } });   // 고대비 · 또렷(정적)
                    Pump(320);
                    Check("정적 스킨(고대비)은 타이머 안 켬", !SkinMotion.ClockOn, "clock=" + SkinMotion.ClockOn);

                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = 30 } });
                    Pump(300);
                    SettingsOnce(form, d =>
                    {
                        var toggle = Inside(d).OfType<CheckBox>().First(c => c.Text == L.T("스킨 배경 효과 켜기"));
                        toggle.Checked = true;
                        int beforeTicks = SkinMotion.Ticks;
                        Pump(180);
                        Check("효과 켜면 빙하에서 타이머 작동", SkinBackgroundMotion.ActiveFor(30) &&
                            SkinMotion.ClockOn && SkinMotion.Ticks > beforeTicks, "");
                        Press(d, L.T("취소"));
                    });
                    Check("취소하면 새 효과와 타이머 꺼짐", !SkinMotion.BackgroundOn && !SkinMotion.ClockOn, "");
                    SettingsOnce(form, d =>
                    {
                        Inside(d).OfType<CheckBox>().First(c => c.Text == L.T("스킨 배경 효과 켜기")).Checked = true;
                        Press(d, L.T("저장"));
                    });
                    Check("저장하면 새 효과 기록", File.ReadAllText(Path.Combine(Store.Dir, "session.txt")).Contains("skinBackgroundOn=1"), "");
                    Shot(form, "background_on_30");
                    SkinMotion.BackgroundOn = false;
                    SkinMotion.Sync();
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = 24 } });
                    Pump(300);

                    // 스킨 전환 물결 효과 확인(켜짐→0.22초 뒤 종료·덮개 0, 끄기→시작 안 함)
                    int ripple0 = SkinRipple.Starts;
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = 30 } });   // 북유럽 빙하
                    Check("스킨 전환 시 물결 효과 시작 · 덮개 1개", SkinRipple.Starts == ripple0 + 1 && SkinRipple.ActiveCount == 1, "starts=" + (SkinRipple.Starts - ripple0) + " active=" + SkinRipple.ActiveCount);
                    Pump(90); Shot(form, "ripple_mid_30");
                    Pump(320);
                    Check("물결 효과 0.22초 뒤 자동 종료 · 덮개 0 · 시계 정지", SkinRipple.ActiveCount == 0 && !FxRun.ClockOn, "active=" + SkinRipple.ActiveCount + " clock=" + FxRun.ClockOn);
                    Fx.TestAllow = false;
                    int rippleOff = SkinRipple.Starts;
                    applySkin.Invoke(form, new object[] { new SkinSettings { Preset = 39 } });   // 차콜 모노
                    Pump(120);
                    Check("움직임 효과 끄면 스킨 전환 물결 없음", SkinRipple.Starts == rippleOff && SkinRipple.ActiveCount == 0, "starts=" + (SkinRipple.Starts - rippleOff));
                    Fx.TestAllow = true;

                    // PC 부담 측정(정적 스킨 vs 움직이는 스킨 3종 vs 끄기 상태, 각 3초)
                    Func<int, bool, string> measure = (p, off) =>
                    {
                        SkinMotion.Off = off;
                        applySkin.Invoke(form, new object[] { new SkinSettings { Preset = p } });
                        Pump(320);
                        var proc = Process.GetCurrentProcess();
                        GC.Collect(); GC.WaitForPendingFinalizers();
                        proc.Refresh();
                        long memStart = proc.WorkingSet64;
                        TimeSpan cpuStart = proc.TotalProcessorTime;
                        int t0 = SkinMotion.Ticks;
                        var sw = Stopwatch.StartNew();
                        while (sw.ElapsedMilliseconds < 3000) { Application.DoEvents(); System.Threading.Thread.Sleep(25); }
                        sw.Stop();
                        proc.Refresh();
                        double cpuMs = (proc.TotalProcessorTime - cpuStart).TotalMilliseconds;
                        double cpuPct = cpuMs / sw.Elapsed.TotalMilliseconds * 100.0;
                        double memMb = proc.WorkingSet64 / (1024.0 * 1024.0);
                        double memDeltaMb = (proc.WorkingSet64 - memStart) / (1024.0 * 1024.0);
                        return SkinSettings.Presets[p] + (off ? "(끄기)" : "(켜기)") + " CPU " + cpuPct.ToString("0.00") + "%(" + cpuMs.ToString("0") + "ms/3s) · 메모리 " + memMb.ToString("0.0") + "MB(변화 " + (memDeltaMb >= 0 ? "+" : "") + memDeltaMb.ToString("0.0") + "MB) · 틱 " + (SkinMotion.Ticks - t0);
                    };
                    string mStatic = measure(0, false);
                    string mRainbow = measure(20, false);
                    string mAurora = measure(22, false);
                    string mFirefly = measure(27, false);
                    string mOff = measure(22, true);
                    Note("PC 부담 측정: " + mStatic);
                    Note("PC 부담 측정: " + mRainbow);
                    Note("PC 부담 측정: " + mAurora);
                    Note("PC 부담 측정: " + mFirefly);
                    Note("PC 부담 측정: " + mOff);
                    Check("움직이는 스킨 PC 부담 측정 완료", true, mAurora);

                    SkinMotion.Off = keepMotionOff;
                    Fx.TestAllow = keepFxAllow;
                    form.Close();
                }
            }
            finally { SkinMotion.BackgroundOn = keepBackground; SkinMotion.Sync(); SaveAsk.Answer = asking; ExplorerTheme.Palette = saved; }
        }

        private static bool CheckBackground(SkinPalette palette, SkinBackgroundMotion.Kind effect)
        {
            string help = SkinBackgroundMotion.Help(palette.Preset);
            if (effect == SkinBackgroundMotion.Kind.None) return palette.Preset == 24 && help == null;
            if (String.IsNullOrEmpty(help)) return false;
            using (var first = new Bitmap(440, 36))
            using (var second = new Bitmap(first.Width, first.Height))
            {
                PaintBackgroundFrame(first, palette, 2);
                PaintBackgroundFrame(second, palette, 4);
                bool changed = false, moved = false;
                double minimum = Math.Min(4.5, Contrast(palette.Muted, palette.Toolbar));
                for (int y = 0; y < first.Height; y++)
                    for (int x = 0; x < first.Width; x++)
                    {
                        Color pixel = first.GetPixel(x, y);
                        if (pixel.ToArgb() != palette.Toolbar.ToArgb())
                        {
                            changed = true;
                            if (Contrast(palette.Muted, pixel) + 0.03 < minimum) return false;
                        }
                        if (pixel.ToArgb() != second.GetPixel(x, y).ToArgb()) moved = true;
                    }
                return changed && moved;
            }
        }

        private static void PaintBackgroundFrame(Bitmap bitmap, SkinPalette palette, double seconds)
        {
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(palette.Toolbar);
                SkinBackgroundMotion.Paint(graphics, new Rectangle(Point.Empty, bitmap.Size),
                    palette, palette.Toolbar, palette.Muted, seconds);
            }
        }
    }
}
#endif
