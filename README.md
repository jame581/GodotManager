# godman

[![CI Status](https://github.com/jame581/GodotManager/actions/workflows/ci.yml/badge.svg)](https://github.com/jame581/GodotManager/actions/workflows/ci.yml)
[![Build Status](https://github.com/jame581/GodotManager/actions/workflows/release.yml/badge.svg)](https://github.com/jame581/GodotManager/actions/workflows/release.yml)
[![Latest Release](https://img.shields.io/badge/GitHub-Release-blue?logo=github)](https://github.com/jame581/GodotManager/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://github.com/jame581/GodotManager/blob/main/LICENSE)

godman (formerly Godot Manager) is a .NET 11 console/TUI tool to install, manage, and activate Godot Engine builds (Standard and .NET) on Linux and Windows.

**Website:** [godman.janmesarc.online](https://godman.janmesarc.online/)

## Features
- Install from official URLs (auto-built) or local archives; supports Linux and Windows, Standard or .NET editions.
- Scope-aware installs: user or global (requires administrator privileges for global scope).
- Each install is extracted into its own subfolder under the install root, based on downloaded archive name (with deterministic fallback when source URL has no archive filename).
- Registry of installs with activation; sets `GODOT_HOME` and writes shims (`godot` or `godot.cmd`).
- Interactive TUI (`tui`) and CLI commands (`list`, `fetch`, `install`, `activate`, `deactivate`, `remove`, `doctor`, `clean`, `version`).
- An application-launcher entry for every install: a GNOME/XDG `.desktop` file on Linux, a Start Menu shortcut on Windows.
- Dry-run mode to preview install/activate operations without making changes.
- Cleanup command to remove installs, shims, and config.
- The TUI tells you when a new godman is out and copies the command that updates it ([details](#update-check)).
- Downloads are verified against Godot's published SHA-512 checksums, resume automatically if interrupted, and are cleaned up after install.

### Prerequisites

**Pre-built releases** are one native executable — no runtime needed. Just download and run. On Linux they need glibc 2.34 or newer (Ubuntu 22.04, Debian 12, Fedora 35, RHEL 9).

**Building from source** requires:
* [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download)
* Only for `dotnet publish`, which compiles to native code: `clang` and the zlib headers on Linux, Xcode's command line tools on macOS, or Visual Studio's "Desktop development with C++" on Windows ([details](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites)). It builds for the operating system it runs on.

### macOS: not released yet

macOS support is in the source code but in no release so far: 1.4.1 and older have no Mac
download. The macOS notes below describe the coming one, which needs macOS 14 or newer.

## Screenshots

The interactive TUI (`godman tui`) keeps your installs, the versions you can download and a health check on screen together. Details of the selected item are on the right, with a log of what happened below. The bottom line always lists the keys that work.

![godman TUI main view](Screenshots/tui-default.png)

Press `2` for the available versions and `/` to filter them. If a version is not in the list, type it in full to install it anyway.

![godman TUI with available versions filtered](Screenshots/tui-browse-version.png)

`Enter` opens the install form: Standard or .NET, for you or for everyone. On Windows, installing for everyone raises a UAC prompt. The download runs in the log while you keep browsing.

![godman TUI install form](Screenshots/tui-install-dialog.png)

`?` shows all keys.

![godman TUI key list](Screenshots/tui-help.png)

## Quickstart

### Install via WinGet (Windows)
```powershell
winget install --id JanMesarc.GodMan
```

### Install on Linux (one-liner)
```bash
curl -fsSL https://raw.githubusercontent.com/jame581/GodotManager/main/install.sh | bash
```

### Install on Linux (manual)
Download the latest `.tar.gz` from [Releases](https://github.com/jame581/GodotManager/releases/latest) and extract:
```bash
mkdir -p ~/.local/bin
tar -xzf godman-linux-x64-*.tar.gz -C ~/.local/bin
chmod +x ~/.local/bin/godman
```

> **Note:** If `~/.local/bin` is not in your PATH, add it:
> ```bash
> echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.bashrc
> source ~/.bashrc
> ```
> The one-liner installer above does this automatically.

> **`sudo godman` and PATH.** `sudo` does not use your PATH — it replaces it with
> `secure_path` from `/etc/sudoers`, which never contains `~/.local/bin`. So a godman
> installed there works fine as your own user but fails under `sudo` with
> `sudo: godman: command not found`. Global-scope commands need `sudo` on Linux, so
> either call it by path:
> ```bash
> sudo ~/.local/bin/godman install --version 4.5.1 --scope Global --activate
> ```
> or install the binary into a directory root's `secure_path` already covers. Check
> which those are with `sudo grep secure_path /etc/sudoers` — `/usr/local/bin` is on it
> for most distributions, though some ship a narrower list — then:
> ```bash
> curl -fsSL https://raw.githubusercontent.com/jame581/GodotManager/main/install.sh | sudo GODMAN_INSTALL_DIR=/usr/local/bin bash
> ```
> The RPM package installs to `/usr/bin/godman`, which is on every `secure_path`, so it
> is unaffected either way.

### Install on macOS (from the next release)
```bash
curl -fsSL https://raw.githubusercontent.com/jame581/GodotManager/main/install.sh | bash
```
It picks the build for Apple silicon or Intel and adds `~/.local/bin` to your PATH, where the
`godot` command goes as well.

> **Use the install script rather than a browser.** godman is not signed with an Apple
> developer certificate. macOS blocks such programs only when a browser downloaded them: you
> would see that Apple could not verify `godman`. If you did download it that way, run
> `xattr -d com.apple.quarantine godman` in its folder, or allow it under System Settings,
> Privacy & Security. The Godot builds that godman installs are signed by the Godot project.

### Usage example
```bash
# List installs
godman list

# Browse available versions from GitHub
godman fetch --stable --limit 10

# Preview installation (dry-run)
godman install --version 4.5.1 --edition Standard --platform windows --scope User --dry-run

# Install latest 4.5.1 Windows Standard (auto URL) to user scope and activate
godman install --version 4.5.1 --edition Standard --platform windows --scope User --activate

# Install .NET edition for Windows from auto URL, global scope (UAC prompt)
godman install --version 4.5.1 --edition DotNet --platform windows --scope Global --activate

# Install on Linux global scope (requires sudo; use the full path unless godman is
# on root's secure_path -- see the note under "Install on Linux (manual)")
sudo ~/.local/bin/godman install --version 4.5.1 --edition Standard --platform linux --scope Global --activate

# Preview activation (dry-run)
godman activate <id> --dry-run

# Run TUI
godman tui

# Doctor and cleanup
godman doctor
godman clean --yes

# Enable diagnostic warnings for troubleshooting
godman activate <id> --verbose
godman install --version 4.5.1 --edition Standard --platform linux --activate --verbose
```

## Commands
- `list` — show registered installs, active marker.
- `fetch` — browse available Godot versions from GitHub; options: `--stable`, `--filter <VERSION>`, `--limit <COUNT>`, `--no-cache`.
- `install` — download (auto URL) or use `--archive`; options: `--version`, `--edition`, `--platform`, `--scope`, `--path`, `--activate`, `--force`, `--dry-run`, `--no-shortcut` (skip creating an application-launcher entry).
- `activate <id>` — switch active install; options: `--dry-run`, `--create-desktop-shortcut` (Windows only — adds a desktop shortcut for the newly active install; no-op elsewhere).
- `deactivate` — deactivate the current active install (clears `GODOT_HOME`, removes shims).
- `remove <id> [--delete] [--dry-run]` — unregister (optionally delete files); `--dry-run` previews without changes. On Linux, removing the *active* global install without write access stops and tells you to run `godman deactivate` first (it needs no sudo), since sudo would not deactivate it for you.
- `doctor` — check registry/env/shim.
- `tui` — interactive menu for the above.
- `clean [--yes]` — remove installs, shims, launcher entries, config. Launcher entries do not follow `GODMAN_HOME`/`GODMAN_GLOBAL_ROOT`, so `clean` under a sandbox `GODMAN_HOME` still deletes godman's entries from your real application menu.
- `version` — show the godman, .NET runtime, and OS versions.
- `--version` — show the current godman version.

### Global options
All commands accept the following global options:
- `--verbose` / `-V` — enable diagnostic warnings for best-effort operations (shim cleanup, PATH updates, shortcut creation, cache I/O, etc.). By default these operations fail silently; with `--verbose` they print `warn:` messages to the console.

## Update check
When you start the TUI, godman looks for a new version of itself at most once a week, in the
background. If there is one, a small dialog offers to copy the update command, to remind you
tomorrow, or to skip that version. godman never updates itself, and the other commands never
check.

- **What is sent**: a plain download of `godman-version.txt` from the latest GitHub release,
  with no ID and nothing about you or your installs. GitHub shows its download total on the
  release, and that number is the only thing the author sees. Like any website, GitHub
  itself sees your IP address.
- **Turn it off**: set the environment variable `GODMAN_NO_UPDATE_CHECK=1`. On Windows run
  `setx GODMAN_NO_UPDATE_CHECK 1` and open a new terminal; on Linux and macOS add
  `export GODMAN_NO_UPDATE_CHECK=1` to your shell's startup file. It is also off when `CI`
  is set.
- **Offline**: nothing happens, and godman tries again the next day.
- **The command** depends on how you installed godman: `winget upgrade` for WinGet, the
  install script on Linux and macOS, and a link to the download page for anything else. Quit godman
  before you run it. A new version can take a while to reach WinGet.

## Paths
### Linux
- **Config**: `~/.config/godman/`
- **Download cache**: `~/.config/godman/downloads/`
- **User installs**: `~/.local/share/godman/installs/`
- **Global installs**: `/usr/local/lib/godman/`
- **User shim**: `~/.local/bin/godot`
- **Global shim**: `/usr/local/bin/godot`
- **User launcher entries**: `~/.local/share/applications/godman-godot-*.desktop` (one per install, plus the shared icon at `~/.local/share/icons/hicolor/scalable/apps/godman-godot.svg`)
- **Global launcher entries**: `/usr/local/share/applications/godman-godot-*.desktop` (plus the icon under `/usr/local/share/icons/hicolor/scalable/apps/godman-godot.svg`)

Global installs deliberately sit outside the shim directory. They used to live in
`/usr/local/bin/godman/`, which took the one filename the godman binary itself needs
if `sudo godman` is ever to resolve. godman migrates that directory to
`/usr/local/lib/godman/` on the first privileged run of a command that sets up its paths
(e.g. `sudo ~/.local/bin/godman list`, or `doctor`, `install`, `fetch`; `version` and
`--help` do not; under a `GODMAN_GLOBAL_ROOT` prefix it moves `<prefix>/bin/godman`
instead), rebases the recorded
install paths to match, and rewrites the global `godot` shim and the `env.sh` it sources
(root's, under a HOME-resetting sudo -- the default on Fedora, Debian and Ubuntu) that
pointed into the old directory.
Until then nothing is lost: godman still reads the machine-wide registry from its old
location, so `list`, `doctor` and the TUI keep showing your global installs, and
`clean` removes them from there too. Run `godman doctor` to check whether anything was
left behind.

### macOS
Config, installs and shims are where they are on Linux. Only the launcher entries differ:
- **User launcher entries**: `~/Applications/godman/Godot <version> (<edition>).app`
- **Global launcher entries**: `/Applications/godman/Godot <version> (<edition>).app`

Each entry is a clone of the installed Godot app, so Spotlight finds it. Finder shows the full
size for both, but on an APFS disk they share the same storage.

`sudo godman` works on root's own settings, as on Linux, although `sudo` on macOS keeps your
home folder.

### Windows
- **Config**: `%APPDATA%\godman\`
- **Download cache**: `%APPDATA%\godman\downloads\`
- **User installs**: `%APPDATA%\godman\installs\`
- **Global installs**: `C:\Program Files\godman\installs\`
- **User shim**: `%APPDATA%\godman\bin\godot.cmd`
- **Global shim**: `C:\Program Files\godman\bin\godot.cmd`
- **Launcher entries (Start Menu)**: `Programs\godman\Godot <version> (<edition>).lnk`, one per install — under the per-user Start Menu for user scope, the common Start Menu for global scope. A second install of the same version and edition in the same scope gets its short id added: `Godot <version> (<edition>) (<id>).lnk`.

## Building & Tests
```bash
# Build the project
dotnet build

# Run all tests
dotnet test -v minimal

# Run integration tests only
dotnet test --filter "FullyQualifiedName~InstallerServiceIntegrationTests"

# Run with detailed output
dotnet test -v detailed
```

**Test Coverage**:
- Unit tests for path resolution and configuration
- Integration tests for download/install flows with mocked HTTP
- Cross-platform validation (Windows/Linux/macOS)
- Isolated test environments with temporary directories
- The published binary, run from outside: see below

**Testing the published app** (`GodotManager.AppTests`, not part of the solution; use `osx-arm64` or `win-x64` elsewhere):
```bash
dotnet publish GodotManager/GodotManager.csproj -c Release -r linux-x64 -o publish
GODMAN_BIN="$PWD/publish/godman" dotnet test GodotManager.AppTests
```
This stays inside a temporary directory. Two more groups are skipped unless asked for:
`GODMAN_TEST_DOWNLOADS=1` installs real Godot builds, and `GODMAN_TEST_MACHINE=1` installs
into the real user and global locations, so use that one only on a throwaway machine. CI runs
the machine tests on every pull request, and everything weekly and before a release.

## Notes
- **Anything touching a global-scope install requires elevated privileges**, because it writes machine-wide state — the shared install root, the machine-wide registry, system environment variables, and the shared shim.
  - **Linux and macOS**: run the command with `sudo` — by full path if godman lives in `~/.local/bin`, since `sudo` will not find it there. A global `install`, `activate`, `remove` or `clean` you can't write stops before changing anything and prints the exact `sudo` command to run. What counts is whether the global locations are writable, not whether you're root, so a `GODMAN_GLOBAL_ROOT` you own needs no sudo. Switching away from or deactivating a global install proceeds without sudo, because sudo would act on root's registry rather than yours. If the global `godot` shim couldn't be removed, godman names the file.
  - **Windows**: a UAC prompt appears automatically. This covers `install`, `activate`, `deactivate`, `remove`, and `clean`, from both the CLI and the TUI — you never need to quit and relaunch from an elevated shell.
  - On Windows, `activate` needs elevation when the install you are switching *away from* is global, even if the one you are switching to is not; deactivating a global install has to clear machine-wide state either way.
- Global scope sets system-wide environment variables and shims accessible to all users.
- **A global install's shim takes precedence over a user one.** Windows searches the machine `PATH` before the user `PATH`, so a `godot` shim left behind by an earlier global activation keeps winning even after you activate a user-scope install. `activate` warns when it detects this and names the file to remove; removing it needs administrator rights, so godman reports the condition rather than silently failing to fix it.
- The `fetch` command queries GitHub API to discover available Godot versions.
- Auto-URL construction for known Godot version patterns.
- Environment variable overrides available: `GODMAN_HOME`, `GODMAN_GLOBAL_ROOT`. On Linux
  `GODMAN_GLOBAL_ROOT` is a *prefix*: the shim goes to `<prefix>/bin` and installs to
  `<prefix>/lib/godman`. Before 1.4.0 it named the shim directory itself, with installs
  in `<value>/godman`:
  - `/usr/local/bin` → set `/usr/local`, or unset it.
  - `<X>/bin` → set `<X>`; the next run that can write there moves `<X>/bin/godman`
    to `<X>/lib/godman`. For a system directory that run is under sudo, which drops
    the variable by default: use `sudo GODMAN_GLOBAL_ROOT=<X> <full path to godman> list`
    (or `sudo -E`), since a plain `sudo … list` would migrate `/usr/local` instead.
    Every `sudo` command godman prints includes the variable. A restricted sudoers
    rule without `SETENV` rejects that `VAR=value` form ("not allowed to set the
    following environment variables"); add `GODMAN_GLOBAL_ROOT` to `env_keep` instead.
  - any other value `<V>` → godman does not move `<V>/godman`; pick a prefix `<P>`, move
    it to `<P>/lib/godman` yourself and update the paths in its `installs.json` (or
    reinstall).

  While a value still looks like the old meaning (`<value>/godman` holds installs and
  `<value>/lib/godman/installs.json` does not exist), `list` and `doctor` warn, and
  global `install`, `activate` and `remove` refuse to run until it is fixed. An empty
  value counts as unset; a relative one is never migrated or created. On Windows it stands in for
  `%ProgramFiles%`, as it always has; since 1.4.1 a legacy `<prefix>\GodotManager` under it is moved to
  `<prefix>\godman` on the first run, as the one under the default `%ProgramFiles%` always was.
- **macOS downloads**: `--platform macos` takes the build for the processor godman runs on, or the universal one for Godot before 4.8. Versions before 3.3 have no automatic address; use `--url`.
- **Windows environment variables**: After activation, `GODOT_HOME` is set in the registry and current process. New terminal sessions will automatically load it; existing sessions can verify with `doctor` command.
- **Windows PATH**: The shim directory is automatically added to your PATH during activation. Restart your terminal after activation to use the `godot` command.
- **Troubleshooting**: If something seems off after install/activate, run the command again with `--verbose` (`-V`) to see diagnostic warnings for any best-effort operations that failed silently.
- **Checksum verification**: installs from auto-built URLs are checked against `SHA512-SUMS.txt` published on `godotengine/godot-builds`. A mismatch aborts the install and deletes the downloaded archive. Verification is skipped **silently** — not an error, no warning — in two cases: a custom `--url` or a local `--archive`, which have no upstream release to check against; and a release that publishes no sums file at all, which is normal for a number of Godot versions. Only when verification was genuinely attempted and could not be completed (a network failure, an HTTP error other than "not published", or an archive missing from the published list) does the install continue with a warning — and that warning names the specific reason, so `--verbose` is not needed to see it.
- **Interrupted downloads resume**: partial downloads are kept under the download cache and resumed on the next `install`. Run `godman doctor` to see how much space they use, or `godman clean` to discard them.
- **`--force` merges, it does not replace**: installing over an existing directory overwrites the files godman extracts and leaves anything else in that directory untouched. This matters when `--path` points at a directory you also use for other things. The reinstalled entry keeps its id, so an install that was active stays active (when godman can see that it was, its shim is rewritten and its desktop shortcut kept; under `sudo` it cannot, so reinstalling a *different version* over the same directory of the active global install leaves the shim on the old binary).
- **Application-launcher entries**: `install` creates one per install (skip with `--no-shortcut`), named for its version, edition, scope, and a short id so two installs never collide (on Windows the plain `Godot <version> (<edition>)` name is used until a second install of the same version and edition needs the id too). `activate` backfills the entry for installs made before 1.4.0. `remove` and `clean` delete it; `deactivate` leaves it in place, since the install itself is still there. `doctor` reports any install that's missing its entry (installs opted out with `--no-shortcut` are not reported).
- **Windows Start Menu names**: from 1.4.1 each install records the shortcut file it created, so removing one of two same-version installs no longer deletes the other's shortcut. Two installs made *before* 1.4.1 that already share one plain name keep sharing it: removing either deletes that shortcut, so re-run `godman activate <id>` on the survivor to restore it. The optional desktop shortcut (`activate --create-desktop-shortcut`) belongs to the active install and is only removed with it; a `--force` reinstall of the active install keeps it.
- The Godot logo used for Linux launcher entries is by Andrea Calabró, licensed CC BY 4.0.

## Author

* **Jan Mesarč** - *Programmer* - [Portfolio](https://janmesarc.online/)
* **Do you want support my work, my dreams?** - [Buy me a coffee](https://www.buymeacoffee.com/jame581)
* **Take a look on my other games** - [itch.io](https://jame581.itch.io/)