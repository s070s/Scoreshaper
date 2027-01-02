using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Music;

/// <summary>A message or a list that names a track says which one is meant, also when two tracks share a name or a track has none (SS-QB7-C03-B07).</summary>
public class ShownTrackNamesTests
{
    private static Score Song(params string[] names)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + string.Join(" ", names.Select(_ => "\\track \"X\" 5.3.4 7.3 8.3 9.3 | 5.3 7.3 8.3 9.3 |")));
        for (int index = 0; index < names.Length; index++)
        {
            score.Tracks[index].Name = names[index];
        }

        return score;
    }

    [Theory]
    [InlineData("Guitar,Bass", "Guitar|Bass")]
    [InlineData("Vinnie Moore,Bass,vinnie moore ", "Vinnie Moore (track 1)|Bass|vinnie moore (track 3)")]
    [InlineData(", ,Bass", "Track 1|Track 2|Bass")]
    public void ANameThatIsNotAlone_GetsItsNumber_AndATrackWithoutANameIsItsNumber(string names, string shown)
    {
        var score = Song(names.Split(','));

        Assert.Equal(shown.Split('|'), ShownTrackNames.Of(score));
        Assert.Equal(shown.Split('|'), score.Tracks.Select(ShownTrackNames.Of));
    }

    [Fact]
    public void ThePartOfASong_NamesTheTrackByItsNumberInTheSong()
    {
        var part = Song("Vinnie Moore", "Vinnie Moore");
        SongTrackNumbers.Remember(part.Tracks[0], 2);
        SongTrackNumbers.Remember(part.Tracks[1], 3);

        Assert.Equal(["Vinnie Moore (track 2)", "Vinnie Moore (track 3)"], ShownTrackNames.Of(part));
    }

    [Fact]
    public void TheCatalogue_TellsTheTracksApart()
    {
        Assert.Equal("Track 1: Standard; Track 2: Standard", SongFacts.Read(Song("", "")).TuningText);
        Assert.Equal("Lead (track 1): Standard; Lead (track 2): Standard; Bass: Standard", SongFacts.Read(Song("Lead", "Lead", "Bass")).TuningText);
    }

    [Fact]
    public void ARefusalOfARetune_NamesTheTrackByItsNumber()
    {
        var score = Song("Vinnie Moore", "Vinnie Moore", "Vinnie Moore");
        var high = score.Tracks[2].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        (high.String, high.Fret) = (6, 24);

        var problem = Assert.Throws<PitchException>(() => Repitcher.Apply(score, new PitchPlan { Semitones = 11 }));

        Assert.Contains("Bar 2, track \"Vinnie Moore (track 3)\"", problem.Message);
    }

    [Fact]
    public void TheListsOfTheEditor_ShowTheSameNames()
    {
        var song = Song("Lead", "", "Lead");
        string[] shown = ["Lead (track 1)", "Track 2", "Lead (track 3)"];
        var screen = new EditorScreen(new EditorSong(song, "", SongPlace.New, [], []));

        Assert.Equal(shown, RollTrackList.RowsOf(song, [0], 0).Select(row => row.Name));
        Assert.Equal(shown, StatusPicks.Choices(screen, StatusPickKind.Track).Select(choice => choice.Label));
        Assert.Equal("Lead (track 1)", new EditorToolbar(screen).Status().Track);
    }

    [Fact]
    public void TheSongCheck_NamesTheTrack_InTheRowAndInTheSentence()
    {
        var song = Song("Lead", "");
        // Above the highest fret of a guitar.
        song.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Fret = 40;

        var problem = Assert.Single(SongCheck.Run(song), problem => problem.Kind == SongCheckKind.OutOfRange);

        Assert.Contains("is outside the range of Track 2 (", problem.Detail);
        Assert.Contains(new SongCheckWindowState(new EditorScreen(new EditorSong(song, "", SongPlace.New, [], []))).Rows, row => row.TrackName == "Track 2");
    }

    [Fact]
    public void Compare_PairsByTheRealNames_AndShowsTheOthersByNumber()
    {
        var compared = SongCompare.Find(Song("Lead", "", ""), Song("Lead"));

        Assert.Equal(["Track 2", "Track 3"], compared.TracksOnlyInFirst);
        Assert.Equal(1, compared.TracksCompared);
    }

    [Fact]
    public void TheButtonsOfTheTrackStrip_SpeakTheShownName_WhichFollowsARename()
    {
        string view = AppSource.File("EditorView.xaml");
        foreach (string words in new[] { "Show", "Mute", "Solo", "Volume of", "Pan of", "Menu of" })
        {
            Assert.Contains($"{{Binding ShownName, StringFormat='{words} {{0}}'}}", view);
        }

        Assert.Contains("TrackChoices[index].Rename(tracks[index].Name, shownNames[index]);", AppSource.Method(AppSource.File("ViewModels/EditorViewModel.cs"), "private void RefreshTrackChoices()"));
    }
}
