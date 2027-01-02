using GodotManager.Commands;
using GodotManager.Config;
using System.Text;
using System.Text.Json;

namespace GodotManager.Services;

internal sealed record UpdateOffer(string Current, string Latest, UpdateCommand Command);

/// <summary>
/// Looks for a newer godman at most once a week. Everything here fails silently: an update
/// notice is never worth an error, and the TUI owns the screen while this runs.
/// </summary>
internal sealed class UpdateChecker(AppPaths paths, HttpClient httpClient)
{
    internal const string OffSwitch = "GODMAN_NO_UPDATE_CHECK";

    /// <summary>
    /// A file with nothing but the version, uploaded by release.yml. A release asset because
    /// GitHub shows its download total, the only usage number godman has. README discloses it.
    /// </summary>
    internal const string Source =
        "https://github.com/jame581/GodotManager/releases/latest/download/godman-version.txt";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromDays(7);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromDays(1);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed record State
    {
        public DateTimeOffset? NextCheck { get; init; }
        public string? Latest { get; init; }
        public string? Skipped { get; init; }
        public DateTimeOffset? RemindAt { get; init; }
    }

    private readonly string _file = Path.Combine(paths.ConfigDirectory, "update-check.json");

    internal string Current { get; init; } = VersionCommand.GodmanVersion;
    internal Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.Now;
    internal Func<string, string?> Variable { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>Also off on CI machines: they would only inflate the download total.</summary>
    internal bool Enabled =>
        Variable(OffSwitch) is null or "" or "0" && string.IsNullOrEmpty(Variable("CI"));

    /// <summary>The update to tell the user about now, or null.</summary>
    public async Task<UpdateOffer?> CheckAsync(CancellationToken cancellationToken = default)
    {
        if (!Enabled)
        {
            return null;
        }

        var now = Clock();
        var state = Load();
        if (!IsAhead(state.NextCheck, now))
        {
            // Saved before the request: without a working file every start would fetch again.
            state = state with { NextCheck = now + RetryInterval };
            if (!Save(state))
            {
                return null;
            }

            if (await FetchLatestAsync(cancellationToken) is { } latest)
            {
                state = state with { Latest = latest, NextCheck = now + CheckInterval };
                Save(state);
            }
        }

        return Parse(state.Latest) is { } found && found > Parse(Current)
            && state.Latest != state.Skipped && !IsAhead(state.RemindAt, now)
            ? new UpdateOffer(Current, state.Latest!, UpdateCommand.ForThisInstall())
            : null;
    }

    public void Skip(UpdateOffer offer) => Save(Load() with { Skipped = offer.Latest });

    public void RemindTomorrow() => Save(Load() with { RemindAt = new DateTimeOffset(Clock().Date.AddDays(1), Clock().Offset) });

    /// <summary>A time further away than any interval means the clock was wrong when it was saved.</summary>
    private static bool IsAhead(DateTimeOffset? time, DateTimeOffset now) => time > now && time <= now + CheckInterval;

    private async Task<string?> FetchLatestAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(Timeout);
            using var response = await httpClient.GetAsync(Source, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            var buffer = new byte[32];
            var length = await body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, limit.Token);
            return Parse(Encoding.ASCII.GetString(buffer, 0, length).Trim())?.ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Version? Parse(string? text) =>
        Version.TryParse(text, out var version) && version is { Build: >= 0, Revision: -1 } ? version : null;

    private State Load()
    {
        try
        {
            return JsonSerializer.Deserialize<State>(File.ReadAllText(_file), JsonOptions) ?? new State();
        }
        catch (Exception)
        {
            return new State();
        }
    }

    private bool Save(State state)
    {
        try
        {
            File.WriteAllText(_file, JsonSerializer.Serialize(state, JsonOptions));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
