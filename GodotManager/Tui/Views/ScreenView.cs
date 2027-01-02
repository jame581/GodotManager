using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace GodotManager.Tui.Views;

/// <summary>Copies a <see cref="TuiCanvas"/> to the terminal and passes mouse input on.</summary>
internal sealed class ScreenView : View
{
    private static readonly Color Selection = new(43, 74, 102);
    private readonly Func<int, int, TuiCanvas> _draw;
    private readonly Action<int, int, MouseFlags> _mouse;

    public ScreenView(Func<int, int, TuiCanvas> draw, Action<int, int, MouseFlags> mouse)
    {
        _draw = draw;
        _mouse = mouse;
        Width = Dim.Fill();
        Height = Dim.Fill();
        CanFocus = true;
    }

    protected override bool OnDrawingContent(DrawContext? context)
    {
        var canvas = _draw(Viewport.Width, Viewport.Height);
        for (var y = 0; y < canvas.Height; y++)
        {
            foreach (var (x, text, style) in canvas.Runs(y))
            {
                SetAttribute(ToAttribute(style));
                AddStr(x, y, text);
            }
        }

        return true;
    }

    protected override bool OnMouseEvent(Mouse mouse)
    {
        if (mouse.Position is { } position)
        {
            _mouse(position.X, position.Y, mouse.Flags);
        }

        return true;
    }

    /// <summary>
    /// Plain text and the background use the terminal's own colours, so a light theme stays
    /// readable; the tones are picked to work on both.
    /// </summary>
    private static Attribute ToAttribute(Tui.TextStyle style)
    {
        var foreground = (style.Tone, style.Selected) switch
        {
            (Tone.Text, false) => Color.None,
            (Tone.Text, true) => new Color(255, 255, 255),
            (Tone.Dim, _) => new Color(128, 138, 154),
            (Tone.Line, _) => new Color(104, 115, 132),
            (Tone.Accent, false) => new Color(62, 146, 204),
            (Tone.Accent, true) => new Color(130, 200, 245),
            (Tone.Good, false) => new Color(90, 160, 70),
            (Tone.Good, true) => new Color(165, 220, 140),
            (Tone.Warn, false) => new Color(196, 138, 32),
            (Tone.Warn, true) => new Color(240, 200, 120),
            (Tone.Bad, false) => new Color(220, 92, 86),
            _ => new Color(250, 170, 165)
        };

        return new Attribute(foreground, style.Selected ? Selection : Color.None,
            style.Bold ? Terminal.Gui.Drawing.TextStyle.Bold : Terminal.Gui.Drawing.TextStyle.None);
    }
}
