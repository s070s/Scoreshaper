using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A drum track's main snare and kick: the number of the pair 38/40 (36/35) that the song's hits use, in the pane and for Rim shot.</summary>
[Collection(AlphaTabCollection.Name)]
public class MainDrumsTests
{
    private const int DrumTrack = 1;
    private const int AcousticKick = 35;
    private const int Kick = 36;
    private const int Sticks = 31;
    private const int Snare = 38;
    private const int ElectricSnare = 40;
    private const int RimShot = 91;

    private static IReadOnlyList<DrumPiece> Pieces(EditorScreen screen) => DrumKit.PiecesOf(screen.Score.Tracks[DrumTrack].Staves[0]);

    private static int Sound(EditorScreen screen, string name) => Pieces(screen).Single(piece => piece.Name == name).Sound;

    private static List<SelectedItem> Bars(params int[] bars) => [.. bars.Select(bar => new SelectedItem(new BeatPosition(DrumTrack, 0, bar, 0, 0), null))];

    private static void RimShotOn(EditorScreen screen, bool isOn, params int[] bars)
    {
        var result = screen.Apply(new RimShotCommand(Bars(bars), isOn));
        Assert.True(result.Success, result.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ATrackWithOnlyTheSnare40_GoesToRimShotAndBackTo40(int hitsToTurn)
    {
        var screen = KitMapWindowTests.OpenNewDrums(ElectricSnare, ElectricSnare);
        int[] bars = [.. Enumerable.Range(0, hitsToTurn)];

        RimShotOn(screen, true, bars);
        Assert.Equal(ElectricSnare, Sound(screen, "Snare"));
        RimShotOn(screen, false, bars);

        Assert.Equal([(ElectricSnare, ElectricSnare), (ElectricSnare, ElectricSnare)], KitMapWindowTests.Hits(screen.Score));
        Assert.DoesNotContain(Pieces(screen), piece => piece.Sound == Snare);
    }

    [Fact]
    public void ATrackWithOnly35_HasItsKickButtonOn35()
    {
        var screen = KitMapWindowTests.OpenNewDrums(AcousticKick);

        Assert.Equal(AcousticKick, Sound(screen, "Kick"));
        Assert.DoesNotContain(Pieces(screen), piece => piece.Sound == Kick);
    }

    [Fact]
    public void ANewTrackUses38And36_AndFollowsTheFirst40ThatIsEntered()
    {
        var screen = KitMapWindowTests.OpenNewDrums();
        Assert.Equal((Snare, Kick), (Sound(screen, "Snare"), Sound(screen, "Kick")));

        Assert.True(screen.Apply(new AddDrumHitCommand(new BeatPosition(DrumTrack, 0, 0, 0, 0), ElectricSnare)).Success);

        Assert.Equal(ElectricSnare, Sound(screen, "Snare"));
    }

    [Fact]
    public void ATrackWithBothSnares_ShowsBoth()
    {
        var screen = KitMapWindowTests.OpenNewDrums(Snare, ElectricSnare);

        Assert.Equal(Snare, Sound(screen, "Snare"));
        Assert.Contains(Pieces(screen), piece => piece.Sound == ElectricSnare && piece.Name != "Snare");
    }

    [Fact]
    public void RimShotsFromTheFile_LeaveTheMainSnareAt40_AndSticksAreNoSnare()
    {
        var screen = KitMapWindowTests.OpenNewDrums(ElectricSnare, ElectricSnare, ElectricSnare);
        KitMapWindowTests.PointHitAt(screen, 1, RimShot);
        KitMapWindowTests.PointHitAt(screen, 2, Sticks);

        Assert.Equal(ElectricSnare, Sound(screen, "Snare"));
        Assert.False(screen.Apply(new RimShotCommand(Bars(2), true)).Success);
    }

    [Fact]
    public void ASnareThatTheKitMapGave40_IsTakenByRimShot_AndComesBackAsTheSameDrum()
    {
        var screen = KitMapWindowTests.OpenNewDrums(Snare);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.Remove(state.Rows.Single(row => row.DrumId == ElectricSnare));
        state.Rows.Single(row => row.DrumId == Snare).Sound = ElectricSnare;
        Assert.True(state.Commit().Success);
        Assert.Equal(ElectricSnare, Sound(screen, "Snare"));

        RimShotOn(screen, true, 0);
        RimShotOn(screen, false, 0);

        Assert.Equal([(Snare, ElectricSnare)], KitMapWindowTests.Hits(screen.Score));
        Assert.Equal(DrumKit.IndexOf(screen.Score.Tracks[DrumTrack].Staves[0], ElectricSnare), (int)screen.Score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].PercussionArticulation);
    }
}
