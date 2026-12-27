using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The person chose another track inside the roll (a click on a faint note or on a name in the list): where they came from, and the pitch of the
/// clicked note when there is one. The roll then keeps its time and zoom.
/// </summary>
public sealed record RollKeptView(int LeftTrack, bool LeftDrumTrack, int? ClickedPitch);

/// <summary>Which rows and which place the roll shows when it reads another track.</summary>
public static class RollTrackSwitch
{
    /// <summary>A new or empty song is shown from its start while the cursor is within these bars (BR-GA22).</summary>
    private const int BarsShownAtTheStart = 4;

    private const int MiddleC = 60;

    /// <summary>True when no track of the song has a note and the cursor is in the first bars.</summary>
    public static bool ShowsTheStartOfTheSong(Score score, int cursorBar) =>
        cursorBar < BarsShownAtTheStart && !score.Tracks
            .SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices)
            .SelectMany(voice => voice.Beats)
            .Any(beat => beat.Notes.Count > 0);

    /// <summary>The row in the middle for a track without notes: between its open strings, else middle C; on a drum staff the middle row.</summary>
    public static int EmptyTrackPitch(Staff staff, RollViewport view)
    {
        if (view.DrumRows is { } rows)
        {
            return rows.SoundAtSlot(view.HighestValue / 2) ?? MiddleC;
        }

        return staff.IsStringed ? ((int)(staff.Tuning.Min() + staff.Tuning.Max()) / 2) + (int)staff.Capo : MiddleC;
    }

    /// <summary>
    /// The pitch whose row goes in the middle: the clicked note's, else between the notes on screen, else between all notes of the track; null when the
    /// track has no note.
    /// </summary>
    public static int? RowPitch(RollViewport view, int? clickedPitch, IReadOnlyList<RollNote> onScreen, IReadOnlyList<RollNote> all)
    {
        if (clickedPitch is not null)
        {
            return clickedPitch;
        }

        var notes = onScreen.Count > 0 ? onScreen : all;
        if (notes.Count == 0)
        {
            return null;
        }

        if (view.DrumRows is { } rows)
        {
            var slots = notes.Select(note => rows.SlotOf(note.Pitch)).OfType<int>().ToList();
            return slots.Count > 0 ? rows.SoundAtSlot((slots.Min() + slots.Max()) / 2) : null;
        }

        return (notes.Min(note => note.Pitch) + notes.Max(note => note.Pitch)) / 2;
    }
}
