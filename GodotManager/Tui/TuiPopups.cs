using GodotManager.Domain;
using GodotManager.Services;

namespace GodotManager.Tui;

internal sealed record KeyHint(string Key, string Label);

/// <summary>What a popup did with a key: stay open, or close with an optional action.</summary>
internal readonly record struct PopupResult(bool Close, TuiAction? Action = null)
{
    public static readonly PopupResult Stay = new(false);
    public static readonly PopupResult Dismiss = new(true);
}

internal abstract class TuiPopup
{
    public abstract string Title { get; }
    public virtual Tone Tone => Tone.Accent;
    public virtual int PreferredWidth => 54;
    public int? SelectedLine { get; protected set; }
    public int Scroll { get; set; }
    public abstract IReadOnlyList<KeyHint> Keys { get; }
    public abstract IReadOnlyList<IReadOnlyList<Span>> Lines(int width);
    public abstract PopupResult Handle(TuiKey key);

    protected static IEnumerable<IReadOnlyList<Span>> Wrapped(string text, int width, Tone tone = Tone.Text) =>
        TuiCanvas.Wrap(text, width).Select(x => (IReadOnlyList<Span>)[new Span(x, tone)]);
}

internal sealed class MessagePopup(string title, string text, Tone tone = Tone.Accent) : TuiPopup
{
    public override string Title => title;
    public override Tone Tone => tone;
    public override int PreferredWidth => 72;
    public override IReadOnlyList<KeyHint> Keys => [new("enter", "close"), new("↑↓", "scroll")];
    public override IReadOnlyList<IReadOnlyList<Span>> Lines(int width) => [.. Wrapped(text, width)];

    public override PopupResult Handle(TuiKey key)
    {
        if (key.IsDown || key.IsUp)
        {
            // The drawing code clamps this to the text's height.
            Scroll = Math.Max(0, Scroll + (key.IsDown ? 1 : -1));
            return PopupResult.Stay;
        }

        return key.Code is KeyCode.Enter or KeyCode.Escape || key.Is('q') || key.Is('?')
            ? PopupResult.Dismiss
            : PopupResult.Stay;
    }
}

internal sealed record MenuOption(char Key, string Label, string Hint, TuiAction? Action);

/// <summary>A question with a short list of answers, each with its own letter.</summary>
/// <param name="footer">Extra text below the answers.</param>
/// <param name="escape">The answer escape stands for; without one it means none of them.</param>
internal sealed class MenuPopup(string title, string intro, IReadOnlyList<MenuOption> options, Tone tone = Tone.Accent,
    string? footer = null, MenuOption? escape = null) : TuiPopup
{
    private int _selected;

    public override string Title => title;
    public override Tone Tone => tone;
    public override int PreferredWidth => 64;
    public override IReadOnlyList<KeyHint> Keys =>
        [new("enter", "choose"), new(string.Join(' ', options.Select(x => x.Key)), "shortcuts"), new("esc", escape?.Label.ToLowerInvariant() ?? "cancel")];

    public override IReadOnlyList<IReadOnlyList<Span>> Lines(int width)
    {
        var lines = Wrapped(intro, width).ToList();
        lines.Add([]);
        SelectedLine = lines.Count + _selected;
        var label = options.Max(x => TuiCanvas.Measure(x.Label)) + 3;
        lines.AddRange(options.Select(x => (IReadOnlyList<Span>)
            [new Span($"{x.Key}  ", Tone.Accent, true), new Span(x.Label.PadRight(label)), new Span(x.Hint, Tone.Dim)]));
        if (footer is not null)
        {
            lines.Add([]);
            lines.AddRange(Wrapped(footer, width, Tone.Dim));
        }

        return lines;
    }

    public override PopupResult Handle(TuiKey key)
    {
        if (key.Code == KeyCode.Escape)
        {
            return new PopupResult(true, escape?.Action);
        }

        if (key.Code == KeyCode.Enter)
        {
            return new PopupResult(true, options[_selected].Action);
        }

        if (options.FirstOrDefault(x => key.Is(x.Key)) is { } option)
        {
            return new PopupResult(true, option.Action);
        }

        if (key.IsDown || key.IsUp)
        {
            _selected = Math.Clamp(_selected + (key.IsDown ? 1 : -1), 0, options.Count - 1);
        }

        return PopupResult.Stay;
    }
}

