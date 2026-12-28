using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Media.Imaging;

namespace KanKanView
{
    // v1.26.0 큰 사진(2,400만 화소·12MB 넘는 것, 공유 폴더 4MB 넘는 것)도 줄여서 보여 주고, 휴대폰으로 찍어 누운 사진은 바로 세운다. 파일은 건드리지 않는다. 끄기: bigphoto=0
    // Windows 에 들어 있는 그림 읽기(WIC)로 처음부터 작게 풀어 메모리를 적게 쓴다.
    static class Photo
    {
        sealed class Seen { public bool Done; }
        sealed class Got { public Bitmap Picture; public int Turn = 1, W, H; }
        const int Side = 2400; const long Most = 300L << 20, MostFar = 60L << 20;
        static readonly ConditionalWeakTable<object, Seen> seen = new ConditionalWeakTable<object, Seen>();
        static HashSet<string> types; static System.Windows.Forms.Timer timer; static int busy; public static string Last = "";

        public static void Install()
        {
            if (!Prefs.On("bigphoto")) return;
            types = (HashSet<string>)View.Get(Live.Kind("PreviewPanel"), "ImageTypes");
            timer = new System.Windows.Forms.Timer { Interval = 100 }; int bad = 0;
            timer.Tick += (s, e) => { if (View.Main.IsDisposed) { timer.Stop(); return; } try { Look(); bad = 0; } catch (Exception ex) { if (++bad > 20) { timer.Stop(); View.Log("큰 사진: " + ex); } } }; timer.Start();
        }
        static void Look()
        {
            foreach (var p in Strips.Panels.Concat(new[] { (Control)View.Get(View.Main, "preview") }).Distinct().Where(p => !p.IsDisposed).ToList())
            {
                object d = View.Get(p, "direct"); string path = View.Get(p, "key") as string; if (d == null || path == null) continue;
                string ext = Path.GetExtension(path).ToLowerInvariant(); if (!types.Contains(ext) || ext == ".svg" || (bool)View.Get(d, "IsVideo") || (bool)View.Get(d, "Sheet") || View.Get(d, "PdfBytes") != null) continue;
                if ((bool)View.Get(d, "CloudOnly")) continue;      // 온라인 전용 파일은 고르기만 해도 내려받지 않게
                var mark = seen.GetOrCreateValue(d); if (mark.Done || Thread.VolatileRead(ref busy) > 1) continue; mark.Done = true;
                bool have = View.Get(d, "Thumb") != null; if (have && (ext == ".webp" || ext == ".heic" || ext == ".heif" || ext == ".avif")) have = false;      // 윈도우가 준 작은 그림(최대 512)이라 진짜 크기로 다시 읽음
                if (have && ext != ".jpg" && ext != ".jpeg" && ext != ".jpe" && ext != ".jfif" && ext != ".tif" && ext != ".tiff") continue;
                Interlocked.Increment(ref busy); var panel = p; var direct = d;
                var th = new Thread(() =>
                {
                    Got g = null; try { g = Read(path, have, () => panel.IsDisposed || !ReferenceEquals(View.Get(panel, "direct"), direct)); } catch (Exception e) { Last = "못 읽음 " + e.GetType().Name + " " + e.Message; } finally { Interlocked.Decrement(ref busy); try { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); } catch (Exception) { } }      // 안 닫으면 사진마다 윈도우 이름표(atom)가 하나씩 남음
                    if (g == null) return;
                    try { View.Main.BeginInvoke((Action)(() => View.Try("큰 사진", () => Show(panel, direct, have, g)))); } catch (InvalidOperationException) { }
                }) { IsBackground = true, Name = "KanKanView.photo", Priority = ThreadPriority.BelowNormal }; th.SetApartmentState(ApartmentState.STA); th.Start();
            }
        }

