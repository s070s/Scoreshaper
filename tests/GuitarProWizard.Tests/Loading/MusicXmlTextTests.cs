using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>MusicXML files that are not in UTF-8, or write letters as numeric codes.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlTextTests
{
    private static string Song(string encodingName, string title) =>
        $"<?xml version=\"1.0\" encoding=\"{encodingName}\"?><score-partwise version=\"4.0\"><work><work-title>{title}</work-title></work>"
        + "<part-list><score-part id=\"P1\"><part-name>Music</part-name></score-part></part-list><part id=\"P1\"><measure number=\"1\">"
        + "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>"
        + "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note></measure></part></score-partwise>";

    private static Encoding EncodingOf(string name) => CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.GetEncoding(name);

    /// <summary>The song as a compressed .mxl file.</summary>
    private static byte[] Compressed(byte[] song)
    {
        const string Container = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><container><rootfiles><rootfile full-path=\"song.xml\"/></rootfiles></container>";
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var list = zip.CreateEntry("META-INF/container.xml").Open())
            {
                list.Write(Encoding.UTF8.GetBytes(Container));
            }

            using var entry = zip.CreateEntry("song.xml").Open();
            entry.Write(song);
        }

        return output.ToArray();
    }

    [Theory]
    [InlineData("ISO-8859-1", "Caf\u00E9", "Caf\u00E9", false)]
    [InlineData("ISO-8859-1", "Caf\u00E9", "Caf\u00E9", true)]
    [InlineData("windows-1253", "\u039A\u03B1\u03C6\u03AD", "\u039A\u03B1\u03C6\u03AD", false)]
    [InlineData("windows-1253", "\u039A\u03B1\u03C6\u03AD", "\u039A\u03B1\u03C6\u03AD", true)]
    [InlineData("UTF-8", "Caf&#xE9;", "Caf\u00E9", false)]
    [InlineData("UTF-8", "Caf&#xE9;", "Caf\u00E9", true)]
    [InlineData("UTF-8", "Smile &#x1F600;", "Smile \U0001F600", false)]
    [InlineData("UTF-8", "Salt &#x26; pepper", "Salt & pepper", false)]
    [InlineData("UTF-8", "1 &#x3C; 2", "1 < 2", false)]
    [InlineData("UTF-8", "A&#0;B", "AB", false)]
    public void TheTitle_HasItsLetters(string encodingName, string written, string title, bool isCompressed)
    {
        byte[] bytes = EncodingOf(encodingName).GetBytes(Song(encodingName, written));

        var score = ScoreReader.Load(isCompressed ? Compressed(bytes) : bytes);

        // alphaTab writes the spaces of a MusicXML text as unbreakable ones.
        Assert.Equal(title, score.Title.Replace('\u00A0', ' '));
    }

    [Fact]
    public void AUtf16FileWithItsByteMark_OpensAsBefore()
    {
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Song("UTF-16", "Caf\u00E9"))];

        Assert.Equal("Caf\u00E9", ScoreReader.Load(bytes).Title);
        Assert.Same(bytes, MusicXmlTextFixer.Fix(bytes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFileThatNeedsNothing_GoesThroughAsItIs(bool isCompressed)
    {
        byte[] song = Encoding.UTF8.GetBytes(Song("UTF-8", "Caf\u00E9"));
        byte[] bytes = isCompressed ? Compressed(song) : song;

        Assert.Same(bytes, MusicXmlTextFixer.Fix(bytes));
    }
}
