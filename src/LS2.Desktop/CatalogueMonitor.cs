using Avalonia.Threading;

namespace LS2.Desktop;

// Watch the directory so atomic replacements and renames are visible as well as writes.
internal sealed class CatalogueMonitor : IDisposable
{
    private readonly FileSystemWatcher watcher;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private bool disposed;
    private int retries;

    public CatalogueMonitor(string path, Func<bool> check)
    {
        watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path));
        watcher.Changed += Changed;
        watcher.Created += Changed;
        watcher.Deleted += Changed;
        watcher.Renamed += Changed;
        watcher.Error += (_, _) => Schedule();
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!disposed && !check() && retries-- > 0)
                timer.Start();
        };
        watcher.EnableRaisingEvents = true;
    }

    private void Changed(object sender, FileSystemEventArgs args) => Schedule();

    private void Schedule() => Dispatcher.UIThread.Post(() =>
    {
        if (disposed) return;
        retries = 3;
        timer.Stop();
        timer.Start();
    });

    public void Dispose()
    {
        disposed = true;
        watcher.Dispose();
        timer.Stop();
    }
}
