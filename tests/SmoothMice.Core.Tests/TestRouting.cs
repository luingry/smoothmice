using SmoothMice.Infrastructure.Windows;

namespace SmoothMice.Core.Tests;

/// <summary>Wheel routing that lives in memory: tests never read or change the system setting.</summary>
internal static class TestRouting
{
    public static ForegroundMouseOwnership Inert() => new(() => null, () => null, _ => false);

    public static ForegroundMouseOwnership InMemory(uint initial, List<uint> writes)
    {
        var current = initial;
        return new(() => null, () => current, value => { current = value; writes.Add(value); return true; });
    }
}
