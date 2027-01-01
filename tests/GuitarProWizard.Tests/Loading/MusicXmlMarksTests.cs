using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Muted strings, jumps, cue notes, linked staves and chord names of a MusicXML song.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlMarksTests
{
    private const string FourFour = "<time><beats>4</beats><beat-type>4</beat-type></time>";
    private const string XHead = "<notehead>x</notehead>";
    private const string Segno = "<segno/>";
    private const string Coda = "<coda/>";

    private static byte[] Song(params string[] parts)
    {
        // With their MIDI sound, or a run also says that the file does not name the instruments.
        string list = string.Concat(parts.Select((_, index) => $"<score-part id=\"P{index + 1}\"><part-name>Part {index + 1}</part-name>"
            + $"<score-instrument id=\"P{index + 1}-I1\"><instrument-name>Piano</instrument-name></score-instrument>"
            + $"<midi-instrument id=\"P{index + 1}-I1\"><midi-program>1</midi-program></midi-instrument></score-part>"));
        string bodies = string.Concat(parts.Select((part, index) => $"<part id=\"P{index + 1}\">{part}</part>"));
        return Encoding.UTF8.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>{list}</part-list>{bodies}</score-partwise>");
    }

    /// <summary>The bars of one part; the first starts with the attributes. A quarter note is two divisions long.</summary>
    private static string Bars(string attributes, params string[] bars) => string.Concat(bars.Select((bar, index) =>
        $"<measure number=\"{index + 1}\">{(index == 0 ? $"<attributes><divisions>2</divisions>{FourFour}{attributes}</attributes>" : "")}{bar}</measure>"));

    private static string Note(string step, int duration, string type, string extra = "", int octave = 4, int staff = 1, string before = "")
    {
        // The staff stands before the notations, where alphaTab makes the beat.
        string place = $"<staff>{staff}</staff>";
        string rest = extra.Contains("<notations>", StringComparison.Ordinal) ? extra.Replace("<notations>", place + "<notations>") : extra + place;
        return $"<note>{before}<pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>{duration}</duration><voice>{(staff == 1 ? 1 : 5)}</voice>"
            + $"<type>{type}</type>{rest}</note>";
    }

    private static string Whole(string step = "C") => Note(step, 8, "whole");

    private static string Tab(int stringNumber, int fret, string tied = "") =>
        $"<notations>{tied}<technical><string>{stringNumber}</string><fret>{fret}</fret></technical></notations>";

    private static string Tuning(int number = 0)
    {
        (string Step, int Octave)[] strings = [("E", 2), ("A", 2), ("D", 3), ("G", 3), ("B", 3), ("E", 4)];
        string lines = string.Concat(strings.Select((tuning, index) =>
            $"<staff-tuning line=\"{index + 1}\"><tuning-step>{tuning.Step}</tuning-step><tuning-octave>{tuning.Octave}</tuning-octave></staff-tuning>"));
        string attribute = number > 0 ? $" number=\"{number}\"" : "";
        return $"<clef{attribute}><sign>TAB</sign><line>5</line></clef><staff-details{attribute}><staff-lines>6</staff-lines>{lines}</staff-details>";
    }

    private static List<Beat> Beats(Score score, int track = 0, int staff = 0) =>
        score.Tracks[track].Staves[staff].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => !beat.IsEmpty).ToList();

    private static List<Note> Notes(Score score) => Beats(score).SelectMany(beat => beat.Notes).ToList();

    private static List<string> Places(Score score) => Beats(score)
        .Select(beat => $"{(beat.Notes.Count == 0 ? "r" : beat.Notes[0].IsTieDestination ? "~" : "n")}@{beat.Voice.Bar.Index}:{(int)beat.DisplayStart}"
            + $"{(beat.Chord is null ? "" : " " + beat.Chord.Name)}")
        .ToList();

    private static List<Melanchall.DryWetMidi.Interaction.Note> MidiNotes(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes()];

    // ----- Muted strings -----

    [Fact]
    public void XHeads_OnStrings_OpenAsMutedNotes_ThatSoundShort_AndStayMutedInTheGuitarProFile()
    {
        string bar = Note("G", 2, "quarter", XHead + Tab(1, 3)) + Note("C", 2, "quarter", XHead + Tab(2, 1), before: "<chord/>")
            + Note("E", 2, "quarter", "<notehead>normal</notehead>" + Tab(1, 0))
            + Note("F", 2, "quarter", XHead + Tab(1, 1, "<tied type=\"start\"/>")) + Note("F", 2, "quarter", Tab(1, 1, "<tied type=\"stop\"/>"));

        var score = ScoreReader.Load(Song(Bars(Tuning(), bar)));

        Assert.Equal([true, true, false, true, true], Notes(score).Select(note => note.IsDead));
        Assert.All(Notes(score), note => Assert.False(note.Style?.NoteHead is MusicFontSymbol.NoteheadXBlack));
        Assert.Equal([true, true, false, true, true], Notes(TestSongs.RoundTrip(score)).Select(note => note.IsDead));
        Assert.True(MidiNotes(score)[0].Length < 480);
    }

    [Fact]
    public void XHeads_WithoutStrings_KeepTheirHead_AndAreNotMuted()
    {
        var score = ScoreReader.Load(Song(Bars("", Note("C", 8, "whole", XHead))));

        var note = Assert.Single(Notes(score));
        Assert.False(note.IsDead);
        Assert.Equal(MusicFontSymbol.NoteheadXWhole, note.Style?.NoteHead);
    }

    [Fact]
    public void XHeads_OfDrums_AreNotMuted()
    {
        const string cymbal = "<note><unpitched><display-step>G</display-step><display-octave>5</display-octave></unpitched>"
            + "<duration>8</duration><voice>1</voice><type>whole</type><notehead>x</notehead></note>";

        var score = ScoreReader.Load(Song(Bars("<clef><sign>percussion</sign></clef>", cymbal)));

        Assert.False(Assert.Single(Notes(score)).IsDead);
    }

    [Fact]
    public void ANormalHead_IsNotKept_SoAGhostNoteFollowsANewLength()
    {
        string bar = Note("C", 2, "quarter", "<notehead parentheses=\"yes\">normal</notehead>") + Note("D", 6, "half", "<dot/>");

        var note = Notes(ScoreReader.Load(Song(Bars("", bar))))[0];

        Assert.True(note.IsGhost);
        Assert.Null(note.Style?.NoteHead);
    }

    // ----- Jumps -----

    private static string Sign(string words, string sound, string symbol = "") =>
        "<direction>" + (symbol.Length > 0 ? $"<direction-type>{symbol}</direction-type>" : "")
        + (words.Length > 0 ? $"<direction-type><words>{words}</words></direction-type>" : "") + $"<sound {sound}/></direction>";

    private static string PlayedOrder(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return string.Join(" ", played.Select(bar => bar.Bar.Index + 1));
    }

    private static string Signs(Score score) => string.Join(" ", score.MasterBars
        .SelectMany(bar => Enum.GetValues<Direction>().Where(direction => bar.Directions?.Has(direction) == true).Select(direction => $"{bar.Index + 1}:{direction}")));

    private static List<string> Texts(Score score) => score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
        .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Select(beat => beat.Text).OfType<string>().Where(text => text.Length > 0).ToList();

    private static void AssertJumps(byte[] song, string signs, string order)
    {
        var score = ScoreReader.Load(song);

        Assert.Equal(signs, Signs(score));
        Assert.Equal(order, PlayedOrder(score));
        Assert.Empty(Texts(score));
        Assert.Equal(signs, Signs(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void DaCapoAlFine_InEveryPart_WithWordsBehindTheLastNote_IsSetOnce_AndLeavesNoText()
    {
        string part = Bars("", Whole(), Whole() + Sign("Fine", "fine=\"yes\""), Whole() + Sign("D.C. al Fine", "dacapo=\"yes\""), Whole());

        AssertJumps(Song(part, part), "2:TargetFine 3:JumpDaCapoAlFine", "1 2 3 1 2");
    }

    [Fact]
    public void DalSegnoAlCoda_WithToCoda_PlaysTheCoda()
    {
        string part = Bars(
            "",
            Whole(),
            Sign("", "segno=\"segno\"", Segno) + Whole(),
            Whole() + Sign("To Coda", "tocoda=\"coda\""),
            Whole() + Sign("D.S. al Coda", "dalsegno=\"segno\""),
            Sign("", "coda=\"coda\"", Coda) + Whole());

        AssertJumps(Song(part), "2:TargetSegno 3:JumpDaCoda 4:JumpDalSegnoAlCoda 5:TargetCoda", "1 2 3 4 2 3 5");
    }

    [Fact]
    public void PlainDalSegno_GoesBackToTheSegno()
    {
        string part = Bars("", Whole(), Sign("", "segno=\"segno\"", Segno) + Whole(), Sign("D.S.", "dalsegno=\"segno\"") + Whole());

        AssertJumps(Song(part), "2:TargetSegno 3:JumpDalSegno", "1 2 3 2 3");
    }

    [Fact]
    public void ASecondSegnoName_GivesTheDoubleSigns()
    {
        string part = Bars(
            "",
            Sign("", "segno=\"a\"", Segno) + Whole(),
            Sign("", "segno=\"b\"", Segno) + Whole(),
            Sign("", "dalsegno=\"b\"") + Whole());

        var score = ScoreReader.Load(Song(part));

        Assert.Equal("1:TargetSegno 2:TargetSegnoSegno 3:JumpDalSegnoSegno", Signs(score));
    }

    [Fact]
    public void ASoundStraightInTheBar_TakesItsKindFromTheWords()
    {
        string words = "<direction><direction-type><words>D.C. al Fine</words></direction-type></direction><sound dacapo=\"yes\"/>";
        string part = Bars("", Whole() + "<sound fine=\"yes\"/>", Whole() + words);

        AssertJumps(Song(part), "1:TargetFine 2:JumpDaCapoAlFine", "1 2 1");
    }

    [Fact]
    public void TheWordFine_WithoutASound_StaysText()
    {
        var score = ScoreReader.Load(Song(Bars("", "<direction><direction-type><words>Fine</words></direction-type></direction>" + Whole())));

        Assert.Equal("", Signs(score));
        Assert.Equal(["Fine"], Texts(score));
    }

    [Fact]
    public void ASongWithoutSigns_IsGivenToTheReaderAsItIs()
    {
        byte[] song = Song(Bars("", "<direction><direction-type><words>Fine</words></direction-type></direction>" + Whole()));

        Assert.Same(song, MusicXmlJumpFixer.RemoveSignWords(song));
    }

    // ----- Cue notes -----

    private const string Cue = "<cue/>";

    private static string NotesOfCueCase(string name)
    {
        string quarter = Note("E", 2, "quarter", before: Cue);
        string half = Note("C", 4, "half", octave: 5);
        return name switch
        {
            "two quarters" => quarter + quarter + half,
            "chord" => quarter + Note("G", 2, "quarter", before: Cue + "<chord/>") + Note("D", 2, "quarter") + half,
            "grace" => $"<note><grace/>{Cue}<pitch><step>A</step><octave>4</octave></pitch><voice>1</voice><type>eighth</type></note>" + half + half,
            _ => Note("E", 8, "whole", before: Cue),
        };
    }

    [Theory]
    [InlineData("two quarters", "r@0:0,r@0:960,n@0:1920", 2)]
    [InlineData("chord", "r@0:0,n@0:960,n@0:1920", 2)]
    [InlineData("grace", "n@0:0,n@0:1920", 1)]
    [InlineData("whole bar", "r@0:0", 1)]
    public void CueNotes_BecomeRests_AndTheNotesAfterThemKeepTheirPlace(string name, string places, int cueNotes)
    {
        var warnings = new List<string>();

        var score = GuitarProWizard.Core.Batch.SongProcessor.ReadScore(Song(Bars("", NotesOfCueCase(name))), warnings, out _, warnsOfNoteRange: false);

        Assert.Equal(places.Split(','), Places(score));
        string kind = cueNotes == 1 ? "cue note" : "cue notes";
        Assert.Equal($"Not taken over from this MusicXML file: {cueNotes} {kind} (not played).", Assert.Single(warnings));
    }

    [Fact]
    public void TheSecondVoiceAfterACueNote_KeepsItsPlace()
    {
        string bar = Note("E", 4, "half", before: Cue) + Note("C", 4, "half") + "<backup><duration>8</duration></backup>"
            + "<note><pitch><step>C</step><octave>3</octave></pitch><duration>8</duration><voice>2</voice><type>whole</type></note>";

        var score = ScoreReader.Load(Song(Bars("", bar)));

        var second = Assert.Single(score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats);
        Assert.Equal(0, second.DisplayStart);
        Assert.Single(second.Notes);
    }

    [Fact]
    public void ASongWithoutCueNotes_IsGivenToTheReaderAsItIs()
    {
        byte[] song = Song(Bars("", Whole()));

        Assert.Same(song, MusicXmlCueFixer.Fix(song));
    }

    // ----- Linked staves -----

    private const string Name = "<harmony><root><root-step>C</root-step></root><kind>major</kind><staff>1</staff></harmony>";

    private static string Linked(int lastFret, string lastStep)
    {
        string notes = Name + Note("E", 4, "half") + Note("F", 4, "half");
        string tab = Note("E", 4, "half", Tab(1, 0), staff: 2) + Note(lastStep, 4, "half", Tab(1, lastFret), staff: 2);
        string attributes = "<staves>2</staves><clef number=\"1\"><sign>G</sign><line>2</line></clef>" + Tuning(2);
        return Bars(attributes, notes + "<backup><duration>8</duration></backup>" + tab);
    }

    [Fact]
    public void ANotesStaffWithItsLinkedTabStaff_BecomesOneStaff_ThatShowsBoth()
    {
        var score = ScoreReader.Load(Song(Linked(1, "F")));

        var staff = Assert.Single(score.Tracks[0].Staves);
        Assert.True(staff.ShowTablature);
        Assert.True(staff.ShowStandardNotation);
        Assert.Equal(["n@0:0 C", "n@0:1920"], Places(score));
        Assert.Equal(2, MidiNotes(score).Count);
        Assert.Equal(["n@0:0 C", "n@0:1920"], Places(TestSongs.RoundTrip(score)));
    }

    [Theory]
    [InlineData("one other note")]
    [InlineData("piano")]
    [InlineData("two tab staves")]
    public void OtherPairsOfStaves_StayTwoStaves(string name)
    {
        byte[] song = name switch
        {
            "one other note" => Song(Linked(3, "G")),
            "piano" => MusicXmlSongs.Piano(),
            _ => Song(Bars(
                "<staves>2</staves>" + Tuning(1) + Tuning(2),
                Note("E", 8, "whole", Tab(1, 0)) + "<backup><duration>8</duration></backup>" + Note("E", 8, "whole", Tab(1, 0), staff: 2))),
        };

        var score = ScoreReader.Load(song);

        Assert.Equal(2, score.Tracks[0].Staves.Count);
    }

    // ----- Chord names -----

    private static string Chord(string step, int offset = 0) =>
        $"<harmony><root><root-step>{step}</root-step></root><kind>major</kind>{(offset > 0 ? $"<offset>{offset}</offset>" : "")}</harmony>";

    private static string ChordCase(string name) => name switch
    {
        "over a whole note" => Chord("C") + Chord("G", 4) + Whole(),
        "three over a dotted half" => Chord("C") + Chord("F", 2) + Chord("G", 4) + Note("C", 6, "half", "<dot/>") + Note("D", 2, "quarter"),
        "over a rest" => Chord("C") + Chord("G", 4) + "<note><rest/><duration>8</duration><voice>1</voice><type>whole</type></note>",
        "behind the last note" => Note("C", 4, "half") + Note("D", 4, "half") + Chord("G") + "</measure><measure number=\"2\">" + Chord("C") + Whole(),
        _ => Chord("C") + Note("C", 4, "half") + Chord("G") + Note("D", 4, "half"),
    };

    [Theory]
    [InlineData("over a whole note", "n@0:0 C,~@0:1920 G", 1)]
    [InlineData("three over a dotted half", "n@0:0 C,~@0:960 F,~@0:1920 G,n@0:2880", 2)]
    [InlineData("over a rest", "r@0:0 C,r@0:1920 G", 0)]
    [InlineData("behind the last note", "n@0:0,n@0:1920 G,n@1:0 C", 3)]
    [InlineData("one name for each note", "n@0:0 C,n@0:1920 G", 2)]
    public void EveryChordName_StandsOnTheBeatOfItsPlace_AndTheSoundStays(string name, string places, int sounds)
    {
        var score = ScoreReader.Load(Song(Bars("", ChordCase(name))));

        Assert.Equal(places.Split(','), Places(score));
        Assert.Equal(sounds, MidiNotes(score).Count);
        Assert.Equal(places.Split(','), Places(TestSongs.RoundTrip(score)));
        Assert.Empty(MusicXmlChordPlaceFixer.WarningsFor(score));
    }

    [Fact]
    public void AChordNameInsideATriplet_IsNamedInOneWarning()
    {
        const string triplet = "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>";
        string bar = "<attributes><divisions>6</divisions></attributes>" + Chord("C") + Chord("G", 2) + Note("C", 4, "quarter", triplet)
            + Note("D", 4, "quarter", triplet) + Note("E", 4, "quarter", triplet) + Note("F", 12, "half");

        var score = ScoreReader.Load(Song(Bars("", bar)));

        Assert.Equal("Chord names left out, because no note can start at their place: G (bar 1).", Assert.Single(MusicXmlChordPlaceFixer.WarningsFor(score)));
        Assert.Equal("C", Beats(score)[0].Chord?.Name);
    }
}
