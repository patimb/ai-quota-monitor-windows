using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

internal sealed record AtlasProject(string Group, string Name, string Status, string Activity, string Next, string Evidence);
internal sealed record AtlasRegistry(int Schema, DateTimeOffset ObservedAt, AtlasProject[] Projects,
    DateTimeOffset? ActivityProofAt = null);
internal sealed record HermesEntry(string Name, string State, bool HasResult);
internal sealed record HermesOverview(DateTimeOffset ObservedAt, string Version, bool Connected, string PolicyMode,
    HermesEntry[] Agents, HermesEntry[] Missions);

internal static class ControlCenterStorage
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static readonly TimeSpan AtlasLifetime = TimeSpan.FromHours(30);
    internal static readonly TimeSpan HermesLifetime = TimeSpan.FromSeconds(35);
    private const int SizeLimit = 1024 * 1024;
    private static string DirectoryPath => Path.Combine(AppPaths.Data, "control-center");
    private static string HermesPath => Path.Combine(DirectoryPath, "hermes-cache.json");

    public static async Task<AtlasRegistry?> ReadAtlasAsync(CancellationToken token)
    {
        var value = await ReadAsync<AtlasRegistry>(Path.Combine(DirectoryPath, "atlas-registry.json"), token);
        return value is { Schema: 1, Projects.Length: > 0 and <= 200 } && value.ObservedAt != default &&
            value.Projects.All(p => p is not null && !string.IsNullOrWhiteSpace(p.Name)) ? value : null;
    }

    public static async Task<HermesOverview?> ReadHermesAsync(CancellationToken token)
    {
        var value = await ReadAsync<HermesOverview>(HermesPath, token);
        return value is { Agents: not null, Missions: not null } && value.ObservedAt != default ? value : null;
    }

    private static async Task<T?> ReadAsync<T>(string path, CancellationToken token) where T : class
    {
        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return file.Length <= SizeLimit ? await JsonSerializer.DeserializeAsync<T>(file, Json, token) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static async Task SaveHermesAsync(HermesOverview value, CancellationToken token)
    {
        var temp = HermesPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            // The cache only contains names, states, dates and result-presence flags.
            await File.WriteAllBytesAsync(temp, JsonSerializer.SerializeToUtf8Bytes(value, Json), token);
            File.Move(temp, HermesPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
