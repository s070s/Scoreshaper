using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A rehearsal mark of a MusicXML song is a section letter only when it is short; else it is the name.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlSectionNameTests
{
    private static Score Song(params string[] marks)
    {
        string bars = string.Concat(marks.Select((mark, index) =>
            $"<measure number=\"{index + 1}\">" +
            (index == 0 ? "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>" : "") +
            $"<direction><direction-type><rehearsal>{mark}</rehearsal></direction-type></direction>" +
            "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type></note></measure>"));
        return ScoreReader.Load(Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>Flute</part-name>" +
            $"</score-part></part-list><part id=\"P1\">{bars}</part></score-partwise>"));
    }

    private static List<string> Letters(Score score) => score.MasterBars.Select(bar => bar.Section?.Marker ?? "").ToList();

    private static List<string> Names(Score score) => score.MasterBars.Select(bar => bar.Section?.Text ?? "").ToList();

    [Fact]
    public void Words_ComeInAsNames_AndSectionToolsKeepThem()
    {
        var score = Song("Intro", "Verse", "Chorus", "Solo", "Chorus");

        Assert.Equal(["Intro", "Verse", "Chorus", "Solo", "Chorus"], Names(score));
        Assert.All(Letters(score), letter => Assert.Equal("", letter));
        Assert.Equal("No bar has a marker letter.", new RenumberMarkersCommand().Apply(score).Message);
        Assert.Empty(SectionLetters.DuplicateParts(score));
        Assert.Equal(["Intro", "Verse", "Chorus", "Solo", "Chorus"], BarInfoReader.Read(score).Select(bar => bar.Marker ?? "").ToList());
        Assert.True(new DuplicateSectionCommand(2).Apply(score).Success);
        Assert.Equal("Chorus 2", score.MasterBars[3].Section?.Text);
    }

    [Fact]
    public void ShortMarks_StayLetters_AndALongOneIsTheName()
    {
        var score = Song("A", "B1", "AA", "12", "A - Verse");

        Assert.Equal(["A", "B1", "AA", "12", ""], Letters(score));
        Assert.Equal(["", "", "", "", "A - Verse"], Names(score));
    }
}
