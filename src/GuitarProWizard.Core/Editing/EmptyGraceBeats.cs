using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A grace note that lost all its notes has nothing left to show: its beat goes (a rest is only a place in time, a grace note has none). The sound, volume or
/// pan change, text, chord name and syllable it carried go to the beat right behind it, unless that beat has one of the same kind. A command that takes such
/// beats out of the song keeps one of these, for its undo.
/// </summary>
internal sealed class EmptyGraceBeats
{
    private List<(Voice Voice, List<Beat> Beats)> oldVoices = [];
    private BeatSnapshot? snapshot;

    public static bool IsOne(Beat beat) => beat.GraceType != GraceType.None && beat.Notes.Count == 0;

    /// <summary>Takes every empty grace beat out of the staff of a copy (a new track or part), which needs no undo.</summary>
    public static void Drop(Staff staff) => Drop(staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats));

    /// <summary>Takes out those of the beats that are empty grace beats. The caller finishes the bars.</summary>
    public static void Drop(IEnumerable<Beat> beats)
    {
        foreach (var grace in beats.Where(IsOne).ToList())
        {
            Remove(grace);
        }
    }

    /// <summary>As <see cref="Drop(IEnumerable{Beat})"/>, keeping what <see cref="PutBack"/> needs; returns the 0-based indexes of the changed bars.</summary>
    public IReadOnlyList<int> TakeOut(IEnumerable<Beat> beats)
    {
        var graces = beats.Where(IsOne).Distinct().ToList();
        var voices = graces.Select(grace => grace.Voice).Distinct().ToList();
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats));
        oldVoices = voices.Select(voice => (voice, voice.Beats.ToList())).ToList();
        Drop(graces);
        FinishBars();
        return snapshot.BarIndexes;
    }

    public void PutBack()
    {
        foreach (var (voice, beats) in oldVoices)
        {
            voice.Beats.Clear();
            foreach (var beat in beats)
            {
                voice.Beats.Add(beat);
            }

            RhythmCommand.Renumber(voice, 0);
        }

        snapshot?.Restore();
        FinishBars();
        oldVoices = [];
        snapshot = null;
    }

    private void FinishBars()
    {
        var bars = oldVoices.Select(entry => entry.Voice.Bar).Distinct().ToList();
        if (bars.Count == 0)
        {
            return;
        }

        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    private static void Remove(Beat grace)
    {
        var voice = grace.Voice;
        int index = voice.Beats.IndexOf(grace);
        if (voice.Beats.ElementAtOrDefault(index + 1) is { } behind)
        {
            HandOver(grace, behind);
        }

        voice.Beats.RemoveAt(index);
        RhythmCommand.Renumber(voice, index);
    }

    private static void HandOver(Beat grace, Beat behind)
    {
        behind.Text = string.IsNullOrEmpty(behind.Text) ? grace.Text : behind.Text;
        behind.ChordId ??= grace.ChordId;
        behind.Lyrics ??= grace.Lyrics;
        var missing = grace.Automations.Where(change => behind.Automations.All(own => own.Type != change.Type)).ToList();
        missing.ForEach(behind.Automations.Add);
    }
}
