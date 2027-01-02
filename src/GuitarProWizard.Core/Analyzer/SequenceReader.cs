namespace GuitarProWizard.Core.Analyzer;

/// <summary>What a track is read as when it is asked what follows what.</summary>
public enum SequenceKind
{
    Pitch,

    /// <summary>The steps between the notes: the same melody in another key is the same.</summary>
    Interval,

    /// <summary>The time from one start to the next.</summary>
    Rhythm,

    /// <summary>The chords of the song map, each once until the next one comes.</summary>
    Chord,
}

/// <summary>Symbols that follow each other without a longer rest, and for each one the row of the table it comes from.</summary>
public sealed record SymbolLine(int Track, IReadOnlyList<int> Symbols, IReadOnlyList<int> Rows);

/// <summary>Turns the tracks of a song into lines of symbols. A chord counts with its highest note; a rest of a bar or more starts a new line.</summary>
public static class SequenceReader
{
    // A note of a tuplet can be a tick longer or shorter than the next one.
    private const int RoundingTicks = 2;

    public static List<SymbolLine> Read(NoteTable table, SequenceKind kind, IReadOnlyList<int>? tracks = null)
    {
        var lines = new List<SymbolLine>();
        var line = new List<TrackStart>();
        foreach (var start in TrackStarts.Read(table))
        {
            if (start.BeginsLine)
            {
                AddLine(table, kind, line, lines);
                line.Clear();
            }

            bool isAsked = tracks is null || tracks.Contains(table.Value(NoteProperty.Track, start.First));
            if (isAsked)
            {
                line.Add(start);
            }
        }

        AddLine(table, kind, line, lines);
        return lines;
    }

    private static void AddLine(NoteTable table, SequenceKind kind, List<TrackStart> line, List<SymbolLine> lines)
    {
        var found = kind switch
        {
            SequenceKind.Pitch => Pitches(table, line),
            SequenceKind.Interval => Intervals(Pitches(table, line)),
            SequenceKind.Rhythm => Rhythm(table, line),
            _ => Chords(table, line),
        };
        if (found.Count > 0)
        {
            int track = table.Value(NoteProperty.Track, line[0].First);
            lines.Add(new SymbolLine(track, [.. found.Select(symbol => symbol.Symbol)], [.. found.Select(symbol => symbol.Row)]));
        }
    }

    /// <summary>Muted notes and drums have no pitch and are passed over.</summary>
    private static List<(int Symbol, int Row)> Pitches(NoteTable table, List<TrackStart> line) =>
        [.. line.Select(start => (table.Value(NoteProperty.Pitch, start.Highest), start.Highest)).Where(symbol => symbol.Item1 != NoteTable.None)];

    private static List<(int Symbol, int Row)> Intervals(List<(int Symbol, int Row)> pitches) =>
        [.. pitches.Skip(1).Select((pitch, index) => (pitch.Symbol - pitches[index].Symbol, pitch.Row))];

    /// <summary>The last note of a line has no start behind it and counts with its own length.</summary>
    private static List<(int Symbol, int Row)> Rhythm(NoteTable table, List<TrackStart> line)
    {
        var symbols = new List<(int, int)>(line.Count);
        for (int index = 0; index < line.Count; index++)
        {
            int row = line[index].Highest;
            int ticks = index + 1 < line.Count
                ? table.Value(NoteProperty.Start, line[index + 1].First) - table.Value(NoteProperty.Start, row)
                : table.Value(NoteProperty.Length, row);
            symbols.Add((RhythmSymbol(ticks), row));
        }

        return symbols;
    }

    /// <summary>The note value when the time is one, else the ticks.</summary>
    private static int RhythmSymbol(int ticks)
    {
        int value = CountGroups.StepOf(CountGrouping.NoteValue, ticks);
        return Math.Abs(value - ticks) <= RoundingTicks ? value : ticks;
    }

    private static List<(int Symbol, int Row)> Chords(NoteTable table, List<TrackStart> line)
    {
        var symbols = new List<(int Symbol, int Row)>();
        foreach (var start in line)
        {
            int root = table.Value(NoteProperty.ChordRoot, start.Highest);
            if (root == NoteTable.None)
            {
                continue;
            }

            int symbol = ChordSymbol(root, table.Value(NoteProperty.ChordKind, start.Highest));
            if (symbols.Count == 0 || symbols[^1].Symbol != symbol)
            {
                symbols.Add((symbol, start.Highest));
            }
        }

        return symbols;
    }

    private static int ChordSymbol(int root, int kind) => (kind * Music.MusicLimits.SemitonesPerOctave) + root;

    /// <summary>The words of a symbol: "C4", "+3", "1/8" or "Am".</summary>
    public static string TextOf(SequenceKind kind, int symbol, bool useFlats = false) => kind switch
    {
        SequenceKind.Pitch => PropertyText.ValueOf(NoteProperty.Pitch, symbol, NoteTableSong.Empty, useFlats: useFlats),
        SequenceKind.Interval => PropertyText.ValueOf(NoteProperty.Interval, symbol, NoteTableSong.Empty),
        SequenceKind.Rhythm => PropertyText.ValueOf(NoteProperty.Length, symbol, NoteTableSong.Empty),
        _ => PropertyText.ValueOf(NoteProperty.ChordRoot, symbol % Music.MusicLimits.SemitonesPerOctave, NoteTableSong.Empty, useFlats: useFlats)
            + NoteTable.ChordKinds[symbol / Music.MusicLimits.SemitonesPerOctave].Suffix,
    };
}
