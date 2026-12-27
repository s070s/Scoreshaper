using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What the Song check says about a hammer-on (SS-QB10-C09-C03) and where a click on a line goes (SS-QB16-C09-C04); percentages (SS-QB9-C07-C05).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SongCheckPlaceTests
{
    private const string Header = "\\title \"C\" . \\track \"Guitar\" \\instrument 25 ";
    private const string TwoVoices = Header + "\\voice :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 | \\voice :4 3.5 3.5 5.5{h} r | 3.5 3.5 3.5 3.5 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static SongCheckRow RowOf(SongCheckWindowState state, SongCheckKind kind) => Assert.Single(state.Rows, row => row.Problem.Kind == kind);

    [Theory]
    [InlineData(":4 5.6{h} 7.5 7.6 r |", "the next note after fret 5 on string 6 is on another string")]
    [InlineData(":4 5.6{h} r 7.6 r |", "a rest follows fret 5 on string 6")]
    [InlineData(":4 5.6{h} 7.5 5.6 r |", "fret 5 on string 6 goes to the same fret")]
    public void AHammerOnWithoutANoteNextToIt_SaysWhatFollows(string bar, string detail)
    {
        var score = TestSongs.FromAlphaTex(Header + bar);

        var problem = Assert.Single(SongCheck.Run(score), item => item.Kind == SongCheckKind.HammerOn);

        Assert.Equal(detail, problem.Detail);
    }

    [Fact]
    public void ARow_NamesItsBeat_AndAClickGoesToTheNoteInItsVoice()
    {
        var screen = Open(TwoVoices);
        var state = new SongCheckWindowState(screen);
        var row = RowOf(state, SongCheckKind.HammerOn);
        var note = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[2].Notes[0];

        state.GoTo(row);

        Assert.StartsWith("beat 3: ", row.Text, StringComparison.Ordinal);
        Assert.Contains("beat 3: ", row.ToString(), StringComparison.Ordinal);
        Assert.Same(note.Beat, screen.Cursor.CurrentBeat);
        Assert.Equal(1, screen.Cursor.ActiveVoice);
    }

    [Fact]
    public void AnIncompleteTriplet_GoesToItsFirstNote()
    {
        var screen = Open(Header + ":4 3.6 :8 5.6 {tu 3} :4 8.6 3.6 3.6 |");
        var state = new SongCheckWindowState(screen);

        state.GoTo(RowOf(state, SongCheckKind.Tuplet));

        Assert.Same(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1], screen.Cursor.CurrentBeat);
    }

    [Fact]
    public void ABarLengthLine_GoesToTheFirstBeatOfItsVoice_AndSaysNoBeat()
    {
        var screen = Open(Header + "\\voice :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 | \\voice :4 3.5 3.5 3.5 3.5 | 3.5 3.5 |");
        var state = new SongCheckWindowState(screen);
        var row = RowOf(state, SongCheckKind.BarLength);

        state.GoTo(row);

        Assert.DoesNotContain("beat", row.Text, StringComparison.Ordinal);
        Assert.Same(screen.Score.Tracks[0].Staves[0].Bars[1].Voices[1].Beats[0], screen.Cursor.CurrentBeat);
    }

    [Fact]
    public void ARowWhoseBeatIsGone_GoesToTheBar()
    {
        var screen = Open(TwoVoices);
        var state = new SongCheckWindowState(screen);
        var row = RowOf(state, SongCheckKind.HammerOn);
        var gone = row with { Problem = row.Problem with { BeatIndex = 20 } };

        state.GoTo(gone);

        Assert.Equal(0, screen.Cursor.Bar);
        Assert.Same(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], screen.Cursor.CurrentBeat);
    }

    [Theory]
    [InlineData(398, 400, "99%")]
    [InlineData(400, 400, "100%")]
    [InlineData(1, 3, "33%")]
    [InlineData(0, 3, "0%")]
    public void APercentageSays100OnlyWhenEveryNoteIsInside(int inside, int total, string expected)
    {
        double share = inside / (double)total;

        Assert.Equal(expected, new ScaleFit(default, share, 0).ShareText);
        Assert.Equal(expected, new KeyResult { Candidates = [new MusicalKey(0, 0)], Coverage = share }.CoverageText);
    }
}
