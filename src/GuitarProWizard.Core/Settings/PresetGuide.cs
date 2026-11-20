namespace GuitarProWizard.Core.Settings;

/// <summary>A preset as the app's task list shows it: its group heading and one plain sentence about what it does.</summary>
public sealed record PresetInfo(string Name, string Group, string Description)
{
    /// <summary>A screen reader reads an entry of the preset list by this text, so it is the name and not "PresetInfo { Name = ... }".</summary>
    public override string ToString() => Name;
}

/// <summary>Plain-language groups and descriptions for the built-in presets, so a musician knows what each one does.</summary>
public static class PresetGuide
{
    public const string MyPresetsGroup = "My presets";
    private const string MyPresetDescription = "A preset you saved with \"Save as preset\".";
    private const string CustomDescription = "Your own settings, changed under \"Show all settings\".";

    private const string PracticeParts = "Practice parts";
    private const string Duplicates = "Leave out repeated music";
    private const string WholeSongs = "Whole songs";
    private const string Instruments = "Instruments";
    private const string BackingTracks = "Play-along backing tracks";
    private const string TrackChanges = "Track changes";
    private const string KeyAndTuning = "Key, tuning and speed";
    private const string Library = "Song library";

    private static readonly Dictionary<string, (string Group, string Description)> Guide = new()
    {
        [BuiltInPresets.DefaultPresetName] = (PracticeParts,
            "Cuts each song into parts of about 16 bars and leaves out music that repeats, so you practice each riff once."),
        ["Every 4 bars"] = (PracticeParts, "Cuts each song into parts of 4 bars."),
        ["Every 8 bars"] = (PracticeParts, "Cuts each song into parts of 8 bars."),
        ["Every 16 bars"] = (PracticeParts, "Cuts each song into parts of 16 bars."),
        ["Every 32 bars"] = (PracticeParts, "Cuts each song into parts of 32 bars."),
        ["Practice loops: 4 bars, each once"] = (PracticeParts, "4-bar loops; a loop that sounds like an earlier one is left out."),
        ["Every beat"] = (PracticeParts, "Very short loops of one beat each, for the hardest spots: one part per beat, many small files."),
        ["Every 2 beats"] = (PracticeParts, "Short loops of 2 beats each: many small files."),
        ["Every 2 beats, each once"] = (PracticeParts, "2-beat loops; a loop that sounds like an earlier one is left out."),
        ["By sections"] = (PracticeParts, "One part per section (intro, verse, chorus …), from the song's markers or found from the music."),
        ["Each section once"] = (PracticeParts, "One part per section; a section that sounds like an earlier one is left out."),
        ["By repeats"] = (PracticeParts, "One part per repeated block (between repeat signs)."),
        ["By empty bars"] = (PracticeParts, "Cuts where the music stops for a few bars."),
        ["Equal parts"] = (PracticeParts, "Cuts each song into 4 parts of about the same length."),
        [BuiltInPresets.PrintableSheetsPerInstrumentPresetName] = (PracticeParts,
            "One part per section, each once, as a Guitar Pro file plus a printable PDF sheet for each kind of instrument (guitars, bass, drums …)."),
        [BuiltInPresets.PrintableSheetsPresetName] = (PracticeParts,
            "Like the one above, with the whole band on one sheet (longer: every line is spaced by its busiest instrument)."),
        [BuiltInPresets.OneBarRiffsPresetName] = (PracticeParts,
            "Every 1-bar riff of each instrument once in all your songs; the same riff in another key or octave counts once."),
        ["Remove duplicate Patterns"] = (Duplicates, "Keeps whole songs, but leaves out bars that repeat earlier music."),
        ["Remove duplicate Patterns in any key"] = (Duplicates,
            "Like the one above, and music repeated higher or lower also counts as a repeat."),
        ["Whole song → MIDI"] = (WholeSongs, "Turns every song into a MIDI file."),
        ["Whole song → Guitar Pro"] = (WholeSongs, "Saves every song as a Guitar Pro 7 file (.gp), for example to update old .gp3-.gp5 files."),
        ["Whole song, repeats written out"] = (WholeSongs, "Writes repeat signs out as plain bars, so the song plays straight through."),
        ["Plain notes only"] = (WholeSongs, "Takes out lyrics, chord names, markers, dynamics and playing techniques: just the notes."),
        ["One file per instrument"] = (Instruments, "One file for each kind of instrument (guitars, bass, drums …)."),
        ["One file per track"] = (Instruments, "One file for each track."),
        ["Split guitar, bass and drums separately"] = (Instruments,
            "Practice parts of about 16 bars, with separate files for guitars, bass and drums."),
        ["Split every track separately"] = (Instruments, "Practice parts for every track on its own."),
        ["Split every instrument separately"] = (Instruments, "Practice parts for every kind of instrument on its own."),
        ["Guitars only"] = (Instruments, "Keeps only the guitar tracks."),
        ["Bass only"] = (Instruments, "Keeps only the bass tracks."),
        ["Drums only"] = (Instruments, "Keeps only the drum tracks."),
        ["Backing track without guitars → MIDI"] = (BackingTracks, "A MIDI file of the song without the guitars, to play along with."),
        ["Backing track without bass → MIDI"] = (BackingTracks, "A MIDI file of the song without the bass, to play along with."),
        ["Backing track without drums → MIDI"] = (BackingTracks, "A MIDI file of the song without the drums, to play along with."),
        ["Split track by pitch"] = (TrackChanges, "Splits guitar and keyboard tracks into a low and a high track at middle C."),
        ["Merge tracks"] = (TrackChanges, "Joins all guitar tracks into one track."),
        ["Standard track order"] = (TrackChanges, "Puts the tracks in the order vocals, guitars, keys, bass, drums."),
        ["Move every song to C/Am"] = (KeyAndTuning,
            "Moves every song to C major / A minor. The key is found from the notes; songs that fit several keys wait for you to pick one."),
        ["Retune to standard"] = (KeyAndTuning, "Rewrites guitar and bass parts for standard tuning; every note sounds the same."),
        ["Retune to Drop D"] = (KeyAndTuning, "Rewrites guitar and bass parts for Drop D; every note sounds the same."),
        ["Practice loops at 70, 85 and 100%"] = (KeyAndTuning,
            "4-bar loops at 70%, 85% and full speed, plus a file per loop that gets faster each time round."),
        ["Library catalog only"] = (Library,
            "Makes a list of all your songs (key, tuning, tempo, length, level …) without making new song files."),
    };

    /// <summary>The group and description of any preset name: built-in, Custom, or one the musician saved.</summary>
    public static PresetInfo Describe(string name)
    {
        if (Guide.TryGetValue(name, out var guide))
        {
            return new PresetInfo(name, guide.Group, guide.Description + TwoFormatsSentence(name));
        }

        string description = name == BuiltInPresets.CustomPresetName ? CustomDescription : MyPresetDescription;
        return new PresetInfo(name, MyPresetsGroup, description);
    }

    private const string TwoFormatsText = " Saves each file as Guitar Pro and MIDI.";

    /// <summary>The ending for a preset that saves both formats, which is the default, so the files it makes are no surprise.</summary>
    private static string TwoFormatsSentence(string name) =>
        BuiltInPresets.Create(name).Output.Format == OutputFormat.GuitarProAndMidi ? TwoFormatsText : "";

    /// <summary>True when every built-in preset has its own description (checked by a test).</summary>
    public static bool DescribesEveryBuiltInPreset() => BuiltInPresets.Names.All(Guide.ContainsKey);
}
