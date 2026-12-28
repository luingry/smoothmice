using SmoothMice.Infrastructure.Persistence;
using Xunit;

namespace SmoothMice.Core.Tests;

public class BackgroundSettingsWriterTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [Fact]
    public void Requests_return_at_once_collapse_and_end_with_the_latest_state()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var state = 1;
        var written = new List<int>();
        var writer = new BackgroundSettingsWriter(() =>
        {
            var value = Volatile.Read(ref state);
            entered.Set();
            release.Wait(Limit);
            lock (written) written.Add(value);
        }, _ => { });

        writer.Request(); // Would block here if it wrote on this thread.
        Assert.True(entered.Wait(Limit));
        for (var i = 2; i <= 20; i++)
        {
            Volatile.Write(ref state, i);
            writer.Request();
        }
        release.Set();

        Assert.True(SpinWait.SpinUntil(() => { lock (written) return written.Count == 2; }, Limit));
        Thread.Sleep(50);
        Assert.Equal([1, 20], written);
    }

    [Fact]
    public void Flush_waits_for_the_write_in_progress_and_drops_the_pending_one()
    {
        using var entered = new ManualResetEventSlim();
        var active = 0;
        var overlapped = false;
        var writes = 0;
        var writer = new BackgroundSettingsWriter(() =>
        {
            overlapped |= Interlocked.Increment(ref active) > 1;
            entered.Set();
            Thread.Sleep(100);
            Interlocked.Decrement(ref active);
            Interlocked.Increment(ref writes);
        }, _ => { });

        writer.Request();
        Assert.True(entered.Wait(Limit));
        writer.Request();
        writer.Flush();
        var afterFlush = Volatile.Read(ref writes);
        Thread.Sleep(250);

        Assert.False(overlapped);
        Assert.Equal(2, afterFlush);
        Assert.Equal(2, writes);
    }

    [Fact]
    public void A_failed_write_is_reported_and_the_next_one_still_runs()
    {
        var errors = 0;
        var fail = true;
        using var saved = new ManualResetEventSlim();
        using var reported = new ManualResetEventSlim();
        var writer = new BackgroundSettingsWriter(
            () => { if (fail) throw new IOException("disk"); saved.Set(); },
            _ => { errors++; reported.Set(); });

        writer.Request();
        Assert.True(reported.Wait(Limit));
        fail = false;
        writer.Request();
        Assert.True(saved.Wait(Limit));
        Assert.Equal(1, errors);
    }
}
