using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Hidden notes of a MusicXML song are normal notes, and the spaces of its texts are normal spaces.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlHiddenAndSpaceTests
{
    private const string Hidden = " print-object=\"no\"";
    private const string PartName = "Lead Guitar";
    private const string LongTitle = "A Very Long Song Title That Has To Be Wrapped Between Two Of Its Words On The Sheet";

    private static string Note(string step, int duration, string type, int voice, bool isHidden = false, bool isChord = false, string inside = "") =>
        $"<note{(isHidden ? Hidden : "")}>{(isChord ? "<chord/>" : "")}<pitch><step>{step}</step><octave>4</octave></pitch>"
        + $"<duration>{duration}</duration><voice>{voice}</voice><type>{type}</type>{inside}</note>";

    private static string Quarters(params string[] steps) => string.Concat(steps.Select(step => Note(step, 6, "quarter", 1)));

    private static byte[] Song(string notes, string title = "My Song") => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
        + $"<work><work-title>{title}</work-title></work><part-list><score-part id=\"P1\"><part-name>{PartName}</part-name></score-part></part-list>"
        + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>6</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>"
        + $"{notes}</measure></part></score-partwise>");

    private const string Backup = "<backup><duration>24</duration></backup>";

    private static string NotesOfCase(string name)
    {
        const string Triplet = "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>";
        return name switch
        {
            "second voice" => Quarters("C", "D", "E", "F") + Backup
                + Note("G", 3, "eighth", 2, isHidden: true) + Note("A", 3, "eighth", 2, isHidden: true),
            "note of a chord" => Quarters("C") + Note("E", 6, "quarter", 1, isHidden: true, isChord: true) + Quarters("D", "E", "F"),
            "beat between" => Quarters("C") + Note("D", 6, "quarter", 1, isHidden: true) + Quarters("E", "F"),
            _ => Quarters("C", "D", "E", "F") + Backup
                + string.Concat(Enumerable.Repeat(Note("G", 2, "eighth", 2, isHidden: true, inside: Triplet), 3)),
        };
    }

    private static int MidiNotes(Score score) => MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Count;

    [Theory]
    [InlineData("second voice", 6, 2)]
    [InlineData("note of a chord", 5, 1)]
    [InlineData("beat between", 4, 1)]
    [InlineData("triplets", 7, 3)]
    public async Task HiddenNotes_AreNormalNotes_InARunAndAfterAnEditorSave(string name, int notes, int hidden)
    {
        using var folder = new TempFolder("hidden");
        string input = Path.Combine(folder.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.musicxml"), Song(NotesOfCase(name)));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        var score = ScoreReader.Load(Song(NotesOfCase(name)));

        var song = Assert.Single(result.Files);
        Assert.Equal(FileStatus.Success, song.Status);
        string warning = hidden == 1 ? "1 hidden note is shown." : $"{hidden} hidden notes are shown.";
        Assert.Contains(warning, ReportRows.Of(song)[0].Warnings);
        Assert.Equal(notes, MidiNotes(score));
        Assert.Equal(notes, ScoreFacts.CountNotes(TestSongs.RoundTrip(score)));
        Assert.Equal(warning, Assert.Single(HiddenNoteFixer.WarningsFor(score)));

        // An edit in the bar finishes its voices again.
        var first = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        first.Notes[0].IsPalmMute = true;
        BarRules.Finish([score.Tracks[0].Staves[0].Bars[0]]);
        string path = Path.Combine(folder.Path, "saved.gp");
        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out _);

        Assert.Equal("", problem);
        Assert.Equal(notes, ScoreFacts.CountNotes(ScoreReader.LoadFile(path)));
    }

    private static Score GuitarProSong(string trackName) =>
        TestSongs.RoundTrip(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"{trackName}\" \\instrument 27 :4 5.1 r r r |"));

    [Fact]
    public void TheTextsOfAMusicXmlSong_HaveNormalSpaces()
    {
        var score = ScoreReader.Load(Song(Quarters("C", "D", "E", "F"), "  A Long\n      Title "));

        Assert.Equal("A Long Title", score.Title);
        Assert.Equal(PartName, score.Tracks[0].Name);
        Assert.Equal("A Long Title - Lead Guitar", FileNamer.Render("{song} - {track}", new FileNameValues { Song = score.Title, Track = score.Tracks[0].Name }));
        Assert.Equal(LongTitle, ScoreReader.Load(Song(Quarters("C", "D", "E", "F"), LongTitle)).Title);
    }

    [Theory]
    [InlineData("\"Lead Guitar\", Bass")]
    [InlineData("\"Lead\u00A0Guitar\", Bass")]
    public void ARuleWithTwoWords_MatchesTheMusicXmlSongAndGuitarProSongs(string rule)
    {
        var parsed = TrackRule.Parse(rule);

        foreach (var score in new[] { ScoreReader.Load(Song(Quarters("C", "D", "E", "F"))), GuitarProSong(PartName), GuitarProSong("Lead\u00A0Guitar") })
        {
            Assert.True(parsed.Matches(score.Tracks[0]));
        }
    }

    [Fact]
    public void ARuleMadeFromTicks_MatchesAGuitarProSong()
    {
        var score = ScoreReader.Load(Song(Quarters("C", "D", "E", "F")));

        string? rule = TrackRuleBuilder.FromTicked([true], [score.Tracks[0].Name]);

        Assert.Equal("All", rule);
        var named = TrackRuleBuilder.FromTicked([true, false], [score.Tracks[0].Name, "Bass"]);
        Assert.True(TrackRule.Parse(named).Matches(GuitarProSong(PartName).Tracks[0]));
    }
}
