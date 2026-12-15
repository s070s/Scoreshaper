using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the commands share that change a drum hit into another drum of the same instrument (a hi-hat state, a rim shot): Guitar Pro keeps each as a drum of
/// the track's drum list, so a hit is pointed at that drum. A track whose list lacks the drum gets it from Guitar Pro's standard list; undo takes it out of the
/// list again, besides putting the beats back.
/// </summary>
public abstract class DrumVariantCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    private readonly List<(Track Track, InstrumentArticulation Drum)> addedDrums = [];

    public override EditResult Apply(Score score)
    {
        addedDrums.Clear();
        var result = base.Apply(score);
        if (!result.Success)
        {
            RemoveAddedDrums();
        }

        return result;
    }

    public override void Undo(Score score)
    {
        base.Undo(score);
        RemoveAddedDrums();
    }

    /// <summary>
    /// The place in the track's drum list of the first drum that <paramref name="matches"/>; a drum the list lacks is taken from <paramref name="standard"/>
    /// and added when writing (when only planning, the place it would get). Null when the list lacks it and there is no standard drum.
    /// </summary>
    protected int? PlaceOf(Track track, Func<InstrumentArticulation, bool> matches, InstrumentArticulation? standard, bool isWriting)
    {
        int index = track.PercussionArticulations.ToList().FindIndex(drum => matches(drum));
        if (index >= 0)
        {
            return index;
        }

        if (standard is null)
        {
            return null;
        }

        if (!isWriting)
        {
            return track.PercussionArticulations.Count;
        }

        track.PercussionArticulations.Add(standard);
        addedDrums.Add((track, standard));
        return track.PercussionArticulations.Count - 1;
    }

    /// <summary>True when another hit of the beat plays the drum at this place of the drum list already (a beat holds one hit for each drum).</summary>
    protected static bool IsTaken(Note hit, int place) => hit.Beat.Notes.Any(other => other != hit && (int)other.PercussionArticulation == place);

    private void RemoveAddedDrums()
    {
        foreach (var (track, drum) in addedDrums)
        {
            track.PercussionArticulations.Remove(drum);
        }

        addedDrums.Clear();
    }
}
