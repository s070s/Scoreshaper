using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Settings;

/// <summary>All settings for one batch run. Defaults follow spec sections 4–10.</summary>
public sealed class WizardSettings
{
    /// <summary>Raise by one whenever the meaning of a saved setting changes, and add the upgrade step to SettingsStore.Upgrade.</summary>
    public const int CurrentFormatVersion = 1;

    /// <summary>The settings format the file was saved in; 0 for files saved by 1.0 and 1.1, before it was written.</summary>
    public int FormatVersion { get; set; }

    /// <summary>The version of the program that saved the file, like "2.10.0"; empty in files of earlier versions.</summary>
    public string AppVersion { get; set; } = "";

    public string PresetName { get; set; } = BuiltInPresets.DefaultPresetName;
    public InputSettings Input { get; set; } = new();
    public SplitSettings Split { get; set; } = new();
    public MatchSettings Match { get; set; } = new();
    public DuplicateSettings Duplicates { get; set; } = new();
    public TrackSettings Tracks { get; set; } = new();
    public KeepSettings Keep { get; set; } = new();
    public PitchSettings Pitch { get; set; } = new();
    public PracticeSettings Practice { get; set; } = new();
    public LibrarySettings Library { get; set; } = new();
    public OutputSettings Output { get; set; } = new();
    public SheetSettings Sheets { get; set; } = new();
    public RunSettings Run { get; set; } = new();

    /// <summary>The preset the settings were made from before a change made them "Custom", for "Reset to the preset"; "" when there is none.</summary>
    public string PresetBeforeCustom { get; set; } = "";

    /// <summary>Names of the teaching tips already shown, so each one appears once. Old settings files have none and load an empty list.</summary>
    public List<string> SeenTips { get; set; } = [];

    /// <summary>The Editor's recent and pinned songs. Old settings files have none and load an empty list.</summary>
    public EditorSettings Editor { get; set; } = new();

    /// <summary>Theme, main colour and motion of the window. Old settings files have none and load the defaults.</summary>
    public LookSettings Look { get; set; } = new();

    /// <summary>Which MIDI keyboards are used, by name. Old settings files have none and load empty lists.</summary>
    public MidiInputSettings MidiInput { get; set; } = new();

    /// <summary>Which sound plays (Windows' or ScoreShaper's) and its sound bank. Old settings files have none and load the defaults.</summary>
    public SoundSettings Sound { get; set; } = new();

    /// <summary>The copy of the Audio Add-on (version, folder, list's creation time) whose files were all checked (SHA-256) and passed; "" = never.</summary>
    public string CheckedAddonVersion { get; set; } = "";

    public bool HasSeenTip(string tipName) => SeenTips.Contains(tipName);

    /// <summary>Records that a tip was shown (once; a second call changes nothing).</summary>
    public void MarkTipSeen(string tipName)
    {
        if (!HasSeenTip(tipName))
        {
            SeenTips.Add(tipName);
        }
    }

    /// <summary>
    /// False when a hand-edited settings file left out a section, list or text (it reads as null), which the app
    /// cannot use; such a file counts as damaged.
    /// </summary>
    public bool HasAllParts()
    {
        object?[] sections = [AppVersion, PresetName, Input, Split, Match, Duplicates, Tracks, Keep, Pitch, Practice, Library, Output, Sheets, Run, SeenTips, Editor, Look, MidiInput, Sound, CheckedAddonVersion, PresetBeforeCustom];
        if (sections.Any(section => section == null))
        {
            return false;
        }

        object?[] inner =
        [
            Input.InputFolder, Input.FileTypes, Input.KeyChoices, Tracks.KeepTracks, Tracks.AnalysisRule, Tracks.Operations,
            Pitch.TargetKey, Pitch.CustomTuning, Pitch.RetuneTracks, Practice.Speeds,
            Library.Tunings, Library.Keys, Output.OutputFolder, Output.FileNameTemplate, Editor.RecentSongs, Editor.RecentTimeSignatures, Editor.PinnedSongs, Editor.NewSongTranscriber, Editor.NewSongCopyright, Editor.NewSongTemplate, Editor.RollBendLimits, Editor.KeyOverrides,
            Editor.SongViews, Editor.RollGridStep, Editor.RollScaleName, Editor.RollStampChord, Editor.RollSideBarButtons,
            MidiInput.OnDevices, MidiInput.OffDevices, Sound.BankPath,
        ];
        return inner.All(part => part != null)
            && Tracks.Operations.All(HasAllTexts)
            && Input.KeyChoices.All(choice => choice is { File: not null, Key: not null, Stamp: not null })
            && Editor.SongViews.All(entry => entry is { Path: not null })
            && Editor.RollBendLimits.All(entry => entry is { TrackName: not null });
    }

