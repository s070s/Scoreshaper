using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Key box means the key that sounds; a track written in another key says so under it (R12-N06-003).</summary>
[Collection(AlphaTabCollection.Name)]
public class WrittenKeyTextTests
{
    private const string Clarinet = "\\title \"T\" . \\track \"Clarinet\" \\instrument 71 :4 r r r r |";
    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 r r r r |";

    private static string TextOf(string song, int displayTransposition, bool concertPitch = false)
    {
        var score = TestSongs.FromAlphaTex(song);
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = displayTransposition;
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetConcertPitch(concertPitch);
        return new EditorSidePanel(screen, new EditorToolbar(screen)).WrittenKeyText;
    }

    // A written pitch of 2 semitones up is stored as a display transposition of -2.
    [Theory]
    [InlineData(-2, "The song sounds in C Major; this track is written in D Major.")]
    [InlineData(-3, "The song sounds in C Major; this track is written in Eb Major.")]
    [InlineData(-12, "")]
    [InlineData(0, "")]
    public void AStaffWrittenInAnotherKey_SaysBothKeys(int displayTransposition, string expected) =>
        Assert.Equal(expected, TextOf(Clarinet, displayTransposition));

    [Fact]
    public void ADrumTrack_SaysNothing() => Assert.Equal("", TextOf(Drums, -2));

    [Fact]
    public void ConcertPitch_SaysNothing() => Assert.Equal("", TextOf(Clarinet, -2, concertPitch: true));

    [Fact]
    public void ThePanel_ShowsTheLineUnderTheKeyBoxes_AndReadsItWithTheKeyBox()
    {
        string show = AppSource.Method(AppSource.File("ViewModels", "EditorSidePanelViewModel.cs"), "public void Show(");

        Assert.Contains("BarFields.Single(field => field.Field == PanelField.Key).HelpText = writtenKey;", show);
        Assert.Contains("BarFields.Single(field => field.Field == PanelField.KeyQuality).LineBelow = writtenKey;", show);
        Assert.Contains("AutomationProperties.HelpText=\"{Binding HelpText}\"", AppSource.File("EditorView.xaml"));
    }
}
