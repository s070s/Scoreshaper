using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What the velocity tools' tests share: a four-note song with known velocities, and reading the values back from the song and from saved files.</summary>
internal static class VelocityTestSong
{
    public const string Tex = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";

    public static readonly int[] Start = [20, 64, 100, 120];

    /// <summary>A song whose first bar holds notes of the velocities in <see cref="Start"/> (the second bar has none of its own).</summary>
    public static Score Make()
    {
        var score = TestSongs.FromAlphaTex(Tex);
        var notes = ScoreFacts.AllNotes(score).Take(Start.Length).ToList();
        for (int index = 0; index < notes.Count; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(Velocity: Start[index], OffsetTicks: 7));
        }

        return score;
    }

    public static List<SelectedItem> FirstBar() => [.. Enumerable.Range(0, Start.Length).Select(beat => new SelectedItem(Beat(0, beat), null))];

    public static int[] Velocities(Score score, int count = 4) => [.. ScoreFacts.AllNotes(score).Take(count).Select(NoteFilter.VelocityOf)];

    public static string SaveAs(Score score, string path, out string warning) =>
        new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out warning);

    public static int[] MidiVelocities(string path) =>
        [.. MidiFile.Read(path).GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<NoteOnEvent>().Select(noteOn => (int)noteOn.Velocity)];

    /// <summary>The dynamics of the first beats after a Guitar Pro save and reopen.</summary>
    public static DynamicValue[] ReopenedDynamics(string path) =>
        [.. ScoreFacts.AllBeats(ScoreReader.LoadFile(path)).Take(Start.Length).Select(beat => beat.Dynamics)];
}

public class VelocityCommandTests
{
    private const int Soft = 40;