    private static bool HasAllTexts(TrackOperationSettings operation) =>
        operation is
        {
            Rule: not null, ReplaceText: not null, WithText: not null, FamilyOrder: not null, NewName: not null, SplitNote: not null,
            PitchRanges: not null,
        };

    public WizardSettings Clone()
    {
        string json = JsonSerializer.Serialize(this, CloneJsonContext.Default.WizardSettings);
        return JsonSerializer.Deserialize(json, CloneJsonContext.Default.WizardSettings)!;
    }
}

/// <summary>Input file endings: the one list used by the defaults, the scanner and the app's tick boxes.</summary>
public static class InputFileTypes
{
    public const string GuitarPro7 = ".gp";
    public const string GuitarPro6 = ".gpx";
    public const string GuitarPro5 = ".gp5";
    public const string GuitarPro4 = ".gp4";
    public const string GuitarPro3 = ".gp3";
    public const string Midi = ".mid";
    public const string MidiLong = ".midi";

    /// <summary>A MIDI file in a RIFF wrapper; it is read whenever .mid is ticked, so it has no tick box of its own.</summary>
    public const string MidiRiff = ".rmi";

    /// <summary>A karaoke file, which is a MIDI file; like .rmi it is read whenever .mid is ticked.</summary>
    public const string MidiKaraoke = ".kar";

    public const string MusicXml = ".musicxml";
    public const string MusicXmlPlain = ".xml";
    public const string MusicXmlCompressed = ".mxl";
    public const string AlphaTex = ".atex";
    public const string AlphaTexLong = ".alphatex";

    /// <summary>The endings ticked by default: everything except plain .xml, which many non-music files use too.</summary>
    public static IReadOnlyList<string> Defaults { get; } =
        [GuitarPro7, GuitarPro6, GuitarPro5, GuitarPro4, GuitarPro3, Midi, MidiLong, MusicXml, MusicXmlCompressed, AlphaTex, AlphaTexLong];

    /// <summary>Every ending the app can read.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Defaults, MusicXmlPlain, MidiRiff, MidiKaraoke];

    /// <summary>True for a kind of MIDI file that has no tick box of its own: the one for .mid reads it.</summary>
    public static bool GoesWithMidi(string extension) =>
        extension.Equals(MidiRiff, StringComparison.OrdinalIgnoreCase) || extension.Equals(MidiKaraoke, StringComparison.OrdinalIgnoreCase);
}

public sealed class InputSettings
{
    public string InputFolder { get; set; } = "";
    public bool IncludeSubfolders { get; set; } = true;
    public List<string> FileTypes { get; set; } = [.. InputFileTypes.Defaults];

    /// <summary>
    /// Keys picked for songs whose key was unclear (several keys fit equally well), so "Move to key" can move them.
    /// Kept with the input folder because they belong to its songs.
    /// </summary>
    public List<KeyChoice> KeyChoices { get; set; } = [];
}

/// <summary>
/// The key picked for one song: File is its path inside the input folder, Key is like "G/Em", Stamp says which version
/// of the song file it was picked for ("" = unknown, for choices saved by older versions or typed on the command line).
/// </summary>
public sealed class KeyChoice
{
    public string File { get; set; } = "";
    public string Key { get; set; } = "";
    public string Stamp { get; set; } = "";

    /// <summary>
    /// The size of a song file and the sum of its bytes, so a choice can be forgotten when the song changes. Not the time of the
    /// last change: USB sticks round it, and shift it with daylight saving time. "" when the file cannot be read.
    /// </summary>
    public static string StampOf(string filePath)
    {
        var info = new FileInfo(filePath);
        string sum = info.Exists ? Library.FileSum.OfFile(filePath) : "";
        return sum.Length > 0 ? $"{info.Length}-{sum}" : "";
    }

