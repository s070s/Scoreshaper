using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Editing;

/// <summary>A named choice of whole tracks of a song, for showing and for printing (see <see cref="SongParts"/>).</summary>
public sealed class SongPart(string name, IEnumerable<Track> tracks)
{
    public string Name { get; internal set; } = name;

    public List<Track> Tracks { get; } = [.. tracks];
}

/// <summary>
/// The parts of a song: a saved choice of tracks and a name, shown one at a time (View menu, Part) and printed with the name in the heading. Every song has
/// the part "All tracks" (<see cref="AllTracksName"/>): it is every track of the song, it is not listed here, and it cannot be renamed or deleted. A Guitar Pro
/// file has no room for parts (the probe of TRK-016 finds no field for them), so a save keeps them beside the file in song-parts.json (<see cref="PartStore"/>),
/// like the pitch ranges, and opening the file reads them again. Every method that changes a part returns "" when it worked, else the sentence that says why not.
/// </summary>
public static class SongParts
{
    public const string AllTracksName = "All tracks";
    public const int MostNameCharacters = 60;

    private static readonly ConditionalWeakTable<Score, List<SongPart>> Table = [];

    private static PartStore? store;

    /// <summary>The parts kept for saved files. Tests give it a folder of their own.</summary>
    public static PartStore Store
    {
        get => store ??= new PartStore();
        set => store = value;
    }

    /// <summary>The parts of the song, in the order they were made (without All tracks).</summary>
    public static IReadOnlyList<SongPart> Of(Score score) => Table.GetOrCreateValue(score);

