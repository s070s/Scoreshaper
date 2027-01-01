using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One track a song template starts with: its name, family and General MIDI sound (a sound of the 128-sound list, see <see cref="AddTrackChoices"/>), and for a guitar or bass the
/// open strings, lowest first (null: the usual tuning). A drum track has no sound or tuning of its own. <paramref name="Capo"/> goes with the strings,
/// <paramref name="HasTwoStaves"/> with a track that is kept without them.
/// </summary>
public sealed record TemplateTrack(string Name, InstrumentFamily Family, int Program, IReadOnlyList<int>? Tuning = null, int Capo = 0, bool HasTwoStaves = false)
{
    private const string UnnamedTrack = "Track";

    /// <summary>The track as a template keeps it: the name (a blank name becomes "Track"), the sound, and either the tuning and capo of its strings or whether it has two staves.</summary>
    public static TemplateTrack Of(Track track)
    {
        bool isDrums = track.IsPercussion;
        int program = isDrums ? 0 : (int)track.PlaybackInfo.Program;
        var family = isDrums ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(program);
        string name = string.IsNullOrWhiteSpace(track.Name) ? UnnamedTrack : track.Name.Trim();
        if (isDrums)
        {
            return new TemplateTrack(name, family, program);
        }

        // Guitar Pro gives strings to pianos and singers too: only a track that is played on them keeps them.
        var stringedStaff = track.Staves.FirstOrDefault(staff => staff.IsStringed);
        if (stringedStaff is not null && InstrumentFamilies.PlaysOnStrings(track))
        {
            return new TemplateTrack(name, family, program, Tunings.LowToHigh(stringedStaff), (int)stringedStaff.Capo);
        }

        return new TemplateTrack(name, family, program, HasTwoStaves: track.Staves.Count > 1);
    }

    /// <summary>"Guitar: Acoustic guitar (steel)" or "Drums: drums": the line of the Start from list's description.</summary>
    public string Description => Family == InstrumentFamily.Drums ? $"{Name}: drums" : $"{Name}: {InstrumentFamilies.SoundName(Program)}";
}

/// <summary>
/// A way a new song starts: its tracks, in order. <paramref name="FilePath"/> is the .gp file of a template the person saved ("" for a ready one). Key, time and tempo are never part of
/// a template: they come from the New song window.
/// </summary>
public sealed record SongTemplate(string Name, IReadOnlyList<TemplateTrack> Tracks, string FilePath = "")
{
    public bool IsOwn => FilePath.Length > 0;

    public override string ToString() => Name;

    /// <summary>The tracks with their sounds in one sentence, for the line under the Start from list.</summary>
    public string Description => string.Join(". ", Tracks.Select(track => track.Description)) + ".";
}

/// <summary>The four ready templates of the Start from list in New song, and how the last one used is found again.</summary>
public static class SongTemplates
{
    private const int AcousticGuitarSteel = 25;
    private const int ElectricGuitarClean = 27;
    private const int ElectricBassFinger = 33;
    private const int AcousticGrandPiano = 0;

    private static readonly int[] GuitarTuning = AddTrackChoices.TuningsFor(InstrumentFamily.Guitars)[0].LowToHigh;
    private static readonly int[] BassTuning = AddTrackChoices.TuningsFor(InstrumentFamily.Bass)[0].LowToHigh;

    /// <summary>Guitar and bass, Band, Piano and Drums: the first is the default of a first start.</summary>
    public static IReadOnlyList<SongTemplate> BuiltIn { get; } =
    [
        new("Guitar and bass",
        [
            new("Guitar", InstrumentFamily.Guitars, AcousticGuitarSteel, GuitarTuning),
            new("Bass", InstrumentFamily.Bass, ElectricBassFinger, BassTuning),
        ]),
        new("Band",
        [
            new("Guitar", InstrumentFamily.Guitars, ElectricGuitarClean, GuitarTuning),
            new("Bass", InstrumentFamily.Bass, ElectricBassFinger, BassTuning),
            new("Piano", InstrumentFamily.Keys, AcousticGrandPiano),
            new("Drums", InstrumentFamily.Drums, 0),
        ]),
        new("Piano", [new("Piano", InstrumentFamily.Keys, AcousticGrandPiano)]),
        new("Drums", [new("Drums", InstrumentFamily.Drums, 0)]),
    ];

    /// <summary>The template the list starts on: the one named <paramref name="lastUsed"/> (the ready ones, then the saved ones), else the first ready one.</summary>
    public static SongTemplate Choose(IReadOnlyList<SongTemplate> all, string lastUsed) =>
        all.FirstOrDefault(template => template.Name.Equals(lastUsed, StringComparison.OrdinalIgnoreCase)) ?? all[0];

    /// <summary>The remembered name after a rename: the new one when the renamed template is the remembered one.</summary>
    public static string RememberedName(string remembered, string oldName, string newName) =>
        remembered.Equals(oldName, StringComparison.OrdinalIgnoreCase) ? newName : remembered;

    /// <summary>
    /// The name to choose after a saved template was renamed (<paramref name="newName"/>) or deleted (no new name): the chosen one stays,
    /// it follows its own rename, and "" (the first ready one) when it was the deleted one. A change that did not work leaves the choice.
    /// </summary>
    public static string ChosenAfter(string chosen, string changed, string? newName, bool hasWorked)
    {
        if (!hasWorked)
        {
            return chosen;
        }

        if (newName is not null)
        {
            return RememberedName(chosen, changed, newName);
        }

        return chosen.Equals(changed, StringComparison.OrdinalIgnoreCase) ? "" : chosen;
    }

    /// <summary>Whether a name belongs to a ready template (a saved template may not take it).</summary>
    public static bool IsBuiltInName(string name) => BuiltIn.Any(template => template.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
}
