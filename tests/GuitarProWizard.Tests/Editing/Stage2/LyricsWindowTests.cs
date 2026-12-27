using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Lyrics window: it opens at the cursor's bar with the lyrics the track has from there, accepts any pasted text, writes it in one undo step that restores the whole verse, clears the verse with one button, and warns of left-over syllables.</summary>
[Collection(AlphaTabCollection.Name)]
public class LyricsWindowTests
{
    // Bar 1: four notes, bar 2: a note, a rest, a note, a rest, bar 3: two notes.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 1.6 2.6 3.6 4.6 | 5.6 r 6.6 r | 7.6 8.6 |";

    // The From bar box as a person types in it: empty, a bar the song does not have, then two real bars.
    private static readonly string[] TypedBars = ["", "9", "3", "2"];

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Notes), "", SongPlace.New, [], []));

    private static string Lyrics(Score score) => string.Join(";", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Where(beat => beat.Lyrics is { Count: > 0 }).Select(beat => $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}={string.Join("|", beat.Lyrics!)}"));

    private static ToolValues Values(EditorScreen screen, EditorTool tool) => new(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));

    [Fact]
    public void TheWindow_OpensAtTheCursorsBar_WithTheLyricsFromThere_AndEveryFieldDefaultIsGood()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d e f g h").Apply(screen.Score).Success);
        screen.Cursor.GoToBar(1);

        var values = Values(screen, tool);

        Assert.Equal("2", values.Text("bar"));
        Assert.Equal("e f\r\ng h", values.Text("text1"));
        Assert.Equal("", values.Text("text2"));
    }

    [Fact]
    public void OK_WritesAPastedTextWithLineBreaks_AsOneUndoStepThatRestoresTheWholeVerse()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d e f g h").Apply(screen.Score).Success);
        string before = Lyrics(screen.Score);

        var result = tool.Run(screen, Values(screen, tool).With("text1", "x y\r\nz-w\n\nv"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1=x;1.2=y;1.3=z-;1.4=w;2.1=v", Lyrics(screen.Score));
        Assert.Equal("Undo Change lyrics", screen.History.UndoText);
        screen.History.Undo();
        Assert.Equal(before, Lyrics(screen.Score));
    }

    [Fact]
    public void AnEmptiedVerse_IsTakenOffFromTheChosenBar_InOneUndoStep()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d e f g h").Apply(screen.Score).Success);

        var result = tool.Run(screen, Values(screen, tool).With("bar", "2").With("text1", ""));

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1=a;1.2=b;1.3=c;1.4=d", Lyrics(screen.Score));
        Assert.Equal("Undo Clear lyrics", screen.History.UndoText);
        screen.History.Undo();
        Assert.Equal("1.1=a;1.2=b;1.3=c;1.4=d;2.1=e;2.3=f;3.1=g;3.2=h", Lyrics(screen.Score));
    }

    [Fact]
    public void ThePreview_SaysWhereTheSyllablesGo_AndHowManyAreLeftOver()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        var values = Values(screen, tool);
        Assert.True(new SetLyricsCommand(0, 0, 0, "a").Apply(screen.Score).Success);
        var withLyrics = Values(screen, tool);

        Assert.Equal("Writes 3 syllables of verse 1 in bar 1.", tool.Preview!(screen, values.With("text1", "a b c")));
        Assert.Equal("Writes 2 syllables of verse 1 in bar 3. 1 syllable is left over: no note is left for it.", tool.Preview!(screen, values.With("bar", "3").With("text1", "a b c")));
        Assert.Equal("Writes 1 syllable of verse 1 in bar 3.", tool.Preview!(screen, values.With("bar", "3").With("text1", "a")));
        Assert.Equal("No verse is changed.", tool.Preview!(screen, withLyrics));
        Assert.Equal("Takes verse 1 off from bar 1 to the end of the song.", tool.Preview!(screen, withLyrics.With("text1", "")));
        Assert.Equal("There is no bar 9.", tool.Preview!(screen, values.With("bar", "9")));
    }

    /// <summary>What the window does after a setting changed: the boxes that follow it get their new text.</summary>
    private static ToolValues Followed(ToolRequest request, ToolValues values) =>
        (request.Following?.Invoke(values) ?? []).Aggregate(values, (now, box) => now.With(box.Key, box.Text));

    /// <summary>Runs the Lyrics window as a person does: <paramref name="typing"/> changes the settings the window opened with.</summary>
    private static EditResult RunWindow(EditorScreen screen, Func<ToolRequest, ToolValues> typing)
    {
        using var folder = new TempFolder("lyricswindow");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), typing);
        return runner.Run(EditorTools.Registry.ForAction(EditorAction.Lyrics)!, screen);
    }

    [Fact]
    public void ANewFromBar_LeavesTheUntouchedVerseAsItWas_WhenOnlyAnotherVerseIsTyped()
    {
        using var screen = Open();
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d e f g h").Apply(screen.Score).Success);
        string before = Lyrics(screen.Score);

        var result = RunWindow(screen, request => Followed(request, request.Values.With("bar", "3")).With("text2", "x y"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1=a;1.2=b;1.3=c;1.4=d;2.1=e;2.3=f;3.1=g|x;3.2=h|y", Lyrics(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Lyrics(screen.Score));
    }

    [Fact]
    public void ANewFromBar_ShowsTheWordsFromThere_ExceptInABoxThatWasTypedIn()
    {
        using var screen = Open();
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d e f g h").Apply(screen.Score).Success);
        Assert.True(new SetLyricsCommand(0, 1, 0, "i j k l m n o p").Apply(screen.Score).Success);
        var shown = new List<(string First, string Second)>();

        RunWindow(screen, request =>
        {
            // The number box passes through an empty text and a bar the song does not have while a person types.
            var values = Followed(request, request.Values.With("text2", "typed"));
            foreach (string bar in TypedBars)
            {
                values = Followed(request, values.With("bar", bar));
                shown.Add((values.Text("text1"), values.Text("text2")));
            }

            return request.Values;
        });

        Assert.Equal(("a b c d\r\ne f\r\ng h", "typed"), shown[0]);
        Assert.Equal(("a b c d\r\ne f\r\ng h", "typed"), shown[1]);
        Assert.Equal(("g h", "typed"), shown[2]);
        Assert.Equal(("e f\r\ng h", "typed"), shown[3]);
    }

    [Fact]
    public void LeftOverSyllables_AreNamedInTheResult_AndTheTextWithAControlCharacterFailsTheFieldCheck()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;

        var result = tool.Run(screen, Values(screen, tool).With("bar", "3").With("text1", "a b c"));

        Assert.True(result.Success);
        Assert.Equal("1 syllable has no note left to go on, so it was left out: \"c\".", result.Message);
        Assert.NotEqual("", tool.Fields.First(field => field.Key == "text1").Problem("a\u0001"));
    }

    [Theory]
    [InlineData("a - - b", "Writes 2 syllables of verse 1 in bar 1.")]
    [InlineData("a - - - -", "Writes 1 syllable of verse 1 in bar 1.")]
    [InlineData("- -", "These words change nothing.")]
    public void TheSentence_CountsSyllables_NotSkips(string typed, string sentence)
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;

        Assert.Equal(sentence, tool.Preview!(screen, Values(screen, tool).With("text1", typed)));
    }

    [Fact]
    public void ASkipWithNoNoteLeft_IsNotLeftOver_AndSkipsOverOldWordsTakeThemOff()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Lyrics)!;
        var values = Values(screen, tool).With("bar", "3").With("text1", "a b -");

        Assert.Equal("Writes 2 syllables of verse 1 in bar 3.", tool.Preview!(screen, values));
        Assert.Equal("", new SetLyricsCommand(0, 0, 2, "a b -").Apply(screen.Score).Message);
        Assert.Equal("Takes verse 1 off from bar 3 to the end of the song.", tool.Preview!(screen, Values(screen, tool).With("bar", "3").With("text1", "- -")));
    }
}
