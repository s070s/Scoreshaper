using AlphaTab.Model;
using SkiaSharp;
using AlphaTabColor = AlphaTab.Model.Color;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Colours the beats and notes of voices 2 to 4 for one drawing, fades the voices that are not edited (Edit one voice) and hides the whole-bar rests of voices 2
/// to 4 (Hide empty rests), then puts every style back afterwards, so the song never keeps a voice colour, fade or hidden rest (a Guitar Pro save would lose
/// them anyway). Like the other drawing-only changes of <see cref="EditorPage"/>, it runs while the song's read gate is told.
/// </summary>
internal sealed class VoiceStyleKeeper(bool isDarkSheet)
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

    private static readonly BeatSubElement[] RestParts = [BeatSubElement.StandardNotationRests, BeatSubElement.GuitarTabRests];

    private readonly List<(Beat Beat, BeatStyle? Style)> beats = [];
    private readonly List<(Note Note, NoteStyle? Style)> notes = [];

    /// <summary>Gives every beat and note of the voices their voice's colour; <see cref="Restore"/> undoes it.</summary>
    public void Colour(IEnumerable<Voice> voices)
    {
        foreach (var voice in voices)
        {
            if (VoiceColours.Of((int)voice.Index, isDarkSheet) is { } colour)
            {
                Paint(voice, colour);
            }
        }
    }

    /// <summary>
    /// Draws the voices in the given colour (the fade: the theme's ink or the voice's own colour with less alpha); a voice in <paramref name="voices"/> that is not
    /// faded keeps what <see cref="Colour"/> gave it.
    /// </summary>
    public void Fade(IEnumerable<Voice> voices, SKColor ink, byte alpha, bool colourVoices)
    {
        foreach (var voice in voices)
        {
            var colour = (colourVoices ? VoiceColours.Of((int)voice.Index, isDarkSheet) : null) ?? ink;
            Paint(voice, colour.WithAlpha(alpha));
        }
    }

    /// <summary>Draws the rests of these voices in no colour, so they are not seen; the beats keep their length.</summary>
    public void HideRests(IEnumerable<Voice> voices)
    {
        foreach (var voice in voices)
        {
            foreach (var beat in voice.Beats)
            {
                var existing = beat.Style;
                beats.Add((beat, existing));
                var style = new BeatStyle();
                RestParts.ToList().ForEach(part => style.Colors.Set(part, new AlphaTabColor(0, 0, 0, 0)));
                beat.Style = style;
            }
        }
    }

    /// <summary>Puts back the styles the beats and notes had before <see cref="Colour"/>.</summary>
    public void Restore()
    {
        // A beat can be styled twice (faded, then its rest hidden): the styles go back last first, so the first one it had is the one that stays.
        beats.AsEnumerable().Reverse().ToList().ForEach(entry => entry.Beat.Style = entry.Style);
        notes.AsEnumerable().Reverse().ToList().ForEach(entry => entry.Note.Style = entry.Style);
        beats.Clear();
        notes.Clear();
    }

    private void Paint(Voice voice, SKColor colour)
    {
        var alphaTabColour = new AlphaTabColor(colour.Red, colour.Green, colour.Blue, colour.Alpha);
        foreach (var beat in voice.Beats)
        {
            ColourBeat(beat, alphaTabColour);
        }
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
            // A file can give a note its own head (a cross, a diamond, none): the colour style must not lose it.
            var noteStyle = new NoteStyle { NoteHead = note.Style?.NoteHead, NoteHeadCenterOnStem = note.Style?.NoteHeadCenterOnStem };
            NoteParts.ToList().ForEach(part => noteStyle.Colors.Set(part, colour));
            note.Style = noteStyle;
        }
    }
}
