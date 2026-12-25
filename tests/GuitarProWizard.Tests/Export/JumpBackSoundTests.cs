using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB5-C04-B02: after a repeat or a jump the tempo and sound of the bar that is played are in force, not the changed ones.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class JumpBackSoundTests
{
    private const int BarTicks = 3840;
    private const int ProgramChange = 128;
    private const string Bar = " :4 1.6 1.6 1.6 1.6 ";

    /// <summary>Four bars with a repeat over bars 2 and 3.</summary>
    private static Score Repeated(string thirdBarSigns = "") =>
        TestSongs.FromAlphaTex($"\\tempo 120 . \\instrument 25 {Bar}| \\ro{Bar}| {thirdBarSigns} \\rc 2{Bar}|{Bar}|");

    private static void AddChange(Score score, int bar, AutomationType type, double value) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Add(new Automation { Type = type, Value = value });

    private static double PlayedMilliseconds(Score score)
    {
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        return playback.PlayedBars()[^1].EndMilliseconds;
    }

    /// <summary>The values of one kind that hold at the start of each played bar, per channel, as a music program reads the file.</summary>
    private static List<int> AtBarStarts(Score score, int controller)
    {
        var events = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents().ToList();
        var values = new List<int>();
        var now = new Dictionary<int, int>();
        foreach (var timed in events)
        {
            if (timed.Event is ProgramChangeEvent program && controller == ProgramChange)
            {
                now[program.Channel] = program.ProgramNumber;
            }
            else if (timed.Event is ControlChangeEvent control && control.ControlNumber == controller)
            {
                now[control.Channel] = control.ControlValue;
            }
            else if (timed.Event is NoteOnEvent note && timed.Time % BarTicks == 0)
            {
                values.Add(now[note.Channel]);
            }
        }

        return values;
    }

    [Fact]
    public void ARepeat_GoesBackToTheTempoOfItsFirstBar()
    {
        var score = Repeated("\\tempo 60");

        Assert.Equal(18000, PlayedMilliseconds(score), 1.0);
    }

    [Fact]
    public void ADalSegno_GoesBackToTheTempoOfItsBar()
    {
        var score = TestSongs.FromAlphaTex($"\\tempo 120 . {Bar}|{Bar}| \\tempo 60 {Bar}|{Bar}|");
        score.MasterBars[1].AddDirection(Direction.TargetSegno);
        score.MasterBars[2].AddDirection(Direction.JumpDalSegno);

        Assert.Equal(18000, PlayedMilliseconds(score), 1.0);
    }

    [Theory]
    [InlineData(ProgramChange, AutomationType.Instrument, 30, 25, 30)]
    [InlineData(7, AutomationType.Volume, 4, 80, 32)]
    [InlineData(10, AutomationType.Balance, 2, 64, 16)]
    public void ASoundChangedInsideARepeat_IsSetBackForTheSecondRound(int controller, AutomationType type, double changed, int own, int after)
    {
        var score = Repeated();
        score.Tracks[0].PlaybackInfo.Volume = 10;
        score.Tracks[0].PlaybackInfo.Balance = 8;
        AddChange(score, 2, type, changed);

        var values = AtBarStarts(score, controller);

        // Played bars 1 2 3 2 3 4.
        Assert.Equal([own, own, after, own, after, after], values);
    }

    [Fact]
    public void WrittenOutRepeats_AlsoSetTheTracksOwnSoundAgain()
    {
        var score = Repeated();
        AddChange(score, 2, AutomationType.Instrument, 30);
        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(score)));

        var writtenOut = RepeatWriter.WriteOut(pool).Score;

        Assert.Equal([25, 25, 30, 25, 30, 30], AtBarStarts(writtenOut, ProgramChange));
    }
}
