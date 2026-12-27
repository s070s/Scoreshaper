using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>SS-QB15-C14-C01: the tuplet box of the roll judges a finished text and says why the grid cannot use it.</summary>
public class GridTupletTextTests
{
    [Theory]
    [InlineData("15:8")]
    [InlineData("4:6")]
    [InlineData("3:4")]
    [InlineData("7:8")]
    public void ARatioTheGridCannotUse_IsExplained(string text)
    {
        var parts = text.Split(':').Select(int.Parse).ToArray();

        Assert.NotEqual("", GridTuplet.Problem(text));
        Assert.Equal(CustomTuplet.Problem(parts[0], parts[1]), GridTuplet.Problem(text));
    }

    [Fact]
    public void ATextThatIsNoRatio_GetsTheSentenceOfTheRatioBox() => Assert.Equal(CustomTuplet.RatioSentence, GridTuplet.Problem("5/4"));

    [Theory]
    [InlineData("9:8")]
    [InlineData("none")]
    [InlineData(" 5 : 4 ")]
    public void ARatioTheGridTakes_HasNoSentence(string text) => Assert.Equal("", GridTuplet.Problem(text));

    [Fact]
    public void TheBox_HandsOverAFinishedTextOnly()
    {
        string view = AppSource.File("PianoRollView.xaml");
        string code = AppSource.File("PianoRollView.xaml.cs");

        Assert.Contains("Text=\"{Binding GridTupletText, UpdateSourceTrigger=Explicit}\"", view);
        Assert.Contains("PreviewKeyDown=\"OnGridTupletKey\"", view);
        Assert.Contains("binding.UpdateTarget();", AppSource.Method(code, "private void TakeGridTuplet("));
    }
}
