using GodotManager.Config;
using GodotManager.Domain;
using GodotManager.Infrastructure;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace GodotManager.Services;

internal sealed class EnvironmentService
{
    private readonly AppPaths _paths;
    private readonly DiagnosticContext? _diagnostics;
    private readonly LauncherService _launcher;

    public EnvironmentService(AppPaths paths, DiagnosticContext? diagnostics = null, LauncherService? launcher = null)
    {
        _paths = paths;
        _diagnostics = diagnostics;
        _launcher = launcher ?? new LauncherService(paths, diagnostics);
    }

    /// <summary>
    /// Exposed so every front-end that already holds this service -- CLI, the hidden
    /// *-elevated mirrors, the TUI -- reaches the same launcher code without a second
    /// DI registration to keep in sync.
    /// </summary>
    public LauncherService Launcher => _launcher;

    public Task ApplyActiveAsync(InstallEntry entry, CancellationToken cancellationToken = default)
    {
        return ApplyActiveAsync(entry, dryRun: false, createDesktopShortcut: false, cancellationToken);
    }

    public Task ApplyActiveAsync(InstallEntry entry, bool dryRun, CancellationToken cancellationToken = default)
    {
        return ApplyActiveAsync(entry, dryRun, createDesktopShortcut: false, cancellationToken);
    }

    public Task ApplyActiveAsync(InstallEntry entry, bool dryRun, bool createDesktopShortcut, CancellationToken cancellationToken = default)
    {
        return ApplyActiveAsync(entry, dryRun, createDesktopShortcut, ensureLauncherEntry: true, cancellationToken);
    }

    /// <param name="ensureLauncherEntry">
    /// False only for <see cref="InstallerService.InstallAsync"/>, which activates a new
    /// install before its registry save and creates the launcher entry itself after that
    /// save succeeds -- writing it here would leave an app-menu entry for an install the
    /// registry never recorded when the save fails. <c>activate</c> always passes true.
    /// </param>
    internal Task ApplyActiveAsync(InstallEntry entry, bool dryRun, bool createDesktopShortcut, bool ensureLauncherEntry, CancellationToken cancellationToken = default)
    {
        if (dryRun)
        {
            return Task.CompletedTask;
        }

        if (OperatingSystem.IsWindows())
        {
            ApplyWindows(entry, createDesktopShortcut);
        }
        else
        {
            ApplyUnix(entry);
        }

        // Rewritten on every activation, not just created when missing: that is what gives
        // pre-1.4.0 installs their entry, and it self-heals one whose target moved.
        if (ensureLauncherEntry && entry.LauncherEntry != false)
        {
            _launcher.Create(entry);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The shim check both doctors run (CLI <c>doctor</c> and the TUI dialog): where the
    /// scope's shim is, whether it exists, and -- when it does -- the target it names if
    /// that file is missing. A shim that exists says nothing about whether it still
    /// resolves: it hard-codes an absolute path, and the registry cannot answer for it --
    /// after a completed root migration it rebases the active entry onto the new root,
    /// which exists, while an unrepaired shim still names the old one. An unreadable shim
    /// or a foreign file yields no <c>MissingTarget</c> (warned under --verbose).
    /// </summary>
    internal static (string ShimPath, bool Exists, string? MissingTarget) InspectShim(
        AppPaths paths, InstallScope scope, DiagnosticContext? diagnostics = null)
    {
        var shimPath = Path.Combine(
            paths.GetShimDirectory(scope),
            OperatingSystem.IsWindows() ? "godot.cmd" : "godot");

        if (!File.Exists(shimPath))
        {
            return (shimPath, false, null);
        }

        try
        {
            var target = ParseShimTarget(File.ReadAllText(shimPath));
            return (shimPath, true, target is not null && !File.Exists(target) ? target : null);
        }
        catch (Exception ex)
        {
            diagnostics?.Warn($"Could not read the shim at {shimPath}: {ex.Message}");
            return (shimPath, true, null);
        }
    }

    /// <summary>
    /// The executable a shim written by this service launches: the quoted
    /// <c>exec "…"</c> target of the Unix shim, or the quoted <c>"…" %*</c> command of
    /// <c>godot.cmd</c>. Null when the content has neither shape (a hand-written or
    /// foreign file). Lives beside the writers so the two formats cannot drift apart
    /// unnoticed; <c>doctor</c> uses it to check what the shim really points at.
    /// </summary>
    internal static string? ParseShimTarget(string content)
    {
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            string rest;
            if (line.StartsWith("exec \"", StringComparison.Ordinal))
            {
                rest = line["exec \"".Length..];
            }
            else if (line.StartsWith('"') && line.EndsWith("\" %*", StringComparison.Ordinal))
            {
                rest = line[1..];
            }
            else
            {
                continue;
            }

            var end = rest.IndexOf('"');
            if (end > 0)
            {
                return rest[..end];
            }
        }

        return null;
    }

    /// <summary>
    /// The env script a Unix shim written by this service sources: the quoted
    /// <c>source "…"</c> path. It is the writer's <see cref="AppPaths.EnvScriptPath"/>,
    /// which for a global shim written under a HOME-resetting or <c>-E</c> sudo is not
    /// necessarily the reader's. Null when there is no such line (<c>godot.cmd</c>, or a
    /// foreign file).
    /// </summary>
    internal static string? ParseShimSourcedScript(string content)
    {
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("source \"", StringComparison.Ordinal))
            {
                continue;
            }

            var rest = line["source \"".Length..];
            var end = rest.IndexOf('"');
            if (end > 0)
            {
                return rest[..end];
            }
        }