    /// <summary>
    /// The choice for a song: the one of its path while it is current, else one picked for a file with the same content (the song was
    /// moved or copied), or null. The file is read only when a choice has its size.
    /// </summary>
    public static KeyChoice? Find(IReadOnlyList<KeyChoice> choices, string relativePath, string sourcePath)
    {
        var ofPath = choices.FirstOrDefault(choice => choice.File.Equals(relativePath, StringComparison.OrdinalIgnoreCase));
        if (ofPath?.IsCurrentFor(sourcePath) == true)
        {
            return ofPath;
        }

        var info = new FileInfo(sourcePath);
        if (!info.Exists)
        {
            return null;
        }

        string sizePart = $"{info.Length}-";
        var sameSize = choices.Where(choice => choice.Stamp.StartsWith(sizePart, StringComparison.Ordinal)).ToList();
        if (sameSize.Count == 0)
        {
            return null;
        }

        string stamp = StampOf(sourcePath);
        return sameSize.FirstOrDefault(choice => choice.Stamp == stamp);
    }

    /// <summary>False when the song file changed since the key was picked, so the pick is forgotten.</summary>
    public bool IsCurrentFor(string filePath) => string.IsNullOrEmpty(Stamp) || Stamp == StampOf(filePath) || Stamp == StampWithTimeOf(filePath);

    /// <summary>The stamp older versions saved; it still counts when it fits exactly.</summary>
    private static string StampWithTimeOf(string filePath)
    {
        var info = new FileInfo(filePath);
        return info.Exists ? $"{info.Length}-{info.LastWriteTimeUtc.Ticks}" : "";
    }
}

public sealed class SplitSettings
{
    public SplitMethod Method { get; set; } = SplitMethod.EveryNBars;
    public int BarsPerPart { get; set; } = 16;
    /// <summary>Every N beats: beats per part (a quarter note; a dotted quarter in 6/8, 9/8 and 12/8). Parts never cross a bar line.</summary>
    public int BeatsPerPart { get; set; } = 2;
    public bool UseSectionMarkers { get; set; } = true;
    public bool FindSectionsFromMusic { get; set; } = true;
    public int NumberOfParts { get; set; } = 4;
    public int EmptyBarsInRow { get; set; } = 2;
    public int MinimumBarsPerPart { get; set; } = 4;
    public int MaximumBarsPerPart { get; set; } = 32;
    /// <summary>Not used any more (no method moves its cuts); kept so saved settings still load.</summary>
    public int SnapWithinBars { get; set; } = 2;
    public bool KeepRepeatBlocksWhole { get; set; } = true;
    public bool AllowShorterLastPart { get; set; } = true;
    public bool LeaveOutEmptyBars { get; set; } = true;
    public bool WriteOutRepeats { get; set; }
    /// <summary>Parts in which the output tracks play no note are not written (for example a silent 1-bar riff).</summary>
    public bool LeaveOutSilentParts { get; set; }
}

public sealed class MatchSettings
{
    public CompareMode Compare { get; set; } = CompareMode.NotesAndRhythm;
    public bool TransposedCopiesMatch { get; set; }
    public bool OctaveCopiesMatch { get; set; }
    /// <summary>50–100. Below 100 = "nearly the same".</summary>
    public int SimilarityPercent { get; set; } = 100;
    public bool MatchAcrossTracks { get; set; }
    public int MinimumPatternBars { get; set; } = 2;
    public int MaximumPatternBars { get; set; } = 16;
}

public sealed class DuplicateSettings
{
    public DuplicateRemovalMode Mode { get; set; } = DuplicateRemovalMode.Both;
    public int CopiesToKeep { get; set; } = 1;
    public KeepWhichCopies Keep { get; set; } = KeepWhichCopies.First;
    /// <summary>
    /// After the run, a part with exactly the same music (as "Compare", "Match transposed" and "Match octave copies"
    /// say) as a part of another song, or another track of the same instrument family, is left out too.
    /// </summary>
    public bool AcrossSongs { get; set; }
}

public sealed class TrackSettings
{
    /// <summary>Track rule for output tracks ("All" = every track).</summary>
    public string KeepTracks { get; set; } = "All";
    public AnalysisTracksMode AnalysisMode { get; set; } = AnalysisTracksMode.OutputTracks;
    /// <summary>Used only when AnalysisMode is TrackRule.</summary>
    public string AnalysisRule { get; set; } = "";
    public OutputFilesMode OutputFiles { get; set; } = OutputFilesMode.AllTogether;
    public List<TrackOperationSettings> Operations { get; set; } = [];
}

