using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class IdSourceTests
{
    private const string FourQuarters = "\\title \"T\" . :4 1.6 2.6 3.6 4.6 |";

    private static List<double> BeatIds(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Select(beat => beat.Id).ToList();

    private static List<double> NoteIds(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes).Select(note => note.Id).ToList();

    private const string TwoTracks =
        "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 r | r r 3.6 4.6 | \\track \"K\" \\instrument 0 :4 c4 d4 e4 f4 | c4 d4 e4 f4 |";

    private static List<SelectedItem> Items(params (int Bar, int Beat)[] places) => [.. places.Select(place => new SelectedItem(Beat(place.Bar, place.Beat), null))];

    private static List<BeatPosition> At(params (int Bar, int Beat)[] places) => [.. places.Select(place => Beat(place.Bar, place.Beat))];

    private static IEditCommand Command(string name) => name switch
    {
        "split" => new SplitCommand(At((0, 0), (0, 1), (1, 2), (1, 3))),
        "dot" => new DotCommand(At((0, 0), (0, 1)), 1),
        "shorter" => new ScaleLengthsCommand(At((0, 0), (0, 1), (1, 2), (1, 3)), false),
        "tie" => new TieCommand(At((0, 3), (1, 0), (1, 1))),
        "clear" => new ClearBarsCommand(At((0, 0), (1, 0))),
        "time signature" => new TimeSignatureCommand(0, 3, 4),
        "add voice" => new AddVoiceCommand(Beat(0, 0), 2),
        "add second voice" => new AddSecondVoiceCommand(Beat(0, 0), 1),
        "move to voice" => new MoveToVoiceCommand(Items((0, 0), (0, 2), (1, 2)), 3),
        "copy voice" => new CopyVoiceCommand(0, 0, 0, 1, 1, 4, false),
        "duplicate track" => new DuplicateTrackCommand(0),
        _ => new MergeTracksAsVoicesCommand([0, 1]),
    };

    [Theory]
    [InlineData("split")]
    [InlineData("dot")]
    [InlineData("shorter")]
    [InlineData("tie")]
    [InlineData("clear")]
    [InlineData("time signature")]
    [InlineData("add voice")]
    [InlineData("add second voice")]
    [InlineData("move to voice")]
    [InlineData("copy voice")]
    [InlineData("duplicate track")]
    [InlineData("merge tracks")]
    public void EveryBeatNoteAndVoiceNumberStaysUnique_AndUndoGivesTheSongBack(string name)
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        var result = Command(name).Apply(score);

        Assert.True(result.Success, result.Message);
        var voiceIds = ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).ToList();
        Assert.Equal(BeatIds(score).Count, BeatIds(score).Distinct().Count());
        Assert.Equal(NoteIds(score).Count, NoteIds(score).Distinct().Count());
        Assert.Equal(voiceIds.Count, voiceIds.Distinct().Count());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoTracks), Command(name));
    }

    [Fact]
    public void TakeIds_CountUpFromTheNextFreeIdOfTheSong_LikeOneScanForEachId()
    {
        var score = TestSongs.FromAlphaTex(FourQuarters);
        double firstBeatId = BeatIds(score).Max() + 1;
        double firstNoteId = NoteIds(score).Max() + 1;
        var ids = new IdSource(score);

        Assert.Equal([firstBeatId, firstBeatId + 1, firstBeatId + 2], [ids.TakeBeatId(), ids.TakeBeatId(), ids.TakeBeatId()]);
        Assert.Equal([firstNoteId, firstNoteId + 1], [ids.TakeNoteId(), ids.TakeNoteId()]);
    }

    [Fact]
    public void MapSubdivision_GivesTheNewRestsTheIdsAfterTheHighestOne_AndRedoGivesTheSameIds()
    {
        var score = TestSongs.FromAlphaTex(FourQuarters);
        double highest = BeatIds(score).Max();
        var command = new MapSubdivisionCommand([Beat(0, 0), Beat(0, 1), Beat(0, 2), Beat(0, 3)], "1/16");

        Assert.True(command.Apply(score).Success);
        var firstRun = BeatIds(score);
        command.Undo(score);
        Assert.True(command.Apply(score).Success);

        Assert.Equal(16, firstRun.Count);
        Assert.Equal(firstRun, BeatIds(score));
        Assert.Equal(Enumerable.Range(1, 12).Select(step => highest + step), firstRun.Where(id => id > highest).Order());
    }

    [Fact]
    public void InsertBars_GivesTheNewBarsAndVoicesTheIdsAfterTheHighestOne_AndRedoGivesTheSameIds()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |");
        var barsBefore = ScoreFacts.AllBars(score).ToList();
        double highestBar = barsBefore.Max(bar => bar.Id);
        double highestVoice = barsBefore.SelectMany(bar => bar.Voices).Max(voice => voice.Id);
        var command = new InsertBarsCommand(1, 3);

        Assert.True(command.Apply(score).Success);
        var firstRun = ScoreFacts.AllBars(score).ToList();
        var firstBarIds = firstRun.Select(bar => bar.Id).ToList();
        var firstVoiceIds = firstRun.SelectMany(bar => bar.Voices).Select(voice => voice.Id).ToList();
        command.Undo(score);
        Assert.True(command.Apply(score).Success);

        Assert.Equal(Enumerable.Range(1, 6).Select(step => highestBar + step), firstBarIds.Where(id => id > highestBar).Order());
        Assert.Equal(Enumerable.Range(1, 6).Select(step => highestVoice + step), firstVoiceIds.Where(id => id > highestVoice).Order());
        Assert.Equal(firstBarIds, ScoreFacts.AllBars(score).Select(bar => bar.Id));
    }

    [Fact]
    public void ChordBuilder_GivesTheNewNotesTheIdsAfterTheHighestOne_AndRedoGivesTheSameIds()
    {
        var score = TestSongs.FromAlphaTex(FourQuarters);
        double highest = NoteIds(score).Max();
        var spec = new ChordSpec(0, ChordQualities.Find("Major")!) { Voicing = ChordVoicing.GuitarShape };
        var command = new ChordBuilderCommand([.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(Beat(0, beat), null))], spec);

        Assert.True(command.Apply(score).Success);
        var firstRun = NoteIds(score);
        command.Undo(score);
        Assert.True(command.Apply(score).Success);

        Assert.Equal(firstRun, NoteIds(score));
        Assert.Equal(Enumerable.Range(1, firstRun.Count).Select(step => highest + step), firstRun.Order());
    }
}
