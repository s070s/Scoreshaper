using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>File and folder names of a run: the instrument once, the track in the name, the full-speed file, shortened names.</summary>
public sealed class OutputNamesTests : IDisposable
{
    private readonly TempFolder temp = new("output-names");
    private readonly string input;
    private readonly string output;

    public OutputNamesTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private void WriteBand(string name) =>
        File.WriteAllBytes(Path.Combine(input, name), TestSongs.ToGuitarProBytes(TrackSongs.GuitarBassDrums()));

    private WizardSettings SettingsFor(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = OutputFormat.GuitarPro;
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings) =>
        new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASingersPartsWithoutTheWords_StayInOneFamilyFolder(bool previewOnly)
    {
        // Sixteen different bars with a word under every note, so that the 4 parts take the words out one after another.
        var bars = Enumerable.Range(1, 16).Select(bar => $"{bar}.1 {bar + 1}.1 {bar + 2}.1 {bar}.1");
        string words = string.Join(" ", Enumerable.Repeat("la", 64));
        string melody = $"\\track \"Melody\" \\instrument 65 \\tuning E4 B3 G3 D3 A2 E2 \\lyrics \"{words}\" :4 {string.Join(" | ", bars)} |";
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TrackSongs.Build(melody)));
        var settings = SettingsFor("Every 4 bars");
        settings.Keep.Lyrics = false;
        settings.Output.FolderPerInstrument = true;

        var result = await new BatchProcessor().RunAsync(settings, previewOnly, null, CancellationToken.None);

        var outputs = result.Files.Single().Parts.SelectMany(part => part.Outputs).ToList();
        Assert.NotEmpty(outputs);
        Assert.All(outputs, path => Assert.Contains("Vocals", Path.GetRelativePath(output, path)));
    }

    [Fact]
    public async Task FolderPerInstrumentFirst_WithFilesPerFamily_HoldsTheInstrumentOnlyOnce()
    {
        WriteBand("band.gp");
        var settings = SettingsFor("Split guitar, bass and drums separately");
        settings.Output.FolderPerInstrument = true;
        settings.Output.FolderPerTrack = true;

        var result = await Run(settings);

        var outputs = result.Files.Single().Parts.SelectMany(part => part.Outputs).ToList();
        Assert.NotEmpty(outputs);
        foreach (string path in outputs)
        {
            var folders = Path.GetRelativePath(output, Path.GetDirectoryName(path)!).Split(Path.DirectorySeparatorChar);
            Assert.Equal(folders.Length, folders.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        Assert.Contains(outputs, path => Path.GetRelativePath(output, path).StartsWith("Bass" + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    [Fact]
    public async Task FilePerTrackWithoutATrackFolder_NamesTheTrackInTheFileName()
    {
        WriteBand("band.gp");
        var settings = SettingsFor("Split every track separately");
        settings.Output.FolderPerTrack = false;

        var result = await Run(settings);

        var names = result.Files.Single().Parts.SelectMany(part => part.Outputs).Select(Path.GetFileName).ToList();
        Assert.Contains(names, name => name!.Contains("Guitar"));
        Assert.Contains(names, name => name!.Contains("Bass"));
        Assert.Contains(names, name => name!.Contains("Drums"));
        Assert.DoesNotContain(names, name => name!.Contains("(2)"));
    }

    [Fact]
    public async Task FilePerTrackWithATrackFolder_KeepsTheTrackOutOfTheFileName()
    {
        WriteBand("band.gp");
        var settings = SettingsFor("Split every track separately");
        settings.Output.FolderPerTrack = true;

        var result = await Run(settings);

        var outputs = result.Files.Single().Parts.SelectMany(part => part.Outputs).ToList();
        foreach (string track in new[] { "Guitar", "Bass", "Drums" })
        {
            Assert.Contains(outputs, path => Path.GetFileName(Path.GetDirectoryName(path)!).Contains(track, StringComparison.Ordinal));
        }

        Assert.DoesNotContain(outputs.Select(Path.GetFileName), name => name!.Contains("Bass") || name.Contains("Drums"));
    }

    [Fact]
    public async Task SeveralSpeeds_NameTheFullSpeedFile100Percent()
    {
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));
        var settings = SettingsFor("Every 8 bars");
        settings.Practice.Speeds = "70, 85, 100";

        var result = await Run(settings);

        var names = result.Files.Single().Parts.Single().Outputs.Select(Path.GetFileNameWithoutExtension).ToList();
        Assert.Equal(["song - 01 (70%)", "song - 01 (85%)", "song - 01 (100%)"], names);
    }

    [Fact]
    public async Task OnlyFullSpeed_KeepsThePlainFileName()
    {
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));
        var settings = SettingsFor("Every 8 bars");
        settings.Practice.Speeds = "100";

        var result = await Run(settings);

        Assert.Equal(["song - 01"], result.Files.Single().Parts.Single().Outputs.Select(Path.GetFileNameWithoutExtension));
    }

    [Fact]
    public async Task ALongSongName_IsFlaggedAsShortened_AndAShortOneIsNot()
    {
        string longName = new string('a', 40) + " " + new string('b', 40);
        File.WriteAllBytes(Path.Combine(input, longName + ".gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));
        File.WriteAllBytes(Path.Combine(input, "short.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));

        var result = await Run(SettingsFor("Every 8 bars"));

        Assert.True(result.Files.Single(file => file.RelativePath.StartsWith('a')).Parts.Single().NameShortened);
        Assert.False(result.Files.Single(file => file.RelativePath == "short.gp").Parts.Single().NameShortened);
    }

    [Fact]
    public async Task ALongSongName_IsNotFlagged_WhenNeitherTheFolderNorTheTemplateUsesIt()
    {
        string longName = new string('a', 40) + " " + new string('b', 40);
        File.WriteAllBytes(Path.Combine(input, longName + ".gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));
        var settings = SettingsFor("Every 8 bars");
        settings.Output.FolderPerSong = false;
        settings.Output.FileNameTemplate = "part {part:00}";

        var result = await Run(settings);

        Assert.False(result.Files.Single().Parts.Single().NameShortened);
    }

    [Fact]
    public async Task ALongTitle_IsFlagged_OnlyWhenTheTemplateUsesTheTitle()
    {
        string longTitle = new string('t', 70);
        var score = TestSongs.FromAlphaTex($"\\title \"{longTitle}\" . \\track \"Guitar\" :4 0.6 r r r |");
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(score));
        var withTitle = SettingsFor("Every 8 bars");
        withTitle.Output.FileNameTemplate = "{title} - {part:00}";
        var withoutTitle = SettingsFor("Every 8 bars");

        Assert.True((await Run(withTitle)).Files.Single().Parts.Single().NameShortened);
        Assert.False((await Run(withoutTitle)).Files.Single().Parts.Single().NameShortened);
    }
}
