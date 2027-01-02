using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The sentences of the settings pages that follow the settings: the "Result:" line at the top of each page, and under a
/// greyed setting the reason it is greyed. They live apart from SettingsViewModel, so a new sentence is not seen as a
/// change of a setting; every change of a setting writes them again.
/// </summary>
public sealed class SettingsTexts : ObservableObject
{
    private readonly SettingsViewModel owner;

    public SettingsTexts(SettingsViewModel owner)
    {
        this.owner = owner;
        owner.PropertyChanged += (_, _) => OnPropertyChanged(string.Empty);
        // The Look sentence also follows Windows, which changes no setting.
        AppLook.ScoreColoursChanged += () => OnPropertyChanged(nameof(ResultLook));
    }

    private WizardSettings Current => owner.CurrentSettings;

    // ----- The Result sentence of each page -----

    public string ResultSongs => $"{ResultSentences.Songs(Current.Input, Current.Library)} {ResultSentences.Backups(Current.Output, ProductInfo.IsDemo)}";

    /// <summary>The Demo Editor keeps no backup copies, so the interval is greyed there.</summary>
    public string BackupReason => ProductInfo.IsDemo ? "The Demo Editor does not save, so it keeps no backup copies." : "";

    public string ResultSplit => ForSongFiles(ResultSentences.Split(Current.Split));

    public string ResultRepeats => ForSongFiles(ResultSentences.Duplicates(DemoFeatures.AsUsed(Current)));

    public string ResultTracks => ForSongFiles(ResultSentences.Tracks(Current.Tracks));

    public string ResultPitch => ForSongFiles(ResultSentences.Pitch(Current.Pitch, Current.Practice));

    public string ResultNotation => ForSongFiles(ResultSentences.Notation(Current.Keep, Current.Sheets, Current.Output.Format)
        + Core.Sheets.SheetWriter.ConcertPitchSentence(Current.Sheets, Current.Editor.ConcertPitch, Current.Output.Format != OutputFormat.CatalogOnly));

    private string ForSongFiles(string sentence) => ResultSentences.ForSongFiles(Current.Output.Format, sentence);

    // ----- Why a switch changes nothing ("" when it does) -----

    public string OctaveMatchReason => SettingRules.OctaveMatchReason(owner.TransposedCopiesMatch);

    public string KeepRepeatsReason => owner.PartRulesAreUsed ? SettingRules.KeepRepeatsReason(owner.WriteOutRepeats) : PartRulesReason;

    public string LyricsReason => NotationReason(KeepSwitch.Lyrics);

    public string ChordNamesReason => NotationReason(KeepSwitch.ChordNames);

    public string SectionMarkersReason => NotationReason(KeepSwitch.SectionMarkers);

    public string DynamicsReason => NotationReason(KeepSwitch.Dynamics);

    public string TextsReason => NotationReason(KeepSwitch.Texts);

    public string PlayingTechniquesReason => NotationReason(KeepSwitch.PlayingTechniques);

    private string NotationReason(KeepSwitch keepSwitch) => SettingRules.NotationReason(keepSwitch, owner.Format, owner.MakeSheets);

    public string ResultOutput => ResultSentences.Output(Current.Output, Current.Sheets, Current.Tracks);

    public string ResultLibrary => ResultSentences.Library(DemoFeatures.AsUsed(Current).Library, Current.Output.Format);

    public string ResultLook => ResultSentences.Look(Current.Look, AppLook.WindowsIsDark, AppLook.WindowsAnimates, System.Windows.SystemParameters.HighContrast);

    // ----- Why a setting is greyed ("" when it is not) -----

    public string PartRulesReason => owner.PartRulesAreUsed ? "" : "Not used by Whole song or Every N beats.";

    public string LongestPartReason => owner.LongestPartIsUsed || !owner.PartRulesAreUsed
        ? PartRulesReason
        : "Not used by Equal parts: it makes the number of parts asked for.";

    public string ByRepeatsReason => owner.CanUseByRepeats ? "" : "Not available while \"Write out repeats\" is on.";

    public string SectionNamesReason => owner.UsesSections ? "" : "Not used by Whole song or Every N beats.";

    public string RepeatsReason => owner.UsesRepeatRows ? "" : "Used when Remove is not Off or Also across songs is on.";

    public string AnalysisRuleReason => owner.UsesAnalysisRule ? "" : "Used when \"These tracks\" is chosen above.";

    public string RetuneTracksReason => owner.Retunes ? "" : "Not used while New tuning is Off or Same frets.";

    public string CatalogueReason => FullVersionReason(FullVersionFeature.Catalogue, owner.CanChooseCatalogue ? "" : "Always written with Save as: Catalogue only.");

    public string AcrossSongsReason => FullVersionReason(FullVersionFeature.RiffLibrary, "");

    private static string FullVersionReason(FullVersionFeature feature, string otherReason) =>
        SettingsViewModel.HasFullVersionSettings ? otherReason : DemoLimits.FeatureSentence(feature);

    public string SpeedUpReason => owner.UsesSpeedUp ? "" : "Needs at least two speeds above.";

    public string FolderPerTrackReason => !owner.WritesSongFiles ? NoSongFilesReason
        : owner.UsesFilePerTrack ? "" : "Used with \"File per track\" or \"File per family\" (Tracks page).";

    private const string NoSongFilesReason = "No song files are written while Save as is Catalogue only.";

    /// <summary>For the settings of the song files and their folders and names (greyed while Save as is Catalog only).</summary>
    public string SongFilesReason => owner.WritesSongFiles ? "" : NoSongFilesReason;

    public string SheetsReason => owner.UsesSheets ? ""
        : owner.MakeSheets ? NoSongFilesReason : "PDF sheets is off. Turn it on under Output.";

    public string FitTwoBarsReason => owner.UsesFitTwoBars ? "" : owner.UsesSheets ? "Used when Note size is Normal and Bars per line is 0." : SheetsReason;

    public string OnePdfPerSongReason => owner.UsesSheets ? ""
        : owner.MakeSheets ? NoSongFilesReason : "PDF sheets is off. Turn it on above.";
}
