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
        Assert.True(tool.Run(screen, Values(screen, tool).With("text", "a b c")).Success);
        Assert.True(tool.Run(screen, Values(screen, tool).With("verse", "Verse 2").With("text", "x y z")).Success);

        Assert.True(tool.Run(screen, Values(screen, tool).With("clear", "true")).Success);

        Assert.Equal("1.1:2=x;1.2:2=y;1.3:2=z", Syllables(screen.Score));
        Assert.Equal("1.1:2=x;1.2:2=y;1.3:2=z", Syllables(TestSongs.RoundTrip(screen.Score))); // a beat with only verse 2 keeps its empty first line
        screen.History.Undo();
        Assert.Equal("1.1:1=a;1.1:2=x;1.2:1=b;1.2:2=y;1.3:1=c;1.3:2=z", Syllables(screen.Score));
    }

    [Fact]
    public void TheWindow_ListsVerse1ToVerse5_StartsOnVerse1_AndThePreviewNamesTheVerse()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        var verse = tool.Fields.First(field => field.Key == "verse");

        Assert.Equal(["Verse 1", "Verse 2", "Verse 3", "Verse 4", "Verse 5"], verse.Choices);
        Assert.Equal("Verse 1", Values(screen, tool).Text("verse"));
        Assert.Equal("Writes 2 syllables of verse 4 from bar 2 to bar 2.", tool.Preview!(screen, Values(screen, tool).With("verse", "Verse 4").With("bar", "2").With("text", "a b")));
        Assert.Equal("Takes verse 5 off from bar 1 to the end of the song.", tool.Preview!(screen, Values(screen, tool).With("verse", "Verse 5").With("clear", "true")));
    }
}
