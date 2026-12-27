using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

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
