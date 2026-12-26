using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A whole-bar rest outside 4/4 gets its real length before a note or a length is written on it.</summary>
[Collection(AlphaTabCollection.Name)]
public class FullBarRestTests
{
    private const string Header = "\\title \"T\" . ";

    private static string Bar(string signature, string rest = "r.1") => Header + $"\\ts {signature} {rest} |";

    private static List<Beat> Beats(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static void AssertFull(Score score) =>
        Assert.Equal(score.MasterBars[0].CalculateDuration(), Beats(score).Sum(beat => (double)RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)));

    private static (NoteEntry Entry, EditHistory History) Type(Score score, Duration length)
    {
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, 0, LowestString, 45);
        var entry = new NoteEntry(score, history, cursor);
        cursor.NextBeat();
        Assert.True(entry.SetLength(length).Success);
        cursor.PreviousBeat();
        return (entry, history);
    }

    [Theory]
    [InlineData("3 4", "r.1")]
    [InlineData("2 4", "r.1")]
    [InlineData("5 8", "r.1")]
    [InlineData("5 4", "r.1")]
    [InlineData("6 4", "r.1")]
    [InlineData("4 4", "r.1{d}")]
    public void ATypedFret_HasExactlyTheChosenLength_AndTheBarIsFull_InOneUndoStep(string signature, string rest)
    {
        var score = TestSongs.FromAlphaTex(Bar(signature, rest));
        var (entry, history) = Type(score, Duration.Quarter);
        var before = EditTestHelper.SavedContent(score);

        var result = entry.TypeFret(5);

        Assert.True(result.Success, result.Message);
        Assert.Equal((Duration.Quarter, 0d, 1), (Beats(score)[0].Duration, Beats(score)[0].Dots, Beats(score)[0].Notes.Count));
        AssertFull(score);
        Assert.Equal(1, history.UndoSteps);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("letter")]
    [InlineData("rest")]
    [InlineData("length")]
    public void ALetterARestAndALength_WorkOnSuchARestToo(string what)
    {
        var score = TestSongs.FromAlphaTex(Bar("3 4"));
        var (entry, history) = Type(score, Duration.Quarter);
        var before = EditTestHelper.SavedContent(score);

        var result = what switch
        {
            "letter" => entry.TypeLetter('A'),
            "rest" => entry.EnterRest(),
            _ => history.Do(new SetLengthCommand([Beat(0, 0)], Duration.Quarter)),
        };

        Assert.True(result.Success, result.Message);
        Assert.Equal((Duration.Quarter, 0d), (Beats(score)[0].Duration, Beats(score)[0].Dots));
        AssertFull(score);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ADrumHit_WorksOnSuchARest()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"D\" \\instrument percussion \\ts 3 4 r.1 |");
        var (entry, _) = Type(score, Duration.Quarter);

        var result = entry.EnterNote(position => new AddDrumHitCommand(position, 38));

        Assert.True(result.Success, result.Message);
        AssertFull(score);
    }

    [Theory]
    [InlineData("chord")]
    [InlineData("tie")]
    public void AChordAndATie_WorkOnSuchARest_AndUndoPutsTheSongBack(string what)
    {
        var score = TestSongs.FromAlphaTex(what == "tie" ? Header + "\\ts 3 4 0.6.2{d} | r.1 |" : Bar("3 4"));
        int bar = what == "tie" ? 1 : 0;
        var chord = new ChordSpec(0, ChordQualities.Find("Major")!);
        IEditCommand command = what == "tie" ? new TieCommand([Beat(1, 0)]) : new ChordBuilderCommand([new SelectedItem(Beat(0, 0), null)], chord);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.NotEmpty(score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Notes);
        Assert.Equal(1d, score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Dots);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ATextOnTheRest_StaysOnItsBeat()
    {
        var score = TestSongs.FromAlphaTex(Bar("3 4", "r.1{txt \"wait\"}"));
        var (entry, _) = Type(score, Duration.Quarter);

        Assert.True(entry.TypeFret(5).Success);

        Assert.Equal("wait", Beats(score)[0].Text);
    }

    [Theory]
    [InlineData("3 4", "r.1", "0.6.2{d}", true)]
    [InlineData("6 4", "r.1{d}", "0.6.1{d}", true)]
    [InlineData("3 4", "r.1", "0.6.2{d}", false)]
    [InlineData("6 4", "r.1{d}", "0.6.1{d}", false)]
    public void MergeVoicesAndOneStaff_GiveTheRestTheLengthOfTheNoteThatJoinsIt(string signature, string rest, string note, bool merges)
    {
        string song = merges
            ? Header + $"\\track \"G\" \\ts {signature} {rest} | r.1 | \\voice {note} | r.1 |"
            : Header + $"\\track \"K\" \\instrument piano \\staff{{score}} \\ts {signature} {rest} | \\staff{{score}} {note.Replace("0.6", "c3", StringComparison.Ordinal)} |";
        var score = TestSongs.FromAlphaTex(song);
        IEditCommand command = merges ? new MergeVoicesCommand([new SelectedItem(Beat(0, 0), null)]) : new SetStavesCommand(0, false);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(Beats(score)[0].Notes);
        AssertFull(score);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void APlainWholeRestInFourFour_IsAsBefore()
    {
        AssertProven(Song("r.1 |"), () => new SetLengthCommand([Beat(0, 0)], Duration.Quarter), "r r.2{d} |");
    }
}
