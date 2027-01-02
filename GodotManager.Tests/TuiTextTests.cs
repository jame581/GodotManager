using GodotManager.Tui;
using System.IO;
using System.Linq;
using Xunit;

namespace GodotManager.Tests;

public class TuiTextTests
{
    [Fact]
    public void CompareNewestFirst_UsesNumbers_AndPutsPreviewsBelowTheRelease()
    {
        string[] versions = ["4.9", "4.10-beta1", "3.6", "4.10.1", "4.10", "4.10-rc1"];
        Assert.Equal(["4.10.1", "4.10", "4.10-rc1", "4.10-beta1", "4.9", "3.6"],
            versions.OrderBy(x => x, System.Collections.Generic.Comparer<string>.Create(TuiText.CompareNewestFirst)));
    }

    [Theory]
    [InlineData("4.6", true)]
    [InlineData("4.6.2", true)]
    [InlineData("4", false)]
    [InlineData("4.", false)]
    [InlineData("4.x", false)]
    [InlineData("", false)]
    public void LooksLikeVersion_NeedsNumbersAndADot(string text, bool expected) =>
        Assert.Equal(expected, TuiText.LooksLikeVersion(text));

    [Fact]
    public void ShortenHome_OnlyTouchesPathsInsideHome()
    {
        var home = Path.Combine(Path.GetTempPath(), "me");
        Assert.Equal("~" + Path.DirectorySeparatorChar + "x", TuiText.ShortenHome(Path.Combine(home, "x"), home));
        Assert.Equal(home + "else", TuiText.ShortenHome(home + "else", home));
    }
}
