using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A loudness mark, octave line, hairpin or slash sign of a MusicXML file counts for its own part and staff, from its own place.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlLoudnessTests
{
    private const string Attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";

    private const string Piano = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>" +
        "<clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>";

    private const string Backup = "<backup><duration>4</duration></backup>";

    private static string Note(int staff = 1, string notations = "") =>
        $"<note><pitch><step>C</step><octave>{(staff == 1 ? 5 : 3)}</octave></pitch><duration>1</duration><voice>{((staff - 1) * 4) + 1}</voice><type>quarter</type>" +
        $"<staff>{staff}</staff>{notations}</note>";

    private static string Quarters(int staff = 1) => string.Concat(Enumerable.Repeat(Note(staff), 4));

    private static string Both => Quarters() + Backup + Quarters(2);

    private static string Direction(string content, int? staff = null) =>
        $"<direction><direction-type>{content}</direction-type>{(staff is null ? "" : $"<staff>{staff}</staff>")}</direction>";

    private static string Mark(string dynamic, int? staff = null) => Direction($"<dynamics><{dynamic}/></dynamics>", staff);

    private static Score Load(params string[][] parts)
    {
        string list = string.Concat(parts.Select((_, index) => $"<score-part id=\"P{index + 1}\"><part-name>Part {index + 1}</part-name></score-part>"));
        string bodies = string.Concat(parts.Select((bars, index) =>
            $"<part id=\"P{index + 1}\">{string.Concat(bars.Select((bar, number) => $"<measure number=\"{number + 1}\">{bar}</measure>"))}</part>"));
        return ScoreReader.Load(Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>{list}</part-list>{bodies}</score-partwise>"));
    }

    private static List<Beat> Beats(Score score, int track, int staff = 0) =>
        score.Tracks[track].Staves[staff].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();

    private static List<DynamicValue> Loud(Score score, int track, int staff = 0) => Beats(score, track, staff).Select(beat => beat.Dynamics).ToList();

    private static List<DynamicValue> Times(int count, DynamicValue value) => Enumerable.Repeat(value, count).ToList();

    [Fact]
    public void APartWithoutMarks_StartsForte_AfterAPartThatEndsSoftly()
    {
        var score = Load([Attributes + Quarters() + Mark("pp")], [Attributes + Quarters()]);

        Assert.Equal(Times(4, DynamicValue.F), Loud(score, 1));
    }

    [Fact]
    public void AMarkOfTheRightHand_CountsFromItsPlace_AndLeavesTheLeftHandAlone()
    {
        var score = Load([Piano + Mark("p") + Note() + Note() + Mark("f", 1) + Note() + Note() + Backup + Quarters(2)]);

        Assert.Equal([DynamicValue.P, DynamicValue.P, DynamicValue.F, DynamicValue.F], Loud(score, 0));
        Assert.Equal(Times(4, DynamicValue.P), Loud(score, 0, 1));
    }

    [Fact]
    public void ASecondPartsOwnMark_CountsFromItsBarOn()
    {
        var score = Load([Attributes + Mark("ff") + Quarters(), Quarters()], [Attributes + Quarters(), Mark("p") + Quarters()]);

        Assert.Equal([.. Times(4, DynamicValue.F), .. Times(4, DynamicValue.P)], Loud(score, 1));
    }

    [Fact]
    public void AnOctaveLineAndAHairpin_StayOnTheirStaff_FromStartToStop()
    {
        string start = Direction("<octave-shift type=\"down\" size=\"8\"/>", 1) + Direction("<wedge type=\"crescendo\"/>", 1);
        string stop = Direction("<octave-shift type=\"stop\" size=\"8\"/>", 1) + Direction("<wedge type=\"stop\"/>", 1);
        var score = Load([Piano + start + Both, Both, Quarters() + stop + Backup + Quarters(2), Both]);

        Assert.All(Beats(score, 0).Take(12), beat => Assert.Equal((Ottavia._8va, CrescendoType.Crescendo), (beat.Ottava, beat.Crescendo)));
        Assert.All(Beats(score, 0).Skip(12), beat => Assert.Equal((Ottavia.Regular, CrescendoType.None), (beat.Ottava, beat.Crescendo)));
        Assert.All(Beats(score, 0, 1), beat => Assert.Equal((Ottavia.Regular, CrescendoType.None), (beat.Ottava, beat.Crescendo)));
    }

    [Fact]
    public void AHairpinWithoutAStop_DoesNotReachTheNextPart()
    {
        var score = Load([Attributes + Direction("<wedge type=\"diminuendo\"/>") + Quarters()], [Attributes + Quarters()]);

        Assert.All(Beats(score, 0), beat => Assert.Equal(CrescendoType.Decrescendo, beat.Crescendo));
        Assert.All(Beats(score, 1), beat => Assert.Equal(CrescendoType.None, beat.Crescendo));
    }

    [Fact]
    public void AnAccentInsideANote_CountsForThatNoteOnly()
    {
        string accented = Note(notations: "<notations><dynamics><sfz/></dynamics></notations>");
        var score = Load([Attributes + Mark("p") + Note() + accented + Note() + Note()]);

        Assert.Equal([DynamicValue.P, DynamicValue.SFZ, DynamicValue.P, DynamicValue.P], Loud(score, 0));
    }

    [Fact]
    public void AnAccentOnEveryQuarter_IsOnEveryQuarter_AndFpIsFollowedByPiano()
    {
        string accented = Mark("sfz") + Note();
        var score = Load([Attributes + Mark("p") + string.Concat(Enumerable.Repeat(accented, 4)), Mark("f") + Mark("fp") + Quarters()]);

        Assert.Equal([.. Times(4, DynamicValue.SFZ), DynamicValue.FP, .. Times(3, DynamicValue.P)], Loud(score, 0));
    }

    [Fact]
    public void ASlashSign_CountsForItsPartFromStartToStop()
    {
        static string Slash(string type) => $"<attributes><measure-style><slash type=\"{type}\"/></measure-style></attributes>";
        var score = Load([Attributes + Slash("start") + Quarters(), Slash("stop") + Quarters()], [Attributes + Quarters(), Quarters()]);

        Assert.Equal([true, true, true, true, false, false, false, false], Beats(score, 0).Select(beat => beat.Slashed));
        Assert.All(Beats(score, 1), beat => Assert.False(beat.Slashed));
    }
}
