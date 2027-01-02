using Xunit;

namespace GodotManager.AppTests;

/// <summary>
/// The default locations, the real PATH and admin rights: what no sandbox can show. Skipped
/// unless GODMAN_TEST_MACHINE=1.
/// </summary>
public class MachineTests
{
    [Fact]
    public void UserInstall_WorksFromANewTerminalAndTheAppMenu()
    {
        using var godman = Godman.OnThisMachine();

        godman.Run("install", "--version", "9.9.1", "--archive", godman.Archive("9.9.1"), "--activate").Ok();

        var install = Assert.Single(godman.Installs);
        Platform.Current.EchoFromNewTerminal("hello").Ok().Says("hello");
        Assert.Equal(install.Path, Platform.Current.PersistedGodotHome(global: false, godman.ConfigDirectory));
        Assert.True(File.Exists(Platform.Current.LauncherTarget(Assert.Single(Godman.LauncherEntries(godman.User)))));

        godman.Run("remove", install.Id.ToString(), "--delete").Ok();

        Platform.Current.EchoFromNewTerminal("hello").Failed();
        Assert.Empty(Godman.LauncherEntries(godman.User));
        Assert.False(Directory.Exists(install.Path));
    }

    [Fact]
    public void GlobalInstall_WorksForEveryoneAndIsRemoved()
    {
        using var godman = Godman.OnThisMachine();
        var global = Platform.Current.RealGlobal;

        godman.RunAsAdmin("install", "--version", "9.9.1", "--archive", godman.Archive("9.9.1"), "--scope", "Global", "--activate").Ok();

        var install = Assert.Single(Godman.ReadInstalls(global.Registry));
        Platform.Current.EchoFromNewTerminal("hello").Ok().Says("hello");
        Assert.True(File.Exists(Platform.Current.LauncherTarget(Assert.Single(Godman.LauncherEntries(global)))));
        godman.Run("list").Ok().Says("9.9.1");
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(install.Path, Platform.Current.PersistedGodotHome(global: true, godman.ConfigDirectory));
        }
        else
        {
            // macOS keeps HOME under sudo; files of root's there would lock the user out.
            Assert.False(File.Exists(godman.User.Registry), "The sudo run wrote to the user's own folder.");
        }

        godman.RunAsAdmin("remove", install.Id.ToString(), "--delete").Ok();

        Platform.Current.EchoFromNewTerminal("hello").Failed();
        Assert.Empty(Godman.ReadInstalls(global.Registry));
        Assert.Empty(Godman.LauncherEntries(global));
        Assert.False(Directory.Exists(install.Path));
    }

    [Fact]
    public void GlobalInstall_WithoutAdminRights_ChangesNothingAndSaysWhatToRun()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows asks through UAC instead.");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Running as root.");
        Assert.SkipWhen(IsWritable("/usr/local/bin") && IsWritable("/usr/local/lib"),
            "Homebrew on Intel Macs gives the user /usr/local, so no admin rights are needed.");
        using var godman = Godman.OnThisMachine();

        godman.Run("install", "--version", "9.9.1", "--archive", godman.Archive("9.9.1"), "--scope", "Global", "--activate")
            .Failed().Says("nothing was changed").Says("sudo");

        Assert.False(File.Exists(Platform.Current.RealGlobal.Shim));
        Assert.Empty(Godman.LauncherEntries(Platform.Current.RealGlobal));
        godman.Run("list").Ok().Says("No installs registered");
    }

    private static bool IsWritable(string directory)
    {
        try
        {
            using var probe = File.Create(Path.Combine(directory, Path.GetRandomFileName()), 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    [Fact]
    public void Clean_RemovesUserAndGlobalInstalls()
    {
        using var godman = Godman.OnThisMachine();
        godman.Run("install", "--version", "9.9.1", "--archive", godman.Archive("9.9.1"), "--activate").Ok();
        godman.RunAsAdmin("install", "--version", "9.9.2", "--archive", godman.Archive("9.9.2"), "--scope", "Global").Ok();

        // As admin first: on Linux sudo cleans the global files and root's own, not the user's.
        godman.RunAsAdmin("clean", "--yes").Ok();
        godman.Run("clean", "--yes").Ok();

        foreach (var scope in new[] { godman.User, Platform.Current.RealGlobal })
        {
            Assert.False(File.Exists(scope.Registry), scope.Registry);
            Assert.False(File.Exists(scope.Shim), scope.Shim);
            Assert.Empty(Godman.LauncherEntries(scope));
        }
    }

    /// <summary>
    /// Every command that raises UAC, from an account without admin rights: each one hands its
    /// work to a hidden *-elevated command in a second process.
    /// </summary>
    [Fact]
    public void WindowsCommands_GetAdminRightsThroughUac()
    {
        using var machine = Godman.OnThisMachine();
        using var owner = new WindowsOwner();
        var global = Platform.Current.RealGlobal;
        string? GlobalHome() => Platform.Current.PersistedGodotHome(global: true, machine.ConfigDirectory);
        string Archive(string version) => Platform.Current.CreateArchive(owner.Work, version, dotnet: false);

        owner.Run("install", "--version", "9.9.1", "--archive", Archive("9.9.1"), "--activate").Ok();
        var own = Assert.Single(Godman.ReadInstalls(owner.RegistryFile));

        owner.Run("install", "--version", "9.9.2", "--archive", Archive("9.9.2"), "--scope", "Global", "--activate").Ok().Says("UAC");
        var shared = Assert.Single(Godman.ReadInstalls(global.Registry));
        Assert.Equal(shared.Path, GlobalHome());
        Assert.Single(Godman.LauncherEntries(global));
        Platform.Current.EchoFromNewTerminal("hello").Ok().Says("hello");

        // Leaving a global install needs admin rights too: it clears the machine's GODOT_HOME.
        owner.Run("activate", own.Id.ToString()).Ok();
        Assert.Null(GlobalHome());
        Assert.False(File.Exists(global.Shim));

        owner.Run("activate", shared.Id.ToString()).Ok();
        Assert.Equal(shared.Path, GlobalHome());

        owner.Run("deactivate").Ok();
        Assert.Null(GlobalHome());
        Assert.False(File.Exists(global.Shim));

        owner.Run("remove", shared.Id.ToString(), "--delete").Ok();
        Assert.Empty(Godman.ReadInstalls(global.Registry));
        Assert.Empty(Godman.LauncherEntries(global));
        Assert.False(Directory.Exists(shared.Path));

        owner.Run("install", "--version", "9.9.3", "--archive", Archive("9.9.3"), "--scope", "Global").Ok();
        owner.Run("clean", "--yes").Ok();
        Assert.False(File.Exists(global.Registry));
        Assert.Empty(Godman.LauncherEntries(global));
    }
}
