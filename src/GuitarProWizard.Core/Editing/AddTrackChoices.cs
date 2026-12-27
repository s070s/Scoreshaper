using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>A tuning the Add track window offers: its words ("6 strings: Drop D") and its open strings, lowest first.</summary>
public sealed record TuningChoice(string Name, int[] LowToHigh)
{
    public override string ToString() => Name;
}

/// <summary>One line of the Sound list: the sound and the group it is listed under ("Drums", or one of the 16 families of the General MIDI sounds).</summary>
public sealed record SoundLine(InstrumentChoice Choice, string Group)
{
    public string Name => Choice.Name;

    public override string ToString() => Name;
}

/// <summary>
/// What the Add track window offers: the Sound list (Drums, then the 128 General MIDI sounds in their 16 families, in sentence case) and the tunings of guitars and basses.
/// The Sound window of an existing track shows the same list without Drums: a pitched track never becomes a drum track or back.
/// </summary>
public static class AddTrackChoices
{
    /// <summary>The sound a new track starts with in the window: the steel-string guitar, the first of the New song list.</summary>
    public const int DefaultProgram = 25;

    public const string DrumsGroup = "Drums";

    private const int MiddleC = 60;
    private const int MajorThird = 4;
    private const int PerfectFifth = 7;
    private static readonly int[] DrumHits = [36, 38];

    private static readonly int[] GuitarStringCounts = [6, 7, 8];
    private static readonly int[] BassStringCounts = [4, 5, 6];

    private static readonly InstrumentChoice Drums = NewSongChoices.Instruments.First(choice => choice.Family == InstrumentFamily.Drums);

    private static readonly IReadOnlyList<SoundLine> PitchedLines =
        [.. InstrumentFamilies.SoundNames.Select((name, program) => new SoundLine(new InstrumentChoice(name, InstrumentFamilies.OfProgram(program), program), InstrumentFamilies.SoundFamilyOf(program)))];

    /// <summary>The lines of the Sound list in order: Drums first when <paramref name="withDrums"/>, then the 128 sounds by family.</summary>
    public static IReadOnlyList<SoundLine> Lines(bool withDrums) => withDrums ? [new SoundLine(Drums, DrumsGroup), .. PitchedLines] : PitchedLines;

    /// <summary>The lines whose name has the text in it, or every word of it (any case, accents or not), as the Find a song box does; an empty text keeps all.</summary>
    public static IReadOnlyList<SoundLine> Matching(bool withDrums, string text)
    {
        string trimmed = text.Trim();
        return [.. Lines(withDrums).Where(line => Library.ShownText.Matches(trimmed, line.Name, "", 0))];
    }

    /// <summary>The instrument of a name of the list; null for a name that is not in it.</summary>
    public static InstrumentChoice? Find(string name) => Lines(withDrums: true).FirstOrDefault(line => line.Name == name)?.Choice;

    /// <summary>The name of the sound of a track as the lists show it: "Drums", or the General MIDI name in sentence case.</summary>
    public static string SoundNameOf(Track track) =>
        track.Staves.Any(staff => staff.IsPercussion) ? DrumsGroup : InstrumentFamilies.SoundName(SetInstrumentCommand.StartingSound(track));

    /// <summary>A short chord (root, major third, fifth) on the middle note of the track's notes (the track's lowest and highest note halfway; middle C for a track without notes).</summary>
    public static IReadOnlyList<int> ChordOnMiddleNote(Track? track)
    {
        var pitches = track is null ? [] : ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();
        int middle = pitches.Count == 0 ? MiddleC : (pitches.Min() + pitches.Max()) / 2;
        return [middle, middle + MajorThird, middle + PerfectFifth];
    }

    /// <summary>
    /// The short MIDI for a click on a line of the Sound list (<paramref name="track"/> null: the Add track window, which has no track yet): that chord with the sound of the line,
    /// or a bass drum and a snare on the drum channel for the Drums line.
    /// </summary>
    public static byte[]? PreviewMidi(Track? track, InstrumentChoice sound) =>
        sound.Family == InstrumentFamily.Drums
            ? EditorPlayback.PreviewPitchesMidi(new Track(), DrumHits, isDrums: true)
            : EditorPlayback.PreviewPitchesMidi(track ?? new Track(), ChordOnMiddleNote(track), program: sound.Program);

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

    /// <summary>
    /// The line to select after the tuning list was filled again: the chosen tuning when the list still has it, else the first; -1 for an empty list.
    /// Name and strings must match, as a guitar and a bass share names such as "6 strings: Standard".
    /// </summary>
    public static int IndexOfTuning(IReadOnlyList<TuningChoice> tunings, TuningChoice? chosen)
    {
        if (tunings.Count == 0)
        {
            return -1;
        }

        var kept = tunings.Select((tuning, index) => (Tuning: tuning, Index: index))
            .FirstOrDefault(entry => chosen is not null && entry.Tuning.Name == chosen.Name && entry.Tuning.LowToHigh.SequenceEqual(chosen.LowToHigh));
        return kept.Index;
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
