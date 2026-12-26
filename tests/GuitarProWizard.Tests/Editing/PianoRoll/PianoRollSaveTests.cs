using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-PR-S1-23: every kind of roll edit, saved and reopened as .gp and .mid, kept in backups, marked as modified and undone after a save
/// (FR-O01, O20, BR-GG2, GG4, GG11, GG16, GG27, GG28). One case per kind of edit; each theory proves one thing for all of them.
/// </summary>
public class PianoRollSaveTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 3840;
    private const int GridStep = 240;
    private const int LowE = 40;
    private const int LowA = 45;
    private const int MiddleE = 52;

    private const string Guitar = ":4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | r r r r | r r r r |";
    private const string Gaps = ":8 0.6 r 2.6 r 3.6 r r r | 5.6 r r r r r r r |";
    private const string Drums = "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 | r r r r | r r r r |";

    /// <param name="Song">The alphaTex of the track(s).</param>
    /// <param name="Build">The command, made from the song as it is after <paramref name="Prepare"/>.</param>
    /// <param name="Prepare">Exact values or ties given to the song before the edit (not an undo step).</param>
    /// <param name="MidiLengthIsExact">False for a technique: it changes how long alphaTab plays the note (a palm mute is short), which is not an exact value.</param>
    /// <param name="MidiImportKeepsLength">False for drums: the MIDI import gives every hit its own length, so a reopened hit is as long as the importer makes it.</param>
    private sealed record Case(
        string Song, Func<RollSaveRig, IEditCommand> Build, Action<RollSaveRig>? Prepare = null, bool MidiLengthIsExact = true, bool MidiImportKeepsLength = true);

    // ----- The cases: one for each kind of roll edit -----

    private static List<RollNote> NotesOf(RollSaveRig rig) => [.. RollKeyEdits.EditedNotes(rig.Model())];

    private static List<SelectedItem> ItemsOf(RollSaveRig rig, params int[] numbers)
    {
        var notes = NotesOf(rig);
        return [.. numbers.Select(number => notes[number].Item)];
    }

    private static List<SelectedItem> AllItems(RollSaveRig rig) => [.. NotesOf(rig).Select(note => note.Item)];

    private static RollChangeCommand Done(RollOperationResult result)
    {
        Assert.False(result.IsRefused, result.Refusal);
        return result.Command!;
    }

    private static IEditCommand Done(RollInPlaceEdit edit)
    {
        Assert.NotNull(edit.Command);
        return edit.Command!;
    }

    private static RollChangeCommand Done(RollKeyEdit edit)
    {
        Assert.True(edit.Command is not null, edit.Message);
        return edit.Command!;
    }

    private static RollChangeCommand Change(IReadOnlyList<SelectedItem> removals, params RollNoteChange[] additions) =>
        new(0, 0, 0, removals, additions, "Roll edit", GridStep);

    private static RollNoteChange Moved(RollNote note, long start, int pitch) =>
        new(start, note.WrittenTicks, note.SoundTicks, pitch, note.Item, note.StringNumber);

    private static readonly NotePerformance SomeValues = new(
        Velocity: 90, OffsetTicks: 60, LengthTicks: 700, PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(240, 2048)]);

    private static readonly Dictionary<string, Case> Cases = new()
    {
        ["add"] = new(Guitar, rig => Change([], new RollNoteChange(2 * BarTicks, Quarter, Quarter, MiddleE))),
        ["add with an exact velocity"] = new(Guitar, rig => Change([], new RollNoteChange(2 * BarTicks, Quarter, Quarter, MiddleE, Velocity: 110))),
        ["add with an exact length"] = new(Guitar, rig => Change([], new RollNoteChange(2 * BarTicks, Quarter, 700, MiddleE))),
        ["move"] = new(Guitar, rig => Change(ItemsOf(rig, 1), Moved(NotesOf(rig)[1], Quarter + Eighth, LowA))),
        ["move a note that has exact values"] = new(Guitar, rig => Change(ItemsOf(rig, 1), Moved(NotesOf(rig)[1], (3 * Quarter) + Eighth, LowA)),
            rig => rig.SetValues(1, SomeValues)),
        ["move off the written grid (an exact offset)"] = new(Guitar, rig => Change(ItemsOf(rig, 2), Moved(NotesOf(rig)[2], NotesOf(rig)[2].Start + 100, LowE))),
        ["resize across a bar line"] = new(Guitar, rig => Change(ItemsOf(rig, 7),
            new RollNoteChange(NotesOf(rig)[7].Start, 2 * Quarter, 2 * Quarter, NotesOf(rig)[7].Pitch, NotesOf(rig)[7].Item, NotesOf(rig)[7].StringNumber))),
        ["delete"] = new(Guitar, rig => Change(ItemsOf(rig, 2))),
        ["velocity lane"] = new(Guitar, rig => new SetVelocitiesCommand([(NotesOf(rig)[0].Item, 96), (NotesOf(rig)[1].Item, 40)])),
        ["copy"] = new(Guitar, rig => Change([], Moved(NotesOf(rig)[0], 2 * BarTicks, NotesOf(rig)[0].Pitch))),
        ["paste"] = new(Guitar, rig => Done(RollOperations.PasteAt(rig.Model(), RollOperations.Copy(rig.Score, rig.Model(), ItemsOf(rig, 0, 1)), 2 * BarTicks))),
        ["paste notes that have exact values"] = new(Guitar, rig => Done(RollOperations.PasteAt(rig.Model(), RollOperations.Copy(rig.Score, rig.Model(), ItemsOf(rig, 1)), 2 * BarTicks)),
            rig => rig.SetValues(1, SomeValues)),
        ["duplicate"] = new(Guitar, rig => Done(RollOperations.DuplicateAfter(rig.Score, rig.Model(), ItemsOf(rig, 6, 7), Quarter))),
        ["join"] = new(Guitar, rig => Done(RollOperations.Join(rig.Score, rig.Model(), ItemsOf(rig, 4, 5)))),
        ["split"] = new(Guitar, rig => Done(RollOperations.SplitAtGrid(rig.Score, rig.Model(), ItemsOf(rig, 4), Eighth))),
        ["legato"] = new(Gaps, rig => Done(RollOperations.Legato(rig.Score, rig.Model(), ItemsOf(rig, 0, 1, 2)))),
        ["set length"] = new(Guitar, rig => Done(RollOperations.SetLength(rig.Score, rig.Model(), ItemsOf(rig, 0, 1), Eighth))),
        ["set pitch"] = new(Guitar, rig => Done(RollOperations.SetPitch(rig.Score, rig.Model(), ItemsOf(rig, 0), LowA))),
        ["chord stamp"] = new(Guitar, rig => RollChordStamp.StampEdit(rig.Score.Tracks[0].Staves[0], rig.Model(), 2 * BarTicks, Quarter, LowA, RollChordStamp.DefaultType, 0, ChordVoicing.GuitarShape, GridStep, false)!.Command),
        ["build chord"] = new(Guitar, rig => Done(RollChordStamp.BuildChordOn(rig.Score, rig.Model(), ItemsOf(rig, 0), RollChordStamp.DefaultType))),
        ["change string"] = new(Guitar, rig => Done(RollStrings.ChangeString(rig.Model(), RollStrings.ViewOf(rig.Score.Tracks[0].Staves[0]), ItemsOf(rig, 4), new RollKeyContext(0, 0, 0, false, GridStep, false), 1))),
        ["technique (palm mute)"] = new(Guitar, rig => new RollTechniqueCommand(ItemsOf(rig, 0, 1), RollTechnique.PalmMute, true), MidiLengthIsExact: false),
        ["tie"] = new(Guitar, rig => Done(RollTies.TieToNext(rig.Score, rig.Model(), ItemsOf(rig, 4)))),
        ["untie"] = new(Guitar, rig => Done(RollTies.Untie(rig.Score, rig.Model(), ItemsOf(rig, 4))), rig => Done(RollTies.TieToNext(rig.Score, rig.Model(), ItemsOf(rig, 4))).Apply(rig.Score)),
        ["move by key"] = new(Guitar, rig => Done(RollKeyEdits.MoveInPitch(rig.Model(), ItemsOf(rig, 0, 1), new RollKeyContext(0, 0, 0, false, GridStep, false), 2))),
        ["drum hit"] = new(Drums, rig => Change([], new RollNoteChange(Quarter + Eighth, GridStep, GridStep, 38)), MidiImportKeepsLength: false),
        ["drum hit removed"] = new(Drums, rig => Change(ItemsOf(rig, 1))),
        ["drum hit with an exact velocity"] = new(Drums, rig => new SetVelocitiesCommand([(NotesOf(rig)[0].Item, 120)])),
    };

    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    private static RollSaveRig Open(string name)
    {
        var testCase = Cases[name];
        var rig = new RollSaveRig(testCase.Song);
        testCase.Prepare?.Invoke(rig);
        return rig;
    }

    private static (RollSaveRig Rig, IEditCommand Command) Prepared(string name)
    {
        var rig = Open(name);
        return (rig, Cases[name].Build(rig));
    }

    // ----- Saved as .gp and reopened -----

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void GuitarProSave_KeepsTheWrittenNotes_RoundsTheExactValues_AndWarnsOnceOnlyWhenThereAreSome(string name)
    {
        var (rig, command) = Prepared(name);
        using var owner = rig;
        rig.Apply(command);
        var exact = RollSaveRig.Facts(rig.Model());
        bool hasValues = rig.HasExactValues();

        Assert.Equal("", rig.Save("song.gp", out string warning));

        Assert.Equal(hasValues ? 1 : 0, RollSaveRig.Count(warning, RollSaveRig.RoundingWarningStart));
        Assert.Equal(!hasValues, warning.Length == 0);
        Assert.True(!hasValues || warning.EndsWith("A MIDI file keeps them exact.", StringComparison.Ordinal), warning);
        Assert.Equal(exact, RollSaveRig.Facts(rig.Model()));
        Assert.Equal(hasValues, rig.HasExactValues());

        var written = RollSaveRig.Facts(RollModel.Build(rig.Open("song.gp").Score, 0, 0));
        var expected = exact.Select(fact => (fact.WrittenStart, fact.WrittenTicks, fact.Pitch, Velocity: RollSaveRig.DynamicVelocity(fact.Velocity))).OrderBy(fact => fact.WrittenStart).ThenBy(fact => fact.Pitch);
        var reopened = written.Select(fact => (fact.WrittenStart, fact.WrittenTicks, fact.Pitch, fact.Velocity)).OrderBy(fact => fact.WrittenStart).ThenBy(fact => fact.Pitch);
        Assert.Equal(expected, reopened);
        Assert.All(written, fact => Assert.Equal(fact.WrittenStart, fact.Start));
        Assert.All(written, fact => Assert.Equal(fact.WrittenTicks, fact.SoundTicks));
    }

    // ----- Saved as .mid and reopened -----

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void MidiSave_KeepsTheExactStartLengthAndVelocityOfEveryNote(string name)
    {
        var (rig, command) = Prepared(name);
        using var owner = rig;
        rig.Apply(command);
        var exact = RollSaveRig.Facts(rig.Model());

        Assert.Equal("", rig.Save("song.mid", out string warning));

        // The notes are exact, so only a mark that a MIDI file has no place for is named.
        string expectedWarning = name == "technique (palm mute)"
            ? "A MIDI file does not hold: palm mute (2). Use Save as with Guitar Pro (.gp) to keep them."
            : "";
        Assert.Equal(expectedWarning, warning);
        var expected = exact.Select(fact => new MidiFact(fact.Start, fact.Pitch, fact.SoundTicks, fact.Velocity)).ToList();
        var played = RollSaveRig.MidiNotes(File.ReadAllBytes(Path.Combine(rig.FolderPath, "song.mid")));
        if (Cases[name].MidiLengthIsExact)
        {
            Assert.Equal(expected, played);
            return;
        }

        Assert.Equal(expected.Select(fact => (fact.Time, fact.Pitch, fact.Velocity)), played.Select(fact => (fact.Time, fact.Pitch, fact.Velocity)));
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void MidiSave_OpenedAgainInTheEditor_ShowsTheSameNotesInTheRoll(string name)
    {
        var (rig, command) = Prepared(name);
        using var owner = rig;
        rig.Apply(command);
        var exact = RollSaveRig.Facts(rig.Model());
        Assert.Equal("", rig.Save("song.mid", out _));

        var reopened = RollSaveRig.Facts(RollModel.Build(rig.Open("song.mid").Score, 0, 0));

        var testCase = Cases[name];
        bool compareLength = testCase.MidiLengthIsExact && testCase.MidiImportKeepsLength;
        var wanted = exact.Select(fact => (fact.Start, SoundTicks: compareLength ? fact.SoundTicks : 0, fact.Pitch, fact.Velocity));
        Assert.Equal(wanted, reopened.Select(fact => (fact.Start, SoundTicks: compareLength ? fact.SoundTicks : 0, fact.Pitch, fact.Velocity)));
    }

    // ----- Modified mark, save and undo, backups -----

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void ARollEdit_MarksTheSongModified_ASaveClearsIt_AndUndoAfterTheSaveRestoresTheSongExactly(string name)
    {
        var (rig, command) = Prepared(name);
        using var owner = rig;
        var history = rig.Screen.History;
        var before = EditTestHelper.SavedContent(rig.Score);
        Assert.False(history.IsModified);

        rig.Apply(command);
        var edited = EditTestHelper.SavedContent(rig.Score);

        Assert.True(history.IsModified);
        Assert.Equal(1, history.UndoSteps);
        Assert.True(EditorBackups.IsDue(false, history.IsModified, true));

        Assert.Equal("", rig.Save("song.gp", out _));
        history.MarkSaved();
        Assert.False(history.IsModified);
        Assert.False(EditorBackups.IsDue(false, history.IsModified, true));

        Assert.True(rig.Screen.Undo().Success);
        Assert.True(history.IsModified);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Score));

        Assert.True(rig.Screen.Redo().Success);
        Assert.False(history.IsModified);
        Assert.Equal(edited, EditTestHelper.SavedContent(rig.Score));
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void ABackupCopy_HoldsTheRollEdit_AndItsExactValues(string name)
    {
        var (rig, command) = Prepared(name);
        using var owner = rig;
        rig.Apply(command);
        var exact = RollSaveRig.Facts(rig.Model());
        var backups = new EditorBackups(Path.Combine(rig.FolderPath, "backups"), isDemo: false);
        var info = new BackupInfo(Path.Combine(rig.FolderPath, "song.gp"), "", "song.gp");

        Assert.Equal("", backups.Write(info, rig.Score));
        var restored = EditorBackups.Restore(backups.LeftOver().Single(), rig.FolderPath, rig.FolderPath).Song;

        Assert.NotNull(restored);
        Assert.Equal(exact, RollSaveRig.Facts(RollModel.Build(restored.Score, 0, 0)));
        Assert.Equal(rig.HasExactValues(), RollSaveRig.HasExactValues(restored.Score));
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void UndoAndRedoOfARollEdit_AreOneStepEach_AndRedoRepeatsTheEdit(string name)
    {
        var (rig, command) = Prepared(name);
        using var owner = rig;

        EditTestHelper.AssertRedoRepeatsApply(rig.Score, command);
    }
}
