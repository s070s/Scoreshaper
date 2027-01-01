using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A note that is bent or slid needs a finger, so a change of pitch does not put it on an open string.</summary>
[Collection(AlphaTabCollection.Name)]
public class FingeredNoteTests
{
    private static Score Song(string bar) => TestSongs.FromAlphaTex("\\title \"T\" . " + bar);

    private static SelectedItem Beat(int beat) => new(new BeatPosition(0, 0, 0, 0, beat), null);

    /// <summary>The string (1 = the lowest) and fret of the first note of each of the first beats.</summary>
    private static List<(int String, int Fret)> Places(Score score, int count) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(count).Select(beat => ((int)beat.Notes[0].String, (int)beat.Notes[0].Fret))];

    private static List<(int String, int Fret)> Transposed(string bar, int semitones, int beats = 1)
    {
        var score = Song(bar);
        var before = EditTestHelper.SavedContent(score);
        var command = new TransposeNotesCommand([.. Enumerable.Range(0, beats).Select(Beat)], semitones);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var places = Places(score, beats);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        return places;
    }

    [Fact]
    public void ABentNoteGoesToAFretOfALowerString_NotToTheOpenString()
    {
        Assert.Equal([(4, 4)], Transposed(":4 2.2{b (0 4)} r r r |", -2));
        Assert.Equal([(5, 0)], Transposed(":4 2.2 r r r |", -2));
    }

    [Fact]
    public void ABentNoteOnTheLowestStringStaysOnTheOpenString()
    {
        Assert.Equal([(1, 0)], Transposed(":4 1.6{b (0 4)} r r r |", -1));
    }

    [Fact]
    public void ASlideInFromBelowStaysOnAFret()
    {
        Assert.Equal([(1, 5)], Transposed(":4 2.5{sib} r r r |", -2));
    }

    [Fact]
    public void TheNoteASlideStartsOnStaysFretted_AndTheOneItComesToMayBeOpen()
    {
        Assert.Equal([(2, 2), (2, 0)], Transposed(":4 3.5{sl} 1.5 r r |", -1, beats: 2));
    }

    [Fact]
    public void Refret_DoesNotPutABentNoteOnAnOpenString()
    {
        var screen = new EditorScreen(new EditorSong(Song(":4 4.3{b (0 4)} r r r |"), "", SongPlace.New, [], []));
        screen.Selection.SelectNotes([screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]]);
        var tool = EditorTools.Registry.ForId("refret")!;

        tool.Run(screen, ToolValues.Defaults(tool.Fields));

        Assert.True(Places(screen.Score, 1)[0].Fret > 0, Places(screen.Score, 1)[0].ToString());
    }
}