    private static Score SoftSong(string alphaTex, params int[] velocities)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + alphaTex);
        var struck = ScoreFacts.AllNotes(score).Where(note => !note.IsTieDestination).ToList();
        for (int index = 0; index < velocities.Length; index++)
        {
            NotePerformances.Set(struck[index], new NotePerformance(Velocity: velocities[index]));
        }

        return score;
    }

    private static string SavedMarks(Score score, out string warning)
    {
        using var folder = new TempFolder("loudness");
        string path = Path.Combine(folder.Path, "song.gp");
        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out warning));
        return string.Join(",", ScoreFacts.AllBeats(ScoreReader.LoadFile(path)).Select(beat => beat.Dynamics));
    }

    [Theory]
    [InlineData(":2 r 3.6 | -.6 5.6 |", "F,P,P,P")]
    [InlineData(":2 r 3.6 | -.6 -.6 | -.6 5.6 |", "F,P,P,P,P,P")]
    [InlineData(":4 3.6 r 5.6 r |", "P,P,P,P")]
    public void Save_HeldNotesAndRests_TakeTheMarkOfTheSoftNoteBeforeThem(string alphaTex, string expected)
    {
        var score = SoftSong(alphaTex, Soft, Soft);
        var before = EditTestHelper.SavedContent(score);

        Assert.Equal(expected, SavedMarks(score, out string warning));

        Assert.Contains("velocity became dynamics (2 notes)", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("loudness mark", warning, StringComparison.Ordinal);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.All(ScoreFacts.AllNotes(score).Where(note => !note.IsTieDestination),
            note => Assert.Equal(Soft, NotePerformances.Get(note)!.Velocity));
    }

    [Fact]
    public void Save_AHeldNoteBesideAStruckNote_HasTheMarkOfTheStruckNote()
    {
        var score = SoftSong(":2 r 3.6 | (-.6 5.5) r |", Soft, 110);

        Assert.Equal("F,P,FF,FF", SavedMarks(score, out _));
    }

    [Fact]
    public void Save_ARestBehindABeatThatKeptItsMark_StaysAsItIs()
    {
        // One of three notes has a value, so the written mark of the chord stays.
        var score = SoftSong(":4 3.6 (3.6 5.5 5.4) r r |", Soft, Soft);

        Assert.Equal("P,F,F,F", SavedMarks(score, out _));
    }

    [Theory]
    [InlineData(80, "1 loudness mark of the song was replaced (bar 2)")]
    [InlineData(31, "")]
    public void Save_AMarkThatTheExactVelocityReplaces_IsNamedWithItsBar(int velocity, string part)
    {
        var score = SoftSong(":1 3.6 | :4 3.6 r 5.6 r |", velocity, velocity, velocity);
        Assert.True(new DynamicCommand([new SelectedItem(Beat(1, 0), null)], DynamicValue.PP).Apply(score).Success);

        SavedMarks(score, out string warning);

        if (part.Length == 0)
        {
            Assert.DoesNotContain("loudness mark", warning, StringComparison.Ordinal);
            return;
        }

        Assert.Contains(part, warning, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_SeveralReplacedMarks_NameTheFirstThreeBars()
    {
        var score = SoftSong(":1 3.6 | 3.6 | 3.6 | 3.6 | 3.6 |", 80, 80, 80, 80, 80);
        foreach (int bar in new[] { 1, 2, 3, 4 })
        {
            var mark = bar % 2 == 1 ? DynamicValue.PP : DynamicValue.PPP;
            Assert.True(new DynamicCommand([new SelectedItem(Beat(bar, 0), null)], mark).Apply(score).Success);
        }

        SavedMarks(score, out string warning);

        Assert.Contains("4 loudness marks of the song were replaced (bars 2, 3 and 4)", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_AfterClearExactPlayback_KeepsTheMark_WithoutAWarning()
    {
        var score = SoftSong(":1 3.6 | 3.6 |", 80, 80);
        Assert.True(new DynamicCommand([new SelectedItem(Beat(1, 0), null)], DynamicValue.PP).Apply(score).Success);
        Assert.True(new ClearPlaybackCommand([new SelectedItem(Beat(1, 0), null)]).Apply(score).Success);

        Assert.Equal("MF,PP", SavedMarks(score, out string warning));
        Assert.DoesNotContain("loudness mark", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_ASongWithMarksAndNoExactValues_IsSavedAsItIs_WithoutAWarning()
    {
        var score = SoftSong(":2 r 3.6 | -.6 r |");
        Assert.True(new DynamicCommand([new SelectedItem(Beat(0, 1), null)], DynamicValue.PP).Apply(score).Success);

        Assert.Equal("F,PP,PP,PP", SavedMarks(score, out string warning));
        Assert.Equal("", warning);
    }

    private static ChangeVelocityCommand Change(int amount, bool isPercent = false) => new(VelocityTestSong.FirstBar(), amount, isPercent);

    [Fact]
    public void Change_AddsPointsToEveryNote_AndKeepsTheEndsInside1To127()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Change(10).Apply(score).Success);
        Assert.Equal([30, 74, 110, 127], VelocityTestSong.Velocities(score));

        Assert.True(Change(-50).Apply(score).Success);
        Assert.Equal([1, 24, 60, 77], VelocityTestSong.Velocities(score));
    }

    [Fact]
    public void Change_ScalesByAPercentage_AndKeepsTheEndsInside1To127()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Change(150, true).Apply(score).Success);
        Assert.Equal([30, 96, 127, 127], VelocityTestSong.Velocities(score));

        Assert.True(Change(1, true).Apply(score).Success);
        Assert.Equal([1, 1, 1, 1], VelocityTestSong.Velocities(score));
    }

    [Fact]
    public void Change_LeavesPitchRhythmAndTheOtherMidiValuesAlone_AndOnlyTheSelectedNotes()
    {
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(new ChangeVelocityCommand([new SelectedItem(Beat(0, 1), null)], 10, false).Apply(score).Success);

        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
        Assert.Equal([20, 74, 100, 120], VelocityTestSong.Velocities(score));
        Assert.Equal(7, NotePerformances.Get(ScoreFacts.AllNotes(score).ElementAt(1))!.OffsetTicks);
        Assert.False(NotePerformances.Has(ScoreFacts.AllNotes(score).ElementAt(4)));
    }

    [Fact]
    public void Change_RefusesWhenNothingChanges_AndWritesNothing()
    {
        var score = TestSongs.FromAlphaTex(VelocityTestSong.Tex);

        var result = Change(0).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("No selected note changes with this amount.", result.Message);
        Assert.DoesNotContain(ScoreFacts.AllNotes(score), NotePerformances.Has);
        Assert.Equal("Nothing is selected.", new ChangeVelocityCommand([], 5, false).Apply(score).Message);
    }

    [Fact]
    public void Change_UndoPutsEveryNoteBackExactly_AlsoANoteThatHadNoValues()
    {
        var score = TestSongs.FromAlphaTex(VelocityTestSong.Tex);
        var notes = ScoreFacts.AllNotes(score).Take(4).ToList();
        var velocityBefore = VelocityTestSong.Velocities(score);

        var command = Change(30);
        Assert.True(command.Apply(score).Success);
        Assert.Equal(velocityBefore.Select(velocity => velocity + 30), VelocityTestSong.Velocities(score));
        command.Undo(score);

        Assert.Equal(velocityBefore, VelocityTestSong.Velocities(score));
        Assert.DoesNotContain(notes, NotePerformances.Has);
    }

    [Fact]
    public void Change_MidiSaveKeepsTheExactVelocities_AndGuitarProRoundsToTheNearestDynamicsWithOneWarning()
    {
        using var folder = new TempFolder("velocity");
        var score = VelocityTestSong.Make();
        Assert.True(Change(10).Apply(score).Success);

        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "song.mid"), out string midiWarning));
        Assert.Equal("", midiWarning);
        Assert.Equal([30, 74, 110, 127], VelocityTestSong.MidiVelocities(Path.Combine(folder.Path, "song.mid")).Take(4));

        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "song.gp"), out string warning));
        Assert.Contains("velocity became dynamics (4 notes)", warning, StringComparison.Ordinal);
        Assert.Equal([DynamicValue.PP, DynamicValue.MF, DynamicValue.FF, DynamicValue.FFF], VelocityTestSong.ReopenedDynamics(Path.Combine(folder.Path, "song.gp")));
        Assert.Equal([30, 74, 110, 127], VelocityTestSong.Velocities(score));
    }

    [Fact]
    public void Set_GivesEverySelectedNoteTheSameVelocity_ExactInMidi_AndUndoPutsTheOldOnesBack()
    {
        using var folder = new TempFolder("velocity");
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);
        var command = new SetVelocityCommand(VelocityTestSong.FirstBar(), 99);

        Assert.True(command.Apply(score).Success);

        Assert.Equal([99, 99, 99, 99], VelocityTestSong.Velocities(score));
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
        Assert.Equal(7, NotePerformances.Get(ScoreFacts.AllNotes(score).First())!.OffsetTicks);
        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "set.mid"), out string warning));
        Assert.Equal("", warning);
        Assert.Equal([99, 99, 99, 99], VelocityTestSong.MidiVelocities(Path.Combine(folder.Path, "set.mid")).Take(4));
        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "set.gp"), out string gpWarning));
        Assert.Contains("velocity became dynamics (4 notes)", gpWarning, StringComparison.Ordinal);
        Assert.All(VelocityTestSong.ReopenedDynamics(Path.Combine(folder.Path, "set.gp")), dynamics => Assert.Equal(DynamicValue.F, dynamics));

        command.Undo(score);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(score));
        Assert.Equal(new NotePerformance(Velocity: 20, OffsetTicks: 7), NotePerformances.Get(ScoreFacts.AllNotes(score).First()));
    }

    [Fact]
    public void Set_SaysWhenEveryNoteAlreadyHasThatVelocity()
    {
        var score = VelocityTestSong.Make();

        var result = new SetVelocityCommand([new SelectedItem(Beat(0, 0), null)], VelocityTestSong.Start[0]).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Every selected note already has this velocity.", result.Message);
    }

    [Fact]
    public void SetVelocity_OnTheSecondNoteOfATie_ChangesTheFirstNote_TheOneThatSounds()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("3.6 -.6 0.6 0.6 |"));
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;

        Assert.True(new SetVelocityCommand([new SelectedItem(Beat(0, 1), null)], 99).Apply(score).Success);

        Assert.Equal(99, VelocityNotes.Of(beats[0].Notes[0]));
        Assert.Null(NotePerformances.Get(beats[1].Notes[0]));
    }

    private static RampVelocityCommand Ramp(int start, int end, RampCurve curve = RampCurve.Straight, int influence = 100, IReadOnlyList<SelectedItem>? items = null) =>
        new(items ?? VelocityTestSong.FirstBar(), start, end, curve, influence);

    [Fact]
    public void Ramp_StraightAndCurvedGiveTheExpectedValuesFromTheFirstToTheLastNote()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Ramp(40, 100).Apply(score).Success);
        Assert.Equal([40, 60, 80, 100], VelocityTestSong.Velocities(score));

        Assert.True(Ramp(40, 100, RampCurve.SlowStart).Apply(score).Success);
        Assert.Equal([40, 47, 67, 100], VelocityTestSong.Velocities(score));

        Assert.True(Ramp(40, 100, RampCurve.FastStart).Apply(score).Success);
        Assert.Equal([40, 73, 93, 100], VelocityTestSong.Velocities(score));

        Assert.True(Ramp(100, 40).Apply(score).Success);
        Assert.Equal([100, 80, 60, 40], VelocityTestSong.Velocities(score));
    }

    [Fact]
    public void Ramp_FollowsTheTimeOfTheNotesAcrossBars_NotTheOrderOfTheSelection()
    {
        var score = VelocityTestSong.Make();
        var reversed = Enumerable.Range(0, 2).SelectMany(bar => Enumerable.Range(0, 4).Select(beat => new SelectedItem(Beat(bar, beat), null))).Reverse().ToList();

        Assert.True(Ramp(10, 80, items: reversed).Apply(score).Success);

        Assert.Equal([10, 20, 30, 40, 50, 60, 70, 80], VelocityTestSong.Velocities(score, 8));
    }

    [Fact]
    public void Ramp_InfluenceBlendsWithTheCurrentVelocities_ZeroLeavesThemAndAHundredIsThePureRamp()
    {
        var score = VelocityTestSong.Make();

        var none = Ramp(40, 100, influence: 0).Apply(score);
        Assert.False(none.Success);
        Assert.Equal("No selected note changes with this ramp.", none.Message);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(score));

        Assert.True(Ramp(40, 100, influence: 50).Apply(score).Success);
        Assert.Equal([30, 62, 90, 110], VelocityTestSong.Velocities(score));
    }

    [Fact]
    public void Ramp_ANoteAtTheSameTimeGetsTheSameValue_AndOneTimeGetsTheStartValue()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 (0.6 0.5) 2.6 |");
        var chord = new List<SelectedItem> { new(Beat(0, 0), null), new(Beat(0, 1), null) };

        Assert.True(Ramp(30, 90, items: chord).Apply(score).Success);

        Assert.Equal([30, 30, 90], VelocityTestSong.Velocities(score, 3));
        Assert.True(Ramp(70, 90, items: [new SelectedItem(Beat(0, 1), null)]).Apply(score).Success);
        Assert.Equal(70, VelocityTestSong.Velocities(score, 3)[2]);
    }

    [Fact]
    public void Ramp_ValuesStayInside1To127_AndUndoPutsEveryNoteBackExactly_AndMidiKeepsThemExact()
    {
        using var folder = new TempFolder("velocity");
        var score = VelocityTestSong.Make();
        var command = Ramp(1, 127);
        Assert.True(command.Apply(score).Success);
        Assert.All(VelocityTestSong.Velocities(score), velocity => Assert.InRange(velocity, 1, 127));
        Assert.Equal([1, 43, 85, 127], VelocityTestSong.Velocities(score));
        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "ramp.mid"), out _));
        Assert.Equal([1, 43, 85, 127], VelocityTestSong.MidiVelocities(Path.Combine(folder.Path, "ramp.mid")).Take(4));

        command.Undo(score);

        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(score));
        Assert.Equal(7, NotePerformances.Get(ScoreFacts.AllNotes(score).First())!.OffsetTicks);
    }

    private static CompressVelocityCommand Compress(int ratio, int? centre = null) => new(VelocityTestSong.FirstBar(), centre, ratio);

    [Fact]
    public void Compress_BelowAHundredSqueezesAndAboveAHundredWidensAroundTheAverage()
    {
        var score = VelocityTestSong.Make();

        // The average of 20, 64, 100 and 120 is 76.
        Assert.True(Compress(50).Apply(score).Success);
        Assert.Equal([48, 70, 88, 98], VelocityTestSong.Velocities(score));

        var wide = VelocityTestSong.Make();
        Assert.True(Compress(200).Apply(wide).Success);
        Assert.Equal([1, 52, 124, 127], VelocityTestSong.Velocities(wide));
    }

    [Fact]
    public void Compress_AroundAChosenCentre_LeavesThatVelocityWhereItIs()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Compress(50, 64).Apply(score).Success);
        Assert.Equal([42, 64, 82, 92], VelocityTestSong.Velocities(score));

        var wide = VelocityTestSong.Make();
        Assert.True(Compress(200, 64).Apply(wide).Success);
        Assert.Equal([1, 64, 127, 127], VelocityTestSong.Velocities(wide));
    }

    [Fact]
    public void Compress_RatioZeroMovesEveryNoteToTheCentre_AndAHundredChangesNothing()
    {
        var score = VelocityTestSong.Make();

        var same = Compress(100).Apply(score);
        Assert.False(same.Success);
        Assert.Equal("No selected note changes with this ratio.", same.Message);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(score));

        Assert.True(Compress(0, 90).Apply(score).Success);
        Assert.Equal([90, 90, 90, 90], VelocityTestSong.Velocities(score));
    }

    [Fact]
    public void Compress_UndoPutsEveryNoteBackExactly_AndMidiKeepsTheNewVelocitiesExact()
    {
        using var folder = new TempFolder("velocity");
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);
        var command = Compress(50);
        Assert.True(command.Apply(score).Success);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "compress.mid"), out _));
        Assert.Equal([48, 70, 88, 98], VelocityTestSong.MidiVelocities(Path.Combine(folder.Path, "compress.mid")).Take(4));

        command.Undo(score);

        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(score));
        Assert.Equal(new NotePerformance(Velocity: 20, OffsetTicks: 7), NotePerformances.Get(ScoreFacts.AllNotes(score).First()));
    }

    [Fact]
    public void Ramp_WithInfluenceBelowAHundred_IsNotOneStepTooSoft()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 5.6 |");
        var note = ScoreFacts.AllNotes(score).First();
        var items = new List<SelectedItem> { new(Beat(0, 0), null) };
        NotePerformances.Set(note, new NotePerformance(Velocity: 111));

        var flat = new RampVelocityCommand(items, 111, 111, RampCurve.Straight, 10).Apply(score);

        Assert.False(flat.Success);
        Assert.Equal("No selected note changes with this ramp.", flat.Message);
        NotePerformances.Set(note, new NotePerformance(Velocity: 95));
        Assert.True(new RampVelocityCommand(items, 100, 100, RampCurve.Straight, 50).Apply(score).Success);
        Assert.Equal(98, NoteFilter.VelocityOf(note));
    }
}
