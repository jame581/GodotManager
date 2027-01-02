using GodotManager.Services;
using GodotManager.Tests.Helpers;
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace GodotManager.Tests;

public sealed class UpdateCheckerTests : IDisposable
{
    private sealed class Server : HttpMessageHandler
    {
        public string? Body { get; set; } = "1.5.0\n";
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Assert.Equal(UpdateChecker.Source, request.RequestUri!.ToString());
            return Body is null
                ? throw new HttpRequestException("offline")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body) });
        }
    }

    private readonly GodmanTestFixture _fixture = new();
    private readonly Server _server = new();
    private DateTimeOffset _now = new(2027, 1, 2, 9, 30, 0, TimeSpan.FromHours(1));

    public void Dispose() => _fixture.Dispose();

    // A new one each time, as on each start of godman.
    private UpdateChecker Checker(string current = "1.4.1", string? off = null, string? ci = null) =>
        new(_fixture.Paths, new HttpClient(_server))
        {
            Current = current,
            Clock = () => _now,
            Variable = name => name == UpdateChecker.OffSwitch ? off : name == "CI" ? ci : null
        };

    private string StateFile => Path.Combine(_fixture.Paths.ConfigDirectory, "update-check.json");

    [Fact]
    public async Task NewerVersion_IsOffered_ButFetchedOnlyOnceAWeek()
    {
        var offer = await Checker().CheckAsync();
        Assert.Equal(("1.4.1", "1.5.0"), (offer!.Current, offer.Latest));

        _now = _now.AddDays(6);
        Assert.NotNull(await Checker().CheckAsync());
        Assert.Equal(1, _server.Requests);

        _now = _now.AddDays(1);
        await Checker().CheckAsync();
        Assert.Equal(2, _server.Requests);
    }

    [Theory]
    [InlineData("1.5.0")]
    [InlineData("1.10.0")]
    public async Task SameOrOlderVersion_IsNotOffered(string current) =>
        Assert.Null(await Checker(current).CheckAsync());

    [Theory]
    [InlineData("1", null)]
    [InlineData("true", null)]
    [InlineData(null, "true")]
    public async Task OffSwitchAndCi_StopTheRequestAndTheNotice(string? off, string? ci)
    {
        await Checker().CheckAsync();
        _now = _now.AddDays(30);

        Assert.Null(await Checker(off: off, ci: ci).CheckAsync());
        Assert.Equal(1, _server.Requests);
    }

    [Fact]
    public async Task Offline_IsSilent_AndTriesAgainTheNextDay()
    {
        _server.Body = null;
        Assert.Null(await Checker().CheckAsync());
        Assert.Null(await Checker().CheckAsync());
        Assert.Equal(1, _server.Requests);

        _now = _now.AddDays(1);
        _server.Body = "1.5.0";
        Assert.NotNull(await Checker().CheckAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Log in to the hotel wifi</html>")]
    [InlineData("1.5")]
    [InlineData("1.5.0-beta1")]
    public async Task AnythingButAVersion_IsIgnored(string body)
    {
        _server.Body = body;
        Assert.Null(await Checker().CheckAsync());
    }

    [Fact]
    public async Task Skip_LastsUntilTheNextVersion()
    {
        Checker().Skip((await Checker().CheckAsync())!);
        Assert.Null(await Checker().CheckAsync());

        _now = _now.AddDays(7);
        Assert.Null(await Checker().CheckAsync());

        _now = _now.AddDays(7);
        _server.Body = "1.5.1";
        Assert.Equal("1.5.1", (await Checker().CheckAsync())!.Latest);
    }

    [Fact]
    public async Task RemindTomorrow_IsQuietForTheRestOfTheDay()
    {
        await Checker().CheckAsync();
        Checker().RemindTomorrow();

        _now = _now.AddHours(14);
        Assert.Null(await Checker().CheckAsync());

        _now = _now.AddHours(1);
        Assert.NotNull(await Checker().CheckAsync());
        Assert.Equal(1, _server.Requests);
    }

    [Fact]
    public async Task ClockThatWasFarAhead_DoesNotStopTheCheck()
    {
        var real = _now;
        _now = real.AddYears(5);
        await Checker().CheckAsync();
        Checker().RemindTomorrow();

        _now = real;
        Assert.NotNull(await Checker().CheckAsync());
        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task DamagedState_StartsOver()
    {
        await File.WriteAllTextAsync(StateFile, "{ not json", TestContext.Current.CancellationToken);
        Assert.NotNull(await Checker().CheckAsync());
    }

    // Otherwise every start would fetch, and count, again.
    [Fact]
    public async Task StateThatCannotBeSaved_MeansNoRequest()
    {
        Directory.CreateDirectory(StateFile);
        Assert.Null(await Checker().CheckAsync());
        Assert.Equal(0, _server.Requests);
    }

    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\Microsoft\WinGet\Links\godman.exe", "winget upgrade --id JanMesarc.GodMan")]
    [InlineData(@"C:\Program Files\WinGet\Packages\JanMesarc.GodMan_x\godman.exe", "winget upgrade --id JanMesarc.GodMan")]
    [InlineData(@"D:\Tools\godman.exe", null)]
    [InlineData(null, null)]
    public void Windows_UsesWingetOnlyForItsOwnInstalls(string? path, string? expected) =>
        Assert.Equal(expected ?? UpdateCommand.DownloadPage.Text, UpdateCommand.ForWindows(path).Text);

    // The file names must match what packaging/build-linux-packages.sh writes.
    [Theory]
    [InlineData("curl -fLo /tmp/godman.deb {0}/godman_1.5.0_amd64.deb && sudo apt install /tmp/godman.deb", "/var/lib/dpkg/info/godman.list", "/usr/bin/dnf")]
    [InlineData("sudo dnf install {0}/godman-1.5.0-1.x86_64.rpm", "/usr/bin/dnf", "/usr/bin/zypper")]
    [InlineData("sudo zypper install --allow-unsigned-rpm {0}/godman-1.5.0-1.x86_64.rpm", "/usr/bin/zypper")]
    [InlineData(null, "/run/ostree-booted", "/usr/bin/dnf")]
    [InlineData(null)]
    public void LinuxPackage_IsReplacedByTheNewPackage(string? expected, params string[] files)
    {
        var command = UpdateCommand.ForPackage("1.5.0", x => files.Contains(x));
        Assert.Equal(expected is null, command.IsLink);
        if (expected is not null)
        {
            Assert.Equal(string.Format(expected, "https://github.com/jame581/GodotManager/releases/download/v1.5.0"), command.Text);
        }
    }

    [Theory]
    [InlineData("/home/a/.local/bin/godman", true, "bash")]
    [InlineData("/home/a/.local/bin/godman", false, "sudo GODMAN_INSTALL_DIR=\"/home/a/.local/bin\" bash")]
    [InlineData("/home/a/my tools/godman", true, "GODMAN_INSTALL_DIR=\"/home/a/my tools\" bash")]
    [InlineData("/usr/local/bin/godman", false, "sudo GODMAN_INSTALL_DIR=\"/usr/local/bin\" bash")]
    [InlineData("/home/a/$(id)/godman", true, null)]
    [InlineData("/home/a/.local/bin/godman-1.4.1", true, null)]
    [InlineData(null, true, null)]
    public void Linux_RunsTheInstallScriptForTheSameFolder(string? path, bool writable, string? expected)
    {
        var command = UpdateCommand.ForLinux(path, "/home/a", _ => writable);
        Assert.Equal(expected is null, command.IsLink);
        if (expected is not null)
        {
            Assert.Equal($"curl -fsSL https://raw.githubusercontent.com/jame581/GodotManager/main/install.sh | {expected}", command.Text);
        }
    }
}
