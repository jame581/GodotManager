using GodotManager.Domain;
using GodotManager.Services;

namespace GodotManager.Tui;

internal abstract record TuiAction;
internal sealed record InstallAction(InstallChoice Choice) : TuiAction;
internal sealed record ActivateAction(InstallEntry Entry) : TuiAction;
internal sealed record DeactivateAction : TuiAction;
internal sealed record RemoveAction(InstallEntry Entry, bool DeleteFiles) : TuiAction;
internal sealed record CancelInstallAction : TuiAction;
internal sealed record RefreshAction : TuiAction;
internal sealed record QuitAction : TuiAction;
internal sealed record CopyUpdateAction(UpdateOffer Offer) : TuiAction;
internal sealed record RemindUpdateAction : TuiAction;
internal sealed record SkipUpdateAction(UpdateOffer Offer) : TuiAction;

internal enum Panel
{
    Installed,
    Available,
    Health
}

internal sealed record LogEntry(DateTime Time, string Text, Tone Tone);

/// <param name="Listed">False for a typed version that the fetched list does not have.</param>
internal sealed record AvailableRow(GodotRelease Release, bool Listed = true);

/// <summary>
/// What the TUI shows and how keys change it. Holds no Terminal.Gui types and does no work
/// itself: a key that needs work done returns a <see cref="TuiAction"/> for TuiApp to run.
/// </summary>
internal sealed class TuiModel
{
    private sealed class ListState
    {
        public int Selected;
        public string Filter = "";
    }

    private const int LogLimit = 200;

    private readonly Dictionary<Panel, ListState> _lists =
        Enum.GetValues<Panel>().ToDictionary(x => x, _ => new ListState());
    private readonly List<LogEntry> _log = [];
    private readonly Func<DateTime> _clock;
    private InstallRegistry _registry = new();
    private IReadOnlySet<Guid> _missing = new HashSet<Guid>();
    private List<GodotRelease> _releases = [];
    private TuiPopup? _quitPopup;
    private UpdateOffer? _update;

    public TuiModel(Func<DateTime>? clock = null) => _clock = clock ?? (() => DateTime.Now);

    public Panel Focus { get; private set; } = Panel.Installed;
    public bool Filtering { get; private set; }
    public TuiPopup? Popup { get; private set; }
    public IReadOnlyList<HealthCheck> Health { get; private set; } = [];
    public IReadOnlyList<LogEntry> Log => _log;
    public InstallChoice? Installing { get; private set; }
    public double InstallPercent { get; private set; }
    public List<InstallChoice> Queue { get; } = [];
    public bool LoadingReleases { get; private set; }
    public string? ReleasesError { get; private set; }
    public int MainScroll { get; set; }

    public int InstalledCount => _registry.Installs.Count;
    public InstallEntry? Active => _registry.GetActive();
    public bool CommandBroken => Health.Any(x => x is { Name: HealthReport.Command, Problem: not null });
    public string Filter(Panel panel) => _lists[panel].Filter;
    public int Selected(Panel panel) => Math.Clamp(_lists[panel].Selected, 0, Math.Max(0, Count(panel) - 1));
    public bool IsMissing(InstallEntry entry) => _missing.Contains(entry.Id);

    public IReadOnlyList<InstallEntry> Installed =>
    [
        .. _registry.Installs
            .Where(x => Matches(TuiText.Name(x), Panel.Installed))
            .OrderByDescending(x => x.Id == _registry.ActiveId)
            .ThenBy(x => x.Version, Comparer<string>.Create(TuiText.CompareNewestFirst))
            .ThenBy(x => x.Edition)
            .ThenBy(x => x.Scope)
    ];

    public IReadOnlyList<AvailableRow> Available
    {
        get
        {
            var rows = _releases.Where(x => Matches(x.Version, Panel.Available)).Select(x => new AvailableRow(x)).ToList();
            var typed = Filter(Panel.Available);
            // Lets a version be installed when the list is stale or could not be fetched.
            if (TuiText.LooksLikeVersion(typed) && _releases.All(x => x.Version != typed))
            {
                rows.Insert(0, new AvailableRow(new GodotRelease(typed, true, true, true, default), Listed: false));
            }

            return rows;
        }
    }

