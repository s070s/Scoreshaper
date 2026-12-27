using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Settings;

public enum SplitMethod { WholeSong, EveryNBars, BySections, ByRepeats, EqualParts, ByEmptyBars, EveryNBeats }

public enum CompareMode { NotesAndRhythm, Exact }

/// <summary>
/// The Remove setting. The window offers four choices: Off, Repeated bars (InWholeSong), Repeated parts and Both.
/// RepeatedParts: only whole parts that sound like an earlier part are dropped; nothing is cut out of a part.
/// AfterSplitting (settings saved by 1.2.1 and older) still works as before and is listed as "After cutting (older setting)"
/// only while a setting holds it; it is never turned into another choice, because that would move the cut points.
/// </summary>
public enum DuplicateRemovalMode { Off, InWholeSong, AfterSplitting, Both, RepeatedParts }

public enum KeepWhichCopies { First, Last }

public enum AnalysisTracksMode { OutputTracks, AllTracks, TrackRule }

public enum OutputFilesMode { AllTogether, OnePerTrack, OnePerFamily }

public enum ExistingFileMode { Skip, Overwrite, AddNumber }

/// <summary>CatalogOnly: songs are only described in the catalog; no song files are written.</summary>
public enum OutputFormat { GuitarProAndMidi, GuitarPro, Midi, CatalogOnly, MusicXml, TextTab }

/// <summary>Paper size of printed sheets.</summary>
public enum PaperSize { A4, Letter }

/// <summary>Which staves a stringed track shows on printed sheets (keyboards, vocals and drums always show notes).</summary>
public enum SheetStaves { NotesAndTab, TabOnly, NotesOnly }

/// <summary>Size of the music on printed sheets: Normal fits more bars, Large is easier to read from a stand.</summary>
public enum SheetNoteSize { Normal, Large }

/// <summary>Close small gaps on sheets: a rest up to this length after a note becomes part of the note (Off = never).</summary>
public enum SheetGapLimit { Off, ThirtySecond, Sixteenth }

public enum TransposeMode { Off, BySemitones, ToKey }

/// <summary>Which way a song moves to reach the chosen key: the shorter way (up to 6 semitones), always up, or always down.</summary>
public enum TransposeDirection { Nearest, Up, Down }

/// <summary>
/// New tuning for retuned tracks; the notes keep sounding the same. SameFrets: the strings move by the same semitones as
/// the song, so every note keeps its string and fret (a transposed song then always fits).
/// </summary>
public enum RetuneTarget { Off, Standard, EbStandard, DStandard, DropD, DropCSharp, DropC, Custom, SameFrets }

/// <summary>Exact copies (identical files) in the input folder: process all, process the first only, or move the others to the Recycle Bin.</summary>
public enum CopyMode { Keep, Skip, RecycleBin }

public enum TrackOperationKind { Remove, KeepOnly, Duplicate, Rename, Reorder, Merge, SplitByPitch }

public enum OperationTiming { BeforeSplit, AfterSplit }

/// <summary>The names people see for track operations, used by the app's list and by every message.</summary>
public static class TrackOperationNames
{
    public static string Of(TrackOperationKind kind) => kind switch
    {
        TrackOperationKind.Remove => "Remove",
        TrackOperationKind.KeepOnly => "Keep only",
        TrackOperationKind.Duplicate => "Copy",
        TrackOperationKind.Rename => "Rename",
        TrackOperationKind.Reorder => "Reorder",
        TrackOperationKind.Merge => "Merge",
        TrackOperationKind.SplitByPitch => "Split by pitch",
        _ => kind.ToString(),
    };
}

/// <summary>Rules about which settings apply, shared by the checks and the app's screen.</summary>
public static class SettingRules
{
    public const int LowestSimilarityPercent = 50;
    public const int HighestSimilarityPercent = 100;

    /// <summary>Every track change except Reorder works on chosen tracks.</summary>
    public static bool UsesTrackRule(TrackOperationKind kind) => kind != TrackOperationKind.Reorder;

    /// <summary>"By repeats" makes no sense once repeats are written out as plain bars.</summary>
    public static bool AllowsByRepeats(bool writeOutRepeats) => !writeOutRepeats;

    /// <summary>"Whole song" is a plain conversion and "Every N beats" parts are as short as asked: the part rules (shortest, longest, keep repeats whole, short last part) never apply to them.</summary>
    public static bool UsesPartRules(SplitMethod method) => method is not (SplitMethod.WholeSong or SplitMethod.EveryNBeats);

    /// <summary>Equal parts are as long as the number of parts makes them.</summary>
    public static bool UsesLongestPart(SplitMethod method) => UsesPartRules(method) && method != SplitMethod.EqualParts;

    /// <summary>A catalogue-only run writes no song files.</summary>
    public static bool WritesSongFiles(OutputFormat format) => format != OutputFormat.CatalogOnly;

    public static bool UsesSheets(bool makeSheets, OutputFormat format) => makeSheets && WritesSongFiles(format);

    /// <summary>A catalogue-only run is made for its catalogue, so it writes one also with the switch off.</summary>
    public static bool WantsCatalog(bool writeCatalog, OutputFormat format) => writeCatalog || format == OutputFormat.CatalogOnly;

    /// <summary>The family the example under the File name box plays in.</summary>
    private const string ExampleFamily = nameof(InstrumentFamily.Guitars);

    private const string ExampleTrack = "Guitar";

    /// <summary>
    /// The file name template of a group's file: files per track or family name the group in the file, unless its own folder or its
    /// family folder names it already.
    /// </summary>
    public static string FileTemplateFor(WizardSettings settings, string groupName, string instrument)
    {
        string template = settings.Output.FileNameTemplate;
        bool hasTrackFolder = settings.Output.FolderPerTrack && settings.Tracks.OutputFiles != OutputFilesMode.AllTogether;
        bool isNamedByFamilyFolder = settings.Output.FolderPerInstrument && OutputFileGroups.InstrumentFolderNamesGroup(groupName, instrument, true);
        return groupName.Length == 0 || hasTrackFolder || isNamedByFamilyFolder ? template : FileNamer.TemplateWithTrack(template);
    }

    /// <summary>The name a run gives a made-up first part of a guitar song, with these settings.</summary>
    public static string FileNameExample(WizardSettings settings, string songName)
    {
        string groupName = settings.Tracks.OutputFiles switch
        {
            OutputFilesMode.AllTogether => "",
            OutputFilesMode.OnePerFamily => ExampleFamily,
            _ => ExampleTrack,
        };
        string trackName = groupName.Length > 0 ? groupName : ExampleTrack;
        return FileNamer.Example(FileTemplateFor(settings, groupName, ExampleFamily), songName, trackName);
    }
}
