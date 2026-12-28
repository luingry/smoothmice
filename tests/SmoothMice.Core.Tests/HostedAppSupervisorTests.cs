using System.Diagnostics;
using SmoothMice.Module;
using SwissTechKnife.Sdk;
using Xunit;

namespace SmoothMice.Core.Tests;

public class HostedAppSupervisorTests
{
    private sealed class Log : IModuleLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    [Theory]
    [InlineData("SmoothMice", 1, true)]
    [InlineData("smoothmice-2.2.14", 1, true)]
    [InlineData("SmoothMice", 2, false)]        // Another Windows session has its own mutex and hook.
    [InlineData("SmoothMice.Hosted", 1, false)]
    [InlineData("SmoothMiceTool", 1, false)]
    public void Only_a_standalone_of_this_session_counts(string name, int session, bool expected) =>
        Assert.Equal(expected, HostedAppSupervisor.IsStandalone(name, session, session: 1));

    [Fact]
    public void Launches_blocked_by_an_unseen_owner_back_off_up_to_a_limit()
    {
        var delays = Enumerable.Range(1, 40).Select(n => HostedAppSupervisor.BlockedLaunchDelay(n).TotalSeconds).ToList();
        Assert.Equal([5, 10, 20, 40, 80, 160, 300, 300], delays.Take(8));
        Assert.All(delays.Skip(6), d => Assert.Equal(300, d));
    }

    [Fact]
    public void Closing_the_job_ends_the_process()
    {
        using var process = Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 60 127.0.0.1")
        { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            using (var job = new ChildProcessJob())
            {
                job.Add(process);
                Assert.False(process.WaitForExit(200));
            }
            Assert.True(process.WaitForExit(5000));
        }
        finally
        {
            if (!process.HasExited) process.Kill();
        }
    }

    /// <summary>
    /// The exit event cannot be opened here because the name belongs to a mutex, and the app ignores requests anyway:
    /// Stop still has to end it. The names are unique, so a running SmoothMice is never signalled.
    /// </summary>
    [Fact]
    public void Stop_ends_the_app_even_when_the_exit_event_cannot_be_opened()
    {
        var folder = Directory.CreateTempSubdirectory("SmoothMice.Tests.").FullName;
        var name = @"Local\SmoothMice.Tests." + Guid.NewGuid().ToString("N");
        using var taken = new Mutex(false, name);
        try
        {
            var pidFile = Path.Combine(folder, "running.txt");
            var app = Path.Combine(folder, "app.cmd");
            File.WriteAllText(app, "@echo off\r\n:loop\r\necho x>\"%~dp0running.txt\"\r\n" +
                @"%SystemRoot%\System32\ping.exe -n 2 127.0.0.1 >nul" + "\r\ngoto loop\r\n");
            using var supervisor = new HostedAppSupervisor(app, folder, new Log(), name);
            supervisor.Start();
            Assert.True(SpinWait.SpinUntil(() => File.Exists(pidFile), TimeSpan.FromSeconds(10)));

            supervisor.Stop();

            Assert.Equal(HostedAppState.Stopped, supervisor.State);
            Thread.Sleep(1500); // The loop's last wait.
            File.Delete(pidFile);
            Thread.Sleep(1500);
            Assert.False(File.Exists(pidFile));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
