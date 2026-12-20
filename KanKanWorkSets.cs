using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKan
{
    internal static class WorkSetFiles
    {
        internal const string Extension = "칸칸 작업 세트 (*.kankan-layout)|*.kankan-layout";
        private const string Version = "kankan-layout=1";
        private const string End = "end=kankan-layout";
        private const int MaxBytes = 1024 * 1024;
        private static readonly Regex Pane = new Regex(@"^pane[0-3]$");
        private static readonly Regex PaneInfo = new Regex(@"^pane(?:Look|Colors|Pins|Name|Zoom|Order)[0-3]$");
        private static readonly Regex TabView = new Regex(@"^tabView[0-3]\.\d+$");
        private static readonly string[] LookKeys = { "preset", "font", "background", "banner", "tab" };
        private static readonly HashSet<string> SafeKeys = new HashSet<string>(new[] {
            "layout", "active", "splits", "tree", "window", "preview", "welcome", "welcomeStrip", "showExtensions", "scrollBars",
            "breadcrumbs", "autoFolderTab", "duplicateTabs", "restoreTabViews", "barsVersion", "todayKey",
            "skinPreset", "skinFont", "skinBackground", "skinBanner", "skinTab", "skinFamily"
        });

        internal static List<string> Capture(IEnumerable<string> session, SkinSettings skin)
        {
            var lines = new List<string> { Version };
            lines.AddRange(session.Where(line => Allowed(Key(line), false)));
            lines.AddRange(new[] { "skinPreset=" + skin.Preset, "skinFont=" + skin.Font, "skinBackground=" + skin.Background,
                "skinBanner=" + skin.Banner, "skinTab=" + skin.Tab, "skinFamily=" + (skin.FontFamilyName ?? "") });
            lines.Add(End);
            return lines;
        }

        private static string Key(string line)
        {
            int separator = line.IndexOf('=');
            return separator > 0 ? line.Substring(0, separator) : "";
        }

        private static bool Allowed(string key, bool portable)
        {
            if (portable && (key.StartsWith("paneName", StringComparison.Ordinal) || key == "skinFamily")) return false;
            return SafeKeys.Contains(key) || Pane.IsMatch(key) || PaneInfo.IsMatch(key) || (!portable && TabView.IsMatch(key))
                || Shortcuts.All.Any(shortcut => key == "keys." + shortcut.Id);
        }

        private static bool IsFolderAddress(string path, bool portable)
        {
            if (path == Places.ThisPC || path == Places.RecycleBin) return true;
            // 라이브러리 같은 가상 폴더 탭이 있어도 저장은 되게 해요(불러올 때는 건너뜀 · 공유 파일에는 안 담음).
            if (!portable && path.StartsWith("::{", StringComparison.Ordinal)) return true;
            bool local = path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\';
            if (local) return path.Substring(2).IndexOfAny(new[] { ':', '/', '?', '*', '<', '>', '|', '"' }) < 0;
            return !portable && path.StartsWith(@"\\", StringComparison.Ordinal) &&
                path.Substring(2).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries).Length >= 1 &&   // \\서버만 연 탭도 저장돼요
                path.Substring(2).IndexOfAny(new[] { ':', '/', '?', '*', '<', '>', '|', '"' }) < 0 &&
                !path.StartsWith(@"\\.\", StringComparison.Ordinal);
        }

        internal static IEnumerable<string> Folders(Dictionary<string, string> set)
        {
            return set.Where(pair => Pane.IsMatch(pair.Key)).SelectMany(pair => pair.Value.Split('\t').Skip(1))
                .Where(path => path.Length > 0 && path != Places.ThisPC && path != Places.RecycleBin)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        internal static Dictionary<string, string> Read(string path, bool portable)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), true))
            {
                if (stream.Length > MaxBytes) throw new InvalidDataException(L.T("작업 세트 파일이 너무 커요."));
                string line = reader.ReadLine();
                bool header = line == Version;
                if (portable && !header) throw Invalid();
                if (header) line = reader.ReadLine();
                while (line != null && (!header || line != End))
                {
                    string key = Key(line);
                    if (key.Length == 0 || !Allowed(key, portable) || values.ContainsKey(key)) throw Invalid();
                    string value = line.Substring(key.Length + 1);
                    if (value.Any(c => char.IsControl(c) && c != '\t')) throw Invalid();
                    if (Pane.IsMatch(key))
                    {
                        string[] tabs = value.Split('\t');
                        int selected;
                        if (tabs.Length > 1025 || !int.TryParse(tabs[0], out selected) || selected < -1 || selected >= tabs.Length - 1 ||
                            tabs.Skip(1).Any(folder => folder.Length > 1024 || (folder.Length > 0 && !IsFolderAddress(folder, portable))))
                            throw Invalid();
                    }
                    if (!Pane.IsMatch(key) && !ValidValue(key, value)) throw Invalid();
                    values.Add(key, value);
                    line = reader.ReadLine();
                }
                if (header && (line != End || reader.ReadLine() != null)) throw Invalid();
            }
            string layout;
            if (!values.TryGetValue("layout", out layout) || !new[] { "1", "2", "21", "3", "31", "4" }.Contains(layout)
                || Enumerable.Range(0, 4).Any(i => !values.ContainsKey("pane" + i))) throw Invalid();
            return values;
        }

        private static bool ValidValue(string key, string value)
        {
            int number;
            if (key.StartsWith("keys.", StringComparison.Ordinal)) return int.TryParse(value, out number);
            if (key.StartsWith("paneLook", StringComparison.Ordinal))
            {
                FolderLook look;
                return Enum.TryParse(value, out look) && Enum.IsDefined(typeof(FolderLook), look);
            }
            if (key.StartsWith("paneName", StringComparison.Ordinal) || key == "skinFamily") return value.Length <= 128;
            if (TabView.IsMatch(key)) return true;
            if (key.StartsWith("paneOrder", StringComparison.Ordinal)) return value == ListOrder.Parse(value).ToString();
            if (key == "splits" || key == "window" || key.StartsWith("panePins", StringComparison.Ordinal)
                || key.StartsWith("paneColors", StringComparison.Ordinal))
                return (key != "window" || value.Split(',').Length == 5) &&
                    (value.Length == 0 || value.Split(',').All(part => int.TryParse(part, out number)));
            return int.TryParse(value, out number);
        }

        private static InvalidDataException Invalid()
        {
            return new InvalidDataException(L.T("칸칸 작업 세트 파일을 읽을 수 없어요. 파일 형식이나 내용을 확인해 주세요."));
        }

        internal static List<string> Lines(Dictionary<string, string> values, bool portable)
        {
            var lines = new List<string> { Version };
            foreach (var pair in values.Where(pair => Allowed(pair.Key, portable)))
            {
                string value = pair.Value;
                if (portable && Pane.IsMatch(pair.Key))
                {
                    // 공유 파일에는 UNC 서버 주소와 해당 탭의 경로를 담지 않아요. 빈 칸은 원래 탭 번호를 유지해요.
                    string[] tabs = value.Split('\t');
                    for (int i = 1; i < tabs.Length; i++) if (!IsFolderAddress(tabs[i], true)) tabs[i] = "";
                    value = String.Join("\t", tabs);
                }
                lines.Add(pair.Key + "=" + value);
            }
            lines.Add(End);
            return lines;
        }

        internal static void Write(string path, List<string> lines, bool replace)
        {
            string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllLines(temp, lines, new UTF8Encoding(false));
                Read(temp, false);
                if (replace && File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // 준비 파일을 모두 만들 수 있을 때만 교체를 시작해요. 교체 중 실패하면 먼저 바꾼 파일을 되돌려요.
        internal static void Commit(string session, List<string> sessionLines, string skin, List<string> skinLines,
            string previous, List<string> previousLines)
        {
            string[] targets = { session, skin, previous };
            var lines = new[] { sessionLines, skinLines, previousLines };
            string suffix = "." + Guid.NewGuid().ToString("N");
            string[] prepared = targets.Select(path => path + suffix + ".tmp").ToArray();
            string[] backups = targets.Select(path => path + suffix + ".bak").ToArray();
            var existed = new bool[targets.Length];
            int installed = 0;
            bool restored = true;
            try
            {
                for (int i = 0; i < prepared.Length; i++) File.WriteAllLines(prepared[i], lines[i], new UTF8Encoding(false));
                Read(prepared[2], false);
                for (int i = 0; i < targets.Length; i++)
                {
                    existed[i] = File.Exists(targets[i]);
                    if (existed[i]) File.Replace(prepared[i], targets[i], backups[i]);
                    else File.Move(prepared[i], targets[i]);
                    installed++;
                }
            }
            catch
            {
                for (int i = installed - 1; i >= 0; i--)
                {
                    try
                    {
                        if (existed[i]) File.Replace(backups[i], targets[i], null);
                        else File.Delete(targets[i]);
                    }
                    catch (IOException error) { restored = false; Program.Log(error.Message); }
                    catch (UnauthorizedAccessException error) { restored = false; Program.Log(error.Message); }
                }
                if (!restored) throw new IOException(L.T("설정을 저장하는 중 문제가 생겼어요. 설정 폴더에 복구용 .bak 파일을 남겼어요."));
                throw;
            }
            finally
            {
                foreach (string file in prepared) TryRemove(file);
                if (restored) foreach (string file in backups) TryRemove(file);
            }
        }

        private static void TryRemove(string file)
        {
            try { File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static SkinSettings Skin(Dictionary<string, string> values)
        {
            int[] max = { SkinSettings.Presets.Length, SkinSettings.FontLabels.Length, SkinSettings.BackgroundLabels.Length,
                SkinSettings.ColorLabels.Length, SkinSettings.ColorLabels.Length };
            int[] n = new int[LookKeys.Length];
            for (int i = 0; i < n.Length; i++)
            {
                string k = LookKeys[i], text;
                if (!values.TryGetValue("skin" + char.ToUpperInvariant(k[0]) + k.Substring(1), out text) ||
                    !int.TryParse(text, out n[i]) || n[i] < 0 || n[i] >= max[i]) return null;
            }
            string family;
            values.TryGetValue("skinFamily", out family);
            return new SkinSettings { Preset = n[0], Font = n[1], Background = n[2], Banner = n[3], Tab = n[4],
                FontFamilyName = InstalledSkinFonts.IsAvailable(family) ? family : null };
        }

        internal static Rectangle FitWindow(Rectangle saved, Rectangle screen, Size minimum)
        {
            int width = Math.Min(screen.Width, Math.Max(minimum.Width, saved.Width));
            int height = Math.Min(screen.Height, Math.Max(minimum.Height, saved.Height));
            int x = Math.Max(screen.Left, Math.Min(screen.Right - width, saved.X));
            int y = Math.Max(screen.Top, Math.Min(screen.Bottom - height, saved.Y));
            return new Rectangle(x, y, width, height);
        }
    }
}
