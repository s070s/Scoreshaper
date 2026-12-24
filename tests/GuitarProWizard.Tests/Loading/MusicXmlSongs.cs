using System.Text;

namespace GuitarProWizard.Tests;

/// <summary>Small MusicXML texts for songs that only this format can bring.</summary>
internal static class MusicXmlSongs
{
    private static string Note(string step, int octave, int voice, int staff, bool isChord = false) =>
        $"<note>{(isChord ? "<chord/>" : "")}<pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>1</duration><voice>{voice}</voice><type>quarter</type><staff>{staff}</staff></note>";

    private static string Bar(int number, string attributes, string[] right, string[] left) =>
        $"<measure number=\"{number}\">{attributes}" + string.Concat(right.Select(step => Note(step, 4, 1, 1))) +
        "<backup><duration>4</duration></backup>" + string.Concat(left.Select((step, index) => Note(step, number == 2 && index == 3 ? 4 : 3, 5, 2))) + "</measure>";

    private static byte[] Song(string bars) => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
        "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list>" +
        $"<part id=\"P1\">{bars}</part></score-partwise>");

    /// <summary>Two bars for two hands, numbered as MusicXML counts: the right hand in voice 1, the left hand in voice 5 on staff 2.</summary>
    public static byte[] Piano()
    {
        const string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>" +
            "<clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>";
        return Song(Bar(1, attributes, ["C", "D", "E", "F"], ["C", "D", "E", "F"]) + Bar(2, "", ["G", "A", "B", "C"], ["G", "A", "B", "C"]));
    }

    /// <summary>One bar on one staff with a quarter note in each of five voices; the fifth voice has a chord of two notes.</summary>
    public static byte[] FiveVoices()
    {
        const string attributes = "<attributes><divisions>1</divisions><time><beats>1</beats><beat-type>4</beat-type></time></attributes>";
        var notes = Enumerable.Range(1, 5).Select(voice => Note("C", 4, voice, 1));
        string bar = string.Join("<backup><duration>1</duration></backup>", notes) + Note("E", 4, 5, 1, isChord: true);
        return Song($"<measure number=\"1\">{attributes}{bar}</measure>");
    }
}
