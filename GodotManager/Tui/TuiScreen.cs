using GodotManager.Domain;

namespace GodotManager.Tui;

internal readonly record struct TuiLayout(Box Installed, Box Available, Box Health, Box Main, Box Log, int KeysRow)
{
    private const int HealthHeight = 4;
    private const int LogHeight = 6;

    public static TuiLayout For(int width, int height, int installs, Panel focus)
    {
        var body = Math.Max(0, height - 1);
        // Too narrow for two columns: the left side takes the whole width.
        var left = width < 70 ? width : width < 100 ? 28 : 34;

        Box installed = default, available = default, health = default;
        if (body < HealthHeight + 10)
        {
            // Too low for three panels: only the focused one shows.
            var whole = new Box(0, 0, left, body);
            (installed, available, health) = focus switch
            {
                Panel.Installed => (whole, default(Box), default(Box)),
                Panel.Available => (default, whole, default),
                _ => (default, default, whole)
            };
        }
        else
        {
            var lists = body - HealthHeight;
            var top = Math.Clamp(installs + 2, 4, Math.Max(4, lists / 2));
            installed = new Box(0, 0, left, top);
            available = new Box(0, top, left, lists - top);
            health = new Box(0, lists, left, HealthHeight);
        }

        var right = width - left;
        if (right == 0)
        {
            return new TuiLayout(installed, available, health, default, default, body);
        }

        var log = body < LogHeight + 8 ? 0 : LogHeight;
        return new TuiLayout(installed, available, health,
            new Box(left, 0, right, body - log), new Box(left, body - log, right, log), body);
    }

    public Box For(Panel panel) => panel switch
    {
        Panel.Installed => Installed,
        Panel.Available => Available,
        _ => Health
    };
}

/// <summary>Draws a <see cref="TuiModel"/>.</summary>
internal sealed class TuiScreen(string version, string home)
{
    private readonly Dictionary<Panel, int> _scroll = new() { [Panel.Installed] = 0, [Panel.Available] = 0 };

    public TuiCanvas Draw(TuiModel model, int width, int height)
    {
        var canvas = new TuiCanvas(width, height);
        if (width < 30 || height < 8)
        {
            canvas.Put(0, 0, "Make the terminal larger");
            return canvas;
        }

        var layout = TuiLayout.For(width, height, model.InstalledCount, model.Focus);
        DrawInstalled(canvas, layout.Installed, model);
        DrawAvailable(canvas, layout.Available, model);
        DrawHealth(canvas, layout.Health, model);
        DrawMain(canvas, layout.Main, model);
        DrawLog(canvas, layout.Log, model);
        if (model.Popup is { } popup)
        {
            DrawPopup(canvas, popup);
        }

        DrawKeys(canvas, layout.KeysRow, model);
        return canvas;
    }

    /// <summary>The panel under a click, and the row in it when the click hit one.</summary>
    public (Panel Panel, int? Row)? HitTest(TuiModel model, int width, int height, int x, int y)
    {
        var layout = TuiLayout.For(width, height, model.InstalledCount, model.Focus);
        foreach (var panel in Enum.GetValues<Panel>())
        {
            var box = layout.For(panel);
            if (!box.Contains(x, y))
            {
                continue;
            }

            var count = panel switch
            {
                Panel.Installed => model.Installed.Count,
                Panel.Available => model.Available.Count,
                _ => 0
            };
            var row = y - box.Y - 1 + _scroll.GetValueOrDefault(panel);
            return (panel, y > box.Y && y < box.Bottom - 1 && row < count ? row : null);
        }

        return null;
    }

    private void DrawInstalled(TuiCanvas canvas, Box box, TuiModel model)
    {
        var rows = model.Installed;
        Frame(canvas, box, model, Panel.Installed, "1 Installed", $"{rows.Count}");
        if (rows.Count == 0)
        {
            canvas.Put(box.X + 2, box.Y + 1, model.InstalledCount == 0 ? "Nothing yet" : "No match",
                new TextStyle(Tone.Dim), box.Width - 4);
        }

        DrawRows(canvas, box, model, Panel.Installed, rows, (entry, y) =>
        {
            var active = entry.Id == model.Active?.Id;
            var missing = model.IsMissing(entry);
            if (active || missing)
            {
                canvas.Put(box.X + 2, y, missing ? "!" : "●", new TextStyle(missing ? Tone.Bad : Tone.Good, true));
            }

            var x = canvas.Put(box.X + 4, y, entry.Version.PadRight(7), new TextStyle(Tone.Text, active), box.Width - 6);
            canvas.Put(x, y, TuiText.Edition(entry.Edition), new TextStyle(active ? Tone.Text : Tone.Dim), box.Right - 2 - x);
            var (status, tone) = missing ? ("missing", Tone.Bad)
                : active ? ("active", Tone.Good)
                : entry.Scope == InstallScope.Global ? ("everyone", Tone.Dim)
                : ("", Tone.Dim);
            if (box.Width >= 32)
            {
                canvas.Put(box.Right - 2 - status.Length, y, status, new TextStyle(tone));
            }
        });
    }

