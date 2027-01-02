using GodotManager.Commands;
using GodotManager.Config;
using GodotManager.Domain;
using GodotManager.Services;
using GodotManager.Tui.Views;
using Spectre.Console;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace GodotManager.Tui;

/// <summary>
/// Connects <see cref="TuiModel"/> to the terminal and to the services. Work runs off the UI
/// thread and reports back through <see cref="Ui"/>; only the UI thread touches the model.
/// </summary>
internal sealed class TuiApp
{
    private readonly RegistryService _registry;
    private readonly InstallerService _installer;
    private readonly EnvironmentService _environment;
    private readonly AppPaths _paths;
    private readonly GodotDownloadUrlBuilder _urlBuilder;
    private readonly GodotVersionFetcher _fetcher;
    private readonly UpdateChecker _updates;
    private readonly TuiModel _model = new();

    // One registry change at a time: each loads the file, changes it and saves it.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<Task> _work = [];
    private CancellationTokenSource? _installCancellation;
    private IApplication? _app;
    private ScreenView? _view;
    private volatile bool _closing;
    private string? _updateCommand;

    public TuiApp(
        RegistryService registry,
        InstallerService installer,
        EnvironmentService environment,
        AppPaths paths,
        GodotDownloadUrlBuilder urlBuilder,
        GodotVersionFetcher fetcher,
        UpdateChecker updates)
    {
        _registry = registry;
        _installer = installer;
        _environment = environment;
        _paths = paths;
        _urlBuilder = urlBuilder;
        _fetcher = fetcher;
        _updates = updates;
    }