        return null;
    }

    public Task RemoveActiveAsync(InstallEntry? entry, CancellationToken cancellationToken = default)
    {
        if (OperatingSystem.IsWindows())
        {
            RemoveWindows(entry);
        }
        else
        {
            RemoveUnix(entry);
        }

        return Task.CompletedTask;
    }

    private void ApplyWindows(InstallEntry entry, bool createDesktopShortcut)
    {
        var target = entry.Scope == InstallScope.Global
            ? EnvironmentVariableTarget.Machine
            : EnvironmentVariableTarget.User;

        // Set in registry for persistence
        Environment.SetEnvironmentVariable(_paths.EnvVarName, entry.Path, target);

        // Also set in current process so doctor command shows it immediately
        Environment.SetEnvironmentVariable(_paths.EnvVarName, entry.Path, EnvironmentVariableTarget.Process);

        // Ensure shim directory exists (may have been removed by clean command) and add to PATH
        var shimDir = _paths.GetShimDirectory(entry.Scope);
        Directory.CreateDirectory(shimDir);
        AddToPath(shimDir, target);

        // Broadcast change notification to other processes (best effort)
        BroadcastEnvironmentChange();

        // Standard builds: the binary is named after the install folder. .NET/mono
        // archives nest it one level down -- ResolveForInstall covers both.
        var exe = GodotExecutableLocator.ResolveForInstall(entry.Path, windows: true, _diagnostics);

        var shimPath = Path.Combine(shimDir, "godot.cmd");
        var content = $"@echo off{Environment.NewLine}\"{exe}\" %*{Environment.NewLine}";
        File.WriteAllText(shimPath, content);

        if (createDesktopShortcut)
        {
            _launcher.CreateDesktopShortcut(entry);
        }
    }

    private void RemoveWindows(InstallEntry? entry)
    {
        var target = entry?.Scope == InstallScope.Global
            ? EnvironmentVariableTarget.Machine
            : EnvironmentVariableTarget.User;

        // Remove GODOT_HOME environment variable
        Environment.SetEnvironmentVariable(_paths.EnvVarName, null, target);
        Environment.SetEnvironmentVariable(_paths.EnvVarName, null, EnvironmentVariableTarget.Process);

        // Remove shim directory from PATH
        var shimDir = _paths.GetShimDirectory(entry?.Scope ?? InstallScope.User);
        RemoveFromPath(shimDir, target);

        // Delete shim file
        var shimPath = Path.Combine(shimDir, "godot.cmd");
        if (File.Exists(shimPath))
        {
            try
            {
                File.Delete(shimPath);
            }
            catch (Exception ex)
            {
                _diagnostics?.Warn($"Failed to delete shim at {shimPath}: {ex.Message}");
            }
        }

        // Only the desktop shortcut belongs to the activation. The Start Menu entry
        // belongs to the install and is deleted by remove/clean, not by deactivation.
        if (entry != null)
        {
            _launcher.DeleteDesktopShortcut(entry);
        }

        // Broadcast change notification
        BroadcastEnvironmentChange();
    }

    private void ApplyUnix(InstallEntry entry)
    {
        // Ensure config directory exists (may have been removed by clean command)
        var envDir = Path.GetDirectoryName(_paths.EnvScriptPath);
        if (!string.IsNullOrEmpty(envDir))
        {
            Directory.CreateDirectory(envDir);
        }

        var exportLine = $"export {_paths.EnvVarName}=\"{entry.Path}\"";
        File.WriteAllText(_paths.EnvScriptPath, exportLine + Environment.NewLine);

        // Also set in current process so doctor command shows it immediately
        Environment.SetEnvironmentVariable(_paths.EnvVarName, entry.Path, EnvironmentVariableTarget.Process);

        // Ensure shim directory exists (may have been removed by clean command)
        var shimDir = _paths.GetShimDirectory(entry.Scope);
        Directory.CreateDirectory(shimDir);

        var shimPath = Path.Combine(shimDir, "godot");

        var target = GodotExecutableLocator.ResolveForInstall(entry.Path, windows: false, _diagnostics);

        var shimContent = $"#!/usr/bin/env bash\nsource \"{_paths.EnvScriptPath}\" 2>/dev/null\nexec \"{target}\" \"$@\"\n";
        File.WriteAllText(shimPath, shimContent);
        UnixFilePermissions.MakeExecutable(shimPath, _diagnostics);
    }

    private void RemoveUnix(InstallEntry? entry)
    {
        // Remove environment script
        if (File.Exists(_paths.EnvScriptPath))
        {
            try
            {
                File.Delete(_paths.EnvScriptPath);
            }
            catch (Exception ex)
            {
                _diagnostics?.Warn($"Failed to delete env script at {_paths.EnvScriptPath}: {ex.Message}");
            }
        }

        // Delete shim file from the correct scope directory
        var shimPath = Path.Combine(_paths.GetShimDirectory(entry?.Scope ?? InstallScope.User), "godot");
        if (File.Exists(shimPath))
        {
            try
            {
                File.Delete(shimPath);
            }
            catch (Exception ex)
            {
                _diagnostics?.Warn($"Failed to delete shim at {shimPath}: {ex.Message}");
            }
        }
    }

    private void AddToPath(string directory, EnvironmentVariableTarget target)
    {
        try
        {
            var currentPath = Environment.GetEnvironmentVariable("PATH", target) ?? string.Empty;

            // Check if directory is already in PATH
            var paths = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries);
            var alreadyInPath = paths.Any(p =>
                string.Equals(p.Trim(), directory, StringComparison.OrdinalIgnoreCase));

            if (!alreadyInPath)
            {
                var newPath = string.IsNullOrEmpty(currentPath)
                    ? directory
                    : $"{currentPath};{directory}";

                Environment.SetEnvironmentVariable("PATH", newPath, target);

                // Also update current process PATH
                var processPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process) ?? string.Empty;
                if (!processPath.Contains(directory, StringComparison.OrdinalIgnoreCase))
                {
                    Environment.SetEnvironmentVariable("PATH", $"{processPath};{directory}", EnvironmentVariableTarget.Process);
                }
            }
        }
        catch (Exception ex)
        {
            _diagnostics?.Warn($"Failed to update PATH: {ex.Message}");
        }
    }

    private void RemoveFromPath(string directory, EnvironmentVariableTarget target)
    {
        try
        {
            var currentPath = Environment.GetEnvironmentVariable("PATH", target) ?? string.Empty;
            var paths = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries);
            var newPaths = paths.Where(p =>
                !string.Equals(p.Trim(), directory, StringComparison.OrdinalIgnoreCase));

            var newPath = string.Join(';', newPaths);
            Environment.SetEnvironmentVariable("PATH", newPath, target);

            // Also update current process PATH
            var processPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process) ?? string.Empty;
            var processPaths = processPath.Split(';', StringSplitOptions.RemoveEmptyEntries);
            var newProcessPaths = processPaths.Where(p =>
                !string.Equals(p.Trim(), directory, StringComparison.OrdinalIgnoreCase));
            Environment.SetEnvironmentVariable("PATH", string.Join(';', newProcessPaths), EnvironmentVariableTarget.Process);
        }
        catch (Exception ex)
        {
            _diagnostics?.Warn($"Failed to clean PATH: {ex.Message}");
        }
    }

    private void BroadcastEnvironmentChange()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            // Notify other processes about environment variable change
            // This is best effort - new processes will pick up the change
            const int HWND_BROADCAST = 0xffff;
            const int WM_SETTINGCHANGE = 0x1a;

            WindowsEnvironmentNotifier.SendMessageTimeout(
                new IntPtr(HWND_BROADCAST),
                WM_SETTINGCHANGE,
                IntPtr.Zero,
                "Environment",
                2, // SMTO_ABORTIFHUNG
                5000,
                out _);
        }
        catch (Exception ex)
        {
            _diagnostics?.Warn($"Failed to broadcast environment change: {ex.Message}");
        }
    }
}

