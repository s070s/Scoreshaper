using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Several verses on one track: Verse 1 to Verse 5 in the Lyrics window, each with its own From bar, all kept by a save with every syllable on its beat, and clearing one verse leaves the others.</summary>
[Collection(AlphaTabCollection.Name)]
public class LyricsVersesTests
{
    // Bar 1: four notes, bar 2: a note, a rest, a note, a rest, bar 3: two notes.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 1.6 2.6 3.6 4.6 | 5.6 r 6.6 r | 7.6 8.6 |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Notes), "", SongPlace.New, [], []));

    /// <summary>Every verse line on every beat, as "bar.beat:verse=syllable", in song order.</summary>
    private static string Syllables(Score score) => string.Join(";", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .SelectMany(beat => (beat.Lyrics ?? []).Select((line, verse) => (beat, verse, line)).Where(entry => entry.line.Length > 0)
            .Select(entry => $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}:{entry.verse + 1}={entry.line}")));

    private static ToolValues Values(EditorScreen screen, EditorTool tool) => new(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));

    [Fact]
    public void TwoVerses_WithTheirOwnFromBars_KeepEverySyllableAndItsBeat_ThroughASaveAndReopen()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        Assert.True(new SetLyricsCommand(0, 0, 0, "é-té à Noël ça-va über").Apply(score).Success);
        Assert.True(new SetLyricsCommand(0, 1, 1, "un _ deux - trois").Apply(score).Success);
        string expected = "1.1:1=é-;1.2:1=té;1.3:1=à;1.4:1=Noël;2.1:1=ça-;2.1:2=un;2.3:1=va;2.3:2=_;3.1:1=über;3.1:2=deux";

        Assert.Equal(expected, Syllables(score));
        Assert.Equal(expected, Syllables(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void AllFiveVerses_AreKept_AndAVerseOnlyReplacesItsOwnLine()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        for (int verse = 0; verse < LyricsText.MostVerses; verse++)
        {
            Assert.True(new SetLyricsCommand(0, verse, 0, $"v{verse + 1}").Apply(score).Success);
        }

        Assert.True(new SetLyricsCommand(0, 2, 0, "new").Apply(score).Success);

        string firstBeat = "1.1:1=v1;1.1:2=v2;1.1:3=new;1.1:4=v4;1.1:5=v5";
        Assert.Equal(firstBeat, Syllables(score));
        Assert.Equal(firstBeat, Syllables(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ClearingOneVerse_LeavesTheOtherVerse_AndOneUndoStepBringsItBack()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(tool.Run(screen, Values(screen, tool).With("text1", "a b c")).Success);
        Assert.True(tool.Run(screen, Values(screen, tool).With("text2", "x y z")).Success);

        Assert.True(tool.Run(screen, Values(screen, tool).With("text1", "")).Success);

        Assert.Equal("1.1:2=x;1.2:2=y;1.3:2=z", Syllables(screen.Score));
        Assert.Equal("1.1:2=x;1.2:2=y;1.3:2=z", Syllables(TestSongs.RoundTrip(screen.Score))); // a beat with only verse 2 keeps its empty first line
        screen.History.Undo();
        Assert.Equal("1.1:1=a;1.1:2=x;1.2:1=b;1.2:2=y;1.3:1=c;1.3:2=z", Syllables(screen.Score));
    }

    [Fact]
    public void TheWindow_HasOneBoxForEachVerse_AndThePreviewNamesTheVerse()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;

        Assert.Equal(["From bar", "Verse 1", "Verse 2", "Verse 3", "Verse 4", "Verse 5"], tool.Fields.Select(field => field.Label));
        Assert.Equal("Writes 2 syllables of verse 4 in bar 2.", tool.Preview!(screen, Values(screen, tool).With("bar", "2").With("text4", "a b")));
        Assert.True(new SetLyricsCommand(0, 4, 0, "q").Apply(screen.Score).Success);
        Assert.Equal("Takes verse 5 off from bar 1 to the end of the song.", tool.Preview!(screen, Values(screen, tool).With("text5", "")));
    }

    [Fact]
    public void EachVerseOpensWithItsOwnLyrics_AndOKWithoutChangesLeavesTheSongAsItWas()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d").Apply(screen.Score).Success);
        Assert.True(new SetLyricsCommand(0, 1, 0, "x y z").Apply(screen.Score).Success);
        string before = Syllables(screen.Score);
        byte[] bytesBefore = TestSongs.ToGuitarProBytes(screen.Score);
        var values = Values(screen, tool);

        Assert.Equal("a b c d", values.Text("text1"));
        Assert.Equal("x y z", values.Text("text2"));
        Assert.Equal("", values.Text("text3"));
        var result = tool.Run(screen, values);

        Assert.True(result.Success);
        Assert.Equal(before, Syllables(screen.Score));
        Assert.Equal(bytesBefore, TestSongs.ToGuitarProBytes(screen.Score));
        Assert.Equal("No verse was changed.", result.Message);
    }

    [Fact]
    public void ChangingVerse2Only_LeavesVerse1_AndTwoChangedVersesUndoTogether()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d").Apply(screen.Score).Success);
        Assert.True(new SetLyricsCommand(0, 1, 0, "x y z").Apply(screen.Score).Success);
        string before = Syllables(screen.Score);

        Assert.True(tool.Run(screen, Values(screen, tool).With("text2", "x Y z")).Success);
        Assert.Equal("1.1:1=a;1.1:2=x;1.2:1=b;1.2:2=Y;1.3:1=c;1.3:2=z;1.4:1=d", Syllables(screen.Score));

        Assert.True(tool.Run(screen, Values(screen, tool).With("text1", "p q r s").With("text3", "n")).Success);
        Assert.Equal("1.1:1=p;1.1:2=x;1.1:3=n;1.2:1=q;1.2:2=Y;1.3:1=r;1.3:2=z;1.4:1=s", Syllables(screen.Score));
        screen.History.Undo();
        Assert.Equal("1.1:1=a;1.1:2=x;1.2:1=b;1.2:2=Y;1.3:1=c;1.3:2=z;1.4:1=d", Syllables(screen.Score));
        screen.History.Undo();
        Assert.Equal(before, Syllables(screen.Score));
    }

    // Bar 2 has only rests, so no word can stand there.
    private const string NoNotesInBarTwo = "\\title \"T\" . \\track \"G\" :4 1.6 2.6 3.6 4.6 | r r r r |";

    private const string NoWhere = "This track has no notes from bar 2 on, so the words have nowhere to go. Choose an earlier bar or another track.";

    private const string ChangeNothing = "These words change nothing.";

    [Theory]
    [InlineData("la la", NoWhere)]
    [InlineData("- -", ChangeNothing)]
    public void WordsThatChangeNothing_AreRefusedInThePreviewAndOnOk_WithNoUndoStep_AndRedoIsKept(string typed, string sentence)
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(NoNotesInBarTwo), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(tool.Run(screen, Values(screen, tool).With("text1", "a b")).Success);
        screen.History.Undo();
        var values = Values(screen, tool).With("bar", "2").With("text1", typed);

        Assert.Equal(sentence, tool.Preview!(screen, values));
        var result = tool.Run(screen, values);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal((0, 1), (screen.History.UndoSteps, screen.History.RedoSteps));
    }

