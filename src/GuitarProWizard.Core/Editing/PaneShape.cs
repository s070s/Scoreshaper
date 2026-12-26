using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the fretboard and the keyboard of the pane are made of. The pane makes them again when this differs: after another tuning or capo, and when a
/// note reaches beyond what they show.
/// </summary>
public sealed record PaneShape(string Strings, int Capo, int Transposition, int HighestFret, int LowestNote, int HighestNote, PitchRange? Range)
{
    public static PaneShape Of(Staff staff)
    {
        var (lowest, highest) = NotePitches(staff);
        return new PaneShape(string.Join(",", staff.Tuning), (int)staff.Capo, (int)staff.TranspositionPitch, HighestUsedFret(staff), lowest, highest, RangeOf(staff));
    }

    /// <summary>The highest fret of a note on the staff, dead notes too; 0 without one.</summary>
    public static int HighestUsedFret(Staff staff) => NotesOn(staff).Where(note => note.IsStringed).Select(note => (int)note.Fret).DefaultIfEmpty(0).Max();

    /// <summary>The lowest and highest sounding pitch on the staff; int.MaxValue and int.MinValue, which widen nothing, without a note and on drums.</summary>
    public static (int Lowest, int Highest) NotePitches(Staff staff)
    {
        var pitches = staff.IsPercussion ? [] : NotesOn(staff).Select(MusicReader.SoundingPitch).ToList();
        return pitches.Count == 0 ? (int.MaxValue, int.MinValue) : (pitches.Min(), pitches.Max());
    }

    /// <summary>
    /// The range that widens the keyboard of a track without strings. The family "Other" allows every MIDI note, so it widens nothing
    /// unless the track was given a range of its own.
    /// </summary>
    public static PitchRange? RangeOf(Staff staff)
    {
        bool hasStrings = staff.IsStringed && staff.Tuning.Count > 0;
        if (hasStrings || staff.IsPercussion)
        {
            return null;
        }

        bool allowsEverything = TrackRanges.Custom(staff.Track) is null && InstrumentFamilies.Of(staff.Track) == InstrumentFamily.Other;
        return allowsEverything ? null : TrackRanges.Of(staff.Track);
    }

    private static IEnumerable<Note> NotesOn(Staff staff) =>
        staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
}
