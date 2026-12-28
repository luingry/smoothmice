using System.Reflection;
using Microsoft.Win32;
using SmoothMice.Core.Config;
using SmoothMice.Core.Profiles;
using SmoothMice.Core.Scrolling;
using SmoothMice.Infrastructure.Windows;
using Xunit;

namespace SmoothMice.Core.Tests;

public class HookRecoveryTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>Stands in for Windows: records live hooks and never installs a real one.</summary>
    private sealed class FakeHooks
    {
        private int _next = 1;
        public List<IntPtr> Live { get; } = [];
        public bool Refuse { get; set; }

        public MouseHookService Create() => new()
        {
            SetNativeHook = _ =>
            {
                if (Refuse) return IntPtr.Zero;
                var handle = new IntPtr(_next++);
                Live.Add(handle);
                return handle;
            },
            RemoveNativeHook = Live.Remove,
        };
    }

    private static ScrollCoordinator Coordinator(MouseHookService hook, ForegroundMouseOwnership? routing = null) =>
        new(new ProfileManager(DefaultSettings.CreateAppSettings()), hook, new ScrollInjector(), new ActiveAppResolver(),
            routing ?? TestRouting.Inert());

    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Private)!.GetValue(target)!;

    [Fact]
    public void Recovery_replaces_the_hook_and_leaves_exactly_one()
    {
        var windows = new FakeHooks();
        using var hook = windows.Create();
        using var coordinator = Coordinator(hook);
        coordinator.Start();
        var first = Assert.Single(windows.Live);

        coordinator.RecoverHook();
        Assert.NotEqual(first, Assert.Single(windows.Live));

        windows.Live.Clear(); // Windows dropped it without telling anyone.
        coordinator.RecoverHook();
        Assert.Single(windows.Live);

        coordinator.Stop();
        Assert.Empty(windows.Live);
    }

    [Fact]
    public void Recovery_does_nothing_while_stopped_and_keeps_the_old_hook_when_windows_refuses()
    {
        var windows = new FakeHooks();
        using var hook = windows.Create();
        using var coordinator = Coordinator(hook);
        coordinator.RecoverHook();
        Assert.Empty(windows.Live);

        coordinator.Start();
        var first = Assert.Single(windows.Live);
        windows.Refuse = true;
        coordinator.RecoverHook();
        Assert.Equal(first, Assert.Single(windows.Live));
        Assert.True(hook.IsInstalled);
    }

    [Fact]
    public void Recovery_forgets_the_scroll_in_progress()
    {
        var windows = new FakeHooks();
        using var hook = windows.Create();
        using var coordinator = Coordinator(hook);
        coordinator.Start();
        var vertical = Field<SmoothScrollEngine>(coordinator, "_vertical");
        vertical.PushPhysicalDelta(120, DefaultSettings.CreateGlobalProfileSettings(), 1, 0);

        coordinator.RecoverHook();

        Assert.True(vertical.IsQuiet());
    }

    [Theory]
    [InlineData(SessionSwitchReason.SessionUnlock, true)]
    [InlineData(SessionSwitchReason.ConsoleConnect, true)]
    [InlineData(SessionSwitchReason.RemoteConnect, true)]
    [InlineData(SessionSwitchReason.SessionLock, false)]
    [InlineData(SessionSwitchReason.ConsoleDisconnect, false)]
    public void Only_coming_back_to_the_session_renews_the_hook(SessionSwitchReason reason, bool expected) =>
        Assert.Equal(expected, SmoothMice.App.App.IsSessionBack(reason));

    [Fact]
    public async Task A_dead_scroll_worker_is_replaced_a_few_times_and_then_events_pass_through()
    {
        var windows = new FakeHooks();
        using var hook = windows.Create();
        using var coordinator = Coordinator(hook);
        coordinator.Start();
        var ensure = typeof(ScrollCoordinator).GetMethod("EnsureScheduler", Private)!;
        var timer = typeof(ScrollCoordinator).GetField("_tickTimer", Private)!;
        var vertical = Field<SmoothScrollEngine>(coordinator, "_vertical");

        for (var failure = 1; failure <= 4; failure++)
        {
            ((ScrollTickScheduler)timer.GetValue(coordinator)!).Dispose();
            var dead = new ScrollTickScheduler(() => throw new InvalidOperationException("tick"));
            dead.Start();
            await Assert.ThrowsAsync<InvalidOperationException>(() => dead.Completion.WaitAsync(TimeSpan.FromSeconds(3)));
            Assert.True(SpinWait.SpinUntil(() => dead.IsDead, TimeSpan.FromSeconds(3)));
            timer.SetValue(coordinator, dead);
            vertical.PushPhysicalDelta(120, DefaultSettings.CreateGlobalProfileSettings(), 1, 0);

            var usable = (bool)ensure.Invoke(coordinator, null)!;

            Assert.Equal(failure <= 3, usable);
            if (!usable) break;
            Assert.False(((ScrollTickScheduler)timer.GetValue(coordinator)!).IsDead);
            Assert.True(vertical.IsQuiet()); // Quiet, so the next event arms the new worker.
        }

        coordinator.RecoverHook();
        Assert.True((bool)ensure.Invoke(coordinator, null)!);
    }

    [Fact]
    public void Wheel_routing_is_restored_on_dispose_even_when_the_coordinator_never_ran()
    {
        var writes = new List<uint>();
        var routing = TestRouting.InMemory(2, writes);
        using var hook = new FakeHooks().Create();
        var coordinator = Coordinator(hook, routing);
        Assert.True(routing.EnsureFocusRouting());

        coordinator.Dispose();

        Assert.Equal([0u, 2u], writes);
    }

    [Fact]
    public void Every_exit_step_runs_after_one_fails()
    {
        var ran = new List<int>();
        SmoothMice.App.App.RunAll(() => ran.Add(1), () => throw new IOException("disk"), () => ran.Add(3));
        Assert.Equal([1, 3], ran);
    }
}
