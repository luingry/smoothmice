using Microsoft.Win32;
using SmoothMice.Infrastructure.Windows;
using Xunit;

namespace SmoothMice.Core.Tests;

public class StartupRegistrationServiceTests
{
    [Fact]
    public void The_installers_choice_is_taken_once()
    {
        // A key of its own: never the Run key nor the installer's.
        var path = @"Software\SmoothMice.Tests\" + Guid.NewGuid().ToString("N");
        try
        {
            var service = new StartupRegistrationService(path);
            Assert.Null(service.TakeSetupChoice());

            foreach (var choice in new[] { 0, 1 })
            {
                using (var key = Registry.CurrentUser.CreateSubKey(path))
                    key.SetValue("SetupAutoStart", choice, RegistryValueKind.DWord);
                Assert.Equal(choice == 1, service.TakeSetupChoice());
                Assert.Null(service.TakeSetupChoice());
            }
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(@"Software\SmoothMice.Tests", throwOnMissingSubKey: false); }
    }
}
