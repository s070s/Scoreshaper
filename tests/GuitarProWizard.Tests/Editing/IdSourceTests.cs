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
