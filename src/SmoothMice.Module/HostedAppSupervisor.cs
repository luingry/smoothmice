using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SwissTechKnife.Sdk;

namespace SmoothMice.Module;

public enum HostedAppState
{
    Stopped,
    Starting,
    Running,
    /// <summary>A standalone SmoothMice owns the mouse hook; the module waits for it to exit.</summary>
    RunningOutside,
    /// <summary>The app crashed repeatedly; restarts stopped until the user opens it again.</summary>
    Failed,
}

/// <summary>
/// Runs SmoothMice.App in its own process (<c>--hosted</c>), so the mouse hook and scroll worker never share
/// the host's UI thread, GC or crashes. Restarts it after a crash and stops it with the module.
/// Thread-safe; <see cref="StateChanged"/> is raised on arbitrary threads.
/// </summary>
internal sealed class HostedAppSupervisor : IDisposable
{
    // Must match SmoothMice.App: HostedMode and SingleInstanceGuard ("App" scope).
    private const string ExitEventName = @"Local\SmoothMice.Hosted.Exit";
    private const string ActivateEventName = @"Local\SmoothMice.App.Activate";
    private const int AlreadyRunningExitCode = 3;
    private const string StandaloneProcessName = "SmoothMice";

    private static readonly TimeSpan CrashWindow = TimeSpan.FromMinutes(1);
    private const int MaxCrashesPerWindow = 3;
    private static readonly TimeSpan OutsidePollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxBlockedLaunchDelay = TimeSpan.FromMinutes(5);
    private const int ExitTimeoutMs = 3000;

    private readonly object _gate = new();
    private readonly string _exePath;
    private readonly string _dataDirectory;
    private readonly IModuleLog _log;
    private readonly string _exitEventName;
    private readonly Queue<DateTime> _crashes = new();
    private Process? _process;
    private ChildProcessJob? _job;
    private int _blockedLaunches;
    private DateTime _nextLaunchUtc;
    private Timer? _retry;
    private bool _stopping;
    private bool _disposed;
    private HostedAppState _state = HostedAppState.Stopped;

    /// <param name="exitEventName">Only tests pass one, so they never signal a running SmoothMice.</param>
    public HostedAppSupervisor(string exePath, string dataDirectory, IModuleLog log, string exitEventName = ExitEventName)
    {
        _exitEventName = exitEventName;
        _exePath = exePath;
        _dataDirectory = dataDirectory;
        _log = log;
    }

    public event Action<HostedAppState>? StateChanged;

    public HostedAppState State
    {
        get { lock (_gate) return _state; }
    }

