using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The velocity tools start from the loudness a note plays: ghost notes, accents and hammer-ons count, not the mark alone.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class HeardVelocityTests : IDisposable
{
    // At forte: a ghost note, an accent, a heavy accent, a hammer-on and its target.
    private const string Signs = "\\title \"T\" . :4 3.6{g} 3.6{ac} 3.6{hac} 3.6{h} | 5.6 r r r |";
    private const int Step = 10;

    private static readonly int[] Heard = [79, 111, 127, 95, 79];

    private readonly TempFolder temp = new("heardvelocity");

    public void Dispose() => temp.Dispose();

    private static EditorScreen Open(string alphaTex = Signs) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static List<SelectedItem> AllItems(Score score) =>
        [.. ScoreFacts.AllBeats(score).Where(beat => beat.Notes.Count > 0).Select(beat => new SelectedItem(BeatPosition.Of(beat), null))];

    private static List<Note> Notes(Score score) => [.. ScoreFacts.AllNotes(score)];

    private static int[] Of(Score score) => [.. Notes(score).Select(VelocityNotes.Of)];

    /// <summary>What each note plays, in time order.</summary>
    private static int[] Played(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).ThenBy(note => (int)note.NoteNumber)
            .Select(note => (int)note.Velocity)];

    /// <summary>Applies, gives back what plays then, and checks that one Undo brings the old loudness back.</summary>
    private static int[] PlayedAfter(Score score, IEditCommand command)
    {
        int[] before = Played(score);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        int[] after = Played(score);
        command.Undo(score);
        Assert.Equal(before, Played(score));
        Assert.All(Notes(score), note => Assert.Null(NotePerformances.Get(note)?.Velocity));
        return after;
    }

    [Fact]
    public void TheStartingNumbers_AreWhatTheNotesPlay()
    {
        var score = Open().Score;

        Assert.Equal(Heard, Of(score));
        Assert.Equal(Heard, Played(score));
    }

    [Theory]
    [InlineData("PPP")]
    [InlineData("MF")]
    [InlineData("FFF")]
    [InlineData("PPPP")]
    [InlineData("FFFF")]
    [InlineData("SF")]
    [InlineData("FP")]
    [InlineData("PF")]
    [InlineData("N")]
    public void UnderEveryMark_TheStartingNumbersAreWhatTheNotesPlay(string mark)
    {
        var score = Open().Score;
        foreach (var note in Notes(score))
        {
            note.Dynamics = Enum.Parse<DynamicValue>(mark);
        }

        Assert.Equal(Played(score), Of(score));
    }

    [Theory]
    [InlineData(Step, new[] { 89, 121, 127, 105, 89 })]
    [InlineData(-Step, new[] { 69, 101, 117, 85, 69 })]
    public void IncreaseAndDecrease_StartFromWhatIsHeard(int amount, int[] expected)
    {
        var score = Open().Score;

        Assert.Equal(expected, PlayedAfter(score, new ChangeVelocityCommand(AllItems(score), amount, isPercent: false)));
    }

    [Fact]
    public void OnADrumTrack_TheHammerOnSignCountsNoStep()
    {
        var score = Open().Score;
        var target = Notes(score)[^1];
        Assert.NotNull(target.HammerPullOrigin);
        score.Tracks[0].Staves[0].IsPercussion = true;

        Assert.Equal(95, VelocityNotes.Of(target));
    }

    [Fact]
    public void AHeldPart_HasTheNumberOfTheGhostNoteItIsTiedTo()
    {
        var score = Open("\\title \"T\" . :4 3.6{g} -.6 r r |").Score;

        Assert.Equal([79, 79], Of(score));
    }

    [Fact]
    public void SetVelocity_95OnAGhostNoteAtForte_Writes95()
    {
        var score = Open().Score;
        var ghost = new List<SelectedItem> { AllItems(score)[0] };

        Assert.Equal(95, PlayedAfter(score, new SetVelocityCommand(ghost, 95))[0]);
    }

    [Fact]
    public void AnExactVelocity_StaysTheStartingNumber()
    {
        var score = Open().Score;
        NotePerformances.Set(Notes(score)[0], new NotePerformance(Velocity: 100));

        Assert.Equal(100, Of(score)[0]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(2026)]
    public void Humanize_KeepsEachNoteWithin8OfWhatItPlayed(int seed)
    {
        var score = Open().Score;

        int[] after = PlayedAfter(score, new HumanizeCommand(AllItems(score), 8, 0, 0, seed));

        Assert.All(Heard.Zip(after), pair => Assert.InRange(pair.Second, pair.First - 8, pair.First + 8));
    }

    [Fact]
    public void Randomize_KeepsEachNoteWithinItsPointsOfWhatItPlayed()
    {
        var score = Open().Score;

        int[] after = PlayedAfter(score, new RandomizeCommand(AllItems(score), new RandomizeSettings(VelocityPoints: 8), 7));

        Assert.All(Heard.Zip(after), pair => Assert.InRange(pair.Second, pair.First - 8, pair.First + 8));
    }

    [Fact]
    public void ARampAtHalfInfluence_BlendsWithWhatIsHeard()
    {
        var score = Open().Score;

        var after = PlayedAfter(score, new RampVelocityCommand(AllItems(score), 79, 79, RampCurve.Straight, 50));

        Assert.Equal([79, 95, 103, 87, 79], after);
    }

    [Fact]
    public void CompressAroundAChosenVelocity_MovesWhatIsHeard()
    {
        var score = Open().Score;

        Assert.Equal([87, 103, 111, 95, 87], PlayedAfter(score, new CompressVelocityCommand(AllItems(score), 95, 50)));
    }

    [Fact]
    public void ChangeByPercent_ScalesWhatIsHeard()
    {
        var score = Open().Score;

        Assert.Equal([40, 56, 64, 48, 40], PlayedAfter(score, new ChangeVelocityCommand(AllItems(score), 50, isPercent: true)));
    }

    [Fact]
    public void TheAccentOfGroove_IsAddedToWhatIsHeard()
    {
        var score = Open().Score;

        var after = PlayedAfter(score, new GrooveCommand(AllItems(score), SwingUnit.Eighth, SwingMarks.Straight, Step, GrooveFeel.Even));

        Assert.Equal([89, 121, 127, 105, 89], after);
    }

    [Fact]
    public void Soloize_WithLoudest_KeepsThePlainNoteOverTheGhostNote()
    {
        var score = Open("\\title \"T\" . :4 (3.2{g} 3.6) r r r |").Score;

        Assert.True(new SoloizeCommand(AllItems(score), SoloizeKeep.Loudest).Apply(score).Success);

        Assert.False(Assert.Single(Notes(score)).IsGhost);
    }

    [Fact]
    public void LowestVelocity90_DoesNotFindTheGhostNote()
    {
        var score = Open().Score;

        var found = new NoteFilter { LowestVelocity = 90 }.Find(score);

        Assert.Equal(3, found.Count);
    }

    [Fact]
    public void DetailsTheVelocityLaneAndCopyLaneValues_Show79()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen));

        Assert.Equal("79", panel.Value(PanelField.Velocity));
        Assert.Equal(79, RollModel.Build(screen.Score, 0, 0).NotesInBar(0)[0].Velocity);
        Assert.True(RollLaneTools.CopyLaneValues(screen, new ToolValues()).Success);
        Assert.Equal([79, 111, 127, 95], screen.LaneClipboard);
    }

    [Fact]
    public void ADrumPadClick_OnAGhostHit_PlaysSofter()
    {
        using var screen = Open("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 r r r |");
        using var transport = new EditorTransport(screen);
        screen.Cursor.CurrentBeat!.Notes[0].IsGhost = true;
        // At full the pad sounds the hit's own loudness; a lower track volume is taken off it.
        screen.Score.Tracks[0].PlaybackInfo.Volume = 16;

        using var stream = new MemoryStream(transport.PadSound(38)!);
        var on = MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<NoteOnEvent>().Single();

        Assert.Equal(79, (int)on.Velocity);
    }

    [Fact]
    public void AGhostNoteLoweredBy16_ComesBackFromAGuitarProSaveAtMezzoForte()
    {
        var score = Open().Score;
        var ghost = new List<SelectedItem> { AllItems(score)[0] };
        Assert.True(new ChangeVelocityCommand(ghost, -16, isPercent: false).Apply(score).Success);
        Assert.Equal(63, Played(score)[0]);
        string path = Path.Combine(temp.Path, "saved.gp");

        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out _));
        var saved = ScoreReader.LoadFile(path);

        Assert.Equal(DynamicValue.MF, Notes(saved)[0].Beat.Dynamics);
        Assert.True(Notes(saved)[0].IsGhost);
        Assert.Equal(63, Played(saved)[0]);
    }

    [Theory]
    [InlineData("3.6{g}", 63, DynamicValue.MF)]
    [InlineData("3.6{ac}", 95, DynamicValue.MF)]
    [InlineData("3.6{hac}", 127, DynamicValue.F)]
    [InlineData("3.6", 79, DynamicValue.MF)]
    public void AGuitarProSave_TakesTheStepOfASignOffTheExactValue(string note, int exact, DynamicValue mark)
    {
        var score = Open($"\\title \"T\" . :4 {note} r r r |").Score;
        NotePerformances.Set(Notes(score)[0], new NotePerformance(Velocity: exact));
        string path = Path.Combine(temp.Path, "rounded.gp");

        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out _));
        var saved = ScoreReader.LoadFile(path);

        Assert.Equal(mark, Notes(saved)[0].Beat.Dynamics);
        Assert.Equal(exact, Played(saved)[0]);
    }
}
