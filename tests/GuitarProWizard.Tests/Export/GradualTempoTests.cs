using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB-C04-B08: a gradual tempo mark slows down or speeds up to the next mark, in the sound, the lengths, the piano roll and the metronome.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class GradualTempoTests
{
    private const int Quarter = 960;
    private const int Bar = 4 * Quarter;
    private const string FourBars = ":4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    /// <summary>110 from bar 1, gradual to 70 at bar 3.</summary>
    private static Score Slowing(string song = FourBars)
    {
        var score = TestSongs.FromAlphaTex("\\tempo 110 . " + song);
        score.MasterBars[0].TempoAutomations.Clear();
        score.MasterBars[0].TempoAutomations.Add(Mark(110, isGradual: true));
        score.MasterBars[2].TempoAutomations.Add(Mark(70, isGradual: false));
        return score;
    }

    private static Automation Mark(double tempo, bool isGradual) =>
        new() { Type = AutomationType.Tempo, Value = tempo, RatioPosition = 0, IsLinear = isGradual, IsVisible = true };

    private static List<(long Time, double Tempo)> Tempos(Score score) =>
    [
        .. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is SetTempoEvent)
            .Select(timed => (timed.Time, Math.Round(60000000.0 / ((SetTempoEvent)timed.Event).MicrosecondsPerQuarterNote, 2))),
    ];

    private static double TempoAt(List<(long Time, double Tempo)> tempos, long tick) => tempos.Last(tempo => tempo.Time <= tick).Tempo;

    [Fact]
    public void AGradualMark_FallsBeatByBeatToTheNextMark_AndTheSongKeepsItsMark()
    {
        var score = Slowing();

        var tempos = Tempos(score);

        Assert.Equal([110, 105, 100, 95, 90, 85, 80, 75, 70], Enumerable.Range(0, 9).Select(beat => TempoAt(tempos, beat * Quarter)));
        Assert.Equal(tempos.Count, tempos.Select(tempo => tempo.Time).Distinct().Count());
        Assert.True(TestSongs.RoundTrip(score).MasterBars[0].TempoAutomations[0].IsLinear);
    }

    [Fact]
    public void ARepeat_GoesThroughTheChangeAgain()
    {
        var score = Slowing(":4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 |");

        var tempos = Tempos(score);

        Assert.Equal(90, TempoAt(tempos, Bar));
        Assert.Equal(90, TempoAt(tempos, 3 * Bar));
        Assert.Equal(70, TempoAt(tempos, 4 * Bar));
    }

    [Fact]
    public void Lengths_TheRollAndTheMetronome_FollowTheSound()
    {
        var score = Slowing();
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        var played = playback.PlayedBars();

        var timing = SongTiming.Read(score);
        var roll = RollTempoMap.From(score, RollTimeMap.From(score));

        Assert.Equal(played[^1].EndMilliseconds / 1000, timing.TotalSeconds, 2);
        Assert.InRange(Math.Abs(played[^1].EndMilliseconds - roll.MillisecondsAt(4 * Bar)), 0, 2);
        var clicks = playback.WithClicks().Events.Where(message => message.Chunk < 0 && message.IsNoteOn).Select(message => message.Milliseconds).ToList();
        Assert.InRange(Math.Abs(playback.MillisecondsAt(Quarter)!.Value - clicks[1]), 0, 1);
        Assert.InRange(Math.Abs(playback.MillisecondsAt(3 * Quarter)!.Value - clicks[3]), 0, 1);
    }

    [Fact]
    public void AFermataInsideTheChange_StaysSlowForItsWholeBeat()
    {
        var score = Slowing(":2 1.6 1.6 | 2.6 2.6 | 3.6 3.6 | 4.6 4.6 |");
        Assert.True(new FermataCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], FermataType.Medium).Apply(score).Success);

        var tempos = Tempos(score);

        Assert.True(TempoAt(tempos, Quarter) < 70, "the second quarter of the held half note is still held");
        Assert.Equal(100, TempoAt(tempos, 2 * Quarter));
    }

    [Fact]
    public void APartStartingInsideTheChange_BeginsAtTheTempoReached()
    {
        var score = Slowing();

        var bars = BarInfoReader.Read(score);

        Assert.Equal(90, bars[1].Tempo);
    }
}
