using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The standard kit of 18 pieces (SS-ED2-KIT-18): every new drum track holds all 18, in the order the Percussion pane shows them, and each piece can be entered.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumKitTests
{
    private const string Guitar = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";
    private const int KitSize = 18;
    private const int DrumTrackNumber = 1;

    private static readonly string[] Names =
    [
        "Kick", "Side stick", "Snare", "Hand clap", "Closed hi-hat", "Pedal hi-hat", "Low tom", "Open hi-hat", "Mid tom", "Crash", "High tom", "Ride",
        "Crash 2", "Ride bell", "Floor tom", "Cowbell", "Tambourine", "Hi-hat splash",
    ];

    private static EditorScreen OpenWithDrumTrack(int drumTracks = 1)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Guitar), "", SongPlace.New, [], []));
        for (int count = 0; count < drumTracks; count++)
        {
            Assert.True(screen.Apply(new AddTrackCommand(InstrumentFamily.Drums, 0, $"Drums {count + 1}")).Success);
        }

        return screen;
    }

    private static Staff DrumStaff(EditorScreen screen, int track = DrumTrackNumber) => screen.Score.Tracks[track].Staves[0];

    [Fact]
    public void ANewDrumTrack_HoldsThe18PiecesOfTheStandardKit_InTheOrderOfThePane()
    {
        var screen = OpenWithDrumTrack();

        var pieces = DrumKit.PiecesOf(DrumStaff(screen));

        Assert.Equal(KitSize, pieces.Count);
        Assert.Equal(Names, pieces.Select(piece => piece.Name));
        Assert.Equal(KitSize, pieces.Select(piece => piece.Sound).Distinct().Count());
        Assert.All(pieces, piece => Assert.True(DrumKit.IndexOf(DrumStaff(screen), piece.Sound) >= 0, piece.Name));
    }

    [Fact]
    public void TheSixNewPieces_AreDrawnOnTheDrumStaff_AndKeepTheirNames()
    {
        var staff = DrumStaff(OpenWithDrumTrack());

        foreach (var name in Names.Skip(KitSize - 6))
        {
            var piece = DrumKit.PiecesOf(staff).Single(candidate => candidate.Name == name);
            Assert.NotNull(DrumKit.StaffLineOf(staff, piece.Sound));
            Assert.Equal(name, DrumKit.NameOf(piece.Sound));
        }
    }

    [Fact]
    public void EachPiece_CanBeEntered_AndASecondClickTakesItOff()
    {
        var screen = OpenWithDrumTrack();
        screen.Cursor.GoToBar(0, DrumTrackNumber);

        foreach (var piece in DrumKit.PiecesOf(DrumStaff(screen)))
        {
            var added = PaneEntry.ToggleDrum(screen, piece.Sound);
            Assert.True(added.Success, $"{piece.Name}: {added.Message}");
            var beat = DrumStaff(screen).Bars[0].Voices[0].Beats[0];
            Assert.Contains(piece.Sound, beat.Notes.Select(MusicReader.SoundingPitch));
        }

        Assert.Equal(KitSize, DrumStaff(screen).Bars[0].Voices[0].Beats[0].Notes.Count);
        Assert.True(PaneEntry.ToggleDrum(screen, DrumKit.PiecesOf(DrumStaff(screen))[^1].Sound).Success);
        Assert.Equal(KitSize - 1, DrumStaff(screen).Bars[0].Voices[0].Beats[0].Notes.Count);
    }

    [Fact]
    public void TheKitSurvivesAGuitarProSave_AndASongCanHoldSeveralDrumTracks()
    {
        var screen = OpenWithDrumTrack(drumTracks: 2);

        var reopened = TestSongs.RoundTrip(screen.Score);

        Assert.Equal(KitSize, DrumKit.PiecesOf(DrumStaff(screen, 1)).Count);
        Assert.Equal(KitSize, DrumKit.PiecesOf(DrumStaff(screen, 2)).Count);
        Assert.Equal(KitSize, DrumKit.PiecesOf(reopened.Tracks[1].Staves[0]).Count);
        Assert.Equal(KitSize, DrumKit.PiecesOf(reopened.Tracks[2].Staves[0]).Count);
    }

    [Fact]
    public void ADrumTrack_ShowsTheDrumStaffOnly()
    {
        var staves = DrumStaff(OpenWithDrumTrack()).Track.Staves;

        Assert.Single(staves);
        Assert.True(staves[0].IsPercussion);
        Assert.False(staves[0].ShowTablature);
    }
}
