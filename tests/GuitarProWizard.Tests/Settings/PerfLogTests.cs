using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using Melanchall.DryWetMidi.Common;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class PerfLogTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "perf-log-" + Guid.NewGuid().ToString("N"));

    private string LogPath => Path.Combine(folder, PerfLog.FileName);

    public void Dispose()
    {
        PerfLog.Configure(isOn: false, CrashLog.Folder);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void LineOf_SaysTheTime_TheKind_TheMilliseconds_WhatAndTheMemory()
    {
        string line = PerfLog.LineOf(new DateTime(2026, 12, 12, 3, 20, 1, 250), PerfLog.StartupKind, "first window shown", 812.34, "working set 145 MB");

        Assert.Equal("2026-12-12 03:20:01.250  startup     812.3 ms  first window shown  working set 145 MB", line);
    }

    [Fact]
    public void Off_EveryProbeReturnsAtOnce_AndNothingIsWritten()
    {
        PerfLog.Configure(isOn: false, folder);
        string activityBefore = PerfLog.LastActivity;

        PerfLog.StartupMark("first window shown");
        PerfLog.Write(PerfLog.InputKind, "key Z", 12);
        PerfLog.MemoryMark("closing");
        PerfLog.Activity("key Z");
        int runs = 0;
        PerfLog.Time(PerfLog.RollKind, "Roll open", () => runs++);
        Assert.Equal(1, runs);
        PerfLog.PlayRequested("Editor play");
        PerfLog.NoteOnSent();

        Assert.False(Directory.Exists(folder));
        Assert.Equal(activityBefore, PerfLog.LastActivity);
    }

    [Fact]
    public void On_WritesEveryKindOfLine_StartupMarksOnce_AndOnlyTheFirstNoteAfterPlay()
    {
        PerfLog.Configure(isOn: true, folder);

        PerfLog.StartupMark("first window shown");
        PerfLog.StartupMark("first window shown");
        PerfLog.Write(PerfLog.InputKind, "key Z", 12);
        PerfLog.Write(PerfLog.FreezeKind, "after key Z", 140);
        PerfLog.Time(PerfLog.RollKind, "Roll open", () => { });
        PerfLog.MemoryMark("closing");
        PerfLog.PlayRequested("Editor play");
        PerfLog.NoteOnSent();
        PerfLog.NoteOnSent();

        string[] lines = File.ReadAllLines(LogPath);
        Assert.Single(lines, line => line.Contains("first window shown", StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains("Editor play to first note-on", StringComparison.Ordinal));
        foreach (string kind in new[] { PerfLog.StartupKind, PerfLog.InputKind, PerfLog.FreezeKind, PerfLog.MemoryKind, PerfLog.PlayKind, PerfLog.RollKind })
        {
            Assert.Contains(lines, line => line.Contains($"  {kind} ", StringComparison.Ordinal));
        }

        Assert.Contains("working set", lines.Single(line => line.Contains(PerfLog.MemoryKind, StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Equal("Editor play", PerfLog.LastActivity);
    }
    private sealed class StillClock : IPlaybackClock
    {
        public double Milliseconds { get; set; }
    }

    private sealed class NoSound : ISoundOutput
    {
        public void Send(int message)
        {
        }
    }

    [Fact]
    public void On_TheEngineWritesPlayToFirstNoteOn_WhenItSendsTheFirstNote()
    {
        PerfLog.Configure(isOn: true, folder);
        var chunk = new Dry.TrackChunk(new Dry.NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100), new Dry.NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { DeltaTime = 480 });
        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk).Write(stream);
        var clock = new StillClock { Milliseconds = 1000 };
        var engine = new PlaybackEngine(new NoSound(), clock);

        PerfLog.PlayRequested("Engine test play");
        engine.Play(SoundTimeline.From(stream.ToArray()), 0);
        clock.Milliseconds = 1100;
        engine.Pump();

        Assert.Contains(File.ReadAllLines(LogPath), line => line.Contains("to first note-on", StringComparison.Ordinal));
    }
}
