using GodotManager.Domain;
using System;
using System.IO;

namespace GodotManager.Tests.Helpers;

/// <summary>
/// Factory for creating InstallEntry instances with sensible defaults.
/// </summary>
internal static class InstallEntryFactory
{
    /// <summary>An install directory with what a launcher entry needs: on macOS, the app it clones.</summary>
    public static string CreateDirectory(string path)
    {
        Directory.CreateDirectory(path);
        if (OperatingSystem.IsMacOS())
        {
            var program = Directory.CreateDirectory(Path.Combine(path, "Godot.app", "Contents", "MacOS")).FullName;
            File.WriteAllText(Path.Combine(program, "Godot"), "fake binary");
        }

        return path;
    }

    public static InstallEntry Create(
        string version = "4.5.1",
        InstallEdition edition = InstallEdition.Standard,
        InstallScope scope = InstallScope.User,
        string? path = null,
        string? checksum = null)
    {
        return new InstallEntry
        {
            Version = version,
            Edition = edition,
            Platform = HostPlatform.Current,
            Scope = scope,
            Path = path ?? $"/tmp/godman-test/{Guid.NewGuid():N}",
            Checksum = checksum
        };
    }
}