    public int Run()
    {
        var app = Application.Create();
        app.Init();
        _app = app;

        var screen = new TuiScreen(
            VersionCommand.GodmanVersion, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var window = new Window { BorderStyle = LineStyle.None };
        _view = new ScreenView(
            (width, height) => screen.Draw(_model, width, height),
            (x, y, flags) => HandleMouse(screen, x, y, flags));
        window.Add(_view);

        // Application level, and always handled: Terminal.Gui would otherwise quit on Esc.
        app.Keyboard.KeyDown += (_, key) =>
        {
            key.Handled = true;
            if (ToTuiKey(key) is { } input)
            {
                Handle(input);
            }
        };

        try
        {
            Show(ReadState());
        }
        catch (Exception ex)
        {
            ShowError("Could not read the list of installs", ex);
        }

        FetchReleases(skipCache: false);
        CheckForUpdate();

        app.Run(window);

        _closing = true;
        _installCancellation?.Cancel();
        // A cancelled install still cleans up its staging directory.
        Task.WhenAll(_work).ContinueWith(_ => { }).Wait(TimeSpan.FromSeconds(5));
        window.Dispose();
        ((IDisposable)app).Dispose();
        if (_updateCommand is not null)
        {
            // Also here because not every Linux desktop has a clipboard tool.
            AnsiConsole.WriteLine("To update godman:");
            // Past the console's word wrap: a line break inside the command would break it when pasted.
            AnsiConsole.Profile.Out.Writer.WriteLine(_updateCommand);
        }

        return 0;
    }

    private static TuiKey? ToTuiKey(Key key)
    {
        if (key == Key.Q.WithCtrl || key == Key.C.WithCtrl) return KeyCode.Quit;
        if (key == Key.CursorUp) return KeyCode.Up;
        if (key == Key.CursorDown) return KeyCode.Down;
        if (key == Key.CursorLeft) return KeyCode.Left;
        if (key == Key.CursorRight) return KeyCode.Right;
        if (key == Key.PageUp) return KeyCode.PageUp;
        if (key == Key.PageDown) return KeyCode.PageDown;
        if (key == Key.Home) return KeyCode.Home;
        if (key == Key.End) return KeyCode.End;
        if (key == Key.Enter) return KeyCode.Enter;
        if (key == Key.Esc) return KeyCode.Escape;
        if (key == Key.Tab) return KeyCode.Tab;
        if (key == Key.Tab.WithShift) return KeyCode.BackTab;
        if (key == Key.Backspace) return KeyCode.Backspace;
        if (key == Key.F1) return KeyCode.F1;
        if (key == Key.F2) return KeyCode.F2;
        if (key == Key.F3) return KeyCode.F3;
        if (key.IsCtrl || key.IsAlt) return null;

        var rune = key.AsRune;
        return rune.IsBmp && rune.Value >= ' ' ? (char)rune.Value : null;
    }

    private void HandleMouse(TuiScreen screen, int x, int y, MouseFlags flags)
    {
        if (flags.HasFlag(MouseFlags.WheeledDown) || flags.HasFlag(MouseFlags.WheeledUp))
        {
            Handle(flags.HasFlag(MouseFlags.WheeledDown) ? KeyCode.Down : KeyCode.Up);
        }
        else if (flags.HasFlag(MouseFlags.LeftButtonClicked) && _model.Popup is null && _view is not null
            && screen.HitTest(_model, _view.Viewport.Width, _view.Viewport.Height, x, y) is { } hit)
        {
            _model.FocusPanel(hit.Panel);
            if (hit.Row is { } row)
            {
                _model.Select(hit.Panel, row);
            }

            _view.SetNeedsDraw();
        }
    }

    private void Handle(TuiKey key)
    {
        switch (_model.Handle(key))
        {
            case QuitAction:
                _app!.RequestStop();
                break;
            case InstallAction install:
                Install(install.Choice);
                break;
            case CancelInstallAction:
                _installCancellation?.Cancel();
                break;
            case ActivateAction activate:
                Work("Activation failed", () => ActivateAsync(activate.Entry));
                break;
            case DeactivateAction:
                Work("Deactivation failed", DeactivateAsync);
                break;
            case RemoveAction remove:
                Work("Remove failed", () => RemoveAsync(remove.Entry, remove.DeleteFiles));
                break;
            case RefreshAction:
                Work("Could not read the list of installs", () => Task.CompletedTask);
                FetchReleases(skipCache: true);
                break;
            case CopyUpdateAction copy:
                CopyUpdate(copy.Offer.Command);
                break;
            case RemindUpdateAction:
                _updates.RemindTomorrow();
                break;
            case SkipUpdateAction skip:
                _updates.Skip(skip.Offer);
                break;
        }

        _view?.SetNeedsDraw();
    }

    private void Ui(Action action)
    {
        if (_closing)
        {
            return;
        }

        try
        {
            _app!.Invoke(() =>
            {
                action();
                _view?.SetNeedsDraw();
            });
        }
        catch (Exception) when (_closing)
        {
            // The app went away between the check and the call.
        }
    }

    private void Run(Func<Task> work)
    {
        _work.RemoveAll(x => x.IsCompleted);
        _work.Add(Task.Run(work));
    }

    /// <summary>Runs one change to the installs and shows the result, whether it worked or not.</summary>
    private void Work(string failure, Func<Task> work) => Run(async () =>
    {
        await _gate.WaitAsync();
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            Ui(() => ShowError(failure, ex));
        }
        finally
        {
            Reload();
            _gate.Release();
        }
    });

    private (InstallRegistry Registry, IReadOnlyList<HealthCheck> Health, HashSet<Guid> Missing) ReadState()
    {
        var registry = _registry.LoadAsync().GetAwaiter().GetResult();
        return (registry, HealthReport.Build(registry, _paths, GodmanCopies.GetWarning()),
            registry.Installs.Where(x => !Directory.Exists(x.Path)).Select(x => x.Id).ToHashSet());
    }

    private void Show((InstallRegistry Registry, IReadOnlyList<HealthCheck> Health, HashSet<Guid> Missing) state) =>
        _model.SetRegistry(state.Registry, state.Health, state.Missing);

