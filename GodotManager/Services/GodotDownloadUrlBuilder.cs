using GodotManager.Domain;
using System.Runtime.InteropServices;

namespace GodotManager.Services;

internal sealed class GodotDownloadUrlBuilder
{
    private const string OfficialDownloadsBase = "https://downloads.godotengine.org/";

    public bool TryBuildUri(string version, InstallEdition edition, InstallPlatform platform, out Uri? uri, out string? error)
    {
        uri = null;
        error = null;

        var versionSegment = $"{version}-stable";

        switch (platform)
        {
            case InstallPlatform.Linux:
                return TryLinux(version, edition, versionSegment, out uri, out error);
            case InstallPlatform.Windows:
                return TryWindows(version, edition, out uri, out error);
            case InstallPlatform.MacOS:
                return TryMacOS(version, edition, RuntimeInformation.OSArchitecture, out uri, out error);
            default:
                error = "Unsupported platform.";
                return false;
        }
    }

    private bool TryLinux(string version, InstallEdition edition, string versionSegment, out Uri? uri, out string? error)
    {
        uri = null;
        error = null;

        var slug = edition switch
        {
            InstallEdition.Standard => "linux.x86_64.zip",
            InstallEdition.DotNet => "mono_linux_x86_64.zip",
            _ => null
        };

        if (slug is null)
        {
            error = "Unsupported edition.";
            return false;
        }

        var candidate = $"{OfficialDownloadsBase}?version={version}&flavor=stable&slug={slug}&platform=linux.64";
        return TryCreate(candidate, out uri, out error);
    }

    private bool TryWindows(string version, InstallEdition edition, out Uri? uri, out string? error)
    {
        uri = null;
        error = null;

        var slug = edition switch
        {
            InstallEdition.Standard => "win64.exe.zip",
            InstallEdition.DotNet => "mono_win64.zip",
            _ => null
        };

        if (slug is null)
        {
            error = "Unsupported edition.";
            return false;
        }

        var candidate = $"{OfficialDownloadsBase}?version={version}&flavor=stable&slug={slug}&platform=windows.64";
        return TryCreate(candidate, out uri, out error);
    }

    /// <summary>
    /// Godot 4.8 replaced the universal Mac build with one per processor, and Godot 3 called
    /// the system osx. Older 3.x names (before 3.3) are not covered.
    /// </summary>
    internal static bool TryMacOS(string version, InstallEdition edition, Architecture architecture, out Uri? uri, out string? error)
    {
        uri = null;
        var prefix = edition switch
        {
            InstallEdition.Standard => "",
            InstallEdition.DotNet => "mono_",
            _ => null
        };

        if (prefix is null)
        {
            error = "Unsupported edition.";
            return false;
        }

        var known = Version.TryParse(version, out var parsed);
        var system = known && parsed!.Major < 4 ? "osx" : "macos";
        var processor = known && parsed! < new Version(4, 8) ? "universal"
            : architecture == Architecture.Arm64 ? "arm64"
            : "x86_64";

        return TryCreate(
            $"{OfficialDownloadsBase}?version={version}&flavor=stable&slug={prefix}{system}.{processor}.zip&platform=macos.{processor}",
            out uri, out error);
    }

    private static bool TryCreate(string candidate, out Uri? uri, out string? error)
    {
        if (Uri.TryCreate(candidate, UriKind.Absolute, out var parsed))
        {
            uri = parsed;
            error = null;
            return true;
        }

        uri = null;
        error = "Failed to build download URL.";
        return false;
    }
}
