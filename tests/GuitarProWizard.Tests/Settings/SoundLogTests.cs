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
    public void Write_AddsALinePerPlay_KeepsOnlyTheNewest_AndSkipsAPlayWithoutNotes()
    {
        for (int play = 1; play <= SoundLog.LinesToKeep + 5; play++)
        {
            SoundLog.Write(folder, new PlayReport(play, 0, 0), 0);
        }

        SoundLog.Write(folder, new PlayReport(0, 0, 0), 0);

        var lines = File.ReadAllLines(Path.Combine(folder, SoundLog.FileName));
        Assert.Equal(SoundLog.LinesToKeep, lines.Length);
        Assert.Contains("notes 6,", lines[0], StringComparison.Ordinal);
        Assert.Contains($"notes {SoundLog.LinesToKeep + 5},", lines[^1], StringComparison.Ordinal);
    }
}