    private void Reload()
    {
        try
        {
            var state = ReadState();
            Ui(() => Show(state));
        }
        catch (Exception ex)
        {
            Ui(() => ShowError("Could not read the list of installs", ex));
        }
    }

    private void ShowError(string what, Exception ex) => ShowProblem(what, TuiErrorPresentation.BuildErrorBody(what, ex));

    private void ShowProblem(string log, string body)
    {
        _model.AddLog(log, Tone.Bad);
        _model.Show(new MessagePopup("Error", body, Tone.Bad));
    }

    private void Fail(string what, ElevatedOperationResult result) =>
        Ui(() => ShowProblem(what, $"{what}: {result.Error}" + (result.Hint is null ? "" : $"\n{result.Hint}")));

    /// <param name="warning">Worth a popup: it says why `godot` may still run something else.</param>
    private void Done(string text, string? warning = null) => Ui(() =>
    {
        _model.AddLog(text);
        if (warning is not null)
        {
            _model.Show(new MessagePopup("Done, but check this", warning, Tone.Warn));
        }
    });

    private void FetchReleases(bool skipCache)
    {
        if (_model.LoadingReleases)
        {
            return;
        }

        _model.StartLoadingReleases();
        // Not through the gate: fetching does not touch the registry and must not hold up an action.
        _ = Task.Run(async () =>
        {
            try
            {
                var releases = await _fetcher.FetchReleasesAsync(skipCache);
                Ui(() =>
                {
                    _model.SetReleases(releases);
                    if (skipCache)
                    {
                        _model.AddLog("Fetched the version list");
                    }
                });
            }
            catch (Exception ex)
            {
                Ui(() =>
                {
                    _model.FailReleases(ex.Message);
                    _model.AddLog("Could not fetch the version list", Tone.Bad);
                });
            }
        });
    }

    /// <summary>Not in <see cref="_work"/>: quitting must not wait for the network.</summary>
    private void CheckForUpdate() => _ = Task.Run(async () =>
    {
        if (await _updates.CheckAsync() is { } offer)
        {
            Ui(() => _model.OfferUpdate(offer));
        }
    });

    private void CopyUpdate(UpdateCommand command)
    {
        // Until godman is updated the dialog comes back, but not on the next start.
        _updates.RemindTomorrow();
        _updateCommand = command.Text;
        var what = command.IsLink ? "download link" : "update command";
        _model.AddLog(CopyToClipboard(command.Text)
            ? $"Copied the {what}. Quit godman, then {(command.IsLink ? "open" : "run")} it"
            : $"No clipboard found. Quit godman to see the {what}");
    }

    private bool CopyToClipboard(string text) => OperatingSystem.IsLinux()
        ? LinuxClipboard.TryCopy(text)
        : _app?.Clipboard?.TrySetClipboardData(text) ?? false;

    private async Task ActivateAsync(InstallEntry selected)
    {
        var registry = await _registry.LoadAsync();
        // A removal may have been queued ahead of this.
        if (registry.Installs.FirstOrDefault(x => x.Id == selected.Id) is not { } entry)
        {
            return;
        }

        var previous = registry.GetActive();

        // Linux has no elevated hand-off: stop before anything is written when the target
        // is global and not writable, exactly as ActivateCommand does. Switching away from
        // an active global install proceeds; the shadow warning below reports its shim.
        if (LinuxElevation.Check(_paths, entry.Scope, LinuxElevation.TuiArguments) is { } denied)
        {
            throw denied;
        }

        // Activating a global install -- or switching away from one -- writes machine-wide
        // state, which throws from a process that is not elevated.
        if (ElevatedActivator.IsRequired(entry.Scope, previous?.Scope))
        {
            var elevated = await ElevatedActivator.RunAsync(entry.Id, createDesktopShortcut: false);
            if (!elevated.Succeeded)
            {
                Fail("Activation failed", elevated);
                return;
            }

            // The elevated child performed the activation and saved the registry.
            Done($"Activated {TuiText.Name(entry)}");
            return;
        }

        if (previous is not null && previous.Id != entry.Id)
        {
            await _environment.RemoveActiveAsync(previous);
        }

        await _environment.ApplyActiveAsync(entry);
        registry.MarkActive(entry.Id);
        await _registry.SaveAsync(registry);

        // A leftover machine-wide shim outranks this activation on PATH, so `godot` would keep
        // launching the previous install with nothing on screen explaining why.
        Done($"Activated {TuiText.Name(entry)}", ShimShadowing.GetWarning(_paths, entry.Scope));
    }

