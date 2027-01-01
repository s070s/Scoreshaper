using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Lyrics window shows beside each line of a verse the bar its first syllable goes to.</summary>
[Collection(AlphaTabCollection.Name)]
public class LyricsLineLabelsTests
{
    // Bars 1, 2, 5 and 6 have four notes; bars 3 and 4 rest.
    private const string Song = "\\title \"T\" . \\track \"G\" :4 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | r.1 | r.1 | :4 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 |";
    private const string FourLines = "a b c d\ne f g h\ni j k l\nm n o p";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));

    [Theory]
    [InlineData(0, FourLines, "bar 1|bar 2|bar 5|bar 6")]
    [InlineData(1, FourLines, "bar 2|bar 5|bar 6|")]
    [InlineData(5, "a b c d\nleft over", "bar 6|")]
    public void EachLineGetsTheBarOfItsFirstSyllable(int fromBar, string text, string expected)
    {
        using var screen = Open();

        var labels = LyricsTool.LineLabels(screen.Score.Tracks[0].Staves[0], fromBar, 0, text);

        Assert.Equal(expected, string.Join("|", labels));
    }

    [Fact]
    public void TheWindow_GetsTheLabelsAfterEveryChange()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));
        var follow = tool.Following!(screen);
        string verse = tool.Fields.First(field => field.HasLineLabels).Key;

        var boxes = follow(values.With(verse, "a b c d\ne"));

        Assert.Equal("bar 1\nbar 2", boxes.Single(box => box.Key == ToolField.LineLabelsKey(verse)).Text);
    }

    [Fact]
    public void TheDialog_DrawsTheLabelsBesideTheBox() =>
        Assert.Contains("writeLabels(text);", AppSource.File("ToolDialog.xaml.cs"), StringComparison.Ordinal);
}