internal sealed record InstallChoice(
    string Version, InstallEdition Edition, InstallScope Scope, bool Activate, bool LauncherEntry)
{
    public string Name => $"{Version} {TuiText.Edition(Edition)}";
}

internal sealed class InstallPopup : TuiPopup
{
    private sealed record Field(string Label, string[] Options)
    {
        public int Value { get; set; }
    }

    private readonly string _version;
    private readonly Func<InstallChoice, string?> _refuse;
    private readonly Field _edition = new("Edition", ["Standard", ".NET"]);
    private readonly Field _scope = new("Install for", ["Only me", "Everyone"]);
    private readonly Field _activate = new("Make active", ["Yes", "No"]);
    private readonly Field _launcher = new("App menu", ["Yes", "No"]);
    private readonly Field[] _fields;
    private int _selected;

    /// <param name="refuse">Why a choice cannot be installed, or null when it can.</param>
    public InstallPopup(GodotRelease release, InstallEdition preferred, Func<InstallChoice, string?> refuse)
    {
        _version = release.Version;
        _refuse = refuse;
        _fields = [_edition, _scope, _activate, _launcher];
        _edition.Value = !release.HasDotNet ? 0 : !release.HasStandard ? 1 : (int)preferred;
        if (_refuse(Choice) is not null)
        {
            _edition.Value = 1 - _edition.Value;
            if (_refuse(Choice) is not null)
            {
                _edition.Value = 1 - _edition.Value;
            }
        }
    }

    public InstallChoice Choice => new(
        _version,
        _edition.Value == 1 ? InstallEdition.DotNet : InstallEdition.Standard,
        _scope.Value == 1 ? InstallScope.Global : InstallScope.User,
        _activate.Value == 0,
        _launcher.Value == 0);

    public override string Title => $"Install Godot {_version}";

    public override IReadOnlyList<KeyHint> Keys =>
        [new("enter", "install"), new("space", "change"), new("↑↓", "move"), new("esc", "cancel")];

    public override IReadOnlyList<IReadOnlyList<Span>> Lines(int width)
    {
        SelectedLine = _selected;
        var lines = _fields.Select(field =>
        {
            var spans = new List<Span> { new(field.Label.PadRight(14), Tone.Dim) };
            for (var i = 0; i < field.Options.Length; i++)
            {
                var on = field.Value == i;
                spans.Add(new Span($"{(on ? "●" : "○")} {field.Options[i]}".PadRight(13), on ? Tone.Text : Tone.Dim, on));
            }

            return (IReadOnlyList<Span>)spans;
        }).ToList();

        lines.Add([]);
        if (_refuse(Choice) is { } reason)
        {
            lines.AddRange(Wrapped(reason, width, Tone.Warn));
        }
        else if (_scope.Value == 1)
        {
            lines.AddRange(Wrapped("Installing for everyone needs administrator rights.", width, Tone.Dim));
        }
        else
        {
            lines.Add([]);
        }

        return lines;
    }

    public override PopupResult Handle(TuiKey key)
    {
        if (key.Code == KeyCode.Escape)
        {
            return PopupResult.Dismiss;
        }

        if (key.Code == KeyCode.Enter)
        {
            return _refuse(Choice) is null ? new PopupResult(true, new InstallAction(Choice)) : PopupResult.Stay;
        }

        if (key.IsDown || key.Code == KeyCode.Tab)
        {
            _selected = (_selected + 1) % _fields.Length;
        }
        else if (key.IsUp || key.Code == KeyCode.BackTab)
        {
            _selected = (_selected + _fields.Length - 1) % _fields.Length;
        }
        else if (key.Is(' ') || key.Code is KeyCode.Left or KeyCode.Right)
        {
            _fields[_selected].Value = 1 - _fields[_selected].Value;
        }

        return PopupResult.Stay;
    }
}
