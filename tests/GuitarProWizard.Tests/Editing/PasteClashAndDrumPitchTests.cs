using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Backwards over silent bars, what pitch tools say about beats they leave, and tools that read the sound of a drum hit.</summary>
[Collection(AlphaTabCollection.Name)]
public class PasteClashAndDrumPitchTests
{
    private const string Header = "\\title \"T\" . ";
    private const string OldKey = "These beats keep their old notes and now sound in the old key. To play a whole track lower or higher, change its tuning in Details and choose Keep the frets.";

    private static SelectedItem Whole(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static string BarText(Score score, int bar) => string.Join(" ", score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
        beat.Notes.Count == 0 ? $"r/{(int)beat.Duration}/{(int)beat.Dots}" : $"{(int)beat.Notes[0].Fret}"));

    [Theory]
    [InlineData(":4 1.6 2.6 3.6 4.6 | \\ts 2 4 r.1 |", "r/2/0 4 3", "2 1")]
    [InlineData("\\ts 2 4 r.1 | \\ts 4 4 :4 1.6 2.6 3.6 4.6 |", "4 3", "2 1 r/2/0")]
    [InlineData("\\ts 5 4 r.1 | \\ts 6 4 :4 1.6 2.6 3.6 4.6 5.6 6.6 |", "6 5 4 3 2", "1 r/1/0 r/4/0")]
    [InlineData("\\ts 3 4 r.1 | :4 1.6 2.6 3.6 |", "3 2 1", "r/1/0")]
    public void Retrograde_OverASilentBarOfAnotherLength_FillsEveryBar(string bars, string first, string second)
    {
        var score = TestSongs.FromAlphaTex(Header + bars);
        var items = score.Tracks[0].Staves[0].Bars
            .SelectMany(bar => bar.Voices[0].Beats.Select(beat => Whole((int)bar.Index, (int)beat.Index))).ToList();
        var command = new RetrogradeCommand(items);
        EditTestHelper.AssertUndoAndRedo(score, command);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((first, second), (BarText(score, 0), BarText(score, 1)));
    }

    [Fact]
    public void Transpose_BelowTheLowestString_SaysThatThoseBeatsSoundInTheOldKey()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 0.6 5.6 r r |");

        var result = new TransposeNotesCommand([Whole(0, 0), Whole(0, 1)], -2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("Skipped 1 beat with a note that cannot be played there", result.Message);
        Assert.Contains(OldKey, result.Message);
    }

    [Theory]
    // Only a held note is left, only a harmonic is left, and nothing is left.
    [InlineData(":4 5.6 -.6 7.6 r |")]
    [InlineData(":4 12.6{nh} r 7.6 r |")]
    [InlineData(":4 5.6 r 7.6 r |")]
    public void Transpose_WithoutAnUnplayableBeat_DoesNotSpeakOfTheOldKey(string bar)
    {
        var score = TestSongs.FromAlphaTex(Header + bar);

        var result = new TransposeNotesCommand([Whole(0, 0), Whole(0, 2)], -2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("old key", result.Message);
    }

    /// <summary>The note of the first beat on the lowest string, chosen on its own.</summary>
    private static SelectedItem LowNote(Score score)
    {
        var note = BeatOf(score, 0, 0).Notes.Single(candidate => (int)candidate.String == 1);
        return new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), Selection.NoteKey(note));
    }

    [Theory]
    [InlineData(":4 (0.6 2.5) (-.5) r r |")]
    [InlineData(":4 (0.6 12.5{nh}) r r r |")]
    public void APitchTool_BlamesOnlyTheChosenNote(string bar)
    {
        var score = TestSongs.FromAlphaTex(Header + bar);
        var trill = new TrillSettings(TrillSecond.Fret, Duration.ThirtySecond, new ScaleChoice(ScaleTable.Find("Major")!, 0), 40);

        var moved = new TransposeNotesCommand([LowNote(score)], -2).Apply(score);
        var trilled = new TrillCommand([LowNote(score)], trill).Apply(score);

        Assert.StartsWith("Skipped 1 beat with a note that cannot be played there", moved.Message);
        Assert.StartsWith("Skipped 1 beat with a note that cannot be played there", trilled.Message);
    }

    [Fact]
    public void APitchTool_StillNamesAChosenHeldNote()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 (0.6 2.5) (-.5) r r |");
        var held = BeatOf(score, 0, 0).Notes.Single(candidate => (int)candidate.String == 2);
        var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), Selection.NoteKey(held));

        var result = new TransposeNotesCommand([item], -1).Apply(score);

        Assert.StartsWith("Skipped 1 beat with a tied note", result.Message);
    }

    private static Score Drums(string bars) =>
        WithStandardDrumList(TestSongs.FromAlphaTex(Header + "\\track \"D\" \\instrument percussion " + bars));

    private static string Sounds(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats
        .Where(beat => beat.Notes.Count > 0).Select(beat => string.Join("+", beat.Notes.Select(MusicReader.SoundingPitch).Order())));

    [Fact]
    public void SelectByPitch_FindsDrumHitsByTheirSound()
    {
        var score = Drums(":4 (36 42) 38 36 r |");
        var selection = new Selection();
        selection.SelectBeat(BeatOf(score, 0, 1));

        var kicks = new NoteFilter { LowestPitch = 36, HighestPitch = 36 }.Find(score);

        Assert.Equal([0, 2], kicks.Select(item => item.Position.Beat));
        Assert.Equal(38, PitchSelect.SelectedNotePitch(score, selection));
    }

    [Theory]
    [InlineData(SoloizeKeep.Highest, "42")]
    [InlineData(SoloizeKeep.Lowest, "36")]
    public void Soloize_OrdersDrumsByTheirSound(SoloizeKeep keep, string left)
    {
        var score = Drums(":4 (36 42) r r r |");

        var result = new SoloizeCommand([Whole(0, 0)], keep).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(left, Sounds(score));
    }

    [Fact]
    public void Status_OnTheStaff_NamesTheStringOfTheBoxedNote_ElseThePitch()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Header + ":4 (0.1 2.3) r r r |"), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        for (int press = 0; press < 6; press++)
        {
            screen.Cursor.StringUp();
        }

        screen.Cursor.SwitchStaff();
        screen.Cursor.PitchStep(-1);
        Assert.Equal("B3", toolbar.Status().Position);

        screen.Cursor.PitchStep(-1);
        Assert.Equal("String 3, fret 2", toolbar.Status().Position);
    }
}
