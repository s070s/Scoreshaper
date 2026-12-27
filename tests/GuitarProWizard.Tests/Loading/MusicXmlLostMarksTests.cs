using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Marks of a MusicXML song that are taken over on opening, and the one sentence about those that are not.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlLostMarksTests
{
    private const string Start = "Not taken over from this MusicXML file: ";

    /// <summary>One bar of quarter notes, as long as the notes.</summary>
    private static byte[] Song(string notes, string head = "")
    {
        int quarters = notes.Split("</note>").Length - 1;
        return Encoding.UTF8.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">{head}<part-list><score-part id=\"P1\"><part-name>Horn</part-name>"
            // With its MIDI sound, or a run also says that the file does not name the instrument.
            + "<score-instrument id=\"I1\"><instrument-name>Horn</instrument-name></score-instrument>"
            + "<midi-instrument id=\"I1\"><midi-program>61</midi-program></midi-instrument></score-part></part-list>"
            + $"<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>{quarters}</beats><beat-type>4</beat-type></time></attributes>"
            + $"{notes}</measure></part></score-partwise>");
    }

    private static string Quarter(string notations = "", string alter = "", string before = "")
    {
        string pitch = $"<pitch><step>E</step>{(alter.Length > 0 ? $"<alter>{alter}</alter>" : "")}<octave>4</octave></pitch>";
        string marks = notations.Length > 0 ? $"<notations>{notations}</notations>" : "";
        return $"<note>{before}{pitch}<duration>1</duration><voice>1</voice><type>quarter</type>{marks}</note>";
    }

    private static string Articulation(string name) => $"<articulations><{name}/></articulations>";

    private static string Technical(string name) => $"<technical><{name}/></technical>";

    private static List<Note> Notes(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).ToList();

    private static List<string> WarningsOfARun(byte[] song)
    {
        var warnings = new List<string>();
        SongProcessor.ReadScore(song, warnings, out _, warnsOfNoteRange: false);
        return warnings;
    }

    [Fact]
    public void FallsScoopsAndShortNotes_BecomeSlidesAndStaccato()
    {
        string notes = Quarter(Articulation("falloff")) + Quarter(Articulation("doit")) + Quarter(Articulation("scoop")) + Quarter(Articulation("plop"))
            + Quarter(Articulation("staccatissimo")) + Quarter(Articulation("spiccato")) + Quarter(Articulation("detached-legato")) + Quarter();

        var loaded = Notes(ScoreReader.Load(Song(notes)));

        Assert.Equal(
            [SlideOutType.OutDown, SlideOutType.OutUp, SlideOutType.None, SlideOutType.None, SlideOutType.None, SlideOutType.None, SlideOutType.None, SlideOutType.None],
            loaded.Select(note => note.SlideOutType));
        Assert.Equal(
            [SlideInType.None, SlideInType.None, SlideInType.IntoFromBelow, SlideInType.IntoFromAbove, SlideInType.None, SlideInType.None, SlideInType.None, SlideInType.None],
            loaded.Select(note => note.SlideInType));
        Assert.Equal([false, false, false, false, true, true, true, false], loaded.Select(note => note.IsStaccato));
        Assert.Equal(AccentuationType.Tenuto, loaded[6].Accentuated);
        Assert.Empty(WarningsOfARun(Song(notes)));
    }

    [Fact]
    public void ANoteWithASlideAlready_KeepsIt()
    {
        string slide = "<slide type=\"start\" number=\"1\"/>";
        string end = Quarter("<slide type=\"stop\" number=\"1\"/>");

        var plain = Notes(ScoreReader.Load(Song(Quarter(slide) + end)))[0];
        var marked = Notes(ScoreReader.Load(Song(Quarter(slide + Articulation("falloff")) + end)))[0];

        Assert.NotEqual(SlideOutType.None, plain.SlideOutType);
        Assert.Equal(plain.SlideOutType, marked.SlideOutType);
    }

    [Fact]
    public void TheOtherMarks_GetOneSentence_InARunAndInTheEditor()
    {
        byte[] song = Song(Quarter(Articulation("falloff")) + Quarter(Articulation("breath-mark")) + Quarter(Articulation("staccatissimo")) + Quarter(alter: "-0.5")
            + Quarter(Technical("snap-pizzicato")) + Quarter(Articulation("breath-mark")));
        string sentence = Start + "2 breath marks, 1 snap pizzicato, 1 quarter tone (played as the nearest plain note).";
        using var folder = new TempFolder("lostmarks");
        string path = Path.Combine(folder.Path, "horn.musicxml");
        File.WriteAllBytes(path, song);

        Assert.Equal([sentence], WarningsOfARun(song));
        var opened = EditorSongs.Open(path, folder.Path, folder.Path);
        Assert.Contains(sentence, opened.Song!.Warnings);
        Assert.Contains(sentence, opened.Song.Notice);
    }

    [Fact]
    public void MoreThanFiveKinds_NameFiveAndCountTheRest()
    {
        byte[] song = Song(Quarter(Articulation("breath-mark")) + Quarter(Technical("snap-pizzicato")) + Quarter(alter: "1.5") + Quarter(before: "<cue/>")
            + Quarter(Articulation("caesura")) + Quarter(Technical("stopped")) + Quarter("<ornaments><shake/></ornaments>") + Quarter("<ornaments><shake/></ornaments>"));

        Assert.Equal(
            [Start + "1 breath mark, 1 snap pizzicato, 1 quarter tone (played as the nearest plain note), 1 cue note (not played), 1 caesura and 3 other marks."],
            WarningsOfARun(song));
    }

    [Fact]
    public void AFileWithoutSuchMarks_AndAFileOfTheAppItself_GetNoSentence()
    {
        string ownHead = $"<identification><encoding><software>{MusicXmlWriter.SoftwareName}</software></encoding></identification>";

        Assert.Empty(WarningsOfARun(Song(Quarter(Articulation("staccato")) + Quarter(alter: "1"))));
        Assert.Empty(WarningsOfARun(Song(Quarter(Articulation("breath-mark")), ownHead)));
    }
}
