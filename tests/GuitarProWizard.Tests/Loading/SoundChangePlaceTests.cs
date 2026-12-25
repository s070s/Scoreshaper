using System.IO.Compression;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A sound change stands on the beat where the file places it, is played there and is saved there.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SoundChangePlaceTests
{
    private const long BarTicks = 3840;
    private const long QuarterTicks = 960;
    private const string ThreeBars = "\\title \"T\" . \\track \"G\" \\instrument 27 :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |";

    private static Beat BeatAt(Score score, int bar, int beat, int voice = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static void Change(Beat beat, int program, double place) =>
        beat.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = program, RatioPosition = place });

    /// <summary>The song as a Guitar Pro file holds it, read back: the raw writer keeps each place as it is given.</summary>
    private static Score Opened(Score score) => ScoreReader.Load(TestSongs.ToGuitarProBytes(score));

    private static List<(long Ticks, int Program)> ProgramChanges(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is ProgramChangeEvent)
            .Select(timed => (timed.Time, (int)((ProgramChangeEvent)timed.Event).ProgramNumber))];

    [Fact]
    public void AChangeAtPlace2_IsPlayedOnTheThirdBeat()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Change(BeatAt(score, 1, 0), 30, 2);

        var opened = Opened(score);

        Assert.Contains((BarTicks + (2 * QuarterTicks), 30), ProgramChanges(opened));
        Assert.DoesNotContain((BarTicks, 30), ProgramChanges(opened));
    }

    [Fact]
    public void TwoChangesInOneBar_ArePlayedAtTheirPlaces_AndAreBothKeptByASave()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Change(BeatAt(score, 1, 0), 30, 0);
        Change(BeatAt(score, 1, 1), 29, 3);

        var opened = Opened(score);
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(opened));

        foreach (var song in new[] { opened, saved })
        {
            Assert.Contains((BarTicks, 30), ProgramChanges(song));
            Assert.Contains((BarTicks + (3 * QuarterTicks), 29), ProgramChanges(song));
        }
    }

    [Fact]
    public void AChangeAfterTheLastNoteStart_StandsOnTheNextBar()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Change(BeatAt(score, 1, 0), 30, 3.5);

        var opened = Opened(score);

        Assert.Contains((2 * BarTicks, 30), ProgramChanges(opened));
    }

    [Fact]
    public void ASoundChangeInABarWhoseVoice1IsEmpty_IsPlayedAfterOpening()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\voice :1 3.6 | r | 3.6 | \\voice :1 5.6 | 5.6 | 5.6 |");
        BeatAt(score, 1, 0).IsEmpty = true;
        score.Finish(new AlphaTab.Settings());
        Change(BeatAt(score, 1, 0), 30, 0);

        var opened = Opened(score);

        Assert.True(opened.Tracks[0].Staves[0].Bars[1].Voices[0].IsEmpty);
        Assert.Contains((BarTicks, 30), ProgramChanges(opened));
    }

    [Fact]
    public void AChangeInVoice2_StandsOnThatVoicesBeatAtThePlace()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\voice :4 5.6 5.6 5.6 5.6 | r r r r | \\voice :4 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 |");
        foreach (var beat in score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats)
        {
            beat.IsEmpty = true;
        }

        score.Finish(new AlphaTab.Settings());
        Change(BeatAt(score, 1, 0, voice: 1), 30, 2);

        var opened = Opened(score);

        Assert.Contains((BarTicks + (2 * QuarterTicks), 30), ProgramChanges(opened));
    }

    [Fact]
    public void ASave_WritesThePlaceOfAnOldSongsChangeInQuarterNotes()
    {
        var quarter = new TestBeat { Notes = [new TestNote(1, 0)] };
        var changed = quarter with { Mix = new TestMix(Instrument: 30) };
        byte[] bytes = new OldSongBuilder().Build([[quarter, quarter, changed, quarter]]);

        byte[] saved = GuitarProWriter.ToBytes(ScoreReader.Load(bytes));

        using var zip = new ZipArchive(new MemoryStream(saved), ZipArchiveMode.Read);
        using var entry = zip.GetEntry("Content/score.gpif")!.Open();
        var places = XDocument.Load(entry).Descendants("Automation").Where(mark => mark.Element("Type")?.Value == "Sound")
            .Select(mark => mark.Element("Position")!.Value).ToList();
        Assert.Contains("2", places);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AChangeAfterABarsFirstBeat_ThatTheSavedSongLacks_IsNamed(int bar)
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        Change(BeatAt(score, bar, 2), 29, 0);

        var parts = GuitarProSounds.ChangedParts(score, TestSongs.FromAlphaTex(ThreeBars));

        Assert.Contains(parts, part => part.Contains($"sound change at bar {bar + 1}", StringComparison.Ordinal) && part.EndsWith("was dropped", StringComparison.Ordinal));
    }
}
