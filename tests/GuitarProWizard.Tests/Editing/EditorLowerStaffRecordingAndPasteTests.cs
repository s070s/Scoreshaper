using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;
using static GuitarProWizard.Tests.Editing.LowerStaffSongs;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C09-006, part B: recording, step entry and Paste go to the staff of the cursor.</summary>
public class EditorLowerStaffRecordingAndPasteTests
{
    private const double ClockAtStart = 1000;
    private const double CountInMilliseconds = 2000;
    private const double FirstBeatClock = ClockAtStart + CountInMilliseconds;
    private const int LowA = 45;

    private static List<SelectedItem> BarOf(int staff, int track = 0) =>
        [.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(track, staff, 0, 0, beat), null))];

    private static void CopyAndPasteAtTheCursor(EditorScreen screen, List<SelectedItem> items)
    {
        var copied = ClipboardContent.Copy(screen.Score, items, out string problem);
        Assert.Equal("", problem);
        var result = screen.Apply(new PasteCommand(copied!, screen.Cursor.Position!));
        Assert.True(result.Success, result.Message);
    }

    private static void AssertUndoGivesBack(EditorScreen screen, Dictionary<string, string> before)
    {
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TwoCopiedStaves_AreRefusedForATrackWithOneStaff_InWordsThatSaySo()
    {
        var screen = OpenPiano(Piano + " \\track \"Solo\" \\instrument 0 :4 c5 c5 c5 c5 | r.1 |");
        var before = EditTestHelper.SavedContent(screen.Score);
        var copied = ClipboardContent.Copy(screen.Score, [.. BarOf(Upper), .. BarOf(Lower)], out _);

        var result = screen.Apply(new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0)));

        Assert.False(result.Success);
        Assert.Equal("The copied music has two staves, but the track Solo has one. Copy one staff only, or paste into a track with two staves.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TheLowerStaffOfAFurtherTrack_IsRefusedForATrackWithOneStaff()
    {
        var source = Open(TestSongs.FromAlphaTex("\\title \"P\" . \\track \"Solo\" \\instrument 73 :4 c5 c5 c5 c5 | \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 |"));
        var screen = Open(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Solo\" \\instrument 73 :4 c5 c5 c5 c5 | \\track \"Flute\" \\instrument 73 :4 c5 c5 c5 c5 |"));
        Assert.True(new SetStavesCommand(1, true).Apply(source.Score).Success);
        var copied = ClipboardContent.Copy(source.Score, [.. BarOf(Upper), .. BarOf(Lower, track: 1)], out string problem);
        Assert.Equal("", problem);

        var result = screen.Apply(new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 0)));

        Assert.False(result.Success);
        Assert.Equal("The copied music is from the lower staff, but the track Flute has only one staff. "
            + "Copy from the upper staff, or paste into a track with two staves.", result.Message);
    }

    [Fact]
    public void ATakeRecordedFromTheLowerStaff_ChangesOnlyTheLowerStaff_AndUndoGivesTheSongBack()
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen);
        var target = MidiKeyEntry.TargetFor(screen);
        Assert.Equal(Lower, target.StaffIndex);
        var session = new RollRecordingSession();
        session.Start(RollTempoMap.From(screen.Score, RollTimeMap.From(screen.Score)), 0, 0, -CountInMilliseconds, ClockAtStart, 100, target, 0, RollTidying.Light);

        session.Feed(MidiInputEvent.NoteOn(LowA, 90, FirstBeatClock));
        session.Feed(MidiInputEvent.NoteOff(LowA, FirstBeatClock + 450));
        var result = session.Stop(FirstBeatClock + 1900);
        var applied = screen.Apply(result.CommandIn(screen.Score).Command!);

        Assert.True(applied.Success, applied.Message);
        Assert.StartsWith("45", Notes(screen, Lower, 0));
        Assert.Equal("72 - 64 -", Notes(screen, Upper, 0));
        AssertUndoGivesBack(screen, before);
    }

    [Fact]
    public void AStepEntryChord_GoesToTheLowerStaff_AndUndoGivesTheSongBack()
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen);

        var result = MidiKeyEntry.EnterChord(screen, [new PlayedKey(LowA, 90)]);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("45", Notes(screen, Lower, 0));
        Assert.Equal("72 - 64 -", Notes(screen, Upper, 0));
        AssertUndoGivesBack(screen, before);
    }

    [Fact]
    public void ABarCopiedFromTheUpperStaff_IsPastedIntoTheStaffOfTheCursor()
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen, 1, 0);

        CopyAndPasteAtTheCursor(screen, BarOf(Upper));

        Assert.Equal("72 - 64 -", Notes(screen, Lower, 1));
        Assert.Equal("72 - 64 -", Notes(screen, Upper, 1));
        Assert.Equal("72 - 64 -", Notes(screen, Upper, 0));
        AssertUndoGivesBack(screen, before);
    }

    [Fact]
    public void ABarCopiedFromTheLowerStaff_IsPastedIntoTheUpperStaffWhenTheCursorIsThere()
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Cursor.GoToBar(1);

        CopyAndPasteAtTheCursor(screen, BarOf(Lower));

        Assert.Equal("- 48 - 43", Notes(screen, Upper, 1));
        Assert.Equal("- 48 - 43", Notes(screen, Lower, 1));
        AssertUndoGivesBack(screen, before);
    }

    [Fact]
    public void ABarCopiedFromTheLowerStaff_IsPastedIntoATrackWithOneStaff_WithItsPitches()
    {
        var screen = OpenPiano(Piano + " \\track \"Flute\" \\instrument 73 :4 r r r r | r r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);
        var copied = ClipboardContent.Copy(screen.Score, BarOf(Lower), out string problem);
        Assert.Equal("", problem);

        var result = screen.Apply(new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0)));

        Assert.True(result.Success, result.Message);
        Assert.Equal("- 48 - 43", Notes(screen, Upper, 0, track: 1));
        AssertUndoGivesBack(screen, before);
    }

    [Fact]
    public void BothStaves_PastedWithTheCursorInTheLowerStaff_FillBothAgain()
    {
        var screen = OpenPiano("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | r r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen, 1, 0);

        CopyAndPasteAtTheCursor(screen, [.. BarOf(Upper), .. BarOf(Lower)]);

        Assert.Equal("72 - 64 -", Notes(screen, Upper, 1));
        Assert.Equal("- 48 - 43", Notes(screen, Lower, 1));
        AssertUndoGivesBack(screen, before);
    }

    [Fact]
    public void AFurtherCopiedTrack_KeepsItsStaff()
    {
        var screen = OpenPiano("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | r r r r | \\track \"Organ\" \\instrument 16 :4 d4 d4 d4 d4 | r r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen, 1, 0);

        CopyAndPasteAtTheCursor(screen, [.. BarOf(Upper), .. BarOf(Upper, track: 1)]);

        Assert.Equal("72 - 64 -", Notes(screen, Lower, 1));
        Assert.Equal("62 62 62 62", Notes(screen, Upper, 1, track: 1));
        AssertUndoGivesBack(screen, before);
    }
}
