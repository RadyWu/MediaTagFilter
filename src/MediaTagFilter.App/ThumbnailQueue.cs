using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace MediaTagFilter;

/// <summary>
/// 在后台 STA 线程读取外壳缩略图，避免机械硬盘把界面卡住。
/// </summary>
internal sealed class ThumbnailQueue : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly BlockingCollection<Job> _jobs = new();
    private int _disposed;

    public ThumbnailQueue(Dispatcher dispatcher, int workers = 3)
    {
        _dispatcher = dispatcher;
        for (var i = 0; i < workers; i++)
        {
            var thread = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "缩略图 " + (i + 1)
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }

    public void Request(FileItemVm item)
    {
        if (Volatile.Read(ref _disposed) == 1)
            return;

        _jobs.Add(new Job(item, item.BeginRequest()));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;
        _jobs.CompleteAdding();
    }

    private void WorkerLoop()
    {
        OleInitialize(IntPtr.Zero);
        try
        {
            foreach (var job in _jobs.GetConsumingEnumerable())
            {
                if (!job.Item.IsCurrent(job.RequestId))
                    continue;

                BitmapSource? image = null;
                try
                {
                    image = ShellThumbnail.TryLoad(job.Item.FullPath, 384);
                }
                catch
                {
                    image = null;
                }

                if (image == null || !job.Item.IsCurrent(job.RequestId))
                    continue;

                var frozen = image;
                _dispatcher.BeginInvoke(() =>
                {
                    if (job.Item.IsCurrent(job.RequestId))
                        job.Item.Thumbnail = frozen;
                });
            }
        }
        finally
        {
            OleUninitialize();
        }
    }

    private readonly record struct Job(FileItemVm Item, int RequestId);

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(IntPtr pvReserved);

    [DllImport("ole32.dll")]
    private static extern void OleUninitialize();
}
