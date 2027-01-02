using System.Text.RegularExpressions;

namespace GodotManager.Services;

/// <summary>How to update this copy of godman: a command to run, or a page to download from.</summary>
internal sealed partial record UpdateCommand(string Text, bool IsLink = false)
{
    private const string Repository = "https://github.com/jame581/GodotManager";
    private const string Script = "https://raw.githubusercontent.com/jame581/GodotManager/main/install.sh";

    /// <summary>Where the .deb and .rpm put godman. Nothing else installs there.</summary>
    private const string PackagedPath = "/usr/bin/godman";

    internal static readonly UpdateCommand DownloadPage = new($"{Repository}/releases/latest", IsLink: true);

    public static UpdateCommand ForThisInstall(string latest)
    {
        var path = Environment.ProcessPath;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return OperatingSystem.IsWindows() ? ForWindows(path)
            : OperatingSystem.IsLinux() ? path == PackagedPath ? ForPackage(latest, File.Exists) : ForLinux(path, home, IsWritable)
            : DownloadPage;
    }

    /// <summary>winget only upgrades what it installed, and that always runs from a WinGet folder.</summary>
    internal static UpdateCommand ForWindows(string? processPath) =>
        processPath?.Contains(@"\WinGet\", StringComparison.OrdinalIgnoreCase) == true
            ? new("winget upgrade --id JanMesarc.GodMan")
            : DownloadPage;

    /// <summary>
    /// godman is in no package repository, so "dnf upgrade" would find nothing: the command
    /// installs the package file from the release. packaging/build-linux-packages.sh names it.
    /// </summary>
    internal static UpdateCommand ForPackage(string latest, Func<string, bool> exists)
    {
        var release = $"{Repository}/releases/download/v{latest}";
        var rpm = $"{release}/godman-{latest}-1.x86_64.rpm";
        // dpkg can be installed on Fedora and rpm on Debian, so what counts is who owns this copy.
        if (exists("/var/lib/dpkg/info/godman.list"))
        {
            return new($"curl -fLo /tmp/godman.deb {release}/godman_{latest}_amd64.deb && sudo apt install /tmp/godman.deb");
        }

        // Image-based systems such as Silverblue do not install packages with dnf.
        return exists("/run/ostree-booted") ? DownloadPage
            : exists("/usr/bin/dnf") ? new($"sudo dnf install {rpm}")
            : exists("/usr/bin/zypper") ? new($"sudo zypper install --allow-unsigned-rpm {rpm}")
            : DownloadPage;
    }

    /// <summary>The install script replaces a plain download too, when told where it is.</summary>
    internal static UpdateCommand ForLinux(string? processPath, string home, Func<string, bool> isWritable)
    {
        // Not Path.GetDirectoryName: on Windows, where the tests also run, it changes the slashes.
        var slash = processPath?.LastIndexOf('/') ?? -1;
        var directory = slash > 0 ? processPath![..slash] : null;
        // An unusual path is not worth quoting.
        if (directory is null || processPath![(slash + 1)..] != "godman" || !PlainPath().IsMatch(directory))
        {
            return DownloadPage;
        }

        var target = directory == $"{home}/.local/bin" ? "" : $"GODMAN_INSTALL_DIR=\"{directory}\" ";
        var sudo = isWritable(directory) ? "" : "sudo ";
        // sudo resets HOME, so the script's default folder would be root's.
        if (sudo != "" && target == "")
        {
            target = $"GODMAN_INSTALL_DIR=\"{directory}\" ";
        }

        return new($"curl -fsSL {Script} | {sudo}{target}bash");
    }

    private static bool IsWritable(string directory)
    {
        try
        {
            using var probe = File.Create(
                Path.Combine(directory, $".godman-{Guid.NewGuid():N}"), 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [GeneratedRegex(@"^[\w/. @+-]+$")]
    private static partial Regex PlainPath();
}
