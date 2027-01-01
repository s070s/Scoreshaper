using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The "Result:" sentence of a settings page says what the saved values do, so it follows every change.</summary>
public class ResultSentencesTests
{
    [Fact]
    public void Split_EveryNBars_SaysTheBarsAndWhereShortPartsGo()
    {
        var split = new SplitSettings { Method = SplitMethod.EveryNBars, BarsPerPart = 8, MinimumBarsPerPart = 4 };

        Assert.Equal("every song is cut into parts of 8 bars. A part shorter than 4 bars joins the part before it, except the last part.", ResultSentences.Split(split));
    }

    [Fact]
    public void Split_ShortestPartNotUsed_LeavesTheJoinSentenceOut()
    {
        var split = new SplitSettings { Method = SplitMethod.EveryNBars, BarsPerPart = 2, MinimumBarsPerPart = 4 };

        Assert.Equal("every song is cut into parts of 2 bars.", ResultSentences.Split(split));
    }

    [Theory]
    [InlineData(SplitMethod.WholeSong, "every song stays in one part.")]
    [InlineData(SplitMethod.EveryNBeats, "bars are cut into pieces of 2 beats; beats left over stay with the piece before them.")]
    [InlineData(SplitMethod.EqualParts, "every song is cut into 4 parts of about the same length. A part shorter than 4 bars joins the part before it, except the last part.")]
    public void Split_OtherMethods(SplitMethod method, string expected) =>
        Assert.Equal(expected, ResultSentences.Split(new SplitSettings { Method = method }));

    [Theory]
    [InlineData(SplitMethod.EveryNBars)]
    [InlineData(SplitMethod.EqualParts)]
    public void Split_ShorterLastPartOff_JoinsTheLastPartToo(SplitMethod method)
    {
        var split = new SplitSettings { Method = method, BarsPerPart = 8, AllowShorterLastPart = false };

        Assert.EndsWith("A part shorter than 4 bars joins the part before it.", ResultSentences.Split(split));
    }

    [Theory]
    [InlineData(true, new[] { 8, 8, 2 })]
    [InlineData(false, new[] { 8, 10 })]
    public void Split_SaysTheExceptionForTheLastPartWhenTheSplitterMakesOne(bool allowsShorterLast, int[] bars)
    {
        var split = new SplitSettings { Method = SplitMethod.EveryNBars, BarsPerPart = 8, AllowShorterLastPart = allowsShorterLast };
        List<PartDraft> parts = [Part(0, 8), Part(8, 8), Part(16, 2)];

        SplitRules.JoinShortParts(parts, split);

        Assert.Equal(bars, parts.Select(part => part.Bars.Count));
        Assert.Equal(allowsShorterLast, ResultSentences.Split(split).Contains("except the last part", StringComparison.Ordinal));
    }

    private static PartDraft Part(int first, int count) => new([.. Enumerable.Range(first, count)], default);

