using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The search box and the All / Failed / Skipped chips above the results table, and the colour of each status pill.</summary>
public class ResultFilterTests
{
    private static readonly ResultLine[] MadeSongWithALeftOutPart = [Song("Made.gp"), new("Made.gp", "Part 2", false, false, true)];

    private static ResultLine Song(string name, bool failed = false, bool skipped = false) => new(name, "", true, failed, skipped);

    private static ResultLine Part(string song, string part, bool failed = false) => new(song, part, false, failed, false);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptySearch_ShowsEveryRow(string search) =>
        Assert.True(ResultFilter.IsShown(ResultChip.All, search, Song("Blue.gp"), []));

    [Fact]
    public void Search_IgnoresCaseAndSpacesAroundTheText() =>
        Assert.True(ResultFilter.IsShown(ResultChip.All, "  bLuE ", Song("Blue Moon.gp"), []));

    [Fact]
    public void Search_PartRowMatchesByItsOwnNameOrItsSongsName()
    {
        ResultLine part = Part("Blue Moon.gp", "Guitar 3 Chorus");

        Assert.True(ResultFilter.IsShown(ResultChip.All, "chorus", part, []));
        Assert.True(ResultFilter.IsShown(ResultChip.All, "moon", part, []));
        Assert.False(ResultFilter.IsShown(ResultChip.All, "verse", part, []));
    }

    [Fact]
    public void Search_SongRowStaysWhenOnlyOneOfItsPartsMatches()
    {
        ResultLine song = Song("Red.gp");
        ResultLine[] parts = [Part("Red.gp", "Part 1 Intro"), Part("Red.gp", "Part 2 Solo")];
        // The part rows carry their song's name, so "Red" would match them all; "solo" matches one part.
        Assert.True(ResultFilter.IsShown(ResultChip.All, "solo", song, parts));
        Assert.False(ResultFilter.IsShown(ResultChip.All, "chorus", song, parts));
    }

    [Fact]
    public void Chips_FailedAndSkippedShowOnlyTheirRows()
    {
        Assert.True(ResultFilter.IsShown(ResultChip.Failed, "", Song("A.gp", failed: true), []));
        Assert.False(ResultFilter.IsShown(ResultChip.Failed, "", Song("B.gp"), []));
        Assert.True(ResultFilter.IsShown(ResultChip.Skipped, "", Song("C.gp", skipped: true), []));
        Assert.False(ResultFilter.IsShown(ResultChip.Skipped, "", Song("A.gp", failed: true), []));
    }

    [Fact]
    public void Chips_SongRowStaysWhenAFailedPartMatches() =>
        Assert.True(ResultFilter.IsShown(ResultChip.Failed, "", Song("D.gp"), [Part("D.gp", "Part 2", failed: true)]));

    [Fact]
    public void ChipAndSearchTogether_BothMustFit()
    {
        ResultLine failed = Song("Blue.gp", failed: true);

        Assert.True(ResultFilter.IsShown(ResultChip.Failed, "blue", failed, []));
        Assert.False(ResultFilter.IsShown(ResultChip.Failed, "red", failed, []));
    }

    [Fact]
    public void Count_CountsSongsNotParts()
    {
        ResultLine[] lines = [Song("A.gp"), Part("A.gp", "Part 1", failed: true), Song("B.gp", failed: true), Song("C.gp", skipped: true), Song("D.gp", skipped: true)];

        ResultChipCounts counts = ResultFilter.Count(lines);

        Assert.Equal(new ResultChipCounts(4, 1, 2), counts);
        Assert.Equal(2, counts.Of(ResultChip.Skipped));
        Assert.Equal(4, counts.Of(ResultChip.All));
    }

    [Theory]
    [InlineData(true, "", true)]
    [InlineData(false, "", false)]
    [InlineData(false, "  ", false)]
    [InlineData(false, "bass", true)]
    [InlineData(true, "bass", true)]
    public void PartRow_ShowsInAClosedSongOnlyWhileASearchIsOn(bool isSongOpen, string search, bool expected) =>
        Assert.Equal(expected, ResultFilter.ShowsPartRow(isSongOpen, search));

    [Theory]
    [InlineData(FileStatus.Success, DoneKind.Plain, StatusPillKind.Done)]
    [InlineData(FileStatus.Pending, DoneKind.Plain, StatusPillKind.Done)]
    [InlineData(FileStatus.Success, DoneKind.Check, StatusPillKind.Check)]
    [InlineData(FileStatus.Success, DoneKind.SheetMissing, StatusPillKind.Check)]
    [InlineData(FileStatus.Cancelled, DoneKind.Plain, StatusPillKind.Check)]
    [InlineData(FileStatus.Success, DoneKind.Unchanged, StatusPillKind.Skipped)]
    [InlineData(FileStatus.Failed, DoneKind.Plain, StatusPillKind.Failed)]
    [InlineData(FileStatus.Skipped, DoneKind.Plain, StatusPillKind.Skipped)]
    [InlineData(FileStatus.Processing, DoneKind.Plain, StatusPillKind.Working)]
    public void Pill_FollowsTheStatus(FileStatus status, DoneKind doneKind, StatusPillKind expected) =>
        Assert.Equal(expected, ResultFilter.PillOf(status, doneKind));

    [Fact]
    public void Skipped_HidesASongThatWasMade_AlsoWhenOneOfItsPartsWasLeftOut()
    {
        ResultLine song = MadeSongWithALeftOutPart[0];
        ResultLine part = MadeSongWithALeftOutPart[1];

        Assert.False(ResultFilter.IsShown(ResultChip.Skipped, "", song, [part]));
        Assert.False(ResultFilter.IsShown(ResultChip.Skipped, "", part, []));
    }

    [Fact]
    public void Skipped_ShowsALeftOutSongWithItsParts()
    {
        ResultLine song = Song("Left.gp", skipped: true);
        ResultLine part = new("Left.gp", "Part 1", false, false, true, IsSongSkipped: true);

        Assert.True(ResultFilter.IsShown(ResultChip.Skipped, "", song, [part]));
        Assert.True(ResultFilter.IsShown(ResultChip.Skipped, "", part, []));
    }

    [Theory]
    [InlineData(ResultChip.All)]
    [InlineData(ResultChip.Failed)]
    [InlineData(ResultChip.Skipped)]
    public void EveryButton_ShowsAsManySongsAsItsNumberSays(ResultChip chip)
    {
        ResultLine[] songs = [MadeSongWithALeftOutPart[0], Song("Broken.gp", failed: true), Song("Left.gp", skipped: true)];
        ResultLine[] parts = [MadeSongWithALeftOutPart[1], Part("Broken.gp", "Part 1", failed: true)];

        int shown = songs.Count(song => ResultFilter.IsShown(chip, "", song, parts.Where(part => part.SongName == song.SongName)));

        Assert.Equal(ResultFilter.Count(songs.Concat(parts)).Of(chip), shown);
    }
}
