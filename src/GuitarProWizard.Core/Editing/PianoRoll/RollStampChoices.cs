using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The words of the chord stamp's choices (FR-B16, FR-I14 to I16) as the tool bar, the settings and the "Build chord" tool use them:
/// a chord type by its name, a voicing by its name. A word nobody knows gives the first choice, so an old or edited settings file never breaks the roll.
/// </summary>
public static class RollStampChoices
{
    /// <summary>The voicings the stamp offers, with their words: the guitar shape is first (FR-I16).</summary>
    public static IReadOnlyList<(ChordVoicing Voicing, string Name)> Voicings { get; } =
    [
        (ChordVoicing.GuitarShape, "Guitar shape"),
        (ChordVoicing.Close, "Close"),
        (ChordVoicing.Open, "Open"),
        (ChordVoicing.Drop2, "Drop 2"),
        (ChordVoicing.Drop3, "Drop 3"),
    ];

    /// <summary>Every chord type of every family, in the order of the families.</summary>
    public static IReadOnlyList<ChordQuality> AllTypes { get; } = [.. RollChordStamp.Families.SelectMany(family => family.Types)];

    /// <summary>The words of the inversions the stamp offers: the root lowest, then the tone that is lowest.</summary>
    public static IReadOnlyList<string> InversionNames { get; } = ["Root position", "1st inversion", "2nd inversion", "3rd inversion"];

    /// <summary>The chord type with this name (capitals ignored), or Major when no type has it.</summary>
    public static ChordQuality TypeNamed(string name) =>
        AllTypes.FirstOrDefault(type => string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase)) ?? RollChordStamp.DefaultType;

    public static string NameOf(ChordVoicing voicing) => Voicings.First(entry => entry.Voicing == voicing).Name;

    /// <summary>The voicing with this name, or the guitar shape when no voicing has it.</summary>
    public static ChordVoicing VoicingNamed(string name)
    {
        var found = Voicings.Where(entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
        return found.Count > 0 ? found[0].Voicing : ChordVoicing.GuitarShape;
    }

    /// <summary>The inversion of a word of <see cref="InversionNames"/>, 0 when the word is not one of them.</summary>
    public static int InversionNamed(string name) => Math.Max(0, InversionNames.ToList().IndexOf(name));

    /// <summary>The bass note modes the stamp offers (FR-B18), with their words: the whole chord first.</summary>
    public static IReadOnlyList<(RollStampBass Mode, string Name)> BassModes { get; } =
    [
        (RollStampBass.Chord, "Whole chord"),
        (RollStampBass.BassOnly, "Bass note only"),
        (RollStampBass.ChordWithBassBelow, "Chord with bass below"),
    ];

    public static string NameOf(RollStampBass mode) => BassModes.First(entry => entry.Mode == mode).Name;

    /// <summary>The bass mode with this name, or the whole chord when no mode has it.</summary>
    public static RollStampBass BassModeNamed(string name)
    {
        var found = BassModes.Where(entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
        return found.Count > 0 ? found[0].Mode : RollStampBass.Chord;
    }

    // ----- The wheel (FR-B17) -----

    /// <summary>The chord type <paramref name="steps"/> after this one in the list of every type (before it when negative), wrapping round at the ends.</summary>
    public static ChordQuality StepType(ChordQuality current, int steps)
    {
        int index = AllTypes.ToList().FindIndex(type => type.Name == current.Name);
        return AllTypes[Wrap(Math.Max(index, 0) + steps, AllTypes.Count)];
    }

    /// <summary>The first chord type of the family <paramref name="steps"/> after the family of this type (before it when negative), wrapping round.</summary>
    public static ChordQuality StepFamily(ChordQuality current, int steps)
    {
        var families = RollChordStamp.Families;
        int index = families.ToList().FindIndex(family => family.Types.Any(type => type.Name == current.Name));
        return families[Wrap(Math.Max(index, 0) + steps, families.Count)].Types[0];
    }

    /// <summary>The inversion <paramref name="steps"/> after this one, wrapping round inside the inversions this chord type has (at most the four of <see cref="InversionNames"/>).</summary>
    public static int StepInversion(ChordQuality type, int current, int steps)
    {
        int count = Math.Clamp(type.Offsets.Count, 1, InversionNames.Count);
        return Wrap(Math.Clamp(current, 0, count - 1) + steps, count);
    }

    /// <summary>
    /// What the wheel does to the Stamp's chord (FR-B17): the wheel steps the chord type, Shift the inversion, Ctrl the family (Ctrl wins over Shift). The inversion
    /// stays inside the tones of the type it ends with. Nothing is written to the song.
    /// </summary>
    public static (ChordQuality Type, int Inversion) Wheel(ChordQuality type, int inversion, int steps, bool shift, bool ctrl)
    {
        if (ctrl)
        {
            var family = StepFamily(type, steps);
            return (family, StepInversion(family, inversion, 0));
        }

        if (shift)
        {
            return (type, StepInversion(type, inversion, steps));
        }

        var next = StepType(type, steps);
        return (next, StepInversion(next, inversion, 0));
    }

    private static int Wrap(int index, int count) => ((index % count) + count) % count;
}
