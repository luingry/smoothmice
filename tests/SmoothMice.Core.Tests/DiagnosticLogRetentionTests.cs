using SmoothMice.Infrastructure.Windows;
using Xunit;

namespace SmoothMice.Core.Tests;

public class DiagnosticLogRetentionTests
{
    [Fact]
    public void Only_the_newest_files_of_the_same_logger_are_kept()
    {
        var directory = Directory.CreateTempSubdirectory("SmoothMice.Tests.").FullName;
        try
        {
            for (var day = 1; day <= 9; day++)
                File.WriteAllText(Path.Combine(directory, $"free-spin-live-2026010{day}T000000000.ndjson"), "");
            string[] others = ["scroll-pulses-20250101T000000.000Z-a.ndjson", "raw-session.ndjson", "free-spin-live-notes.txt"];
            foreach (var other in others)
                File.WriteAllText(Path.Combine(directory, other), "");

            using (var logger = FreeSpinDecisionLogger.TryStartDefault(directory)!)
                Assert.StartsWith(directory, logger.Path);

            var left = Directory.GetFiles(directory).Select(f => Path.GetFileName(f)!).ToList();
            Assert.All(others, other => Assert.Contains(other, left));
            var own = left.Where(f => f.EndsWith(".ndjson") && f.StartsWith("free-spin-live-")).Order().ToList();
            Assert.Equal(DiagnosticLogRetention.KeptFiles, own.Count);
            Assert.Equal("free-spin-live-20260106T000000000.ndjson", own[0]);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void The_scroll_log_is_written_to_the_given_folder()
    {
        var directory = Path.Combine(Path.GetTempPath(), "SmoothMice.Tests." + Guid.NewGuid().ToString("N"));
        try
        {
            ScrollPulseLogger.TryStartDefault(directory)!.Dispose();
            Assert.StartsWith("scroll-pulses-", Path.GetFileName(Assert.Single(Directory.GetFiles(directory))));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
