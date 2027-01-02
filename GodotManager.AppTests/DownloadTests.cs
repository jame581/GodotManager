using Xunit;

namespace GodotManager.AppTests;

/// <summary>Real Godot builds from the official servers. Skipped unless GODMAN_TEST_DOWNLOADS=1.</summary>
public class DownloadTests
{
    private const string GodotVersion = "4.5.1";

    [Theory]
    [InlineData("Standard")]
    [InlineData("DotNet")]
    public void Install_DownloadsVerifiesAndStartsGodot(string edition)
    {
        TestSettings.RequireDownloads();
        using var godman = Godman.Sandboxed();

        godman.Run("install", "--version", GodotVersion, "--edition", edition, "--activate").Ok();

        Assert.True(Assert.Single(godman.Installs).ChecksumVerified, "The download was not checked against the published checksums.");
        Platform.Current.RunShim(godman.User.Shim, "--headless", "--version").Ok().Says($"{GodotVersion}.stable");
    }

    /// <summary>
    /// Starts the app the way a double click does, with its signature checked first. 4.8 is the
    /// first version with a separate download per processor.
    /// </summary>
    [Fact]
    public void MacInstall_OpensFromTheApplicationsFolder()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only.");
        TestSettings.RequireDownloads();
        using var godman = Godman.Sandboxed();

        godman.Run("install", "--version", "4.8").Ok();

        Assert.True(Assert.Single(godman.Installs).ChecksumVerified);
        var app = Assert.Single(Godman.LauncherEntries(godman.User));
        Shell.Run("codesign", ["--verify", "--deep", "--strict", app]).Ok();
        Shell.Run("spctl", ["--assess", "--type", "execute", app]).Ok();
        var output = Path.Combine(godman.Work, "output.txt");
        Shell.Run("open", ["-n", "-W", "--stdout", output, app, "--args", "--headless", "--version"]).Ok();
        Assert.Contains("4.8.stable", File.ReadAllText(output));
    }

    [Fact]
    public void Fetch_ListsReleasesFromGitHub()
    {
        TestSettings.RequireDownloads();
        using var godman = Godman.Sandboxed();

        var result = godman.Run("fetch", "--stable", "--limit", "5");

        // GitHub limits anonymous calls per address, and CI runners share theirs.
        Assert.SkipWhen(result.ExitCode != 0 && result.Output.Contains("rate limit"), "GitHub's rate limit is used up.");
        result.Ok().Says("4.");
    }
}