    public InstallEntry? SelectedInstall => Installed.ElementAtOrDefault(Selected(Panel.Installed));
    public AvailableRow? SelectedRelease => Available.ElementAtOrDefault(Selected(Panel.Available));
    public IEnumerable<InstallEntry> InstallsOf(string version) =>
        _registry.Installs.Where(x => x.Version == version).OrderBy(x => x.Edition).ThenBy(x => x.Scope);

    public IEnumerable<InstallEntry> InstallsInSeries(string version) =>
        TuiText.Series(version) is { } series
            ? _registry.Installs.Where(x => x.Version != version && TuiText.Series(x.Version) == series)
            : [];

    public void SetRegistry(InstallRegistry registry, IReadOnlyList<HealthCheck> health, IReadOnlySet<Guid> missing)
    {
        var selected = SelectedInstall?.Id;
        _registry = registry;
        Health = health;
        _missing = missing;
        var index = Installed.ToList().FindIndex(x => x.Id == selected);
        _lists[Panel.Installed].Selected = index < 0 ? Selected(Panel.Installed) : index;
    }

    public void StartLoadingReleases()
    {
        LoadingReleases = true;
        ReleasesError = null;
    }

    public void SetReleases(IEnumerable<GodotRelease> releases)
    {
        var selected = SelectedRelease?.Release.Version;
        // Pre-releases are left out: the fetcher drops their suffix and the URL builder only
        // knows stable downloads, so installing one would fail.
        _releases =
        [
            .. releases.Where(x => x.IsStable).DistinctBy(x => x.Version)
                .OrderBy(x => x.Version, Comparer<string>.Create(TuiText.CompareNewestFirst))
        ];
        LoadingReleases = false;
        ReleasesError = null;
        var index = Available.ToList().FindIndex(x => x.Release.Version == selected);
        _lists[Panel.Available].Selected = Math.Max(0, index);
    }

    public void FailReleases(string message)
    {
        LoadingReleases = false;
        ReleasesError = message;
    }

    public void AddLog(string text, Tone tone = Tone.Text)
    {
        _log.Add(new LogEntry(_clock(), text, tone));
        if (_log.Count > LogLimit)
        {
            _log.RemoveAt(0);
        }
    }

    public void StartInstall(InstallChoice choice)
    {
        Installing = choice;
        InstallPercent = 0;
    }

    /// <summary>Unpacking reports 0 to 100 again after the download; the bar never goes back.</summary>
    public void ReportInstall(double percent) => InstallPercent = Math.Clamp(Math.Max(InstallPercent, percent), 0, 100);

    public void EndInstall()
    {
        Installing = null;
        if (Popup is not null && ReferenceEquals(Popup, _quitPopup))
        {
            Popup = null;
        }
    }

    public void Show(TuiPopup popup) => Popup = popup;

    /// <summary>Shows the update dialog now, or once an open popup or filter is done.</summary>
    public void OfferUpdate(UpdateOffer offer)
    {
        _update = offer;
        ShowWaitingUpdate();
    }

    private void ShowWaitingUpdate()
    {
        if (_update is not { } offer || Popup is not null || Filtering)
        {
            return;
        }

        _update = null;
        var later = new MenuOption('l', "Remind me later", "tomorrow", new RemindUpdateAction());
        Show(new MenuPopup("Update available", $"godman {offer.Latest} is out. You have {offer.Current}.",
        [
            new('c', offer.Command.IsLink ? "Copy download link" : "Copy update command", "", new CopyUpdateAction(offer)),
            later,
            new('s', "Skip this version", "until the next one", new SkipUpdateAction(offer))
        ], Tone.Warn, offer.Command.Text, later));
    }

    public void FocusPanel(Panel panel)
    {
        Focus = panel;
        Filtering = false;
        MainScroll = 0;
    }

    public void Select(Panel panel, int index)
    {
        _lists[panel].Selected = Math.Clamp(index, 0, Math.Max(0, Count(panel) - 1));
        MainScroll = 0;
    }

