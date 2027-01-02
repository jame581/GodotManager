namespace GodotManager.AppTests;

/// <summary>Linux's layout and shims, with Godot as an app that is also cloned into Applications.</summary>
internal sealed class MacPlatform : LinuxPlatform
{
    public override string LauncherPattern => "*.app";

    public override ScopePaths SandboxUser(string root) =>
        base.SandboxUser(root) with { LauncherDirectory = Path.Combine(root, "launcher", "user", "godman") };

    public override ScopePaths RealUser =>
        base.RealUser with { LauncherDirectory = Path.Combine(Home, "Applications", "godman") };

    public override ScopePaths RealGlobal => base.RealGlobal with { LauncherDirectory = "/Applications/godman" };

    public override string LauncherTarget(string entry) => Path.Combine(entry, "Contents", "MacOS", "Godot");

    protected override string BinaryName(string version, bool dotnet) => "Godot";

    protected override string ArchiveFolder(string binary, bool dotnet) =>
        $"{(dotnet ? "Godot_mono" : "Godot")}.app/Contents/MacOS/";
}
