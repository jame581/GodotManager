using GodotManager.Domain;

namespace GodotManager.Tui;

internal static class TuiText
{
    public static string Edition(InstallEdition edition) => edition == InstallEdition.DotNet ? ".NET" : "Standard";

    public static string Scope(InstallScope scope) => scope == InstallScope.Global ? "Everyone" : "Only me";

    public static string Name(InstallEntry entry) => $"{entry.Version} {Edition(entry.Edition)}";

    public static string ShortenHome(string path, string home) =>
        home.Length > 0 && path.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? "~" + path[home.Length..]
            : path;

    /// <summary>Newest first. A version with a suffix, such as 4.7-beta1, sorts below the plain one.</summary>
    public static int CompareNewestFirst(string a, string b)
    {
        var (left, leftSuffix) = Parse(a);
        var (right, rightSuffix) = Parse(b);
        for (var i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var order = (i < right.Length ? right[i] : 0).CompareTo(i < left.Length ? left[i] : 0);
            if (order != 0)
            {
                return order;
            }
        }

        return (leftSuffix.Length == 0, rightSuffix.Length == 0) switch
        {
            (true, false) => -1,
            (false, true) => 1,
            _ => string.CompareOrdinal(rightSuffix, leftSuffix)
        };
    }

    /// <summary>"4.6" for 4.6.2; null when the version has no minor part.</summary>
    public static string? Series(string version)
    {
        var (numbers, _) = Parse(version);
        return numbers.Length >= 2 ? $"{numbers[0]}.{numbers[1]}" : null;
    }

    public static bool LooksLikeVersion(string text)
    {
        var parts = text.Split('.');
        return parts.Length is >= 2 and <= 4 && parts.All(x => x.Length is > 0 and < 6 && x.All(char.IsAsciiDigit));
    }

    private static (int[] Numbers, string Suffix) Parse(string version)
    {
        var dash = version.IndexOf('-');
        var plain = dash < 0 ? version : version[..dash];
        return (plain.Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).ToArray(),
            dash < 0 ? "" : version[dash..]);
    }
}
