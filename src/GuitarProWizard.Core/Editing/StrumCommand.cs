using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a strum does to the brush of a chord.</summary>
public enum StrumDirection
{
    /// <summary>The brush stays as it is.</summary>
    Keep,

    /// <summary>Downstroke: the lowest string sounds first.</summary>
    Down,

    /// <summary>Upstroke: the highest string sounds first.</summary>
    Up,

    /// <summary>No brush: the notes sound together.</summary>
    None,
}

/// <summary>What a strum does to Let Ring.</summary>
public enum LetRingChoice
{
    Leave,
    On,
    Off,
}

/// <summary>What a strum sets on the chord: the direction of the brush, how far apart its notes sound (in ticks; a quarter note is 960), and Let Ring.</summary>
public sealed record StrumSettings(StrumDirection Direction, int SpeedTicks, LetRingChoice LetRing)
{
    public const int FastTicks = 60;
    public const int MediumTicks = 120;
    public const int SlowTicks = 240;
    public const int VerySlowTicks = 480;

    /// <summary>Sets the beat's brush and Let Ring as these settings say. A brush needs a chord; a beat with one note only takes Let Ring.</summary>
    internal void Write(Beat beat)
    {
        if (Direction != StrumDirection.Keep && beat.Notes.Count > 1)
        {
            beat.BrushType = Direction switch
            {
                StrumDirection.Down => BrushType.BrushDown,
                StrumDirection.Up => BrushType.BrushUp,
                _ => BrushType.None,
            };
            beat.BrushDuration = Direction == StrumDirection.None ? 0 : SpeedTicks;
        }

        if (LetRing != LetRingChoice.Leave)
        {
            bool isOn = LetRing == LetRingChoice.On;
            beat.IsLetRing = isOn;
            foreach (var note in beat.Notes)
            {
                note.IsLetRing = isOn;
            }
        }
    }
}

/// <summary>
/// Sets the strum of the selected beats: an upstroke or downstroke brush with its speed (Guitar Pro's brush, saved with the song; the MIDI file plays the
/// notes of the chord one after the other), or no brush, and Let Ring on or off. A beat with one note takes only Let Ring; a rest is left. Nothing is
/// written when no selected beat changes.
/// </summary>
public sealed class StrumCommand(IReadOnlyList<SelectedItem> items, StrumSettings settings) : IEditCommand
{
    private BeatSnapshot? snapshot;

    public string Description => "Strum";

    public EditResult Apply(Score score)
    {
        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(score, items, beats);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var changed = beats.Where(beat => beat.Notes.Count > 0 && Changes(beat)).ToList();
        if (changed.Count == 0)
        {
            return EditResult.Refused("Nothing changes: the selected beats have this strum already, or have no chord.");
        }

        snapshot = BeatSnapshot.Take(changed);
        changed.ForEach(settings.Write);
        return BarRules.FinishAndCheck(snapshot);
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    /// <summary>Whether writing the settings would change the beat.</summary>
    private bool Changes(Beat beat)
    {
        var copy = BeatSnapshot.Copy(beat);
        settings.Write(copy);
        bool brush = copy.BrushType != beat.BrushType || (copy.BrushType != BrushType.None && copy.BrushDuration != beat.BrushDuration);
        return brush || copy.Notes.Zip(beat.Notes).Any(pair => pair.First.IsLetRing != pair.Second.IsLetRing);
    }
}
