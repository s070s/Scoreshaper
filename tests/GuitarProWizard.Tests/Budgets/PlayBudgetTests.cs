using System.Diagnostics;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>
/// Budgets (owner 2026-12-11): Play to the first note-on handed to the output under 30 ms at p95, and a MIDI keyboard key to its note-on message in Core
/// (<see cref="LiveKeyPlayer"/>) under 30 ms at p95. The output makes no sound and the clock is a stopwatch, as in the Benchmarks play-probe; the Windows MIDI call,
/// the synth, the keyboard driver and the window's thread are not in these numbers.
/// </summary>
[Collection(BudgetCollection.Name)]
[Trait("Category", "Budget")]
public sealed class PlayBudgetTests(ITestOutputHelper output)
{
    private const double BudgetMilliseconds = 30;
    private const double GiveUpMilliseconds = 3000;
    private const int PlayRuns = 40;
    private const int MiddleBar = 500;
    private const int KeyEvents = 2000;
    private const int KeyWarmUps = 500;
    private const int LowestKey = 36;
    private const int KeyRange = 61;
    private const int KeyVelocity = 90;
    private const int GuitarProgram = 25;
    private const int NoteOnStatus = 0x90;

    /// <summary>An output that makes no sound: it only notes whether a note-on was sent.</summary>
    private sealed class NoteOnOutput : ISoundOutput
    {
        public bool HasNoteOn { get; set; }

        public void Send(int message)
        {
            bool isNoteOn = (message & 0xF0) == NoteOnStatus && ((message >> 16) & 0x7F) > 0;
            HasNoteOn |= isNoteOn;
        }
    }

    private sealed class StopwatchClock : IPlaybackClock
    {
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        public double Milliseconds => stopwatch.Elapsed.TotalMilliseconds;
    }

    [BudgetFact]
    public void PlayFromTheStart_HandsTheFirstNoteOnToTheOutputWithin30Ms()
    {
        var times = PlayTimes(bar: 0, fromFirstNote: true);
        Judge("Play from the start to first note-on", times);
    }

    [BudgetFact]
    public void PlayFromTheMiddle_HandsTheFirstNoteOnToTheOutputWithin30Ms()
    {
        var times = PlayTimes(MiddleBar, fromFirstNote: false);
        Judge("Play from the middle to first note-on", times);
    }

    /// <summary>One Play as the Editor does it (cursor, <see cref="EditorTransport.Begin"/>, engine), up to the first note-on; the song's own rest before its first note is left out.</summary>
    private static List<double> PlayTimes(int bar, bool fromFirstNote)
    {
        BudgetSupport.UseNormalPriority();
        using var screen = new EditorScreen(new EditorSong(BudgetSupport.ThousandBarScore(), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        using var transport = new EditorTransport(screen);
        Assert.True(transport.PrepareAhead(), "The song's sound could not be made.");
        var noteOnOutput = new NoteOnOutput();
        var engine = new PlaybackEngine(noteOnOutput, new StopwatchClock());
        var times = new List<double>();
        for (int run = -BudgetSupport.WarmUps; run < PlayRuns; run++)
        {
            screen.Cursor.GoToBar(bar);
            noteOnOutput.HasNoteOn = false;
            long requested = Stopwatch.GetTimestamp();
            var (start, problem) = transport.Begin(fromFirstNote: fromFirstNote);
            Assert.True(start is not null, problem);
            engine.SetSpeed(100);
            engine.SetLoop(null, null);
            engine.SetSilentChunks(start.SilentChunks);
            engine.Play(start.Sound, start.Milliseconds, start.Until, start.CountIn);
            while (!noteOnOutput.HasNoteOn && Stopwatch.GetElapsedTime(requested).TotalMilliseconds < GiveUpMilliseconds)
            {
                engine.Pump();
            }

            double elapsed = Stopwatch.GetElapsedTime(requested).TotalMilliseconds;
            Assert.True(noteOnOutput.HasNoteOn, "No note-on was handed to the output.");
            double rest = start.Sound.Events.First(message => message.IsNoteOn && message.Milliseconds >= start.Milliseconds).Milliseconds - start.Milliseconds;
            engine.Stop();
            transport.Pause();
            if (run >= 0)
            {
                times.Add(elapsed - rest);
            }
        }

        return times;
    }

    [BudgetFact]
    public void AMidiKey_IsAtTheOutputAsANoteOnWithin30Ms()
    {
        BudgetSupport.UseNormalPriority();
        var noteOnOutput = new NoteOnOutput();
        var keys = new LiveKeyPlayer(noteOnOutput, () => false);
        var voice = new LiveVoice(0, GuitarProgram, false);
        var times = new List<double>(KeyEvents);
        for (int index = -KeyWarmUps; index < KeyEvents; index++)
        {
            int key = LowestKey + (Math.Abs(index) % KeyRange);
            noteOnOutput.HasNoteOn = false;
            double milliseconds = BudgetSupport.Milliseconds(() => keys.Play(MidiInputEvent.NoteOn(key, KeyVelocity, index), voice));
            Assert.True(noteOnOutput.HasNoteOn, "A key gave no note-on.");
            keys.Play(MidiInputEvent.NoteOff(key, index), voice);
            if (index >= 0)
            {
                times.Add(milliseconds);
            }
        }

        Judge("MIDI key to note-on (LiveKeyPlayer)", times);
    }

    private void Judge(string label, List<double> times)
    {
        output.WriteLine(BudgetSupport.Line(label, times));
        double p95 = BudgetSupport.P95Of(times);
        Assert.True(p95 < BudgetMilliseconds, $"{label}: p95 {p95:0.00} ms is not under the {BudgetMilliseconds:0} ms budget.");
    }
}
