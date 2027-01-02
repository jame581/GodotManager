using GodotManager.Domain;
using GodotManager.Services;
using System.Runtime.InteropServices;
using Xunit;

namespace GodotManager.Tests;

public class GodotDownloadUrlBuilderTests
{
    private readonly GodotDownloadUrlBuilder _builder = new();

    [Theory]
    [InlineData("4.5.1", InstallEdition.Standard, InstallPlatform.Linux, "https://downloads.godotengine.org/?version=4.5.1&flavor=stable&slug=linux.x86_64.zip&platform=linux.64")]
    [InlineData("4.5.1", InstallEdition.DotNet, InstallPlatform.Linux, "https://downloads.godotengine.org/?version=4.5.1&flavor=stable&slug=mono_linux_x86_64.zip&platform=linux.64")]
    public void TryBuildUri_Linux_ReturnsExpected(string version, InstallEdition edition, InstallPlatform platform, string expected)
    {
        var ok = _builder.TryBuildUri(version, edition, platform, out var uri, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal(expected, uri!.ToString());
    }

    [Theory]
    [InlineData("4.5.1", InstallEdition.Standard, "win64.exe.zip")]
    [InlineData("4.5.1", InstallEdition.DotNet, "mono_win64.zip")]
    public void TryBuildUri_Windows_UsesOfficialEndpoint(string version, InstallEdition edition, string slug)
    {
        var ok = _builder.TryBuildUri(version, edition, InstallPlatform.Windows, out var uri, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal($"https://downloads.godotengine.org/?version={version}&flavor=stable&slug={slug}&platform=windows.64", uri!.ToString());
    }

    [Theory]
    [InlineData("4.7.1", InstallEdition.Standard, Architecture.Arm64, "macos.universal.zip&platform=macos.universal")]
    [InlineData("4.7.1", InstallEdition.DotNet, Architecture.X64, "mono_macos.universal.zip&platform=macos.universal")]
    [InlineData("4.8", InstallEdition.Standard, Architecture.Arm64, "macos.arm64.zip&platform=macos.arm64")]
    [InlineData("4.8", InstallEdition.DotNet, Architecture.X64, "mono_macos.x86_64.zip&platform=macos.x86_64")]
    [InlineData("4.10.2", InstallEdition.DotNet, Architecture.Arm64, "mono_macos.arm64.zip&platform=macos.arm64")]
    [InlineData("3.6", InstallEdition.Standard, Architecture.Arm64, "osx.universal.zip&platform=macos.universal")]
    public void TryMacOS_FollowsGodotsFileNames(string version, InstallEdition edition, Architecture architecture, string expected)
    {
        Assert.True(GodotDownloadUrlBuilder.TryMacOS(version, edition, architecture, out var uri, out _));

        Assert.Equal($"https://downloads.godotengine.org/?version={version}&flavor=stable&slug={expected}", uri!.ToString());
    }

    [Fact]
    public void TryBuildUri_UnsupportedPlatform_ReturnsError()
    {
        var ok = _builder.TryBuildUri("4.5.1", InstallEdition.Standard, (InstallPlatform)999, out var uri, out var error);

        Assert.False(ok);
        Assert.Null(uri);
        Assert.Equal("Unsupported platform.", error);
    }
}
