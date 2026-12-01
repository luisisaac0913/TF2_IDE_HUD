using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Tf2HudIde.Core.Projects;

/// <summary>
/// Cross-process single-instance coordinator shared by both <c>Tf2HudIde.App</c> and
/// <c>Tf2HudIde.Launcher</c> so only one window (either the IDE or the Launcher) can be open at a time.
/// </summary>
public sealed class SingleAppInstanceGuard : IDisposable
{
    public const string DefaultMutexName = @"Local\Tf2HudStudio_SingleApp_Lock";
    private const int SwRestore = 9;

    private Mutex? _mutex;
    private bool _ownsMutex;

    private SingleAppInstanceGuard(Mutex mutex, bool ownsMutex)
    {
        _mutex = mutex;
        _ownsMutex = ownsMutex;
    }

    public static bool HasHandoffFlag(string[] args) =>
        args.Any(a => a.Equals("--handoff", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Attempts to acquire the shared session mutex, waiting up to <paramref name="waitTimeout"/>
    /// (used during handoff from Launcher to IDE or vice versa). Returns null if another instance owns it.
    /// </summary>
    public static SingleAppInstanceGuard? TryAcquire(TimeSpan waitTimeout, string? mutexName = null)
    {
        var name = string.IsNullOrWhiteSpace(mutexName) ? DefaultMutexName : mutexName;
        var mutex = new Mutex(false, name);
        bool acquired;
        try
        {
            acquired = mutex.WaitOne(waitTimeout);
        }
        catch (AbandonedMutexException)
        {
            // Previous process crashed without releasing the mutex; this process now owns it.
            acquired = true;
        }

        if (!acquired)
        {
            mutex.Dispose();
            return null;
        }

        return new SingleAppInstanceGuard(mutex, true);
    }

    /// <summary>
    /// Finds the already-running IDE or Launcher window and restores/focuses it.
    /// </summary>
    public static bool FocusRunningInstance()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        int currentPid = Environment.ProcessId;
        string[] targetNames = ["Tf2HudIde", "Tf2HudIde.Launcher"];

        foreach (var name in targetNames)
        {
            Process[] procs;
            try
            {
                procs = Process.GetProcessesByName(name);
            }
            catch
            {
                continue;
            }

            foreach (var proc in procs)
            {
                try
                {
                    if (proc.Id == currentPid) continue;
                    var hwnd = proc.MainWindowHandle;
                    if (hwnd == IntPtr.Zero) continue;

                    if (IsIconic(hwnd))
                        ShowWindowAsync(hwnd, SwRestore);
                    SetForegroundWindow(hwnd);
                    return true;
                }
                catch
                {
                    // Ignore inaccessible or exiting processes
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }

        return false;
    }

    public void Dispose()
    {
        var mutex = Interlocked.Exchange(ref _mutex, null);
        if (mutex == null) return;

        if (_ownsMutex)
        {
            _ownsMutex = false;
            try
            {
                mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Ignore if already released on another thread during shutdown
            }
        }

        mutex.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);
}
