using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A screen reader says what begins at a bar: section, time signature, tempo, repeat signs and endings (SS-QB6-C09-B04).</summary>
[Collection(AlphaTabCollection.Name)]
public class SpokenBarTests
{
    private const string FourQuarters = "\\title \"T\" . \\track \"G\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";

    private static Score SongOf(string text) => TestSongs.FromAlphaTex(text);

    private static string Spoken(Score score, int bar, int beat) => SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, bar, beat));

    private static void AddTempo(Score score, int bar, double place, double tempo) =>
        score.MasterBars[bar].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = place });

    /// <summary>The parts of the sentence before the string: bar, what begins there, beat.</summary>
    private static string Words(Score score, int bar, int beat) =>
        string.Join("|", Spoken(score, bar, beat).Split(", ").TakeWhile(part => !part.StartsWith("string", StringComparison.Ordinal)));

    [Fact]
    public void APlainBar_SaysNothingMore()
    {
        Assert.Equal("Bar 2|beat 1", Words(SongOf(FourQuarters), 1, 0));
    }

    [Theory]
    [InlineData("\\section \"Chorus\"", "Bar 2|Chorus|beat 1")]
    [InlineData("\\ts 2 4", "Bar 2|2/4|beat 1")]
    [InlineData("\\section \"Chorus\" \\ts 2 4", "Bar 2|Chorus|2/4|beat 1")]
    [InlineData("\\tempo 90", "Bar 2|tempo 90|beat 1")]
    [InlineData("\\ro", "Bar 2|repeat start|beat 1")]
    [InlineData("\\ae 1", "Bar 2|ending 1|beat 1")]
    public void TheFirstBeat_SaysWhatBeginsInTheBar(string mark, string words)
    {
        var score = SongOf($"\\title \"T\" . \\track \"G\" :4 0.6 0.6 0.6 0.6 | {mark} 0.6 0.6 |");

        Assert.Equal(words, Words(score, 1, 0));
    }

    [Fact]
    public void ARepeatEnd_IsSaidOnTheLastBeatOfItsBar()
    {
        var score = SongOf(FourQuarters);
        score.MasterBars[1].RepeatCount = 2;

        Assert.Equal("Bar 2|beat 1", Words(score, 1, 0));
        Assert.Equal("Bar 2|repeat end|beat 4", Words(score, 1, 3));
    }

    [Fact]
    public void ATempoMarkInsideTheBar_IsSaidAtItsPlace_AndOneThatKeepsTheTempoNot()
    {
        var score = SongOf(FourQuarters);
        AddTempo(score, 1, 0.5, 30);
        AddTempo(score, 2, 0, 30);

        Assert.Equal("Bar 2|beat 1", Words(score, 1, 0));
        Assert.Equal("Bar 2|tempo 30|beat 3", Words(score, 1, 2));
        Assert.Equal("Bar 2|beat 4", Words(score, 1, 3));
        Assert.Equal("Bar 3|beat 1", Words(score, 2, 0));
    }

    [Fact]
    public void ATempoMarkThatNoBeatStartsAfter_IsSaidOnTheNoteThatSoundsThen()
    {
        var score = SongOf("\\title \"T\" . \\track \"G\" :1 0.6 |");
        AddTempo(score, 0, 0.5, 30);

        Assert.Equal("Bar 1|tempo changes to 30 during this beat|beat 1", Words(score, 0, 0));
    }

    [Fact]
    public void AfterUpOrDown_TheSectionIsNotSaidAgain()
    {
        var score = SongOf("\\title \"T\" . \\track \"G\" \\section \"Intro\" :4 0.6 0.6 0.6 0.6 |");
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, 0);
        Assert.Contains("Intro", SpokenCursor.Sentence(score, cursor));
        var earlier = SpokenPlace.Of(cursor);

        cursor.StringUp();

        Assert.DoesNotContain("Intro", SpokenCursor.Sentence(score, cursor, earlier));
    }

    [Fact]
    public void GoTo_AndTheNextSection_SayTheSectionTheyFound()
    {
        var score = SongOf("\\title \"T\" . \\track \"G\" :4 0.6 0.6 0.6 0.6 | \\section \"Verse\" 0.6 0.6 0.6 0.6 | \\section \"Chorus\" 0.6 0.6 0.6 0.6 |");
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);

        Assert.True(EditorGoTo.Run(screen, "Verse").Success);
        Assert.StartsWith("Bar 2, Verse, beat 1", toolbar.Status().Spoken);
        Assert.True(EditorGoTo.Step(screen, 1).Success);
        Assert.StartsWith("Bar 3, Chorus, beat 1", toolbar.Status().Spoken);
    }
    // ----- SS-QB10-C09-C04: keys and jump signs -----

    [Fact]
    public void ANewKey_IsSaidAtItsBar_AlsoFromMajorToItsMinor()
    {
        var score = SongOf("\\title \"T\" . \\track \"G\" :4 0.6 0.6 0.6 0.6 | \\ks D 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |");
        score.MasterBars[2].KeySignature = score.MasterBars[1].KeySignature;
        score.MasterBars[2].KeySignatureType = KeySignatureType.Minor;

        Assert.Equal("Bar 2|key D Major|beat 1", Words(score, 1, 0));
        Assert.Equal("Bar 3|key B Minor|beat 1", Words(score, 2, 0));
    }

    [Fact]
    public void ASignOfAJump_IsSaidWithTheFirstBeat_BeforeTheTimeSignatureAndTheTempo()
    {
        var score = SongOf("\\title \"T\" . \\track \"G\" :4 0.6 0.6 0.6 0.6 | \\section \"Solo\" \\ts 2 4 \\ks D \\tempo 90 \\ro 0.6 0.6 |");
        score.MasterBars[1].AddDirection(Direction.TargetSegno);

        Assert.Equal("Bar 2|Solo|Segno|2/4|key D Major|tempo 90|repeat start|beat 1", Words(score, 1, 0));
        Assert.Equal("Bar 2|beat 2", Words(score, 1, 1));
    }

    [Fact]
    public void AJump_IsSaidOnTheLastBeatOfItsBar_WithTheRepeatEnd()
    {
        var score = SongOf(FourQuarters);
        score.MasterBars[1].RepeatCount = 2;
        score.MasterBars[1].AddDirection(Direction.JumpDalSegnoAlCoda);

        Assert.Equal("Bar 2|beat 1", Words(score, 1, 0));
        Assert.Equal("Bar 2|repeat end|D.S. al Coda|beat 4", Words(score, 1, 3));
    }

    [Fact]
    public void AfterUpOrDown_TheKeyAndTheSignsAreNotSaidAgain()
    {
        var score = SongOf("\\title \"T\" . \\track \"G\" :4 0.6 0.6 0.6 0.6 | \\ks D :1 0.6 |");
        score.MasterBars[1].AddDirection(Direction.TargetSegno);
        score.MasterBars[1].AddDirection(Direction.JumpDaCapo);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 1, 0);
        Assert.Contains("Segno", SpokenCursor.Sentence(score, cursor));
        var earlier = SpokenPlace.Of(cursor);

        cursor.StringUp();

        string said = SpokenCursor.Sentence(score, cursor, earlier);
        Assert.DoesNotContain("Segno", said);
        Assert.DoesNotContain("key", said);
        Assert.DoesNotContain("D.C.", said);
    }
}
