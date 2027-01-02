using System.Diagnostics;

namespace GodotManager.Tui;

/// <summary>
/// Copies through the system's own tool. On Linux, Terminal.Gui does not know wl-copy, and
/// reports success even when xclip is missing or has no display.
/// </summary>
internal static class UnixClipboard
{
    public static bool TryCopy(string text) =>
        (OperatingSystem.IsMacOS() && TryRun("pbcopy", [], text))
        || (HasVariable("WAYLAND_DISPLAY") && TryRun("wl-copy", [], text))
        || (HasVariable("DISPLAY") && TryRun("xclip", ["-selection", "clipboard"], text));

    private static bool HasVariable(string name) => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name));

    private static bool TryRun(string tool, string[] arguments, string text)
    {
        try
        {
            // Output is redirected to keep it off the TUI, and not read: both tools leave a
            // background process behind that holds it open.
            using var process = Process.Start(new ProcessStartInfo(tool, arguments)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null)
            {
                return false;
            }

            process.StandardInput.Write(text);
            process.StandardInput.Close();
            return process.WaitForExit(1000) && process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
