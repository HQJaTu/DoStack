using System.Windows;

namespace DoableStack.App;

internal static class Program
{
    private const string MutexName = "DoableStack.App.SingleInstance";
    private const string QuitEventName = "DoableStack.App.Quit";

    /// <summary>Single instance. <c>--replace</c> asks the running instance to exit and takes over, so a
    /// rebuilt or updated copy never depends on reaching the tray icon (which toasts can cover) and a
    /// running copy never blocks a rebuild.
    /// <para><c>--quit</c> asks the running instance to exit, waits until it has, and exits itself. The installer runs it
    /// before an upgrade or uninstall, so the app closes the way it always does and no file is locked.</para></summary>
    [STAThread]
    private static int Main(string[] args)
    {
        bool replace = args.Contains("--replace", StringComparer.OrdinalIgnoreCase);
        bool quitOnly = args.Contains("--quit", StringComparer.OrdinalIgnoreCase);

        using var mutex = new Mutex(false, MutexName);
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);

        if (quitOnly)
        {
            if (!TryAcquire(mutex, 0))
            {
                quit.Set();
                if (!TryAcquire(mutex, 10_000)) return 2; // still running: the installer then deals with the files in use
            }
            mutex.ReleaseMutex();
            return 0;
        }

        if (!TryAcquire(mutex, 0))
        {
            if (!replace) return 1;            // already running; nothing to do
            quit.Set();                        // ask the running instance to shut down...
            if (!TryAcquire(mutex, 10_000)) return 2; // ...and wait until it has released the instance lock
        }

        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            // Listen for a replacement request from a newer instance.
            new Thread(() =>
            {
                quit.WaitOne();
                app.Dispatcher.BeginInvoke(new Action(app.Shutdown));
            }) { IsBackground = true, Name = "DoableStack.QuitListener" }.Start();

            var tray = new TrayApp();
            app.Run();
            tray.Dispose();
            return 0;
        }
        finally
        {
            mutex.ReleaseMutex(); // must be released by the owning (main) thread
        }
    }

    private static bool TryAcquire(Mutex mutex, int timeoutMs)
    {
        try { return mutex.WaitOne(timeoutMs); }
        catch (AbandonedMutexException) { return true; } // previous instance crashed: we now own it
    }
}
