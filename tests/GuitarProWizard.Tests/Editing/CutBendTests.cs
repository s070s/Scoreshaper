using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A note bent up and held keeps its height when its tie goes (R17-W02-001). Fret 14 on the G string; heights are quarter tones, 4 is a whole tone.</summary>
[Collection(AlphaTabCollection.Name)]
public class CutBendTests
{
    private const int GString = 4;

    private const string Bent = "r.2 14.3{b (0 4)}.2 | -.3.2 r.2 | r.1 |";

    private static readonly double[] StaysUp = [4, 4];

    private static Score Open(string bars = Bent) => TestSongs.FromAlphaTex(Song(bars));

    private static SelectedItem Item(int bar, int beat) => new(Beat(bar, beat), null);

    private static Note LastNote(Score score) => ScoreFacts.AllNotes(score).Last();

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static List<double> Heights(Note note) => note.BendPoints is null ? [] : [.. note.BendPoints.Select(point => point.Value)];

    private static List<double> Whammy(Beat beat) => beat.WhammyBarPoints is null ? [] : [.. beat.WhammyBarPoints.Select(point => point.Value)];

    private static IEditCommand CommandNamed(string name) => name switch
    {
        "untie" => new UntieCommand([Beat(1, 0)]),
        "delete" => DeleteBeatsCommand.LeaveRests([Beat(0, 1)]),
        "shorter" => new SetLengthCommand([Beat(0, 1)], Duration.Quarter),
        "delete bar" => new DeleteBarsCommand(0, 0),
        _ => new InsertBarsCommand(1, 1, cutsHeldNotes: true, isChosenByUser: true),
    };

    [Theory]
    [InlineData("untie")]
    [InlineData("delete")]
    [InlineData("shorter")]
    [InlineData("delete bar")]
    [InlineData("insert bar")]
    public void ACutTie_LeavesTheHeldNoteAtItsHeight_AndUndoGivesTheSameBytes(string name)
    {
        var score = Open();

        var result = CommandNamed(name).Apply(score);

        Assert.True(result.Success, result.Message);
        var held = LastNote(score);
        Assert.False(held.IsTieDestination);
        Assert.Equal(StaysUp, Heights(held));
        Assert.Equal(StaysUp, Heights(LastNote(TestSongs.RoundTrip(score))));
        EditTestHelper.AssertUndoRestoresBytes(Open(), CommandNamed(name));
    }

    [Fact]
    public void ACutTie_KeepsTheHeight_AndAFretTypedOnTheHeldNoteLeavesNoBend()
    {
        var cut = Open();
        var typed = Open();

        Assert.True(new UntieCommand([Beat(1, 0)]).Apply(cut).Success);
        Assert.True(new SetFretCommand(Beat(1, 0), GString, 12).Apply(typed).Success);

        Assert.Equal(StaysUp, Heights(LastNote(cut)));
        Assert.Empty(Heights(LastNote(typed)));
    }

    [Theory]
    [InlineData("r.2 14.3{b (0 4 0)}.2 | -.3.2 r.2 |", new double[0])]
    [InlineData("r.2 14.3{b (0 4)}.2 | -.3{b (4 0)}.2 r.2 |", new double[] { 4, 0 })]
    public void ABendThatCameBack_OrARelease_IsLeftAsItIs(string bars, double[] expected)
    {
        var score = Open(bars);

        Assert.True(new UntieCommand([Beat(1, 0)]).Apply(score).Success);

        Assert.Equal(expected, Heights(LastNote(score)));
    }