    /// <summary>Launches the app hidden on a pool thread; returns at once.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _stopping = false;
        }
        ThreadPool.QueueUserWorkItem(_ => Launch(show: false));
    }

    /// <summary>Shows the app's window, starting the app first when it is not running.</summary>
    public void ShowWindow()
    {
        HostedAppState state;
        lock (_gate)
        {
            if (_disposed || _stopping) return;
            state = _state;
        }

        if (state is HostedAppState.Running or HostedAppState.RunningOutside or HostedAppState.Starting)
        {
            // The host is in the foreground (the user clicked); let the app take focus.
            AllowSetForegroundWindow(AsfwAny);
            if (SignalNamedEvent(ActivateEventName))
                return;
        }

        lock (_gate) _crashes.Clear();
        ThreadPool.QueueUserWorkItem(_ => Launch(show: true));
    }

    /// <summary>Asks the app to save and exit; kills it after a short timeout. Blocks at most ~4 s.</summary>
    public void Stop()
    {
        Process? process;
        lock (_gate)
        {
            _stopping = true;
            _retry?.Dispose();
            _retry = null;
            process = _process;
        }

        if (process is not null)
        {
            EventWaitHandle? exit = null;
            try
            {
                exit = new EventWaitHandle(false, EventResetMode.ManualReset, _exitEventName);
                exit.Set();
            }
            catch (Exception error)
            {
                // The wait below still ends the app.
                _log.Warn("Could not ask SmoothMice to exit: " + error.Message);
            }

            try
            {
                if (!process.WaitForExit(ExitTimeoutMs))
                {
                    _log.Warn("SmoothMice did not exit in time; terminating it.");
                    process.Kill();
                    process.WaitForExit(1000);
                }
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Already exited.
            }
            finally
            {
                exit?.Dispose();
            }
        }

        SetState(HostedAppState.Stopped);
    }

    public void Dispose()
    {
        Stop();
        ChildProcessJob? job;
        lock (_gate)
        {
            _disposed = true;
            job = _job;
            _job = null;
        }
        job?.Dispose();
    }

    /// <summary>Launch steps run on pool and timer threads, where an escaped exception would end the host.</summary>
    private void Launch(bool show)
    {
        try
        {
            LaunchCore(show);
        }
        catch (Exception error)
        {
            _log.Error("Could not start SmoothMice.", error);
            SetState(HostedAppState.Failed);
        }
    }

    private void LaunchCore(bool show)
    {
        lock (_gate)
        {
            if (_disposed || _stopping || _process is not null) return;
            _retry?.Dispose();
            _retry = null;
        }

        // A standalone SmoothMice keeps scrolling smooth on its own; do not start a second hook.
        if (IsStandaloneRunning())
        {
            if (show)
            {
                AllowSetForegroundWindow(AsfwAny);
                SignalNamedEvent(ActivateEventName);
            }
            EnterRunningOutside();
            return;
        }

        if (!File.Exists(_exePath))
        {
            _log.Error("SmoothMice executable not found: " + _exePath);
            SetState(HostedAppState.Failed);
            return;
        }

        SetState(HostedAppState.Starting);
        try
        {
            var args = $"--hosted --parent {Process.GetCurrentProcess().Id} --data \"{_dataDirectory.TrimEnd('\\')}\"";
            if (show)
            {
                args += " --show";
                AllowSetForegroundWindow(AsfwAny);
            }
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(_exePath, args)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(_exePath)!,
                },
                EnableRaisingEvents = true,
            };
            process.Exited += OnExited;
            int pid;
            lock (_gate)
            {
                if (_stopping || _disposed)
                {
                    process.Dispose();
                    SetState(HostedAppState.Stopped);
                    return;
                }
                process.Start();
                _process = process;
                pid = process.Id;
                AddToJob(process);
            }
            _log.Info($"SmoothMice started (pid {pid}).");
            SetState(HostedAppState.Running);
        }
        catch (Exception error)
        {
            _log.Error("Could not start SmoothMice.", error);
            SetState(HostedAppState.Failed);
        }
    }

    /// <summary>Called under the gate. Without the job the app still watches its parent, so a failure is only logged.</summary>
    private void AddToJob(Process process)
    {
        try
        {
            _job ??= new ChildProcessJob();
            _job.Add(process);
        }
        catch (Exception error)
        {
            _log.Warn("SmoothMice runs without a job object: " + error.Message);
        }
    }

    private void OnExited(object? sender, EventArgs e)
    {
        try
        {
            HandleExit((Process)sender!);
        }
        catch (Exception error)
        {
            _log.Error("Could not handle the exit of SmoothMice.", error);
            SetState(HostedAppState.Failed);
        }
    }

    private void HandleExit(Process process)
    {
        int code;
        try { code = process.ExitCode; }
        catch (InvalidOperationException) { code = -1; }
        process.Dispose();

        bool stopping;
        lock (_gate)
        {
            if (ReferenceEquals(_process, process))
                _process = null;
            stopping = _stopping || _disposed;
        }
        if (stopping)
            return;

        if (code == AlreadyRunningExitCode)
        {
            lock (_gate) _nextLaunchUtc = DateTime.UtcNow + BlockedLaunchDelay(++_blockedLaunches);
            EnterRunningOutside();
            return;
        }
        lock (_gate) _blockedLaunches = 0;

        _log.Warn($"SmoothMice exited unexpectedly (code {code}).");
        int recent;
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            _crashes.Enqueue(now);
            while (_crashes.Count > 0 && now - _crashes.Peek() > CrashWindow)
                _crashes.Dequeue();
            recent = _crashes.Count;
        }

        if (recent >= MaxCrashesPerWindow)
        {
            _log.Error("SmoothMice keeps exiting; automatic restarts stopped.");
            SetState(HostedAppState.Failed);
            return;
        }

        SetState(HostedAppState.Starting);
        ScheduleLaunch(TimeSpan.FromSeconds(recent));
    }

    /// <summary>Polls cheaply (process list, never the mutex) until the standalone app exits, then takes over.</summary>
    private void EnterRunningOutside()
    {
        SetState(HostedAppState.RunningOutside);
        lock (_gate)
        {
            if (_stopping || _disposed) return;
            _retry?.Dispose();
            _retry = new Timer(_ => TryTakeOver(), null, OutsidePollInterval, OutsidePollInterval);
        }
    }

    private void TryTakeOver()
    {
        try
        {
            var outside = IsStandaloneRunning();
            lock (_gate)
            {
                if (outside)
                {
                    // A visible standalone explains the wait: launch as soon as it exits.
                    _blockedLaunches = 0;
                    _nextLaunchUtc = default;
                    return;
                }
                if (DateTime.UtcNow < _nextLaunchUtc) return;
            }
            Launch(show: false);
        }
        catch (Exception error)
        {
            // The next poll tries again.
            _log.Warn("Could not check for a standalone SmoothMice: " + error.Message);
        }
    }

    /// <summary>
    /// Wait before launching again when the app keeps finding another owner that is not a visible standalone:
    /// doubles from the poll interval up to a few minutes.
    /// </summary>
    internal static TimeSpan BlockedLaunchDelay(int consecutive)
    {
        var seconds = OutsidePollInterval.TotalSeconds * Math.Pow(2, Math.Max(0, Math.Min(consecutive, 16) - 1));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxBlockedLaunchDelay.TotalSeconds));
    }

    private void ScheduleLaunch(TimeSpan delay)
    {
        lock (_gate)
        {
            if (_stopping || _disposed) return;
            _retry?.Dispose();
            _retry = new Timer(_ => Launch(show: false), null, delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void SetState(HostedAppState state)
    {
        lock (_gate)
        {
            if (_state == state) return;
            _state = state;
        }
        try
        {
            StateChanged?.Invoke(state);
        }
        catch (Exception error)
        {
            _log.Error("State handler failed.", error);
        }
    }

    private static bool IsStandaloneRunning()
    {
        int session;
        using (var current = Process.GetCurrentProcess())
            session = current.SessionId;

        var found = false;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                found |= IsStandalone(p.ProcessName, p.SessionId, session);
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Exited while the list was being read.
            }
            finally
            {
                p.Dispose();
            }
        }
        return found;
    }

    /// <summary>
    /// Installed standalone is SmoothMice.exe; builds are SmoothMice-x.y.z.exe. The hosted copy is excluded, and so
    /// are other Windows sessions: the single-instance mutex and the mouse hook belong to one session.
    /// </summary>
    internal static bool IsStandalone(string processName, int processSession, int session) =>
        processSession == session &&
        (string.Equals(processName, StandaloneProcessName, StringComparison.OrdinalIgnoreCase) ||
         processName.StartsWith(StandaloneProcessName + "-", StringComparison.OrdinalIgnoreCase));

    private static bool SignalNamedEvent(string name)
    {
        try
        {
            using var handle = EventWaitHandle.OpenExisting(name);
            return handle.Set();
        }
        catch (Exception error) when (error is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private const int AsfwAny = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
