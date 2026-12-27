using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The sentences of the Compare window: paragraphs only, with the track names as the songs have them.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class CompareSentencesTests
{
    [Fact]
    public void ATrackNameWithALineSign_StaysAsItIs_InAParagraph()
    {
        var first = TestSongs.FromAlphaTex("\\title \"A\" . \\track \"Guitar | left\" :4 3.6 r r r |");
        var second = TestSongs.FromAlphaTex("\\title \"B\" . \\track \"Bass\" :4 3.6 r r r |");

        var blocks = SongCompare.Sentences(SongCompare.Find(first, second), "a.gp", "b.gp");

        Assert.All(blocks, block => Assert.Equal(HelpBlockKind.Paragraph, block.Kind));
        Assert.Contains("Only in the first song (not compared): Guitar | left.", blocks.Select(block => block.Text));
        Assert.Equal("First song: a.gp", blocks[0].Text);
    }
}
