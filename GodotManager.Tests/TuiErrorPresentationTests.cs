using GodotManager.Domain;
using GodotManager.Infrastructure;
using GodotManager.Tui;
using System;
using Xunit;

namespace GodotManager.Tests;

/// <summary>
/// Covers TuiApp's activate/deactivate/remove error-dialog formatting via the
/// standalone TuiErrorPresentation type (GodotManager/Tui/TuiErrorPresentation.cs)
/// rather than TuiApp itself -- see InstallProgressPresentationTests for why: touching a type
/// that carries Terminal.Gui field types trips a module initializer that throws
/// under the xunit test host in this environment.
/// </summary>
public class TuiErrorPresentationTests
{
    [Fact]
    public void BuildErrorBody_WithGodmanExceptionHint_AppendsTheHintOnItsOwnLine()
    {
        // RegistryService.SaveAsync's global-write failure is a GodmanException
        // whose whole actionable remedy ("re-run with sudo") lives in Hint. If
        // this dropped the hint, a TUI user activating/removing a global-scope
        // install without elevation would see a bare access-denied message with
        // no indication of what to do about it.
        var ex = new GodmanException("Failed to update the machine-wide registry", "Re-run with sudo.");

        var body = TuiErrorPresentation.BuildErrorBody("Activation failed", ex);

        Assert.Equal("Activation failed: Failed to update the machine-wide registry\nRe-run with sudo.", body);
    }

    [Fact]
    public void BuildErrorBody_WithThePlaceholderElevationHint_NamesTheTuiCommand()
    {
        // A late global-registry failure carries GodmanException.ElevationHint, whose
        // arguments are the "<same arguments>" placeholder; the CLI rewrites it with its own
        // arguments (WithArguments), so the TUI must too -- with `tui`, the command it runs as.
        if (OperatingSystem.IsWindows()) return;
        using var fixture = new GodotManager.Tests.Helpers.GodmanTestFixture();
        var ex = new GodmanException("Failed to update the machine-wide registry", GodmanException.ElevationHint);

        var body = TuiErrorPresentation.BuildErrorBody("Remove failed", ex);

        Assert.DoesNotContain("<same arguments>", body);
        Assert.EndsWith(" tui", body);
        Assert.StartsWith("Remove failed: Failed to update the machine-wide registry\n", body);
    }

    [Fact]
    public void BuildErrorBody_WithGodmanExceptionWithoutHint_OmitsTheSecondLine()
    {
        var ex = new GodmanException("something went wrong");

        var body = TuiErrorPresentation.BuildErrorBody("Remove failed", ex);

        Assert.Equal("Remove failed: something went wrong", body);
        Assert.DoesNotContain('\n', body);
    }

    [Fact]
    public void BuildErrorBody_WithPlainException_UsesOnlyItsMessage()
    {
        var ex = new InvalidOperationException("no active install");

        var body = TuiErrorPresentation.BuildErrorBody("Deactivation failed", ex);

        Assert.Equal("Deactivation failed: no active install", body);
    }

    [Fact]
    public void BuildRemovedBody_WhenFilesWereDeleted_ReportsOnlyTheRemoval()
    {
        var body = TuiErrorPresentation.BuildRemovedBody(
            "4.3", InstallEdition.Standard, @"C:\Program Files\godman\installs\x", deleteFailure: null);

        Assert.Equal("Removed 4.3 (Standard)", body);
        Assert.DoesNotContain('\n', body);
    }

    [Fact]
    public void BuildRemovedBody_WhenTheFilesCouldNotBeDeleted_SaysSoAndNamesThePath()
    {
        // TuiApp.RemoveSelectedAsync deletes the install directory before writing
        // the registry. Letting that delete throw -- the bug this pins -- aborts the
        // removal before RegistryService.SaveAsync runs, and SaveAsync is the call
        // that raises the GodmanException carrying the actionable "re-run elevated"
        // hint for a global-scope entry. The user is left with a bare access-denied
        // message, an install that is still registered, and no stated next step.
        // Downgrading the delete to a reported warning is what lets that hint through.
        var body = TuiErrorPresentation.BuildRemovedBody(
            "4.3",
            InstallEdition.Standard,
            @"C:\Program Files\godman\installs\Godot_v4.3-stable_win64",
            deleteFailure: "Access to the path 'Godot_v4.3-stable_win64.exe' is denied.");

        Assert.StartsWith("Removed 4.3 (Standard)", body);
        Assert.Contains(@"C:\Program Files\godman\installs\Godot_v4.3-stable_win64", body);
        Assert.Contains("could not be deleted", body);
        Assert.Contains("Access to the path", body);
    }
}
