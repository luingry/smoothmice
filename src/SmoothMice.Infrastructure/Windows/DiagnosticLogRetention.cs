namespace SmoothMice.Infrastructure.Windows;

/// <summary>
/// Every diagnostic session writes its own file; only the newest few are kept. Touches nothing but the files the
/// given logger names itself.
/// </summary>
internal static class DiagnosticLogRetention
{
    internal const int KeptFiles = 5;

    /// <summary>Disk work: call it from the logger's writer, never from the hook's thread.</summary>
    internal static void Prune(string directory, string filePrefix)
    {
        try
        {
            // The names start with a UTC timestamp, so name order is age order.
            var stale = Directory.GetFiles(directory, filePrefix + "*.ndjson")
                .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .Skip(KeptFiles);
            foreach (var file in stale)
            {
                try { File.Delete(file); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* in use: next time */ }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* best effort */ }
    }
}