    [Fact]
    public void APartThatStartsOnTheHeldBar_OrFollowsALeftOutBar_StrikesTheBentHeight()
    {
        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(Open())));
        var gap = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(Open("1.6.1 | r.2 14.3{b (0 4)}.2 | -.3.2 r.2 |"))));

        var fromHeldBar = ScoreBuilder.Build(pool, [1], [0], new KeepSettings()).Score;
        var afterGap = ScoreBuilder.Build(gap, [0, 2], [0], new KeepSettings()).Score;

        Assert.Equal(StaysUp, Heights(LastNote(fromHeldBar)));
        Assert.Equal(StaysUp, Heights(LastNote(afterGap)));
    }

    [Fact]
    public void APasteANewTrackAndANewPart_OfTheHeldEndAlone_StrikeTheBentHeight()
    {
        using var folder = new TempFolder("heldbend");
        var pasted = Open();
        var copied = ClipboardContent.Copy(pasted, [Item(1, 0)], out string problem);
        var track = Open();

        Assert.Equal("", problem);
        Assert.True(new PasteCommand(copied!, Beat(2, 0)).Apply(pasted).Success);
        Assert.True(new NewTrackCommand([Item(1, 0)]).Apply(track).Success);
        Assert.Equal("", NewPart.Write(Open(), [Item(1, 0)], folder.Path, new SongSaver(isDemo: false), out string path, out _));

        Assert.Equal(StaysUp, Heights(BeatOf(pasted, 2, 0).Notes[0]));
        Assert.Equal(StaysUp, Heights(track.Tracks[1].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0]));
        Assert.Equal(StaysUp, Heights(LastNote(ScoreReader.LoadFile(path))));
    }

    [Fact]
    public void AStruckCopyOfTheHeldEnd_HasTheLoudnessOfTheFirstNote_AndAFirstNoteAloneLosesTheWholeTiesLength()
    {
        const string quarters = "r.4 r r 14.3 | -.3 r r r |";
        var score = Open(quarters);
        var first = BeatOf(score, 0, 3).Notes[0];
        NotePerformances.Set(first, new NotePerformance(Velocity: 40, LengthTicks: 2350));
        var pasted = Open(quarters);
        NotePerformances.Set(BeatOf(pasted, 0, 3).Notes[0], new NotePerformance(Velocity: 40, LengthTicks: 2350));
        var heldAlone = ClipboardContent.Copy(pasted, [Item(1, 0)], out _);
        var firstAlone = ClipboardContent.Copy(pasted, [Item(0, 3)], out _);

        Assert.True(new NewTrackCommand([Item(1, 0)]).Apply(score).Success);
        Assert.True(new PasteCommand(heldAlone!, Beat(1, 2)).Apply(pasted).Success);
        Assert.True(new PasteCommand(firstAlone!, Beat(1, 3)).Apply(pasted).Success);

        Assert.Equal(40, NotePerformances.Get(score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0])!.Velocity);
        Assert.Equal(40, NotePerformances.Get(BeatOf(pasted, 1, 2).Notes[0])!.Velocity);
        Assert.Null(NotePerformances.Get(BeatOf(pasted, 1, 3).Notes[0])!.LengthTicks);
    }

    [Theory]
    [InlineData(null, new double[] { -8, -8 })]
    [InlineData(GString, new double[0])]
    public void AWhammyDive_IsKeptOnlyWhenNoNoteOfTheHeldBeatStaysHeld(int? onlyString, double[] expected)
    {
        var score = Open("(14.3 3.6).1 | (-.3 -.6).1 |");
        Assert.True(new WhammyCommand([Item(0, 0)], new WhammySettings(WhammyKind.Dive, -8)).Apply(score).Success);

        SelectedItem[]? onlyNotes = onlyString is null ? null : [new SelectedItem(Beat(1, 0), onlyString)];
        Assert.True(new UntieCommand([Beat(1, 0)], onlyNotes).Apply(score).Success);

        Assert.Equal(expected, Whammy(BeatOf(score, 1, 0)));
    }

    [Fact]
    public void ADeletedBarWithTheWhammyDive_LeavesTheHeldBeatLow_AndUndoGivesTheSameBytes()
    {
        var score = Open("14.3.1 | -.3.1 |");
        Assert.True(new WhammyCommand([Item(0, 0)], new WhammySettings(WhammyKind.Dive, -8)).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var command = new DeleteBarsCommand(0, 0);

        Assert.True(command.Apply(score).Success);

        Assert.Equal([-8d, -8d], Whammy(BeatOf(score, 0, 0)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(0, 0)]
    public void DuplicateSection_StrikesTheBentHeightInTheCopy_AndLeavesTheHeldNoteBehindItPlain(int duplicated, int struckBar)
    {
        var score = Open("r.2 14.3{b (0 4)}.2 | -.3.2 r.2 |");
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);
        Assert.True(new SetSectionCommand(1, new SectionMarker("B", "Chorus")).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var command = new DuplicateSectionCommand(duplicated);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var held = BeatOf(score, 2, 0).Notes[0];
        if (duplicated == 1)
        {
            Assert.Equal(StaysUp, Heights(BeatOf(score, struckBar, 0).Notes[0]));
            Assert.True(BeatOf(score, 1, 0).Notes[0].IsTieDestination);
        }
        else
        {
            Assert.True(held.IsTieDestination);
            Assert.Empty(Heights(held));
        }

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void RepeatSelected_StrikesEveryCopyOfTheHeldEndAtTheBentHeight()
    {
        var score = Open("r.2 14.3{b (0 4)}.2 | -.3.2 r.2 |");
        var command = new RepeatSelectedCommand([Item(1, 0), Item(1, 1)], 2);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(BeatOf(score, 1, 0).Notes[0].IsTieDestination);
        Assert.Equal(StaysUp, Heights(BeatOf(score, 2, 0).Notes[0]));
        Assert.Equal(StaysUp, Heights(BeatOf(score, 3, 0).Notes[0]));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
