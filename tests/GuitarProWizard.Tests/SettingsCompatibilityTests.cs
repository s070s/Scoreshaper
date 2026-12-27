using System.Text.Json;
using System.Text.Json.Nodes;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests;

/// <summary>Settings files from older and newer app versions must keep loading, so an update never loses someone's setup.</summary>
public class SettingsCompatibilityTests
{
    /// <summary>A settings.json exactly as version 1.1 saved it (only the folders were changed); never edit this text.</summary>
    private const string SavedByVersion11 = """
        {
          "PresetName": "Whole song \u2192 MIDI",
          "Input": {
            "InputFolder": "C:\\Songs",
            "IncludeSubfolders": true,
            "FileTypes": [ ".gp", ".gpx", ".gp5", ".gp4", ".gp3" ],
            "KeyChoices": []
          },
          "Split": {
            "Method": "WholeSong", "BarsPerPart": 16, "BeatsPerPart": 2, "UseSectionMarkers": true,
            "FindSectionsFromMusic": true, "NumberOfParts": 4, "EmptyBarsInRow": 2, "MinimumBarsPerPart": 4,
            "MaximumBarsPerPart": 32, "SnapWithinBars": 2, "KeepRepeatBlocksWhole": true, "AllowShorterLastPart": true,
            "LeaveOutEmptyBars": true, "WriteOutRepeats": false
          },
          "Match": {
            "Compare": "NotesAndRhythm", "TransposedCopiesMatch": false, "OctaveCopiesMatch": false,
            "SimilarityPercent": 100, "MatchAcrossTracks": false, "MinimumPatternBars": 2, "MaximumPatternBars": 16
          },
          "Duplicates": { "Mode": "Off", "CopiesToKeep": 1, "Keep": "First" },
          "Tracks": {
            "KeepTracks": "All", "AnalysisMode": "OutputTracks", "AnalysisRule": "", "OutputFiles": "AllTogether",
            "Operations": [ { "Kind": "Rename", "Rule": "All", "ReplaceText": "Gtr", "WithText": "Guitar" } ]
          },
          "Keep": { "Lyrics": true, "ChordNames": true, "SectionMarkers": true, "Dynamics": true, "PlayingTechniques": true },
          "Pitch": {
            "Mode": "Off", "Semitones": 2, "TargetKey": "C/Am", "Direction": "Nearest", "Retune": "Off",
            "CustomTuning": "D2 A2 D3 G3 B3 E4", "RetuneTracks": "Guitars, Bass"
          },
          "Practice": { "Speeds": "100", "SpeedUpFile": false },
          "Library": {
            "ExactCopies": "Keep", "SkipSameMusic": false, "WriteCatalog": true, "Tunings": "", "Keys": "",
            "MinimumTempo": 0, "MaximumTempo": 0, "MinimumLevel": 1, "MaximumLevel": 10
          },
          "Output": {
            "OutputFolder": "C:\\Songs out", "Format": "Midi", "FolderPerSong": true, "FolderPerTrack": true,
            "FileNameTemplate": "{song} - {part:00} - {section}", "IfFileExists": "Skip"
          },
          "Run": { "ParallelFiles": true, "ValidateOutputs": true }
        }
        """;

