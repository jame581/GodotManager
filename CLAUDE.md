# GodotManager (godman)

.NET 11 console + TUI tool to install/manage Godot Engine builds on Linux, Windows and macOS. CLI is `godman`.
End-user docs live in README.md — this file is for navigating the codebase.

## Build & Test

```bash
dotnet build
dotnet test -v minimal
dotnet test --filter "FullyQualifiedName~InstallerServiceIntegrationTests"
dotnet test --filter "FullyQualifiedName~GodotManager.Tests.E2E"
```

`GodotManager.AppTests` tests the published binary from outside: real PATH, launcher entries,
admin rights and the TUI in a terminal. It is not in the solution and needs `GODMAN_BIN` (see
README, "Testing the published app"). Never set `GODMAN_TEST_MACHINE=1` on a developer's
machine: those tests install globally and run `clean`. They belong to the `app-tests` and
`release` workflows, which share `.github/actions/publish-app` and `test-app`. A new platform
needs a `Platform` subclass and a matrix row. The TUI test knows nothing about the layout;
keep it that way.

## Native build

`dotnet publish` compiles with Native AOT (settings and reasons are in the csproj); `dotnet run`
and the unit tests do not, so a green suite says nothing about what only breaks in the shipped
binary. GodotManager.AppTests does.

- JSON types go in `Infrastructure/GodmanJson.cs`. The reflection serializer is off in the app.
- No `ComImport`, `dynamic` or runtime code generation.
- `TrimMode=partial` keeps commands and settings, which Spectre.Console.Cli finds by reflection.
  The publish warnings from Spectre.Console.Cli itself are expected; any other one is not.
- Cultures do not exist (`InvariantGlobalization`): `new CultureInfo("cs")` throws.

## Elevation / re-entry pattern

Global-scope `install`, `activate`, `clean`, `remove`, and `deactivate` need admin
rights. Instead of failing, the user-scope command re-launches itself elevated and
dispatches to a hidden mirror command: `install-elevated`, `activate-elevated`,
`clean-elevated`, `remove-elevated`, `deactivate-elevated` (registered with
`.IsHidden()` in Program.cs, implemented in `Commands/Elevated*Command.cs`).

On Windows this triggers UAC via `WindowsElevationHelper`; on Linux the user must
already be running under `sudo`. When adding a new command that touches global paths,
follow the same split.

Two rules learned the hard way, both from bugs that shipped past a green suite:

- **Decide elevation before the first machine-wide write, not after it fails.** The
  predicate lives in `Services/Elevated{Activator,Remover,Deactivator}.cs` as
  `TouchesMachineState` (pure, unit-tested) wrapped by `IsRequired` (adds the OS and
  elevation probe). Note that `activate` needs elevation when the install being
  *deactivated* is global, not just the one being activated.
  `install` and `clean` have no service predicate — they decide inline
  (`InstallCommand`, `CleanCommand.HasGlobalCleanupTargets`).
  Linux has no elevated hand-off, so `Services/LinuxElevation.cs` stops before the first
  write and prints the exact `sudo` command — pure `MustStop` fed by `Check`/`CheckClean`,
  called by the CLI commands and TUI handlers alike. Its rule is narrower than Windows':
  only a global *target* (install/activate/remove of a global entry, or `clean` with
  godman's global files present) stops. Switching away from or deactivating an active
  global install proceeds and `ShimShadowing` reports the global shim it could not delete,
  because the UAC child keeps the user's profile but sudo resets HOME — the printed
  `sudo godman activate <user-id>` would run against root's registry. The probe tests
  actual *writability* (root, shim dir, and the registry file when it exists), not the
  uid: the suite and a user-owned `GODMAN_GLOBAL_ROOT` do global work unprivileged.
- **Both front-ends must go through the same predicate.** Every TUI handler in
  `Tui/TuiApp.cs` has a CLI counterpart in `Commands/`; four separate bugs came from a
  TUI handler reimplementing one and dropping its elevation or error handling. The
  launchers return an `ElevatedOperationResult` rather than printing, because the TUI
  calls them while Terminal.Gui owns the screen.

## macOS

Shares Linux's code paths and layout (`!OperatingSystem.IsWindows()`), including everything
named `Linux*`. What differs:

- **sudo keeps HOME there.** `AppPaths.UserHome` returns root's home under sudo, so the rules
  above hold. Never read `SpecialFolder.UserProfile` directly.
- **Godot is an app.** `GodotExecutableLocator` looks inside `Godot*.app`. Apps are unpacked
  with `ditto`, and `--force` replaces them whole: a changed or leftover file breaks the
  signature.
- **A launcher entry is a clone of the app** (`LauncherService.CloneApp`), not a link, because
  Spotlight ignores links. Its name is chosen and recorded like a Start Menu one.
- **godman has no Apple signature** (ad-hoc on Apple silicon, none on Intel), which is enough for `install.sh`. A browser download is
  blocked by Gatekeeper; fixing that needs a paid Apple developer account.
- Assume nobody can try it by hand: `GodotManager.AppTests` on the macOS runners is the check.

## TUI structure

Only `Tui/TuiApp.cs` and `Tui/Views/ScreenView.cs` may reference Terminal.Gui: its module
initializer throws under the xunit host, so anything that touches it cannot be tested. Keys
and state live in `TuiModel`, popups in `TuiPopups`, drawing in `TuiScreen` on a `TuiCanvas`.
`InstallerService` reads the registry before the download and saves it afterwards, so the
model refuses activate, deactivate and remove while an install runs.

## Update check

`UpdateChecker` fetches `godman-version.txt`, an asset of the latest release written by
`release.yml`. The asset's download total is Jan's only usage number, so nothing automated may
fetch it: it is off when `CI` or `GODMAN_NO_UPDATE_CHECK` is set, and `GodotManager.AppTests`
sets the latter. Only the TUI checks. It must stay silent on failure and carry no identifier;
README "Update check" promises both, so change them together. `UpdateCommand` picks the command
from where the binary runs; a new package format needs a case there.

## Path resolution & test isolation

`AppPaths` reads `GODMAN_HOME` and `GODMAN_GLOBAL_ROOT` (with legacy
`GODOT_MANAGER_HOME` / `GODOT_MANAGER_GLOBAL_ROOT` aliases) before falling back to
platform defaults. Tests rely on this — never hardcode paths.

`GODMAN_GLOBAL_ROOT` is a **prefix** on both platforms: Linux resolves the shim to
`<prefix>/bin` and installs to `<prefix>/lib/godman` (defaults `/usr/local`), Windows
to `<prefix>\godman\bin` and `<prefix>\godman\installs` (defaults `%ProgramFiles%`).
One variable has to redirect both directories or `GodmanTestFixture` loses isolation.

Launcher paths deliberately ignore `GODMAN_HOME`/`GODMAN_GLOBAL_ROOT` — an entry is only
useful where the desktop looks — and are redirected only by the internal
`GODMAN_LAUNCHER_ROOT`, which `GodmanTestFixture` sets. So `clean` under a sandbox
`GODMAN_HOME` deletes the real app-menu entries; its confirmation prompt says so.

Global installs used to live at `/usr/local/bin/godman`, inside the shim directory.
That name is the one the godman binary itself needs for `sudo godman` to resolve —
sudo's `secure_path` never includes `~/.local/bin` — so the root moved out to
`/usr/local/lib/godman`. Two consequences worth knowing before touching paths again:

- **A directory move orphans registry entries.** `InstallEntry.Path` is absolute, so
  moving a root silently invalidates every entry pointing into it. `AppPaths.
  GetInstallRootRelocations()` publishes the old→new map and
  `RegistryService.RebaseRelocatedInstallPaths` applies it on load — in memory only,
  because a read command must never write (an unprivileged `list` cannot touch the
  global file). It is derived and idempotent, so it is recomputed every load rather
  than persisted; the global write compares content against the on-disk entries
  rebased the same way, so a path-only fix never triggers it. Any future root move
  must add itself to that map.
- **The global registry moves with the root.** It lives inside the global install
  root on Linux, so it needs the same privileged move. `RegistryService.
  ResolveGlobalRegistryFileForRead` falls back to `AppPaths.
  GetLegacyGlobalRegistryFiles()` when the current file is absent — reads only; writes
  always target the current path. Without that fallback an unprivileged `list` on a
  not-yet-migrated machine shows zero global installs, which reads as data loss.
- **The migration ordering is the whole decision.** `TryMigrateDirectory` no-ops once
  the destination exists, so on a machine carrying two old roots whichever is planned
  first wins. That order lives in the pure, unit-tested `AppPaths.PlanLinuxMigrations`
  rather than inline in the constructor, for the same reason `TouchesMachineState` does.
- **An empty destination blocks a move for good.** So the global moves run under any
  `GODMAN_GLOBAL_ROOT` (they only move `<prefix>/bin/godman` within that prefix — see
  `AppPaths.MigrationGates`), and `EnsureDirectories` never creates a global directory
  inside a destination whose source still exists. A value that still carries the 1.3.0
  meaning (the shim directory) is caught by `AppPaths.UsesPre140GlobalRootMeaning`: global
  directories are then not created at all, `list`/`doctor` print
  `LegacyGlobalRootOverrideWarning`, and `LinuxElevation.Check` stops every global target
  with it (one global write would create a registry and end the detection for good). An
  empty value counts as unset
  (`AppPaths.ResolveOverride`); a relative prefix is never migrated or created, since it
  resolves against the working directory.
- **Empty and relative overrides.** Both `GODMAN_HOME` and `GODMAN_GLOBAL_ROOT` (and
  their legacy aliases) go through `AppPaths.ResolveOverride`, so an empty value is
  unset. A relative value still resolves as given, but `AppPaths` creates nothing under
  it (`_homeRooted` / `_globalPrefixRooted`), migrates nothing, and leaves it out of
  `_migrationMoves`, so doctor offers no move for it. Resolving via `Path.GetFullPath`
  was rejected: it would still create directories in whatever cwd godman ran from
  (root-owned under `sudo -E`).
- **`_migrationMoves` must equal what the constructor runs.** Doctor reads it through
  `GetMigrationDestination` and builds its remedy from it; a move planned there but never
  run (user roots under any `GODMAN_HOME`) made doctor promise a migration that never came.
  The suite always sets `GODMAN_HOME`, so the no-override user remedies are not reachable
  end to end.
- `ElevatedCommandLine.Render` adds a rooted `GODMAN_GLOBAL_ROOT` as `sudo NAME=value`
  to every printed elevated command, because sudo's env_reset drops it.

- **Run the suite as a non-root user before trusting it.** The elevation E2E tests are
  guarded by `Environment.IsPrivilegedProcess` (root reads through `chmod 000`, so a
  permission-based test cannot fail as designed) and simply `return` under root. In a
  root-only container they all pass without running; create a user and run `dotnet test` as it.
- **`install --force` over an entry in place keeps its `Id`.** `ActiveId` lives in the
  per-user registry and a global install runs under sudo (HOME reset), so the process doing
  the install never sees it and cannot move it; a fresh `Id` leaves the user's pointer
  dangling. Only an entry of the *same scope* is inherited.
- **One plan for what the constructor runs and what doctor reads.** Windows uses
  `AppPaths.PlanWindowsMigrations`, Linux `PlanLinuxMigrations`; `_migrationMoves` is that
  plan, never a separate list.
- **A Windows Start Menu (or macOS Applications) name is chosen once and recorded** (`InstallEntry.LauncherFileName`),
  not recomputed from sibling installs: recomputing would rename the second install's
  shortcut when the first is removed. Null means the plain name.

Use `GodmanTestFixture` (saves/restores env vars, creates a temp `TempRoot`, builds
wired-up `AppPaths`/`RegistryService`/`EnvironmentService`) for any test that hits
the filesystem. For end-to-end CLI tests use `CliTestHarness.Create(fixture, httpClient)`
with a mocked `HttpClient` from `Helpers/MockHttpHandlers.cs` (`MockJsonHttpHandler`,
`MockRangeHttpHandler`, …) — it mirrors Program.cs's DI but with
the fixture's services. See `GodotManager.Tests/Helpers/`.

## Conventions

- Launcher entries (`.desktop` / Start Menu `.lnk` / macOS `.app`) are owned by `LauncherService`,
  reached through `EnvironmentService.Launcher` so CLI, elevated mirrors and TUI share
  one path. Remove deletes them only after the registry save succeeds, and install
  creates them only after it — including under `install --activate`, whose in-install
  activation passes `ensureLauncherEntry: false` to `ApplyActiveAsync`. Standalone
  `activate` rewrites the entry every time.
- Best-effort operations (shim cleanup, PATH writes, cache I/O) swallow failures by
  default and only emit `warn:` via `DiagnosticContext` when `--verbose`/`-V` is set
  (intercepted by `VerboseInterceptor`). Preserve that pattern; don't promote
  warnings to exceptions.
- All user-facing output goes through Spectre.Console (`AnsiConsole.*`) — not
  `Console.WriteLine`.

## Commits & branches

These override any tool default, including branch names or trailers a session suggests.

- Commit message: one line, at most 50 characters. No description, no trailers.
- Author and committer: `Jan Mesarč`, with the email of the existing commits on `main`.
  Check `git config user.name` before the first commit in a new clone or cloud session.
- Branches: `feature/<topic>` or `bugfix/<topic>`, nothing else. Never `claude/`.
- No AI traces in commits, branch names, PR titles or PR text: no `Co-Authored-By`, no
  "Generated with", no session links. Settings files such as this one may mention AI.
- Merge PRs with **rebase** (`gh pr merge --rebase`): merge and squash commits get a
  GitHub-written message that breaks the one-line rule.
- `.githooks/commit-msg` checks the message (enable with
  `git config core.hooksPath .githooks`); the `commit-rules` CI job checks it again on PRs,
  along with the author and the branch name.

## Release & packaging

- Version is set in `GodotManager/GodotManager.csproj` (`<Version>`/`<AssemblyVersion>`).
- WinGet publishing: automated from `.github/workflows/release.yml` (`publish-winget` job); no manifests are checked into this repo.
- RPM spec: `packaging/rpm/godman.spec`.
- Linux and macOS one-liner installer: `install.sh`.
- Release pipeline: `.github/workflows/release.yml`.
