using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A staff that a file switches off in every view gets its notes back; any view that shows something stays.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StaffViewTests
{
    private const string Band =
        "\\title \"Views\" . \\track \"Guitar\" :4 0.6 2.6 3.6 5.6 | \\track \"Drums\" \\instrument percussion :4 36 38 42 38 |";

    private static Score Reloaded(string alphaTex, int track, bool tablature, bool slash)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var staff = score.Tracks[track].Staves[0];
        staff.ShowStandardNotation = false;
        staff.ShowTablature = tablature;
        staff.ShowSlash = slash;
        staff.ShowNumbered = false;
        return ScoreReader.Load(TestSongs.ToGuitarProBytes(score));
    }

    [Theory]
    // With only the tab on, as real files have it: there is no tab for drums. And with both switches off.
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ADrumStaffWithNoView_GetsItsNotes_AndIsDrawn(bool tablature, bool withGuitar)
    {
        var score = Reloaded(Band, track: 1, tablature, slash: false);

        Assert.True(score.Tracks[1].Staves[0].ShowStandardNotation);
        using var page = new EditorPage(score, withGuitar ? [0, 1] : [1], EditorLayout.Page, 1200);
        Assert.NotEmpty(page.DrawWindow(0, score.MasterBars.Count).SelectMany(line => line.Notes));
    }

    [Fact]
    public void AGuitarWithTabOnly_StaysTabOnly()
    {
        var staff = Reloaded(Band, track: 0, tablature: true, slash: false).Tracks[0].Staves[0];

        Assert.Equal((false, true), (staff.ShowStandardNotation, staff.ShowTablature));
    }

    [Fact]
    public void AStaffWithSlashesOnly_StaysAsItIs()
    {
        var staff = Reloaded(Band, track: 0, tablature: false, slash: true).Tracks[0].Staves[0];

        Assert.Equal((false, false, true), (staff.ShowStandardNotation, staff.ShowTablature, staff.ShowSlash));
    }

    [Fact]
    public void APianoWithOnlyTheTabSwitchedOn_GetsItsNotes()
    {
        const string Piano = "\\title \"Keys\" . \\track \"Piano\" \\instrument piano :4 c4 e4 g4 c5 |";

        var staff = Reloaded(Piano, track: 0, tablature: true, slash: false).Tracks[0].Staves[0];

        Assert.True(staff.ShowStandardNotation);
    }
}
