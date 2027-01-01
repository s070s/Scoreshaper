using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A MusicXML file that stops before its last closing tag opens with a warning.</summary>
[Collection(AlphaTabCollection.Name)]
public class MusicXmlEndsEarlyTests
{
    private const string Warning =
        "This MusicXML file ends early: the end of the song and whole instruments may be missing. Download or export it again.";

    private const string Attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>"
        + "<clef><sign>G</sign><line>2</line></clef></attributes>";

    private const string Note = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note>";

    private static readonly string Whole = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<score-partwise version=\"4.0\">\n<part-list>"
        + "<score-part id=\"P1\"><part-name>Guitar</part-name></score-part>"
        + "<score-part id=\"P2\"><part-name>Second</part-name></score-part></part-list>\n"
        + $"<part id=\"P1\"><measure number=\"1\">{Attributes}{Note}</measure>\n<measure number=\"2\">{Note}</measure></part>\n"
        + $"<part id=\"P2\"><measure number=\"1\">{Attributes}{Note}</measure>\n<measure number=\"2\">{Note}</measure></part>\n"
        + "</score-partwise>";

    private static string CutBetweenTags => Whole[..(Whole.IndexOf("</measure>", StringComparison.Ordinal) + "</measure>".Length)];

    private static EditorSongResult Open(byte[] bytes)
    {
        using var folder = new TempFolder("musicxml-end");
        string path = Path.Combine(folder.Path, "Song.musicxml");
        File.WriteAllBytes(path, bytes);
        return EditorSongs.Open(path, "", "");
    }

    [Fact]
    public void ACutFile_SaysSoInTheEditor() => Assert.Contains(Warning, Open(Encoding.UTF8.GetBytes(CutBetweenTags)).Song!.Warnings);

    [Fact]
    public async Task ACutFile_SaysSoInARun()
    {
        using var temp = new TempFolder("musicxml-run");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllText(Path.Combine(input, "Song.musicxml"), CutBetweenTags);
        var settings = new WizardSettings();
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);

        Assert.Contains(Warning, result.Files.Single().Warnings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r\n\r\n  ")]
    [InlineData("\n<!-- made by hand -->\n")]
    public void AWholeFile_GivesNoWarning(string after) =>
        Assert.DoesNotContain(Warning, Open(Encoding.UTF8.GetBytes(Whole + after)).Song!.Warnings);

    [Fact]
    public void AWholeUtf16File_GivesNoWarning()
    {
        string text = Whole.Replace("UTF-8", "UTF-16", StringComparison.Ordinal);
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)];

        Assert.DoesNotContain(Warning, Open(bytes).Song!.Warnings);
    }

    [Fact]
    public void AFileCutInsideATag_StillDoesNotOpen()
    {
        var result = Open(Encoding.UTF8.GetBytes(Whole[..(Whole.IndexOf("<part id=\"P2\"", StringComparison.Ordinal) + 4)]));

        Assert.Null(result.Song);
        Assert.Contains("This file ends too early", result.Message, StringComparison.Ordinal);
    }
}