/// <summary>One row of the ordered track operation list (spec 7.3).</summary>
public sealed class TrackOperationSettings
{
    public TrackOperationKind Kind { get; set; } = TrackOperationKind.Remove;
    public string Rule { get; set; } = "All";
    public int Copies { get; set; } = 1;
    public string ReplaceText { get; set; } = "";
    public string WithText { get; set; } = "";
    /// <summary>Family order for Reorder, e.g. "Vocals, Guitars, Keys, Bass, Drums".</summary>
    public string FamilyOrder { get; set; } = "";
    /// <summary>Merge: new track name; empty = first track's name.</summary>
    public string NewName { get; set; } = "";
    /// <summary>Split by pitch: split note (used when PitchRanges is empty).</summary>
    public string SplitNote { get; set; } = "C4";
    /// <summary>Split by pitch: ranges like "E1-B2, C3-B4, C5-". Wins over SplitNote when set.</summary>
    public string PitchRanges { get; set; } = "";
    public OperationTiming When { get; set; } = OperationTiming.BeforeSplit;
}

public sealed class KeepSettings
{
    public bool Lyrics { get; set; } = true;
    public bool ChordNames { get; set; } = true;
    public bool SectionMarkers { get; set; } = true;
    public bool Dynamics { get; set; } = true;
    public bool PlayingTechniques { get; set; } = true;
    public bool Texts { get; set; } = true;
}

/// <summary>Transpose, move to a key, and retune (spec "Pitch").</summary>
public sealed class PitchSettings
{
    public TransposeMode Mode { get; set; } = TransposeMode.Off;
    /// <summary>BySemitones: -24 to 24, not 0.</summary>
    public int Semitones { get; set; } = 2;
    /// <summary>ToKey: the key every song moves to, like "C Major" (older settings hold "C/Am", read as C Major).</summary>
    public string TargetKey { get; set; } = "C/Am";
    public TransposeDirection Direction { get; set; } = TransposeDirection.Nearest;
    public RetuneTarget Retune { get; set; } = RetuneTarget.Off;
    /// <summary>Custom retune: notes with octaves, lowest string first, like "D2 A2 D3 G3 B3 E4".</summary>
    public string CustomTuning { get; set; } = "D2 A2 D3 G3 B3 E4";
    /// <summary>Track rule for the tracks that are retuned.</summary>
    public string RetuneTracks { get; set; } = "Guitars, Bass";
}

/// <summary>Practice tempo versions (spec "Practice speeds").</summary>
public sealed class PracticeSettings
{
    /// <summary>Speeds in percent of the song's tempo, like "70, 85, 100"; "100" = normal files only.</summary>
    public string Speeds { get; set; } = "100";
    /// <summary>Also one file per part that plays the part once at each speed, slowest first.</summary>
    public bool SpeedUpFile { get; set; }
}

/// <summary>Library tools: exact copies, same-music songs, catalog and filters (spec "Library").</summary>
public sealed class LibrarySettings
{
    public CopyMode ExactCopies { get; set; } = CopyMode.Keep;
    /// <summary>Songs with exactly the same music as an earlier song (by path) write nothing and are reported.</summary>
    public bool SkipSameMusic { get; set; }
    public bool WriteCatalog { get; set; } = true;
    /// <summary>Filters; empty or 0 = no filter.</summary>
    public string Tunings { get; set; } = "";
    public string Keys { get; set; } = "";
    public int MinimumTempo { get; set; }
    public int MaximumTempo { get; set; }
    public int MinimumLevel { get; set; } = SongLevels.Lowest;
    public int MaximumLevel { get; set; } = SongLevels.Highest;
}

/// <summary>The difficulty scale shared by the settings, checks and the level formula.</summary>
public static class SongLevels
{
    public const int Lowest = 1;
    public const int Highest = 10;
}

public sealed class OutputSettings
{
    public string OutputFolder { get; set; } = "";
    public OutputFormat Format { get; set; } = OutputFormat.GuitarProAndMidi;
    public bool FolderPerSong { get; set; } = true;
    public bool FolderPerTrack { get; set; } = true;
    /// <summary>The first folder level is the instrument family of the part's tracks (Guitars, Bass, Drums …).</summary>
    public bool FolderPerInstrument { get; set; }
    public string FileNameTemplate { get; set; } = "{song} - {part:00} - {section}";
    public ExistingFileMode IfFileExists { get; set; } = ExistingFileMode.Skip;
    /// <summary>The Editor keeps a backup copy of a song with unsaved changes every this many minutes (1 to 30). Old settings files have none and load 5.</summary>
    public int BackupMinutes { get; set; } = EditorBackups.DefaultMinutes;

