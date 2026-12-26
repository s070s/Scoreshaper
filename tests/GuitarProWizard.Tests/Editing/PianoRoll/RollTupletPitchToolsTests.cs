using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Tools that leave the time alone work on tuplet notes; the tools that take notes to another track take whole groups.</summary>
[Collection(AlphaTabCollection.Name)]
public class RollTupletPitchToolsTests
{
    // Frets 4, 5 and 6 on the low E string: G#2 (44), A2 (45) and A#2 (46), of which only the A is in C major.
    private const string Triplet = ":8 4.6 {tu 3} 5.6 {tu 3} 6.6 {tu 3} r r r r r |";

    private static readonly RollScaleView CMajor = new(RollScaleMode.Chosen, RollScale.MajorOn(0));

    private static RollModel ModelOf(Score score) => RollModel.Build(score, 0, 0);

    private static List<SelectedItem> All(Score score) => [.. ModelOf(score).NotesInBar(0).OrderBy(note => note.Start).Select(note => note.Item)];

    private static void Check(EditorScreen screen, RollOperationResult result, params int[] pitches)
    {
        Assert.False(result.IsRefused, result.Refusal);
        var before = EditTestHelper.SavedContent(screen.Score);
        var applied = screen.Apply(result.Command!);
        Assert.True(applied.Success, applied.Message);
        var beats = NoteBeats(screen.Score);
        Assert.Equal(pitches, beats.Select(beat => (int)beat.Notes[0].RealValue));
        Assert.All(beats, beat => Assert.True(IsTuplet(beat), Describe(screen.Score)));
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void SetPitch_ChangesTupletNotes()
    {
        var screen = Screen(Triplet);

        Check(screen, RollOperations.SetPitch(screen.Score, ModelOf(screen.Score), All(screen.Score), 48), 48, 48, 48);
    }

    [Fact]
    public void FlipUpsideDown_TurnsATripletOver()
    {
        var screen = Screen(Triplet);

        Check(screen, RollOperations.FlipUpsideDown(screen.Score, ModelOf(screen.Score), All(screen.Score)), 46, 45, 44);
    }

    [Fact]
    public void Transpose_MovesTupletNotes()
    {
        var screen = Screen(Triplet);

        Check(screen, RollOperations.Transpose(screen.Score, ModelOf(screen.Score), All(screen.Score), 2), 46, 47, 48);
    }

    [Fact]
    public void SnapToScale_SnapsTupletNotes()
    {
        var screen = Screen(Triplet);
        var scale = RollScale.MajorOn(0);

        Check(screen, RollOperations.SnapToScale(screen.Score, ModelOf(screen.Score), All(screen.Score), CMajor), scale.Nearest(44), 45, scale.Nearest(46));
    }

    [Fact]
    public void DeleteOutOfScale_TakesTupletNotesOut()
    {
        var screen = Screen(Triplet);

        Check(screen, RollOperations.DeleteOutOfScale(screen.Score, ModelOf(screen.Score), All(screen.Score), CMajor), 45);
    }

    private static EditorScreen TwoTracks() => Screen("\\track \"A\" " + Triplet + " \\track \"B\" r.1 |");

    private static List<string> Written(Score score, int track) =>
        [.. RollModel.Build(score, track, 0).NotesInBar(0).OrderBy(note => note.Start).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}")];

    private static bool IsTupletTrack(Score score, int track) =>
        score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.Notes.Count > 0).All(IsTuplet);

    [Fact]
    public void CopyToTracks_TakesAWholeTripletAlong()
    {
        var screen = TwoTracks();

        var result = RollOperations.CopyToTracks(screen.Score, ModelOf(screen.Score), All(screen.Score), [1]);

        Assert.True(result.Command is not null, result.Refusal);
        Assert.True(screen.Apply(result.Command).Success);
        Assert.Equal(["0+320:44", "320+320:45", "640+320:46"], Written(screen.Score, 1));
        Assert.True(IsTupletTrack(screen.Score, 1));
    }

    [Fact]
    public void MoveToTrack_TakesAWholeTripletAlong()
    {
        var screen = TwoTracks();

        var result = RollOperations.MoveToTrack(screen.Score, ModelOf(screen.Score), All(screen.Score), 1);

        Assert.True(result.Command is not null, result.Refusal);
        Assert.True(screen.Apply(result.Command).Success);
        Assert.Empty(Written(screen.Score, 0));
        Assert.Equal(["0+320:44", "320+320:45", "640+320:46"], Written(screen.Score, 1));
        Assert.True(IsTupletTrack(screen.Score, 1));
    }
}
