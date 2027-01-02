using Microsoft.Win32;
using Xunit;

namespace GodotManager.AppTests;

/// <summary>
/// A temporary Windows account like the one most people use: an administrator whose programs
/// run without admin rights until UAC grants them. A CI runner's own account is always
/// elevated, so it never takes that path. CI machines approve the UAC prompt by themselves;
/// anywhere else this skips, because a person would have to click it.
/// </summary>
internal sealed class WindowsOwner : IDisposable
{
    private const string PolicyKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    private readonly string _name = "godman" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _password = "Aa1!" + Guid.NewGuid().ToString("N")[..10];
    private readonly string _binary;

    /// <summary>A directory the account can use; the runner's own temp directory is private.</summary>
    public string Work { get; }

    public WindowsOwner()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "UAC is Windows only.");
        using (var policy = Registry.LocalMachine.OpenSubKey(PolicyKey))
        {
            Assert.SkipUnless(
                policy?.GetValue("EnableLUA") is 1 && policy.GetValue("ConsentPromptBehaviorAdmin") is 0,
                "UAC would wait for someone to click the prompt.");
        }

        Work = Directory.CreateDirectory(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, _name)).FullName;
        _binary = Path.Combine(Work, "godman.exe");
        File.Copy(TestSettings.Binary, _binary);
        Shell.Run("net", ["user", _name, _password, "/add"]).Ok();
        Shell.Run("net", ["localgroup", "Administrators", _name, "/add"]).Ok();
    }

    private string Profile => Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "Users", _name);

    private string AppData => Path.Combine(Profile, "AppData", "Roaming");

    public string RegistryFile => Path.Combine(AppData, "godman", "installs.json");

    public CommandResult Run(params string[] arguments) =>
        Shell.Run(
            _binary,
            arguments,
            new Dictionary<string, string?>
            {
                // Otherwise the child inherits the runner's own profile, which it cannot open.
                ["USERPROFILE"] = Profile,
                ["APPDATA"] = AppData,
                ["LOCALAPPDATA"] = Path.Combine(Profile, "AppData", "Local"),
                ["USERNAME"] = _name,
                ["TEMP"] = Work,
                ["TMP"] = Work,
                ["NO_COLOR"] = "1",
                ["GODOT_HOME"] = null
            },
            info =>
            {
                info.UserName = _name;
                info.Domain = Environment.MachineName;
                info.PasswordInClearText = _password;
                info.LoadUserProfile = true;
                info.WorkingDirectory = Work;
            });

    public void Dispose()
    {
        Shell.Run("net", ["user", _name, "/delete"]);
        try
        {
            Directory.Delete(Work, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The elevated child can hold its binary a moment longer; the machine is thrown away.
        }
    }
}
