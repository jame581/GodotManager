using Xunit;

namespace GodotManager.AppTests;

/// <summary>What the caller allows, read from the environment.</summary>
internal static class TestSettings
{
    /// <summary>The published binary under test.</summary>
    public static string Binary =>
        Environment.GetEnvironmentVariable("GODMAN_BIN") is { Length: > 0 } path
            ? File.Exists(path) ? Path.GetFullPath(path) : throw new FileNotFoundException("GODMAN_BIN does not exist.", path)
            : throw new InvalidOperationException("Set GODMAN_BIN to the published godman binary.");

    /// <summary>
    /// The version the binary must report, without a pre-release suffix, which godman does not
    /// print. Unset when it does not matter.
    /// </summary>
    public static string? ExpectedVersion =>
        Environment.GetEnvironmentVariable("GODMAN_EXPECTED_VERSION") is { Length: > 0 } version ? version.Split('-')[0] : null;

    /// <summary>
    /// Machine tests install into the real user and global locations. Only for a throwaway
    /// machine such as a CI runner; they also refuse to start where godman is already in use.
    /// </summary>
    public static void RequireMachine() =>
        Assert.SkipUnless(IsOn("GODMAN_TEST_MACHINE"), "Changes the real machine. Set GODMAN_TEST_MACHINE=1 on a throwaway one.");

    /// <summary>Download tests fetch real Godot builds (about 70 MB each).</summary>
    public static void RequireDownloads() =>
        Assert.SkipUnless(IsOn("GODMAN_TEST_DOWNLOADS"), "Downloads real Godot builds. Set GODMAN_TEST_DOWNLOADS=1.");

    private static bool IsOn(string name) => Environment.GetEnvironmentVariable(name) == "1";
}
