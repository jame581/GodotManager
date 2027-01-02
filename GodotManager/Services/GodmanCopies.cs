namespace GodotManager.Services;

/// <summary>
/// Finds several godman binaries on PATH, such as one from the install script in ~/.local/bin
/// and one from a package in /usr/bin. Only the first runs, so updating the other changes nothing.
/// </summary>
internal static class GodmanCopies
{
    /// <summary>What to tell the user, or null when there is at most one copy.</summary>
    public static string? GetWarning()
    {
        // On Windows, WinGet puts links to its copy on PATH, which are not second copies.
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        try
        {
            return BuildWarning(Find(Environment.GetEnvironmentVariable("PATH")));
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static IReadOnlyList<string> Find(string? path)
    {
        var found = new List<string>();
        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var directory in (path ?? "").Split(':').Where(Path.IsPathRooted))
        {
            var file = new FileInfo(Path.Combine(directory, "godman"));
            // Until 1.3.0, /usr/local/bin/godman was a directory of installs: Exists is false for it.
            if (file.Exists && targets.Add(RealPath(file)))
            {
                found.Add(file.FullName);
            }
        }

        return found;
    }

    internal static string? BuildWarning(IReadOnlyList<string> copies) => copies.Count < 2
        ? null
        : $"More than one godman is installed. `godman` runs {copies[0]}, not {string.Join(" or ", copies.Skip(1))}. " +
          "Remove the one you do not want: a package with your package manager, any other copy by deleting the file.";

    /// <summary>/bin is a link to /usr/bin on current distributions, so the folder counts too.</summary>
    private static string RealPath(FileInfo file)
    {
        var directory = file.Directory!;
        var folder = directory.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? directory.FullName;
        return file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.Combine(folder, file.Name);
    }
}
