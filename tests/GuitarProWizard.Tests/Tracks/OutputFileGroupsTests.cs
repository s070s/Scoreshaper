using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Tests.Tracks;

[Collection(AlphaTabCollection.Name)]
public class OutputFileGroupsTests
{
    [Fact]
    public void AllTogetherIsOneUnnamedGroup()
    {
        var score = TrackSongs.GuitarBassDrums();

        var groups = OutputFileGroups.Build(score, [0, 2], OutputFilesMode.AllTogether);

        var group = Assert.Single(groups);
        Assert.Equal("", group.Name);
        Assert.Equal([0, 2], group.TrackIndexes);
    }

    [Fact]
    public void OnePerTrackUsesTrackNames()
    {
        var score = TrackSongs.GuitarBassDrums();

        var groups = OutputFileGroups.Build(score, [0, 1, 2], OutputFilesMode.OnePerTrack);

        Assert.Equal(["Guitar", "Bass", "Drums"], groups.Select(group => group.Name));
        Assert.Equal([1], groups[1].TrackIndexes);
    }

    [Fact]
    public void OnePerTrackMakesRepeatedNamesUnique()
    {
        var score = TrackSongs.Build("\\track \"Gtr\" :4 0.6 r r r |", "\\track \"Gtr\" :4 0.6 r r r |");

        var groups = OutputFileGroups.Build(score, [0, 1], OutputFilesMode.OnePerTrack);

        Assert.Equal(["Gtr", "Gtr (2)"], groups.Select(group => group.Name));
    }

    [Fact]
    public void OnePerFamilyGroupsInFirstAppearanceOrder()
    {
        var score = TrackSongs.Build(
            "\\track \"Bass\" \\instrument 33 :4 0.4 r r r |",
            "\\track \"Lead\" :4 0.6 r r r |",
            "\\track \"Rhythm\" :4 0.6 r r r |");

        var groups = OutputFileGroups.Build(score, [0, 1, 2], OutputFilesMode.OnePerFamily);

        Assert.Equal(["Bass", "Guitars"], groups.Select(group => group.Name));
        Assert.Equal([1, 2], groups[1].TrackIndexes);
    }

    [Theory]
    [InlineData("Bass", "Bass", true, true)]
    [InlineData("bass", "Bass", true, true)]
    [InlineData("Bass", "Bass", false, false)]
    [InlineData("Bass guitar", "Bass", true, false)]
    [InlineData("", "Bass", true, false)]
    public void InstrumentFolderNamesGroup_OnlyWhenTheFirstFolderIsTheGroupItself(string group, string instrument, bool instrumentFirst, bool expected)
    {
        Assert.Equal(expected, OutputFileGroups.InstrumentFolderNamesGroup(group, instrument, instrumentFirst));
    }
}
