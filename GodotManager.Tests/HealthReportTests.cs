using GodotManager.Domain;
using GodotManager.Tests.Helpers;
using GodotManager.Tui;
using System.IO;
using System.Linq;
using Xunit;

namespace GodotManager.Tests;

public class HealthReportTests
{
    [Fact]
    public void FreshMachine_HasNoProblems()
    {
        using var fixture = new GodmanTestFixture();
        Assert.DoesNotContain(HealthReport.Build(new InstallRegistry(), fixture.Paths), x => x.Problem is not null);
    }

    [Fact]
    public void SecondCopyOfGodman_IsAProblem()
    {
        using var fixture = new GodmanTestFixture();
        var check = HealthReport.Build(new InstallRegistry(), fixture.Paths, "two copies").Single(x => x.Problem is not null);
        Assert.Equal(("two copies", "more than one godman"), (check.Detail, check.Problem));
    }

    [Fact]
    public void MissingFolder_AndNothingActive_AreProblems()
    {
        using var fixture = new GodmanTestFixture();
        var entry = InstallEntryFactory.Create("4.5.1", path: Path.Combine(fixture.TempRoot, "gone"));

        var problems = HealthReport.Build(new InstallRegistry { Installs = [entry] }, fixture.Paths)
            .Select(x => x.Problem).OfType<string>();

        Assert.Equal(["4.5.1 folder missing", "nothing is active"], problems);
    }

    [Fact]
    public void GodotCommand_IsReported_WhenMissingAndWhenItsTargetIsGone()
    {
        using var fixture = new GodmanTestFixture();
        var entry = InstallEntryFactory.Create(path: fixture.TempRoot);
        var registry = new InstallRegistry { Installs = [entry], ActiveId = entry.Id };
        string? Problem() => HealthReport.Build(registry, fixture.Paths).Single(x => x.Name == HealthReport.Command).Problem;

        Assert.Equal("godot command missing", Problem());

        var target = Path.Combine(fixture.TempRoot, "godot-binary");
        var directory = Directory.CreateDirectory(fixture.Paths.GetShimDirectory(InstallScope.User)).FullName;
        if (System.OperatingSystem.IsWindows())
        {
            File.WriteAllText(Path.Combine(directory, "godot.cmd"), $"@echo off\r\n\"{target}\" %*\r\n");
        }
        else
        {
            File.WriteAllText(Path.Combine(directory, "godot"), $"#!/usr/bin/env bash\nexec \"{target}\" \"$@\"\n");
        }

        Assert.Equal("godot command broken", Problem());
        File.WriteAllText(target, "");
        Assert.Null(Problem());
    }
}
