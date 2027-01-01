using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Section marks without a name stay through the bar tools, and a change that leaves the other tracks behind says so.</summary>
[Collection(AlphaTabCollection.Name)]
public class UnnamedMarksAndOtherTracksTests
{
    private const string Header = "\\title \"T\" . ";
    private const string FourBars = Header + "\\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";
    private const string TrackA = "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 ";
    private const string TrackB = "\\track \"B\" :4 1.5 1.5 1.5 1.5 | 2.5 2.5 2.5 2.5 ";
    private const string TwoTracks = Header + TrackA + "| " + TrackB + "|";
    private const string WithARestBar = Header + TrackA + "| r.1 | " + TrackB + "| r.1 |";
    private const string Ahead = "These tracks are now ahead of the others. Repeat selected fills the gap and brings them back.";
    private const string Behind = "These tracks are now behind the others.";
    private const string Stayed = "The other tracks did not move.";

    private static Score Marked(params (int Bar, string Name)[] marks)
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        foreach (var (bar, name) in marks)
        {
            score.MasterBars[bar].Section = new Section { Marker = "", Text = name };
        }

        return score;
    }

    private static string Marks(Score score) => string.Join(";", score.MasterBars.Where(bar => bar.Section is not null).Select(bar => $"{bar.Index}:{bar.Section!.Text}"));

    [Theory]
    [InlineData(false, "2:")]
    [InlineData(true, "2:;6:Verse ")]
    public void ANewTimeSignature_MovesAMarkWithoutAName_WithItsMusic_AndUndoGivesTheSameFile(bool hasNamedSection, string expected)
    {
        var score = hasNamedSection ? Marked((1, ""), (3, "Verse ")) : Marked((1, ""));
        string marksBefore = Marks(score);
        var before = EditTestHelper.SavedContent(score);
        var command = new TimeSignatureCommand(0, 2, 4);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Marks(score));
        command.Undo(score);
        Assert.Equal(marksBefore, Marks(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void JoinBars_OverAMarkWithoutAName_Works_SaysSo_AndUndoBringsItBack()
    {
        var score = Marked((1, ""));
        var before = EditTestHelper.SavedContent(score);
        var command = new JoinBarsCommand(0, 1);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("A section mark without a name was left out.", result.Message);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheSectionWindow_OffersTheNextLetter_OnAMarkWithoutAName()
    {
        var screen = new EditorScreen(new EditorSong(Marked((0, "")), "", SongPlace.New, [], []));

        Assert.Contains(SectionTool.StartWith(screen), pair => pair.Key == SectionTool.LetterKey && pair.Text == "A");
    }

    private static List<SelectedItem> Bar(int track, int bar, int beats = 4) =>
        [.. Enumerable.Range(0, beats).Select(beat => new SelectedItem(new BeatPosition(track, 0, bar, 0, beat), null))];

    private static string Said(string song, IEditCommand command)
    {
        var score = TestSongs.FromAlphaTex(song);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        return result.Message;
    }

    [Fact]
    public void DoubleTime_OnOneTrackOfTwo_SaysThatItIsAheadNow()
    {
        Assert.Contains(Ahead, Said(TwoTracks, new HalfDoubleCommand(Bar(0, 0), false)));
        Assert.DoesNotContain(Ahead, Said(TwoTracks, new HalfDoubleCommand([.. Bar(0, 0), .. Bar(1, 0)], false)));
        Assert.DoesNotContain(Ahead, Said(TwoTracks, new HalfDoubleCommand(Bar(0, 1), false)));
    }

    [Fact]
    public void HalfTime_SaysBehind_OnlyWhenLaterNotesMoved()
    {
        Assert.Contains(Behind, Said(WithARestBar, new HalfDoubleCommand(Bar(0, 0), true)));
        string restsTakeTheRoom = Header + "\\track \"A\" :4 1.6 2.6 r.2 | r.1 | " + TrackB + "|";
        Assert.DoesNotContain(Behind, Said(restsTakeTheRoom, new HalfDoubleCommand(Bar(0, 0, 2), true)));
    }

    [Fact]
    public void RepeatSelected_OnOneTrackOfTwo_SaysThatTheOthersStayed()
    {
        Assert.Contains(Stayed, Said(TwoTracks, new RepeatSelectedCommand(Bar(0, 0), 1)));
        Assert.DoesNotContain(Stayed, Said(TwoTracks, new RepeatSelectedCommand([.. Bar(0, 0), .. Bar(1, 0)], 1)));
        Assert.DoesNotContain(Stayed, Said(Header + TrackA + "|", new RepeatSelectedCommand(Bar(0, 0), 1)));
    }

    [Fact]
    public void RepeatSelected_OfWholeBars_MovesASilentTrackAlong_AndDoesNotSayThatItStayed()
    {
        var score = TestSongs.FromAlphaTex(Header + TrackA + "| \\track \"B\" r.1 | :4 2.5 2.5 2.5 2.5 |");
        // The way a file keeps a bar in which a track has nothing: one empty beat.
        var silentBar = score.Tracks[1].Staves[0].Bars[0];
        silentBar.Voices.Clear();
        var unused = new Voice();
        silentBar.AddVoice(unused);
        unused.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter });

        var result = new RepeatSelectedCommand(Bar(0, 0), 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, score.MasterBars.Count);
        Assert.DoesNotContain(Stayed, result.Message);
    }

    private const string Eighths = "\\track \"A\" :8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 | :4 5.6 6.6 7.6 8.6 ";
    private const string Pushed = "The later music of this track moved on; the other tracks did not.";

    [Fact]
    public void ALongerNoteThatPushes_SaysThatTheOtherTracksStayed()
    {
        var quarter = new SetLengthCommand([new BeatPosition(0, 0, 0, 0, 0)], Duration.Quarter);
        string twoTracks = Header + Eighths + "| " + TrackB + "|";

        Assert.Contains(Pushed, Said(twoTracks, quarter));
        Assert.Contains(Pushed, Said(twoTracks, new DotCommand([new BeatPosition(0, 0, 0, 0, 0)], 1)));
        Assert.DoesNotContain(Pushed, Said(Header + Eighths + "|", new SetLengthCommand([new BeatPosition(0, 0, 0, 0, 0)], Duration.Quarter)));
        string restBehind = Header + "\\track \"A\" :8 1.6 r 3.6 4.6 5.6 6.6 7.6 8.6 | :4 5.6 6.6 7.6 8.6 | " + TrackB + "|";
        Assert.DoesNotContain(Pushed, Said(restBehind, new SetLengthCommand([new BeatPosition(0, 0, 0, 0, 0)], Duration.Quarter)));
    }

    [Fact]
    public void AnEntryInInsertMode_SaysNothingOfTheOtherTracks()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoTracks), "", SongPlace.New, [], []));
        screen.Entry.IsInsertMode = true;

        var result = screen.Entry.EnterRest();

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain(Pushed, result.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APasteOverAMarkWithoutAName_KeepsItForUndo(bool copiedBarHasOnlyASign)
    {
        var score = copiedBarHasOnlyASign ? Marked((2, "")) : Marked((0, "Verse"), (2, ""));
        if (copiedBarHasOnlyASign)
        {
            score.MasterBars[0].AddDirection(Direction.TargetCoda);
        }

        var copied = ClipboardContent.Copy(score, Bar(0, 0), out _);
        var before = EditTestHelper.SavedContent(score);
        var command = new PasteCommand(copied!, new BeatPosition(0, 0, 2, 0, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(score.MasterBars[2].Section);
        command.Undo(score);
        Assert.NotNull(score.MasterBars[2].Section);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void CloseGaps_OnOneTrackOfTwo_SaysThatTheOthersStayed()
    {
        string oneRest = Header + "\\track \"A\" :4 1.6 r 3.6 4.6 | 5.6 6.6 7.6 8.6 | " + TrackB + "|";

        Assert.Contains(Stayed, Said(oneRest, new CloseGapsCommand(Bar(0, 0))));
        Assert.DoesNotContain(Stayed, Said(oneRest, new CloseGapsCommand([.. Bar(0, 0), .. Bar(1, 0)])));
    }
}
