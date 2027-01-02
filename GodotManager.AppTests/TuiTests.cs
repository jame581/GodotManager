using Porta.Pty;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace GodotManager.AppTests;

/// <summary>
/// The published TUI in a real terminal. Deliberately blind to the layout: it must start, show
/// the user's installs somewhere, and quit.
/// </summary>
public partial class TuiTests
{
    [Fact]
    public async Task Tui_StartsShowsInstallsAndQuits()
    {
        using var godman = Godman.Sandboxed();
        godman.Run("install", "--version", "9.9.1", "--archive", godman.Archive("9.9.1")).Ok();

        await RunUntilShown(godman, "9.9.1");
    }

    /// <summary>
    /// The update check hides its failures, so losing its saved state would go unnoticed. The
    /// next check is days away, so this makes no request.
    /// </summary>
    [Fact]
    public async Task Tui_TellsAboutAnUpdateFoundEarlier()
    {
        using var godman = Godman.Sandboxed();
        Directory.CreateDirectory(godman.ConfigDirectory);
        File.WriteAllText(Path.Combine(godman.ConfigDirectory, "update-check.json"),
            $$"""{ "nextCheck": "{{DateTimeOffset.Now.AddDays(3):O}}", "latest": "999.0.0" }""");

        await RunUntilShown(godman, "999.0.0", new() { ["GODMAN_NO_UPDATE_CHECK"] = "", ["CI"] = "" });
    }

    /// <summary>Starts the TUI, waits for the text, and quits with Ctrl+Q.</summary>
    private static async Task RunUntilShown(Godman godman, string expected, Dictionary<string, string>? extra = null)
    {
        var environment = new Dictionary<string, string> { ["TERM"] = "xterm-256color" };
        foreach (var (name, value) in godman.Environment)
        {
            environment[name] = value ?? "";
        }

        foreach (var (name, value) in extra ?? [])
        {
            environment[name] = value;
        }

        using var terminal = await PtyProvider.SpawnAsync(
            new PtyOptions
            {
                Name = "godman",
                App = TestSettings.Binary,
                CommandLine = ["tui"],
                Cwd = godman.Work,
                Cols = 120,
                Rows = 34,
                Environment = environment
            },
            TestContext.Current.CancellationToken);

        var screen = new StringBuilder();
        var reading = Task.Run(() => ReadAll(terminal.ReaderStream, screen));

        await Eventually(() => Text(screen).Contains(expected) || terminal.WaitForExit(0));
        Assert.True(Text(screen).Contains(expected), $"The TUI never showed {expected}. It wrote:\n{Text(screen)}");

        // Ctrl+Q. Sent again each time: input typed before the main loop runs can be lost.
        var exited = await Eventually(() =>
        {
            terminal.WriterStream.Write([0x11]);
            terminal.WriterStream.Flush();
            return terminal.WaitForExit(500);
        });
        if (!exited)
        {
            terminal.Kill();
        }

        Assert.True(exited, $"The TUI did not quit on Ctrl+Q. It wrote:\n{Text(screen)}");
        Assert.Equal(0, terminal.ExitCode);
    }

    private static void ReadAll(Stream stream, StringBuilder screen)
    {
        var buffer = new byte[4096];
        try
        {
            while (stream.Read(buffer) is > 0 and var count)
            {
                lock (screen)
                {
                    screen.Append(Encoding.UTF8.GetString(buffer, 0, count));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The terminal went away with the app.
        }
    }

    private static string Text(StringBuilder screen)
    {
        lock (screen)
        {
            return EscapeSequence().Replace(screen.ToString(), "");
        }
    }

    private static async Task<bool> Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 60; i++)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(500);
        }

        return false;
    }

    [GeneratedRegex(@"\x1b(\[[0-?]*[ -/]*[@-~]|\][^\x07\x1b]*(\x07|\x1b\\)|[@-Z\\-_])")]
    private static partial Regex EscapeSequence();
}
