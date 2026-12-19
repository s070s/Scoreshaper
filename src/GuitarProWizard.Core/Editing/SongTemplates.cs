using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One track a song template starts with: its name, family and General MIDI sound (a sound of the 128-sound list, see <see cref="AddTrackChoices"/>), and for a guitar or bass the
/// open strings, lowest first (null: the usual tuning). A drum track has no sound or tuning of its own.
/// </summary>
public sealed record TemplateTrack(string Name, InstrumentFamily Family, int Program, IReadOnlyList<int>? Tuning = null)
{
    private const string UnnamedTrack = "Track";

    /// <summary>The track as a template keeps it: the name (a blank name becomes "Track"), the sound and the tuning of its strings; null for a track that has strings but no guitar or bass sound.</summary>
    public static TemplateTrack? Of(Track track)
    {
        bool isDrums = track.IsPercussion;
        int program = isDrums ? 0 : (int)track.PlaybackInfo.Program;
        var family = isDrums ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(program);
        string name = string.IsNullOrWhiteSpace(track.Name) ? UnnamedTrack : track.Name.Trim();
        var stringedStaff = track.Staves.FirstOrDefault(staff => staff.IsStringed);
        if (stringedStaff is null)
        {
            return new TemplateTrack(name, family, program);
        }

        return family is InstrumentFamily.Guitars or InstrumentFamily.Bass ? new TemplateTrack(name, family, program, Tunings.LowToHigh(stringedStaff)) : null;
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

    /// <summary>Whether a name belongs to a ready template (a saved template may not take it).</summary>
    public static bool IsBuiltInName(string name) => BuiltIn.Any(template => template.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
}