    private void DrawAvailable(TuiCanvas canvas, Box box, TuiModel model)
    {
        var rows = model.Available;
        Frame(canvas, box, model, Panel.Available, "2 Available", model.LoadingReleases ? "loading" : rows.Count > 0 ? "stable" : "");
        if (rows.Count == 0)
        {
            var (text, tone) = model.LoadingReleases ? ("Loading versions", Tone.Dim)
                : model.ReleasesError is not null ? ("Could not fetch versions", Tone.Bad)
                : ("No match", Tone.Dim);
            canvas.Put(box.X + 2, box.Y + 1, text, new TextStyle(tone), box.Width - 4);
        }

        DrawRows(canvas, box, model, Panel.Available, rows, (row, y) =>
        {
            var x = canvas.Put(box.X + 4, y, row.Release.Version.PadRight(7), default, box.Width - 6);
            var note = model.InstallsOf(row.Release.Version).Any() ? "installed" : row.Listed ? "" : "not in the list";
            canvas.Put(x, y, note, new TextStyle(Tone.Dim), box.Right - 2 - x);
        });
    }

    private static void DrawHealth(TuiCanvas canvas, Box box, TuiModel model)
    {
        if (box.IsEmpty)
        {
            return;
        }

        var problems = model.Health.Where(x => x.Problem is not null).ToList();
        var passed = model.Health.Count - problems.Count;
        var count = problems.Count switch { 0 => "ok", 1 => "1 problem", var n => $"{n} problems" };
        canvas.Frame(box, "3 Health", count, model.Focus == Panel.Health ? Tone.Accent : Tone.Line);

        var lines = problems.Select(x => ("!", Tone.Bad, x.Problem!, Tone.Text))
            .Append(("✓", Tone.Good, problems.Count == 0 ? $"All {passed} checks passed" : $"{passed} other checks passed", Tone.Dim));
        var y = box.Y + 1;
        foreach (var (mark, markTone, text, tone) in lines.Take(box.InnerHeight))
        {
            canvas.Put(box.X + 2, y, mark, new TextStyle(markTone, true));
            canvas.Put(box.X + 4, y++, text, new TextStyle(tone), box.Width - 6);
        }
    }

    private void DrawMain(TuiCanvas canvas, Box box, TuiModel model)
    {
        if (box.IsEmpty)
        {
            return;
        }

        var width = box.Width - 6;
        var (title, lines) = model.Focus switch
        {
            Panel.Installed => InstallDetails(model, width),
            Panel.Available => ReleaseDetails(model, width),
            _ => HealthDetails(model, width)
        };

        var room = box.InnerHeight - 1;
        var hidden = Math.Max(0, lines.Count - room);
        model.MainScroll = Math.Min(model.MainScroll, hidden);
        canvas.Frame(box, title, model.MainScroll < hidden ? "↓ more" : "");
        for (var i = 0; i < Math.Min(room, lines.Count - model.MainScroll); i++)
        {
            canvas.Put(box.X + 3, box.Y + 2 + i, lines[i + model.MainScroll], width);
        }
    }

