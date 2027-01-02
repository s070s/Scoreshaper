using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Ties and legato slides as they are played: after a repeat or a jump the note a tie or a slide comes from was not played just before, so the held or
/// slid note is the first one that sounds there (<see cref="JumpedTies"/> strikes it).
/// </summary>
internal sealed class PlayedChains(MidiTickLookup lookup, LegatoSlides.Answers answers)
{
    public IReadOnlyList<MasterBarTickLookup> Passes { get; } = [.. lookup.MasterBars];

    /// <summary>The places of the passes that do not follow the pass before them in the written order.</summary>
    public IReadOnlyList<int> Jumps { get; } = JumpBackChanges.JumpedTo(lookup);

    /// <summary>The note this one is held or slid from without a note-on of its own; null when it is struck.</summary>
    public Note? ComesFrom(Note note)
    {
        if (note.IsTieDestination)
        {
            bool hasStrokes = NoteStrokes.IsPlayedInStrokes(note) || note.Beat.HasRasgueado;
            return hasStrokes ? null : note.TieOrigin;
        }

        return LegatoSlides.IsTarget(note) && !LegatoSlides.StartsOwnNote(note, answers) ? note.SlideOrigin : null;
    }

    /// <summary>The note this one is held or slid to without a note-on there; null when its sound ends with it.</summary>
    public Note? GoesTo(Note note)
    {
        var next = note.TieDestination ?? (note.SlideOutType == SlideOutType.Legato ? note.SlideTarget : null);
        return next is not null && ComesFrom(next) == note ? next : null;
    }

    /// <summary>The note that was struck and sounds in this one, when its bar is the pass at this place.</summary>
    public Note StruckNoteAt(Note note, int place)
    {
        var struck = note;
        while (ComesFrom(struck) is { } before)
        {
            int start = place - (BarIndexOf(struck) - BarIndexOf(before));
            if (Jumps.Any(jump => jump > start && jump <= place))
            {
                break;
            }

            struck = before;
            place = start;
        }

        return struck;
    }

    /// <summary>The semitones from the note that really sounds to this target of a legato slide, in the pass at this place.</summary>
    public int DistanceAt(Note target, int place) => Jumps.Count == 0
        ? LegatoSlides.DistanceOf(target, answers)
        : (int)(NotePerformanceMidi.KeyOf(target) - NotePerformanceMidi.KeyOf(StruckNoteAt(target, place)));

    public static int BarIndexOf(Note note) => (int)note.Beat.Voice.Bar.Index;
}
