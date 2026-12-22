using System.IO.Compression;

namespace GhostBus.Core.Tests.Timetables;

/// <summary>
/// A temporary timetable file built from the small sample. Files can be replaced, or left out by
/// passing null.
/// </summary>
internal sealed class GtfsZip : IDisposable
{
    private static readonly string SampleFolder =
        System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "gtfs-small");

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ghostbus-");

    public GtfsZip(params (string File, string? Content)[] replacements)
    {
        var changed = replacements.ToDictionary(replacement => replacement.File, replacement => replacement.Content);
        using var zip = ZipFile.Open(Path, ZipArchiveMode.Create);
        foreach (var source in Directory.GetFiles(SampleFolder))
        {
            var name = System.IO.Path.GetFileName(source);
            var content = changed.TryGetValue(name, out var replaced) ? replaced : File.ReadAllText(source);
            if (content is not null)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
        }
    }

    public string Path => PathTo("timetable.zip");

    public string PathTo(string fileName) => System.IO.Path.Combine(_folder.FullName, fileName);

    public void Dispose() => _folder.Delete(recursive: true);
}
