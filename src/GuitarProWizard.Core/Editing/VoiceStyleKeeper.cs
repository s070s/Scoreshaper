using AlphaTab.Model;
using AlphaTabColor = AlphaTab.Model.Color;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Colours the beats and notes of voices 2 to 4 for one drawing and puts every style back afterwards, so the song never keeps a voice colour (a Guitar
/// Pro save would lose it anyway). Like the other drawing-only changes of <see cref="EditorPage"/>, it runs while the song's read gate is told.
/// </summary>
internal sealed class VoiceStyleKeeper
{
    private static readonly BeatSubElement[] BeatParts =
    [
        BeatSubElement.StandardNotationStem,
        BeatSubElement.StandardNotationFlags,
        BeatSubElement.StandardNotationBeams,
        BeatSubElement.StandardNotationRests,
        BeatSubElement.GuitarTabStem,
        BeatSubElement.GuitarTabFlags,
        BeatSubElement.GuitarTabBeams,
        BeatSubElement.GuitarTabRests,
    ];

    private static readonly NoteSubElement[] NoteParts =
    [
        NoteSubElement.StandardNotationNoteHead,
        NoteSubElement.StandardNotationAccidentals,
        NoteSubElement.GuitarTabFretNumber,
    ];

    private readonly List<(Beat Beat, BeatStyle? Style)> beats = [];
    private readonly List<(Note Note, NoteStyle? Style)> notes = [];

    /// <summary>Gives every beat and note of the voices their voice's colour; <see cref="Restore"/> undoes it.</summary>
    public void Colour(IEnumerable<Voice> voices)
    {
        foreach (var voice in voices)
        {
            if (VoiceColours.Of((int)voice.Index) is not { } colour)
            {
                continue;
            }

            var alphaTabColour = new AlphaTabColor(colour.Red, colour.Green, colour.Blue, colour.Alpha);
            foreach (var beat in voice.Beats)
            {
                ColourBeat(beat, alphaTabColour);
            }
        }
    }

    /// <summary>Puts back the styles the beats and notes had before <see cref="Colour"/>.</summary>
    public void Restore()
    {
        beats.ForEach(entry => entry.Beat.Style = entry.Style);
        notes.ForEach(entry => entry.Note.Style = entry.Style);
        beats.Clear();
        notes.Clear();
    }

    private void ColourBeat(Beat beat, AlphaTabColor colour)
    {
        beats.Add((beat, beat.Style));
        var beatStyle = new BeatStyle();
        BeatParts.ToList().ForEach(part => beatStyle.Colors.Set(part, colour));
        beat.Style = beatStyle;
        foreach (var note in beat.Notes)
        {
            notes.Add((note, note.Style));
            var noteStyle = new NoteStyle();
            NoteParts.ToList().ForEach(part => noteStyle.Colors.Set(part, colour));
            note.Style = noteStyle;
        }
    }
}
