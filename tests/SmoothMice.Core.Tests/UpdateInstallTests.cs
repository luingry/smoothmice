using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using SmoothMice.Infrastructure.Updates;
using Xunit;

namespace SmoothMice.Core.Tests;

public class UpdateInstallTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789ABCDEF";

    [Theory]
    [InlineData("sha256:" + Hash, Hash)]
    [InlineData("SHA256:" + Hash, Hash)]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(Hash, null)]
    [InlineData("sha512:" + Hash, null)]
    [InlineData("sha256:0123", null)]
    [InlineData("sha256:" + "z123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", null)]
    public void Only_a_complete_sha256_digest_is_accepted(string? digest, string? expected) =>
        Assert.Equal(expected, GitHubReleaseUpdateChecker.ParseSha256Digest(digest));

    [Fact]
    public async Task Nothing_is_downloaded_without_a_digest()
    {
        var target = Path.Combine(Path.GetTempPath(), "SmoothMice.Tests." + Guid.NewGuid().ToString("N"), "setup.exe");
        await Assert.ThrowsAsync<InvalidDataException>(() => GitHubReleaseUpdateChecker.DownloadInstallerToFileAsync(
            "https://github.com/luingry/smoothmice/releases/download/none/none.exe", null, target, "SmoothMice.Tests/1.0", null));
        Assert.False(Directory.Exists(Path.GetDirectoryName(target)));
    }

    [Fact]
    public void An_installer_with_other_content_is_deleted()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "installer");
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
            GitHubReleaseUpdateChecker.VerifyInstaller(file, hash.ToLowerInvariant());
            Assert.True(File.Exists(file));

            Assert.Throws<InvalidDataException>(() => GitHubReleaseUpdateChecker.VerifyInstaller(file, Hash));
            Assert.False(File.Exists(file));
        }
        finally { File.Delete(file); }
    }

    private sealed class Reply(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
    }

    [Fact]
    public async Task The_query_carries_the_digest_of_the_installer_asset()
    {
        var json = """
            {"tag_name":"v9.0.0","html_url":"https://github.com/x","assets":[
              {"name":"other.zip","browser_download_url":"https://github.com/a","digest":"sha256:aa"},
              {"name":"SmoothMice_Setup_9.0.0.exe","browser_download_url":"https://github.com/b","digest":"sha256:bb"}]}
            """;
        using var http = new HttpClient(new Reply(json));
        using var checker = new GitHubReleaseUpdateChecker(http);
        var result = await checker.QueryLatestAsync(new Version(1, 0, 0));
        Assert.True(result.UpdateAvailable);
        Assert.Equal("sha256:bb", result.InstallerDigest);
    }

    /// <summary>
    /// Runs the real batch in a folder whose name has accents, spaces, a percent sign and other characters cmd treats
    /// specially. The "setup" is a harmless system tool that fails, so every attempt is exercised; the "app" is one
    /// that writes a file, which proves the relaunch.
    /// </summary>
    [Fact]
    public void The_install_batch_works_from_any_folder_name()
    {
        var root = Path.Combine(Path.GetTempPath(), "SmoothMice.Tests." + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "João 100%TEMP% (a) & b^");
        Directory.CreateDirectory(folder);
        try
        {
            var batch = Path.Combine(folder, "_run_install.bat");
            var setup = Path.Combine(folder, "Setup ção.exe");
            var error = Path.Combine(folder, "error.txt");
            var app = Path.Combine(folder, "app.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), setup);
            File.Copy(Path.Combine(Environment.SystemDirectory, "makecab.exe"), app);
            // An image name that cannot exist: the test must never end a running SmoothMice. Short waits only.
            var text = UpdateInstallScript.Text("error.txt relaunched.cab", "SmoothMice.Tests.None.exe")
                .Replace("-n 6 ", "-n 1 ").Replace("-n 3 ", "-n 1 ");
            Assert.DoesNotContain("/IM SmoothMice.exe", text);
            Assert.All(text, c => Assert.True(c < 128));
            File.WriteAllText(batch, text);

            var info = UpdateInstallScript.CreateStartInfo(batch, setup, Path.Combine(folder, "setup"), error, app);
            info.WorkingDirectory = folder;
            using var process = Process.Start(info)!;
            Assert.True(process.WaitForExit(60_000));

            var relaunched = Path.Combine(folder, "relaunched.cab");
            Assert.True(SpinWait.SpinUntil(() => File.Exists(relaunched) && !File.Exists(batch), TimeSpan.FromSeconds(20)),
                string.Join(" | ", Directory.GetFiles(folder)));
            var report = File.ReadAllText(error);
            Assert.Contains("Setup exit code 2 after 3 attempts", report);
            Assert.Contains(Path.Combine(folder, "setup-3.log"), report);
        }
        finally
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try { Directory.Delete(root, recursive: true); break; }
                catch (IOException) { Thread.Sleep(100); }
                catch (UnauthorizedAccessException) { Thread.Sleep(100); }
            }
        }
    }
}
