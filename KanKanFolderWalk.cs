// 폴더 안 훑기(파일 찾기 · '이 폴더 안에서만'). 본체와 추가 모듈(KanKanPlus)이 같이 씀 → 다른 칸칸 형식에 기대지 않고 C# 5 로만 씀.
// 폴더 여는 일은 일꾼 여럿이 미리 해 두고, 결과를 모으는 차례는 Run 을 부른 스레드 하나라서
// 한 개씩 차례로 열 때와 결과 순서·개수 한도가 같다.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace KanKan
{
    internal sealed class FolderWalk<T>
    {
        private sealed class Listing
        {
            internal readonly string Folder;
            internal readonly List<T> Items = new List<T>();
            internal readonly List<Listing> Subfolders = new List<Listing>();
            internal int Taken, Failures;
            internal bool Ready;
            internal Listing(string folder) { Folder = folder; }
        }

        private readonly int limit;
        private readonly Func<bool> stop;
        private readonly Func<string, long, DateTime, T> make;
        private readonly Func<DirectoryInfo, bool> isLink;
        internal Func<string, bool> Skip;   // v1.5.0: 제외 폴더(그 폴더와 아래는 결과에도 안 넣고 열지도 않음) · null 이면 예전과 같음
        private readonly ConcurrentStack<Listing> ahead = new ConcurrentStack<Listing>();
        private volatile bool noMore;
        private int readAhead;

        internal FolderWalk(int limit, Func<bool> stop, Func<string, long, DateTime, T> make, Func<DirectoryInfo, bool> isLink)
        {
            this.limit = limit;
            this.stop = stop;
            this.make = make;
            this.isLink = isLink;
        }

        // progress: 폴더 하나를 모을 때마다(지금까지 찾은 것, 그 폴더에서 못 연 수)
        internal void Run(string folder, List<T> found, Action<int> progress)
        {
            var waiting = new Stack<Listing>();
            var root = new Listing(folder);
            waiting.Push(root);
            ahead.Push(root);
            for (int i = Math.Max(2, Math.Min(6, Environment.ProcessorCount)); i > 0; i--)
                new Thread(Help) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            try
            {
                while (waiting.Count > 0 && !stop() && found.Count < limit)
                {
                    Listing listing = waiting.Pop();
                    if (Claim(listing)) Read(listing);
                    else lock (listing) { while (!listing.Ready) Monitor.Wait(listing); }
                    for (int i = 0; i < listing.Items.Count && found.Count < limit; i++) found.Add(listing.Items[i]);
                    foreach (Listing sub in listing.Subfolders) waiting.Push(sub);
                    progress(listing.Failures);
                }
            }
            finally { noMore = true; }
        }

        private static bool Claim(Listing listing) { return Interlocked.CompareExchange(ref listing.Taken, 1, 0) == 0; }

        private void Help()
        {
            while (!noMore && Thread.VolatileRead(ref readAhead) < limit)
            {
                try
                {
                    if (stop()) return;
                    Listing next;
                    if (!ahead.TryPop(out next)) Thread.Sleep(2);
                    else if (Claim(next)) Read(next);
                }
                catch (Exception) { return; }   // 일꾼이 빠져도 Run 이 남은 폴더를 직접 엶
            }
        }

        private void Read(Listing listing)
        {
            try
            {
                foreach (FileSystemInfo info in new DirectoryInfo(listing.Folder).EnumerateFileSystemInfos())
                {
                    if (stop() || listing.Items.Count >= limit) break;
                    try
                    {
                        FileAttributes attributes = info.Attributes;
                        if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        FileInfo file = info as FileInfo;
                        if (file == null && Skip != null && Skip(info.FullName)) continue;
                        listing.Items.Add(make(info.FullName, file == null ? -1 : file.Length, info.LastWriteTimeUtc));
                        // OneDrive 폴더에도 ReparsePoint 속성이 붙어서, 속성만 보면 하위 폴더를 통째로 건너뜀
                        if (file == null && !isLink((DirectoryInfo)info)) listing.Subfolders.Add(new Listing(info.FullName));
                    }
                    catch (Exception) { listing.Failures++; }   // 뒤 스레드에서 못 잡은 오류는 프로그램을 꺼뜨림
                }
            }
            catch (Exception) { listing.Failures++; }
            finally
            {
                foreach (Listing sub in listing.Subfolders) ahead.Push(sub);
                Interlocked.Add(ref readAhead, listing.Items.Count);
                lock (listing) { listing.Ready = true; Monitor.PulseAll(listing); }
            }
        }
    }
}
