using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Midi;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The one order of the repairs that run when a song is opened.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class LoadOrderTests
{
    private const byte Muted = 3;
    private const byte Tied = 2;

    [Fact]
    public void AnOldSong_WithAFalseNoteAndTwoLoudnesses_KeepsBothAndLosesTheNote()
    {
        var onlyGrace = new TestNote(1, 0) { HasNoKindAndFret = true, Grace = new TestGrace(3, 0) };
        var beat = new TestBeat { Notes = [onlyGrace, new TestNote(2, 5) { Loudness = 7 }, new TestNote(3, 7) { Loudness = 2 }, new TestNote(4, 7) { Loudness = 7 }] };

        var score = ScoreReader.Load(new OldSongBuilder().Build([[beat]]));

        var chord = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Single(found => found.GraceType == GraceType.None);
        Assert.Equal([2, 3, 4], chord.Notes.Select(note => (int)note.String).Order());
        Assert.Equal(DynamicValue.FF, chord.Dynamics);
        Assert.NotNull(NotePerformances.Get(chord.Notes.Single(note => note.String == 3))?.Velocity);
        Assert.All(ScoreFacts.AllNotes(score), note => Assert.True(note.Fret >= 0));
    }

    [Fact]
    public void AnOldSong_WithAnEmptyFirstBarAndALongBend_KeepsTheBend()
    {
        var builder = new OldSongBuilder { Tracks = [new TestTrack("A"), new TestTrack("B")] };
        var bent = new TestNote(3, 5) { Bend = [(0, 0), (10, 100), (20, 50), (30, 100), (60, 0)] };
        TestBeat[] beats = [new TestBeat { Duration = -2, Notes = [bent] }];

        var score = ScoreReader.Load(builder.Build([[], beats], [beats, beats]));

        var note = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.True(note.HasBend);
        Assert.InRange(note.BendPoints!.Count, 2, 4);
        Assert.Equal(4, note.BendPoints!.Max(point => point.Value));
        Assert.Equal(0, note.BendPoints![^1].Value);
    }

    [Theory]
    [InlineData("gp3")]
    [InlineData("gp4")]
    [InlineData("gp5")]
    [InlineData("gp")]
    [InlineData("musicxml")]
    [InlineData("alphatex")]
    [InlineData("midi")]
    public void AnOpenedSong_FinishedASecondTime_KeepsItsMusic(string kind)
    {
        foreach (var open in SongsOfKind(kind))
        {
            var score = open();
            string before = NotesOf(score);

            score.Finish(ScoreReader.CreateAlphaTabSettings());

            Assert.Equal(before, NotesOf(score));
        }
    }

    [Theory]
    [InlineData("gp3")]
    [InlineData("gp4")]
    [InlineData("gp5")]
    [InlineData("gp")]
    [InlineData("musicxml")]
    [InlineData("alphatex")]
    [InlineData("midi")]
    public void ASong_OpenedTwice_IsTheSameSong(string kind)
    {
        foreach (var open in SongsOfKind(kind))
        {
            Assert.Equal(FactsOf(open()), FactsOf(open()));
        }
    }

    [Fact]
    public void AMusicXmlPartOnTheDrumChannel_GetsNoSoundChange()
    {
        const string part = "<score-part id=\"P1\"><part-name>Kit</part-name><score-instrument id=\"I1\"><instrument-name>Kit</instrument-name></score-instrument>" +
            "<midi-instrument id=\"I1\"><midi-channel>10</midi-channel><midi-program>1</midi-program></midi-instrument></score-part>";
        string bar = $"<measure number=\"1\">{Attributes(4)}{Quarter("C")}" +
            "<direction><direction-type><words>x</words></direction-type><sound><midi-instrument id=\"I1\"><midi-program>31</midi-program></midi-instrument></sound></direction>" +
            $"{Quarter("D")}{Quarter("E")}{Quarter("F")}</measure>";

        var score = ScoreReader.Load(Xml(part, $"<part id=\"P1\">{bar}</part>"));

        Assert.True(score.Tracks[0].IsPercussion);
        // The sound the file asks for in the middle of the bar; alphaTab's own mark for the start sound may stay.
        Assert.DoesNotContain(ScoreFacts.AllBeats(score).SelectMany(beat => beat.Automations), mark => mark.Type == AutomationType.Instrument && mark.Value == 30);
    }

    [Fact]
    public void AMusicXmlShortBarInTheMiddle_HasItsTempoMarkAtTheRightPlace()
    {
        const string part = "<score-part id=\"P1\"><part-name>Guitar</part-name></score-part>";
        string full = Quarter("C") + Quarter("D") + Quarter("E") + Quarter("F");
        string bars = $"<measure number=\"1\">{Attributes(4)}{full}</measure>" +
            $"<measure number=\"2\" implicit=\"yes\">{Quarter("C")}<direction><sound tempo=\"90\"/></direction>{Quarter("D")}</measure>" +
            $"<measure number=\"3\">{full}</measure>";

        var score = ScoreReader.Load(Xml(part, $"<part id=\"P1\">{bars}</part>"));

        var mark = Assert.Single(score.MasterBars[1].TempoAutomations);
        Assert.Equal(2, (int)score.MasterBars[1].TimeSignatureNumerator);
        Assert.Equal(0.5, mark.RatioPosition, 3);
    }

    [Fact]
    public void AfterTheBarsWithoutAVoice_NoStepFinishesTheWholeSongAgain()
    {
        string core = CoreFolder();
        string reader = File.ReadAllText(Path.Combine(core, "Loading", "ScoreReader.cs")).ReplaceLineEndings("\n");
        int start = reader.IndexOf("VoicelessBarFixer.Fix(score);\n", StringComparison.Ordinal);
        Assert.True(start >= 0);
        string later = reader[(start + "VoicelessBarFixer.Fix(score);\n".Length)..reader.IndexOf("return score;", start, StringComparison.Ordinal)];
        foreach (var shared in Regex.Matches(later, @"\b(Repair\w+)\(").Select(match => match.Groups[1].Value).ToList())
        {
            int declared = reader.IndexOf($"static void {shared}(", StringComparison.Ordinal);
            later += reader[declared..reader.IndexOf("\n    }\n", declared, StringComparison.Ordinal)];
        }

        var sources = Directory.GetFiles(core, "*.cs", SearchOption.AllDirectories)
            .Select(path => File.ReadAllText(path).ReplaceLineEndings("\n"))
            .ToList();
        var names = Regex.Matches(later, @"\b([A-Z]\w+)\.\w+\(").Select(match => match.Groups[1].Value).Distinct().ToList();

        Assert.Contains("HeldNoteFixer", names);
        Assert.DoesNotContain(".Finish(", later);
        foreach (string name in names)
        {
            foreach (string source in sources)
            {
                var declaration = Regex.Match(source, $@"\bclass {name}\b");
                if (!declaration.Success)
                {
                    continue;
                }

                string body = source[declaration.Index..source.IndexOf("\n}", declaration.Index, StringComparison.Ordinal)];
                Assert.False(Regex.IsMatch(body, @"score\.Finish\(|\.Finish\(ScoreReader"), $"{name} finishes the whole song.");
            }
        }
    }

    private static string CoreFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "src", "GuitarProWizard.Core");
    }

    /// <summary>A set of small songs of one kind of file, each as a way to open it.</summary>
    internal static List<Func<Score>> SongsOfKind(string kind) => kind switch
    {
        "gp3" => OldSongs(300),
        "gp4" => OldSongs(406),
        "gp5" => [.. OldSongs(500), .. OldSongs(510)],
        "gp" => [OpenGuitarPro7()],
        "musicxml" =>
        [
            () => ScoreReader.Load(RichMusicXml()), () => ScoreReader.Load(MusicXmlSongs.Piano()), () => ScoreReader.Load(MusicXmlSongs.FiveVoices()),
            () => ScoreReader.Load(SignsAndChangesMusicXml()),
        ],
        "alphatex" => [() => ScoreReader.ImportAlphaTex(RichAlphaTex)],
        _ => [() => MidiImporter.ToScore(Midi(), [])],
    };

    private static List<Func<Score>> OldSongs(int version)
    {
        byte[] marks = MarksSong(version);
        byte[] bare = BareBarsSong(version);
        byte[] tracks = ManyTracksSong(version);
        return [() => ScoreReader.Load(marks), () => ScoreReader.Load(bare), () => ScoreReader.Load(tracks)];
    }

    private static byte[] MarksSong(int version)
    {
        byte[]? natural = version >= 400 ? [1] : null;
        var onlyGrace = new TestNote(1, 0) { HasNoKindAndFret = true, Grace = new TestGrace(3, 0) };
        var bent = new TestNote(3, 5) { Bend = [(0, 0), (10, 100), (20, 50), (30, 100), (60, 0)] };
        TestBeat[] first =
        [
            new TestBeat { Mix = new TestMix(Volume: 3, Pan: 4), Notes = [onlyGrace, new TestNote(2, 5) { Loudness = 7 }, new TestNote(3, 7) { Loudness = 2 }] },
            new TestBeat { Mix = new TestMix(Tempo: 90, Volume: 12, VolumeLength: 2, AllTracks: 1), Notes = [bent] },
            new TestBeat { Dive = 100, VibratoBits = 1, Notes = [new TestNote(4, 5) { HasVibrato = true, IsHammerOn = true }] },
            new TestBeat { Notes = [new TestNote(4, 7) { HasAccent = true, IsGhost = true, Harmonic = natural }] },
        ];
        TestBeat[] second =
        [
            new TestBeat { Notes = [new TestNote(2, 3) { Kind = Muted }, new TestNote(3, 2) { Grace = new TestGrace(3, 2) }] },
            new TestBeat { Notes = [new TestNote(2, 0) { Kind = Tied }] },
            new TestBeat { Mix = new TestMix(Tempo: 100), Notes = [new TestNote(5, 2)] },
            new TestBeat(),
        ];
        return new OldSongBuilder { Version = version }.Build([first], [second]);
    }

    private static byte[] BareBarsSong(int version)
    {
        var builder = new OldSongBuilder { Version = version, Tracks = [new TestTrack("A"), new TestTrack("B")] };
        var bent = new TestNote(3, 5) { Bend = [(0, 0), (60, 100)] };
        TestBeat[] notes = [new TestBeat { Duration = -2, Notes = [bent] }];
        TestBeat[] fade = [new TestBeat { Duration = -2, Mix = new TestMix(Volume: 2, AllTracks: 1), Notes = [new TestNote(2, 3)] }];
        return builder.Build([[], fade], [[], notes], [notes, notes]);
    }

    private static byte[] ManyTracksSong(int version)
    {
        var tracks = Enumerable.Range(1, 9)
            .Select(number => new TestTrack($"T{number}", number == 9 ? (byte)1 : (byte)0) { Channel = number == 9 ? 10 : number })
            .ToArray();
        var bent = new TestNote(3, 5) { Bend = [(0, 0), (60, 100)] };
        TestBeat[][] bar = [.. tracks.Select((_, index) => new[] { new TestBeat { Duration = -2, Notes = [index == 2 ? bent : new TestNote(1, 3)] } })];
        return new OldSongBuilder { Version = version, Tracks = tracks }.Build(bar, bar);
    }

    private const string RichAlphaTex = "\\title \"Order\" \\tempo 100 . " +
        "\\track \"Guitar\" :4 3.3{b (0 4)} 5.4{lr} 7.4{pm} 5.2{nh} | \\tempo 90 (3.6 5.5) -.6 5.3{h} 7.3{v} | :1 3.2 {tb (0 -4 0)} | " +
        "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4{dy pp} 3.4 r r | r r r r | :1 0.4 | " +
        "\\track \"Drums\" \\instrument percussion :4 36 38 42 38 | 36 36 36 36 | 38 r r r |";

    private static Func<Score> OpenGuitarPro7()
    {
        var made = ScoreReader.ImportAlphaTex(RichAlphaTex);
        var beats = made.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        beats[1].Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 30, IsLinear = false });
        beats[2].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 5, IsLinear = false });
        byte[] bytes = TestSongs.ToGuitarProBytes(made);
        return () => ScoreReader.Load(bytes);
    }

    private static string Attributes(int beats) =>
        $"<attributes><divisions>1</divisions><time><beats>{beats}</beats><beat-type>4</beat-type></time></attributes>";

    private static string Quarter(string step, string inside = "", string notations = "") =>
        $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>1</duration>{inside}<type>quarter</type>{notations}</note>";

    private static byte[] Xml(string partList, string parts) => Encoding.UTF8.GetBytes(
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>{partList}</part-list>{parts}</score-partwise>");

    private static byte[] RichMusicXml()
    {
        const string list = "<score-part id=\"P1\"><part-name>Lead  Guitar</part-name><score-instrument id=\"I1\"><instrument-name>Guitar</instrument-name></score-instrument>" +
            "<midi-instrument id=\"I1\"><midi-channel>1</midi-channel><midi-program>26</midi-program><volume>80</volume></midi-instrument></score-part>" +
            "<score-part id=\"P2\"><part-name>Clarinet</part-name></score-part>";
        const string tempo = "<direction><direction-type><metronome><beat-unit>quarter</beat-unit><beat-unit-dot/><per-minute>60</per-minute></metronome></direction-type></direction>";
        const string soft = "<direction><direction-type><dynamics><p/></dynamics></direction-type></direction>";
        const string hairpin = "<direction><direction-type><wedge type=\"crescendo\"/></direction-type></direction>";
        const string hairpinEnd = "<direction><direction-type><wedge type=\"stop\"/></direction-type></direction>";
        const string change = "<direction><direction-type><words>Dist</words></direction-type><sound><midi-instrument id=\"I1\"><midi-program>31</midi-program><volume>50</volume></midi-instrument></sound></direction>";
        const string pedal = "<direction><direction-type><pedal type=\"start\"/></direction-type></direction>";
        const string name = "<harmony><root><root-step>C</root-step></root><kind>major</kind><bass><bass-step>G</bass-step></bass></harmony>";
        const string tieStart = "<notations><tied type=\"start\"/></notations>";
        const string tieStop = "<notations><tied type=\"stop\"/><articulations><accent/></articulations></notations>";
        const string hammer = "<notations><technical><hammer-on type=\"start\"/></technical><arpeggiate direction=\"up\"/></notations>";
        const string bend = "<notations><technical><bend><bend-alter>2</bend-alter></bend></technical></notations>";

        string one = $"<measure number=\"1\">{Attributes(4)}{tempo}{soft}{pedal}{name}{Quarter("C")}{hairpin}{Quarter("D", notations: hammer)}{Quarter("E", notations: bend)}{hairpinEnd}" +
            $"{Quarter("F", "<tie type=\"start\"/>", tieStart)}</measure>";
        string two = $"<measure number=\"2\">{Quarter("F", "<tie type=\"stop\"/>", tieStop)}{change}{Quarter("G")}<note><cue/><pitch><step>A</step><octave>4</octave></pitch>" +
            $"<duration>1</duration><type>quarter</type></note><note print-object=\"no\"><pitch><step>B</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note></measure>";
        string three = $"<measure number=\"3\" implicit=\"yes\">{Quarter("C")}<direction><sound tempo=\"80\"/></direction>{Quarter("D")}</measure>";
        const string clarinet = "<attributes><divisions>1</divisions><key><fifths>2</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time>" +
            "<transpose><diatonic>-1</diatonic><chromatic>-2</chromatic></transpose></attributes>";
        string other = $"<measure number=\"1\">{clarinet}{Quarter("C")}{Quarter("D")}{Quarter("E")}{Quarter("F")}</measure>" +
            $"<measure number=\"2\">{soft}</measure><measure number=\"3\">{Quarter("C")}{Quarter("D")}</measure>";
        return Xml(list, $"<part id=\"P1\">{one}{two}{three}</part><part id=\"P2\">{other}</part>");
    }

    // A tremolo between two notes, a pedal over a bar line, a change of instrument inside a bar and a percent sign.
    private static byte[] SignsAndChangesMusicXml()
    {
        const string list = "<score-part id=\"P1\"><part-name>Reed</part-name></score-part>";
        const string half = "<time-modification><actual-notes>2</actual-notes><normal-notes>1</normal-notes></time-modification>";
        const string start = "<notations><ornaments><tremolo type=\"start\">2</tremolo></ornaments></notations>";
        const string stop = "<notations><ornaments><tremolo type=\"stop\">2</tremolo></ornaments></notations>";
        const string press = "<direction><direction-type><pedal type=\"start\"/></direction-type></direction>";
        const string lift = "<direction><direction-type><pedal type=\"stop\"/></direction-type></direction>";
        const string sax = "<attributes><transpose><chromatic>-9</chromatic></transpose></attributes>";
        const string sign = "<attributes><measure-style><measure-repeat type=\"start\">1</measure-repeat></measure-style></attributes>";
        string one = $"<measure number=\"1\">{Attributes(4)}{press}{Quarter("C", half, start)}{Quarter("E", half, stop)}{Quarter("F")}{Quarter("G")}</measure>";
        string two = $"<measure number=\"2\">{lift}{Quarter("C")}{Quarter("D")}{sax}{Quarter("E")}{Quarter("F")}</measure>";
        string three = $"<measure number=\"3\">{sign}{Quarter("C")}{Quarter("D")}{Quarter("E")}{Quarter("F")}</measure>";
        return Xml(list, $"<part id=\"P1\">{one}{two}{three}</part>");
    }

    private static byte[] Midi()
    {
        var tempo = (Tick: 0L, Event: (MidiEvent)new SetTempoEvent(600000));
        var later = (Tick: (long)MidiTestFiles.Bar, Event: (MidiEvent)new SetTempoEvent(500000));
        var guitar = MidiTestFiles.Chunk(
        [
            tempo,
            later,
            MidiTestFiles.ProgramAt(0, 27),
            MidiTestFiles.Control(0, 7, 90),
            .. MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 52),
            MidiTestFiles.Wheel(240, 4000),
            MidiTestFiles.Wheel(MidiTestFiles.Quarter, 0),
            .. MidiTestFiles.NoteEvents(MidiTestFiles.Quarter, 3 * MidiTestFiles.Bar, 55),
            MidiTestFiles.ProgramAt(2 * MidiTestFiles.Bar, 30),
        ]);
        var drums = MidiTestFiles.Chunk(
        [
            .. MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 36, 9),
            .. MidiTestFiles.NoteEvents(MidiTestFiles.Bar, MidiTestFiles.Bar + MidiTestFiles.Quarter, 38, 9),
        ]);
        return MidiTestFiles.BytesOf(guitar, drums);
    }

    /// <summary>Everything of a song that is heard or shown, without the ids, which differ from one opening to the next.</summary>
    internal static string FactsOf(Score score)
    {
        var facts = new StringBuilder();
        foreach (var track in score.Tracks)
        {
            var sound = track.PlaybackInfo;
            Line(facts, "track", track.Name, sound.Program, sound.Volume, sound.Balance, sound.PrimaryChannel, sound.SecondaryChannel, track.PercussionArticulations.Count);
            foreach (var staff in track.Staves)
            {
                Line(facts, "staff", staff.IsPercussion, string.Join(",", staff.Tuning), staff.Capo, staff.TranspositionPitch, staff.DisplayTranspositionPitch,
                    staff.StandardNotationLineCount, staff.ShowTablature, staff.ShowStandardNotation);
                foreach (var bar in staff.Bars)
                {
                    BarFactsOf(facts, bar);
                }
            }
        }

        foreach (var bar in score.MasterBars)
        {
            Line(facts, "master", bar.Index, bar.Start, bar.TimeSignatureNumerator, bar.TimeSignatureDenominator, bar.IsAnacrusis, bar.TripletFeel, SetBarlineCommand.IsDouble(bar),
                string.Join(",", bar.TempoAutomations.Select(mark => $"{mark.Value}@{mark.RatioPosition} {mark.IsLinear} {mark.IsVisible}")),
                string.Join(",", bar.Directions?.Select(direction => direction.ToString()) ?? []));
        }

        Line(facts, "midi", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(MidiWriter.ToBytes(score))));
        return facts.ToString();
    }

    // The notes with their bends and ties, and the whammy bar moves. Not the place a sound mark notes for itself, which alphaTab writes at each finishing.
    private static string NotesOf(Score score)
    {
        var facts = new StringBuilder();
        foreach (var beat in ScoreFacts.AllBeats(score))
        {
            Line(facts, "beat", beat.DisplayStart, beat.Duration, string.Join(",", beat.WhammyBarPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? []));
            foreach (var note in beat.Notes)
            {
                NoteFactsOf(facts, note);
            }
        }

        return facts.ToString();
    }

    private static void BarFactsOf(StringBuilder facts, Bar bar)
    {
        Line(facts, "bar", bar.Index, bar.Voices.Count, bar.KeySignature, bar.Clef,
            string.Join(",", bar.SustainPedals.Select(mark => $"{mark.PedalType}@{mark.RatioPosition}")));
        foreach (var beat in bar.Voices.SelectMany(voice => voice.Beats))
        {
            Line(facts, "beat", beat.Voice.Index, beat.Duration, beat.Dots, beat.TupletNumerator, beat.DisplayStart, beat.GraceType, beat.IsEmpty, beat.Dynamics,
                beat.Ottava, beat.Crescendo, beat.Slashed, beat.IsLetRing, beat.IsPalmMute, beat.Chord?.Name, beat.Text, beat.BrushType, beat.Vibrato,
                string.Join(",", beat.Automations.Select(mark => $"{mark.Type}={mark.Value}@{mark.RatioPosition}")),
                string.Join(",", beat.WhammyBarPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? []));
            foreach (var note in beat.Notes)
            {
                NoteFactsOf(facts, note);
            }
        }
    }

    private static void NoteFactsOf(StringBuilder facts, Note note)
    {
        var values = NotePerformances.Get(note);
        Line(facts, "note", note.String, note.Fret, note.RealValue, note.PercussionArticulation, note.IsTieDestination, note.TieOrigin is not null,
            note.TieDestination is not null, note.IsDead, note.IsGhost, note.IsHammerPullOrigin, note.SlideOutType, note.HarmonicType, note.HarmonicValue, note.Vibrato,
            note.Accentuated, note.Dynamics, note.IsLetRing, note.IsPalmMute, note.LeftHandFinger, note.BendType,
            string.Join(",", note.BendPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? []), values?.Velocity, values?.LengthTicks);
    }

    private static void Line(StringBuilder facts, params object?[] values) =>
        facts.AppendLine(string.Join("|", values.Select(value => Convert.ToString(value, CultureInfo.InvariantCulture))));
}
