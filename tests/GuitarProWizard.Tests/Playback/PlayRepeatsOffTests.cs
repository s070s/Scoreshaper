using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Playback;

/// <summary>SS-QB-C04-C05: with Play repeats off every bar is played once, also the bars the repeats, endings and jumps would skip.</summary>
[Collection(AlphaTabCollection.Name)]
public class PlayRepeatsOffTests
{
    private const int Quarter = 960;
    private const int Bar = 4 * Quarter;

    private static MidiWriter.MidiDraft Straight(Score score) => MidiWriter.ToBytesInTwoSteps(score, playsRepeats: false);

    private static byte[] Finished(MidiWriter.MidiDraft draft) => MidiWriter.Finish(draft.Bytes, draft.TrackNames);

    private static SoundTimeline SoundOf(Score score) => SoundTimeline.From(Finished(Straight(score)));

    private static void AssertPlaysEveryBarOnce(Score score)
    {
        var draft = Straight(score);

        Assert.Equal(Enumerable.Range(0, score.MasterBars.Count), draft.PlayedBars.Select(played => (int)played.Bar.Index));
        Assert.Equal(score.MasterBars.Count * 4, SoundTimeline.From(Finished(draft)).Events.Count(message => message.IsNoteOn));
        Assert.All(draft.PlayedBars, played => Assert.Same(score.MasterBars[(int)played.Bar.Index], played.Bar));
    }

    [Fact]
    public void ADaCapoAlFine_PlaysTheBarsBehindIt_AndPlayStartsThere()
    {
        var score = TestSongs.FromBarFrets(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12);
        score.MasterBars[3].AddDirection(Direction.TargetFine);
        score.MasterBars[7].AddDirection(Direction.JumpDaCapoAlFine);
        var playback = new EditorPlayback(score) { PlaysRepeats = false };

        AssertPlaysEveryBarOnce(score);

        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        Assert.NotEmpty(playback.StartsInMilliseconds(0, new PlayPosition(8, 0)));
    }

    [Fact]
    public void ADalSegnoAlCoda_PlaysTheBarsBeforeTheCoda()
    {
        var score = TestSongs.FromBarFrets(1, 2, 3, 4, 5, 6, 7);
        score.MasterBars[0].AddDirection(Direction.TargetSegno);
        score.MasterBars[1].AddDirection(Direction.JumpDaCoda);
        score.MasterBars[3].AddDirection(Direction.JumpDalSegnoAlCoda);
        score.MasterBars[6].AddDirection(Direction.TargetCoda);

        AssertPlaysEveryBarOnce(score);
    }

    [Fact]
    public void AThirdEndingOfARepeatPlayedTwice_IsHeardOnce()
    {
        var score = TestSongs.FromAlphaTex("\\ro :4 1.6 1.6 1.6 1.6 | \\ae 1 \\rc 2 2.6 2.6 2.6 2.6 | \\ae 2 3.6 3.6 3.6 3.6 | \\ae 3 4.6 4.6 4.6 4.6 |");

        AssertPlaysEveryBarOnce(score);
    }

    [Fact]
    public void AnExactTiming_IsKept()
    {
        var score = TestSongs.FromAlphaTex("\\ro :4 1.6 1.6 1.6 1.6 | \\rc 2 2.6 2.6 2.6 2.6 |");
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[1].Notes[0], new NotePerformance { OffsetTicks = 30 });

        var notes = MidiFile.Read(new MemoryStream(Finished(Straight(score)))).GetNotes();

        Assert.Equal(8, notes.Count);
        Assert.Contains(notes, note => note.Time == Bar + Quarter + 30);
    }

    [Fact]
    public void AFermataOnTheLastBeatOfAFirstEnding_HoldsThatBeatOnly()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . \\ro :4 1.6 1.6 1.6 1.6 | \\ae 1 \\rc 2 2.6 2.6 2.6 2.6 | \\ae 2 3.6 3.6 3.6 3.6 |");
        var held = new FermataCommand([new SelectedItem(new BeatPosition(0, 0, 1, 0, 3), null)], FermataType.Medium);
        Assert.True(held.Apply(score).Success);

        var starts = SoundOf(score).Events.Where(message => message.IsNoteOn).Select(message => message.Milliseconds).ToList();

        Assert.Equal(2500, starts[8] - starts[4], 3);
        Assert.Equal([500, 500, 500], starts.Skip(8).Zip(starts.Skip(9), (first, second) => Math.Round(second - first)));
    }

    [Fact]
    public void ASoundChangeInTheSecondEnding_IsMade()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . \\ro :4 1.6 1.6 1.6 1.6 | \\ae 1 \\rc 2 2.6 2.6 2.6 2.6 | \\ae 2 3.6 3.6 3.6 3.6 |");
        var programs = new[] { 27, 30, 27 };
        for (int bar = 0; bar < programs.Length; bar++)
        {
            score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Add(
                new Automation { Type = AutomationType.Instrument, Value = programs[bar], IsLinear = false });
        }

        var events = SoundOf(score).Events;

        int programAtBar3 = events.Where(message => message.Kind == SoundEvent.ProgramKind && message.Milliseconds <= 4000).Select(message => (int)message.Data1).Last();
        Assert.Equal(27, programAtBar3);
    }
}