internal static class UnixFilePermissions
{
    public static void MakeExecutable(string path, DiagnosticContext? diagnostics = null)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var current = File.GetUnixFileMode(path);
            File.SetUnixFileMode(path, current | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }
        catch (PlatformNotSupportedException)
        {
            diagnostics?.Warn("Filesystem does not support Unix permissions.");
        }
    }
}

internal static class WindowsEnvironmentNotifier
{
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        int msg,
        IntPtr wParam,
        string lParam,
        int flags,
        int timeout,
        out IntPtr result);
}

/// <summary>
/// Writes <c>.lnk</c> files. Source-generated COM, because the built-in <c>ComImport</c> kind
/// does not exist in the native build that ships.
/// </summary>
internal static partial class WindowsShortcut
{
    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");
    private const uint InProcessServer = 1;

    public static void Create(string shortcutPath, string targetPath, string workingDirectory, string description)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        CoCreateInstance(ShellLinkClass, IntPtr.Zero, InProcessServer, typeof(IShellLinkW).GUID, out var shell);
        shell.SetPath(targetPath);
        shell.SetWorkingDirectory(workingDirectory);
        shell.SetDescription(description);
        ((IPersistFile)shell).Save(shortcutPath, true);
        ((ComObject)(object)shell).FinalRelease();
    }

    [LibraryImport("ole32.dll")]
    [SupportedOSPlatform("windows")]
    private static partial void CoCreateInstance(
        in Guid classId,
        IntPtr outer,
        uint context,
        in Guid interfaceId,
        [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IShellLinkW>))] out IShellLinkW instance);

    // Methods are called by position, so the unused ones must stay. Their signatures are
    // simplified and not meant to be called.
    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    internal partial interface IShellLinkW
    {
        void GetPath(IntPtr file, int length, IntPtr findData, int flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription(IntPtr name, int length);
        void SetDescription(string name);
        void GetWorkingDirectory(IntPtr directory, int length);
        void SetWorkingDirectory(string directory);
        void GetArguments(IntPtr arguments, int length);
        void SetArguments(string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int command);
        void SetShowCmd(int command);
        void GetIconLocation(IntPtr path, int length, out int icon);
        void SetIconLocation(string path, int icon);
        void SetRelativePath(string path, int reserved);
        void Resolve(IntPtr window, int flags);
        void SetPath(string file);
    }

    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    internal partial interface IPersistFile
    {
        void GetClassID(out Guid classId);
        void IsDirty();
        void Load(string fileName, int mode);
        void Save(string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);
        void SaveCompleted(string fileName);
        void GetCurFile(out IntPtr fileName);
    }
}
