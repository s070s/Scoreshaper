using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The loudness of a note the person touched in the roll: an exact velocity, else the one its dynamic gives.</summary>
public sealed record RememberedLoudness(int Velocity, bool IsExact);

/// <summary>
/// The loudness of the last note that was clicked, drawn, moved or changed in the velocity lane, which a new note of the roll takes (the decision
/// "the velocity of the last note you touched"). It belongs to one track and voice; showing another one forgets it.
/// </summary>
public sealed class RollLoudnessMemory
{
    private (int Track, int Voice) shown;
    private RememberedLoudness? remembered;

    /// <summary>The roll shows this track and voice now.</summary>
    public void Show(int track, int voice)
    {
        if (shown != (track, voice))
        {
            shown = (track, voice);
            remembered = null;
        }
    }

    /// <summary>Remembers the loudness of the note the item names; an item that names no note changes nothing.</summary>
    public void Touch(Score score, int track, int voice, SelectedItem item)
    {
        if (VelocityNotes.Collect(score, [item], out var notes).Length > 0 || notes.Count == 0)
        {
            return;
        }

        var note = notes[0];
        bool isExact = NotePerformances.Get(note)?.Velocity is not null;
        Show(track, voice);
        remembered = new RememberedLoudness(NoteFilter.VelocityOf(note), isExact);
    }

    /// <summary>Remembers a velocity that was set in the lane.</summary>
    public void Touch(int track, int voice, int velocity)
    {
        Show(track, voice);
        remembered = new RememberedLoudness(velocity, IsExact: true);
    }

    /// <summary>What a new note of this track and voice takes; null when nothing was touched there.</summary>
    public RememberedLoudness? For(int track, int voice) => shown == (track, voice) ? remembered : null;
}
