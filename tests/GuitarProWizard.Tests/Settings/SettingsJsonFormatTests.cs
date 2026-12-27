using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>
/// The settings files are written by generated code (SettingsJsonContext) so the start does not build reflection metadata. The text of
/// the files must stay exactly what the reflection writer of the earlier versions wrote, so an update never rewrites a setup.
/// </summary>
public class SettingsJsonFormatTests
{
    /// <summary>The options the store used before the generated code: the text every older version wrote.</summary>
    private static readonly JsonSerializerOptions EarlierOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Values that differ from the defaults in every kind of place: text, numbers, switches, choices, lists, nested lists.</summary>
    private static WizardSettings FullSettings()
    {
        var settings = new WizardSettings
        {
            PresetName = "My own \u2192 \"quoted\" preset",
            CheckedAddonVersion = "2.0.0",
            SeenTips = ["editor-rail", "audio-rail"],
        };
        settings.Input.InputFolder = @"C:\Songs";
        settings.Input.IncludeSubfolders = false;
        settings.Input.FileTypes = [".gp", ".mid"];
        settings.Input.KeyChoices = [new KeyChoice { File = @"a\b.gp", Key = "G/Em", Stamp = "12-34" }];
        settings.Split.Method = SplitMethod.WholeSong;
        settings.Split.BarsPerPart = 8;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
        settings.Tracks.Operations = [new TrackOperationSettings { Kind = TrackOperationKind.Rename, ReplaceText = "Gtr", WithText = "Guitar" }];
        settings.Pitch.Semitones = -3;
        settings.Output.OutputFolder = @"C:\Songs out";
        settings.Output.Format = OutputFormat.Midi;
        settings.Sheets.MakeSheets = true;
        settings.Run.ParallelFiles = false;
        settings.Editor.RecentSongs = [@"C:\Songs\one.gp", @"C:\Songs\two.gp"];
        settings.Editor.PinnedSongs = [@"C:\Songs\one.gp"];
        settings.Editor.ReopenLastSong = true;
        settings.Editor.PlaySpeedPercent = 75;
        settings.Editor.MetronomeSound = ClickSound.WoodBlock;
        settings.Editor.CountInBars = 2;
        settings.Editor.PlayRepeats = false;
        settings.Editor.MidiKeyboardEntry = true;
        settings.Editor.NewSongTemplate = "Band";
        settings.Editor.SpeedTrainerTopPercent = 120;
        settings.Editor.MusicView = MusicViewKind.Roll;
        settings.Editor.RollSplitShare = 0.35;
        settings.Look.Theme = LookTheme.Dark;
        settings.MidiInput.OnDevices = ["Piano A"];
        settings.MidiInput.OffDevices = ["Pad B"];
        settings.MidiInput.RecordOffsetMilliseconds = -40;
        settings.MidiInput.RecordTidying = RollTidying.Light;
        settings.Sound.Engine = SoundEngine.Windows;
        settings.Sound.BankPath = @"C:\Banks\My bank.sf2";
        return settings;
    }

    private static readonly string RunningVersion = typeof(SettingsStore).Assembly.GetName().Version!.ToString(3);

    [Fact]
    public void SavedSettings_AreByteIdenticalToTheTextOfTheReflectionWriter()
    {
        using var temp = new TempFolder("jsonformat");
        WizardSettings settings = FullSettings();

        new SettingsStore(temp.Path).SaveLast(settings);

        WizardSettings stamped = settings.Clone();
        stamped.FormatVersion = WizardSettings.CurrentFormatVersion;
        stamped.AppVersion = RunningVersion;
        string expected = JsonSerializer.Serialize(stamped, EarlierOptions);
        Assert.Equal(expected, File.ReadAllText(Path.Combine(temp.Path, "settings.json")));
    }

    [Fact]
    public void SavedPresets_AreByteIdenticalToTheTextOfTheReflectionWriter()
    {
        using var temp = new TempFolder("jsonformat");
        var store = new SettingsStore(temp.Path);

        store.SaveUserPreset("First", FullSettings());
        store.SaveUserPreset("Second", new WizardSettings());

        WizardSettings first = FullSettings();
        first.FormatVersion = WizardSettings.CurrentFormatVersion;
        first.PresetName = "First";
        first.AppVersion = RunningVersion;
        var second = new WizardSettings { FormatVersion = WizardSettings.CurrentFormatVersion, AppVersion = RunningVersion, PresetName = "Second" };
        string expected = JsonSerializer.Serialize(new Dictionary<string, WizardSettings> { ["First"] = first, ["Second"] = second }, EarlierOptions);
        Assert.Equal(expected, File.ReadAllText(Path.Combine(temp.Path, "presets.json")));
    }

    [Fact]
    public void AFullSettingsFile_LoadsAndIsWrittenBackUnchanged()
    {
        using var temp = new TempFolder("jsonformat");
        var store = new SettingsStore(temp.Path);
        store.SaveLast(FullSettings());
        string firstText = File.ReadAllText(Path.Combine(temp.Path, "settings.json"));

        WizardSettings loaded = store.LoadLast();
        store.SaveLast(loaded);

        Assert.Equal(firstText, File.ReadAllText(Path.Combine(temp.Path, "settings.json")));
        WizardSettings expected = FullSettings();
        expected.FormatVersion = WizardSettings.CurrentFormatVersion;
        expected.AppVersion = RunningVersion;
        Assert.Equal(SettingsJson(expected), SettingsJson(loaded));
    }

    [Fact]
    public void Clone_KeepsEveryValueAndSharesNothingWithTheOriginal()
    {
        WizardSettings original = FullSettings();

        WizardSettings copy = original.Clone();
        copy.Editor.RecentSongs.Add("changed");
        copy.Input.KeyChoices[0].Key = "changed";

        Assert.Equal(SettingsJson(FullSettings()), SettingsJson(original));
        Assert.NotEqual(SettingsJson(original), SettingsJson(copy));
        Assert.Equal(SettingsJson(original), SettingsJson(original.Clone()));
    }

    /// <summary>Every value as text, for comparing two settings objects (the reflection writer is independent of the code under test).</summary>
    private static string SettingsJson(WizardSettings settings) => JsonSerializer.Serialize(settings, EarlierOptions);
}
