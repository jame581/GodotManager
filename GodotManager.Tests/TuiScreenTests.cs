using GodotManager.Domain;
using GodotManager.Services;
using GodotManager.Tests.Helpers;
using GodotManager.Tui;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace GodotManager.Tests;

public class TuiScreenTests
{
    private static readonly string Home = Path.Combine(Path.GetTempPath(), "someone");
    private readonly TuiModel _model = new(() => new DateTime(2027, 1, 2, 9, 30, 0));
    private readonly TuiScreen _screen = new("1.4.1", Home);
    private readonly InstallEntry _active = InstallEntryFactory.Create("4.6.3", InstallEdition.DotNet, path: Path.Combine(Home, "4.6.3_dotnet"));
    private readonly InstallEntry _missing = InstallEntryFactory.Create("3.6.2");

    public TuiScreenTests()
    {
        _model.SetRegistry(
            new InstallRegistry { Installs = [_active, _missing], ActiveId = _active.Id },
            [new HealthCheck("3.6.2 folder", "/x", "3.6.2 folder missing"), new HealthCheck("Settings folder", "/y")],
            new HashSet<Guid> { _missing.Id });
        _model.SetReleases(Enumerable.Range(0, 40).Select(x =>
            new GodotRelease($"4.{x}", true, true, true, DateTimeOffset.UnixEpoch)));
    }

    private string Draw(int width, int height)
    {
        var canvas = _screen.Draw(_model, width, height);
        for (var y = 0; y < height; y++)
        {
            Assert.Equal(width, canvas.Runs(y).Sum(x => TuiCanvas.Measure(x.Text)));
        }

        return canvas.ToString();
    }

    [Theory]
    [InlineData(110, 30)]
    [InlineData(80, 24)]
    public void StartScreen_ShowsEveryPanelAndTheVersion(int width, int height)
    {
        _model.AddLog("Activated 4.6.3 .NET");

        var text = Draw(width, height);

        foreach (var expected in new[]
        {
            "1 Installed", "2 Available", "3 Health", "Godot 4.6.3 .NET", "● 4.6.3", "! 3.6.2", "3.6.2 folder missing",
            Path.Combine("~", "4.6.3_dotnet"), "09:30  Activated 4.6.3 .NET", "q quit"
        })
        {
            Assert.Contains(expected, text);
        }
    }

    [Fact]
    public void Version_ShowsWhenThereIsRoom() => Assert.EndsWith("godman 1.4.1", Draw(110, 30));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(29, 7)]
    [InlineData(30, 8)]
    [InlineData(50, 12)]
    [InlineData(69, 15)]
    [InlineData(70, 15)]
    [InlineData(300, 100)]
    public void AnySize_DrawsEveryPanelAndPopup(int width, int height)
    {
        foreach (var key in "123?")
        {
            _model.Handle(key);
            Draw(width, height);
        }

        _model.Handle(KeyCode.Escape);
        _model.Handle('2');
        _model.Handle(KeyCode.Enter);
        Draw(width, height);
        _model.Handle(KeyCode.Enter);
        _model.StartInstall(new InstallChoice("4.39", InstallEdition.Standard, InstallScope.User, true, true));
        _model.ReportInstall(100);
        Draw(width, height);
    }

    [Fact]
    public void SmallTerminal_ShowsOnlyTheFocusedPanel()
    {
        _model.Handle('2');
        var text = Draw(60, 12);
        Assert.Contains("2 Available", text);
        Assert.DoesNotContain("1 Installed", text);
    }

    [Fact]
    public void List_ScrollsToTheSelection_AndClicksFollow()
    {
        _model.Handle('2');
        _model.Handle(KeyCode.End);
        var text = Draw(110, 30);
        Assert.DoesNotContain("│   4.39 ", text);
        Assert.Contains("│   4.0  ", text);

        var y = Array.FindIndex(text.Split('\n'), x => x.Contains("│   4.5  "));
        Assert.Equal((Panel.Available, 34), _screen.HitTest(_model, 110, 30, 5, y));
    }

    [Fact]
    public void HitTest_KnowsPanelsBordersAndEmptyRows()
    {
        Draw(110, 30);
        Assert.Equal((Panel.Installed, 1), _screen.HitTest(_model, 110, 30, 5, 2));
        Assert.Equal((Panel.Installed, null), _screen.HitTest(_model, 110, 30, 5, 0));
        Assert.Equal((Panel.Health, null), _screen.HitTest(_model, 110, 30, 5, 26));
        Assert.Null(_screen.HitTest(_model, 110, 30, 60, 5));
    }

    // The old TUI cut the message at the edge of the list.
    [Fact]
    public void FetchError_IsShownInFull()
    {
        _model.SetReleases([]);
        _model.FailReleases("Could not reach the server because the network is down and nothing was cached");
        _model.Handle('2');

        var text = Draw(80, 24);

        foreach (var word in "Could not reach the server because the network is down and nothing was cached".Split(' '))
        {
            Assert.Contains(word, text);
        }
    }

    [Fact]
    public void RunningInstall_ShowsNameBarAndPercent()
    {
        _model.StartInstall(new InstallChoice("4.39", InstallEdition.DotNet, InstallScope.User, true, true));
        _model.ReportInstall(42);

        var line = Draw(110, 30).Split('\n').Single(x => x.Contains("Installing 4.39 .NET"));

        Assert.Contains("━", line);
        Assert.Contains("42%", line);
    }

    [Fact]
    public void EmptyStart_SaysWhatToDo()
    {
        _model.SetRegistry(new InstallRegistry(), [], new HashSet<Guid>());
        Assert.Contains("Press 2 to pick one", Draw(80, 24));
    }

    [Fact]
    public void LongPopup_ScrollsToTheEnd()
    {
        _model.Show(new MessagePopup("Error", string.Join('\n', Enumerable.Range(1, 60).Select(x => $"line {x}."))));
        Assert.Contains("↓ more", Draw(80, 24));
        for (var i = 0; i < 100; i++)
        {
            _model.Handle(KeyCode.Down);
        }

        var text = Draw(80, 24);
        Assert.Contains("line 60.", text);
        Assert.DoesNotContain("↓ more", text);
    }
}
