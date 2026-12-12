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
}
