using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The "Convert only" preset and the two output formats it is for (MusicXML and a text tab): nothing in the music changes, only the file type.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ConvertOnlyTests : IDisposable
{
    private const string SongName = "band";

    private readonly TempFolder temp = new("convert");
    private readonly string input;
    private readonly string output;

    public ConvertOnlyTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, SongName + ".gp"), TestSongs.ToGuitarProBytes(TrackSongs.GuitarBassDrums()));
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings Settings(OutputFormat format)
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = format;
        return settings;
    }

    private static async Task<FileReport> Run(WizardSettings settings)
    {
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return result.Files.Single();
    }

    /// <summary>The sounding pitch of every note, track by track, in the order of the song (a drum note is its drum's key).</summary>
    private static List<List<int>> PitchesByTrack(AlphaTab.Model.Score score) =>
        score.Tracks.Select(track => track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes)
            .Select(MusicReader.SoundingPitch).ToList()).ToList();

    [Fact]
    public void Preset_ChangesNothing_EveryChangeOptionIsOff_AndItIsAWholeSongPreset()
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        var defaults = new WizardSettings();

        Assert.Equal(SplitMethod.WholeSong, settings.Split.Method);
        Assert.False(settings.Split.WriteOutRepeats);
        Assert.False(settings.Split.LeaveOutEmptyBars);
        Assert.True(settings.Split.LeaveOutSilentParts);
        Assert.Equal(DuplicateRemovalMode.Off, settings.Duplicates.Mode);
        Assert.Equal(defaults.Pitch.Mode, settings.Pitch.Mode);
        Assert.Equal(defaults.Pitch.Retune, settings.Pitch.Retune);
        Assert.Empty(settings.Tracks.Operations);
        Assert.Equal(defaults.Tracks.KeepTracks, settings.Tracks.KeepTracks);
        Assert.Equal(defaults.Tracks.OutputFiles, settings.Tracks.OutputFiles);
        Assert.Equal(defaults.Practice.Speeds, settings.Practice.Speeds);
        Assert.False(settings.Practice.SpeedUpFile);
        Assert.False(settings.Sheets.MakeSheets);
        Assert.True(settings.Keep.Lyrics && settings.Keep.ChordNames && settings.Keep.SectionMarkers && settings.Keep.Dynamics && settings.Keep.PlayingTechniques);
        Assert.Empty(SettingsValidator.Validate(settings, checkFolders: false));
    }

    [Fact]
    public void Preset_IsInTheWholeSongsGroup_WithItsOwnSentence_AndTheFormatsAreNamed()
    {
        var info = PresetGuide.Describe(BuiltInPresets.ConvertOnlyPresetName);

        Assert.Equal("Whole songs", info.Group);
        Assert.Contains("MusicXML", info.Description);
        Assert.Equal([".musicxml"], OutputFormats.ExtensionsFor(OutputFormat.MusicXml));
        Assert.Equal([".txt"], OutputFormats.ExtensionsFor(OutputFormat.TextTab));
        Assert.Equal([".gp", ".mid"], OutputFormats.ExtensionsFor(OutputFormat.GuitarProAndMidi));
        var musicXml = Settings(OutputFormat.MusicXml);
        Assert.StartsWith("the new files are MusicXML files", ResultSentences.Output(musicXml.Output, musicXml.Sheets, musicXml.Tracks));
        var textTab = Settings(OutputFormat.TextTab);
        Assert.StartsWith("the new files are text tab files (.txt)", ResultSentences.Output(textTab.Output, textTab.Sheets, textTab.Tracks));
    }

    [Fact]
    public async Task GuitarProAndMidi_HaveTheNotesOfTheSong()
    {
        var source = TrackSongs.GuitarBassDrums();

        var report = await Run(Settings(OutputFormat.GuitarProAndMidi));

        Assert.Equal(FileStatus.Success, report.Status);
        var outputs = report.Parts.Single().Outputs;
        Assert.Equal([".gp", ".mid"], outputs.Select(path => Path.GetExtension(path)).ToList());
        Assert.Equal(PitchesByTrack(source), PitchesByTrack(ScoreReader.LoadFile(outputs[0])));
        Assert.Equal(PitchesByTrack(source).SelectMany(pitches => pitches).Order(), PitchesByTrack(MidiImporter.ToScore(File.ReadAllBytes(outputs[1]), [])).SelectMany(pitches => pitches).Order());
    }

    [Fact]
    public async Task MusicXml_OneFilePerSong_HasEveryNoteOfEveryTrack_AtItsExactPitch()
    {
        var source = TrackSongs.GuitarBassDrums();

        var report = await Run(Settings(OutputFormat.MusicXml));

        Assert.Equal(FileStatus.Success, report.Status);
        string file = Assert.Single(report.Parts.Single().Outputs);
        Assert.Equal(".musicxml", Path.GetExtension(file));
        Assert.StartsWith(SongName, Path.GetFileNameWithoutExtension(file), StringComparison.Ordinal);
        var read = ScoreReader.LoadFile(file);
        Assert.Equal(source.Tracks.Select(track => track.Name), read.Tracks.Select(track => track.Name));
        Assert.Equal(PitchesByTrack(source), PitchesByTrack(read));
        Assert.Equal(8, PitchesByTrack(read).Sum(pitches => pitches.Count));
    }

    [Fact]
    public async Task TextTab_OneFilePerSong_HasEveryStringTrack_WithTheFretsOfTheSong()
    {
        var source = TrackSongs.GuitarBassDrums();

        var report = await Run(Settings(OutputFormat.TextTab));

        Assert.Equal(FileStatus.Success, report.Status);
        string file = Assert.Single(report.Parts.Single().Outputs);
        Assert.Equal(".txt", Path.GetExtension(file));
        string text = File.ReadAllText(file);
        Assert.Contains("Guitar" + TextTabWriter.LineEnd, text);
        Assert.Contains("Bass" + TextTabWriter.LineEnd, text);
        Assert.DoesNotContain("Drums", text);
        var read = TextTabReader.Read(File.ReadAllBytes(file), SongName).Score!;
        var stringTracks = source.Tracks.Where(track => TextTabWriter.StringedStaff(track) is not null).ToList();
        Assert.Equal(2, read.Tracks.Count);
        Assert.Equal(stringTracks.Select(track => FretsOf(track)), read.Tracks.Select(FretsOf));
    }

    /// <summary>The note by note content a text tab holds: string and fret.</summary>
    private static List<string> FretsOf(AlphaTab.Model.Track track) =>
        track.Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes)
            .Select(note => $"s{(int)note.String}f{(int)note.Fret}={MusicReader.SoundingPitch(note)}").ToList();

    [Theory]
    [InlineData(OutputFilesMode.AllTogether)]
    [InlineData(OutputFilesMode.OnePerTrack)]
    public async Task TextTab_ASongWithoutStringTracks_FailsWithASentence_AndLeavesNoFile(OutputFilesMode mode)
    {
        File.WriteAllBytes(Path.Combine(input, SongName + ".gp"), TestSongs.ToGuitarProBytes(TrackSongs.Build("\\track \"Drums\" \\instrument percussion :4 36 38 42 r |")));
        var settings = Settings(OutputFormat.TextTab);
        settings.Tracks.OutputFiles = mode;

        var report = await Run(settings);

        Assert.Equal(FileStatus.Failed, report.Status);
        Assert.Contains("no text tab", string.Join(" ", report.Parts.Select(part => part.Reason)) + report.Reason);
        Assert.Empty(report.Parts.SelectMany(part => part.Outputs));
        Assert.False(Directory.Exists(output) && Directory.EnumerateFiles(output, SongName + "*.txt", SearchOption.AllDirectories).Any());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextTab_OneFilePerTrack_SkipsOnlyTheDrumPart(bool makesSheets)
    {
        var settings = Settings(OutputFormat.TextTab);
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        settings.Sheets.MakeSheets = makesSheets;
        settings.Sheets.OnePdfPerSong = makesSheets;

        var report = await Run(settings);

        Assert.Equal(FileStatus.Success, report.Status);
        var drums = report.Parts.Single(part => part.Group == "Drums");
        Assert.Equal(FileStatus.Skipped, drums.Status);
        Assert.Equal("Drums has no strings, so it has no text tab.", drums.Reason);
        Assert.Equal(2, report.Parts.SelectMany(part => part.Outputs).Count(path => path.EndsWith(".txt", StringComparison.Ordinal)));
        Assert.Equal(makesSheets ? 1 : 0, drums.Outputs.Count(path => path.EndsWith(".pdf", StringComparison.Ordinal) && File.Exists(path)));
        Assert.Equal(makesSheets, File.Exists(report.SongSheet));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextTab_OneFilePerTrack_PreviewNamesTheFilesOfTheRun(bool makesSheets)
    {
        var settings = Settings(OutputFormat.TextTab);
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        settings.Sheets.MakeSheets = makesSheets;

        var preview = (await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None)).Files.Single();
        var report = await Run(settings);

        Assert.Equal(report.Parts.Select(part => part.Reason), preview.Parts.Select(part => part.Reason));
        Assert.Equal(report.Parts.SelectMany(part => part.Outputs), preview.Parts.SelectMany(part => part.Outputs));
        Assert.Equal(FileStatus.Skipped, preview.Parts.Single(part => part.Group == "Drums").Status);
    }

    [Fact]
    public async Task TextTab_TheSecondPartOfACutSong_StartsWithItsBarOfTheSong()
    {
        File.WriteAllBytes(Path.Combine(input, SongName + ".gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 1, 2, 3)));
        var settings = Settings(OutputFormat.TextTab);
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = 2;
        settings.Split.MinimumBarsPerPart = 1;

        var report = await Run(settings);

        string text = File.ReadAllText(report.Parts[1].Outputs.Single());
        Assert.Contains("\n  3 ", text);
        Assert.DoesNotContain("Bars of the song", text);
    }

    [Theory]
    [InlineData(OutputFormat.MusicXml, ".musicxml")]
    [InlineData(OutputFormat.TextTab, ".txt")]
    public async Task ANameThatIsTaken_GetsANumber_LikeEveryOtherFile(OutputFormat format, string ending)
    {
        var settings = Settings(format);
        settings.Output.IfFileExists = ExistingFileMode.AddNumber;

        var first = await Run(settings);
        var second = await Run(settings);

        Assert.Equal($"{SongName} - 01{ending}", Path.GetFileName(first.Parts.Single().Outputs.Single()));
        Assert.Equal($"{SongName} - 01 (2){ending}", Path.GetFileName(second.Parts.Single().Outputs.Single()));
    }

    [Fact]
    public async Task TextTab_NamesTheTracksWithoutStrings_InTheWarningsOfTheRun()
    {
        var report = await Run(Settings(OutputFormat.TextTab));

        Assert.Contains("Tracks without strings are not in the text tab: Drums.", report.Parts.Single().Warnings);
    }

    [Fact]
    public async Task TextTab_APlainGuitarSong_HasNoNotice()
    {
        File.WriteAllBytes(Path.Combine(input, SongName + ".gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 7.6 5.6 5.6 |")));

        var report = await Run(Settings(OutputFormat.TextTab));

        Assert.Empty(report.Parts.Single().Warnings);
    }

    [Fact]
    public async Task MusicXml_WhatTheFileCannotHold_IsAWarningOfTheRun()
    {
        File.WriteAllBytes(Path.Combine(input, SongName + ".gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6{v} 7.6{pm} 5.6 5.6 |")));

        var report = await Run(Settings(OutputFormat.MusicXml));

        Assert.Equal(FileStatus.Success, report.Status);
        Assert.Contains(report.Parts.Single().Warnings, warning => warning.Contains("The MusicXML file does not hold", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("70, 85", false, 0)]
    [InlineData("70, 85, 100", true, 3)]
    public async Task TextTab_WithPracticeSpeeds_IsWrittenOnce_WithoutASpeedInItsName(string speeds, bool sheets, int sheetFiles)
    {
        var settings = Settings(OutputFormat.TextTab);
        settings.Practice.Speeds = speeds;
        settings.Sheets.MakeSheets = sheets;

        var report = await Run(settings);

        var part = report.Parts.Single();
        Assert.Equal(FileStatus.Success, part.Status);
        string textTab = Assert.Single(part.Outputs, path => Path.GetExtension(path) == ".txt");
        Assert.DoesNotContain("%", Path.GetFileName(textTab), StringComparison.Ordinal);
        Assert.False(part.OutputSpeeds.ContainsKey(textTab));
        Assert.Equal(sheetFiles, part.Outputs.Count(path => Path.GetExtension(path) == ".pdf"));
        Assert.Contains(part.Warnings, warning => warning.StartsWith("A text tab holds no tempo", StringComparison.Ordinal));
    }

}
