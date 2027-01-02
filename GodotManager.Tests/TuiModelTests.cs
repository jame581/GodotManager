using GodotManager.Domain;
using GodotManager.Services;
using GodotManager.Tests.Helpers;
using GodotManager.Tui;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace GodotManager.Tests;

public class TuiModelTests
{
    private readonly TuiModel _model = new(() => new DateTime(2027, 1, 2, 9, 30, 0));
    private readonly InstallEntry _old = InstallEntryFactory.Create("4.5.2");
    private readonly InstallEntry _active = InstallEntryFactory.Create("4.6.3", InstallEdition.DotNet);
    private readonly InstallEntry _missing = InstallEntryFactory.Create("3.6.2");

    public TuiModelTests()
    {
        SetRegistry(_old, _active, _missing);
        _model.SetReleases(
        [
            Release("4.5.2"), Release("4.10"), Release("4.6.3"), Release("3.6.2"),
            Release("4.7", stable: false), Release("3.5", dotnet: false)
        ]);
    }

    private static GodotRelease Release(string version, bool stable = true, bool dotnet = true) =>
        new(version, stable, true, dotnet, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

    private void SetRegistry(params InstallEntry[] installs) => SetRegistry([], installs);

    private void SetRegistry(HealthCheck[] health, params InstallEntry[] installs) =>
        _model.SetRegistry(new InstallRegistry { Installs = [.. installs], ActiveId = _active.Id },
            health, new HashSet<Guid> { _missing.Id });

    private TuiAction? Type(params TuiKey[] keys)
    {
        TuiAction? last = null;
        foreach (var key in keys)
        {
            last = _model.Handle(key);
        }

        return last;
    }

    private TuiAction? Type(string text) => Type([.. text.Select(x => (TuiKey)x)]);

    [Fact]
    public void Installed_ListsActiveFirst_ThenNewest() =>
        Assert.Equal([_active, _old, _missing], _model.Installed);

    [Fact]
    public void Available_IsNewestFirst_AndLeavesOutPreviews() =>
        Assert.Equal(["4.10", "4.6.3", "4.5.2", "3.6.2", "3.5"], _model.Available.Select(x => x.Release.Version));

    // Both did nothing in the old TUI until the focus had left the installs list.
    [Fact]
    public void QuestionMarkAndQ_WorkOnTheStartScreen()
    {
        Type("?");
        Assert.IsType<MessagePopup>(_model.Popup);
        Type(KeyCode.Escape);
        Assert.Null(_model.Popup);
        Assert.IsType<QuitAction>(Type("q"));
    }

    // In the old dialog Cancel was the default button, so Enter closed it.
    [Fact]
    public void Enter_InTheInstallPopup_Installs()
    {
        Type("2");
        Type(KeyCode.Enter);

        var action = Assert.IsType<InstallAction>(Type(KeyCode.Enter));

        Assert.Equal(new InstallChoice("4.10", InstallEdition.DotNet, InstallScope.User, true, true), action.Choice);
        Assert.Null(_model.Popup);
    }

    [Fact]
    public void InstallPopup_ChangesEveryField()
    {
        Type("2");
        Type(KeyCode.Enter, ' ', KeyCode.Down, ' ', KeyCode.Down, KeyCode.Right, 'j', KeyCode.Left);

        var action = Assert.IsType<InstallAction>(Type(KeyCode.Enter));

        Assert.Equal(new InstallChoice("4.10", InstallEdition.Standard, InstallScope.Global, false, false), action.Choice);
    }

    [Fact]
    public void InstallPopup_StartsOnTheEditionThatIsNotInstalled_AndRefusesTheOther()
    {
        Type("2");
        Type(KeyCode.Down, KeyCode.Enter);
        Assert.Equal(InstallEdition.Standard, Assert.IsType<InstallPopup>(_model.Popup).Choice.Edition);

        Assert.Null(Type(' ', KeyCode.Enter));
        Assert.NotNull(_model.Popup);
    }

    [Fact]
    public void RefuseInstall_CoversMissingBuilds_RunningAndExistingInstalls()
    {
        InstallChoice Choice(string version, InstallEdition edition = InstallEdition.Standard) =>
            new(version, edition, InstallScope.User, true, true);

        _model.StartInstall(Choice("4.10"));
        _model.Queue.Add(Choice("3.5"));

        Assert.Contains("no .NET build", _model.RefuseInstall(Choice("3.5", InstallEdition.DotNet)));
        Assert.Contains("already being installed", _model.RefuseInstall(Choice("4.10")));
        Assert.Contains("already being installed", _model.RefuseInstall(Choice("3.5")));
        Assert.Contains("already installed", _model.RefuseInstall(Choice("4.5.2")));
        // Installing again is the way to put a deleted folder back.
        Assert.Null(_model.RefuseInstall(Choice("3.6.2")));
        Assert.Null(_model.RefuseInstall(Choice("4.5.2") with { Scope = InstallScope.Global }));
    }

    [Fact]
    public void Filter_TakesEveryCharacter_IncludingShortcuts()
    {
        Type("2");

        Assert.Null(Type("/3.5qR?"));

        Assert.Equal("3.5qR?", _model.Filter(Panel.Available));
        Assert.Equal(Panel.Available, _model.Focus);
        Assert.Empty(_model.Available);

        Type(KeyCode.Backspace, KeyCode.Backspace, KeyCode.Backspace, KeyCode.Enter);
        Assert.False(_model.Filtering);
        Assert.Equal("3.5", Assert.Single(_model.Available).Release.Version);

        Type(KeyCode.Escape);
        Assert.Equal(5, _model.Available.Count);
    }

    [Fact]
    public void Filter_OffersATypedVersion_ThatTheListDoesNotHave()
    {
        _model.SetReleases([]);
        _model.FailReleases("offline");
        Type("2/4.6.9");

        Assert.False(Assert.Single(_model.Available).Listed);
        Type(KeyCode.Enter, KeyCode.Enter);

        Assert.Equal("4.6.9", Assert.IsType<InstallAction>(Type(KeyCode.Enter)).Choice.Version);
    }

    [Fact]
    public void Filter_OfOnePanel_LeavesTheOtherAlone()
    {
        Type("/4.5");
        Assert.Equal([_old], _model.Installed);
        Assert.Equal(5, _model.Available.Count);
    }

    [Theory]
    [InlineData('a')]
    [InlineData('\r')]
    public void Activate_ReturnsTheSelectedInstall(char key)
    {
        Type("j");
        var action = key == 'a' ? Type("a") : Type(KeyCode.Enter);
        Assert.Equal(_old, Assert.IsType<ActivateAction>(action).Entry);
    }

    [Fact]
    public void Activate_OnTheActiveInstall_OnlyRepairsABrokenCommand()
    {
        Assert.Null(Type(KeyCode.Enter));
        Assert.DoesNotContain(_model.Keys(), x => x.Key == "enter");

        SetRegistry([new HealthCheck(HealthReport.Command, "", "godot command missing")], _old, _active);

        Assert.Contains(new KeyHint("enter", "repair"), _model.Keys());
        Assert.Equal(_active, Assert.IsType<ActivateAction>(Type(KeyCode.Enter)).Entry);
    }

    [Theory]
    [InlineData("r", false)]
    [InlineData("d", true)]
    public void Remove_AsksFirst_AndKeepsOrDeletesTheFiles(string answer, bool deleteFiles)
    {
        Assert.Null(Type("jr"));
        Assert.Equal(new RemoveAction(_old, deleteFiles), Type(answer));
        Assert.Null(_model.Popup);
    }

    [Fact]
    public void Remove_EscapeAndCancel_DoNothing()
    {
        Type("r");
        Assert.Null(Type(KeyCode.Escape));
        Assert.Null(Type("rc"));
        Assert.Null(_model.Popup);
    }

    // The installer saves the registry it read before the download.
    [Theory]
    [InlineData("ja")]
    [InlineData("d")]
    [InlineData("r")]
    public void Changes_WaitForARunningInstall(string keys)
    {
        _model.StartInstall(new InstallChoice("4.10", InstallEdition.Standard, InstallScope.User, true, true));

        Assert.Null(Type(keys));

        Assert.Null(_model.Popup);
        Assert.Contains("Wait until 4.10 Standard", Assert.Single(_model.Log).Text);
    }

    [Fact]
    public void Quit_DuringAnInstall_AsksFirst()
    {
        _model.StartInstall(new InstallChoice("4.10", InstallEdition.Standard, InstallScope.User, true, true));

        Assert.Null(Type("q"));
        Assert.Null(Type(KeyCode.Enter));
        Assert.Null(Type("q"));
        Assert.IsType<QuitAction>(Type("q"));
    }

    [Fact]
    public void Quit_Question_GoesAwayWhenTheInstallEnds_ButOtherPopupsStay()
    {
        var choice = new InstallChoice("4.10", InstallEdition.Standard, InstallScope.User, true, true);
        _model.StartInstall(choice);
        Type("q");
        _model.EndInstall();
        Assert.Null(_model.Popup);

        _model.StartInstall(choice);
        Type("?");
        _model.EndInstall();
        Assert.NotNull(_model.Popup);
    }

    [Fact]
    public void CtrlQ_QuitsFromAnyPopupOrFilter()
    {
        Type("/4");
        Assert.IsType<QuitAction>(Type(KeyCode.Quit));
        Type(KeyCode.Escape, '?');
        Assert.IsType<QuitAction>(Type(KeyCode.Quit));
    }

    [Fact]
    public void Progress_DoesNotGoBack_WhenUnpackingStarts()
    {
        _model.StartInstall(new InstallChoice("4.10", InstallEdition.Standard, InstallScope.User, true, true));
        _model.ReportInstall(80);
        _model.ReportInstall(5);
        Assert.Equal(80, _model.InstallPercent);
    }

    [Fact]
    public void Selection_FollowsTheInstall_WhenTheListChanges()
    {
        Type("j");
        SetRegistry(InstallEntryFactory.Create("4.6.1"), _old, _active);
        Assert.Equal(_old, _model.SelectedInstall);
    }

    [Fact]
    public void Selection_StaysInRange_WhenInstallsDisappear()
    {
        Type("G");
        SetRegistry(_active);
        Assert.Equal(_active, _model.SelectedInstall);
        SetRegistry();
        Assert.Null(_model.SelectedInstall);
        Assert.Null(Type("ar"));
    }

    [Fact]
    public void Panels_CanBeReachedByNumberTabAndArrows()
    {
        Type("3");
        Assert.Equal(Panel.Health, _model.Focus);
        Type(KeyCode.Tab);
        Assert.Equal(Panel.Installed, _model.Focus);
        Type(KeyCode.Left, KeyCode.BackTab);
        Assert.Equal(Panel.Available, _model.Focus);
    }

    private static readonly UpdateOffer Update = new("1.4.1", "1.5.0", new UpdateCommand("winget upgrade"));

    [Theory]
    [InlineData('c', typeof(CopyUpdateAction))]
    [InlineData('l', typeof(RemindUpdateAction))]
    [InlineData('s', typeof(SkipUpdateAction))]
    [InlineData('\r', typeof(CopyUpdateAction))]
    [InlineData('\x1b', typeof(RemindUpdateAction))]
    public void UpdateDialog_ReturnsTheAnswer_AndCloses(char key, Type expected)
    {
        _model.OfferUpdate(Update);

        var action = Type(key switch { '\r' => KeyCode.Enter, '\x1b' => KeyCode.Escape, _ => key });

        Assert.IsType(expected, action);
        Assert.Null(_model.Popup);
    }

    [Fact]
    public void UpdateDialog_WaitsForAnOpenPopupOrFilter()
    {
        Type("?");
        _model.OfferUpdate(Update);
        Assert.Equal("Keys", _model.Popup!.Title);
        Type(KeyCode.Escape);
        Assert.Equal("Update available", _model.Popup!.Title);

        Type("s/4");
        _model.OfferUpdate(Update);
        Type(".5");
        Assert.Null(_model.Popup);
        Type(KeyCode.Enter);
        Assert.Equal("Update available", _model.Popup!.Title);
    }
}
