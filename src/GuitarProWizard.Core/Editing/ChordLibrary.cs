using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One fingering of a chord on a track's strings: the fret of each string, lowest string first (-1 = not played, 0 = open), and the pitch each played string sounds, lowest first.
/// <see cref="Span"/> is the stretch of the hand in frets and <see cref="LowestFret"/> the lowest fretted fret (0 for a fingering with no fretted note).
/// </summary>
public sealed record ChordFingering(IReadOnlyList<int> Frets, IReadOnlyList<int> Pitches, int Span, int LowestFret)
{
    /// <summary>The frets as a player reads them from the lowest string up: "x32010" ("x" = not played); with a fret of 10 or more the frets are spaced.</summary>
    public string Text
    {
        get
        {
            var words = Frets.Select(fret => fret < 0 ? "x" : fret.ToString(CultureInfo.InvariantCulture)).ToList();
            return string.Join(Frets.Any(fret => fret >= 10) ? " " : "", words);
        }
    }

    /// <summary>The line of the list: the frets and where the hand is ("x32010   frets 1 to 3").</summary>
    public string Label => $"{Text}   {Where}";

    private string Where
    {
        get
        {
            int highest = Frets.Max();
            if (highest <= 0)
            {
                return "open strings only";
            }

            return LowestFret == highest ? $"fret {highest}" : $"frets {LowestFret} to {highest}";
        }
    }

    /// <summary>The line as it is spoken: the frets one by one, so "x32010" is not read as one number.</summary>
    public string Spoken => $"{string.Join(' ', Frets.Select(fret => fret < 0 ? "x" : fret.ToString(CultureInfo.InvariantCulture)))}, {Where}";

    /// <summary>What a screen reader reads for the line of the list.</summary>
    public override string ToString() => Spoken;

    /// <summary>The played strings with their frets and pitches, for writing (alphaTab's string numbers: 1 = lowest).</summary>
    internal IReadOnlyList<ChordPlace> Places(IReadOnlyList<int> openPitches) =>
        [.. Enumerable.Range(0, Frets.Count).Where(index => Frets[index] >= 0).Select(index => new ChordPlace(openPitches[index] + Frets[index], index + 1, Frets[index]))];
}

/// <summary>
/// The fingerings of a chord on a track's strings (Tools, Harmony, Chord library): every shape the Chord builder's guitar shape could play, found by a search of the frets from the
/// tuning and capo within a hand span of <see cref="ChordShapes.MostHandSpan"/> frets (nothing is stored by hand), the easiest first: the smallest span, then the lowest fret
/// (<see cref="ChordShapes.FindAll"/>). The kinds are the Chord builder's (<see cref="ChordQualities"/>), and the inversion names the tone that sounds lowest. Every note's pitch is the
/// open string's pitch plus its fret, so a fingering is exact on the track's tuning, capo and transposition.
/// </summary>
public static class ChordLibrary
{
    /// <summary>The most fingerings the library lists for one chord.</summary>
    public const int MostFingerings = 30;

    /// <summary>The fingerings of the chord on the board, the easiest first; none when the strings cannot play it within the hand span. The spec's inversion or slash bass names the lowest tone.</summary>
    public static IReadOnlyList<ChordFingering> Fingerings(Fretboard board, ChordSpec spec, out int total)
    {
        var openPitches = OpenPitches(board);
        int bassClass = ChordVoicings.BassClass(spec);
        var classes = ChordTones.PitchClasses(spec).Append(bassClass).Distinct().ToList();
        var easiest = ChordShapes.FindEasiest(openPitches, board.HighestFret, classes, bassClass, ChordVoicings.StandsOnItsRoot(spec), MostFingerings);
        total = easiest.Total;
        return [.. easiest.Shapes.Select(shape => new ChordFingering(
            shape,
            [.. Enumerable.Range(0, shape.Length).Where(index => shape[index] >= 0).Select(index => openPitches[index] + shape[index])],
            ChordShapes.Span(shape),
            ChordShapes.LowestFret(shape)))];
    }

    /// <summary>The sounding pitch of each open string, lowest string first (capo and transposition in).</summary>
    public static IReadOnlyList<int> OpenPitches(Fretboard board) =>
        [.. Enumerable.Range(1, board.StringCount).Select(number => board.PitchAt(new FretSpot(number, 0)))];

    /// <summary>
    /// Writes the fingering at the cursor as one chord, as typing a note there does (the beat keeps its length, a rest or the end of the song takes it, the cursor goes on), in one undo
    /// step: the beat's own notes are replaced, and the chord's name (by the song's key) is written above. Refused in a sentence when the beat has a tied note or the track has no strings.
    /// </summary>
    public static EditResult WriteAtCursor(EditorScreen screen, ChordSpec spec, ChordFingering fingering)
    {
        var staff = screen.Cursor.CurrentStaff;
        var board = Fretboard.Of(staff);
        if (board is null)
        {
            return EditResult.Refused(NoStrings);
        }

        var places = fingering.Places(OpenPitches(board));
        screen.Selection.Clear();
        string label = ChordLabel.Name(spec, ChordBuilderTool.SongKey(screen.Score, ScaleRemapTool.TouchedBars(screen)).UseFlats);
        return screen.Finish(screen.Entry.EnterNote(position => new ChordBuilderCommand([new SelectedItem(position, null)], spec, label, places)));
    }

    /// <summary>Why a track without strings has no fingerings.</summary>
    public const string NoStrings = "The track under the cursor has no strings, so it has no chord fingerings. Put the cursor in a guitar or bass track.";
}