    [Fact]
    public void WordsTypedWhereNoNoteIs_LeaveTheOldWordsBeforeThatBar()
    {
        var score = TestSongs.FromAlphaTex(NoNotesInBarTwo);
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b").Apply(score).Success);

        var result = new SetLyricsCommand(0, 0, 1, "x").Apply(score);

        Assert.Equal(NoWhere, result.Message);
        Assert.Equal("1.1:1=a;1.2:1=b", Syllables(score));
    }

    [Fact]
    public void AVerseThatChangesNothing_IsLeftOut_AndTheOtherVerseIsWrittenInOneUndoStep()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(new SetLyricsCommand(0, 1, 0, "x y").Apply(screen.Score).Success);

        var result = tool.Run(screen, Values(screen, tool).With("text1", "a").With("text2", "x y -"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1:1=a;1.1:2=x;1.2:2=y", Syllables(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void WordsAllInPlaceAndOneTooMany_AreRefused_AndTheLeftOverWordIsNamed()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(new SetLyricsCommand(0, 1, 2, "x y").Apply(screen.Score).Success);
        var values = Values(screen, tool).With("bar", "3").With("text2", "x y zz");
        string sentence = ChangeNothing + " 1 syllable has no note left to go on, so it was left out: \"zz\".";

        Assert.Equal(sentence, tool.Preview!(screen, values));
        Assert.Equal(sentence, tool.Run(screen, values).Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
