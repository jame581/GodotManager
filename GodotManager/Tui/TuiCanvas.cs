using Spectre.Console;
using System.Text;

namespace GodotManager.Tui;

internal enum Tone
{
    Text,
    Dim,
    Line,
    Accent,
    Good,
    Warn,
    Bad
}

internal readonly record struct TextStyle(Tone Tone = Tone.Text, bool Bold = false, bool Selected = false);

internal readonly record struct Span(string Text, Tone Tone = Tone.Text, bool Bold = false);

internal readonly record struct Box(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public int InnerWidth => Math.Max(0, Width - 2);
    public int InnerHeight => Math.Max(0, Height - 2);
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>
/// The TUI's screen as a grid of styled cells. Knows nothing of Terminal.Gui, whose module
/// initializer throws under the xunit host, so the whole screen can be tested as text.
/// </summary>
internal sealed class TuiCanvas
{
    // Null is the second half of a wide character.
    private readonly string?[,] _cells;
    private readonly TextStyle[,] _styles;

    public int Width { get; }
    public int Height { get; }

    public TuiCanvas(int width, int height)
    {
        Width = Math.Max(0, width);
        Height = Math.Max(0, height);
        _cells = new string?[Height, Width];
        _styles = new TextStyle[Height, Width];
        Clear(new Box(0, 0, Width, Height));
    }

    public void Clear(Box box)
    {
        for (var y = Math.Max(0, box.Y); y < Math.Min(Height, box.Bottom); y++)
        {
            for (var x = Math.Max(0, box.X); x < Math.Min(Width, box.Right); x++)
            {
                _cells[y, x] = " ";
                _styles[y, x] = default;
            }
        }
    }

    /// <summary>Writes at most <paramref name="max"/> columns, ending in … when cut. Returns the next column.</summary>
    public int Put(int x, int y, string text, TextStyle style = default, int max = int.MaxValue)
    {
        if (y < 0 || y >= Height || x < 0)
        {
            return x;
        }

        foreach (var rune in Fit(text, Math.Min(max, Width - x)).EnumerateRunes())
        {
            var cell = rune.ToString();
            var width = Measure(cell);
            if (width <= 0)
            {
                continue;
            }

            _cells[y, x] = cell;
            _styles[y, x] = style;
            if (width == 2)
            {
                _cells[y, x + 1] = null;
                _styles[y, x + 1] = style;
            }

            x += width;
        }

        return x;
    }

    public int Put(int x, int y, IEnumerable<Span> spans, int max = int.MaxValue)
    {
        var end = max > Width ? Width : x + max;
        foreach (var span in spans)
        {
            x = Put(x, y, span.Text, new TextStyle(span.Tone, span.Bold), end - x);
        }

        return x;
    }

    public void Select(int x, int y, int width)
    {
        for (var i = Math.Max(0, x); i < Math.Min(Width, x + width) && y >= 0 && y < Height; i++)
        {
            var style = _styles[y, i];
            // Grey on the selection colour is too faint to read.
            _styles[y, i] = style with { Selected = true, Tone = style.Tone is Tone.Dim or Tone.Line ? Tone.Text : style.Tone };
        }
    }

    public void Frame(Box box, string title, string right = "", Tone tone = Tone.Line)
    {
        if (box.Width < 4 || box.Height < 2)
        {
            return;
        }

        Clear(box);
        var line = new TextStyle(tone);
        Put(box.X, box.Y, "╭" + new string('─', box.InnerWidth) + "╮", line);
        Put(box.X, box.Bottom - 1, "╰" + new string('─', box.InnerWidth) + "╯", line);
        for (var y = box.Y + 1; y < box.Bottom - 1; y++)
        {
            Put(box.X, y, "│", line);
            Put(box.Right - 1, y, "│", line);
        }

        var room = box.Width - 6;
        var label = Fit(title, room);
        Put(box.X + 2, box.Y, $" {label} ", new TextStyle(tone == Tone.Line ? Tone.Text : tone, Bold: true));
        var left = room - Measure(label) - 3;
        if (right.Length > 0 && left > 0)
        {
            var text = Fit(right, left);
            Put(box.Right - 4 - Measure(text), box.Y, $" {text} ", new TextStyle(Tone.Dim));
        }
    }

    public IEnumerable<(int X, string Text, TextStyle Style)> Runs(int y)
    {
        var x = 0;
        while (x < Width)
        {
            var start = x;
            var style = _styles[y, x];
            var text = new StringBuilder();
            while (x < Width && _styles[y, x] == style)
            {
                text.Append(_cells[y, x++]);
            }

            yield return (start, text.ToString(), style);
        }
    }

    public string Row(int y) => string.Concat(Enumerable.Range(0, Width).Select(x => _cells[y, x])).TrimEnd();

    public override string ToString() => string.Join('\n', Enumerable.Range(0, Height).Select(Row));

    public static int Measure(string text) => text.GetCellWidth();

    public static string Fit(string text, int width)
    {
        if (width <= 0)
        {
            return "";
        }

        if (Measure(text) <= width)
        {
            return text;
        }

        var result = new StringBuilder();
        var used = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var size = Measure(rune.ToString());
            if (used + size > width - 1)
            {
                break;
            }

            result.Append(rune.ToString());
            used += size;
        }

        return result.Append('…').ToString();
    }

    /// <summary>Breaks at spaces where it can and inside a word, such as a long path, where it must.</summary>
    public static IReadOnlyList<string> Wrap(string text, int width)
    {
        if (width <= 0)
        {
            return [];
        }

        var lines = new List<string>();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = new StringBuilder();
            foreach (var word in paragraph.Split(' '))
            {
                if (line.Length > 0 && Measure(line.ToString()) + 1 + Measure(word) > width)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                }

                if (line.Length > 0)
                {
                    line.Append(' ');
                }

                foreach (var rune in word.EnumerateRunes())
                {
                    if (Measure(line.ToString()) + Measure(rune.ToString()) > width)
                    {
                        lines.Add(line.ToString());
                        line.Clear();
                    }

                    line.Append(rune.ToString());
                }
            }

            lines.Add(line.ToString());
        }

        return lines;
    }
}