    private async Task DeactivateAsync()
    {
        var registry = await _registry.LoadAsync();
        if (registry.GetActive() is not { } active)
        {
            Done("No version is active");
            return;
        }

        // Clearing GODOT_HOME for a global entry is a machine-scope write, as above.
        if (ElevatedDeactivator.IsRequired(active.Scope))
        {
            var elevated = await ElevatedDeactivator.RunAsync(active.Id);
            if (!elevated.Succeeded)
            {
                Fail("Deactivation failed", elevated);
                return;
            }

            Done($"Deactivated {TuiText.Name(active)}");
            return;
        }

        await _environment.RemoveActiveAsync(active);
        registry.ClearActive();
        await _registry.SaveAsync(registry);

        // Same report as DeactivateCommand: on Linux an unprivileged deactivation of a
        // global install proceeds but cannot delete the global shim.
        Done($"Deactivated {TuiText.Name(active)}", ShimShadowing.GetDeactivateWarning(_paths, active.Scope));
    }

    private async Task RemoveAsync(InstallEntry selected, bool deleteFiles)
    {
        var registry = await _registry.LoadAsync();
        if (registry.Installs.FirstOrDefault(x => x.Id == selected.Id) is not { } entry)
        {
            return;
        }

        var active = registry.ActiveId == entry.Id;

        // Linux: before the files are deleted, exactly as RemoveCommand does.
        if (LinuxElevation.CheckRemove(_paths, entry.Scope, active, LinuxElevation.TuiArguments) is { } denied)
        {
            throw denied;
        }

        // A global removal writes the machine-wide registry and deletes files under
        // %ProgramFiles%, so the whole operation is elevated.
        if (ElevatedRemover.IsRequired(entry.Scope))
        {
            var elevated = await ElevatedRemover.RunAsync(entry.Id, deleteFiles);
            if (!elevated.Succeeded)
            {
                Fail("Remove failed", elevated);
                return;
            }

            Done($"Removed {TuiText.Name(entry)}", elevated.Warning is null ? null
                : TuiErrorPresentation.BuildRemovedBody(entry.Version, entry.Edition, entry.Path, elevated.Warning));
            return;
        }

        if (active)
        {
            await _environment.RemoveActiveAsync(entry);
            registry.ClearActive();
        }

        string? deleteFailure = null;
        if (deleteFiles && Directory.Exists(entry.Path))
        {
            try
            {
                Directory.Delete(entry.Path, recursive: true);
            }
            catch (Exception ex)
            {
                // Best-effort, exactly as RemoveCommand treats it. Letting this throw would
                // abort before SaveAsync, whose failure is the one that carries a hint.
                deleteFailure = ex.Message;
            }
        }

        registry.Installs.RemoveAll(x => x.Id == entry.Id);
        await _registry.SaveAsync(registry);

        // After the save: if the registry write fails, the entry stays registered and its
        // launcher entry must stay with it.
        _environment.Launcher.Delete(entry);

        Done($"Removed {TuiText.Name(entry)}", deleteFailure is null ? null
            : TuiErrorPresentation.BuildRemovedBody(entry.Version, entry.Edition, entry.Path, deleteFailure));
    }