        // 다른 파일로 옮겨 가면 읽기를 바로 그만둔다
        // (FileStream 을 물려받으면 WIC 가 Read 를 거치지 않고 파일을 직접 읽어 멈출 수 없으므로 겉만 감싼 Stream)
        sealed class Watched : Stream
        {
            readonly FileStream file; readonly Func<bool> stop; public Watched(string p, Func<bool> stop) { file = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); this.stop = stop; }
            public override int Read(byte[] b, int o, int n) { if (stop()) throw new OperationCanceledException(); return file.Read(b, o, n); }
            public override long Seek(long o, SeekOrigin w) { return file.Seek(o, w); }
            public override long Position { get { return file.Position; } set { file.Position = value; } }
            public override long Length { get { return file.Length; } }
            public override bool CanRead { get { return true; } } public override bool CanSeek { get { return true; } } public override bool CanWrite { get { return false; } }
            public override void Flush() { } public override void SetLength(long n) { throw new NotSupportedException(); } public override void Write(byte[] b, int o, int n) { throw new NotSupportedException(); }
            protected override void Dispose(bool all) { if (all) file.Dispose(); base.Dispose(all); }
        }
        static Got Read(string path, bool turnOnly, Func<bool> stop)
        {
            var info = new FileInfo(path); if (((int)info.Attributes & (0x1000 | 0x40000 | 0x400000)) != 0) return null; bool far = path.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Network; if (info.Length > (far ? MostFar : Most)) return null;
            var g = new Got();
            using (var s = new Watched(path, stop))
            {
                var head = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; g.W = head.PixelWidth; g.H = head.PixelHeight;
                try { var m = head.Metadata as BitmapMetadata; var o = m == null ? null : m.GetQuery("System.Photo.Orientation"); if (o != null) g.Turn = Convert.ToInt32(o); } catch (Exception) { }
                if (turnOnly) Last = "방향 " + g.Turn; if (turnOnly) return g.Turn >= 2 && g.Turn <= 8 ? g : null;
                if ((long)g.W * g.H > 400000000L) return null;
                s.Position = 0; var small = new BitmapImage(); small.BeginInit(); small.StreamSource = s; small.CacheOption = BitmapCacheOption.OnLoad; small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (Math.Max(g.W, g.H) > Side) { if (g.W >= g.H) small.DecodePixelWidth = Side; else small.DecodePixelHeight = Side; } small.EndInit(); small.Freeze();
                bool clear = small.Format.ToString().Contains("a") || small.Format == System.Windows.Media.PixelFormats.Indexed8; var full = new FormatConvertedBitmap(small, clear ? System.Windows.Media.PixelFormats.Bgra32 : System.Windows.Media.PixelFormats.Bgr32, null, 0);
                var pic = new Bitmap(full.PixelWidth, full.PixelHeight, clear ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppRgb); var bits = pic.LockBits(new Rectangle(Point.Empty, pic.Size), ImageLockMode.WriteOnly, pic.PixelFormat);
                try { full.CopyPixels(System.Windows.Int32Rect.Empty, bits.Scan0, bits.Stride * bits.Height, bits.Stride); } finally { pic.UnlockBits(bits); }
                pic.Tag = new Size(g.W, g.H); if (g.Turn >= 2 && g.Turn <= 8) pic.RotateFlip(Flip(g.Turn)); g.Picture = pic; return g;
            }
        }
        static RotateFlipType Flip(int n) { return new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate180FlipX, RotateFlipType.Rotate90FlipX, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone }[n - 1]; }

        static void Show(Control panel, object direct, bool have, Got g)
        {
            var was = View.Get(direct, "Thumb") as Image;
            if (panel.IsDisposed || !ReferenceEquals(View.Get(panel, "direct"), direct) || have && was == null) { if (g.Picture != null) g.Picture.Dispose(); return; }
            Last = (have ? "세움 " : "줄여 보기 ") + g.W + "x" + g.H + " 방향=" + g.Turn;
            if (have) was.RotateFlip(Flip(g.Turn));
            else
            {
                View.Set(direct, "Thumb", g.Picture); View.Set(direct, "Body", null); View.Set(direct, "Hex", false); View.Set(direct, "Unreadable", false); View.Set(direct, "Failed", false);
                string sum = (View.Get(direct, "Summary") as string ?? "").Replace("\n미리보기 크기 한도를 넘었어요.", "").Replace("\n그림이 크거나 읽기 어려워 앞부분을 16진수로 표시해요.", ""); sum = System.Text.RegularExpressions.Regex.Replace(sum, @"\n그림 [\d,]+×[\d,]+ 픽셀[^\n]*", "");
                View.Set(direct, "Summary", sum + "\n그림 " + g.W + "×" + g.H + " 픽셀 · " + (Math.Max(g.W, g.H) > Side ? "커서 줄여 보여 줌(원본은 그대로)" : "칸에 맞춰 보여 줌"));
            }
            if (!(bool)View.Get(panel, "useWindowsThumbnail")) View.Call(panel, "ShowDirect", true);
            if (!have && was != null) was.Dispose();
        }
    }
}
