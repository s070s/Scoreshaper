using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A copy onto a place that already has the same drum leaves the second one out and keeps the louder of the two (R7-VU05-002).</summary>
public class RollEqualCopyTests
{
    private const int Quarter = 960;
    private const int BarTicks = 4 * Quarter;
    private const string Header = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 ";
    private const string GrooveFirst = Header + "(36 42) 42 (38 42) 42 | 42 42 42 42 |";
    private const string GrooveSecond = Header + "42 42 42 42 | (36 42) 42 (38 42) 42 |";
    private const string HatsOnly = Header + "42 42 42 42 | 42 42 42 42 |";
    private const string FourNotWritten = "4 notes were not written twice, because the same note was there already.";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static List<RollNote> Notes(EditorScreen screen) =>
        [.. ModelOf(screen).NotesIn(0, ModelOf(screen).Time.SongEnd, 0, 127).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];

    private static string BarText(EditorScreen screen, int bar) => string.Join(" ", Notes(screen)
        .Where(note => note.Start / BarTicks == bar).Select(note => $"{note.Start % BarTicks}:{note.Pitch}"));

    private static List<SelectedItem> PickBar(EditorScreen screen, int bar) => [.. Notes(screen).Where(note => note.Start / BarTicks == bar).Select(note => note.Item)];

    private static RollOperationResult Copy(EditorScreen screen, string tool, int bar)
    {
        var selection = PickBar(screen, bar);
        return tool switch
        {
            "after" => RollOperations.DuplicateAfter(screen.Score, ModelOf(screen), selection, Quarter),
            "before" => RollOperations.DuplicateBefore(screen.Score, ModelOf(screen), selection, Quarter),
            "repeat" => RollOperations.Repeat(screen.Score, ModelOf(screen), selection, 1, Quarter),
            _ => RollOperations.DuplicateIntoTimeSelection(screen.Score, ModelOf(screen), selection, new RollTimeRange(BarTicks, 2 * BarTicks), Quarter),
        };
    }

    [Theory]
    [InlineData("after", GrooveFirst, 0)]
    [InlineData("repeat", GrooveFirst, 0)]
    [InlineData("into", GrooveFirst, 0)]
    [InlineData("before", GrooveSecond, 1)]
    public void ACopiedGroove_AddsKickAndSnare_AndKeepsOneHiHat(string tool, string song, int bar)
    {
        var screen = Open(song);
        var made = Copy(screen, tool, bar);
        Assert.False(made.IsRefused, made.Refusal);
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, made.Command!);

        Assert.True(screen.Apply(made.Command!).Success);

        Assert.Equal((4, FourNotWritten), (made.Joined, made.Skipped));
        Assert.Equal(BarText(screen, bar), BarText(screen, 1 - bar));
        Assert.Equal(12, Notes(screen).Count);
    }

    [Theory]
    [InlineData("after")]
    [InlineData("repeat")]
    public void ACopyWhereEveryNoteIsThere_ChangesNothingAndSaysSo(string tool)
    {
        var made = Copy(Open(HatsOnly), tool, 0);

        Assert.True(made.IsRefused);
        Assert.Equal("These notes are there already.", made.Refusal);
    }

    [Fact]
    public void APasteWhereEveryNoteIsThere_ChangesNothingAndSaysSo()
    {
        var screen = Open(HatsOnly);
        var clipboard = RollOperations.Copy(screen.Score, ModelOf(screen), PickBar(screen, 0));

        var made = RollOperations.PasteAt(ModelOf(screen), clipboard, BarTicks);

        Assert.True(made.IsRefused);
        Assert.Equal("These notes are there already.", made.Refusal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGhostNote_OntoTheSameGhostNote_IsThereAlready(bool isPaste)
    {
        var screen = Open(HatsOnly);
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        bars[0].Voices[0].Beats[0].Notes[0].IsGhost = true;
        bars[1].Voices[0].Beats[0].Notes[0].IsGhost = true;

        var made = isPaste
            ? RollOperations.PasteAt(ModelOf(screen), RollOperations.Copy(screen.Score, ModelOf(screen), PickBar(screen, 0)), BarTicks)
            : Copy(screen, "after", 0);

        Assert.True(made.IsRefused);
        Assert.Equal("These notes are there already.", made.Refusal);
    }

    [Fact]
    public void TheNoteThatStandsThere_GetsTheLouderVelocity_AndUndoBringsTheOldOneBack()
    {
        var screen = Open(HatsOnly);
        var hats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        NotePerformances.Set(hats[0], new NotePerformance(Velocity: 120));
        int before = Notes(screen)[4].Velocity;

        var made = Copy(screen, "after", 0);
        Assert.True(screen.Apply(made.Command!).Success);

        Assert.Equal(120, Notes(screen)[4].Velocity);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Notes(screen)[4].Velocity);
    }

    [Fact]
    public void AMovedHit_OntoTheSameDrum_IsStillRefused()
    {
        var screen = Open(HatsOnly);
        var first = Notes(screen)[0];
        var moved = new RollNoteChange(Quarter, first.WrittenTicks, first.SoundTicks, first.Pitch, first.Item);

        var result = screen.Apply(new RollChangeCommand(0, 0, 0, [first.Item], [moved], "Move", Quarter));

        Assert.False(result.Success);
    }
}