    private void Install(InstallChoice choice)
    {
        if (_model.Installing is not null)
        {
            _model.Queue.Add(choice);
            _model.AddLog($"{choice.Name} waits for the running install", Tone.Dim);
            return;
        }

        _model.StartInstall(choice);
        var cancellation = new CancellationTokenSource();
        _installCancellation = cancellation;
        Run(async () =>
        {
            await _gate.WaitAsync();
            try
            {
                await InstallAsync(choice, cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // Not a failure. The partial download stays in the cache so a retry resumes it.
                Ui(() => _model.AddLog($"Cancelled {choice.Name}", Tone.Dim));
            }
            catch (Exception ex)
            {
                Ui(() => ShowError($"Installing {choice.Name} failed", ex));
            }
            finally
            {
                Reload();
                _gate.Release();
                Ui(() =>
                {
                    _model.EndInstall();
                    _installCancellation = null;
                    cancellation.Dispose();
                    if (_model.Queue.Count > 0)
                    {
                        var next = _model.Queue[0];
                        _model.Queue.RemoveAt(0);
                        Install(next);
                    }
                });
            }
        });
    }

    private async Task InstallAsync(InstallChoice choice, CancellationToken cancellationToken)
    {
        var platform = OperatingSystem.IsWindows() ? InstallPlatform.Windows : InstallPlatform.Linux;
        if (!_urlBuilder.TryBuildUri(choice.Version, choice.Edition, platform, out var uri, out var error))
        {
            throw new InvalidOperationException($"Could not build the download address: {error}");
        }

        var request = new InstallRequest(
            choice.Version, choice.Edition, platform, choice.Scope,
            uri, null, null,
            Activate: choice.Activate, Force: false,
            Checksums: new ChecksumSource(choice.Version),
            CreateLauncherEntry: choice.LauncherEntry);

        // Same Linux pre-check as InstallCommand, before anything is downloaded. Only the
        // target scope counts: switching away from an active global install is not stopped,
        // the shadow warning below reports it.
        if (LinuxElevation.Check(_paths, choice.Scope, LinuxElevation.TuiArguments) is { } denied)
        {
            throw denied;
        }

        // Same plan InstallCommand asks for: a user install over an active global one installs
        // unactivated here and hands the activation to the elevated child.
        var activation = await _installer.PlanActivationAsync(request, cancellationToken);
        var status = ChecksumStatus.NotApplicable;
        string? reason = null;
        var shown = -1;
        var result = await _installer.InstallWithElevationAsync(
            activation.Request,
            percent =>
            {
                // Called for every block of the download; redraw only when the number changes.
                if ((int)percent != shown)
                {
                    shown = (int)percent;
                    Ui(() => _model.ReportInstall(percent));
                }
            },
            cancellationToken,
            onVerified: (s, r) => (status, reason) = (s, r));
        var separate = await _installer.CompleteActivationAsync(activation, result);

        // NotApplicable is not an error: many releases publish no checksums. Only an attempt
        // that was made and did not succeed is worth telling the user about.
        var unverified = status == ChecksumStatus.Unverified;
        var message = InstallProgressPresentation.BuildCompletionMessage(choice.Version, choice.Edition, unverified, reason);
        var (title, body, failed) = InstallProgressPresentation.BuildCompletionDialog(message, separate);

        // Not after the elevated split: that child could remove the global shim itself.
        var shadow = activation.ActivatedInProcess ? ShimShadowing.GetWarning(_paths, choice.Scope) : null;
        Ui(() =>
        {
            _model.AddLog($"Installed {choice.Name}"
                + (status == ChecksumStatus.Verified ? ", checksum verified" : "")
                + (failed ? ", but not activated" : choice.Activate ? " and activated it" : ""), failed ? Tone.Warn : Tone.Text);
            if (failed || unverified || shadow is not null)
            {
                _model.Show(new MessagePopup(failed ? title : "Done, but check this",
                    shadow is null ? body : $"{body}\n\n{shadow}", failed ? Tone.Bad : Tone.Warn));
            }
        });
    }
}