    /// <summary>The most empty bars that can be put between parts joined for dragging.</summary>
    public const int MostDragGapBars = 4;

    private int dragGapBars;

    /// <summary>Empty bars between the parts of a joined MIDI file for dragging, 0 to 4 (0 = none). A missing or out-of-range value reads as 0.</summary>
    public int DragGapBars
    {
        get => dragGapBars;
        set => dragGapBars = value is >= 0 and <= MostDragGapBars ? value : 0;
    }
}

/// <summary>
/// Printed sheets: a PDF with notes and tab for every part. Old settings files have no such section and load these
/// defaults, so nothing that was saved changes meaning.
/// </summary>
public sealed class SheetSettings
{
    public bool MakeSheets { get; set; }
    /// <summary>Also one PDF per song with every part (a new page and a bookmark for each part), next to the PDF of each part.</summary>
    public bool OnePdfPerSong { get; set; }
    public PaperSize Paper { get; set; } = PaperSize.A4;
    public SheetStaves Staves { get; set; } = SheetStaves.NotesAndTab;
    /// <summary>0 = as many bars as fit nicely on a line.</summary>
    public int BarsPerLine { get; set; }
    /// <summary>With automatic bars per line, the music is drawn smaller when needed so a line holds at least 2 bars.</summary>
    public bool FitTwoBarsPerLine { get; set; } = true;
    public SheetNoteSize NoteSize { get; set; } = SheetNoteSize.Normal;
    /// <summary>Rests are written as the fewest rests the beat allows (only on the sheet; the files keep their rests).</summary>
    public bool TidyRests { get; set; } = true;
    /// <summary>A second voice that holds only rests is not drawn.</summary>
    public bool HideEmptyVoices { get; set; } = true;
    /// <summary>Several empty bars in a row are drawn as one bar with a count.</summary>
    public bool MultiBarRests { get; set; } = true;
    /// <summary>A track with nothing to play on a line leaves that line (never on the first line).</summary>
    public bool HideEmptyStaves { get; set; } = true;
    public SheetGapLimit CloseGaps { get; set; } = SheetGapLimit.Off;

    /// <summary>Every staff is drawn at the sounding pitch (the Editor's Concert pitch); never saved here: the batch takes it from <see cref="EditorSettings.ConcertPitch"/>.</summary>
    [JsonIgnore]
    public bool ConcertPitch { get; private set; }

    /// <summary>A copy of these settings that draws at concert pitch or not.</summary>
    public SheetSettings WithConcertPitch(bool concertPitch)
    {
        var copy = (SheetSettings)MemberwiseClone();
        copy.ConcertPitch = concertPitch;
        return copy;
    }

    /// <summary>What each staff shows, in the order of the staves of the part that is printed; null when the instrument and <see cref="Staves"/> decide.</summary>
    [JsonIgnore]
    public IReadOnlyList<StaffView>? StaffViews { get; private set; }

    /// <summary>A copy of these settings that prints each staff as it is shown on the screen.</summary>
    public SheetSettings WithStaffViews(IReadOnlyList<StaffView> staffViews)
    {
        var copy = (SheetSettings)MemberwiseClone();
        copy.StaffViews = staffViews;
        return copy;
    }

    /// <summary>
    /// The sheet of the Editor's Print and Export: paper and note size as chosen for printed sheets, joined empty bars, hidden empty staves and concert
    /// pitch as the Editor's View shows the song.
    /// </summary>
    public SheetSettings ForEditor(EditorSettings editor) => new SheetSettings
    {
        Paper = Paper,
        NoteSize = NoteSize,
        MultiBarRests = editor.MultiBarRests,
        HideEmptyStaves = editor.HideEmptyStaves,
    }.WithConcertPitch(editor.ConcertPitch);

    /// <summary>A copy of these settings that neither joins empty bars nor hides staves (for a part that cannot be drawn with them).</summary>
    public SheetSettings WithoutSpaceSavers()
    {
        var copy = (SheetSettings)MemberwiseClone();
        copy.MultiBarRests = false;
        copy.HideEmptyStaves = false;
        return copy;
    }

    /// <summary>A copy of these settings with this many bars per line (the song's own choice in the Editor).</summary>
    public SheetSettings WithBarsPerLine(int barsPerLine)
    {
        var copy = (SheetSettings)MemberwiseClone();
        copy.BarsPerLine = barsPerLine;
        return copy;
    }
}