    /// <summary>"" when the name can be used for a part (not this one itself), else why not.</summary>
    public static string NameProblem(Score score, string name, SongPart? renamed = null)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return "Type a name for the part.";
        }

        if (trimmed.Length > MostNameCharacters)
        {
            return $"A part name has at most {MostNameCharacters} characters.";
        }

        bool isTaken = trimmed.Equals(AllTracksName, StringComparison.OrdinalIgnoreCase)
            || Of(score).Any(part => part != renamed && part.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        return isTaken ? $"There is a part named \"{trimmed}\" already." : "";
    }

    /// <summary>Makes a part with every track of the song (tick tracks off afterwards).</summary>
    public static string Add(Score score, string name, out SongPart? added)
    {
        added = null;
        string problem = NameProblem(score, name);
        if (problem.Length > 0)
        {
            return problem;
        }

        added = new SongPart(name.Trim(), score.Tracks);
        Table.GetOrCreateValue(score).Add(added);
        return "";
    }

    public static string Rename(Score score, SongPart part, string name)
    {
        string problem = NameProblem(score, name, part);
        if (problem.Length == 0)
        {
            part.Name = name.Trim();
        }

        return problem;
    }

    /// <summary>A copy of the part under this name, or "&lt;name&gt; copy" when the name is empty.</summary>
    public static string Duplicate(Score score, SongPart part, string name, out SongPart? added)
    {
        added = null;
        string problem = NameProblem(score, name.Trim().Length > 0 ? name : part.Name + " copy");
        if (problem.Length > 0)
        {
            return problem;
        }

        added = new SongPart(name.Trim().Length > 0 ? name.Trim() : part.Name + " copy", part.Tracks);
        Table.GetOrCreateValue(score).Add(added);
        return "";
    }

    public static void Delete(Score score, SongPart part) => Table.GetOrCreateValue(score).Remove(part);

    /// <summary>Puts a track in the part or takes it out; the last track of a part stays (a part with no track is deleted instead).</summary>
    public static string SetTrack(SongPart part, Track track, bool isIn)
    {
        if (isIn && !part.Tracks.Contains(track))
        {
            part.Tracks.Add(track);
            return "";
        }

        if (!isIn && part.Tracks.Contains(track))
        {
            if (part.Tracks.Count == 1)
            {
                return "A part needs at least one track. Delete the part to remove it.";
            }

            part.Tracks.Remove(track);
        }

        return "";
    }

    /// <summary>The song's track numbers (0-based, in song order) of the part; null is All tracks.</summary>
    public static IReadOnlyList<int> IndexesOf(Score score, SongPart? part) =>
        part is null
            ? [.. Enumerable.Range(0, score.Tracks.Count)]
            : [.. score.Tracks.Select((track, index) => (track, index)).Where(pair => part.Tracks.Contains(pair.track)).Select(pair => pair.index)];

    /// <summary>The part whose tracks are exactly these ones (the first when several match); null when none does, or when they are all the tracks (that is All tracks).</summary>
    public static SongPart? PartShowing(Score score, IReadOnlyList<int> shownTracks) =>
        Of(score).FirstOrDefault(part => IndexesOf(score, part).Order().SequenceEqual(shownTracks.Order()));

    /// <summary>
    /// After tracks left the song: they leave their parts, and a part left with no track is deleted. Returns one plain sentence per deleted part (none when
    /// every part still has a track).
    /// </summary>
    public static IReadOnlyList<string> DropGoneTracks(Score score)
    {
        var notes = new List<string>();
        foreach (var part in Of(score).ToList())
        {
            part.Tracks.RemoveAll(track => !score.Tracks.Contains(track));
            if (part.Tracks.Count == 0)
            {
                Delete(score, part);
                notes.Add($"The part \"{part.Name}\" had no track left, so it was deleted.");
            }
        }

        return notes;
    }

    /// <summary>The parts with their tracks as they are now, for a command that deletes tracks to give back with <see cref="Restore"/> on undo.</summary>
    internal static IReadOnlyList<(SongPart Part, List<Track> Tracks)> Snapshot(Score score) =>
        [.. Of(score).Select(part => (part, part.Tracks.ToList()))];

    /// <summary>Puts the parts of a <see cref="Snapshot"/> back, in their order, each with the tracks it had.</summary>
    internal static void Restore(Score score, IReadOnlyList<(SongPart Part, List<Track> Tracks)> snapshot)
    {
        var parts = Table.GetOrCreateValue(score);
        parts.Clear();
        foreach (var (part, tracks) in snapshot)
        {
            part.Tracks.Clear();
            part.Tracks.AddRange(tracks);
            parts.Add(part);
        }
    }

    /// <summary>The Guitar Pro bytes of the song with only the tracks of the part (null is All tracks), and only the bars <paramref name="bars"/> (1-based, first to last; null is every bar): what a print or PDF of the part is made from.</summary>
    public static byte[] PrintableBytes(Score score, SongPart? part, (int First, int Last)? bars = null)
    {
        var copy = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        var indexes = IndexesOf(score, part).ToHashSet();
        TrackListEditor.KeepTracks(copy, indexes.Contains, TrackOperationKind.KeepOnly);
        if (bars is { } span)
        {
            double tempoAtStart = TempoBefore(copy, span.First - 1);
            string problem = NewPart.KeepBars(copy, span.First - 1, span.Last - 1);
            if (problem.Length > 0)
            {
                throw new InvalidOperationException(problem);
            }

            KeepTempo(copy, tempoAtStart);
        }

        return GuitarProWriter.ToBytes(copy);
    }

    /// <summary>The tempo in effect where the bar starts (the song's tempo, changed by every tempo mark of the bars before it).</summary>
    private static double TempoBefore(Score score, int barIndex)
    {
        double tempo = score.Tempo;
        foreach (var masterBar in score.MasterBars.Take(barIndex))
        {
            tempo = BarInfoReader.TempoAtEnd(masterBar) ?? tempo;
        }

        return tempo;
    }

    /// <summary>Cutting away the first bars takes their tempo mark with them, so the first kept bar gets the tempo it started with (unless it sets one itself).</summary>
    private static void KeepTempo(Score score, double tempo)
    {
        var first = score.MasterBars[0];
        if (BarInfoReader.TempoSetAtStart(first) is null)
        {
            first.TempoAutomations.Insert(0, new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = 0, IsLinear = false });
        }
    }

    /// <summary>The heading of the printed sheet of the part: the song's title and the part's name under it.</summary>
    public static SheetHeading PrintedHeading(Score score, SongPart? part) =>
        new(string.IsNullOrWhiteSpace(score.Title) ? "Untitled" : score.Title.Trim(), part?.Name ?? AllTracksName, "");

    /// <summary>
    /// The printed sheet (PDF) of the part: only its tracks, and its name on the first page under the song's title, as the sheets show a part. With
    /// <paramref name="bars"/> (1-based, first to last) only those bars are printed, numbered as the song numbers them.
    /// </summary>
    public static SheetFile PrintedSheet(Score score, SongPart? part, SheetSettings sheet, (int First, int Last)? bars = null)
    {
        var songBars = bars is { } span ? Enumerable.Range(span.First, span.Last - span.First + 1).ToList() : null;
        // The part's bytes lose the session's choice of bars per line, so it is read here from the open song.
        return SheetWriter.Make(PrintableBytes(score, part, bars), PrintedHeading(score, part), BarsPerLineChoice.Apply(score, sheet), songBars: songBars);
    }
}
