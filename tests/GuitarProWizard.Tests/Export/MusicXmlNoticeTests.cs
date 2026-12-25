using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>The notice after a MusicXML export names what belongs to the bars, the beats and the song and is not in the file.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlNoticeTests
{
    private static Score Plain() => TestSongs.FromAlphaTex("\\title \"M\" . :4 1.1 2.1 3.1 4.1 | 5.1 6.1 7.1 8.1 |");

    private static Score WithEveryLoss()
    {
        var score = Plain();
        var staff = score.Tracks[0].Staves[0];
        var beats = staff.Bars[0].Voices[0].Beats;
        beats[0].Lyrics = ["la", "le"];
        staff.AddChord("c", new Chord { Name = "C" });
        beats[0].ChordId = "c";
        beats[1].Text = "softly";
        beats[1].Dynamics = DynamicValue.P;
        beats[2].Crescendo = CrescendoType.Crescendo;
        beats[3].Ottava = Ottavia._8va;
        beats[3].Slashed = true;
        score.MasterBars[0].AddFermata(0, new Fermata());
        score.MasterBars[1].Section = new Section { Marker = "A", Text = "Chorus" };
        score.MasterBars[1].AddDirection(Direction.JumpDaCapo);
        score.Artist = "Band";
        var first = staff.Bars[1].Voices[0].Beats[0];
        first.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 30 });
        return score;
    }

    [Fact]
    public void Notice_NamesEveryLossWithItsCount_JumpsFirst()
    {
        var notice = Assert.Single(MusicXmlWriter.Write(WithEveryLoss()).Notices);

        Assert.StartsWith("The MusicXML file does not hold: jump (1), ", notice);
        Assert.Contains("Without the jumps the song plays straight through.", notice);
        string[] losses =
        [
            "lyric syllable (2)", "chord name (1)", "text (1)", "dynamic change (2)", "crescendo or diminuendo (1)", "fermata (1)", "octave sign (1)",
            "section (1)", "sound change (1)", "slash (1)", "song information entry (1)",
        ];
        Assert.All(losses, loss => Assert.Contains(loss, notice));
    }

    [Fact]
    public void Notice_APlainSong_AndItsFileOpenedAgain_GiveNone()
    {
        var written = MusicXmlWriter.Write(Plain());

        Assert.Empty(written.Notices);
        Assert.Empty(MusicXmlWriter.Write(ScoreReader.Load(written.Bytes)).Notices);
    }
}
