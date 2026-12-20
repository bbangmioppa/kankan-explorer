// 12/8 '새로 만들기': Windows에 등록된 형식(ShellNew)을 읽기만 해서 이 PC에 있는 것만 보여 줘요. C# 5 문법.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace KanKan
{
    internal sealed class NewType
    {
        public string Extension, Label;
        public string Template;   // 이 파일을 베낌. Template·Data 둘 다 없으면 0바이트
        public byte[] Data;
    }

    internal static class NewTypes
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int SHLoadIndirectString(string source, StringBuilder into, int size, IntPtr reserved);

        // 0바이트면 프로그램이 '깨진 파일'이라고 하는 형식: 내용(틀)이 있을 때만 보여 줌
        private static readonly HashSet<string> NeedContent = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".doc", ".docx", ".docm", ".dotx", ".xls", ".xlsx", ".xlsm", ".xltx", ".ppt", ".pptx", ".pptm", ".potx",
            ".vsdx", ".odt", ".ods", ".odp", ".hwpx", ".zip", ".accdb", ".mdb", ".pdf", ".bmp", ".png", ".jpg" };

        private static readonly object gate = new object();
        private static Task<List<NewType>> scan;
        private static readonly Dictionary<string, Image> icons = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        internal static readonly List<string> Left = new List<string>();   // 안 보여 주는 것과 이유(점검·보고용)

        // 레지스트리 훑기는 뒤에서 한 번만(메뉴 여는 속도에 영향 없게)
        internal static void Warm()
        {
            lock (gate) if (scan == null) scan = Task.Factory.StartNew(() => Read(Registry.ClassesRoot));
        }

        internal static List<NewType> All()
        {
            Warm();
            try { return scan.Result; }
            catch (AggregateException ex) { Program.Log("새로 만들기 목록: " + ex.InnerException.Message); return new List<NewType>(); }
        }

        private static List<NewType> Read(RegistryKey root)
        {
            var result = new List<NewType>();
            foreach (string extension in root.GetSubKeyNames())
            {
                if (extension.Length < 2 || extension[0] != '.') continue;
                // 텍스트는 늘 넣고, 바로 가기·라이브러리는 파일 틀로 만드는 것이 아니라서 뺌
                if (".txt".Equals(extension, StringComparison.OrdinalIgnoreCase) || ".lnk".Equals(extension, StringComparison.OrdinalIgnoreCase)
                    || ".library-ms".Equals(extension, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    NewType found = ReadOne(root, extension);
                    if (found != null) result.Add(found);
                }
                catch (Exception ex) { Program.Log("새로 만들기 " + extension + ": " + ex.Message); }
            }
            result = result.OrderBy(t => t.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
            result.Insert(0, new NewType { Extension = ".txt", Label = L.T("텍스트 문서") });
            return result;
        }

        private static NewType ReadOne(RegistryKey root, string extension)
        {
            using (RegistryKey key = root.OpenSubKey(extension))
            {
                if (key == null) return null;
                string main = key.GetValue("") as string ?? "";
                string[] subs = key.GetSubKeyNames();
                // (ProgID, ShellNew 위치) — 기본 프로그램 것 → 확장자 바로 아래 → 다른 프로그램 것 순서
                var places = new List<KeyValuePair<string, string>>();
                if (main.Length > 0) places.Add(new KeyValuePair<string, string>(main, extension + "\\" + main + "\\ShellNew"));
                places.Add(new KeyValuePair<string, string>(main, extension + "\\ShellNew"));
                foreach (string sub in subs)
                    if (!sub.Equals("ShellNew", StringComparison.OrdinalIgnoreCase) && !sub.Equals(main, StringComparison.OrdinalIgnoreCase))
                        places.Add(new KeyValuePair<string, string>(sub, extension + "\\" + sub + "\\ShellNew"));
                if (main.Length > 0) places.Add(new KeyValuePair<string, string>(main, main + "\\ShellNew"));
                string reason = null;
                foreach (var place in places)
                    using (RegistryKey news = root.OpenSubKey(place.Value))
                    {
                        if (news == null) continue;
                        var names = new HashSet<string>(news.GetValueNames(), StringComparer.OrdinalIgnoreCase);
                        if (names.Contains("Command") || names.Contains("Handler")) { reason = L.T("프로그램을 실행해서 만드는 방식"); continue; }
                        var type = new NewType { Extension = extension.ToLowerInvariant() };
                        if (names.Contains("FileName"))
                        {
                            type.Template = FindTemplate(news.GetValue("FileName") as string);
                            if (type.Template == null || (NeedContent.Contains(extension) && new FileInfo(type.Template).Length == 0)) { reason = L.T("틀 파일이 없음"); continue; }
                        }
                        else if (names.Contains("Data"))
                        {
                            object data = news.GetValue("Data");
                            type.Data = data as byte[] ?? (data is string ? Encoding.Default.GetBytes((string)data) : null);
                            if (type.Data == null || (NeedContent.Contains(extension) && type.Data.Length == 0)) { reason = L.T("내용이 비어 있음"); continue; }
                        }
                        else if (names.Contains("NullFile"))
                        {
                            if (NeedContent.Contains(extension)) { reason = L.T("빈(0바이트) 파일로만 등록돼 있어 열면 깨짐"); continue; }
                        }
                        else continue;
                        type.Label = LabelOf(root, place.Key, extension);
                        return type;
                    }
                if (reason != null) lock (Left) Left.Add(extension + " (" + reason + ")");
                return null;
            }
        }

        private static string FindTemplate(string name)
        {
            if (String.IsNullOrEmpty(name)) return null;
            name = Environment.ExpandEnvironmentVariables(name.Trim('"'));
            if (name.StartsWith(@"\\")) return null;   // 네트워크 틀은 메뉴를 멎게 할 수 있어 뺌
            if (Path.IsPathRooted(name)) return File.Exists(name) ? name : null;
            foreach (string folder in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ShellNew"),
                Environment.GetFolderPath(Environment.SpecialFolder.Templates),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonTemplates) })
            {
                if (folder.Length == 0) continue;
                string path = Path.Combine(folder, name);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private static string LabelOf(RegistryKey root, string progId, string extension)
        {
            string label = null;
            if (progId.Length > 0)
                using (RegistryKey key = root.OpenSubKey(progId))
                    if (key != null)
                    {
                        string friendly = key.GetValue("FriendlyTypeName", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                        if (friendly != null && friendly.StartsWith("@"))
                        {
                            var text = new StringBuilder(260);
                            if (SHLoadIndirectString(friendly, text, text.Capacity, IntPtr.Zero) == 0) label = text.ToString();
                        }
                        else label = friendly;
                        if (String.IsNullOrEmpty(label)) label = key.GetValue("") as string;
                    }
            label = label ?? "";
            foreach (char bad in Path.GetInvalidFileNameChars()) label = label.Replace(bad.ToString(), "");
            label = label.Trim();
            // 정리한 뒤에 비었는지 봄: 공백·못 쓰는 글자뿐인 등록 이름이면 메뉴가 빈 줄이 됨
            return label.Length > 0 ? label : L.F("{0} 파일", extension.Substring(1).ToUpperInvariant());
        }

        // folder 안에 '새 형식이름.확장자' (있으면 (2)) — 있는 파일은 절대 덮어쓰지 않음
        internal static string Create(string folder, NewType type)
        {
            return QuickFileActions.WriteNew(folder, L.F("새 {0}", type.Label), type.Extension, stream =>
            {
                if (type.Template != null) using (var from = new FileStream(type.Template, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) from.CopyTo(stream);
                else if (type.Data != null) stream.Write(type.Data, 0, type.Data.Length);
            });
        }

        // 확장자마다 한 번만 읽어 둠. "" = 폴더
        internal static Image IconFor(string extension)
        {
            Image image;
            if (icons.TryGetValue(extension, out image)) return image;
            try
            {
                using (Icon icon = Native.FileTypeIcon(extension, extension.Length == 0))
                    image = icon == null ? null : icon.ToBitmap();
            }
            catch (Exception) { image = null; }
            icons[extension] = image;
            return image;
        }
    }
}
