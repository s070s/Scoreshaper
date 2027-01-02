namespace GuitarProWizard.Core.Settings;

/// <summary>A preset as the app's task list shows it: its group heading and one plain sentence about what it does.</summary>
public sealed record PresetInfo(string Name, string Group, string Description)
{
    /// <summary>A screen reader reads an entry of the preset list by this text, so it is the name and not "PresetInfo { Name = ... }".</summary>
    public override string ToString() => ListName;

    /// <summary>"Full version" for a preset the Demo shows but cannot run, else "".</summary>
    public string Mark { get; init; } = "";

    /// <summary>The name in the list, with the mark behind it.</summary>
    public string ListName => Mark.Length > 0 ? $"{Name} · {Mark}" : Name;
}

/// <summary>One quick-choice button: its label and the preset groups it stands for.</summary>
public sealed record PresetQuickChoice(string Label, IReadOnlyList<string> Groups);

/// <summary>Plain-language groups and descriptions for the built-in presets, so a musician knows what each one does.</summary>
public static class PresetGuide
{
    public const string MyPresetsGroup = "My presets";
    public const string PrintSheetsGroup = "Print sheets";
    private const string MyPresetDescription = "A preset you saved with \"Save as preset\".";
    private const string CustomDescription = "Your own settings, changed under \"All settings\" (the gear at the top right).";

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
            "Cuts each song into parts of about 16 bars and leaves out music that repeats, in blocks of 2 bars or more."),
        ["Practice parts of 4 bars"] = (PracticeParts, "Cuts each song into parts of 4 bars."),
        ["Practice parts of 8 bars"] = (PracticeParts, "Cuts each song into parts of 8 bars."),
        ["Practice parts of 16 bars"] = (PracticeParts, "Cuts each song into parts of 16 bars."),
        ["Practice parts of 32 bars"] = (PracticeParts, "Cuts each song into parts of 32 bars."),
        ["Practice parts of 4 bars, repeats left out"] = (PracticeParts, "4-bar parts; a part that sounds like an earlier one is left out."),
        ["Practice parts of 1 beat"] = (PracticeParts, "Very short parts of one beat each, for the hardest spots: about one part per beat, many small files; where a note other than a drum hit is held over the beat, the part is longer. Beats left over stay with the piece before them, and at a bar line every part ends."),
        ["Practice parts of 2 beats"] = (PracticeParts, "Short parts of 2 beats each: about one part per two beats, many small files; where a note other than a drum hit is held over the beat, the part is longer. Beats left over stay with the piece before them, and at a bar line every part ends."),
        ["Practice parts of 2 beats, repeats left out"] = (PracticeParts, "2-beat parts; a part that sounds like an earlier one is left out. About one part per two beats; where a note other than a drum hit is held over the beat, the part is longer. Beats left over stay with the piece before them, and at a bar line every part ends."),
        ["Practice parts by section"] = (PracticeParts, "One part per section (intro, verse, chorus …), from the song's markers or found from the music. A section shorter than 4 bars joins its neighbour, and one longer than 32 bars is cut into shorter parts."),
        ["Practice parts by section, repeats left out"] = (PracticeParts, "One part per section; a section that sounds like an earlier one is left out. A section shorter than 4 bars joins its neighbour, and one longer than 32 bars is cut into shorter parts."),
        ["Practice parts between repeat signs"] = (PracticeParts, "One part per repeated block (between repeat signs)."),
        ["Practice parts cut at empty bars"] = (PracticeParts, "Cuts where the music stops for a few bars."),
        ["Practice parts of equal length, 4 per song"] = (PracticeParts, "Cuts each song into 4 parts of about the same length."),
        [BuiltInPresets.PrintableSheetsPerInstrumentPresetName] = (PrintSheetsGroup,
            "One part per section, each once, as a Guitar Pro file plus a printable PDF sheet for each kind of instrument (guitars, bass, drums …). Parts without a note are left out. A section shorter than 4 bars joins its neighbour, and one longer than 32 bars is cut into shorter parts."),
        [BuiltInPresets.PrintableSheetsPresetName] = (PrintSheetsGroup,
            "One part per section, each once, as a Guitar Pro file plus one printable PDF sheet with the whole band (longer: every line is spaced by its busiest instrument). A section shorter than 4 bars joins its neighbour, and one longer than 32 bars is cut into shorter parts."),
        [BuiltInPresets.OneBarRiffsPresetName] = (PracticeParts,
            "Every 1-bar riff of each instrument once in all your songs; the same riff in another key or octave counts once."),
        ["Whole songs, repeats left out"] = (Duplicates, "Keeps whole songs, but leaves out bars that repeat earlier music."),
        ["Whole songs, repeats left out in any key"] = (Duplicates,
            "Keeps whole songs, leaves out bars that repeat earlier music, also when repeated higher or lower."),
        [BuiltInPresets.ConvertOnlyPresetName] = (WholeSongs,
            "Changes nothing in the music: every song is only converted. Under \"All settings\", \"Save as\" also offers MusicXML and a text tab (one .txt per song with every string track)."),
        ["Whole songs as MIDI files"] = (WholeSongs, "Turns every song, Guitar Pro files too, into a MIDI file."),
        ["Whole songs as Guitar Pro files"] = (WholeSongs, "Saves every song as a Guitar Pro 7 file (.gp): turns MIDI, MusicXML and old .gp3-.gp5 files into Guitar Pro tab."),
        ["Whole songs, repeat signs written out"] = (WholeSongs, "Writes repeat signs and endings out as plain bars. D.C., D.S. and Coda jumps stay as signs; after such a jump the written-out repeats are played again."),
        ["Whole songs, plain notes only"] = (WholeSongs, "Takes out lyrics, chord names, markers, texts, dynamics and playing techniques: just the notes."),
        ["Whole songs, one file per family"] = (Instruments, "One file for each kind of instrument (guitars, bass, drums …)."),
        ["Whole songs, one file per track"] = (Instruments, "One file for each track."),
        [BuiltInPresets.FilesPerInstrumentPresetName] = (Instruments,
            "Cuts each song into parts of about 16 bars, leaves out music that repeats, and saves a set of files for each kind of instrument (guitars, bass, drums …). Parts without a note are left out."),
        ["Whole songs, guitars only"] = (Instruments, "Keeps only the guitar tracks."),
        ["Whole songs, bass only"] = (Instruments, "Keeps only the bass tracks."),
        ["Whole songs, drums only"] = (Instruments, "Keeps only the drum tracks."),
        ["MIDI backing track without guitars"] = (BackingTracks, "A MIDI file of the song without the guitars, to play along with."),
        ["MIDI backing track without bass"] = (BackingTracks, "A MIDI file of the song without the bass, to play along with."),
        ["MIDI backing track without drums"] = (BackingTracks, "A MIDI file of the song without the drums, to play along with."),
        ["Tracks split into low and high at middle C"] = (TrackChanges, "Splits guitar and keyboard tracks into a low and a high track at middle C."),
        ["Guitar tracks merged into one track"] = (TrackChanges,
            "Joins all guitar tracks into one track. A song whose guitars need more than four voices in a bar, or do not fit on the first guitar's strings, fails. In playback and MIDI files a slide or bend of one guitar then also moves the notes of the other guitars that sound at the same moment, because a track has one pitch control. The Guitar Pro file and the sheet are right."),
        ["Tracks in standard order"] = (TrackChanges, "Puts the tracks in the order vocals, guitars, keys, bass, drums."),
        ["Songs moved to C Major"] = (KeyAndTuning,
            "Moves every song to C major / A minor. The key is found from the notes; songs that fit several keys wait for you to pick one. A song with a guitar or bass note that cannot be played after the move fails."),
        ["Songs retuned to standard tuning"] = (KeyAndTuning, "Rewrites guitar and bass parts for standard tuning; every note sounds the same. A song with a note lower than the new lowest string fails and is not written; most songs in lower tunings do."),
        ["Songs retuned to Drop D"] = (KeyAndTuning, "Rewrites guitar and bass parts for Drop D; every note sounds the same. A song with a note lower than the new lowest string fails and is not written; most songs in lower tunings do."),
        ["Practice parts of 4 bars at 70, 85 and 100 percent speed"] = (KeyAndTuning,
            "4-bar parts at 70%, 85% and full speed, plus a file per part that gets faster each time round; a part that sounds like an earlier one is left out."),
        ["Catalogue of all songs, no new song files"] = (Library,
            "Makes a list of all your songs (key, tuning, tempo, length, level …) without making new song files."),
    };

    /// <summary>The quick-choice buttons under the preset list: a label and the groups of presets it shows.</summary>
    public static readonly IReadOnlyList<PresetQuickChoice> QuickChoices =
    [
        new("Practice parts", [PracticeParts]),
        new("Whole songs", [WholeSongs, Duplicates]),
        new("Instruments", [Instruments]),
        new("Key and tuning", [KeyAndTuning]),
    ];

    /// <summary>The group and description of any preset name: built-in, Custom, or one the musician saved.</summary>
    public static PresetInfo Describe(string name) => Describe(name, ProductInfo.IsDemo);

    /// <summary>The same; the Demo marks the presets it cannot run.</summary>
    public static PresetInfo Describe(string name, bool isDemo)
    {
        if (Guide.TryGetValue(name, out var guide))
        {
            bool isMarked = isDemo && DemoFeatures.NeededByPreset(name) is not null;
            return new PresetInfo(name, guide.Group, guide.Description + TwoFormatsSentence(name)) { Mark = isMarked ? DemoFeatures.PresetMark : "" };
        }

        string description = name == BuiltInPresets.CustomPresetName ? CustomDescription : MyPresetDescription;
        return new PresetInfo(name, MyPresetsGroup, description);
    }

    /// <summary>The added sentence is shown under the button but not searched, or "midi" and "guitar" would match almost every preset.</summary>
    public const string TwoFormatsText = " Saves each file as Guitar Pro and MIDI.";

    /// <summary>The ending for a preset that saves both formats, which is the default, so the files it makes are no surprise.</summary>
    private static string TwoFormatsSentence(string name) =>
        BuiltInPresets.Create(name).Output.Format == OutputFormat.GuitarProAndMidi ? TwoFormatsText : "";
}
