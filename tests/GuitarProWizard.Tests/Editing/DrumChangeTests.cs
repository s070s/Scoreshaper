using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Another drum chosen under Pitch changes the hit; it does not write a new one (SS-QB-C09-B10).</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumChangeTests
{
    private const string Drums = "\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private static (EditorScreen Screen, EditorSidePanel Panel, Note Kick) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Drums), "", SongPlace.New, [], []));
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Cursor.MoveTo(beat, StaffKind.Standard, null, MusicReader.SoundingPitch(beat.Notes[0]));
        return (screen, new EditorSidePanel(screen, new EditorToolbar(screen)), beat.Notes[0]);
    }

    [Fact]
    public void TheHitKeepsItsMarksItsVelocityAndItsStart()
    {
        var (screen, panel, kick) = Open();
        kick.IsGhost = true;
        kick.IsStaccato = true;
        kick.Accentuated = AccentuationType.Normal;
        var values = new NotePerformance(Velocity: 20, OffsetTicks: 7);
        NotePerformances.Set(kick, values);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(panel.Set(PanelField.Pitch, "Snare").Success);

        var hit = Assert.Single(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes);
        Assert.Same(kick, hit);
        Assert.Equal("Snare", panel.Value(PanelField.Pitch));
        Assert.Equal((true, true, AccentuationType.Normal), (hit.IsGhost, hit.IsStaccato, hit.Accentuated));
        Assert.Equal(values, NotePerformances.Get(hit));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void EverySelectedHitChanges_AndOneUndoBringsThemBack()
    {
        var (screen, _, _) = Open();
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var before = EditTestHelper.SavedContent(screen.Score);
        SelectedItem[] items = [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null), new SelectedItem(new BeatPosition(0, 0, 0, 0, 2), null)];

        Assert.True(screen.Apply(new SetDrumCommand(items, 42)).Success);

        Assert.Equal([42, 42, 42, 42], beats.Select(beat => MusicReader.SoundingPitch(beat.Notes[0])));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AHeldHit_ChangesInEveryPart()
    {
        var (screen, _, _) = Open();
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.True(screen.Apply(new RemoveDrumHitCommand(new BeatPosition(0, 0, 0, 0, 1), 42)).Success);
        Assert.True(screen.Apply(new AddDrumHitCommand(new BeatPosition(0, 0, 0, 0, 1), 36)).Success);
        beats[1].Notes[0].IsTieDestination = true;
        screen.Score.Finish(new AlphaTab.Settings());

        Assert.True(screen.Apply(new SetDrumCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], 38)).Success);

        Assert.Equal([38, 38], beats.Take(2).Select(beat => MusicReader.SoundingPitch(beat.Notes[0])));
    }

    [Theory]
    [InlineData(36)]
    [InlineData(42)]
    public void ADrumTheBeatHasAlready_IsRefused(int sound)
    {
        var (screen, _, _) = Open();
        var first = new BeatPosition(0, 0, 0, 0, 0);
        Assert.True(screen.Apply(new AddDrumHitCommand(first, 42)).Success);
        int steps = screen.History.UndoSteps;

        var result = screen.Apply(new SetDrumCommand([new SelectedItem(first, null)], sound));

        Assert.Equal((false, $"This beat has a {DrumKit.NameOf(sound).ToLowerInvariant()} hit already."), (result.Success, result.Message));
        Assert.Equal(steps, screen.History.UndoSteps);
    }
}
