using System.Text;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Building;

/// <summary>Hammer-ons and slides lead to a next note, so a part that loses that note must lose the link.</summary>
public class PartLinkTests
{
    private const string Sevens = "7.6 7.6 7.6 7.6";
    private const string OtherString = "1.1 1.1 1.1 1.1";

    private static BarPool PoolFor(string alphaTex) => new(new ScoreSource(TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex))));

    private static Score Build(string alphaTex, params int[] bars) => ScoreBuilder.Build(PoolFor(alphaTex), bars, [0], new KeepSettings()).Score;

    private static List<AlphaTab.Model.Note> Notes(Score score, int bar) =>
        [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    private static List<(long Time, long Length, int Pitch)> MidiNotes(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => (note.Time, note.Length, (int)note.NoteNumber))];

    private static void AssertNoLinks(AlphaTab.Model.Note note)
    {
        Assert.False(note.IsHammerPullOrigin);
        Assert.False(note.IsHammerPullDestination);
        Assert.True(note.SlideOutType is SlideOutType.None);
        Assert.Null(note.SlideOrigin);
    }

    private static int Count(string text, string part) => Regex.Count(text, Regex.Escape(part));

    [Theory]
    [InlineData("sl")]
    [InlineData("ss")]
    [InlineData("h")]
    public void APartCutInsideALink_HasEveryNoteInItsMidiFile_AsItsReopenedFileDoes(string mark)
    {
        string song = $":4 3.6 3.6 3.6 5.6{{{mark}}} | {Sevens} |";
        // In all but the last list no bar 1 follows its bar 0, so every note is struck; the last one keeps the link twice.
        foreach (int[] bars in new int[][] { [0], [1], [1, 0], [0, 0, 0], [0, 1, 0, 1] })
        {
            var part = Build(song, bars);

            var reopened = TestSongs.RoundTrip(part);

            Assert.Equal(MidiNotes(reopened), MidiNotes(part));
            int joinedNotes = mark == "sl" && bars.Length == 4 ? 2 : 0;
            Assert.Equal(4 * bars.Length - joinedNotes, MidiNotes(part).Count);
            string musicXml = Encoding.UTF8.GetString(MusicXmlWriter.Write(part).Bytes);
            Assert.Equal(Count(musicXml, "<slide type=\"start\""), Count(musicXml, "<slide type=\"stop\""));
        }
    }

    [Theory]
    [InlineData("sl")]
    [InlineData("ss")]
    [InlineData("h")]
    public void ALinkFromTheLastNoteBeforeAGap_IsTakenOff(string mark)
    {
        var part = Build($":4 3.6 3.6 3.6 5.6{{{mark}}} | {OtherString} | {Sevens} |", 0, 2);

        AssertNoLinks(Notes(part, 0)[3]);
        AssertNoLinks(Notes(part, 1)[0]);
        var reopened = TestSongs.RoundTrip(part);
        AssertNoLinks(Notes(reopened, 0)[3]);
        AssertNoLinks(Notes(reopened, 1)[0]);
    }

    [Theory]
    [InlineData("sl")]
    [InlineData("h")]
    public void ALinkFromAnEarlierBeatOfTheBarBeforeAGap_IsTakenOff(string mark)
    {
        var part = Build($":4 3.6 3.6 5.6{{{mark}}} r | {OtherString} | {Sevens} |", 0, 2);

        AssertNoLinks(Notes(part, 0)[2]);
        AssertNoLinks(Notes(part, 1)[0]);
    }

    [Theory]
    [InlineData("sl")]
    [InlineData("h")]
    public void ALinkThatReachesPastThePartsEnd_IsTakenOff(string mark)
    {
        // The next note on the string is two bars on; the bar between them is in the part.
        var part = Build($":4 3.6 3.6 3.6 5.6{{{mark}}} | {OtherString} | {Sevens} |", 0, 1);

        AssertNoLinks(Notes(part, 0)[3]);
    }

    [Fact]
    public void ALinkBetweenBarsThatStayTogether_Stays()
    {
        var part = Build($":4 3.6 3.6 3.6 5.6{{h}} | {Sevens} | {OtherString} | {Sevens} |", 0, 1, 3);

        Assert.True(Notes(part, 0)[3].IsHammerPullOrigin);
        Assert.True(Notes(part, 1)[0].IsHammerPullDestination);
    }
}
