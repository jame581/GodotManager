using Xunit;

namespace GodotManager.AppTests;

/// <summary>Confined to a temp directory, so they are safe on a developer's machine.</summary>
public class SandboxTests
{
    [Fact]
    public void Version_ReportsTheReleaseItWasBuiltFor()
    {
        using var godman = Godman.Sandboxed();

        godman.Run("version").Ok().Says($"godman {TestSettings.ExpectedVersion}");
    }

    [Theory]
    [InlineData("Standard")]
    [InlineData("DotNet")]
    public void Install_ThenRemove_LeavesNothingBehind(string edition)
    {
        using var godman = Godman.Sandboxed();
        var archive = godman.Archive("9.9.1", dotnet: edition == "DotNet");

        godman.Run("install", "--version", "9.9.1", "--edition", edition, "--archive", archive, "--activate").Ok();

        var install = Assert.Single(godman.Installs);
        Assert.Equal(install.Id, godman.ActiveId);
        Platform.Current.Echo(godman.User.Shim, "hello").Ok().Says("hello");
        Assert.Equal(install.Path, Platform.Current.PersistedGodotHome(global: false, godman.ConfigDirectory));
        var target = Platform.Current.LauncherTarget(Assert.Single(Godman.LauncherEntries(godman.User)));
        Assert.True(File.Exists(target), $"The launcher entry starts {target}, which does not exist.");
        godman.Run("list").Ok().Says("9.9.1");
        godman.Run("doctor").Ok().Says("Shim present");

        godman.Run("remove", install.Id.ToString(), "--delete").Ok();

        Assert.Empty(godman.Installs);
        Assert.Null(godman.ActiveId);
        Assert.False(Directory.Exists(install.Path));
        Assert.False(File.Exists(godman.User.Shim));
        Assert.Empty(Godman.LauncherEntries(godman.User));
        Assert.Null(Platform.Current.PersistedGodotHome(global: false, godman.ConfigDirectory));
    }

    [Fact]
    public void Activate_SwitchesWhatGodotStarts()
    {
        using var godman = Godman.Sandboxed();
        godman.Run("install", "--version", "9.9.1", "--archive", godman.Archive("9.9.1"), "--activate").Ok();
        godman.Run("install", "--version", "9.9.2", "--archive", godman.Archive("9.9.2")).Ok();
        var second = godman.Installs.Single(x => x.Version == "9.9.2");
        Assert.DoesNotContain("9.9.2", File.ReadAllText(godman.User.Shim));

        godman.Run("activate", second.Id.ToString()).Ok();

        Assert.Equal(second.Id, godman.ActiveId);
        Assert.Contains("9.9.2", File.ReadAllText(godman.User.Shim));
        Platform.Current.Echo(godman.User.Shim, "hello").Ok().Says("hello");

        godman.Run("deactivate").Ok();

        Assert.Null(godman.ActiveId);
        Assert.False(File.Exists(godman.User.Shim));
        Assert.Equal(2, godman.Installs.Count);
    }

    [Fact]
    public void Install_FromABrokenArchive_FailsAndRegistersNothing()
    {
        using var godman = Godman.Sandboxed();
        var archive = Path.Combine(godman.Work, "broken.zip");
        File.WriteAllText(archive, "this is not a zip file");

        godman.Run("install", "--version", "9.9.1", "--archive", archive, "--activate").Failed().Says("Install failed");

        godman.Run("list").Ok().Says("No installs registered");
        Assert.False(File.Exists(godman.User.Shim));
    }
}
