using System.Text.Json;
using Xunit;

namespace GodotManager.AppTests;

internal sealed record RegisteredInstall(Guid Id, string Version, string Path, bool ChecksumVerified);

/// <summary>Runs the published godman, either confined to a temp directory or on the real machine.</summary>
internal sealed class Godman : IDisposable
{
    private readonly Dictionary<string, string?> _environment;
    private readonly IDisposable _settings;
    private readonly bool _machine;

    public string Work { get; } = Directory.CreateTempSubdirectory("godman-app-test-").FullName;

    public ScopePaths User { get; }

    private Godman(bool machine)
    {
        _machine = machine;
        _environment = new Dictionary<string, string?>
        {
            ["NO_COLOR"] = "1",
            // GitHub counts the update check, so test runs must not add to it.
            ["GODMAN_NO_UPDATE_CHECK"] = "1",
            ["GODOT_HOME"] = null,
            ["XDG_DATA_HOME"] = null,
            ["GODMAN_HOME"] = null,
            ["GODMAN_GLOBAL_ROOT"] = null,
            ["GODMAN_LAUNCHER_ROOT"] = null,
            ["GODOT_MANAGER_HOME"] = null,
            ["GODOT_MANAGER_GLOBAL_ROOT"] = null
        };

        if (machine)
        {
            User = Platform.Current.RealUser;
        }
        else
        {
            User = Platform.Current.SandboxUser(Work);
            foreach (var (name, value) in Platform.Current.SandboxEnvironment(Work))
            {
                _environment[name] = value;
                Directory.CreateDirectory(value!);
            }
        }

        _settings = Platform.Current.KeepUserSettings();
    }

    public static Godman Sandboxed() => new(machine: false);

    public static Godman OnThisMachine()
    {
        TestSettings.RequireMachine();
        foreach (var registry in new[] { Platform.Current.RealUser.Registry, Platform.Current.RealGlobal.Registry })
        {
            Assert.False(File.Exists(registry) && ReadInstalls(registry).Count > 0,
                $"{registry} lists installs. Machine tests only run where godman is not in use.");
        }

        return new Godman(machine: true);
    }

    public IReadOnlyDictionary<string, string?> Environment => _environment;

    public string ConfigDirectory => Path.GetDirectoryName(User.Registry)!;

    public CommandResult Run(params string[] arguments) => Shell.Run(TestSettings.Binary, arguments, _environment);

    public CommandResult RunAsAdmin(params string[] arguments) =>
        Platform.Current.RunAsAdmin(TestSettings.Binary, arguments);

    public string Archive(string version, bool dotnet = false) => Platform.Current.CreateArchive(Work, version, dotnet);

    public IReadOnlyList<RegisteredInstall> Installs => ReadInstalls(User.Registry);

    public Guid? ActiveId
    {
        get
        {
            using var json = JsonDocument.Parse(File.ReadAllText(User.Registry));
            return json.RootElement.GetProperty("activeId") is { ValueKind: JsonValueKind.String } id ? id.GetGuid() : null;
        }
    }

    public static IReadOnlyList<RegisteredInstall> ReadInstalls(string registry)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(registry));
        return json.RootElement.GetProperty("installs").EnumerateArray()
            .Select(x => new RegisteredInstall(
                x.GetProperty("id").GetGuid(),
                x.GetProperty("version").GetString()!,
                x.GetProperty("path").GetString()!,
                x.TryGetProperty("checksumVerified", out var verified) && verified.GetBoolean()))
            .ToList();
    }

    public static string[] LauncherEntries(ScopePaths scope) =>
        Directory.Exists(scope.LauncherDirectory)
            ? Directory.GetFileSystemEntries(scope.LauncherDirectory, Platform.Current.LauncherPattern)
            : [];

    public void Dispose()
    {
        if (_machine)
        {
            // A failed test must not leave installs behind for the next one.
            RunAsAdmin("clean", "--yes");
            Run("clean", "--yes");
        }

        _settings.Dispose();
        Directory.Delete(Work, recursive: true);
    }
}