    [Fact]
    public void EveryRuleOfSplitMatchAndTracks_ChangesItsResultSentence()
    {
        var splitRules = new Dictionary<string, (SplitMethod Method, Action<SplitSettings> Change)>
        {
            ["Method"] = (SplitMethod.EveryNBars, split => split.Method = SplitMethod.WholeSong),
            ["BarsPerPart"] = (SplitMethod.EveryNBars, split => split.BarsPerPart = 8),
            ["BeatsPerPart"] = (SplitMethod.EveryNBeats, split => split.BeatsPerPart = 4),
            ["UseSectionMarkers"] = (SplitMethod.BySections, split => split.UseSectionMarkers = false),
            ["FindSectionsFromMusic"] = (SplitMethod.BySections, split => split.FindSectionsFromMusic = false),
            ["NumberOfParts"] = (SplitMethod.EqualParts, split => split.NumberOfParts = 6),
            ["EmptyBarsInRow"] = (SplitMethod.ByEmptyBars, split => split.EmptyBarsInRow = 3),
            ["MinimumBarsPerPart"] = (SplitMethod.EveryNBars, split => split.MinimumBarsPerPart = 2),
            ["MaximumBarsPerPart"] = (SplitMethod.EveryNBars, split => split.MaximumBarsPerPart = 8),
            ["KeepRepeatBlocksWhole"] = (SplitMethod.EveryNBars, split => split.KeepRepeatBlocksWhole = false),
            ["AllowShorterLastPart"] = (SplitMethod.EveryNBars, split => split.AllowShorterLastPart = false),
            ["LeaveOutEmptyBars"] = (SplitMethod.EveryNBars, split => split.LeaveOutEmptyBars = false),
            ["WriteOutRepeats"] = (SplitMethod.EveryNBars, split => split.WriteOutRepeats = true),
            ["LeaveOutSilentParts"] = (SplitMethod.EveryNBars, split => split.LeaveOutSilentParts = true),
        };
        var matchRules = new Dictionary<string, Action<MatchSettings>>
        {
            ["Compare"] = match => match.Compare = CompareMode.Exact,
            ["TransposedCopiesMatch"] = match => match.TransposedCopiesMatch = true,
            ["OctaveCopiesMatch"] = match => match.OctaveCopiesMatch = true,
            ["SimilarityPercent"] = match => match.SimilarityPercent = 90,
            ["MinimumPatternBars"] = match => match.MinimumPatternBars = 4,
            ["MaximumPatternBars"] = match => match.MaximumPatternBars = 8,
        };
        var trackRules = new Dictionary<string, Action<TrackSettings>>
        {
            ["KeepTracks"] = tracks => tracks.KeepTracks = "#1",
            ["AnalysisMode"] = tracks => tracks.AnalysisMode = AnalysisTracksMode.AllTracks,
            ["AnalysisRule"] = tracks => (tracks.AnalysisMode, tracks.AnalysisRule) = (AnalysisTracksMode.TrackRule, "Drums"),
            ["OutputFiles"] = tracks => tracks.OutputFiles = OutputFilesMode.OnePerTrack,
            ["Operations"] = tracks => tracks.Operations.Add(new TrackOperationSettings()),
        };
        // Not used any more, so they change no file; neither has a row in the window.
        AssertNamesEveryProperty(typeof(SplitSettings), [.. splitRules.Keys, "SnapWithinBars"]);
        AssertNamesEveryProperty(typeof(MatchSettings), [.. matchRules.Keys, "MatchAcrossTracks"]);
        AssertNamesEveryProperty(typeof(TrackSettings), [.. trackRules.Keys]);

        foreach (var (name, rule) in splitRules)
        {
            var changed = new SplitSettings { Method = rule.Method };
            rule.Change(changed);
            Assert.True(ResultSentences.Split(new SplitSettings { Method = rule.Method }) != ResultSentences.Split(changed), name);
        }

        foreach (var (name, change) in matchRules)
        {
            var changed = new WizardSettings();
            change(changed.Match);
            Assert.True(ResultSentences.Duplicates(new WizardSettings()) != ResultSentences.Duplicates(changed), name);
        }

        foreach (var (name, change) in trackRules)
        {
            var changed = new TrackSettings();
            change(changed);
            Assert.True(ResultSentences.Tracks(new TrackSettings()) != ResultSentences.Tracks(changed), name);
        }
    }

    private static void AssertNamesEveryProperty(Type settings, string[] names) =>
        Assert.Equal(settings.GetProperties().Select(property => property.Name).Order(), names.Order());

    [Theory]
    [InlineData(DuplicateRemovalMode.Off)]
    [InlineData(DuplicateRemovalMode.InWholeSong)]
    [InlineData(DuplicateRemovalMode.RepeatedParts)]
    [InlineData(DuplicateRemovalMode.Both)]
    [InlineData(DuplicateRemovalMode.AfterSplitting)]
    public void EveryRemoveChoice_HasAOneLineMeaning(DuplicateRemovalMode mode)
    {
        string meaning = ResultSentences.RemoveMeaning(mode);

        Assert.EndsWith(".", meaning);
        Assert.DoesNotContain("\n", meaning);
    }

    [Fact]
    public void Duplicates_Off_LeavesNothingOut() =>
        Assert.Equal("repeated music stays in; nothing is left out.", ResultSentences.Duplicates(new WizardSettings { Duplicates = { Mode = DuplicateRemovalMode.Off } }));

    [Fact]
    public void Duplicates_RepeatedParts_StartsInLowerCase_LikeTheOtherPages()
    {
        var settings = new WizardSettings { Duplicates = { Mode = DuplicateRemovalMode.RepeatedParts } };

        Assert.StartsWith("a part with the same music as another part is written only once", ResultSentences.Duplicates(settings));
    }

    [Fact]
    public void Duplicates_OffWithAcrossSongs_SaysRepeatsInsideASongStayAndSameMusicOfAnotherSongIsNotWritten()
    {
        var settings = new WizardSettings { Duplicates = { Mode = DuplicateRemovalMode.Off, AcrossSongs = true } };

        Assert.Equal(
            "repeated music inside a song stays in. A part with the same music as a part of another song is not written.",
            ResultSentences.Duplicates(settings));
    }

