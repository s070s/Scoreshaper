using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A songs folder with nothing to read gets one plain sentence that names the file types the run reads.</summary>
public sealed class NoSongsNoticeTests : IDisposable
{
    private const string Start = "No songs found in this folder. ScoreShaper reads ";

    private readonly TempFolder temp = new("nosongs");
    private readonly string input;

    public NoSongsNoticeTests()
    {
        input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private async Task<string> NoticeFor(Action<WizardSettings>? changeSettings = null)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        changeSettings?.Invoke(settings);

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);

        return Assert.Single(result.Notices, notice => notice.StartsWith("No songs found", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EmptyFolder_NamesEveryKindThatIsRead()
    {
        string notice = await NoticeFor();

        Assert.StartsWith(Start + "Guitar Pro, MIDI, MusicXML and alphaTex files (", notice, StringComparison.Ordinal);
        Assert.Contains(".gp, .gpx, .gp5, .gp4, .gp3, .mid, .midi, .rmi, .kar, .musicxml, .mxl, .atex, .alphatex)", notice, StringComparison.Ordinal);
        Assert.DoesNotContain(".xml)", notice, StringComparison.Ordinal);
        Assert.EndsWith("alphatex).", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("Other formats", notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FolderWithOnlyTextFiles_GivesTheSameSentence()
    {
        File.WriteAllText(Path.Combine(input, "readme.txt"), "x");

        string notice = await NoticeFor();

        Assert.StartsWith(Start, notice, StringComparison.Ordinal);
        Assert.Contains("(.gp, .gpx", notice, StringComparison.Ordinal);
        Assert.Contains("Other formats (.cap, .capx, .ptb, .tg, .mscz) cannot be read", notice, StringComparison.Ordinal);
    }

    private static InputSettings DefaultInput() => new();

    private static SkippedFiles Skipped(params string[] extensions)
    {
        var skipped = new SkippedFiles();
        foreach (string extension in extensions)
        {
            skipped.CountOtherType(extension);
        }

        return skipped;
    }

    [Fact]
    public void AFolderWithOnlyXmlFiles_NamesTheTickBoxAndNotOtherFormats()
    {
        string notice = NoSongsNotice.ForStartPage(DefaultInput(), Skipped(".xml", ".xml"));

        Assert.StartsWith(Start, notice, StringComparison.Ordinal);
        Assert.EndsWith("Not read: 2 .xml files (tick MusicXML as .xml under File types to read them).", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("Other formats", notice, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderWithOnlyAHiddenFile_HasNeitherSentence()
    {
        var skipped = new SkippedFiles();
        skipped.CountHidden();

        string notice = NoSongsNotice.ForStartPage(DefaultInput(), skipped);

        Assert.DoesNotContain("Not read", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("Other formats", notice, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileOfAnotherType_StillNamesOtherFormats() =>
        Assert.Contains("Other formats", NoSongsNotice.ForStartPage(DefaultInput(), Skipped(".ptb")), StringComparison.Ordinal);

    [Fact]
    public void NoFileTypeTicked_AsksForOne()
    {
        var input = new InputSettings { FileTypes = [] };

        Assert.Equal("Choose at least one file type under File types.", NoSongsNotice.ForStartPage(input, Skipped(".gp")));
    }

    [Fact]
    public async Task ARunOverXmlFiles_SaysWhatWasNotReadOnce()
    {
        File.WriteAllText(Path.Combine(input, "one.xml"), "<score-partwise />");
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);

        Assert.Single(result.Notices, notice => notice.Contains("Not read", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notices, notice => notice.Contains("Other formats", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryNameOfATickBox_StandsOnTheSettingsPage()
    {
        string page = AppSource.File("SettingsPage.xaml");

        Assert.All(SkippedFiles.BoxNames.Values, name => Assert.Contains($"<CheckBox Content=\"{name}", page, StringComparison.Ordinal));
        Assert.Contains("NoSongsNotice.ForStartPage(input, notRead)", AppSource.File("ViewModels", "MainViewModel.FrontPage.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FileTypesNarrowedToMidi_NameOnlyMidi()
    {
        string notice = await NoticeFor(settings => settings.Input.FileTypes = [InputFileTypes.Midi, InputFileTypes.MidiLong]);

        Assert.Equal(Start + "MIDI files (.mid, .midi, .rmi, .kar).", notice);
    }

    [Fact]
    public async Task PlainXmlTicked_IsNamed()
    {
        string notice = await NoticeFor(settings => settings.Input.FileTypes = [InputFileTypes.MusicXmlPlain]);

        Assert.Equal(Start + "MusicXML files (.xml).", notice);
    }
}