    [Fact]
    public void SettingsSavedByVersion11_LoadWithEveryValue()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), SavedByVersion11);

        var settings = new SettingsStore(temp.Path).LoadLast();

        // The file says "Whole song → MIDI"; that preset is now called "Whole songs as MIDI files".
        Assert.Equal("Whole songs as MIDI files", settings.PresetName);
        Assert.Equal(@"C:\Songs", settings.Input.InputFolder);
        Assert.Equal(5, settings.Input.FileTypes.Count);
        Assert.Equal(OutputFormat.Midi, settings.Output.Format);
        Assert.Equal(@"C:\Songs out", settings.Output.OutputFolder);
        Assert.Equal(TrackOperationKind.Rename, Assert.Single(settings.Tracks.Operations).Kind);
        Assert.Empty(settings.SeenTips);
        Assert.Empty(Directory.GetFiles(temp.Path, "*damaged*"));
    }

    [Theory]
    [InlineData("Split + match + remove duplicates", "Practice parts of about 16 bars, repeats left out")]
    [InlineData("Split every instrument separately", "Practice parts of about 16 bars, repeats left out, one set of files per family")]
    [InlineData("Backing track without drums → MIDI", "MIDI backing track without drums")]
    public void SettingsFile_WithAnOldPresetName_OpensAsTheRenamedPresetKeepingItsValues(string oldName, string newName)
    {
        using var temp = new TempFolder("compat");
        string json = "{ \"PresetName\": \"" + oldName + "\", \"Tracks\": { \"OutputFiles\": \"OnePerTrack\" } }";
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), json);

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(newName, settings.PresetName);
        Assert.Equal(OutputFilesMode.OnePerTrack, settings.Tracks.OutputFiles);
        Assert.True(BuiltInPresets.Exists(settings.PresetName));
    }

    [Theory]
    [InlineData("Split every track separately")]
    [InlineData("Split guitar, bass and drums separately")]
    public void SettingsFile_WithAnOldPresetNameThatChangedASetting_OpensAsCustomKeepingItsValues(string oldName)
    {
        // The merged preset does not have this old name's setting, so the saved values must not show as that preset.
        using var temp = new TempFolder("compat");
        string json = "{ \"PresetName\": \"" + oldName + "\", \"Tracks\": { \"OutputFiles\": \"OnePerTrack\", \"KeepTracks\": \"Guitars, Bass, Drums\" } }";
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), json);

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(BuiltInPresets.CustomPresetName, settings.PresetName);
        Assert.Equal(OutputFilesMode.OnePerTrack, settings.Tracks.OutputFiles);
        Assert.Equal("Guitars, Bass, Drums", settings.Tracks.KeepTracks);
    }

    [Fact]
    public void SavedPreset_WithTheNameOfANewBuiltInPreset_IsKeptUnderANameWithSaved()
    {
        using var temp = new TempFolder("compat");
        const string taken = "Songs moved to C Major";
        File.WriteAllText(Path.Combine(temp.Path, "presets.json"),
            "{ \"" + taken + "\": { \"PresetName\": \"" + taken + "\", \"Split\": { \"BarsPerPart\": 7 } }, \"" + taken + " (saved)\": { \"PresetName\": \"x\" }, \"Mine\": { \"PresetName\": \"Mine\" } }");

        var presets = new SettingsStore(temp.Path).LoadUserPresets();

        Assert.False(presets.ContainsKey(taken));
        Assert.Equal(7, presets[taken + " (saved) 2"].Split.BarsPerPart);
        Assert.Equal(taken + " (saved) 2", presets[taken + " (saved) 2"].PresetName);
        Assert.True(presets.ContainsKey(taken + " (saved)"));
        Assert.True(presets.ContainsKey("Mine"));
        Assert.False(BuiltInPresets.IsReservedName(taken + " (saved) 2"));
    }

    [Fact]
    public void SettingsFile_GivenToTheCommandLine_AlsoOpensAsTheRenamedPreset()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "mine.json");
        File.WriteAllText(path, "{ \"PresetName\": \"Every 8 bars\" }");

        Assert.Equal("Practice parts of 8 bars", SettingsStore.LoadFile(path)!.PresetName);
    }

    [Fact]
    public void SettingsFile_GivenToTheCommandLine_SaysWhyItWasNotLoaded()
    {
        using var temp = new TempFolder("compat");
        string missing = Path.Combine(temp.Path, "missing.json");
        string wrong = Path.Combine(temp.Path, "wrong.json");
        File.WriteAllText(wrong, "not a settings file");

        Assert.Null(SettingsStore.LoadFile(missing, out string notFound));
        Assert.Null(SettingsStore.LoadFile(wrong, out string notSettings));
        Assert.EndsWith("was not found.", notFound, StringComparison.Ordinal);
        Assert.EndsWith("is not a ScoreShaper settings file.", notSettings, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsFile_WithoutAPresetName_IsStillRejectedAsDamaged()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"PresetName\": null }");

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(BuiltInPresets.DefaultPresetName, settings.PresetName);
    }

    [Theory]
    [InlineData("{ \"PresetName\": \"Kept\", \"Editor\": { \"RollBendLimits\": null } }")]
    [InlineData("{ \"PresetName\": \"Kept\", \"Editor\": { \"RollBendLimits\": [ { \"TrackName\": null, \"UpSemitones\": 3 } ] } }")]
    public void SettingsFile_WithAMissingBendLimitListOrTrackName_IsRejectedAsDamaged_SoTheLookupNeverMeetsNull(string json)
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), json);

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(BuiltInPresets.DefaultPresetName, settings.PresetName);
        Assert.NotNull(settings.Editor.RollBendLimits);
    }

    [Fact]
    public void SettingsFile_WithoutFitTwoBarsPerLine_GetsTheNewDefault()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Sheets\": { \"MakeSheets\": true } }");

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.True(settings.Sheets.MakeSheets);
        Assert.True(settings.Sheets.FitTwoBarsPerLine);
    }

    [Fact]
    public void SettingsFile_WithFitTwoBarsPerLineOff_KeepsItOff()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Sheets\": { \"MakeSheets\": true, \"FitTwoBarsPerLine\": false } }");

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.False(settings.Sheets.FitTwoBarsPerLine);
    }

    [Fact]
    public void SettingsFromANewerVersion_KeepEveryValueThisVersionKnows()
    {
        using var temp = new TempFolder("compat");
        string newer = SavedByVersion11
            .Replace("\"PresetName\"", "\"FormatVersion\": 99, \"SomethingNew\": { \"A\": 1 }, \"PresetName\"", StringComparison.Ordinal)
            .Replace("\"Format\": \"Midi\"", "\"Format\": \"SomeNewFormat\"", StringComparison.Ordinal)
            .Replace("\"Kind\": \"Rename\"", "\"Kind\": \"SomeNewOperation\"", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), newer);

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(@"C:\Songs", settings.Input.InputFolder);
        Assert.Equal(@"C:\Songs out", settings.Output.OutputFolder);
        Assert.Equal(new OutputSettings().Format, settings.Output.Format);
        // An unknown track change is dropped; it must never turn into another change such as "Remove".
        Assert.Empty(settings.Tracks.Operations);
        Assert.Single(Directory.GetFiles(temp.Path, "settings.from-newer-version-*.json"));
    }

    [Fact]
    public void HandEditedSettings_WithCommentsAndTrailingCommas_Load()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ // my settings\n \"Output\": { \"OutputFolder\": \"D:\\\\Out\", }, }");

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(@"D:\Out", settings.Output.OutputFolder);
    }

    [Fact]
    public void SeenTips_SaveAndLoad_AndEachTipIsRecordedOnce()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        Assert.False(settings.HasSeenTip("editor-toolbar"));

        settings.MarkTipSeen("editor-toolbar");
        settings.MarkTipSeen("editor-toolbar");
        store.SaveLast(settings);

        WizardSettings loaded = store.LoadLast();
        Assert.Equal(["editor-toolbar"], loaded.SeenTips);
        Assert.True(loaded.HasSeenTip("editor-toolbar"));
        Assert.False(loaded.HasSeenTip("audio-stages"));
    }

    [Fact]
    public void SavedSettings_RecordTheirFormatVersion()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);

        store.SaveLast(new WizardSettings());

        Assert.Equal(WizardSettings.CurrentFormatVersion, store.LoadLast().FormatVersion);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.saving"));
    }

    [Fact]
    public void PresetsFile_WithACommentAndACommaTooMany_LoadsAllPresets()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(
            Path.Combine(temp.Path, "presets.json"),
            "// my presets\n{ \"One\": { \"PresetName\": \"One\" }, \"Two\": { \"PresetName\": \"Two\" }, }");

        var presets = new SettingsStore(temp.Path).LoadUserPresets();

        Assert.Equal(["One", "Two"], presets.Keys.Order());
    }

    [Fact]
    public void SettingsFile_WithACommentAndAnUnknownChoice_LosesOnlyThatChoice_AndSaysSo()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "mine.json");
        File.WriteAllText(path, "{ // mine\n \"PresetName\": \"Mine\", \"Split\": { \"Method\": \"FromTheFuture\", \"BarsPerPart\": 7, }, }");

        var settings = SettingsStore.LoadFile(path, out _, out string note);

        Assert.NotNull(settings);
        Assert.Equal("Mine", settings.PresetName);
        Assert.Equal(7, settings.Split.BarsPerPart);
        Assert.Equal(new SplitSettings().Method, settings.Split.Method);
        Assert.Equal($"Some values in \"{path}\" could not be read, so their defaults are used.", note);
    }

    [Fact]
    public void SettingsFile_ThatIsReadCompletely_SaysNothing()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "mine.json");
        File.WriteAllText(path, "{ \"PresetName\": \"Mine\" }");

        Assert.NotNull(SettingsStore.LoadFile(path, out _, out string note));
        Assert.Equal("", note);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{ \"Mine\": { \"PresetName\": \"Mine\" } }")]
    public void SettingsFile_WithoutAnySettingsSection_IsRefused(string json)
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "other.json");
        File.WriteAllText(path, json);

        Assert.Null(SettingsStore.LoadFile(path, out string problem));
        Assert.EndsWith("is not a ScoreShaper settings file.", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsFile_WithAnyListOrTextSetToNull_CountsAsDamaged()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "mine.json");
        var settings = new WizardSettings();
        settings.Input.KeyChoices.Add(new KeyChoice { File = "a.gp", Key = "C/Am" });
        settings.Tracks.Operations.Add(new TrackOperationSettings());
        settings.Editor.SongViews.Add(new SongViewEntry { Path = "a.gp" });
        settings.Editor.RollBendLimits.Add(new TrackBendLimitEntry { TrackName = "Guitar" });
        string complete = JsonSerializer.Serialize(settings);
        var accepted = new List<string>();

        foreach (var way in ListsAndTexts(JsonNode.Parse(complete)!, []))
        {
            JsonNode changed = JsonNode.Parse(complete)!;
            JsonNode parent = way.SkipLast(1).Aggregate(changed, (node, name) => name == "0" ? node[0]! : node[name]!);
            parent[way[^1]] = null;
            File.WriteAllText(path, changed.ToJsonString());
            if (SettingsStore.LoadFile(path) != null)
            {
                accepted.Add(string.Join('.', way));
            }
        }

        Assert.Empty(accepted);
    }

    /// <summary>The way to every text, list and section of the settings, as property names (and "0" for a list's first entry).</summary>
    private static List<List<string>> ListsAndTexts(JsonNode node, List<string> way)
    {
        if (node is JsonArray array)
        {
            return array.Count > 0 && array[0] is JsonObject first ? ListsAndTexts(first, [.. way, "0"]) : [];
        }

        var found = new List<List<string>>();
        foreach (var (name, value) in node.AsObject())
        {
            if (value is JsonValue single && single.GetValueKind() != JsonValueKind.String)
            {
                continue;
            }

            found.Add([.. way, name]);
            if (value is JsonObject or JsonArray)
            {
                found.AddRange(ListsAndTexts(value, [.. way, name]));
            }
        }

        return found;
    }

    [Fact]
    public void OnePresetThatCannotBeRead_DoesNotLoseTheOthers()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "presets.json"), "{ \"Good\": { \"PresetName\": \"Good\" }, \"Bad\": 5 }");

        var presets = new SettingsStore(temp.Path).LoadUserPresets();

        Assert.Equal(["Good"], presets.Keys);
        Assert.Single(Directory.GetFiles(temp.Path, "presets.damaged-*.json"));
    }

    [Fact]
    public void DamagedSettings_AreSaidOnce_AndAGoodFileSaysNothing()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, "{ \"PresetName\": \"Mine\" }");
        var good = new SettingsStore(temp.Path);
        good.LoadLast();
        File.WriteAllText(path, "not settings");
        var first = new SettingsStore(temp.Path);
        first.LoadLast();
        var second = new SettingsStore(temp.Path);
        second.LoadLast();

        Assert.Equal("", good.ResetNotice);
        Assert.Equal("Some of your settings could not be read and are back to the defaults. The old file is kept in the settings folder.", first.ResetNotice);
        Assert.Equal("", second.ResetNotice);
    }

    [Fact]
    public void SettingsOfANewerVersion_GiveOnlyTheSentenceAboutTheNewerVersion()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"FormatVersion\": 999, \"Split\": { \"Method\": \"FromTheFuture\" } }");
        var store = new SettingsStore(temp.Path);

        store.LoadLast();

        Assert.Equal(
            "These settings were saved by a newer ScoreShaper. This version uses all it knows; the full file is kept in the settings folder.",
            store.ResetNotice);
    }

    [Fact]
    public void DamagedPresets_LoadedAgain_KeepOneCopy_AndAChangedFileASecond()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "presets.json");
        File.WriteAllText(path, "{ \"Bad\": 5 }");
        new SettingsStore(temp.Path).LoadUserPresets();
        // As if the first copy were from an earlier day, so the next one gets another name.
        string copy = Assert.Single(Directory.GetFiles(temp.Path, "presets.damaged-*.json"));
        File.Move(copy, Path.Combine(temp.Path, "presets.damaged-2026-01-01_00-00-00.json"));

        var again = new SettingsStore(temp.Path);
        again.LoadUserPresets();

        Assert.Single(Directory.GetFiles(temp.Path, "presets.damaged-*.json"));
        Assert.Equal("", again.ResetNotice);
        File.WriteAllText(path, "{ \"Bad\": 6 }");
        again.LoadUserPresets();
        Assert.Equal(2, Directory.GetFiles(temp.Path, "presets.damaged-*.json").Length);
        Assert.StartsWith("Some of your settings", again.ResetNotice, StringComparison.Ordinal);
    }

    [Fact]
    public void RenamedSavedPreset_KeepsItsSettingsUnderTheNewName()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);
        store.SaveUserPreset("Old name", BuiltInPresets.Create("Every 8 bars"));
        store.SaveUserPreset("Other", BuiltInPresets.Create("Every 4 bars"));

        bool renamed = store.RenameUserPreset("Old name", "New name");

        var presets = new SettingsStore(temp.Path).LoadUserPresets();
        Assert.True(renamed);
        Assert.Equal(["New name", "Other"], presets.Keys.Order());
        Assert.Equal(8, presets["New name"].Split.BarsPerPart);
        Assert.Equal("New name", presets["New name"].PresetName);
    }

    [Fact]
    public void RenameToATakenNameOrOfAMissingPreset_ChangesNothing()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);
        store.SaveUserPreset("One", new WizardSettings());
        store.SaveUserPreset("Two", new WizardSettings());

        Assert.False(store.RenameUserPreset("One", "Two"));
        Assert.False(store.RenameUserPreset("Missing", "Three"));

        Assert.Equal(["One", "Two"], store.LoadUserPresets().Keys.Order());
    }

    [Fact]
    public void DeletedSavedPreset_StaysGoneAfterReloading()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);
        store.SaveUserPreset("Keep", new WizardSettings());
        store.SaveUserPreset("Drop", new WizardSettings());

        bool deleted = store.DeleteUserPreset("Drop");

        Assert.True(deleted);
        Assert.Equal(["Keep"], new SettingsStore(temp.Path).LoadUserPresets().Keys);
        Assert.False(store.DeleteUserPreset("Drop"));
    }

    [Fact]
    public void SettingsFile_WithoutBackupMinutes_GetsFiveAndKeepsAChosenNumber()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Output\": { \"FolderPerSong\": false } }");
        Assert.Equal(5, new SettingsStore(temp.Path).LoadLast().Output.BackupMinutes);

        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Output\": { \"BackupMinutes\": 12 } }");
        Assert.Equal(12, new SettingsStore(temp.Path).LoadLast().Output.BackupMinutes);
    }

    [Fact]
    public void SettingsSavedByVersion11_GetTheDefaultLook()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), SavedByVersion11);

        LookSettings look = new SettingsStore(temp.Path).LoadLast().Look;

        Assert.Equal(LookTheme.Windows, look.Theme);
        Assert.Equal(LookColour.ScoreShaperBlue, look.MainColour);
        Assert.Equal(LookMotion.FollowWindows, look.Motion);
        Assert.Empty(Directory.GetFiles(temp.Path, "*damaged*"));
    }

    [Fact]
    public void SettingsSavedByVersion11_GetTheDefaultSound_ScoreShaperWithTheBuiltInBank()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), SavedByVersion11);

        SoundSettings sound = new SettingsStore(temp.Path).LoadLast().Sound;

        Assert.Equal(SoundEngine.ScoreShaper, sound.Engine);
        Assert.Equal("", sound.BankPath);
        Assert.True(sound.UsesBuiltInBank);
        Assert.Empty(Directory.GetFiles(temp.Path, "*damaged*"));
    }

    [Fact]
    public void Sound_SavesAndLoadsTheChoice_AndAFileWithOnlyTheEngineKeepsTheBuiltInBank()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        settings.Sound.Engine = SoundEngine.Windows;
        settings.Sound.BankPath = @"C:\Banks\Mine.sf2";
        store.SaveLast(settings);

        SoundSettings saved = store.LoadLast().Sound;

        Assert.Equal(SoundEngine.Windows, saved.Engine);
        Assert.Equal(@"C:\Banks\Mine.sf2", saved.BankPath);
        Assert.False(saved.UsesBuiltInBank);

        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Sound\": { \"Engine\": \"Windows\" } }");
        SoundSettings partial = new SettingsStore(temp.Path).LoadLast().Sound;
        Assert.Equal(SoundEngine.Windows, partial.Engine);
        Assert.Equal("", partial.BankPath);
    }

    [Fact]
    public void ToolSettingsAsVersion210WroteThem_KeepEveryValue_AndAreNoDamagedFile()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "tool-settings.json");
        File.WriteAllText(path, """{"quantize":{"grid":"eighth"},"print":{"pages":"all"},"arpeggio":{"swing":"66"}}""");
        var store = new ToolSettingsStore(temp.Path);

        store.Save("other", new ToolValues().With("a", "b"));

        var reopened = new ToolSettingsStore(temp.Path);
        Assert.Equal("eighth", reopened.Load("quantize")!.Text("grid"));
        Assert.Equal("all", reopened.Load("print")!.Text("pages"));
        Assert.Equal(SwingMarks.AmountOfRollPercent(66).ToString(System.Globalization.CultureInfo.InvariantCulture), reopened.Load("arpeggio")!.Text("swingAmount"));
        Assert.Single(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public void TheNamedListsOfVersion1_AreReadWithoutALoss()
    {
        using var temp = new TempFolder("compat");
        void Write(string fileName, string json) => File.WriteAllText(Path.Combine(temp.Path, fileName), json);
        Write("tunings.json", """{"version":1,"tunings":{"My drop":"C2 G2 C3 F3 A3 D4"}}""");
        Write("pattern-library.json", """{"version":1,"patterns":[{"name":"Rock","folder":"","kind":"strum","settings":{"a":"b"}}]}""");
        Write("bend-presets.json", """{"version":1,"presets":{"Slow":{"Direction":"Both","DepthCents":50}}}""");
        Write("keyswitch-maps.json", """{"version":1,"maps":{"Library":{"map":"Palm mute=C1","lead":11}}}""");
        Write("kits.json", """{"version":1,"kits":{"My kit":[{"name":"Kick","sound":36,"line":9,"head":"Normal"}]}}""");
        Write("remap-tables.json", """{"version":1,"tables":{"Drop D":"E>D"}}""");
        Write("custom-scales.json", """{"version":1,"scales":{"My minor":"0 2 3 5 7 9 10"}}""");

        Assert.Equal(["My drop"], new TuningStore(temp.Path).Names);
        Assert.Equal(["Rock"], new PatternLibraryStore(temp.Path, false).Names(PatternKinds.Strum));
        Assert.Equal(["Slow"], new BendPresetStore(temp.Path).Names);
        Assert.Equal(["Library"], new KeyswitchMapStore(temp.Path).Names);
        Assert.Equal(["My kit"], new KitStore(temp.Path).Names);
        Assert.Equal(["Drop D"], new RemapTableStore(temp.Path).Names);
        Assert.Equal(["My minor"], new CustomScaleStore(temp.Path).Names);
    }

    [Fact]
    public void ASettingsFileWithoutTheSoundPartsCounts_AsDamaged_ByHasAllParts()
    {
        var settings = new WizardSettings();
        Assert.True(settings.HasAllParts());

        settings.Sound.BankPath = null!;
        Assert.False(settings.HasAllParts());

        settings.Sound = null!;
        Assert.False(settings.HasAllParts());
    }

    [Fact]
    public void Look_SavesAndLoadsEveryChoice_AndAFileWithOnlyOneChoiceKeepsTheOtherDefaults()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings { Look = { Theme = LookTheme.Dark, MainColour = LookColour.Windows, Motion = LookMotion.Off } };

        store.SaveLast(settings);
        LookSettings saved = store.LoadLast().Look;
        Assert.Equal((LookTheme.Dark, LookColour.Windows, LookMotion.Off), (saved.Theme, saved.MainColour, saved.Motion));

        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Look\": { \"Theme\": \"Light\" } }");
        LookSettings partial = new SettingsStore(temp.Path).LoadLast().Look;
        Assert.Equal((LookTheme.Light, LookColour.ScoreShaperBlue, LookMotion.FollowWindows), (partial.Theme, partial.MainColour, partial.Motion));
    }

    [Fact]
    public void LockedSettingsFile_KeepsItsContentAfterASave()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, SavedByVersion11);
        var store = new SettingsStore(temp.Path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.LoadLast();
            Assert.Contains("could not be read", store.LoadProblem);
            Assert.Throws<IOException>(() => store.SaveLast(new WizardSettings()));
        }

        Assert.Equal(SavedByVersion11, File.ReadAllText(path));
    }

    [Fact]
    public void SettingsFileUnreadAtTheStart_IsCopiedBeforeItIsWrittenOver()
    {
        using var temp = new TempFolder("compat");
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, SavedByVersion11);
        var store = new SettingsStore(temp.Path);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.LoadLast();
        }

        store.SaveLast(new WizardSettings());

        Assert.Equal(SavedByVersion11, File.ReadAllText(Assert.Single(Directory.GetFiles(temp.Path, "settings.unread-*.json"))));
        Assert.NotEqual(SavedByVersion11, File.ReadAllText(path));
    }

    [Fact]
    public void LockedPresetsFile_RefusesEveryChangeAndKeepsItsContent()
    {
        using var temp = new TempFolder("compat");
        var store = new SettingsStore(temp.Path);
        store.SaveUserPreset("Mine", new WizardSettings());
        string path = Path.Combine(temp.Path, "presets.json");
        string before = File.ReadAllText(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<IOException>(() => store.SaveUserPreset("Other", new WizardSettings()));
            Assert.Throws<IOException>(() => store.RenameUserPreset("Mine", "Yours"));
            Assert.Throws<IOException>(() => store.DeleteUserPreset("Mine"));
        }

        Assert.Equal(before, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("Practice parts between repeat signs", 4, 1)]
    [InlineData("By repeats", 4, 1)]
    [InlineData("Custom", 4, 4)]
    public void RepeatSignPreset_SavedWithFourBars_LoadsWithOne(string presetName, int savedBars, int loadedBars)
    {
        using var temp = new TempFolder("compat");
        string json = "{ \"PresetName\": \"" + presetName + "\", \"Split\": { \"Method\": \"ByRepeats\", \"MinimumBarsPerPart\": " + savedBars + " } }";
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), json);

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(loadedBars, settings.Split.MinimumBarsPerPart);
    }
    /// <summary>A settings folder as 2.8.0 left it: an own preset called Convert only (a built-in one has that name since 2.9.0), which was the chosen one.</summary>
    private static void WriteOwnConvertOnly(string folder, int chosenBarsPerPart)
    {
        const string preset = "{ \"PresetName\": \"Convert only\", \"Split\": { \"BarsPerPart\": 8 } }";
        File.WriteAllText(Path.Combine(folder, "presets.json"), "{ \"Convert only\": " + preset + ", \"Broken\": 5 }");
        string chosen = "{ \"PresetName\": \"Convert only\", \"Split\": { \"BarsPerPart\": " + chosenBarsPerPart.ToString(System.Globalization.CultureInfo.InvariantCulture) + " } }";
        File.WriteAllText(Path.Combine(folder, "settings.json"), chosen);
    }

    private static WizardSettings Start(string folder)
    {
        var store = new SettingsStore(folder);
        var settings = store.LoadLast();
        store.KeepRenamedPresets(settings);
        return settings;
    }

    [Fact]
    public void AnOwnConvertOnlyThatWasChosen_IsStillChosenUnderItsNewName_AtEveryStart()
    {
        using var temp = new TempFolder("compat");
        WriteOwnConvertOnly(temp.Path, chosenBarsPerPart: 8);

        Assert.Equal("Convert only (saved)", Start(temp.Path).PresetName);
        var second = Start(temp.Path);

        Assert.Equal("Convert only (saved)", second.PresetName);
        Assert.Equal(8, second.Split.BarsPerPart);
        string presets = File.ReadAllText(Path.Combine(temp.Path, "presets.json"));
        Assert.Contains("\"Convert only (saved)\"", presets);
        Assert.DoesNotContain("\"Convert only\":", presets);
        Assert.Contains("\"Broken\": 5", presets);
    }

    [Fact]
    public void TheBuiltInConvertOnly_StaysChosen_WhenTheSettingsAreNotThoseOfTheOwnPreset()
    {
        using var temp = new TempFolder("compat");
        WriteOwnConvertOnly(temp.Path, chosenBarsPerPart: 16);

        Assert.Equal(BuiltInPresets.ConvertOnlyPresetName, Start(temp.Path).PresetName);
        Assert.Equal(BuiltInPresets.ConvertOnlyPresetName, Start(temp.Path).PresetName);
        Assert.True(new SettingsStore(temp.Path).LoadUserPresets().ContainsKey("Convert only (saved)"));
    }

    [Fact]
    public void TwoPresetsOfTheSameName_AreBothThere()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "presets.json"),
            "{ \"Mine\": { \"PresetName\": \"Mine\", \"Split\": { \"BarsPerPart\": 7 } }, \"Mine\": { \"PresetName\": \"Mine\", \"Split\": { \"BarsPerPart\": 9 } } }");

        var presets = new SettingsStore(temp.Path).LoadUserPresets();

        Assert.Equal(["Mine", "Mine (saved)"], presets.Keys.Order());
        Assert.Equal(7, presets["Mine"].Split.BarsPerPart);
        Assert.Equal(9, presets["Mine (saved)"].Split.BarsPerPart);
    }

    [Fact]
    public void ADamagedSettingsFileWithANameThatIsThereTwice_IsStillRescued()
    {
        using var temp = new TempFolder("compat");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"),
            "{ \"PresetName\": \"first\", \"PresetName\": \"Custom\", \"Split\": { \"Method\": \"Sideways\", \"BarsPerPart\": 7, \"BarsPerPart\": 9 } }");

        WizardSettings settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal("Custom", settings.PresetName);
        Assert.Equal(9, settings.Split.BarsPerPart);
    }

    [Fact]
    public void AFolderWithoutSuchAPreset_IsLeftAsItIs()
    {
        using var temp = new TempFolder("compat");
        const string presets = "{ \"Mine\": { \"PresetName\": \"Mine\" } }";
        const string settings = "{ \"PresetName\": \"Convert only\" }";
        File.WriteAllText(Path.Combine(temp.Path, "presets.json"), presets);
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), settings);

        Assert.Equal(BuiltInPresets.ConvertOnlyPresetName, Start(temp.Path).PresetName);

        Assert.Equal(presets, File.ReadAllText(Path.Combine(temp.Path, "presets.json")));
        Assert.Equal(settings, File.ReadAllText(Path.Combine(temp.Path, "settings.json")));
    }

}