    [Fact]
    public void Duplicates_BothWithAcrossSongs_AddsTheAcrossSongsSentence()
    {
        var settings = new WizardSettings { Duplicates = { Mode = DuplicateRemovalMode.Both, AcrossSongs = true } };

        Assert.EndsWith("A part with the same music as a part of another song is not written.", ResultSentences.Duplicates(settings));
        Assert.DoesNotContain("A part with the same music as a part of another song", ResultSentences.Duplicates(new WizardSettings { Duplicates = { Mode = DuplicateRemovalMode.Both } }));
    }

    [Fact]
    public void Duplicates_Both_NamesTheMatchingRule()
    {
        var settings = new WizardSettings { Duplicates = { Mode = DuplicateRemovalMode.Both } };

        Assert.Contains("Blocks of 2 bars or more count as repeats.", ResultSentences.Duplicates(settings));
        Assert.Contains("the first one stays in", ResultSentences.Duplicates(settings));
    }

    [Fact]
    public void Tracks_NamesTheRuleAndTheChanges()
    {
        var tracks = new TrackSettings { KeepTracks = "#1, #3", Operations = [new TrackOperationSettings()] };

        Assert.Equal("only #1, #3 go into the new files. 1 track change follows in the order shown.", ResultSentences.Tracks(tracks));
        Assert.Equal("every track goes into the new files.", ResultSentences.Tracks(new TrackSettings()));
    }

    [Theory]
    [InlineData(OutputFilesMode.AllTogether, "every track goes into the new files.")]
    [InlineData(OutputFilesMode.OnePerTrack, "every track goes into the new files, one file per track.")]
    [InlineData(OutputFilesMode.OnePerFamily, "every track goes into the new files, one file per family.")]
    public void Tracks_SaysHowTheKeptTracksAreSplitIntoFiles(OutputFilesMode mode, string expected)
    {
        Assert.Equal(expected, ResultSentences.Tracks(new TrackSettings { OutputFiles = mode }));
    }

    [Fact]
    public void Pitch_SaysTheMoveTheTuningAndTheSpeeds()
    {
        var pitch = new PitchSettings { Mode = TransposeMode.BySemitones, Semitones = -2, Retune = RetuneTarget.DropD };

        Assert.Equal(
            "every song moves 2 semitones down and the tracks Guitars, Bass are retuned to Drop D. Files are made at 70, 100% of the tempo.",
            ResultSentences.Pitch(pitch, new PracticeSettings { Speeds = "70, 100" }));
        Assert.Equal("the notes and the tuning stay as they are.", ResultSentences.Pitch(new PitchSettings(), new PracticeSettings()));
    }

    [Fact]
    public void Pitch_NamesTheRetuneTracksOrEveryTrack()
    {
        var all = new PitchSettings { Retune = RetuneTarget.DropD, RetuneTracks = "All" };
        var sameFrets = new PitchSettings { Retune = RetuneTarget.SameFrets, Mode = TransposeMode.BySemitones, Semitones = 2 };

        Assert.Equal("every track is retuned to Drop D.", ResultSentences.Pitch(all, new PracticeSettings()));
        Assert.Equal(
            "every song moves 2 semitones up and the strings move with the notes, so every fret stays.",
            ResultSentences.Pitch(sameFrets, new PracticeSettings()));
    }

    [Fact]
    public void Pitch_SaysWhenNoNormalSpeedFilesAreMade()
    {
        Assert.Equal(
            "the notes and the tuning stay as they are. Files are made at 70, 85% of the tempo (no normal-speed files).",
            ResultSentences.Pitch(new PitchSettings(), new PracticeSettings { Speeds = "85, 70" }));
        Assert.Equal(
            "the notes and the tuning stay as they are.",
            ResultSentences.Pitch(new PitchSettings(), new PracticeSettings { Speeds = "100" }));
    }

    [Fact]
    public void Pitch_AddsTheSpeedUpFileOnlyWithSeveralSpeeds()
    {
        Assert.EndsWith(
            "Files are made at 70, 100% of the tempo and one speed-up file per part.",
            ResultSentences.Pitch(new PitchSettings(), new PracticeSettings { Speeds = "70, 100", SpeedUpFile = true }));
        Assert.DoesNotContain("speed-up", ResultSentences.Pitch(new PitchSettings(), new PracticeSettings { Speeds = "100", SpeedUpFile = true }));
        Assert.True(PracticeSpeeds.HasSeveral("70, 100"));
        Assert.False(PracticeSpeeds.HasSeveral("100, 100"));
    }

