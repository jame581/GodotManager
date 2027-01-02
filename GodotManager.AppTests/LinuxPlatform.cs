using System.IO.Compression;
using System.Text.RegularExpressions;

namespace GodotManager.AppTests;

internal sealed partial class LinuxPlatform : Platform
{
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public override string LauncherPattern => "godman-godot-*.desktop";

    // HOME rather than GODMAN_HOME, so the default layout is what gets tested.
    public override Dictionary<string, string?> SandboxEnvironment(string root) => new()
    {
        ["HOME"] = Path.Combine(root, "home"),
        ["GODMAN_GLOBAL_ROOT"] = Path.Combine(root, "global"),
        ["GODMAN_LAUNCHER_ROOT"] = Path.Combine(root, "launcher")
    };

    public override ScopePaths SandboxUser(string root) =>
        UserPaths(Path.Combine(root, "home"), Path.Combine(root, "launcher", "user"));

    public override ScopePaths RealUser => UserPaths(Home, Path.Combine(Home, ".local", "share"));

    public override ScopePaths RealGlobal => new(
        "/usr/local/lib/godman/installs.json", "/usr/local/bin/godot", "/usr/local/share/applications");

    private static ScopePaths UserPaths(string home, string data) => new(
        Path.Combine(home, ".config", "godman", "installs.json"),
        Path.Combine(home, ".local", "bin", "godot"),
        Path.Combine(data, "applications"));

    public override string LauncherTarget(string entry) =>
        ExecLine().Match(File.ReadAllText(entry)).Groups[1].Value;

    public override CommandResult RunAsAdmin(string file, IEnumerable<string> arguments) =>
        Shell.Run("sudo", ["-n", file, .. arguments]);

    public override CommandResult Echo(string shim, string text) => RunShim(shim, text);

    public override CommandResult RunShim(string shim, params string[] arguments) => Shell.Run(shim, arguments);

    public override CommandResult EchoFromNewTerminal(string text) =>
        Shell.Run("bash", ["-c", "godot \"$1\"", "bash", text], new Dictionary<string, string?>
        {
            ["PATH"] = $"{Home}/.local/bin:/usr/local/bin:/usr/bin:/bin"
        });

    public override string? PersistedGodotHome(bool global, string configDirectory)
    {
        var script = Path.Combine(configDirectory, "env.sh");
        return File.Exists(script)
            ? Shell.Run("bash", ["-c", "source \"$1\" && printf %s \"$GODOT_HOME\"", "bash", script]).Ok().Output
            : null;
    }

    public override IDisposable KeepUserSettings() => new Restore(() => { });

    protected override string BinaryName(string version, bool dotnet) =>
        dotnet ? $"Godot_v{version}-stable_mono_linux.x86_64" : $"Godot_v{version}-stable_linux.x86_64";

    protected override void WriteFakeGodot(ZipArchive archive, string entryName)
    {
        var entry = archive.CreateEntry(entryName);
        entry.ExternalAttributes = Convert.ToInt32("100755", 8) << 16;
        using var writer = new StreamWriter(entry.Open());
        writer.Write("#!/bin/sh\necho \"$@\"\n");
    }

    [GeneratedRegex("^Exec=\"(.+)\"$", RegexOptions.Multiline)]
    private static partial Regex ExecLine();
}
