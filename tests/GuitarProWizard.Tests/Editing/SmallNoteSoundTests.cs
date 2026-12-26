using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A flam, a grace note and a pasted drum hit are as loud as the note they come from.</summary>
[Collection(AlphaTabCollection.Name)]
public class SmallNoteSoundTests
{
    private static List<Beat> Beats(Score score, int track) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static Note Grace(Score score, int track) => Beats(score, track).Single(beat => beat.GraceType != GraceType.None).Notes[0];

    private static SelectedItem ItemOf(Note note) => new(BeatPosition.Of(note.Beat), Selection.NoteKey(note));

    private static EditResult Flam(Score score, Note note) => new FlamCommand([ItemOf(note)], isOn: true).Apply(score);

    [Theory]
    [InlineData(DrumTrack)]
    [InlineData(GuitarTrack)]
    public void TheSmallNote_TakesTheExactLoudnessStartAndGhostMark_NotTheAccent_AndUndoPutsTheSongBack(int track)
    {
        var score = Song();
        var main = NoteAt(score, track, 1);
        NotePerformances.Set(main, new NotePerformance(Velocity: 45, OffsetTicks: 30, LengthTicks: 100, Keyswitch: 24, SwingTicks: 20));
        main.IsGhost = true;
        main.Accentuated = AccentuationType.Normal;
        var before = EditTestHelper.SavedContent(score);
        IEditCommand command = track == DrumTrack
            ? new FlamCommand([ItemOf(main)], isOn: true)
            : new GraceNoteCommand([ItemOf(main)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var small = Grace(score, track);
        Assert.Equal(new NotePerformance(Velocity: 45, OffsetTicks: 30, SwingTicks: 20), NotePerformances.Get(small));
        Assert.True(small.IsGhost);
        Assert.Equal(AccentuationType.None, small.Accentuated);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AMainNoteWithoutExactValues_GivesASmallNoteWithoutThem()
    {
        var score = Song();

        Assert.True(Flam(score, NoteAt(score, DrumTrack, 1)).Success);

        Assert.Null(NotePerformances.Get(Grace(score, DrumTrack)));
        Assert.False(Grace(score, DrumTrack).IsGhost);
    }

    [Theory]
    [InlineData(40, 80, false)]
    [InlineData(80, 40, true)]
    public void APastedChord_BecomesOneHitAsLoudAsItsLoudestNote_AGhostOnlyWhenAllWere(int low, int high, bool allGhosts)
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 (0.6 2.5).4 r r r | \\track \"D\" \\instrument percussion :4 42 38 42 38 |"));
        var chord = Beats(score, GuitarTrack)[0].Notes;
        NotePerformances.Set(chord[0], new NotePerformance(Velocity: low));
        NotePerformances.Set(chord[1], new NotePerformance(Velocity: high));
        chord[0].IsGhost = true;
        chord[1].IsGhost = allGhosts;
        var copied = ClipboardContent.Copy(score, [Stage2.Stage2MarkHelper.Beat(GuitarTrack, 0, 0)], out _);
        var paste = new PasteCommand(copied!, new BeatPosition(DrumTrack, 0, 0, 0, 0), new DrumPiece(DrumKit.NameOf(38), 38));

        var result = paste.Apply(score);

        Assert.True(result.Success, result.Message);
        var hit = Beats(score, DrumTrack)[0].Notes.Single();
        Assert.Equal(80, NotePerformances.Get(hit)?.Velocity);
        Assert.Equal(allGhosts, hit.IsGhost);
    }
}