    [Fact]
    public void Notation_SaysWhatIsKeptAndWhetherSheetsAreMade()
    {
        var keep = new KeepSettings { Lyrics = false, PlayingTechniques = false };

        Assert.Equal(
            "the new files keep the notes and chords, section markers, texts and dynamics. PDF sheets are made.",
            ResultSentences.Notation(keep, new SheetSettings { MakeSheets = true }, OutputFormat.GuitarProAndMidi));
        Assert.EndsWith("No PDF sheets are made.", ResultSentences.Notation(keep, new SheetSettings { MakeSheets = true }, OutputFormat.CatalogOnly));
    }

    [Fact]
    public void Library_SaysWhetherFiltersApply()
    {
        Assert.Equal("every song is processed.", ResultSentences.Library(new LibrarySettings { WriteCatalog = false }));
        Assert.Equal("only songs that match the filters are processed.", ResultSentences.Library(new LibrarySettings { Tunings = "Drop D", WriteCatalog = false }));
    }

    [Fact]
    public void Output_CatalogOnly_SaysNoSongFilesAreWritten()
    {
        var output = new OutputSettings { Format = OutputFormat.CatalogOnly };

        Assert.Equal("no song files are written; only the catalogue is made.", ResultSentences.Output(output, new SheetSettings { MakeSheets = true }, new TrackSettings()));
    }

    [Fact]
    public void Output_NamesFormatSheetsAndFoldersFromTheSwitches()
    {
        var output = new OutputSettings
        {
            Format = OutputFormat.GuitarPro,
            FolderPerSong = true,
            FolderPerInstrument = true,
            FolderPerTrack = true,
            IfFileExists = ExistingFileMode.Overwrite,
        };
        var sheets = new SheetSettings { MakeSheets = true, OnePdfPerSong = true };

        Assert.Equal(
            "the new files are Guitar Pro files, each part with a PDF sheet and one PDF per song, in a folder per family, then per song. If a file is already there: it is replaced.",
            ResultSentences.Output(output, sheets, new TrackSettings()));
        Assert.Contains("in a folder per family, then per song, then per track.",
            ResultSentences.Output(output, sheets, new TrackSettings { OutputFiles = OutputFilesMode.OnePerTrack }));
    }

    [Fact]
    public void Output_NoFoldersNoSheets_SaysAllInTheSaveFolder()
    {
        var output = new OutputSettings { Format = OutputFormat.Midi, FolderPerSong = false };

        string sentence = ResultSentences.Output(output, new SheetSettings { MakeSheets = false }, new TrackSettings());

        Assert.StartsWith("the new files are MIDI files, all in the save folder", sentence);
        Assert.DoesNotContain("PDF", sentence);
    }

    [Fact]
    public void Library_WithCatalogueOnly_NamesTheCatalogueAlsoWhenTheSwitchIsOff()
    {
        var library = new LibrarySettings { WriteCatalog = false };

        Assert.Equal("every song is processed. A catalogue of all songs is written to _reports.",
            ResultSentences.Library(library, OutputFormat.CatalogOnly));
    }

    [Fact]
    public void TheCatalogueSwitch_IsGreyedAndOnWithCatalogueOnly()
    {
        string page = Editing.AppSource.File("SettingsPage.xaml");

        Assert.Contains("IsEnabled=\"{Binding Settings.CanChooseCatalogue}\" Reason=\"{Binding Settings.Texts.CatalogueReason}\"", page);
        Assert.Contains("IsChecked=\"{Binding Settings.WritesCatalog}\"", page);
        Assert.Contains("\"Always written with Save as: Catalogue only.\"", Editing.AppSource.File("ViewModels", "SettingsTexts.cs"));
    }

    [Fact]
    public void Library_SaysSameMusicAndCatalogWhenOn()
    {
        var library = new LibrarySettings { SkipSameMusic = true, WriteCatalog = true };

        Assert.Equal(
            "every song is processed. A song with the same music as an earlier one is skipped. A catalogue of all songs is written to _reports.",
            ResultSentences.Library(library));
        Assert.Equal("every song is processed.", ResultSentences.Library(new LibrarySettings { WriteCatalog = false }));
    }

    [Fact]
    public void Backups_SayHowOftenAndThatTheDemoKeepsNone()
    {
        var output = new OutputSettings { BackupMinutes = 5 };

        Assert.Equal("A song you changed in the Editor and have not saved is copied every 5 minutes; the last 3 copies are kept until you save or close it.", ResultSentences.Backups(output, isDemo: false));
        Assert.Contains("every 1 minute;", ResultSentences.Backups(new OutputSettings { BackupMinutes = 1 }, isDemo: false));
        Assert.Equal("The Demo Editor does not save, so it keeps no backup copies.", ResultSentences.Backups(output, isDemo: true));
    }

