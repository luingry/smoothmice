using System.Diagnostics;

namespace SmoothMice.Infrastructure.Updates;

/// <summary>
/// The batch that installs an update after SmoothMice exits. Its text is constant ASCII: paths reach it through
/// environment variables, which are Unicode and expanded once, so any user or folder name works.
/// </summary>
public static class UpdateInstallScript
{
    private const string BatchVariable = "SMOOTHMICE_UPDATE_BATCH";
    private const string SetupVariable = "SMOOTHMICE_UPDATE_SETUP";
    private const string LogVariable = "SMOOTHMICE_UPDATE_LOG";
    private const string ErrorVariable = "SMOOTHMICE_UPDATE_ERROR";
    private const string AppVariable = "SMOOTHMICE_UPDATE_APP";

    // Wait for exit, then taskkill (best-effort) so Inno can replace SmoothMice.exe; /CLOSEAPPLICATIONS as backup.
    // Setup failures can be transient (files still locked, antivirus scanning the fresh download),
    // so retry a few times before reporting; each attempt writes its own Inno log.
    // After install: /postota = one normal layout pass, then app relaunches with /tray (fixes bad WPF size after OTA).
    // Waits use ping, not timeout: timeout.exe exits at once when stdin is not a console, and a PATH with
    // Git/coreutils first resolves "timeout" to the GNU tool. Either way the wait was skipped and setup ran
    // while the app was still exiting. Full System32 paths avoid PATH lookups.
    // The error text is written as UTF-8 (chcp), which is how the app reads it.
    private const string Sys32 = @"%SystemRoot%\System32\";

    public static string Text(string relaunchArgument, string imageName = "SmoothMice.exe") =>
        "@echo off\r\n" +
        "setlocal\r\n" +
        "set attempt=0\r\n" +
        $"{Sys32}ping.exe -n 6 127.0.0.1 >nul\r\n" +
        ":retry\r\n" +
        "set /a attempt+=1\r\n" +
        $"{Sys32}taskkill.exe /IM {imageName} /F >nul 2>&1\r\n" +
        $"{Sys32}ping.exe -n 3 127.0.0.1 >nul\r\n" +
        $"start /wait \"\" \"%{SetupVariable}%\" /VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /CLOSEAPPLICATIONS \"/LOG=%{LogVariable}%-%attempt%.log\"\r\n" +
        "set rc=%errorlevel%\r\n" +
        "if %rc%==0 goto done\r\n" +
        "if %attempt% lss 3 (\r\n" +
        $"  {Sys32}ping.exe -n 6 127.0.0.1 >nul\r\n" +
        "  goto retry\r\n" +
        ")\r\n" +
        $"{Sys32}chcp.com 65001 >nul\r\n" +
        $"> \"%{ErrorVariable}%\" echo Setup exit code %rc% after %attempt% attempts. Log: \"%{LogVariable}%-%attempt%.log\"\r\n" +
        ":done\r\n" +
        $"if exist \"%{AppVariable}%\" start \"\" \"%{AppVariable}%\" {relaunchArgument}\r\n" +
        "del \"%~f0\"\r\n";

    /// <summary>Runs the batch hidden. <c>/s</c> strips only the outer quotes, whatever the path contains.</summary>
    public static ProcessStartInfo CreateStartInfo(
        string batchPath, string setupPath, string logPrefix, string errorPath, string installedAppPath)
    {
        var info = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /s /c \"\"%{BatchVariable}%\"\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        info.EnvironmentVariables[BatchVariable] = batchPath;
        info.EnvironmentVariables[SetupVariable] = setupPath;
        info.EnvironmentVariables[LogVariable] = logPrefix;
        info.EnvironmentVariables[ErrorVariable] = errorPath;
        info.EnvironmentVariables[AppVariable] = installedAppPath;
        return info;
    }
}
