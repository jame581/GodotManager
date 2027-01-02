using System.Diagnostics;
using Xunit;

namespace GodotManager.AppTests;

internal sealed record CommandResult(string Command, int ExitCode, string Output)
{
    public CommandResult Ok()
    {
        Assert.True(ExitCode == 0, ToString());
        return this;
    }

    public CommandResult Failed()
    {
        Assert.True(ExitCode != 0, ToString());
        return this;
    }

    public CommandResult Says(string text)
    {
        // Spectre wraps at 80 columns when redirected, so compare without whitespace.
        Assert.True(Squash(Output).Contains(Squash(text), StringComparison.OrdinalIgnoreCase), $"Expected \"{text}\" in: {this}");
        return this;
    }

    public override string ToString() => $"`{Command}` exited with {ExitCode}:\n{Output}";

    private static string Squash(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
}

internal static class Shell
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    /// <param name="environment">Added to this process's environment; a null value removes the variable.</param>
    /// <param name="configure">Last changes to how the process starts.</param>
    public static CommandResult Run(
        string file,
        IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string?>? environment = null,
        Action<ProcessStartInfo>? configure = null)
    {
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment ?? new Dictionary<string, string?>())
        {
            if (value is null)
            {
                info.Environment.Remove(name);
            }
            else
            {
                info.Environment[name] = value;
            }
        }

        configure?.Invoke(info);

        var command = $"{file} {string.Join(' ', info.ArgumentList)}";
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Timeout))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"`{command}` did not finish in {Timeout}.");
        }

        return new CommandResult(command, process.ExitCode, output.Result + error.Result);
    }
}
