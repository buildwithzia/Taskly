using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;

namespace Taskly.Services;

internal sealed class LocalSession : IDisposable
{
    private readonly EventWaitHandle _activate;
    private RegisteredWaitHandle? _listener;
    internal bool IsPrimary { get; }

    public LocalSession(string profile)
    {
        var sid = WindowsIdentity.GetCurrent().User!.Value;
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset,
            $@"Local\Taskly-{sid}-{profile}", out var first);
        IsPrimary = first;
        if (!first) _activate.Set();
    }

    public void Listen(Window window)
    {
        _listener = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) =>
            window.Dispatcher.InvokeAsync(() =>
            {
                if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                window.Activate();
            }, DispatcherPriority.Normal), null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _listener?.Unregister(null);
        _activate.Dispose();
    }
}

internal static class ErrorLog
{
    private static readonly object Gate = new();
    public static void Write(string root, string operation, Exception exception)
    {
        try
        {
            lock (Gate)
            {
                var directory = Directory.CreateDirectory(Path.Combine(root, "Logs"));
                var file = Path.Combine(directory.FullName, "Taskly.log");
                if (File.Exists(file) && new FileInfo(file).Length > 128 * 1024)
                    File.Move(file, file + ".1", true);
                // Neither exception messages nor stacks are safe for potentially private input.
                File.AppendAllText(file, $"{DateTime.UtcNow:O} {operation} {exception.GetType().Name} {exception.HResult:X8}\n");
            }
        }
        catch (Exception) { /* Reporting must still work without a writable disk. */ }
    }
}