    private (string, List<IReadOnlyList<Span>>) InstallDetails(TuiModel model, int width)
    {
        if (model.SelectedInstall is not { } entry)
        {
            return ("Welcome to godman", model.InstalledCount > 0 ? [] :
            [
                [new Span("No Godot version is installed yet.")],
                [],
                [new Span("Press "), new Span("2", Tone.Accent, true), new Span(" to pick one from the list.")]
            ]);
        }

        var active = entry.Id == model.Active?.Id;
        var missing = model.IsMissing(entry);
        var (status, tone) = missing ? ("Folder is missing", Tone.Bad) : active ? ("Active", Tone.Good) : ("Ready", Tone.Text);
        List<IReadOnlyList<Span>> lines =
        [
            Row("Status", status, tone, active || missing),
            Row("Installed for", TuiText.Scope(entry.Scope)),
            Row("Added", entry.AddedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")),
            Row("Checksum", entry.ChecksumVerified ? "Verified" : "Not verified"),
            Row("App menu", entry.LauncherEntry == false ? "No" : "Yes"),
            [],
            [new Span("Folder", Tone.Dim)],
            .. TuiCanvas.Wrap(TuiText.ShortenHome(entry.Path, home), width).Select(x => (IReadOnlyList<Span>)[new Span(x)])
        ];
        if (missing)
        {
            lines.Add([]);
            lines.AddRange(Text("Remove it, or install this version again to put the files back.", width));
        }
        else if (active)
        {
            lines.Add([]);
            lines.AddRange(model.CommandBroken
                ? Text("The godot command does not work. Press enter to write it again. If that does not help, remove this version and install it again.", width, Tone.Bad)
                : Text("The godot command runs this version.", width));
        }

        return ($"Godot {TuiText.Name(entry)}", lines);
    }

    private static (string, List<IReadOnlyList<Span>>) ReleaseDetails(TuiModel model, int width)
    {
        if (model.SelectedRelease is not { } row)
        {
            return ("Versions", model.ReleasesError is { } error
                ? [.. Text(error, width, Tone.Text), [], .. Text("Press R to try again, or / and type a full version to install it anyway.", width)]
                : []);
        }

        var release = row.Release;
        var installs = model.InstallsOf(release.Version).ToList();
        List<IReadOnlyList<Span>> lines = [];
        foreach (var (edition, offered) in new[]
        {
            (InstallEdition.Standard, release.HasStandard),
            (InstallEdition.DotNet, release.HasDotNet)
        })
        {
            var here = installs.Where(x => x.Edition == edition).ToList();
            var (text, tone) = here.Any(model.IsMissing) ? ("folder is missing", Tone.Bad)
                : here.Any(x => x.Id == model.Active?.Id) ? ("active", Tone.Good)
                : here.Count > 0 ? ("installed", Tone.Good)
                : offered ? ("not installed", Tone.Text)
                : ("no build", Tone.Dim);
            lines.Add(Row(TuiText.Edition(edition), text, tone));
        }

        if (row.Listed)
        {
            lines.Add(Row("Released", release.PublishedAt.ToString("yyyy-MM-dd")));
        }
        else
        {
            lines.Add([]);
            lines.AddRange(Text("This version is not in the list. godman tries to download it anyway.", width));
        }

        var series = model.InstallsInSeries(release.Version).Select(TuiText.Name).ToList();
        if (installs.Count == 0 && series.Count > 0)
        {
            lines.Add([]);
            lines.AddRange(Text($"You have {string.Join(", ", series)} from the same series.", width));
        }

        return ($"Godot {release.Version}", lines);
    }

    private (string, List<IReadOnlyList<Span>>) HealthDetails(TuiModel model, int width)
    {
        var lines = new List<IReadOnlyList<Span>>();
        foreach (var check in model.Health.OrderBy(x => x.Problem is null))
        {
            var ok = check.Problem is null;
            lines.Add([new Span(ok ? "✓ " : "! ", ok ? Tone.Good : Tone.Bad, true), new Span(check.Name)]);
            lines.AddRange(Text(TuiText.ShortenHome(check.Detail, home), width - 2)
                .Select(x => (IReadOnlyList<Span>)[new Span("  "), .. x]));
        }

        lines.Add([]);
        lines.AddRange(Text("Run godman doctor for the full report.", width));
        return ("Health", lines);
    }

    private static void DrawLog(TuiCanvas canvas, Box box, TuiModel model)
    {
        if (box.IsEmpty)
        {
            return;
        }

        canvas.Frame(box, "Log", model.Queue.Count > 0 ? $"{model.Queue.Count} waiting" : "");
        var room = box.InnerHeight - (model.Installing is null ? 0 : 1);
        var y = box.Y + 1;
        foreach (var entry in model.Log.TakeLast(room))
        {
            var x = canvas.Put(box.X + 2, y, entry.Time.ToString("HH:mm") + "  ", new TextStyle(Tone.Dim));
            canvas.Put(x, y++, entry.Text, new TextStyle(entry.Tone), box.Right - 2 - x);
        }

        if (model.Installing is { } choice)
        {
            var percent = $"{model.InstallPercent:F0}%";
            var x = canvas.Put(box.X + 2, y, $"Installing {choice.Name}  ", default, box.InnerWidth - 2);
            var bar = box.Right - 2 - x - 6;
            if (bar >= 4)
            {
                var done = (int)(bar * InstallProgressPresentation.ToFraction(model.InstallPercent));
                x = canvas.Put(x, y, new string('━', done), new TextStyle(Tone.Accent));
                canvas.Put(x, y, new string('━', bar - done), new TextStyle(Tone.Line));
            }

            canvas.Put(box.Right - 2 - percent.Length, y, percent, new TextStyle(Tone.Text, true));
        }
    }

    private static void DrawPopup(TuiCanvas canvas, TuiPopup popup)
    {
        var width = Math.Min(popup.PreferredWidth, canvas.Width - 2);
        var lines = popup.Lines(width - 6);
        var height = Math.Min(lines.Count + 4, canvas.Height - 1);
        var box = new Box((canvas.Width - width) / 2, Math.Max(0, (canvas.Height - 1 - height) / 2), width, height);
        var room = box.InnerHeight - 2;
        var hidden = Math.Max(0, lines.Count - room);
        popup.Scroll = Math.Min(popup.Scroll, hidden);
        if (popup.SelectedLine is { } selected)
        {
            popup.Scroll = Math.Clamp(popup.Scroll, Math.Max(0, selected - room + 1), selected);
        }

        canvas.Frame(box, popup.Title, popup.Scroll < hidden ? "↓ more" : "", popup.Tone);
        for (var i = 0; i < Math.Min(room, lines.Count); i++)
        {
            canvas.Put(box.X + 3, box.Y + 2 + i, lines[i + popup.Scroll], width - 6);
            if (popup.SelectedLine == i + popup.Scroll)
            {
                canvas.Select(box.X + 1, box.Y + 2 + i, box.InnerWidth);
            }
        }
    }

    private void DrawKeys(TuiCanvas canvas, int y, TuiModel model)
    {
        var right = $"godman {version}";
        var x = 1;
        foreach (var hint in model.Keys())
        {
            if (x + TuiCanvas.Measure(hint.Key) + 1 + TuiCanvas.Measure(hint.Label) > canvas.Width - 1)
            {
                break;
            }

            x = canvas.Put(x, y, hint.Key, new TextStyle(Tone.Accent, true));
            x = canvas.Put(x + 1, y, hint.Label) + 3;
        }

        if (x + right.Length < canvas.Width)
        {
            canvas.Put(canvas.Width - 1 - right.Length, y, right, new TextStyle(Tone.Dim));
        }
    }

    private static void Frame(TuiCanvas canvas, Box box, TuiModel model, Panel panel, string title, string right)
    {
        var focused = model.Focus == panel;
        var filter = model.Filter(panel);
        var typing = focused && model.Filtering;
        canvas.Frame(box, title, filter.Length > 0 || typing ? $"/{filter}{(typing ? "_" : "")}" : right,
            focused ? Tone.Accent : Tone.Line);
    }

    private void DrawRows<T>(
        TuiCanvas canvas, Box box, TuiModel model, Panel panel, IReadOnlyList<T> rows, Action<T, int> draw)
    {
        if (box.InnerHeight <= 0 || rows.Count == 0)
        {
            return;
        }

        var selected = model.Selected(panel);
        var scroll = Math.Clamp(_scroll[panel], Math.Max(0, selected - box.InnerHeight + 1), selected);
        scroll = Math.Min(scroll, Math.Max(0, rows.Count - box.InnerHeight));
        _scroll[panel] = scroll;
        for (var i = 0; i < Math.Min(box.InnerHeight, rows.Count - scroll); i++)
        {
            var y = box.Y + 1 + i;
            draw(rows[i + scroll], y);
            if (i + scroll == selected && model.Focus == panel)
            {
                canvas.Select(box.X + 1, y, box.InnerWidth);
            }
        }
    }

    private static IReadOnlyList<Span> Row(string label, string value, Tone tone = Tone.Text, bool bold = false) =>
        [new Span(label.PadRight(15), Tone.Dim), new Span(value, tone, bold)];

    private static IEnumerable<IReadOnlyList<Span>> Text(string text, int width, Tone tone = Tone.Dim) =>
        TuiCanvas.Wrap(text, width).Select(x => (IReadOnlyList<Span>)[new Span(x, tone)]);
}
