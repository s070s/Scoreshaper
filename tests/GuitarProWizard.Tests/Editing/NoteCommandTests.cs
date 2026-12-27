using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

public class NoteCommandTests
{
    // alphaTab numbers strings from the lowest (1); alphaTex writes them from the highest, so "0.6" is string 1 here.
    internal const int LowestString = 1;
    internal const int SecondLowestString = 2;
    internal const int FourthLowestString = 4;

    internal const string TwoBars = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";

    internal static BeatPosition Beat(int bar, int beat) => new(0, 0, bar, 0, beat);

    internal static string Song(string bars) => "\\title \"T\" . :4 " + bars;

    /// <summary>Proves one command on a fresh song: saved and reopened as expected, MIDI saves, undo gives the same content.</summary>
    internal static void AssertProven(string song, Func<IEditCommand> command, string expectedBars)
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), command(), Song(expectedBars));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), command());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command());
    }

    internal static void AssertRefused(string song, IEditCommand command, string sentence)
    {
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void SetFret_ChangesAPlacedNote()
    {
        AssertProven(TwoBars, () => new SetFretCommand(Beat(0, 0), LowestString, 7), "7.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void SetFret_AddsANoteToAChordAndKeepsTheOthers()
    {
        AssertProven(TwoBars, () => new SetFretCommand(Beat(0, 0), SecondLowestString, 3), "(0.6 3.5) 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void SetFret_OnARestMakesANoteOfTheSameLength()
    {
        AssertProven(Song("r 2.6 3.6 0.6 |"), () => new SetFretCommand(Beat(0, 0), LowestString, 0), "0.6 2.6 3.6 0.6 |");
    }

    [Fact]
    public void SetFret_AcceptsTwoDigitFretsUpToTheLimit()
    {
        AssertProven(TwoBars, () => new SetFretCommand(Beat(0, 0), LowestString, 12), "12.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new SetFretCommand(Beat(0, 0), LowestString, 24), "24.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void SetFret_AboveTheLimitOrOnNoSuchStringIsRefused()
    {
        AssertRefused(TwoBars, new SetFretCommand(Beat(0, 0), LowestString, 25), "Bar 1: fret 25 cannot be played; frets go from 0 to 24.");
        AssertRefused(TwoBars, new SetFretCommand(Beat(0, 0), 7, 3), "This track has no such string.");
        AssertRefused(TwoBars, new SetFretCommand(Beat(5, 0), LowestString, 3), "There is no such beat in this song.");
    }

    [Fact]
    public void SetFret_OnADeadNote_MakesItSound_KeepsItsOtherMarks_AndUndoGivesTheXBack()
    {
        string song = Song("x.6{g pm} 2.6 3.6 0.6 |");
        var score = TestSongs.FromAlphaTex(song);

        Assert.True(new SetFretCommand(Beat(0, 0), LowestString, 7).Apply(score).Success);

        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal((7.0, false, true, true), (note.Fret, note.IsDead, note.IsPalmMute, note.IsGhost));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new SetFretCommand(Beat(0, 0), LowestString, 7));
    }

    [Fact]
    public void MoveNote_OnADeadNote_KeepsTheX()
    {
        var score = TestSongs.FromAlphaTex(Song("x.6 2.6 3.6 0.6 |"));

        Assert.True(MoveNoteCommand.ByFrets(Beat(0, 0), LowestString, 1).Apply(score).Success);

        Assert.True(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].IsDead);
    }

    [Fact]
    public void MoveNote_ChangesTheFretRaisesAndLowers()
    {
        AssertProven(TwoBars, () => MoveNoteCommand.ToFret(Beat(0, 0), LowestString, 4), "4.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => MoveNoteCommand.ByFrets(Beat(0, 1), LowestString, 1), "0.6 3.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => MoveNoteCommand.ByFrets(Beat(0, 2), LowestString, -1), "0.6 2.6 2.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void MoveNote_LoweringBelowFretZeroIsRefused()
    {
        AssertRefused(TwoBars, MoveNoteCommand.ByFrets(Beat(0, 0), LowestString, -1), "Bar 1: fret -1 cannot be played; frets go from 0 to 24.");
    }

    [Fact]
    public void MoveNote_ToAnotherStringKeepsTheNoteAndTakesTheNewFret()
    {
        // Fret 5 on the string above is the same pitch as the open lowest string.
        AssertProven(TwoBars, () => MoveNoteCommand.ToOtherString(Beat(0, 0), LowestString, SecondLowestString, 5), "5.5 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void MoveNote_ToATakenStringOrFromAnEmptyOneIsRefused()
    {
        string chord = Song("(0.6 3.5) 2.6 3.6 0.6 |");
        AssertRefused(chord, MoveNoteCommand.ToOtherString(Beat(0, 0), LowestString, SecondLowestString, 5), "String 5 already has a note on this beat.");
        AssertRefused(TwoBars, MoveNoteCommand.ByFrets(Beat(0, 0), SecondLowestString, 1), "String 5 has no note on this beat.");
    }

    [Fact]
    public void RemoveNote_TakesOneNoteOutOfAChord()
    {
        AssertProven(Song("(0.6 3.5) 2.6 3.6 0.6 |"), () => new RemoveNoteCommand(Beat(0, 0), LowestString), "3.5 2.6 3.6 0.6 |");
    }

    [Fact]
    public void RemoveNote_TheLastNoteLeavesARestOfTheSameLength()
    {
        AssertProven(TwoBars, () => new RemoveNoteCommand(Beat(0, 0), LowestString), "r 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");

        var score = TestSongs.FromAlphaTex(TwoBars);
        new RemoveNoteCommand(Beat(0, 0), LowestString).Apply(score);
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.True(beat.IsRest);
        Assert.Equal(Duration.Quarter, beat.Duration);
    }

    [Fact]
    public void RemoveNote_OfTheOnlyNoteMakesTheBarRestOnly()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 r r r |"));
        var bar = score.Tracks[0].Staves[0].Bars[0];
        Assert.False(bar.IsRestOnly);
        var command = new RemoveNoteCommand(Beat(0, 0), LowestString);

        Assert.True(command.Apply(score).Success);
        Assert.True(bar.IsRestOnly);

        command.Undo(score);
        Assert.False(score.Tracks[0].Staves[0].Bars[0].IsRestOnly);
    }

    [Fact]
    public void RemoveNote_WithNoNoteOnTheStringIsRefused()
    {
        AssertRefused(TwoBars, new RemoveNoteCommand(Beat(0, 0), SecondLowestString), "String 5 has no note on this beat.");
    }

    [Fact]
    public void AddChordNote_AddsANoteOnAFreeString()
    {
        AssertProven(TwoBars, () => new AddChordNoteCommand(Beat(0, 1), SecondLowestString, 0), "0.6 (2.6 0.5) 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void AddChordNote_OnATakenStringIsRefusedWithAPlainSentence()
    {
        AssertRefused(Song("0.3 2.6 3.6 0.6 |"), new AddChordNoteCommand(Beat(0, 0), FourthLowestString, 5), "String 3 already has a note on this beat.");
    }

    [Fact]
    public void Commands_CanBeAppliedAgainAfterUndo()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var command = new AddChordNoteCommand(Beat(0, 1), SecondLowestString, 0);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);
        var applied = EditTestHelper.SavedContent(score);
        command.Undo(score);
        Assert.True(command.Apply(score).Success);

        Assert.Equal(applied, EditTestHelper.SavedContent(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void NewNote_GetsAnIdNoOtherNoteHas()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        new AddChordNoteCommand(Beat(0, 1), SecondLowestString, 0).Apply(score);

        var ids = ScoreFacts.AllNotes(score).Select(note => note.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void TiedNotes_AreUntiedThenChanged_BothWays()
    {
        string tied = Song("3.6 -.6 0.6 0.6 |");
        AssertProven(tied, () => new SetFretCommand(Beat(0, 0), LowestString, 5), "5.6 3.6 0.6 0.6 |");
        AssertProven(tied, () => MoveNoteCommand.ByFrets(Beat(0, 1), LowestString, 1), "3.6 4.6 0.6 0.6 |");
        AssertProven(tied, () => new RemoveNoteCommand(Beat(0, 1), LowestString), "3.6 r 0.6 0.6 |");
    }

    [Fact]
    public void SetFret_IntoAnEmptyVoiceFillsTheBarAndUndoEmptiesItAgain()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 0.6 0.6 0.6 | r r r r |"));
        var bar = score.Tracks[0].Staves[0].Bars[1];
        bar.Voices[0].Beats.Clear();
        ScoreFacts.AddEmptyBeat(bar.Voices[0]);
        bar.Finish(ScoreReader.CreateAlphaTabSettings());
        Assert.True(bar.IsEmpty);
        var command = new SetFretCommand(Beat(1, 0), LowestString, 3);

        EditTestHelper.AssertSavedAs(score, command, Song("0.6 0.6 0.6 0.6 | 3.6 |"));
        Assert.False(bar.IsEmpty);

        command.Undo(score);
        Assert.True(bar.IsEmpty);
    }
}
