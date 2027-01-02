using System.Diagnostics;

namespace GodotManager.Infrastructure;

/// <summary>Runs the command-line tools that are part of macOS.</summary>
internal static class MacTools
{
    /// <exception cref="IOException">The tool failed; the message is what it printed.</exception>
    public static async Task RunAsync(string tool, string[] arguments, CancellationToken cancellationToken = default)
    {
        using var process = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardError = true })
            ?? throw new IOException($"Could not start {tool}.");
        try
        {
            var error = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new IOException(error.Trim());
            }
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            // The caller deletes the files next, so nothing may still be writing them.
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }
}
