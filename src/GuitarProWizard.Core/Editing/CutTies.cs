using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The ties that cross an edge of some bars, taken off before these bars are deleted or other bars go in there: the later note keeps its string and fret
/// and is struck again. Undo gives back the ties and the exact MIDI values, which taking a tie off clears.
/// </summary>
internal sealed class CutTies
{
    private readonly List<Cut> cuts;
    private readonly Dictionary<Note, NotePerformance?> valuesBefore;

    private CutTies(List<Cut> cuts, Dictionary<Note, NotePerformance?> valuesBefore)
    {
        this.cuts = cuts;
        this.valuesBefore = valuesBefore;
    }

    /// <summary>Takes off the ties that cross an edge of the bars, as <see cref="BarLayout.TiesCut"/> finds them.</summary>
    public static CutTies Release(Score score, int first, int last)
    {
        // A new bar also parts a note from one it is held from over rest bars; deleted bars only bring these two nearer to each other.
        bool isInsert = last < first;
        var cuts = BarLayout.TiesCut(score, first, last, isInsert ? NoteLinks.ReachInBars : 1)
            .Select(note => new Cut(note, note.TieOrigin, note.TieOrigin?.TieDestination, SkipRules.FirstOfTie(note))).ToList();
        // All values before the first cut: a cut clears the exact length of the first note of the tie.
        var values = cuts.SelectMany(cut => new[] { cut.First, cut.Origin, cut.Note }.OfType<Note>()).Distinct().ToDictionary(note => note, NotePerformances.Get);
        cuts.ForEach(cut => TieRelease.ReleaseFromBefore(cut.Note));
        return new CutTies(cuts, values);
    }

    /// <summary>"" when nothing was cut, else how many held notes were and in which tracks; <paramref name="where"/> ends "… was cut".</summary>
    public string Sentence(string where)
    {
        // One note held over both edges is one held note.
        var held = cuts.DistinctBy(cut => cut.First).Select(cut => cut.Note).ToList();
        if (held.Count == 0)
        {
            return "";
        }

        string what = held.Count == 1 ? "1 held note was" : $"{held.Count} held notes were";
        return $"{what} cut {where} ({TrackNames(held)}).";
    }

    /// <summary>The names of the tracks of the notes, in the tracks' order, each once.</summary>
    public static string TrackNames(IEnumerable<Note> notes)
    {
        var tracks = notes.Select(note => note.Beat.Voice.Bar.Staff.Track).Distinct().OrderBy(track => track.Index);
        return string.Join(", ", tracks.Select(track => string.IsNullOrWhiteSpace(track.Name) ? $"Track {track.Index + 1}" : track.Name));
    }

    /// <summary>For a note that is tied to this note's copy now: a note whose tie was cut is held again, with the values it had.</summary>
    public void HoldAgain()
    {
        foreach (var cut in cuts)
        {
            cut.Note.IsTieDestination = true;
            NotePerformances.Set(cut.Note, valuesBefore[cut.Note]);
        }
    }

    /// <summary>The first notes of the ties that were cut, each with the values it had before.</summary>
    public IEnumerable<(Note First, NotePerformance? Values)> FirstNotes => cuts.Select(cut => (cut.First, valuesBefore[cut.First]));

    /// <summary>Puts the ties and the values back. The bars need finishing afterwards.</summary>
    public void Undo()
    {
        foreach (var cut in cuts)
        {
            cut.Note.IsTieDestination = true;
            cut.Note.TieOrigin = cut.Origin;
            if (cut.Origin is not null)
            {
                cut.Origin.TieDestination = cut.OriginDestination;
            }
        }

        foreach (var (note, values) in valuesBefore)
        {
            NotePerformances.Set(note, values);
        }
    }

    private sealed record Cut(Note Note, Note? Origin, Note? OriginDestination, Note First);
}
