using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Typed notes that a bar line cuts: in Insert mode, and more notes and corrections on a beat that is held on.</summary>
[Collection(AlphaTabCollection.Name)]
public class HeldEntryTests
{
    private sealed record Setup(Score Score, EditHistory History, EditorCursor Cursor, NoteEntry Entry);

    private static Setup Start(string song, int beat, Duration length, bool inserts = false, int bar = 0)
    {
        var score = TestSongs.FromAlphaTex(song);
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, bar, beat, LowestString, 45);
        var entry = new NoteEntry(score, history, cursor) { IsInsertMode = inserts };
        // Chosen past the end of the song, where there is no beat to change.
        var place = cursor.CurrentBeat!;
        cursor.LastItem();
        cursor.NextBeat();
        Assert.True(entry.SetLength(length).Success);
        cursor.MoveTo(place, cursor.Kind, null, null);
        return new Setup(score, history, cursor, entry);
    }

    /// <summary>Each bar of the voice as its beats: the frets (a tied one with "-" in front) or "r", with the length in ticks.</summary>
    private static string Bars(Score score, int voice = 0) => string.Join(" | ", score.Tracks[0].Staves[0].Bars.Select(bar =>
        string.Join(" ", bar.Voices[voice].Beats.Select(beat =>
            (beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.OrderBy(note => note.String).Select(Fret))) + "/" + (int)beat.DisplayDuration))));

    private static string Fret(Note note) => (note.IsTieDestination ? "-" : "") + (note.Beat.Voice.Bar.Staff.IsStringed ? (int)note.Fret : (int)note.RealValue);

    private static void AssertOneUndoGivesTheSongBack(Setup start, Dictionary<string, string> before)
    {
        var after = EditTestHelper.SavedContent(start.Score);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
        start.History.Redo();
        Assert.Equal(after, EditTestHelper.SavedContent(start.Score));
    }

    [Theory]
    [InlineData("0.6 2.6 3.6 1.6 | 7.6 7.6 7.6 7.6 |", 3, Duration.Half, "0/960 2/960 3/960 5/960 | -5/960 1/960 7/960 7/960 | 7/960 7/960 r/1920")]
    [InlineData("0.6 2.6 3.6 1.6 |", 3, Duration.Half, "0/960 2/960 3/960 5/960 | -5/960 1/960 r/1920")]
    [InlineData("r.8 r.8 r.8 0.6.8 0.6.4 0.6.4 |", 3, Duration.Whole, "r/480 r/480 r/480 5/480 -5/1920 | -5/1440 0/480 0/960 0/960")]
    public void InsertMode_ANoteLongerThanTheRestOfItsBar_IsTiedOverTheBarLine_InOneUndoStep(string bars, int beat, Duration length, string expected)
    {
        var start = Start(Song(bars), beat, length, inserts: true);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.TypeFret(5);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Bars(start.Score));
        Assert.Equal(1, start.History.UndoSteps);
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Fact]
    public void InsertMode_AHeldDrumHit_IsWrittenOnEveryPiece()
    {
        var start = Start("\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 42 42 38 |", 3, Duration.Half, inserts: true);

        var result = start.Entry.EnterNote(position => new AddDrumHitCommand(position, 36));

        Assert.True(result.Success, result.Message);
        var bars = start.Score.Tracks[0].Staves[0].Bars;
        Assert.Single(bars[0].Voices[0].Beats[3].Notes);
        Assert.Single(bars[1].Voices[0].Beats[0].Notes);
        Assert.Single(bars[1].Voices[0].Beats[1].Notes);
    }

    [Theory]
    [InlineData(":4 r r r r | r.1 | r.1 |", 3, Duration.Half, "r/960 r/960 r/960 5+7+9/960 | -5+-7+-9/960 r/960 r/1920 | r/3840")]
    [InlineData(":4 r r r r | r.1 | r.1 |", 3, Duration.Whole, "r/960 r/960 r/960 5+7+9/960 | -5+-7+-9/2880 r/960 | r/3840")]
    // Over two bar lines.
    [InlineData("\\ts 2 4 :4 r r | r r | r r |", 1, Duration.Whole, "r/960 5+7+9/960 | -5+-7+-9/1920 | -5+-7+-9/960 r/960")]
    public void AChordTypedOnAHeldNote_IsHeldWithAllItsNotes_OneUndoStepForEachDigit(string bars, int beat, Duration length, string expected)
    {
        var start = Start("\\title \"T\" . " + bars, beat, length);
        Assert.True(start.Entry.TypeFret(5).Success);
        start.Cursor.StringUp();
        Assert.True(start.Entry.TypeFret(7).Success);
        start.Cursor.StringUp();
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.TypeFret(9).Success);

        Assert.Equal(expected, Bars(start.Score));
        Assert.Equal(3, start.History.UndoSteps);
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Fact]
    public void ACorrectedFret_StaysHeldOverAllItsParts()
    {
        var start = Start(Song("r r r r | r.1 | r.1 |"), 3, Duration.Half);
        Assert.True(start.Entry.TypeFret(5).Success);
        start.Cursor.StringUp();
        Assert.True(start.Entry.TypeFret(7).Success);
        start.Cursor.StringDown();
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.EnterFret(LowestString, 8).Success);

        Assert.Equal("r/960 r/960 r/960 8+7/960 | -8+-7/960 r/960 r/1920 | r/3840", Bars(start.Score));
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Fact]
    public void WhenOnlyTheBassIsHeldOn_TheBeatUnderTheCursorChangesAlone()
    {
        var start = Start(Song("r r r (5.6 7.5) | -.6 r r r |"), 3, Duration.Quarter);
        start.Cursor.StringUp();
        start.Cursor.StringUp();

        Assert.True(start.Entry.TypeFret(9).Success);

        Assert.Equal("r/960 r/960 r/960 5+7+9/960 | -5/960 r/960 r/960 r/960", Bars(start.Score));
    }

    [Fact]
    public void ADrumHitAddedToAHeldBeat_StaysWhereItWasTyped()
    {
        var start = Start("\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 r r 42 | 42 r r r |", 3, Duration.Quarter);
        HoldOn(start.Score);

        var result = start.Entry.EnterNote(position => new AddDrumHitCommand(position, 36));

        Assert.True(result.Success, result.Message);

        Assert.Single(start.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes);
    }

    [Fact]
    public void ANoteAddedToAHeldBeatOfVoiceTwo_IsHeldToo()
    {
        var start = Start(Song("r r r r | r.1 | \\voice :4 r r r 5.6 | -.6 r r r |"), 3, Duration.Quarter);
        Assert.True(start.Cursor.SetVoice(2).Success);
        start.Cursor.StringUp();

        var result = start.Entry.TypeFret(7);

        Assert.True(result.Success, result.Message);
        Assert.Equal("r/960 r/960 r/960 5+7/960 | -5+-7/960 r/960 r/960 r/960", Bars(start.Score, voice: 1));
    }

    /// <summary>Holds the first note of bar 2 from the bar before: alphaTex writes no tie on a drum hit or a note name.</summary>
    private static void HoldOn(Score score)
    {
        var bars = score.Tracks[0].Staves[0].Bars;
        bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination = true;
        BarRules.Finish(bars);
    }

    [Fact]
    public void ANoteFromTheKeyboardPane_IsHeldOnAPianoToo()
    {
        var start = Start("\\title \"T\" . \\track \"Piano\" \\instrument piano :4 r r r C4 | C4 r r r |", 3, Duration.Quarter);
        HoldOn(start.Score);

        Assert.True(start.Entry.EnterNote(position => new SetPitchCommand(position, 64, StaffPitch.ChooseString)).Success);

        Assert.Equal("r/960 r/960 r/960 60+64/960 | -60+-64/960 r/960 r/960 r/960", Bars(start.Score).Replace("64+60", "60+64").Replace("-64+-60", "-60+-64"));
    }
}
