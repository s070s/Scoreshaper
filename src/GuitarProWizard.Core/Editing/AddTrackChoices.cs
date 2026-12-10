using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>A tuning the Add track window offers: its words ("6 strings: Drop D") and its open strings, lowest first.</summary>
public sealed record TuningChoice(string Name, int[] LowToHigh)
{
    public override string ToString() => Name;
}

/// <summary>What the Add track window offers: every instrument (the New song list on top, Drums included, then the 128 General MIDI sounds) and the tunings of guitars and basses.</summary>
public static class AddTrackChoices
{
    private static readonly int[] GuitarStringCounts = [6, 7, 8];
    private static readonly int[] BassStringCounts = [4, 5, 6];

    public static IReadOnlyList<string> InstrumentNames { get; } =
        [.. NewSongChoices.Instruments.Select(choice => choice.Name).Concat(MidiFileReader.GeneralMidiInstruments).Distinct()];

    /// <summary>The instrument of a name of the list; null for a name that is not in it.</summary>
    public static InstrumentChoice? Find(string name)
    {
        var listed = NewSongChoices.Instruments.FirstOrDefault(choice => choice.Name == name);
        if (listed is not null)
        {
            return listed;
        }

        int program = MidiFileReader.GeneralMidiInstruments.ToList().IndexOf(name);
        return program < 0 ? null : new InstrumentChoice(name, InstrumentFamilies.OfProgram(program), program);
    }

    /// <summary>The tunings of the family, the usual one first (6-string or 4-string standard); none for an instrument without strings.</summary>
    public static IReadOnlyList<TuningChoice> TuningsFor(InstrumentFamily family)
    {
        bool isBass = family == InstrumentFamily.Bass;
        int[] counts = family switch
        {
            InstrumentFamily.Guitars => GuitarStringCounts,
            InstrumentFamily.Bass => BassStringCounts,
            _ => [],
        };

        return [.. counts.SelectMany(count => Tunings.NamedFor(count, isBass).Select(named => new TuningChoice($"{count} strings: {named.Name}", named.LowToHigh)))];
    }

    /// <summary>A name for the new track that no track has yet: the instrument's name, then "Piano 2", "Piano 3", ...</summary>
    public static string FreeName(Score score, string instrumentName)
    {
        var taken = score.Tracks.Select(track => track.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = instrumentName;
        for (int number = 2; taken.Contains(name); number++)
        {
            name = $"{instrumentName} {number}";
        }

        return name;
    }
}
