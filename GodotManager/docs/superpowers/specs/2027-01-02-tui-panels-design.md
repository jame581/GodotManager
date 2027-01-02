# TUI panels

Replaces the two-panel layout of `phase4-tui-rework.md`.

## Why

Running 1.4.1 showed these problems:

- Enter in the install dialog closed it without installing.
- `?` and `q` did nothing while the installs list had the focus, which is how the TUI starts.
- A failed version fetch was cut off at the edge of the panel.
- At 80x24 the commit hash pushed the version off the bar.
- A missing install folder showed only in the Doctor dialog.

## Layout

Installed, Available and Health stay on screen on the left. The right side shows details of
the focused panel and, below them, a log with the running download. The bottom row lists the
keys that work right now.

- From 100 columns the left side is 34 wide, from 70 it is 28, and below 70 it is all there is.
- Below 15 rows only the focused panel of the left side shows.
- Text and backgrounds use the terminal's own colours, so light themes work.

## Behaviour

- Results go to the log. Popups are for questions, errors, and warnings that need an action,
  such as a checksum that could not be checked or a global `godot` that runs instead.
- One install runs at a time and the rest wait. `x` cancels the running one.
- Activate, deactivate and remove are refused during an install. The installer reads the
  registry before the download and saves it at the end, so a change in between would be lost.
- Typing a full version in the Available filter offers it even when the list does not have it
  or could not be fetched.
- Enter on the active install repairs it when the `godot` command is missing or broken.
- Previews are not listed. The fetcher drops their suffix and the URL builder only knows
  stable downloads, so installing one would fail.

## Structure

Only `TuiApp` and `Views/ScreenView` use Terminal.Gui, because its module initializer throws
under the xunit host. Everything else is plain C# and is tested:

| Type | Job |
|---|---|
| `TuiModel` | State, and what each key does. Returns a `TuiAction` when work is needed. |
| `TuiPopup` | Messages, menus and the install form |
| `TuiScreen` | Draws the model on a `TuiCanvas`, and maps clicks back to rows |
| `HealthReport` | The short version of `doctor` |
| `TuiApp` | Runs the actions, with the same elevation rules as the CLI |

The update notice is a `MenuPopup`. Rules for the check itself are in CLAUDE.md.
