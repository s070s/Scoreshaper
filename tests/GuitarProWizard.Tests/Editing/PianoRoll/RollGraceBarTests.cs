using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A grace note blocks only an edit that writes its own bar again: pitch changes go into the written notes, and the bars beside it stay free.</summary>
public class RollGraceBarTests
{
    // Bar 2 starts with a grace note D3 (50) before C3 (48).
    private const string GraceInBarTwo = ":4 3.5 r r r | 5.5.8{gr} 3.5.4 7.5 8.5 10.5 | 3.5 r r r |";
    private const string Flam = "\\track \"D\" \\instrument percussion :8 38{gr} :4 38 36 36 36 | r r r r |";

    private static List<Beat> BeatsOf(EditorScreen screen, int bar) => [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats];

    private static List<int> PitchesOf(EditorScreen screen, int bar) =>
        [.. BeatsOf(screen, bar).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    [Fact]
    public void APitchChangeInABarWithAGraceNote_ChangesThatNoteOnly()
    {
        var screen = Screen(GraceInBarTwo);
        var beats = BeatsOf(screen, 1);

        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInPitch(ModelOf(screen), [ItemOf(screen, 52, 1)], Keys, 1).Command);

        Assert.Equal([50, 48, 53, 53, 55], PitchesOf(screen, 1));
        Assert.Equal(beats, BeatsOf(screen, 1));
        Assert.Equal(GraceType.BeforeBeat, BeatsOf(screen, 1)[0].GraceType);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ATimeChangeInTheBarBesideAGraceNote_IsDone(int bar)
    {
        var screen = Screen(GraceInBarTwo);
        var graceBar = BeatsOf(screen, 1);

        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInTime(ModelOf(screen), [ItemOf(screen, 48, bar)], Keys, 1, byBeat: true).Command);

        Assert.Equal("0+960:r 960+960:48 1920+1920:r", Ties(screen.Score, bar));
        Assert.Equal(graceBar, BeatsOf(screen, 1));
    }

    [Fact]
    public void ATimeChangeInTheBarWithTheGraceNote_IsRefusedWithItsBar()
    {
        var screen = Screen(GraceInBarTwo);

        var result = screen.Apply(RollKeyEdits.MoveInTime(ModelOf(screen), [ItemOf(screen, 52, 1)], Keys, 1, byBeat: false).Command!);

        Assert.False(result.Success);
        Assert.Contains("Bar 2 has a grace note", result.Message);
    }

    [Fact]
    public void ADrumHitBesideAFlam_CanMoveToAnotherDrum()
    {
        var screen = Screen(Flam);
        var model = ModelOf(screen);
        var keys = Keys with { IsDrumStaff = true, DrumRows = RollDrumRows.Build(screen.Score.Tracks[0].Staves[0], model) };
        var hit = model.NotesInBar(0).First(note => note.Pitch == 36).Item;

        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInPitch(model, [hit], keys, 1).Command);

        Assert.Equal(2, ModelOf(screen).NotesInBar(0).Count(note => note.Pitch == 36));
    }
}
