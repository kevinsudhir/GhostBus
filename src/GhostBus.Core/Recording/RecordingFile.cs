using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace GhostBus.Core.Recording;

/// <summary>Saves snapshots as compressed JSON, one per line, so a long recording never has to fit in memory.</summary>
public static class RecordingFile
{
    public static async IAsyncEnumerable<FeedSnapshot> ReadAsync(
        string path, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await using var file = File.OpenRead(path);
        await using var unzipped = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(unzipped);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            yield return JsonSerializer.Deserialize<FeedSnapshot>(line, JsonSerializerOptions.Web)
                ?? throw new InvalidDataException("The recording contains an empty snapshot.");
        }
    }

    public static async Task WriteAsync(string path, IAsyncEnumerable<FeedSnapshot> snapshots, CancellationToken ct = default)
    {
        await using var file = File.Create(path);
        await using var zipped = new GZipStream(file, CompressionLevel.SmallestSize);
        await using var writer = new StreamWriter(zipped);
        await foreach (var snapshot in snapshots.WithCancellation(ct))
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(snapshot, JsonSerializerOptions.Web).AsMemory(), ct);
        }
    }
}
