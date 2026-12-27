using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>A note outside the scale lit at its bar (FR-I09), the scale it is outside of, and the scale note it would snap to.</summary>
public sealed record OutOfScaleNote(RollNote Note, RollScale Scale)
{
    /// <summary>The scale note nearest to the note; a pitch halfway between two scale notes goes up, as with Scale lock (GL39).</summary>
    public int SnapPitch => Scale.Nearest(Note.Pitch);

    /// <summary>The bar of the note, whose key spells both names; null writes them with sharps.</summary>
    public Bar? Bar { get; init; }

    /// <summary>"C#4 to D4" for the list: the note's name and the name it gets.</summary>
    public string Label => $"{NameOf(Note.Pitch)} to {NameOf(SnapPitch)}";

    private string NameOf(int pitch) => Bar is null ? NoteNames.ToName(pitch) : KeySpelling.NameWithOctave(pitch, Bar);
}

/// <summary>Finds the notes outside the scale (FR-I09). The scale is the one lit at the note's bar, so a key change mid-song counts (GL41).</summary>
public static class RollOutOfScale
{
    /// <summary>
    /// A line of the list: the place and the change ("5.1   A#2 to B2"). A beat with more notes or rests adds which one it is, and equal pitches of one
    /// chord add their string, so no two lines read alike.
    /// </summary>
    public static string LineText(Score score, RollTimeMap time, OutOfScaleNote outside)
    {
        string place = time.BarBeatText(outside.Note.Start);
        if (Selection.Find(score, outside.Note.Position) is { } beat)
        {
            place += PlaceWords(beat, outside.Note);
        }

        return $"{place}   {outside.Label}";
    }

    private static string PlaceWords(Beat beat, RollNote note)
    {
        var (number, count) = EditorToolbar.PlaceInBeat(beat);
        string inBeat = count > 1 ? $" ({number} of {count})" : "";
        if (note.StringNumber is not { } stringNumber || beat.Notes.Count(other => (int)other.RealValue == note.Pitch) < 2)
        {
            return inBeat;
        }

        return $"{inBeat}, string {StaffPitch.Label(beat.Voice.Bar.Staff, stringNumber)}";
    }

    /// <summary>The notes of the edited voice that are not in the lit scale, in time order; none when no scale is lit. Dead notes have no pitch and are left out.</summary>
    public static IReadOnlyList<OutOfScaleNote> Find(RollModel model, RollScaleView? scaleView)
    {
        if (scaleView is null || scaleView.Mode == RollScaleMode.Off)
        {
            return [];
        }

        var found = new List<OutOfScaleNote>();
        foreach (var note in RollOperationSupport.EditedNotes(model).Where(note => !note.IsDead))
        {
            var scale = scaleView.ScaleAt(model.Time.BarAt(note.WrittenStart));
            if (scale is not null && !scale.Contains(note.Pitch))
            {
                found.Add(new OutOfScaleNote(note, scale) { Bar = model.BarAt(note.WrittenStart) });
            }
        }

        return found;
    }
}