    public string? RefuseInstall(InstallChoice choice)
    {
        if (_releases.FirstOrDefault(x => x.Version == choice.Version) is { } release
            && !(choice.Edition == InstallEdition.DotNet ? release.HasDotNet : release.HasStandard))
        {
            return $"Godot {choice.Version} has no {TuiText.Edition(choice.Edition)} build.";
        }

        if (Queue.Append(Installing).Any(x => x is not null
            && (x.Version, x.Edition, x.Scope) == (choice.Version, choice.Edition, choice.Scope)))
        {
            return $"{choice.Name} is already being installed.";
        }

        return _registry.Installs.Any(x => x.Version == choice.Version && x.Edition == choice.Edition
            && x.Scope == choice.Scope && !IsMissing(x))
            ? $"{choice.Name} is already installed."
            : null;
    }

    public IReadOnlyList<KeyHint> Keys()
    {
        if (Popup is not null)
        {
            return Popup.Keys;
        }

        if (Filtering)
        {
            return [new("enter", "done"), new("esc", "clear"), new("↑↓", "move")];
        }

        var keys = new List<KeyHint>();
        switch (Focus)
        {
            case Panel.Installed when SelectedInstall is { } entry:
                var active = entry.Id == _registry.ActiveId;
                if (!active || CommandBroken)
                {
                    keys.Add(new("enter", active ? "repair" : "activate"));
                }

                if (active)
                {
                    keys.Add(new("d", "deactivate"));
                }

                keys.Add(new("r", "remove"));
                break;
            case Panel.Available when SelectedRelease is not null:
                keys.Add(new("enter", "install"));
                break;
            case Panel.Health:
                keys.Add(new("↑↓", "scroll"));
                break;
        }

        if (Installing is not null)
        {
            keys.Add(new("x", "cancel install"));
        }

        if (Focus != Panel.Health)
        {
            keys.Add(new("/", "filter"));
        }

        keys.Add(new("R", "refresh"));
        keys.Add(new("?", "keys"));
        keys.Add(new("q", "quit"));
        return keys;
    }

    public TuiAction? Handle(TuiKey key)
    {
        var action = HandleKey(key);
        if (action is null)
        {
            ShowWaitingUpdate();
        }

        return action;
    }

    private TuiAction? HandleKey(TuiKey key)
    {
        if (key.Code == KeyCode.Quit)
        {
            return Popup is not null && ReferenceEquals(Popup, _quitPopup) ? new QuitAction() : Quit();
        }

        if (Popup is { } popup)
        {
            var result = popup.Handle(key);
            if (result.Close)
            {
                Popup = null;
            }

            return result.Action;
        }

        if (Filtering)
        {
            HandleFilter(key);
            return null;
        }

        return HandleMain(key);
    }

    private TuiAction? HandleMain(TuiKey key)
    {
        switch (key.Code)
        {
            case KeyCode.Tab or KeyCode.Right:
                FocusPanel((Panel)(((int)Focus + 1) % 3));
                return null;
            case KeyCode.BackTab or KeyCode.Left:
                FocusPanel((Panel)(((int)Focus + 2) % 3));
                return null;
            case KeyCode.F1 or KeyCode.F2:
                FocusPanel(Panel.Available);
                return null;
            case KeyCode.F3:
                FocusPanel(Panel.Health);
                return null;
            case KeyCode.Escape:
                SetFilter("");
                return null;
            case KeyCode.Enter:
                return Focus switch
                {
                    Panel.Installed => Activate(),
                    Panel.Available => OpenInstall(),
                    _ => null
                };
            case KeyCode.Char:
                break;
            default:
                Move(key);
                return null;
        }

        switch (key.Char)
        {
            case >= '1' and <= '3':
                FocusPanel((Panel)(key.Char - '1'));
                return null;
            case 'j' or 'k' or 'g' or 'G':
                Move(key);
                return null;
            case 'a' when Focus == Panel.Installed:
                return Activate();
            case 'i' when Focus == Panel.Available:
                return OpenInstall();
            case 'd' when Focus == Panel.Installed:
                return Deactivate();
            case 'r' when Focus == Panel.Installed:
                OpenRemove();
                return null;
            case 'x' when Installing is not null:
                return new CancelInstallAction();
            case '/' when Focus != Panel.Health:
                Filtering = true;
                return null;
            case 'R':
                return new RefreshAction();
            case '?':
                Show(new MessagePopup("Keys", HelpText));
                return null;
            case 'q':
                return Quit();
            default:
                return null;
        }
    }

