using System.Globalization;
using System.IO.Compression;
using CsvHelper;

namespace GhostBus.Core.Timetables;

/// <summary>
/// Reads one file of a GTFS timetable a row at a time. National files have tens of millions
/// of rows, so they are never loaded whole.
/// </summary>
internal sealed class GtfsTable : IDisposable
{
    private static readonly CsvReaderOptions Options = new() { Separator = ',', PoolStrings = true };

    private readonly string _fileName;
    private readonly CsvReader _reader;

    private GtfsTable(string fileName, Stream content)
    {
        _fileName = fileName;
        _reader = CsvReader.Create(content, Options);
        _reader.ReadHeader();
    }

    public IEnumerable<string> Header => _reader.Headers;

    /// <summary>The current row exactly as it appears in the file, without its line break.</summary>
    public ReadOnlySpan<byte> RawRow => _reader.RawRecord;

    public static GtfsTable Open(ZipArchive archive, string fileName) =>
        OpenIfPresent(archive, fileName)
        ?? throw new InvalidDataException($"The timetable has no {fileName} file.");

    public static GtfsTable? OpenIfPresent(ZipArchive archive, string fileName) =>
        archive.GetEntry(fileName) is { } entry ? new GtfsTable(fileName, entry.Open()) : null;

    public bool Read() => _reader.Read();

    /// <summary>The position of a column that must exist.</summary>
    public int Required(string column) =>
        _reader.TryGetFieldIndex(column, out var index)
            ? index
            : throw new InvalidDataException($"{_fileName} has no {column} column.");

    /// <summary>The position of a column that may be missing, in which case its values are empty.</summary>
    public int Optional(string column) => _reader.TryGetFieldIndex(column, out var index) ? index : -1;

    public string Text(int column) => column >= 0 ? _reader.GetString(column) : "";

    public int Integer(int column) =>
        int.TryParse(Text(column), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Unreadable(column);

    public DateOnly Date(int column) =>
        DateOnly.TryParseExact(Text(column), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : throw Unreadable(column);

    public double? Number(int column) =>
        double.TryParse(Text(column), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    public void Dispose() => _reader.Dispose();

    private InvalidDataException Unreadable(int column) =>
        new($"{_fileName} row {_reader.RowNumber}: '{Text(column)}' is not a valid {Header.ElementAt(column)}.");
}
