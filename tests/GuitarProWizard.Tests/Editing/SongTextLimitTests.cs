using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A text that came with the song and is too long may stay or get shorter; a new text is checked as ever (R10-L14-004).</summary>
[Collection(AlphaTabCollection.Name)]
public class SongTextLimitTests
{
    private const string LongLetter = "A | Build";
    private static readonly string LongText = new('x', 112);

    private static Score Song() => TestSongs.FromAlphaTex("\\title \"T\" . :1 1.6 | 1.6 |");

    private static Score SongWithLongLetter()
    {
        var score = Song();
        score.MasterBars[0].Section = new Section { Marker = LongLetter, Text = "" };
        return score;
    }

    private static Score SongWithText(string text)
    {
        var score = Song();
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text = text;
        return score;
    }

    private static SetBeatTextCommand SetText(string text) => new(new BeatPosition(0, 0, 0, 0, 0), text);

    [Fact]
    public void ALongLetter_Stays_WhenASignIsAdded()
    {
        EditTestHelper.AssertUndoRestoresBytes(SongWithLongLetter(), new SetSectionCommand(0, new SectionMarker(LongLetter, "", Segno: true)));
    }

    [Fact]
    public void ALongLetter_Stays_WhenTheMarkerIsMoved()
    {
        EditTestHelper.AssertUndoRestoresBytes(SongWithLongLetter(), new SetSectionCommand(1, new SectionMarker(LongLetter, ""), movedFrom: 0));
    }

    [Theory]
    [InlineData("ABCDE")]
    [InlineData(LongLetter + "!")]
    public void ALongerOrANewLongLetter_IsRefused(string letter)
    {
        var score = letter.Length > 5 ? SongWithLongLetter() : Song();

        var result = new SetSectionCommand(0, new SectionMarker(letter, "")).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("at most 4 characters", result.Message);
    }

    [Theory]
    [InlineData(112, true)]
    [InlineData(105, true)]
    [InlineData(113, false)]
    public void ALongText_CanBeCorrectedOrShortened_ButNotLengthened(int length, bool isDone)
    {
        var score = SongWithText(LongText);
        var command = SetText(new string('y', length));

        var result = command.Apply(score);

        Assert.Equal(isDone, result.Success);
    }

    [Fact]
    public void ANewTextOf101Characters_IsRefused()
    {
        Assert.False(SetText(new string('y', 101)).Apply(Song()).Success);
    }

    [Theory]
    [InlineData("abd\u0001", true)]
    [InlineData("abd", true)]
    [InlineData("abcd\u0001", false)]
    public void ATextWithAHiddenCharacter_CanBeCorrected(string text, bool isDone)
    {
        var score = SongWithText("abc\u0001");

        Assert.Equal(isDone, SetText(text).Apply(score).Success);
    }

    private static string WindowProblem(IReadOnlyList<ToolField> fields, string key, string opened, string typed, bool deletes = false)
    {
        var values = ToolValues.Defaults(fields).With(key, typed);
        if (deletes)
        {
            values = values.With("delete", ToolField.ToggleText(true));
        }

        return fields.Single(field => field.Key == key).ProblemOnOk(opened, values);
    }

    [Theory]
    [InlineData("letter", LongLetter)]
    [InlineData("name", "")]
    public void TheSectionWindow_DoesNotCheckTheTexts_WhenTheMarkerIsDeleted(string key, string opened)
    {
        string tooLong = new('z', 300);

        Assert.Equal("", WindowProblem(SectionTool.Fields, key, opened, tooLong, deletes: true));
        Assert.NotEqual("", WindowProblem(SectionTool.Fields, key, opened, tooLong));
    }

    [Fact]
    public void TheWindows_AcceptTheTextTheyOpenedWith_AndRefuseALongerOne()
    {
        Assert.Equal("", WindowProblem(SectionTool.Fields, "letter", LongLetter, LongLetter));
        Assert.NotEqual("", WindowProblem(SectionTool.Fields, "letter", "A", "ABCDE"));
        Assert.Equal("", WindowProblem(BeatTextTool.Fields, "text", LongText, LongText));
        Assert.NotEqual("", WindowProblem(BeatTextTool.Fields, "text", LongText, LongText + "x"));
    }

    [Fact]
    public void TheToolDialog_ChecksABoxAgainstTheTextItOpenedWith()
    {
        string dialog = AppSource.File("ToolDialog.xaml.cs");

        Assert.Contains("row.Field.ProblemOnOk(request.Values.Text(row.Field.Key), values)", AppSource.Method(dialog, "private bool ShowsFirstFault("));
    }
}
