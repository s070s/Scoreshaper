using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The grace notes that lead to notes: a tool that moves the sound of a note moves them along, whether or not they are selected.</summary>
internal static class GraceNotesBefore
{
    /// <summary>Why a tool that would move the first selected note away from its grace note does nothing.</summary>
    public const string FirstNoteHasOne = "The first selected note has a grace note before it: delete the grace note first.";

    /// <summary>The notes of the grace beats right before the beats of these notes, each once.</summary>
    public static List<Note> Of(IEnumerable<Note> notes) => notes.Select(note => note.Beat).Where(beat => beat.GraceType == GraceType.None).Distinct()
        .SelectMany(BeatsBefore)
        .SelectMany(grace => grace.Notes)
        .ToList();

    /// <summary>The grace beats right before the beat, the nearest first.</summary>
    public static IEnumerable<Beat> BeatsBefore(Beat beat) =>
        beat.Voice.Beats.Take((int)beat.Index).Reverse().TakeWhile(grace => grace.GraceType != GraceType.None);

    /// <summary>
    /// The items of a delete, with the grace notes that have nothing to lead to afterwards: the grace beats right before a beat that loses all its
    /// notes, and on a drum staff the small hits (flam) of a drum that is taken off a beat.
    /// </summary>
    public static List<SelectedItem> AddTo(Score score, IReadOnlyList<SelectedItem> items)
    {
        var all = items.ToList();
        foreach (var chosen in items.GroupBy(item => item.Position))
        {
            if (Selection.Find(score, chosen.Key) is not { GraceType: GraceType.None, Notes.Count: > 0 } beat)
            {
                continue;
            }

            var gone = chosen.Any(item => item.IsWholeBeat)
                ? beat.Notes.ToList()
                : chosen.Select(item => Selection.NoteByKey(beat, item.NoteKey!.Value)).OfType<Note>().Distinct().ToList();
            all.AddRange(BeatsBefore(beat).SelectMany(grace => GoingWith(grace, beat, gone, chosen.Key)));
        }

        return all.Distinct().ToList();
    }

    private static IEnumerable<SelectedItem> GoingWith(Beat grace, Beat main, List<Note> gone, BeatPosition mainPosition)
    {
        var position = mainPosition with { Beat = (int)grace.Index };
        if (gone.Count == main.Notes.Count)
        {
            return [new SelectedItem(position, null)];
        }

        if (!main.Voice.Bar.Staff.IsPercussion)
        {
            return [];
        }

        var drums = gone.Select(Selection.NoteKey).ToHashSet();
        return grace.Notes.Select(Selection.NoteKey).Where(drums.Contains).Select(key => new SelectedItem(position, key));
    }
}
