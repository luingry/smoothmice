using Microsoft.Win32;

namespace SmoothMice.Infrastructure.Windows;

public sealed class StartupRegistrationService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SmoothMice";
    // Written by the installer; must match installer/SmoothMice.Installer.iss.
    private const string SetupKey = @"Software\SmoothMice";
    private const string SetupChoiceValueName = "SetupAutoStart";

    private readonly string _setupKey;

    public StartupRegistrationService() : this(SetupKey) { }

    internal StartupRegistrationService(string setupKey) => _setupKey = setupKey;

    /// <summary>Command-line flag: start hidden (notification area only).</summary>
    public const string TrayStartupArg = "/tray";

    /// <summary>After OTA Inno finishes: one normal-window launch so layout runs, then app relaunches with <see cref="TrayStartupArg"/>.</summary>
    public const string PostOtaRelaunchArg = "/postota";

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
        var v = key?.GetValue(ValueName) as string;
        return !string.IsNullOrWhiteSpace(v);
    }

    /// <summary>
    /// What the user chose in the installer for starting with Windows, once; null when there is no new choice.
    /// </summary>
    public bool? TakeSetupChoice()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_setupKey, writable: true);
            if (key?.GetValue(SetupChoiceValueName) is not int choice)
                return null;
            key.DeleteValue(SetupChoiceValueName, throwOnMissingValue: false);
            return choice != 0;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return null; // The saved setting keeps applying.
        }
    }

    /// <summary>True if <see cref="TrayStartupArg"/> appears in process command line.</summary>
    public static bool TrayStartupMatches(string[] args)
    {
        foreach (var a in args)
        {
            if (string.Equals(a, TrayStartupArg, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static bool PostOtaRelaunchMatches(string[] args)
    {
        foreach (var a in args)
        {
            if (string.Equals(a, PostOtaRelaunchArg, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public void SetEnabled(bool enabled, string executablePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                        ?? throw new InvalidOperationException("Cannot open Run registry key.");

        if (enabled)
            key.SetValue(ValueName, $"\"{executablePath}\" {TrayStartupArg}");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
