using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>A first-track instrument the New song dialog offers: the name shown, its family and its General MIDI program.</summary>
public sealed record InstrumentChoice(string Name, InstrumentFamily Family, int Program)
{
    public override string ToString() => Name;
}

/// <summary>What the New song dialog offers; the first of each list is the default (EditorSongs.CreateEmpty has the same defaults).</summary>
public static class NewSongChoices
{
    public static IReadOnlyList<InstrumentChoice> Instruments { get; } =
    [
        new("Acoustic guitar", InstrumentFamily.Guitars, 25),
        new("Electric guitar", InstrumentFamily.Guitars, 27),
        new("Bass", InstrumentFamily.Bass, 33),
        new("Piano", InstrumentFamily.Keys, 0),
        new("Strings", InstrumentFamily.Strings, 48),
        new("Flute", InstrumentFamily.Winds, 73),
        new("Drums", InstrumentFamily.Drums, 0),
    ];

    /// <summary>The instruments of the list that sound notes (all but Drums): the sounds a track with notes can switch to.</summary>
    public static IReadOnlyList<InstrumentChoice> PitchedInstruments { get; } = [.. Instruments.Where(choice => choice.Family != InstrumentFamily.Drums)];

    /// <summary>The 15 key signatures, C/Am first, then the sharp keys, then the flat keys; each is one key with its relative minor ("G/Em").</summary>
    public static IReadOnlyList<MusicalKey> Keys { get; } =
        [.. Enumerable.Range(0, 8).Concat(Enumerable.Range(1, 7).Select(count => -count)).Select(signature => new MusicalKey(KeyNames.ClassOfSignature(signature), signature))];

    /// <summary>4/4 first, then the ready time signatures of the editor.</summary>
    public static IReadOnlyList<(int Beats, int Unit)> TimeSignatures { get; } =
        [(4, 4), .. TimeSignatureCommand.Presets.Where(signature => signature != (4, 4))];

    public static string TimeSignatureText((int Beats, int Unit) signature) => $"{signature.Beats}/{signature.Unit}";
}
