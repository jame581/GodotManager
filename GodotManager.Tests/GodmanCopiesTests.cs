using GodotManager.Services;
using GodotManager.Tests.Helpers;
using System;
using System.IO;
using Xunit;

namespace GodotManager.Tests;

public class GodmanCopiesTests
{
    [Fact]
    public void Find_ListsEachCopyOnce_InPathOrder()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "PATH is only searched on Linux.");
        using var fixture = new GodmanTestFixture();
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(fixture.TempRoot, name)).FullName;
        var (script, package, old, links) = (Folder("script"), Folder("package"), Folder("old"), Folder("links"));
        File.WriteAllText(Path.Combine(script, "godman"), "");
        File.WriteAllText(Path.Combine(package, "godman"), "");
        Directory.CreateDirectory(Path.Combine(old, "godman"));
        File.CreateSymbolicLink(Path.Combine(links, "godman"), Path.Combine(package, "godman"));
        var bin = Path.Combine(fixture.TempRoot, "bin");
        Directory.CreateSymbolicLink(bin, package);

        var found = GodmanCopies.Find($"{old}:{script}::relative:{package}:{bin}:{links}:{script}");

        Assert.Equal([Path.Combine(script, "godman"), Path.Combine(package, "godman")], found);
    }

    [Fact]
    public void Warning_SaysWhichCopyRuns()
    {
        Assert.Null(GodmanCopies.BuildWarning([]));
        Assert.Null(GodmanCopies.BuildWarning(["/usr/bin/godman"]));
        Assert.Contains("runs /home/a/.local/bin/godman, not /usr/bin/godman.",
            GodmanCopies.BuildWarning(["/home/a/.local/bin/godman", "/usr/bin/godman"]));
    }
}