    private void HandleFilter(TuiKey key)
    {
        switch (key.Code)
        {
            case KeyCode.Enter or KeyCode.Tab:
                Filtering = false;
                break;
            case KeyCode.Escape:
                SetFilter("");
                Filtering = false;
                break;
            case KeyCode.Backspace:
                SetFilter(Filter(Focus) is { Length: > 0 } text ? text[..^1] : "");
                break;
            case KeyCode.Char when !char.IsControl(key.Char):
                SetFilter(Filter(Focus) + key.Char);
                break;
            case KeyCode.Up or KeyCode.Down or KeyCode.PageUp or KeyCode.PageDown:
                Move(key);
                break;
        }
    }

    private void Move(TuiKey key)
    {
        const int page = 10;
        var step = key switch
        {
            { IsDown: true } => 1,
            { IsUp: true } => -1,
            { Code: KeyCode.PageDown } => page,
            { Code: KeyCode.PageUp } => -page,
            { Code: KeyCode.Home } => -10_000,
            { Code: KeyCode.End } => 10_000,
            _ when key.Is('g') => -10_000,
            _ when key.Is('G') => 10_000,
            _ => 0
        };

        if (Focus == Panel.Health)
        {
            // The drawing code clamps this to the report's height.
            MainScroll = Math.Max(0, MainScroll + step);
        }
        else
        {
            Select(Focus, Selected(Focus) + step);
        }
    }

    private TuiAction? Activate()
    {
        if (SelectedInstall is not { } entry || Busy())
        {
            return null;
        }

        if (entry.Id == _registry.ActiveId && !CommandBroken)
        {
            AddLog($"{TuiText.Name(entry)} is already active", Tone.Dim);
            return null;
        }

        return new ActivateAction(entry);
    }

    private TuiAction? Deactivate()
    {
        if (Busy())
        {
            return null;
        }

        if (Active is null)
        {
            AddLog("No version is active", Tone.Dim);
            return null;
        }

        return new DeactivateAction();
    }

    private void OpenRemove()
    {
        if (SelectedInstall is not { } entry || Busy())
        {
            return;
        }

        Show(new MenuPopup($"Remove {TuiText.Name(entry)}?", entry.Path,
        [
            new('r', "Remove from godman", "keeps the files", new RemoveAction(entry, false)),
            new('d', "Remove and delete", "deletes the files", new RemoveAction(entry, true)),
            new('c', "Cancel", "", null)
        ], Tone.Bad));
    }

    /// <summary>
    /// The installer reads the registry before the download and writes it back at the end, so
    /// a change made in between would be lost.
    /// </summary>
    private bool Busy()
    {
        if (Installing is null)
        {
            return false;
        }

        AddLog($"Wait until {Installing.Name} is installed, or press x to cancel it", Tone.Warn);
        return true;
    }

    private TuiAction? OpenInstall()
    {
        if (SelectedRelease is { } row)
        {
            Show(new InstallPopup(row.Release, Active?.Edition ?? InstallEdition.Standard, RefuseInstall));
        }

        return null;
    }

    private TuiAction? Quit()
    {
        if (Installing is null)
        {
            return new QuitAction();
        }

        _quitPopup = new MenuPopup("Quit godman?", $"{Installing.Name} is still being installed.",
        [
            new('w', "Keep waiting", "", null),
            new('q', "Cancel it and quit", "the download can resume later", new QuitAction())
        ], Tone.Warn);
        Show(_quitPopup);
        return null;
    }

    private void SetFilter(string text)
    {
        if (Focus != Panel.Health)
        {
            _lists[Focus].Filter = text;
            _lists[Focus].Selected = 0;
        }
    }

    private bool Matches(string text, Panel panel) =>
        text.Contains(Filter(panel).Trim(), StringComparison.OrdinalIgnoreCase);

    private int Count(Panel panel) => panel switch
    {
        Panel.Installed => Installed.Count,
        Panel.Available => Available.Count,
        _ => 1
    };

    private const string HelpText = """
        1 2 3         go to a panel
        tab ← →       next or previous panel
        ↑ ↓ or j k    move
        g G           first or last
        /             filter, esc clears it
        R             fetch the version list again

        Installed
        enter or a    activate
        d             deactivate
        r             remove

        Available
        enter or i    install
        Not in the list? Type the full version in the filter.

        x             cancel the running install
        q             quit

        godman looks for a new version of itself once a week.
        To turn that off, set GODMAN_NO_UPDATE_CHECK=1.
        """;
}
