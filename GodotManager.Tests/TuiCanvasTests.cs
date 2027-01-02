using GodotManager.Tui;
using System.Linq;
using Xunit;

namespace GodotManager.Tests;

public class TuiCanvasTests
{
    [Fact]
    public void Put_CutsAtTheLimit_AndReturnsTheNextColumn()
    {
        var canvas = new TuiCanvas(10, 1);
        Assert.Equal(6, canvas.Put(1, 0, "abcdefgh", max: 5));
        Assert.Equal(" abcd…", canvas.Row(0));
    }

    [Fact]
    public void Put_KeepsWideCharactersWhole()
    {
        var canvas = new TuiCanvas(4, 1);
        canvas.Put(0, 0, "日本語");
        Assert.Equal("日…", canvas.Row(0));
        Assert.Equal(4, canvas.Runs(0).Sum(x => TuiCanvas.Measure(x.Text)));
    }

    [Fact]
    public void Runs_SplitWhereTheStyleChanges()
    {
        var canvas = new TuiCanvas(4, 1);
        canvas.Put(1, 0, "ab", new TextStyle(Tone.Good));
        Assert.Equal([(0, " ", default), (1, "ab", new TextStyle(Tone.Good)), (3, " ", default)], canvas.Runs(0));
    }

    [Theory]
    [InlineData("one two three", 7, "one two|three")]
    [InlineData("/a/very_long/path", 6, "/a/ver|y_long|/path")]
    [InlineData("a\n\nb", 5, "a||b")]
    [InlineData("key    text", 20, "key    text")]
    public void Wrap_BreaksAtSpaces_OrInsideLongWords(string text, int width, string expected) =>
        Assert.Equal(expected.Split('|'), TuiCanvas.Wrap(text, width));
}
