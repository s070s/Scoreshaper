using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>A barre line says on which fret the finger lies, so it moves with the notes under it, or goes when they no longer lie on one fret.</summary>
internal static class BarreLine
{
    private const int NoFret = -1;
    private const int MostBarsNamed = 8;

    /// <summary>Where each sounding note of the beat is now; read before the notes move.</summary>
    public static List<(Note Note, int String, int Fret)> PlacesOf(Beat beat) =>
        beat.Notes.Where(note => note.IsStringed && !note.IsDead).Select(note => (note, (int)note.String, (int)note.Fret)).ToList();

    /// <summary>
    /// Call after the notes moved. The barre line moves by the frets every fretted note moved on its own string; otherwise it is taken off.
    /// <paramref name="stringShift"/> is how far the numbers of all strings moved (strings added or removed at the low end). True when the line was taken off.
    /// </summary>
    public static bool Follow(Beat beat, IReadOnlyList<(Note Note, int String, int Fret)> before, int stringShift = 0)
    {
        bool stayed = before.All(place => place.Note.String == place.String + stringShift && place.Note.Fret == place.Fret);
        if (beat.BarreShape == BarreShape.None || stayed)
        {
            return false;
        }

        var fretted = before.Where(place => place.Fret > 0).ToList();
        var moves = fretted.Select(place => (int)place.Note.Fret - place.Fret).Distinct().ToList();
        bool keptStrings = fretted.All(place => place.Note.String == place.String + stringShift);
        int fret = moves.Count == 1 ? (int)beat.BarreFret + moves[0] : NoFret;
        if (keptStrings && fret is >= 1 and <= MusicLimits.HighestFret)
        {
            beat.BarreFret = fret;
            return false;
        }

        beat.BarreShape = BarreShape.None;
        beat.BarreFret = NoFret;
        return true;
    }

    /// <summary>
    /// Call after the notes moved, with the places of one beat. Left-hand finger numbers belong to a hand shape: they stay while the notes keep their
    /// strings and stay fretted. A note that changed its string or went to an open string loses its finger, and every note of a beat does when one of
    /// its open strings became fretted. Returns the notes that lost one.
    /// </summary>
    public static List<Note> TakeOffFingers(IReadOnlyList<(Note Note, int String, int Fret)> before, int stringShift = 0)
    {
        bool openBecameFretted = before.Any(place => place.Fret == 0 && place.Note.Fret > 0);
        var lost = before
            .Where(place => openBecameFretted || place.Note.String != place.String + stringShift || (place.Fret > 0 && place.Note.Fret == 0))
            .Select(place => place.Note)
            .Where(note => note.LeftHandFinger != Fingers.Unknown)
            .ToList();
        lost.ForEach(note => note.LeftHandFinger = Fingers.Unknown);
        return lost;
    }

    /// <summary>For one note that got another fret on its own string, the rest of its chord unmoved: an open string takes no finger.</summary>
    public static void TakeFingerOffOpenString(Note note)
    {
        if (note.Fret == 0)
        {
            note.LeftHandFinger = Fingers.Unknown;
        }
    }

    /// <summary>The sentences about the barre lines taken off in these bars (numbered from 1) and about the finger numbers taken off; "" when none was.</summary>
    public static string Sentence(IEnumerable<int> barNumbers, int fingers = 0) =>
        string.Join(" ", new[] { BarreSentence(barNumbers), FingerSentence(fingers) }.Where(part => part.Length > 0));

    private static string FingerSentence(int fingers) => fingers switch
    {
        0 => "",
        1 => "1 finger number was taken off, because the note is played in another place now.",
        _ => $"{fingers} finger numbers were taken off, because the notes are played in another place now.",
    };

    private static string BarreSentence(IEnumerable<int> barNumbers)
    {
        var bars = barNumbers.Distinct().Order().ToList();
        if (bars.Count == 0)
        {
            return "";
        }

        if (bars.Count == 1)
        {
            return $"The barre line in bar {bars[0]} was taken off, because its notes moved to other places.";
        }

        string more = bars.Count > MostBarsNamed ? $" and {bars.Count - MostBarsNamed} more" : "";
        return $"The barre lines in bars {string.Join(", ", bars.Take(MostBarsNamed))}{more} were taken off, because their notes moved to other places.";
    }
}

/// <summary>What the notes of a change lost because the hand plays them elsewhere now: barre lines and left-hand finger numbers.</summary>
internal sealed class HandLosses
{
    private readonly List<int> barsWithoutBarre = [];
    private int fingers;

    /// <summary>Call after the notes of the beat moved, with <see cref="BarreLine.PlacesOf"/> read before.</summary>
    public void Follow(Beat beat, IReadOnlyList<(Note Note, int String, int Fret)> before, int stringShift = 0)
    {
        if (BarreLine.Follow(beat, before, stringShift))
        {
            barsWithoutBarre.Add((int)beat.Voice.Bar.Index + 1);
        }

        fingers += BarreLine.TakeOffFingers(before, stringShift).Count;
    }

    /// <summary>For a beat that goes to a track without strings: there is no hand on strings there. Call while its notes are still on their strings.</summary>
    public void LeaveStrings(Beat beat)
    {
        if (beat.BarreShape != BarreShape.None)
        {
            beat.BarreShape = BarreShape.None;
            beat.BarreFret = -1;
            barsWithoutBarre.Add((int)beat.Voice.Bar.Index + 1);
        }

        foreach (var note in beat.Notes.Where(note => note.LeftHandFinger != Fingers.Unknown))
        {
            note.LeftHandFinger = Fingers.Unknown;
            fingers++;
        }
    }

    /// <summary>"" when nothing was lost.</summary>
    public string Sentence() => BarreLine.Sentence(barsWithoutBarre, fingers);
}