/// <summary>The four things a staff can show (the Editor's Track > Show): normal notes, tab, slash notation and numbered notation.</summary>
public sealed record StaffView(bool Notes, bool Tab, bool Slash, bool Numbers);

public static class SheetRules
{
    public const int MostBarsPerLine = 8;

    /// <summary>
    /// "Fit at least 2 bars per line" works only while Bars per line is 0 (as many as fit) and only with Normal notes: who chooses Large wants big notes,
    /// also when a busy bar then stands alone on a line.
    /// </summary>
    public static bool FitTwoBarsApplies(SheetSettings sheets) =>
        sheets.FitTwoBarsPerLine && sheets.BarsPerLine == 0 && sheets.NoteSize == SheetNoteSize.Normal;
}

/// <summary>The songs the Editor opened lately (newest first) and the ones pinned to the top of its Recent list (RecentSongs works on them).</summary>
public sealed class EditorSettings
{
    public const int DefaultVelocityStep = 10;
    public const int LeastVelocityStep = 1;
    public const int MostVelocityStep = 126;

    public List<string> RecentSongs { get; set; } = [];
    /// <summary>The time signatures set last in the side panel, newest first, each once; its Time signature box lists them.</summary>
    public List<string> RecentTimeSignatures { get; set; } = [];
    public List<string> PinnedSongs { get; set; } = [];
    /// <summary>Reopen last song (Settings page): at the start the Editor opens the song it had open last, if its file still exists; off by default. Old settings files load it off.</summary>
    public bool ReopenLastSong { get; set; }
    /// <summary>The Transcriber (Guitar Pro's tab author) that every new song starts with (up to 200 characters); songs that are opened keep their own. Old settings files have none and load empty.</summary>
    public string NewSongTranscriber { get; set; } = "";
    /// <summary>The Copyright line that every new song starts with (up to 200 characters); songs that are opened keep their own. Old settings files have none and load empty.</summary>
    public string NewSongCopyright { get; set; } = "";
    /// <summary>The name of the template New song's Start from list started on the last time (a ready one or a saved one); "" for none yet, then the first one. Old settings files load it empty.</summary>
    public string NewSongTemplate { get; set; } = "";
    /// <summary>The play line is the whole sounding bar highlighted, not a thin line.</summary>
    public bool PlayLineIsBar { get; set; }
    /// <summary>A note entered or changed with the keyboard is heard.</summary>
    public bool HearEnteredNotes { get; set; } = true;
    /// <summary>Played keys enter notes: the Note menu's MIDI keyboard line in the score and the piano roll's Keyboard entry are this one switch; off by default, remembered. Old settings files load it off.</summary>
    public bool MidiKeyboardEntry { get; set; }
    /// <summary>Tracks hidden in the Editor are silent when playing.</summary>
    public bool MuteHiddenTracks { get; set; }
    /// <summary>The song plays with its repeats and jumps as written; off, it plays straight through, each bar once (More menu, Play repeats).</summary>
    public bool PlayRepeats { get; set; } = true;
    /// <summary>The Editor plays at this percent of the song's tempo (50 to 150, in tens).</summary>
    public int PlaySpeedPercent { get; set; } = 100;
    /// <summary>The speed the speed trainer goes up to (50 to 150); the Speed trainer window opens with it.</summary>
    public int SpeedTrainerTopPercent { get; set; } = SpeedTrainer.DefaultTopPercent;
    /// <summary>Playing goes round: the selection when playing it, else the whole song.</summary>
    public bool PlayLoops { get; set; }
    /// <summary>The metronome clicks while the Editor plays.</summary>
    public bool Metronome { get; set; }
    /// <summary>How loud the metronome's clicks and the count-in are, in percent of the usual click (0 to 100).</summary>
    public int MetronomeVolumePercent { get; set; } = 100;
    /// <summary>The sound of the metronome's clicks and the count-in: Click or WoodBlock (More menu, Metronome sound).</summary>
    public ClickSound MetronomeSound { get; set; } = ClickSound.Click;
    /// <summary>A bar of clicks comes before the music.</summary>
    public bool CountIn { get; set; }
    /// <summary>How many bars the count-in clicks, 1 or 2 (More menu, Count-in length); any other saved number counts as 1.</summary>
    public int CountInBars { get; set; } = 1;
    /// <summary>The play line is drawn this much later (0 to 300 ms), for sound that reaches the ears late.</summary>
    public int LineDelayMilliseconds { get; set; }
    /// <summary>A tool dialog shows its change in the music while it is open (Cancel puts the music back).</summary>
    public bool ToolShowsChange { get; set; } = true;
    /// <summary>The velocity points that Increase velocity and Decrease velocity (score and piano roll) add to or take from the selected notes (1 to 126); an old settings file has none and loads 10.</summary>
    public int VelocityStep { get; set; } = DefaultVelocityStep;
    /// <summary>The music's size in the Editor, 30 to 200 (100 = Guitar Pro's size); a song opens at the size it was last shown at.</summary>
    public int ZoomPercent { get; set; } = 100;
    /// <summary>The page layout's sheet fills the width of the music area (the zoom follows the window).</summary>
    public bool FitsWidth { get; set; }
    /// <summary>The music is one long line to scroll sideways instead of wrapped pages.</summary>
    public bool UsesLineLayout { get; set; }
    /// <summary>The Editor leaves a track out of a line where all its bars are empty (its own choice, apart from the sheets' Hide empty staves).</summary>
    public bool HideEmptyStaves { get; set; }
    /// <summary>Voices 2 to 4 are drawn in their own colours in the score and the piano roll (View menu, Colour voices); the screen only, never the song or the print.</summary>
    public bool ColourVoices { get; set; } = true;
    /// <summary>Edit one voice (View menu): the active voice is drawn in full and is the only one a click picks, the others are faded; off by default; the screen only, never the song or the print.</summary>
    public bool EditOneVoice { get; set; }
    /// <summary>Hide empty rests (View menu): the whole-bar rests of voices 2 to 4 are not drawn; the rests stay in the song; separate from the sheets' Hide extra voice; the screen only.</summary>
    public bool HideEmptyRests { get; set; }
    /// <summary>Multi-bar rests (View menu): two or more empty bars are drawn as one number over a thick bar; the screen only (the sheets keep their own setting), nothing in the song changes.</summary>
    public bool MultiBarRests { get; set; }
    /// <summary>Concert pitch (View menu): every staff is drawn, on screen and in the printed sheets, at the sounding pitch instead of its track's written pitch; off by default; nothing in the song changes.</summary>
    public bool ConcertPitch { get; set; }
    /// <summary>What the music area shows: the score, the piano roll, or both (the roll under the score).</summary>
    public MusicViewKind MusicView { get; set; } = MusicViewKind.Score;
    /// <summary>The view each song was last edited in (FR-T16), the newest at the end; <see cref="RollSongViews"/> works on it.</summary>
    public List<SongViewEntry> SongViews { get; set; } = [];
    /// <summary>In the split view, the share of the music area's height that the piano roll has (0.2 to 0.8).</summary>
    public double RollSplitShare { get; set; } = 0.5;
    /// <summary>The piano roll's time zoom: pixels for one quarter note.</summary>
    public double RollBeatWidth { get; set; } = 60;
    /// <summary>The piano roll's pitch zoom: pixels for one semitone row.</summary>
    public double RollRowHeight { get; set; } = 14;
    /// <summary>The piano roll's tool: Pencil, Select or Erase.</summary>
    public RollTool RollTool { get; set; } = RollTool.Pencil;
    /// <summary>The piano roll's grid step, by its name in the grid list ("1/16", "1/8 triplet").</summary>
    public string RollGridStep { get; set; } = RollChoices.DefaultGridStepName;
    /// <summary>The bend limit of each track name (how far a pitch curve may go up and down), the newest at the end; <see cref="GuitarProWizard.Core.Editing.RollBendLimits"/> works on it.</summary>
    public List<TrackBendLimitEntry> RollBendLimits { get; set; } = [];
    /// <summary>The person's own keys for score actions: the action's name (an EditorAction) and its key words ("Ctrl+Shift+PageUp"). Empty means every action keeps its default key; EditorKeyOverrides applies them over the defaults. Old settings files have none and load empty.</summary>
    public Dictionary<string, string> KeyOverrides { get; set; } = [];
    /// <summary>The piano roll's notes snap to the grid.</summary>
    public bool RollSnaps { get; set; } = true;
    /// <summary>On a drum track the piano roll lists only the drums the track has hits on (FR-R16); off lists the whole kit.</summary>
    public bool RollHideEmptyDrumRows { get; set; }
    /// <summary>The piano roll shows the velocity lane under the notes.</summary>
    public bool RollLaneShown { get; set; } = true;
    /// <summary>The height of the roll's lane panel in pixels (40 to 240).</summary>
    public double RollLaneHeight { get; set; } = RollLane.DefaultHeight;
    /// <summary>What the lane panel shows: the velocity of the notes, or the written dynamics (FR-K06).</summary>
    public RollLaneKind RollLaneKind { get; set; } = RollLaneKind.Velocity;
    /// <summary>What decides the colour of the roll's notes: their velocity, pitch, string or pitch bend (FR-K24, FR-Q02).</summary>
    public RollNoteColourMode RollNoteColourMode { get; set; } = RollNoteColourMode.Velocity;
    /// <summary>Which scale the roll lights up: none, the song's key, or the chosen scale.</summary>
    public RollScaleMode RollScaleMode { get; set; } = RollScaleMode.Off;
    /// <summary>The chosen scale's root note, 0 (C) to 11 (B).</summary>
    public int RollScaleRoot { get; set; }
    /// <summary>The chosen scale's name in the scale list.</summary>
    public string RollScaleName { get; set; } = ScaleTable.All[0].Name;
    /// <summary>Scale lock: new and moved notes in the roll snap to the lit scale.</summary>
    public bool RollScaleLock { get; set; }
    /// <summary>The roll's first key guess has been made (FR-I04): the first song opened without a chosen scale gets the guessed one; after that a song is guessed again only while <see cref="RollScaleFromGuess"/> is set.</summary>
    public bool RollKeyGuessed { get; set; }
    /// <summary>The scale the roll lights came from a key guess, not from the person: the next song opened is guessed again. A scale the person picks clears it.</summary>
    public bool RollScaleFromGuess { get; set; }
    /// <summary>The key column numbers the rows of the lit scale, 1 for its root (FR-I08).</summary>
    public bool RollShowDegrees { get; set; }
    /// <summary>Fold to scale: only the rows of the lit scale show (FR-I10).</summary>
    public bool RollFoldToScale { get; set; }
    /// <summary>The roll's key column and note names show the written pitch of a transposing instrument instead of the sounding pitch (FR-S11); off shows the sounding pitch.</summary>
    public bool RollShowsWrittenPitch { get; set; }
    /// <summary>The chord type the Stamp tool places, by its name in the chord list.</summary>
    public string RollStampChord { get; set; } = RollChordStamp.DefaultType.Name;
    /// <summary>The Stamp tool's inversion: 0 is the root lowest.</summary>
    public int RollStampInversion { get; set; }
    /// <summary>The Stamp tool's voicing; the guitar shape is the nearest one the strings can play.</summary>
    public ChordVoicing RollStampVoicing { get; set; } = ChordVoicing.GuitarShape;
    /// <summary>What the Stamp places of its chord: the whole chord, only its bass note, or the chord with a bass note below it (FR-B18).</summary>
    public RollStampBass RollStampBass { get; set; } = RollStampBass.Chord;
    /// <summary>The Stamp plays a chord when it places it (FR-B33); the speaker button in the roll's tool bar turns it off and on.</summary>
    public bool RollStampPreview { get; set; } = true;
    /// <summary>The buttons on the roll's side tool bar, by id (FR-B27): Strum, Join, Arpeggio, Quantize and Velocity at first.</summary>
    public List<string> RollSideBarButtons { get; set; } = [.. RollSideBar.DefaultIds];
    /// <summary>The one-time tip on the roll's status line has been shown (BR-GI13), so it does not come back.</summary>
    public bool RollTipShown { get; set; }
}

/// <summary>What the Editor's music area shows: only the score, only the piano roll, or the score with the roll under it.</summary>
public enum MusicViewKind { Score, Roll, Split }

/// <summary>A song file and the view it was last edited in.</summary>
public sealed class SongViewEntry
{
    public string Path { get; set; } = "";
    public MusicViewKind View { get; set; } = MusicViewKind.Score;
}

/// <summary>How far the piano roll's pitch curves may go on the tracks of this name (see RollBendLimits).</summary>
public sealed class TrackBendLimitEntry
{
    public string TrackName { get; set; } = "";
    public int UpSemitones { get; set; } = 2;
    public int DownSemitones { get; set; } = 1;
}

public sealed class RunSettings
{
    public bool ParallelFiles { get; set; } = true;
    public bool ValidateOutputs { get; set; } = true;
    /// <summary>Not used any more: the gear opens the All settings page. Kept so older versions reading this file still find it.</summary>
    public bool ShowAllSettings { get; set; }
}
