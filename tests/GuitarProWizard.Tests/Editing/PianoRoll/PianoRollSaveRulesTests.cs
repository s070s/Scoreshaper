using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-PR-S1-23: the rules of saving behind the roll (BR-GG1 to GG40, FR-O01 to O20) that are not "one more kind of edit": the one rounding warning and its
/// words, what the Demo and a read-only file do, what a MIDI save writes besides the notes, and the pitch wheel of overlapping notes.
/// </summary>
public class PianoRollSaveRulesTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 3840;
    private const int WheelCentre = 8192;
    private const int MiddleE = 52;
    private const int Bar = 0;
    private const string TwoBars = ":4 0.6 2.6 3.6 0.6 | 5.6 r r r |";
    private const string DemoMessageStart = "The Demo does not save songs.";

    private static RollChangeCommand Change(IReadOnlyList<SelectedItem> removals, params RollNoteChange[] additions) =>
        new(0, 0, 0, removals, additions, "Roll edit", 240);

    private static List<(long Time, int Value)> WheelOf(byte[] midi) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, (int)((PitchBendEvent)timed.Event).PitchValue))];

    private static byte[] MidiOf(RollSaveRig rig, string fileName = "song.mid")
    {
        Assert.Equal("", rig.Save(fileName, out _));
        return File.ReadAllBytes(Path.Combine(rig.FolderPath, fileName));
    }

    // ----- The one rounding warning (BR-GG2, GG8, GG9, GG18, FR-O01, FR-O20) -----

    [Fact]
    public void GuitarProSave_NamesEveryKindOfExactValue_InOneSentence()
    {
        using var rig = new RollSaveRig(TwoBars);
        rig.SetValues(0, new NotePerformance(Velocity: 90));
        rig.SetValues(1, new NotePerformance(OffsetTicks: 60));
        rig.SetValues(2, new NotePerformance(LengthTicks: 2000));
        rig.SetValues(3, new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 2048)], Keyswitch: 24));
        rig.SetValues(4, new NotePerformance(LengthTicks: 300));

        Assert.Equal("", rig.Save("song.gp", out string warning));

        Assert.Equal(
            "Guitar Pro cannot hold the exact MIDI values, so they were rounded: velocity became dynamics (1 note), pitch wheel became bend or vibrato (1 note), "
            + "longer sound became let ring (1 note), sound length dropped (1 note), timing offset dropped (1 note), keyswitch dropped (1 note). A MIDI file keeps them exact.",
            warning);
    }

    [Fact]
    public void GuitarProSave_WithoutExactValues_SaysNothing_AndASecondSaveWarnsOnceAgain()
    {
        using var plain = new RollSaveRig(TwoBars);
        Assert.Equal("", plain.Save("plain.gp", out string none));
        Assert.Equal("", none);

        using var rig = new RollSaveRig(TwoBars);
        rig.Apply(new SetVelocitiesCommand([(RollKeyEdits.EditedNotes(rig.Model())[0].Item, 100)]));
        Assert.Equal("", rig.Save("first.gp", out string first));
        Assert.Equal("", rig.Save("second.gp", out string second));

        Assert.Equal(first, second);
        Assert.Equal(1, RollSaveRig.Count(second, RollSaveRig.RoundingWarningStart));
    }

    [Fact]
    public void RoundingWarning_BeforeTheSave_IsTheSameSentence_AndChangesNothing()
    {
        using var rig = new RollSaveRig(TwoBars);
        rig.SetValues(0, new NotePerformance(Velocity: 90, OffsetTicks: 30));
        var before = EditTestHelper.SavedContent(rig.Score);

        string preview = NotePerformances.RoundingWarning(rig.Score);
        Assert.Equal("", rig.Save("song.gp", out string warning));

        Assert.Equal(warning, preview);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Score));
        using var plain = new RollSaveRig(TwoBars);
        Assert.Equal("", NotePerformances.RoundingWarning(plain.Score));
    }

    [Fact]
    public void ASongOpenedFromGuitarPro_HasNoExactValues_UntilTheRollGivesThem()
    {
        using var rig = new RollSaveRig(TwoBars);
        Assert.Equal("", rig.Save("song.gp", out _));
        var opened = rig.Open("song.gp");
        Assert.False(RollSaveRig.HasExactValues(opened.Score));
        var screen = new EditorScreen(opened);

        Assert.True(screen.Apply(new SetVelocitiesCommand([(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0))[0].Item, 100)])).Success);

        Assert.True(RollSaveRig.HasExactValues(screen.Score));
    }

    [Fact]
    public void GuitarProSave_GivesANewNoteTheDynamicNearestItsVelocity()
    {
        using var rig = new RollSaveRig(TwoBars);
        rig.Apply(Change([], new RollNoteChange(2 * BarTicks - Quarter, Quarter, Quarter, MiddleE, Velocity: 40)));

        Assert.Equal("", rig.Save("song.gp", out _));

        var added = RollSaveRig.Facts(RollModel.Build(rig.Open("song.gp").Score, 0, 0)).Single(fact => fact.WrittenStart == 2 * BarTicks - Quarter);
        Assert.Equal(RollSaveRig.DynamicVelocity(40), added.Velocity);
        Assert.Equal(47, added.Velocity);
    }

    // ----- Values that are not allowed (BR-GG38, GG39, GG40) -----

    [Theory]
    [InlineData(0, 1)]
    [InlineData(128, 127)]
    public void AVelocityOutsideOneTo127_IsRefusedWhenTyped_AndKeptInsideTheRangeByTheLane(int velocity, int kept)
    {
        using var rig = new RollSaveRig(TwoBars);
        var before = EditTestHelper.SavedContent(rig.Score);
        var note = RollKeyEdits.EditedNotes(rig.Model())[0];

        var added = rig.Screen.Apply(Change([], new RollNoteChange(2 * BarTicks - Quarter, Quarter, Quarter, MiddleE, Velocity: velocity)));
        string typed = RollLane.TypedVelocity([note.Item], velocity, out var typedCommand);

        Assert.False(added.Success);
        Assert.NotEqual("", typed);
        Assert.Null(typedCommand);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Score));
        Assert.False(rig.Screen.History.IsModified);
        Assert.Throws<ArgumentOutOfRangeException>(() => NotePerformances.Set(rig.Score.Tracks[0].Staves[0].Bars[Bar].Voices[0].Beats[0].Notes[0], new NotePerformance(Velocity: velocity)));

        // A drag in the velocity lane can go past the ends of the lane: the velocity stops at 1 or 127, never 0 (BR-GG38).
        Assert.True(rig.Screen.Apply(new SetVelocitiesCommand([(note.Item, velocity)])).Success);
        Assert.Equal(kept, RollKeyEdits.EditedNotes(rig.Model())[0].Velocity);
    }

    [Fact]
    public void ANoteOfOneTick_IsTheShortestThatSaves_AndZeroTicksIsNeverWritten()
    {
        using var rig = new RollSaveRig(TwoBars);
        var shortest = rig.Screen.Apply(Change([], new RollNoteChange(2 * BarTicks - Quarter, 240, 1, MiddleE)));

        Assert.True(shortest.Success, shortest.Message);
        var added = RollSaveRig.Facts(rig.Model()).Single(fact => fact.WrittenStart == 2 * BarTicks - Quarter);
        Assert.Equal(1, added.SoundTicks);
        Assert.Equal("", rig.Save("song.mid", out _));
        Assert.Contains(RollSaveRig.MidiNotes(File.ReadAllBytes(Path.Combine(rig.FolderPath, "song.mid"))), note => note.Time == added.Start && note.Length == 1);

        var empty = rig.Screen.Apply(Change([], new RollNoteChange(0, 240, 0, MiddleE + 1)));
        foreach (var fact in RollSaveRig.Facts(rig.Model()))
        {
            Assert.True(fact.SoundTicks >= 1, "a note never has a sound length below one tick");
        }

        Assert.True(empty.Success || empty.Message.Length > 0);
    }

    // ----- MIDI saves (BR-GG4, GG6, GG15, GG35 to GG37, FR-O06) -----

    [Fact]
    public void MidiSave_IsType1With960TicksPerQuarter_AndTheSongsTrackNames()
    {
        using var rig = new RollSaveRig("\\track \"Lead\" :4 0.6 2.6 3.6 0.6 | r r r r | \\track \"Bass\" :4 0.6 0.6 0.6 0.6 | r r r r |");
        rig.Apply(Change([], new RollNoteChange(BarTicks, Quarter, Quarter, MiddleE)));

        var file = MidiFile.Read(new MemoryStream(MidiOf(rig)));

        Assert.Equal(MidiFileFormat.MultiTrack, file.OriginalFormat);
        Assert.Equal(960, ((TicksPerQuarterNoteTimeDivision)file.TimeDivision).TicksPerQuarterNote);
        var names = file.GetTrackChunks().SelectMany(chunk => chunk.Events.OfType<SequenceTrackNameEvent>()).Select(name => name.Text).ToList();
        Assert.Contains("Lead", names);
        Assert.Contains("Bass", names);
    }

    [Fact]
    public void MidiSave_WritesRepeatsOut_EachPassWithTheRollsExactVelocity()
    {
        using var rig = new RollSaveRig(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 |");
        var note = RollKeyEdits.EditedNotes(rig.Model()).First(candidate => candidate.Start == BarTicks);
        rig.Apply(new SetVelocitiesCommand([(note.Item, 99)]));

        var loud = RollSaveRig.MidiNotes(MidiOf(rig)).Where(played => played.Velocity == 99).ToList();

        Assert.Equal([BarTicks, 2 * BarTicks + BarTicks], loud.Select(played => played.Time));
    }

    [Fact]
    public void MidiSave_KeepsTheWholePitchCurveOfAMovedNote()
    {
        using var rig = new RollSaveRig(TwoBars);
        rig.SetValues(1, new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(240, 2048)]));
        var note = RollKeyEdits.EditedNotes(rig.Model())[1];
        long newStart = BarTicks + Quarter;
        rig.Apply(Change([note.Item], new RollNoteChange(newStart, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, note.StringNumber)));

        var wheel = WheelOf(MidiOf(rig));

        Assert.Contains((newStart, WheelCentre), wheel);
        Assert.Contains((newStart + 240, WheelCentre + 2048), wheel);
        Assert.Contains((newStart + Quarter - 1, WheelCentre), wheel);
        Assert.DoesNotContain(wheel, point => point.Time is > Quarter and < BarTicks && point.Value != WheelCentre);
    }

    [Fact]
    public void MidiSave_WritesEveryPointOfALongPitchCurve()
    {
        using var rig = new RollSaveRig(TwoBars);
        var points = Enumerable.Range(0, 300).Select(index => new PitchWheelPoint(index * 3, (index * 20) - 3000)).ToList();
        rig.SetValues(0, new NotePerformance(PitchWheel: points));
        rig.Apply(new SetVelocitiesCommand([(RollKeyEdits.EditedNotes(rig.Model())[0].Item, 80)]));

        var wheel = WheelOf(MidiOf(rig));

        Assert.All(points, point => Assert.Contains((point.Tick + 0L, point.Value + WheelCentre), wheel));
        Assert.Contains((points[^1].Tick + 0L, points[^1].Value + WheelCentre), wheel);
        Assert.True(wheel.Count >= points.Count + 1);
    }

    [Fact]
    public void MidiSave_WritesABendOfAMovedNoteAsPitchWheel_FromTheNewPlace()
    {
        using var rig = new RollSaveRig(":4 3.3{b (0 4)} r r r | r r r r |");
        var note = RollKeyEdits.EditedNotes(rig.Model())[0];
        rig.Apply(Change([note.Item], new RollNoteChange(Quarter, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, note.StringNumber)));

        var wheel = WheelOf(MidiOf(rig));

        Assert.Contains(wheel, point => point.Value > WheelCentre);
        Assert.All(wheel.Where(point => point.Value != WheelCentre), point => Assert.InRange(point.Time, Quarter, 2 * Quarter));
    }

    [Fact]
    public void MidiSave_OfOverlappingBentNotes_LetsTheNewestNoteHaveTheWheel()
    {
        using var rig = new RollSaveRig(":4 0.6 2.6 r r |");
        rig.SetValues(0, new NotePerformance(LengthTicks: 1440, PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(1000, 3000)]));
        rig.SetValues(1, new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 1000), new PitchWheelPoint(240, 2000)]));
        rig.Apply(new SetVelocitiesCommand([(RollKeyEdits.EditedNotes(rig.Model())[0].Item, 80)]));

        var wheel = WheelOf(MidiOf(rig));

        var afterNewest = wheel.Where(point => point.Time >= Quarter).ToList();
        var line = Enumerable.Range(0, 25).Select(step => ((long)Quarter + (10 * step), WheelCentre + 1000 + (int)Math.Round(1000 * step / 24.0, MidpointRounding.AwayFromZero)));
        Assert.Equal([(Quarter, WheelCentre), .. line, (2 * Quarter - 1, WheelCentre)], afterNewest);

        // Before it, the older note follows its own line (3 wheel steps a tick) until the newest one starts.
        var older = wheel.Where(point => point.Time < Quarter).ToList();
        Assert.All(older, point => Assert.InRange(point.Value - WheelCentre - (3 * point.Time), -1, 1));
        Assert.Contains(older, point => point.Value > WheelCentre + 2800);
    }

    // ----- Nothing is saved by itself, the Demo, a read-only file (BR-GG10, GG24, GG30) -----

    [Fact]
    public void TheDemo_NeverSavesARollEdit_SaysSo_AndKeepsTheEditUntilClose()
    {
        using var rig = new RollSaveRig(TwoBars);
        rig.Apply(Change([], new RollNoteChange(2 * BarTicks - Quarter, Quarter, Quarter, MiddleE)));
        string target = Path.Combine(rig.FolderPath, "song.gp");

        string message = RollSaveRig.Saver(isDemo: true).Save(rig.Score, target, null, out string warning);

        Assert.StartsWith(DemoMessageStart, message);
        Assert.Equal("", warning);
        Assert.False(File.Exists(target));
        Assert.Equal(SaveStep.Blocked, EditorSaving.StepFor(target, isDemo: true));
        Assert.True(rig.Screen.History.IsModified);
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        Assert.Contains("The Demo Editor does not save", EditorSaving.DemoLine);
    }

    [Fact]
    public void TheDemo_KeepsNoBackupCopyOfARollEdit()
    {
        using var rig = new RollSaveRig(TwoBars);
        rig.Apply(Change([], new RollNoteChange(2 * BarTicks - Quarter, Quarter, Quarter, MiddleE)));
        string folder = Path.Combine(rig.FolderPath, "backups");
        var backups = new EditorBackups(folder, isDemo: true);

        Assert.Equal("", backups.Write(new BackupInfo("", "id", "Untitled"), rig.Score));

        Assert.False(Directory.Exists(folder));
        Assert.Empty(backups.LeftOver());
        Assert.False(EditorBackups.IsDue(demoEdition: true, hasUnsavedChanges: true, changedSinceBackup: true));
    }

    [Fact]
    public void ARollEdit_IsNeverSavedByItself_OnlyAskedFor()
    {
        using var rig = new RollSaveRig(TwoBars);
        string target = Path.Combine(rig.FolderPath, "song.gp");
        Assert.Equal("", rig.Save("song.gp", out _));
        var before = File.ReadAllBytes(target);

        rig.Apply(new SetVelocitiesCommand([(RollKeyEdits.EditedNotes(rig.Model())[0].Item, 100)]));
        rig.Screen.Undo();
        rig.Screen.Redo();

        Assert.Equal(before, File.ReadAllBytes(target));
        Assert.Equal(SaveStep.AskSaveOver, EditorSaving.StepFor(target, isDemo: false));
        Assert.Equal(".gp", Path.GetExtension(EditorSaving.SuggestedName(target, "T", isCopy: false)));
        Assert.Equal([".gp", ".mid"], EditorSaving.SaveEndings);
    }

    [Fact]
    public void AReadOnlyFile_GivesTheUsualMessage_AndTheEditStays()
    {
        using var rig = new RollSaveRig(TwoBars);
        rig.Apply(Change([], new RollNoteChange(2 * BarTicks - Quarter, Quarter, Quarter, MiddleE)));
        string target = Path.Combine(rig.FolderPath, "song.gp");
        File.WriteAllText(target, "old song");
        File.SetAttributes(target, FileAttributes.ReadOnly);
        try
        {
            string message = RollSaveRig.Saver().Save(rig.Score, target);

            Assert.Contains("cannot be replaced", message);
            Assert.Equal("old song", File.ReadAllText(target));
            Assert.True(rig.Screen.History.IsModified);
        }
        finally
        {
            File.SetAttributes(target, FileAttributes.Normal);
        }
    }

    // ----- Copying between songs (BR-GG12) -----

    [Fact]
    public void ACopiedNote_KeepsItsExactValues_WhenPastedIntoAnotherSong()
    {
        using var source = new RollSaveRig(TwoBars);
        source.SetValues(1, new NotePerformance(Velocity: 90, LengthTicks: 700));
        var clipboard = RollOperations.Copy(source.Score, source.Model(), [RollKeyEdits.EditedNotes(source.Model())[1].Item]);
        using var target = new RollSaveRig(TwoBars);

        var pasted = RollOperations.PasteAt(target.Model(), clipboard, 2 * BarTicks - Quarter);
        Assert.False(pasted.IsRefused, pasted.Refusal);
        target.Apply(pasted.Command!);

        var note = RollSaveRig.Facts(target.Model()).Single(fact => fact.WrittenStart == 2 * BarTicks - Quarter);
        Assert.Equal(90, note.Velocity);
        Assert.Equal(700, note.SoundTicks);
    }
}
