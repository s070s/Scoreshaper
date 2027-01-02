using System.Globalization;
using System.Text;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>Counts stored songs: the answer for each song is kept under the text of the request, so the same question to a folder is only added up the next time.</summary>
public static class CountStore
{
    /// <summary>Raised when a count gives other numbers or its bytes change.</summary>
    private const int Version = 1;

    /// <param name="readNotes">Called only when the store does not know the answer.</param>
    public static CountTable Count(AnalysisStore store, SongStamp song, CountRequest request, Func<NoteTable> readNotes)
    {
        var kind = new StoreKind(TextOf(request));
        if (store.TryGet(song, kind) is { } known)
        {
            return Read(known, request);
        }

        var table = CountEngine.Count(readNotes(), request);
        store.Put(song, kind, Write(table));
        return table;
    }

    /// <summary>Everything a request asks for in one line: two requests with one text have the same answer.</summary>
    internal static string TextOf(CountRequest request)
    {
        static string List(IReadOnlyList<int>? values) => values is null ? "all" : string.Join(',', values);

        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"count/{Version}");
        foreach (var rule in request.Rules)
        {
            text.Append(CultureInfo.InvariantCulture, $";rule {rule.Property} {rule.NoteOffset} {rule.Grouping}");
        }

        foreach (var filter in request.Filters)
        {
            text.Append(CultureInfo.InvariantCulture, $";where {filter.Property} {filter.NoteOffset} {filter.Test} {List(filter.Values)}");
        }

        text.Append(CultureInfo.InvariantCulture, $";bars {request.Scope.FirstBar} to {request.Scope.LastBar};tracks {List(request.Scope.Tracks)};by {request.By}");
        return text.ToString();
    }

    private static byte[] Write(CountTable table)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8);
        var totals = table.Totals;
        writer.Write7BitEncodedInt64(totals.Notes);
        writer.Write7BitEncodedInt64(totals.Ticks);
        writer.Write7BitEncodedInt64(totals.WithoutValue);
        writer.Write7BitEncodedInt(totals.Bars);
        writer.Write(totals.Seconds);
        NoteTableBytes.WriteNames(writer, UsesNames(table.Request, NoteProperty.Track) ? table.Song.TrackNames : []);
        NoteTableBytes.WriteNames(writer, UsesNames(table.Request, NoteProperty.Section) ? table.Song.SectionNames : []);
        writer.Write7BitEncodedInt(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            foreach (int value in row.Values)
            {
                writer.Write(value);
            }

            writer.Write7BitEncodedInt64(row.Notes);
            writer.Write7BitEncodedInt64(row.Ticks);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static CountTable Read(byte[] bytes, CountRequest request)
    {
        using var reader = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
        var totals = new CountTotals(
            reader.Read7BitEncodedInt64(), reader.Read7BitEncodedInt64(), reader.Read7BitEncodedInt64(), reader.Read7BitEncodedInt(), reader.ReadDouble());
        var song = new NoteTableSong([], NoteTableBytes.ReadNames(reader), NoteTableBytes.ReadNames(reader));
        var rows = new CountRow[reader.Read7BitEncodedInt()];
        for (int index = 0; index < rows.Length; index++)
        {
            int[] values = [.. request.Rules.Select(_ => reader.ReadInt32())];
            rows[index] = new CountRow(values, reader.Read7BitEncodedInt64(), reader.Read7BitEncodedInt64());
        }

        return new CountTable(request, song, rows, totals);
    }

    private static bool UsesNames(CountRequest request, NoteProperty property) => request.Rules.Any(rule => rule.Property == property);
}
