using GodotManager.Commands;
using GodotManager.Domain;
using GodotManager.Services;
using System.Text.Json.Serialization;

namespace GodotManager.Infrastructure;

/// <summary>
/// The files godman keeps (registry, release cache, update check). Generated at build time: the published
/// app is trimmed, and the reflection-based serializer would lose members there.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(InstallRegistry))]
[JsonSerializable(typeof(List<GodotRelease>))]
[JsonSerializable(typeof(UpdateChecker.State))]
internal sealed partial class GodmanFileJson : JsonSerializerContext;

/// <summary>Everything else: payloads for elevated runs, download sidecars, GitHub responses.</summary>
[JsonSerializable(typeof(ElevatedInstallPayload))]
[JsonSerializable(typeof(ElevatedActivatePayloadDto))]
[JsonSerializable(typeof(ElevatedDeactivatePayloadDto))]
[JsonSerializable(typeof(ElevatedRemovePayloadDto))]
[JsonSerializable(typeof(ElevatedCleanPayload))]
[JsonSerializable(typeof(DownloadCacheMeta))]
[JsonSerializable(typeof(List<GodotVersionFetcher.GitHubRelease>))]
internal sealed partial class GodmanJson : JsonSerializerContext;
