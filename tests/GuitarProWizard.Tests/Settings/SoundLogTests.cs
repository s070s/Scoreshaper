using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class SoundLogTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "sound-log-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void LineOf_SaysTheNotes_TheSkippedOnes_TheLatest_AndTheLineTiming()
    {
        string line = SoundLog.LineOf(new DateTime(2026, 12, 10, 21, 5, 9), new PlayReport(312, 2, 14.4), 50);

        Assert.Equal("2026-12-10 21:05:09  notes 312, skipped late 2, most late 14 ms, play line 50 ms later", line);
    }

    [Fact]
    public void LineOf_WithTheEnginesName_EndsWithIt()
    {
        string line = SoundLog.LineOf(new DateTime(2026, 12, 10, 21, 5, 9), new PlayReport(312, 2, 14.4), 50, "ScoreShaper");

        Assert.Equal("2026-12-10 21:05:09  notes 312, skipped late 2, most late 14 ms, play line 50 ms later, sound ScoreShaper", line);
    }

    [Fact]
    public void Write_PutsTheEnginesNameInTheLineOfThePlay()
    {
        SoundLog.Write(folder, new PlayReport(3, 0, 0), 0, "Windows");

        Assert.EndsWith(", sound Windows", File.ReadAllLines(Path.Combine(folder, SoundLog.FileName))[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Write_AddsALinePerPlay_AndSkipsAPlayWithoutNotes()
    {
        SoundLog.Write(folder, new PlayReport(3, 0, 0), 0);
        SoundLog.Write(folder, new PlayReport(0, 0, 0), 0);
        SoundLog.Write(folder, new PlayReport(4, 0, 0), 0);

        var lines = File.ReadAllLines(Path.Combine(folder, SoundLog.FileName));
        Assert.Equal(2, lines.Length);
        Assert.Contains("notes 3,", lines[0], StringComparison.Ordinal);
        Assert.Contains("notes 4,", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Write_CutsTheFileBackToTheNewestLines_OnlyOnceItIsLong()
    {
        string path = Path.Combine(folder, SoundLog.FileName);
        int plays = 0;
        long lengthBefore = 0;
        long lengthAfter = 0;
        while (lengthAfter >= lengthBefore)
        {
            lengthBefore = lengthAfter;
            plays++;
            SoundLog.Write(folder, new PlayReport(plays, 0, 0), 0);
            lengthAfter = new FileInfo(path).Length;
        }

        // Only the write that crossed the limit cut the file back (every write before it only added a line).
        var lines = File.ReadAllLines(path);
        Assert.True(lengthBefore <= SoundLog.TrimAboveBytes);
        Assert.True(plays > SoundLog.LinesToKeep + 50);
        Assert.Equal(SoundLog.LinesToKeep, lines.Length);
        Assert.Contains($"notes {plays},", lines[^1], StringComparison.Ordinal);
        Assert.Contains($"notes {plays - SoundLog.LinesToKeep + 1},", lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void AudioLineOf_SaysTheFileTheOffsetTheTwoDelaysAndWhatTheAudiosDelayCut()
    {
        string line = SoundLog.AudioLineOf(new DateTime(2026, 12, 20, 9, 30, 1), "band.mp3", 1.5, 40, 20, 0);

        Assert.Equal("2026-12-20 09:30:01  audio band.mp3, offset 1.5 s, sound delay 40 ms, audio delay 20 ms, start cut by 0.0 ms", line);
    }

    [Fact]
    public void WriteAudio_AddsTheNoteBesideTheLineOfThePlay()
    {
        SoundLog.Write(folder, new PlayReport(3, 0, 0), 0);
        SoundLog.WriteAudio(folder, SoundLog.AudioLineOf(new DateTime(2026, 12, 20, 9, 30, 1), "band.wav", 0, 0, 30, 20));

        var lines = File.ReadAllLines(Path.Combine(folder, SoundLog.FileName));
        Assert.Equal(2, lines.Length);
        Assert.Contains("audio band.wav, offset 0 s, sound delay 0 ms, audio delay 30 ms, start cut by 20.0 ms", lines[1], StringComparison.Ordinal);
    }
}
