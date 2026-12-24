using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A held note keeps its length when the edit does not ask for another one: only its pitch or string changes, or the passage is moved, pasted or recorded.</summary>
public class RollHeldNoteTests
{
    private const int Bar = 3840;

    // A half note E2 (40) in the bass, under two quarters F3 (53) and G3 (55).
    private const string HeldBass = "(0.6 3.4) (-.6 5.4) r r | r |";
    private const string BassTrack = "\\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 r r r r |";

    [Fact]
    public void UpOnAHeldNote_KeepsItsLength()
    {
        var screen = Screen(":4 " + HeldBass);

        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInPitch(ModelOf(screen), [ItemOf(screen, 40)], Keys, 1).Command);

        Assert.Equal("0+960:41,53 960+960:~41,55 1920+960:r 2880+960:r", Ties(screen.Score));
    }

    [Fact]
    public void SelectAllThenUp_KeepsTheHeldNote()
    {
        var screen = Screen(":4 " + HeldBass);

        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInPitch(ModelOf(screen), AllItems(screen), Keys, 1).Command);

        Assert.Equal("0+960:41,54 960+960:~41,56 1920+960:r 2880+960:r", Ties(screen.Score));
    }

    [Fact]
    public void AHeldNoteMovedToAnotherString_KeepsItsLength()
    {
        var screen = Screen(":4 (0.5 3.4) (-.5 5.4) r r | r |");
        var model = ModelOf(screen);
        var strings = RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0]);

        ApplyAndCheckUndo(screen, RollStrings.MoveToString(model, strings, [ItemOf(screen, 45)], Keys, 1).Command);

        Assert.Equal("0+960:45,53 960+960:~45,55 1920+960:r 2880+960:r", Ties(screen.Score));
        var bass = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(2).Select(beat => beat.Notes.Single(note => (int)note.RealValue == 45));
        Assert.All(bass, note => Assert.Equal((1, 5), ((int)note.String, (int)note.Fret)));
    }

    [Fact]
    public void AHeldPassageMovedByABeat_StaysHeld()
    {
        var screen = Screen(":4 " + HeldBass);

        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInTime(ModelOf(screen), AllItems(screen), Keys, 1, byBeat: true).Command);

        Assert.Equal("0+960:r 960+960:40,53 1920+960:~40,55 2880+960:r", Ties(screen.Score));
    }

    [Fact]
    public void AHeldPassagePasted_StaysHeld()
    {
        var screen = Screen(":4 " + HeldBass);
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), AllItems(screen));

        ApplyAndCheckUndo(screen, RollOperations.PasteAt(ModelOf(screen), copied, Bar, stepTicks: 240).Command);

        Assert.Equal("0+960:40,53 960+960:~40,55 1920+960:r 2880+960:r", Ties(screen.Score));
        Assert.Equal("0+960:40,53 960+960:~40,55 1920+1920:r", Ties(screen.Score, 1));
    }

    [Fact]
    public void TheSameBassPastedIntoAHeldOne_ShortensTheOldOneOnlyThere()
    {
        var screen = Screen(":4 (0.6 3.4) (-.6 5.4) (-.6 3.4) (-.6 5.4) | r r r r |");
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), [ItemOf(screen, 40)]);

        ApplyAndCheckUndo(screen, RollOperations.PasteAt(ModelOf(screen), copied, 1920, stepTicks: 240).Command);

        Assert.Equal(1920, ModelOf(screen).NotesInBar(0).First(note => note.Pitch == 40).WrittenTicks);
    }

    [Fact]
    public void JoinedNotes_StayHeldOverTheNoteBetweenThem()
    {
        var screen = Screen(":4 (3.5 5.3) (-.5 7.3) 3.5 r |");
        var items = ModelOf(screen).NotesInBar(0).Where(note => note.Pitch == 48).Select(note => note.Item).ToList();

        ApplyAndCheckUndo(screen, RollOperations.Join(screen.Score, ModelOf(screen), items).Command);

        Assert.Equal("0+960:48,60 960+960:~48,62 1920+960:~48 2880+960:r", Ties(screen.Score));
    }

    // ----- Recorded takes -----

    private static RecordedNote Played(int pitch, long start, int length, long writtenStart, int writtenLength) =>
        new(pitch, 90, start, length, writtenStart, writtenLength);

    private static void Record(EditorScreen screen, params RecordedNote[] notes) =>
        ApplyAndCheckUndo(screen, new RollRecordTakeCommand(0, 0, 0, new RollTake(0, Bar, notes, []), 240));

    [Fact]
    public void ATakeWithAHeldBass_KeepsTheBass_AlsoWhenLetGoABitEarly()
    {
        var screen = Screen(":4 r r r r |");

        Record(screen, Played(40, 0, 1850, 0, 1920), Played(53, 0, 960, 0, 960), Played(55, 960, 960, 960, 960));

        Assert.Equal("0+960:40,53 960+960:~40,55 1920+1920:r", Ties(screen.Score));
    }

    [Fact]
    public void ALegatoTake_CutsTheShortOverlap()
    {
        var screen = Screen(BassTrack);

        Record(screen, Played(29, 0, 610, 0, 720), Played(31, 480, 480, 480, 480));

        Assert.Equal("0+480:29 480+480:31 960+960:r 1920+1920:r", Ties(screen.Score));
    }

    [Fact]
    public void ANoteThatFitsOnlyTheStringOfAHeldNote_EndsTheHeldNoteThere()
    {
        var screen = Screen(BassTrack);

        Record(screen, Played(29, 0, 3840, 0, 3840), Played(31, 960, 960, 960, 960));

        Assert.Equal("0+960:29 960+960:31 1920+1920:r", Ties(screen.Score));
    }
}
