using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class SeenFoldersTests
{
    private sealed class HandClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(int seconds) => now = now.AddSeconds(seconds);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void HasChanged_WhenAFolderCameOrWent(bool songsFolderExists, bool saveFolderExists)
    {
        var folders = new SeenFolders();
        folders.Saw(songsFolderExists: false, saveFolderExists: true);

        bool hasChanged = folders.HasChanged(songsFolderExists, saveFolderExists);

        Assert.True(hasChanged);
        Assert.False(folders.HasChanged(songsFolderExists, saveFolderExists));
    }

    [Fact]
    public void HasChanged_NotWhenTheAnswerIsTheSame()
    {
        var folders = new SeenFolders();
        folders.Saw(songsFolderExists: true, saveFolderExists: false);

        Assert.False(folders.HasChanged(songsFolderExists: true, saveFolderExists: false));
    }

    [Fact]
    public void MayCountAgain_NotMoreOftenThanEveryFiveSeconds()
    {
        var clock = new HandClock();
        var folders = new SeenFolders(clock);

        Assert.True(folders.MayCountAgain());
        clock.Advance(4);
        Assert.False(folders.MayCountAgain());
        clock.Advance(1);
        Assert.True(folders.MayCountAgain());
    }
}
