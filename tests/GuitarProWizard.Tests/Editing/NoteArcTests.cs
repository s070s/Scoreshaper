using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The arcs of hammer-ons, pull-offs and legato slides after an edit: the sheet draws, and shows the arcs of the saved and reopened song.</summary>
[Collection(AlphaTabCollection.Name)]
public class NoteArcTests
{
    private static List<string> ArcsOf(Score score)
    {
        static string Place(Beat beat) => $"{beat.Voice.Bar.Index}:{beat.Index}";
        var beats = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        var beatArcs = beats.Where(beat => beat.IsEffectSlurOrigin && beat.EffectSlurDestination is not null)
            .Select(beat => $"beat {Place(beat)} to {Place(beat.EffectSlurDestination!)}");
        var beatEnds = beats.Where(beat => beat.EffectSlurOrigin is not null).Select(beat => $"beat end {Place(beat)} from {Place(beat.EffectSlurOrigin!)}");
        var notes = beats.SelectMany(beat => beat.Notes).ToList();
        var noteArcs = notes.Where(note => note.IsEffectSlurOrigin && note.EffectSlurDestination is not null)
            .Select(note => $"note {Place(note.Beat)} to {Place(note.EffectSlurDestination!.Beat)}");
        var noteEnds = notes.Where(note => note.EffectSlurOrigin is not null).Select(note => $"note end {Place(note.Beat)} from {Place(note.EffectSlurOrigin!.Beat)}");
        return [.. beatArcs, .. beatEnds, .. noteArcs, .. noteEnds];
    }

    // Every window, with the standard staff and the tab: a window that cannot be drawn throws.
    private static void AssertDraws(Score score)
    {
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        for (int first = 0; first < score.MasterBars.Count; first++)
        {
            Assert.NotEmpty(page.DrawWindow(first, 3));
        }
    }

    private static void AssertArcsAsReopened(Score score) => Assert.Equal(ArcsOf(TestSongs.RoundTrip(score)), ArcsOf(score));

    private static void AssertEditKeepsTheArcsRight(Score score, IEditCommand command)
    {
        var before = EditTestHelper.SavedContent(score);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        AssertDraws(score);
        AssertArcsAsReopened(score);

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        AssertArcsAsReopened(score);
        AssertDraws(score);
    }

    private static IEditCommand DeleteFirst(string way) => way switch
    {
        "note" => new DeleteSelectionCommand([new SelectedItem(Beat(0, 0), 1)]),
        "beat" => new DeleteSelectionCommand([new SelectedItem(Beat(0, 0), null)]),
        "cut" => new CutCommand([new SelectedItem(Beat(0, 0), null)]),
        _ => RestCommand.ToRest([Beat(0, 0)], Duration.Quarter),
    };

    [Theory]
    [InlineData("5.6{h} 9.6", "note")]
    [InlineData("5.6{h} 9.6", "beat")]
    [InlineData("5.6{h} 9.6", "cut")]
    [InlineData("5.6{h} 9.6", "rest")]
    [InlineData("9.6{h} 5.6", "note")]
    [InlineData("9.6{h} 5.6", "cut")]
    [InlineData("5.6{sl} 9.6", "note")]
    [InlineData("5.6{sl} 9.6", "rest")]
    public void DeletingTheFirstNoteOfAnArc_TheSheetStillDraws(string pair, string way)
    {
        var score = TestSongs.FromAlphaTex(Song($"{pair} r.2 | r r r r |"));

        AssertEditKeepsTheArcsRight(score, DeleteFirst(way));
    }

    [Theory]
    [InlineData("{h}")]
    [InlineData("{sl}")]
    public void DeletingTheBarInFrontOfAnArcsTarget_TheSheetStillDraws(string mark)
    {
        var score = TestSongs.FromAlphaTex(Song($"r r r 5.6{mark} | 9.6 r r r | r r r r |"));

        AssertEditKeepsTheArcsRight(score, new DeleteBarsCommand(0, 0));
    }

    [Theory]
    [InlineData("{h}")]
    [InlineData("{sl}")]
    public void ClearingTheMark_TakesTheArcOff_AndUndoBringsItBack(string mark)
    {
        var score = TestSongs.FromAlphaTex(Song($"r r r 5.6{mark} | 9.6 r r r |"));
        Assert.NotEmpty(ArcsOf(score));

        AssertEditKeepsTheArcsRight(score, new ClearTechniquesCommand([new SelectedItem(Beat(0, 3), null)]));
    }

    [Theory]
    [InlineData("type a note between")]
    [InlineData("change the target")]
    [InlineData("delete the target")]
    public void AChainThatStartsInTheBarBefore_KeepsItsArc(string edit)
    {
        var score = TestSongs.FromAlphaTex(Song("r r r 5.6{h} | 7.6{h} r 9.6 r | r r r r |"));
        IEditCommand command = edit switch
        {
            "type a note between" => new SetFretCommand(Beat(1, 1), 1, 8),
            "change the target" => new SetFretCommand(Beat(1, 2), 1, 10),
            _ => new DeleteSelectionCommand([new SelectedItem(Beat(1, 2), null)]),
        };

        AssertEditKeepsTheArcsRight(score, command);
    }
}
