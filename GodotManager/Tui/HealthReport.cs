using GodotManager.Config;
using GodotManager.Domain;
using GodotManager.Services;

namespace GodotManager.Tui;

/// <param name="Problem">A few words for the Health panel; null when the check passed.</param>
internal sealed record HealthCheck(string Name, string Detail, string? Problem = null);

/// <summary>The short version of `godman doctor` that the TUI keeps on screen.</summary>
internal static class HealthReport
{
    public const string Command = "godot command";

    public static IReadOnlyList<HealthCheck> Build(InstallRegistry registry, AppPaths paths, string? copiesWarning = null)
    {
        var checks = new List<HealthCheck>();
        void Add(string name, string detail, bool ok, string problem) =>
            checks.Add(new HealthCheck(name, detail, ok ? null : problem));

        if (paths.LegacyGlobalRootOverrideWarning is { } legacy)
        {
            Add("GODMAN_GLOBAL_ROOT", legacy, false, "GODMAN_GLOBAL_ROOT is outdated");
        }

        if (copiesWarning is not null)
        {
            Add("godman copies", copiesWarning, false, "more than one godman");
        }

        foreach (var entry in registry.Installs)
        {
            Add($"{TuiText.Name(entry)} folder", entry.Path, Directory.Exists(entry.Path), $"{entry.Version} folder missing");
        }

        var active = registry.GetActive();
        if (active is not null)
        {
            // The same helper as the CLI doctor, in the active install's scope.
            var shim = EnvironmentService.InspectShim(paths, active.Scope);
            if (shim.Exists && shim.MissingTarget is { } target)
            {
                Add(Command, $"{target} is missing, so the godot command runs nothing.", false, "godot command broken");
            }
            else
            {
                Add(Command, shim.Exists ? shim.ShimPath : $"{shim.ShimPath} is missing.", shim.Exists, "godot command missing");
            }
        }
        else if (registry.Installs.Count > 0)
        {
            Add("Active version", "The godot command runs nothing until you activate a version.", false, "nothing is active");
        }

        Add("Settings folder", paths.ConfigDirectory, Directory.Exists(paths.ConfigDirectory), "settings folder missing");
        var installs = paths.GetInstallRoot(InstallScope.User);
        Add("Installs folder", installs, Directory.Exists(installs), "installs folder missing");
        return checks;
    }
}
