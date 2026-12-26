using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>One note of a placed chord: its pitch and the string (alphaTab's number, 1 = lowest) and fret that play it. <paramref name="IsTied"/>: it continues the same note of the beat before.</summary>
internal sealed record ChordPlace(int Pitch, int String, int Fret, bool IsTied = false);

/// <summary>The guitar shapes <see cref="ChordPlacement"/> found for a staff and a chord (null = none can be played), so a command searches each once.</summary>
public sealed class ShapeCache
{
    internal Dictionary<(Staff Staff, ChordSpec Spec), List<ChordPlace>?> Found { get; } = [];
}

/// <summary>
/// Puts a chord on the strings and frets of a stringed staff, on its tuning and capo. The chosen voicing is tried first; a voicing that no
/// hand can play (a note with no string, more notes than strings, a stretch wider than <see cref="ChordShapes.MostHandSpan"/> frets)
/// falls to the next voicing, and a pitch voicing is also tried an octave higher and lower. Null when no voicing can be played.
/// </summary>
internal static class ChordPlacement
{
    private static readonly int[] OctaveShifts = [0, 1, -1];
    private static readonly int[] OwnOctave = [0];

    /// <param name="shapes">
    /// The guitar shapes found so far, for a command that places the same chords on many beats: a shape does not depend on the beat, so it is
    /// searched once for a staff and chord (a search for each of thousands of beats is slow).
    /// </param>
    public static IReadOnlyList<ChordPlace>? Place(Staff staff, ChordSpec spec, int handPosition, ShapeCache? shapes = null) =>
        Place(staff, spec, handPosition, out _, shapes);

    /// <summary>As above, and <paramref name="usedVoicing"/> is the voicing that was placed: not the chosen one when that could not be played.</summary>
    public static IReadOnlyList<ChordPlace>? Place(Staff staff, ChordSpec spec, int handPosition, out ChordVoicing usedVoicing, ShapeCache? shapes = null)
    {
        foreach (var voicing in VoicingOrder(spec.Voicing))
        {
            var chosen = spec with { Voicing = voicing };
            var places = voicing == ChordVoicing.GuitarShape ? PlaceShape(staff, chosen, shapes) : PlaceVoiced(staff, chosen, handPosition, OctaveShifts);
            if (places is not null)
            {
                usedVoicing = voicing;
                return places;
            }
        }

        usedVoicing = spec.Voicing;
        return null;
    }

    /// <summary>The chosen voicing, then the others in the order of <see cref="ChordVoicing"/>.</summary>
    private static IEnumerable<ChordVoicing> VoicingOrder(ChordVoicing first) =>
        [first, .. Enum.GetValues<ChordVoicing>().Where(voicing => voicing != first)];

    /// <summary>
    /// The first layout (close, open, drop) that can be played in the spec's own octave, or null: one that reaches below
    /// <paramref name="lowestPitch"/> (a drop voicing does) has left that octave.
    /// </summary>
    public static IReadOnlyList<ChordPlace>? PlaceInOctave(Staff staff, ChordSpec spec, int lowestPitch) =>
        VoicingOrder(spec.Voicing).Where(voicing => voicing != ChordVoicing.GuitarShape)
            .Select(voicing => PlaceVoiced(staff, spec with { Voicing = voicing }, 0, OwnOctave))
            .FirstOrDefault(places => places is not null && places.All(place => place.Pitch >= lowestPitch));

    private static List<ChordPlace>? PlaceVoiced(Staff staff, ChordSpec spec, int handPosition, int[] shifts)
    {
        foreach (int shift in shifts)
        {
            var pitches = ChordVoicings.Pitches(spec, shift);
            if (pitches is null)
            {
                continue;
            }

            var strings = StaffPitch.ChooseStrings(staff, pitches, new HashSet<int>(), handPosition);
            if (strings.Any(stringNumber => stringNumber is null))
            {
                continue;
            }

            var places = pitches.Select((pitch, index) => new ChordPlace(pitch, strings[index]!.Value, StaffPitch.FretFor(staff, strings[index]!.Value, pitch))).ToList();
            if (FitsTheHand(places))
            {
                return places;
            }
        }

        return null;
    }

    private static List<ChordPlace>? PlaceShape(Staff staff, ChordSpec spec, ShapeCache? shapes)
    {
        if (shapes is null)
        {
            return FindShape(staff, spec);
        }

        if (!shapes.Found.TryGetValue((staff, spec), out var places))
        {
            places = FindShape(staff, spec);
            shapes.Found[(staff, spec)] = places;
        }

        return places;
    }

    /// <summary>The guitar shape of a chord on the staff's tuning and capo (only that voicing), or null when none can be played.</summary>
    public static IReadOnlyList<ChordPlace>? Shape(Staff staff, ChordSpec spec) => FindShape(staff, spec);

    /// <summary>
    /// The guitar shape of the chord whose lowest note sounds exactly <paramref name="lowestPitch"/>, or null. With <paramref name="needsBassBelow"/> the
    /// note an octave under it must fit on a string the shape leaves free.
    /// </summary>
    public static IReadOnlyList<ChordPlace>? ShapeOn(Staff staff, ChordSpec spec, int lowestPitch, bool needsBassBelow) =>
        FindShape(staff, spec, lowestPitch, needsBassBelow);

    private static List<ChordPlace>? FindShape(Staff staff, ChordSpec spec, int? lowestPitch = null, bool needsBassBelow = false)
    {
        // The sounding pitch of a note is its fret plus this (the open string with the capo, less the staff's transposition).
        var openPitches = Enumerable.Range(1, staff.Tuning.Count).Select(number => StaffPitch.OpenPitch(staff, number) - (int)staff.TranspositionPitch).ToList();
        int bassClass = ChordVoicings.BassClass(spec);
        var classes = ChordTones.PitchClasses(spec).Append(bassClass).Distinct().ToList();
        Func<int[], bool>? accepts = needsBassBelow && lowestPitch is { } lowest ? shape => HasRoomBelow(staff, shape, lowest) : null;
        var frets = ChordShapes.Find(openPitches, BarRules.HighestFret(staff), classes, bassClass, ChordVoicings.StandsOnItsRoot(spec), lowestPitch, accepts);
        if (frets is null)
        {
            return null;
        }

        return Enumerable.Range(0, frets.Length).Where(index => frets[index] >= 0)
            .Select(index => new ChordPlace(openPitches[index] + frets[index], index + 1, frets[index])).ToList();
    }

    private static bool HasRoomBelow(Staff staff, int[] shape, int lowestPitch)
    {
        int lowerPitch = lowestPitch - MusicLimits.SemitonesPerOctave;
        var taken = Enumerable.Range(0, shape.Length).Where(index => shape[index] >= 0).Select(index => index + 1).ToHashSet();
        return lowerPitch >= MusicLimits.LowestMidiNumber && StaffPitch.ChooseStrings(staff, [lowerPitch], taken, 0)[0] is not null;
    }

    private static bool FitsTheHand(List<ChordPlace> places)
    {
        var fretted = places.Where(place => place.Fret > 0).Select(place => place.Fret).ToList();
        return fretted.Count == 0 || fretted.Max() - fretted.Min() <= ChordShapes.MostHandSpan;
    }
}
