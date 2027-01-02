using GodotManager.Commands;
using GodotManager.Config;
using GodotManager.Infrastructure;
using GodotManager.Services;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

var diagnostics = new DiagnosticContext();

var services = new ServiceCollection();
services.AddSingleton(diagnostics);
services.AddSingleton<AppPaths>();
services.AddSingleton<RegistryService>();
services.AddSingleton<EnvironmentService>();
services.AddSingleton<DownloadService>();
services.AddSingleton<InstallerService>();
// HttpClient's default 100s timeout applies to the whole body read under
// ResponseHeadersRead, not just the headers -- a 70+ MB archive would need
// sustained ~700 KB/s just to avoid it timing out mid-download. Now that
// DownloadService resumes partial transfers, there is no reason to time out an
// otherwise-healthy slow connection instead of letting it finish.
services.AddSingleton(new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
services.AddSingleton<GodotDownloadUrlBuilder>();
services.AddSingleton<GodotVersionFetcher>();
services.AddSingleton<UpdateChecker>();

var registrar = new TypeRegistrar(services);
var app = CreateApp(registrar);

app.Configure(config =>
{
    config.SetInterceptor(new VerboseInterceptor(diagnostics));
    config.SetApplicationName("godman");
    config.SetApplicationVersion(VersionCommand.GodmanVersion);

    config.AddExample("list");
    config.AddExample("install", "--version", "4.5.1", "--edition", "Standard", "--activate");
    config.AddExample("activate", "<id>", "--verbose");

    config.AddCommand<ListCommand>("list").WithDescription("List registered installs");
    config.AddCommand<FetchCommand>("fetch").WithDescription("Browse available Godot versions from GitHub");
    config.AddCommand<InstallCommand>("install").WithDescription("Download or import an archive and register it");
    config.AddCommand<ElevatedInstallCommand>("install-elevated")
        .WithDescription("Install with elevated privileges (internal)")
        .IsHidden();
    config.AddCommand<ElevatedActivateCommand>("activate-elevated")
        .WithDescription("Activate with elevated privileges (internal)")
        .IsHidden();
    config.AddCommand<ElevatedCleanCommand>("clean-elevated")
        .WithDescription("Clean with elevated privileges (internal)")
        .IsHidden();
    config.AddCommand<ElevatedRemoveCommand>("remove-elevated")
        .WithDescription("Remove with elevated privileges (internal)")
        .IsHidden();
    config.AddCommand<ElevatedDeactivateCommand>("deactivate-elevated")
        .WithDescription("Deactivate with elevated privileges (internal)")
        .IsHidden();
    config.AddCommand<ActivateCommand>("activate").WithDescription("Activate a registered install");
    config.AddCommand<DeactivateCommand>("deactivate").WithDescription("Deactivate the current active install");
    config.AddCommand<RemoveCommand>("remove").WithDescription("Remove a registered install");
    config.AddCommand<DoctorCommand>("doctor").WithDescription("Check registry and environment setup");
    config.AddCommand<VersionCommand>("version").WithDescription("Show godman, runtime and OS versions");
    config.AddCommand<TuiCommand>("tui").WithDescription("Launch interactive TUI");
    config.AddCommand<CleanCommand>("clean").WithDescription("Remove godman installs, shims, launcher entries, and config");

});


try
{
    return app.Run(args);
}
catch (CommandRuntimeException ex)
{
    AnsiConsole.MarkupLineInterpolated($"[red]{ex.Message}[/]");
    return -1;
}
catch (GodmanException ex)
{
    return GodmanExceptionRenderer.Render("error:", ex);
}
catch (System.Exception ex)
{
    AnsiConsole.WriteException(ex, ExceptionFormats.ShortenEverything | ExceptionFormats.ShowLinks);
    return -1;
}

// TrimMode=partial keeps this assembly and Spectre.Console.Cli whole (see the csproj), and
// GodotManager.AppTests runs the commands in the native build.
[UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Checked by GodotManager.AppTests.")]
static CommandApp CreateApp(ITypeRegistrar registrar) => new(registrar);
