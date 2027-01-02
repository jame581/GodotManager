using Microsoft.Win32;
using System.IO.Compression;

namespace GodotManager.AppTests;

internal sealed class WindowsPlatform : Platform
{
    private const string MachineEnvironment = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    private static string Folder(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder);

    public override string LauncherPattern => "*.lnk";

    public override Dictionary<string, string?> SandboxEnvironment(string root) => new()
    {
        ["GODMAN_HOME"] = Path.Combine(root, "home"),
        ["GODMAN_GLOBAL_ROOT"] = Path.Combine(root, "global"),
        ["GODMAN_LAUNCHER_ROOT"] = Path.Combine(root, "launcher")
    };

    public override ScopePaths SandboxUser(string root) =>
        Paths(Path.Combine(root, "home"), Path.Combine(root, "launcher", "user"));

    public override ScopePaths RealUser =>
        Paths(Folder(Environment.SpecialFolder.ApplicationData), Folder(Environment.SpecialFolder.StartMenu));

    public override ScopePaths RealGlobal =>
        Paths(Folder(Environment.SpecialFolder.ProgramFiles), Folder(Environment.SpecialFolder.CommonStartMenu));

    private static ScopePaths Paths(string root, string startMenu) => new(
        Path.Combine(root, "godman", "installs.json"),
        Path.Combine(root, "godman", "bin", "godot.cmd"),
        Path.Combine(startMenu, "Programs", "godman"));

    public override string LauncherTarget(string entry) =>
        Shell.Run("powershell", ["-NoProfile", "-Command",
            $"(New-Object -ComObject WScript.Shell).CreateShortcut('{entry.Replace("'", "''")}').TargetPath"]).Ok().Output.Trim();

    // CI runners are already elevated, so godman does the work in-process there.
    public override CommandResult RunAsAdmin(string file, IEnumerable<string> arguments) => Shell.Run(file, arguments);

    public override CommandResult Echo(string shim, string text) => RunShim(shim, "/c", "echo", text);

    public override CommandResult RunShim(string shim, params string[] arguments) =>
        Shell.Run("cmd", ["/c", shim, .. arguments]);

    public override CommandResult EchoFromNewTerminal(string text)
    {
        // What Explorer hands a new process: the machine PATH followed by the user's.
        var path = $"{Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine)};" +
                   Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User);
        return Shell.Run("cmd", ["/c", "godot", "/c", "echo", text], new Dictionary<string, string?> { ["PATH"] = path });
    }

    public override string? PersistedGodotHome(bool global, string configDirectory)
    {
        using var key = global ? Registry.LocalMachine.OpenSubKey(MachineEnvironment) : Registry.CurrentUser.OpenSubKey("Environment");
        return key?.GetValue("GODOT_HOME") as string;
    }

    /// <summary>godman writes the user's GODOT_HOME and PATH to the real registry even under GODMAN_HOME.</summary>
    public override IDisposable KeepUserSettings()
    {
        string[] names = ["GODOT_HOME", "Path"];
        using var key = Registry.CurrentUser.OpenSubKey("Environment")!;
        var saved = names.Select(name =>
        {
            var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return (name, value, kind: value is null ? RegistryValueKind.None : key.GetValueKind(name));
        }).ToList();

        return new Restore(() =>
        {
            using var writable = Registry.CurrentUser.OpenSubKey("Environment", writable: true)!;
            foreach (var (name, value, kind) in saved)
            {
                if (value is null)
                {
                    writable.DeleteValue(name, throwOnMissingValue: false);
                }
                else
                {
                    writable.SetValue(name, value, kind);
                }
            }
        });
    }

    protected override string BinaryName(string version, bool dotnet) =>
        dotnet ? $"Godot_v{version}-stable_mono_win64.exe" : $"Godot_v{version}-stable_win64.exe";

    // A copy of cmd.exe: a real program that can echo its arguments back.
    protected override void WriteFakeGodot(ZipArchive archive, string entryName) =>
        archive.CreateEntryFromFile(Path.Combine(Environment.SystemDirectory, "cmd.exe"), entryName);
}
