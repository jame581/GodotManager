using System.IO.Compression;

namespace GodotManager.AppTests;

/// <summary>Where godman keeps one scope's files.</summary>
internal sealed record ScopePaths(string Registry, string Shim, string LauncherDirectory);

/// <summary>
/// Everything the tests need to know about an operating system. Supporting another one means
/// one more subclass here and one more row in the CI matrix.
/// </summary>
internal abstract class Platform
{
    public static Platform Current { get; } =
        OperatingSystem.IsWindows() ? new WindowsPlatform()
        : OperatingSystem.IsLinux() ? new LinuxPlatform()
        : OperatingSystem.IsMacOS() ? new MacPlatform()
        : throw new PlatformNotSupportedException("Add a Platform subclass for this system.");

    /// <summary>Variables that confine godman to <paramref name="root"/>.</summary>
    public abstract Dictionary<string, string?> SandboxEnvironment(string root);

    public abstract ScopePaths SandboxUser(string root);

    /// <summary>The default locations, used by the machine tests.</summary>
    public abstract ScopePaths RealUser { get; }

    public abstract ScopePaths RealGlobal { get; }

    public abstract string LauncherPattern { get; }

    /// <summary>The program a launcher entry starts.</summary>
    public abstract string LauncherTarget(string entry);

    /// <summary>Runs a godman command with the rights a global install needs.</summary>
    public abstract CommandResult RunAsAdmin(string file, IEnumerable<string> arguments);

    /// <summary>Starts a shim, asking the fake Godot inside the test archive to print <paramref name="text"/>.</summary>
    public abstract CommandResult Echo(string shim, string text);

    public abstract CommandResult RunShim(string shim, params string[] arguments);

    /// <summary>Runs <c>godot</c> by name, with the PATH a newly opened terminal would have.</summary>
    public abstract CommandResult EchoFromNewTerminal(string text);

    /// <summary>GODOT_HOME as godman persisted it for the scope, or null.</summary>
    public abstract string? PersistedGodotHome(bool global, string configDirectory);

    /// <summary>Saves per-user settings that no sandbox variable redirects; disposing restores them.</summary>
    public abstract IDisposable KeepUserSettings();

    protected abstract string BinaryName(string version, bool dotnet);

    /// <summary>The folder inside the archive that holds the binary: empty, or ending in a slash.</summary>
    protected virtual string ArchiveFolder(string binary, bool dotnet) =>
        dotnet ? Path.GetFileNameWithoutExtension(binary) + "/" : "";

    protected abstract void WriteFakeGodot(ZipArchive archive, string entryName);

    /// <summary>
    /// A small archive laid out like a real Godot download: the binary alone for the standard
    /// edition, one folder down beside GodotSharp/ for .NET.
    /// </summary>
    public string CreateArchive(string directory, string version, bool dotnet)
    {
        var binary = BinaryName(version, dotnet);
        var folder = ArchiveFolder(binary, dotnet);
        var path = Path.Combine(directory, $"{version}-{(dotnet ? "dotnet" : "standard")}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        WriteFakeGodot(archive, folder + binary);
        if (dotnet)
        {
            using var writer = new StreamWriter(archive.CreateEntry(folder + "GodotSharp/Api/GodotSharp.dll").Open());
            writer.Write("not a real assembly");
        }

        return path;
    }

    protected sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