    [Fact]
    public void Look_Defaults_SayTheyFollowWindowsAndUseScoreShaperBlue()
    {
        Assert.Equal(
            "the window follows Windows: dark now, light when Windows switches. Buttons, the play line and selected notes are ScoreShaper blue. Notices fade in. Changes show at once.",
            ResultSentences.Look(new LookSettings(), windowsIsDark: true, windowsAnimates: true));
        Assert.StartsWith("the window follows Windows: light now, dark when Windows switches.", ResultSentences.Look(new LookSettings(), windowsIsDark: false, windowsAnimates: true));
    }

    [Theory]
    [InlineData(LookTheme.Light, "the window is always light.")]
    [InlineData(LookTheme.Dark, "the window is always dark.")]
    public void Look_FixedTheme_IgnoresWhatWindowsDoes(LookTheme theme, string expected) =>
        Assert.StartsWith(expected, ResultSentences.Look(new LookSettings { Theme = theme }, windowsIsDark: true, windowsAnimates: true));

    [Fact]
    public void Look_HighContrast_SaysWindowsColoursAreUsed()
    {
        string text = ResultSentences.Look(new LookSettings { Theme = LookTheme.Light }, windowsIsDark: false, windowsAnimates: true, highContrast: true);

        Assert.StartsWith("High contrast is on, so Windows' colours are used. Notices fade in.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("light", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Look_WindowsColour_AndMotion_AreNamed()
    {
        var look = new LookSettings { MainColour = LookColour.Windows, Motion = LookMotion.Off };

        Assert.Equal(
            "the window follows Windows: light now, dark when Windows switches. Buttons, the play line and selected notes use your Windows colour. Nothing moves. Changes show at once.",
            ResultSentences.Look(look, windowsIsDark: false, windowsAnimates: true));
        Assert.Contains("Nothing moves, because Windows has animations off.", ResultSentences.Look(new LookSettings(), windowsIsDark: false, windowsAnimates: false));
    }

    [Fact]
    public void Split_ByOneEmptyBar_SpeaksOfEveryEmptyBar()
    {
        var split = new SplitSettings { Method = SplitMethod.ByEmptyBars, EmptyBarsInRow = 1, MinimumBarsPerPart = 1 };

        Assert.Equal("every song is cut at every empty bar; the empty bars are left out.", ResultSentences.Split(split));
    }

    [Fact]
    public void Pitch_OneSpeedUnderFull_HasNoSpeedUpFile()
    {
        Assert.Equal(
            "the notes and the tuning stay as they are. Files are made at 70% of the tempo (no normal-speed files).",
            ResultSentences.Pitch(new PitchSettings(), new PracticeSettings { Speeds = "70", SpeedUpFile = true }));
    }

    [Theory]
    [InlineData(CopyMode.Keep, false)]
    [InlineData(CopyMode.Skip, false)]
    [InlineData(CopyMode.RecycleBin, true)]
    public void Songs_NamesTheRecycleBinOnlyWhenExactCopiesGoThere(CopyMode copies, bool namesTheBin)
    {
        string sentence = ResultSentences.Songs(new InputSettings(), new LibrarySettings { ExactCopies = copies });

        Assert.Contains("A run only reads them.", sentence, StringComparison.Ordinal);
        Assert.Equal(namesTheBin, sentence.EndsWith(" Exact copies go to the Recycle Bin after asking.", StringComparison.Ordinal));
        Assert.DoesNotContain("never changed", sentence, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DuplicateRemovalMode.InWholeSong, "pieces that repeat earlier music")]
    [InlineData(DuplicateRemovalMode.Both, "repeated pieces are left out")]
    public void Duplicates_WithEveryNBeats_CountPieces(DuplicateRemovalMode mode, string expected)
    {
        var settings = new WizardSettings();
        settings.Split.Method = SplitMethod.EveryNBeats;
        settings.Duplicates.Mode = mode;

        string sentence = ResultSentences.Duplicates(settings);

        Assert.Contains(expected, sentence);
        Assert.Contains("Blocks of 2 pieces or more count as repeats.", sentence);
    }

    [Theory]
    [InlineData(1, "Parts of 1 bar are shorter than the shortest part (4 bars).")]
    [InlineData(3, "Parts of 3 bars are shorter than the shortest part (4 bars).")]
    public void PartsShorterThanShortest_UsesAPluralVerb(int barsPerPart, string expected) =>
        Assert.Equal(expected, ResultSentences.PartsShorterThanShortest(barsPerPart, 4));
}
