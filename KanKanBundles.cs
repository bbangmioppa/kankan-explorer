using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KanKan
{
    // 폴더 묶음(12/7 아이디어 1) = 즐겨찾기의 '그룹'. 따로 저장 파일을 만들지 않고 favorites.txt 의 그룹 칸(3번째)을 그대로 쓴다.
    // 새로 되는 것: 열린 폴더들을 한 번에 묶음으로 저장 · 묶음 한 번에 열기(지금 칸의 탭 / 칸마다 나눠) · 묶음 이름 바꾸기·지우기.
    internal static class FolderBundles
    {
        internal const int OpenLimit = 20;   // 한 번에 여는 탭 수(너무 많으면 화면이 잠깐 굳음)

        internal static List<string> Names(List<string[]> favorites)
        {
            return favorites.Select(f => FavoriteStyle.At(f, 2)).Where(g => g.Length > 0)
                .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static bool In(string[] row, string group)
        {
            return String.Equals(FavoriteStyle.At(row, 2), group, StringComparison.CurrentCultureIgnoreCase);
        }

        private static bool SamePath(string a, string b)
        {
            return String.Equals((a ?? "").TrimEnd('\\'), (b ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        internal static List<string> Paths(List<string[]> favorites, string group)
        {
            return favorites.Where(f => In(f, group)).Select(f => f[1]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // 묶음 내용을 paths 로 맞춘다. 이미 그 묶음에 있던 폴더는 줄(이름·색·아이콘)을 그대로 둔다. 그룹 밖·다른 묶음의 줄은 안 건드림.
        internal static void Save(List<string[]> favorites, string group, IList<string> paths)
        {
            favorites.RemoveAll(f => In(f, group) && !paths.Any(p => SamePath(p, f[1])));
            foreach (string path in paths)
                if (!favorites.Any(f => In(f, group) && SamePath(f[1], path)))
                    favorites.Add(new[] { FavoriteStyle.Clean(Places.ShortName(path)), path, group, "", "" });
        }

        internal static void Rename(List<string[]> favorites, string group, string name)
        {
            for (int i = 0; i < favorites.Count; i++)
            {
                if (!In(favorites[i], group)) continue;
                string[] row = Enumerable.Range(0, Math.Max(5, favorites[i].Length)).Select(n => FavoriteStyle.At(favorites[i], n)).ToArray();
                row[2] = name;
                favorites[i] = row;
            }
        }

        internal static int Delete(List<string[]> favorites, string group) { return favorites.RemoveAll(f => In(f, group)); }
    }

    internal sealed class BundleSaveDialog : Form
    {
        internal readonly TextBox Name_ = new TextBox();
        internal readonly CheckedListBox Folders = new CheckedListBox();

        internal BundleSaveDialog(IList<string> open, string suggested)
        {
            Text = L.T("폴더 묶음으로 저장");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = ExplorerTheme.UiFont(9.5f);
            ClientSize = new Size(520, 400);
            var nameLabel = new Label { Text = L.T("묶음 이름 (예: 월말 정산, 공사 서류)") };
            nameLabel.SetBounds(14, 12, 492, 22);
            Name_.SetBounds(14, 36, 492, 28);
            Name_.Text = suggested;
            Name_.AccessibleName = L.T("묶음 이름");
            var listLabel = new Label { Text = L.T("묶음에 넣을 폴더 (지금 열린 탭들)") };
            listLabel.SetBounds(14, 76, 492, 22);
            Folders.SetBounds(14, 100, 492, 232);
            Folders.CheckOnClick = true;
            Folders.IntegralHeight = false;
            Folders.HorizontalScrollbar = true;
            Folders.AccessibleName = L.T("묶음에 넣을 폴더");
            foreach (string path in open) Folders.Items.Add(path, true);
            var ok = new RoundedButton { Text = L.T("저장"), DialogResult = DialogResult.OK };
            ok.SetBounds(182, 348, 324, 36);
            var cancel = new RoundedButton { Text = L.T("취소"), DialogResult = DialogResult.Cancel };
            cancel.SetBounds(14, 348, 160, 36);
            Controls.AddRange(new Control[] { nameLabel, Name_, listLabel, Folders, ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
            var tip = new ToolTip();
            tip.SetToolTip(Name_, L.T("일할 때마다 같이 여는 폴더들에 붙일 이름이에요."));
            tip.SetToolTip(Folders, L.T("빼고 싶은 폴더는 체크를 풀어요."));
            Disposed += delegate { tip.Dispose(); };
            MainForm.SkinDialog(this);
            Folders.BackColor = ExplorerTheme.Field;
            Folders.ForeColor = ExplorerTheme.Text;
        }

        internal List<string> Chosen { get { return Folders.CheckedItems.Cast<string>().ToList(); } }
    }

    public partial class MainForm
    {
        // 새 작은 창용: 색을 입힌 뒤 글꼴은 한 크기로 맞추고, 96dpi 기준 자리값을 화면 배율·글자 크기만큼 키운다.
        internal static void SkinDialog(Form form)
        {
            ApplySkinTo(form);
            InheritFont(form);
            form.Font = ExplorerTheme.UiFont(9.5f);
            float unit;
            using (var g = form.CreateGraphics()) unit = g.DpiX / 96f * Math.Max(1f, ExplorerTheme.Zoom);
            if (unit < 1.01f) return;
            form.Scale(new System.Drawing.SizeF(unit, unit));
            foreach (ListView list in form.Controls.OfType<ListView>())
                foreach (ColumnHeader column in list.Columns) column.Width = (int)(column.Width * unit);
        }

        private static void InheritFont(Control control)
        {
            foreach (Control child in control.Controls) { child.Font = null; InheritFont(child); }
        }

        // 점검에서 확인 창 대신 답하려고(평소엔 null = 진짜 확인 창)
        internal static Func<string, bool> BundleConfirm;
        internal string LastBundleNotice;

        private bool AskBundle(string text)
        {
            if (BundleConfirm != null) return BundleConfirm(text);
            return MessageBox.Show(this, text, L.T("폴더 묶음"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        // 보이는 칸에 열린 탭의 폴더(내 PC·휴지통 같은 가상 자리는 뺌), 보고 있는 칸부터
        internal List<string> OpenFolderList()
        {
            var order = new[] { Active }.Concat(panes.Take(PaneCount).Where(p => p != Active));
            return order.SelectMany(p => p.AllPaths()).Where(BrowserFolderCatch.IsFileSystemPath)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void SaveBundleDialog()
        {
            var open = OpenFolderList();
            if (open.Count == 0) { ShowBundleNotice(L.T("묶을 폴더가 없어요. 폴더를 먼저 열어 주세요.")); return; }
            // 묶음을 지운 뒤에도 이미 있는 이름(예: '묶음 2')을 처음 제안하지 않게 빈 번호를 찾는다
            var taken = FolderBundles.Names(favorites);
            int number = taken.Count + 1;
            while (taken.Contains(L.F("묶음 {0}", number), StringComparer.CurrentCultureIgnoreCase)) number++;
            using (var dialog = new BundleSaveDialog(open, L.F("묶음 {0}", number)))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SaveBundle(dialog.Name_.Text, dialog.Chosen);
            }
        }

        internal bool SaveBundle(string name, IList<string> paths)
        {
            name = FavoriteStyle.Clean(name);
            if (name.Length == 0 || paths.Count == 0) { ShowBundleNotice(L.T("묶음 이름과 폴더를 하나 이상 골라 주세요.")); return false; }
            if (FolderBundles.Names(favorites).Contains(name, StringComparer.CurrentCultureIgnoreCase) &&
                !AskBundle(L.F("'{0}' 묶음이 이미 있어요.\n지금 고른 폴더 {1}개로 바꿀까요?\n(폴더·파일은 안 지워져요)", name, paths.Count))) return false;
            FolderBundles.Save(favorites, name, paths);
            FavoritesChanged();
            status.Text = L.F("  폴더 묶음 '{0}' 저장 · {1}개 (즐겨찾기 메뉴 > 폴더 묶음)", name, paths.Count);
            return true;
        }

        private void RenameBundle(string group)
        {
            string name = InputBox.Show(this, L.T("새 묶음 이름"), L.T("묶음 이름 바꾸기"), group);
            if (name != null) RenameBundle(group, name);
        }

        internal void RenameBundle(string group, string name)
        {
            name = FavoriteStyle.Clean(name);
            if (name.Length == 0 || name == group) return;
            if (!String.Equals(name, group, StringComparison.CurrentCultureIgnoreCase) &&
                FolderBundles.Names(favorites).Contains(name, StringComparer.CurrentCultureIgnoreCase) &&
                !AskBundle(L.F("'{0}' 묶음이 이미 있어요. 두 묶음을 합칠까요?", name))) return;
            FolderBundles.Rename(favorites, group, name);
            FavoritesChanged();
            status.Text = L.F("  묶음 이름을 바꿨어요: {0}", name);
        }

        internal void DeleteBundle(string group)
        {
            int count = favorites.Count(f => String.Equals(FavoriteStyle.At(f, 2), group, StringComparison.CurrentCultureIgnoreCase));
            if (count == 0 || !AskBundle(L.F("'{0}' 묶음을 지울까요?\n즐겨찾기에서 {1}개 줄이 빠져요. 폴더와 파일은 안 지워져요.", group, count))) return;
            FolderBundles.Delete(favorites, group);
            FavoritesChanged();
            status.Text = L.F("  묶음을 지웠어요: {0}", group);
        }

        private void FavoritesChanged()
        {
            Store.WritePairs("favorites.txt", favorites);
            FillTree();
        }

        private void ShowBundleNotice(string message)
        {
            LastBundleNotice = message;
            status.Text = "  " + message;
            ShowUndoSkipped(message, false);
        }

        private bool openingBundle;

        // 묶음 한 번에 열기. 폴더가 있는지는 뒤에서 확인(끊긴 USB·네트워크에도 화면이 안 멈춤) → 있는 것만 연다.
        internal void OpenBundle(string group, bool spread)
        {
            if (openingBundle) return;
            var paths = FolderBundles.Paths(favorites, group);
            if (paths.Count == 0) return;
            int cut = Math.Max(0, paths.Count - FolderBundles.OpenLimit);
            if (cut > 0) paths = paths.Take(FolderBundles.OpenLimit).ToList();
            openingBundle = true;
            status.Text = L.F("  '{0}' 묶음 폴더를 확인하는 중…", group);
            var found = new bool[paths.Count];
            var checks = paths.Select((path, i) =>
            {
                var done = new System.Threading.ManualResetEvent(false);
                var thread = new System.Threading.Thread(delegate()
                {
                    try { found[i] = path.StartsWith("::") || Directory.Exists(path); }
                    catch (Exception ex) { Program.Log("묶음 확인: " + ex.Message); }
                    done.Set();
                }) { IsBackground = true };
                thread.Start();
                return done;
            }).ToArray();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var ready = new bool[paths.Count];
                for (int i = 0; i < checks.Length; i++)
                    ready[i] = checks[i].WaitOne((int)Math.Max(0, 3000 - watch.ElapsedMilliseconds)) && found[i];
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        openingBundle = false;
                        if (IsDisposed) return;
                        FinishOpenBundle(group, paths, ready, spread, cut);
                    });
                }
                catch (InvalidOperationException) { openingBundle = false; }
            });
        }

        private void FinishOpenBundle(string group, List<string> paths, bool[] ready, bool spread, int cut)
        {
            var good = paths.Where((p, i) => ready[i]).ToList();
            var bad = paths.Where((p, i) => !ready[i]).ToList();
            var targets = spread ? panes.Take(PaneCount).ToArray() : new[] { Active };
            int start = spread ? Array.IndexOf(targets, Active) : 0;
            var shown = new HashSet<Pane>();
            for (int i = 0; i < good.Count; i++)
            {
                Pane pane = targets[(Math.Max(0, start) + i) % targets.Length];
                bool select = shown.Add(pane);   // 칸마다 첫 폴더를 앞에 보임
                int existing = pane.TabIndexOf(good[i]);
                if (existing >= 0) { if (select) pane.Tabs.SelectedIndex = existing; }
                else pane.NewTab(good[i], select);
            }
            string message = L.F("'{0}' 묶음 {1}개 열었어요.", group, good.Count);
            if (bad.Count > 0)
                message += L.F(" 못 찾아 건너뜀 {0}개: {1}{2}", bad.Count, String.Join(", ", bad.Take(3).Select(Places.ShortName).ToArray()), (bad.Count > 3 ? " …" : ""));
            if (cut > 0) message += L.F(" (한 번에 {0}개까지 · 나머지 {1}개는 안 열었어요)", FolderBundles.OpenLimit, cut);
            LastBundleNotice = message;
            status.Text = "  " + message;
            if (bad.Count > 0 || cut > 0) ShowUndoSkipped(message, false);
        }

        // 즐겨찾기 메뉴의 '폴더 묶음' 하위 메뉴
        private ToolStripMenuItem BundleMenu()
        {
            var menu = new ToolStripMenuItem(L.T("폴더 묶음"));
            var save = new ToolStripMenuItem(L.T("지금 열린 폴더들을 묶음으로 저장…"), null, delegate { SaveBundleDialog(); });
            HelpTable.Tip(save);
            menu.DropDownItems.Add(save);
            menu.DropDownItems.Add(new ToolStripSeparator());
            var names = FolderBundles.Names(favorites);
            if (names.Count == 0) menu.DropDownItems.Add(new ToolStripMenuItem(L.T("(아직 없어요)")) { Enabled = false });
            foreach (string n in names)
            {
                string group = n;
                var paths = FolderBundles.Paths(favorites, group);
                var one = new ToolStripMenuItem(L.F("{0}  ({1}개)", group.Replace("&", "&&"), paths.Count)) { ToolTipText = String.Join("\n", paths.Take(10).ToArray()) };
                AddBundleItems(one.DropDownItems, group);
                menu.DropDownItems.Add(one);
            }
            menu.ToolTipText = HelpTable.TipOf(L.T("폴더 묶음"));
            return menu;
        }

        private void AddBundleItems(ToolStripItemCollection items, string group)
        {
            items.Add(new ToolStripMenuItem(L.T("이 묶음 모두 열기"), null, delegate { OpenBundle(group, false); }));
            items.Add(new ToolStripMenuItem(L.T("칸마다 나눠 열기"), null, delegate { OpenBundle(group, true); }) { Enabled = PaneCount > 1 });
            items.Add(new ToolStripMenuItem(L.T("묶음 이름 바꾸기…"), null, delegate { RenameBundle(group); }));
            items.Add(new ToolStripMenuItem(L.T("묶음 지우기…"), null, delegate { DeleteBundle(group); }));
            HelpTable.Tips(items);
        }
    }

    public partial class Pane
    {
        internal int TabIndexOf(string path)
        {
            string key = (path ?? "").TrimEnd('\\');
            for (int i = 0; i < Tabs.TabPages.Count; i++)
            {
                BrowserHost h = Tabs.TabPages[i].Controls.Count > 0 ? Tabs.TabPages[i].Controls[0] as BrowserHost : null;
                if (h != null && String.Equals((h.ParsingName ?? "").TrimEnd('\\'), key, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }
    }
}
