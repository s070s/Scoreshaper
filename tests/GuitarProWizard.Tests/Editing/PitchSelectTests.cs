using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class PitchSelectTests
{
    // Standard tuning, so strings 6 to 1 at fret 0 sound 40, 45, 50, 55, 59, 64.
    // Track 0, bar 0: 40 45 50 55. Bar 1: 59 64 and a two-note chord (40 64) and a rest. Track 1: four 40s, then four 64s.
    private const string TwoTracks =
        "\\title \"Pitch\" . \\track \"A\" :4 0.6 0.5 0.4 0.3 | 0.2 0.1 (0.6 0.1) r | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 0.1 0.1 0.1 0.1 |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(TwoTracks), "", SongPlace.New, [], []));

    private static Beat BeatAt(EditorScreen screen, int track, int bar, int beat) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    /// <summary>The selected notes as "track.bar.beat:pitch", in the order of the selection.</summary>
    private static string[] Picked(EditorScreen screen) =>
        screen.Selection.Items.Select(item => $"{item.Position.Track}.{item.Position.Bar}.{item.Position.Beat}:{(int)BeatNote(screen, item).RealValue}").Order().ToArray();

    private static Note BeatNote(EditorScreen screen, SelectedItem item) =>
        BeatAt(screen, item.Position.Track, item.Position.Bar, item.Position.Beat).Notes.First(note => (int)note.String == item.NoteKey);

    private static string Select(
        EditorScreen screen, PitchSelectKind kind, int first, int second = 0, bool isInclusive = true, PitchSelectScope scope = PitchSelectScope.ActiveTrack) =>
        PitchSelect.Run(screen.Score, screen.Selection, screen.ActiveTrack, kind, first, second, isInclusive, scope);

    [Fact]
    public void Above_PicksTheNotesOverThePitch_AndTheInclusiveSwitchDecidesAboutTheNoteOnIt()
    {
        var screen = Open();

        Select(screen, PitchSelectKind.Above, 55, isInclusive: false);
        Assert.Equal(["0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));

        Select(screen, PitchSelectKind.Above, 55, isInclusive: true);
        Assert.Equal(["0.0.3:55", "0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));
    }

    [Fact]
    public void Below_PicksTheNotesUnderThePitch_AndTheInclusiveSwitchDecidesAboutTheNoteOnIt()
    {
        var screen = Open();

        Select(screen, PitchSelectKind.Below, 45, isInclusive: false);
        Assert.Equal(["0.0.0:40", "0.1.2:40"], Picked(screen));

        Select(screen, PitchSelectKind.Below, 45, isInclusive: true);
        Assert.Equal(["0.0.0:40", "0.0.1:45", "0.1.2:40"], Picked(screen));
    }

    [Fact]
    public void Between_PicksTheNotesBetweenTwoPitchesInEitherOrder_WithOrWithoutTheEnds()
    {
        var screen = Open();

        Select(screen, PitchSelectKind.Between, 59, 45, isInclusive: true);
        Assert.Equal(["0.0.1:45", "0.0.2:50", "0.0.3:55", "0.1.0:59"], Picked(screen));

        Select(screen, PitchSelectKind.Between, 45, 59, isInclusive: false);
        Assert.Equal(["0.0.2:50", "0.0.3:55"], Picked(screen));
    }

    [Fact]
    public void Between_TwoEqualPitchesWithoutTheEnds_MatchesNothingAndLeavesTheSelection()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 0, 0, 0));

        string message = Select(screen, PitchSelectKind.Between, 50, 50, isInclusive: false);

        Assert.NotEqual("", message);
        Assert.Single(screen.Selection.Items);
    }

    [Fact]
    public void ActiveTrackScope_LooksOnlyInTheActiveTrack_WhateverIsSelected()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 1, 1, 0));
        screen.ActiveTrack = 1;
        screen.Selection.SelectBeat(BeatAt(screen, 1, 0, 0));

        Select(screen, PitchSelectKind.Above, 60, scope: PitchSelectScope.ActiveTrack);

        Assert.Equal(["1.1.0:64", "1.1.1:64", "1.1.2:64", "1.1.3:64"], Picked(screen));
    }

    [Fact]
    public void SelectionScope_LooksOnlyInTheSelectedBeats_AndWithNothingSelectedInTheActiveTrack()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 1, 1, 1);

        Select(screen, PitchSelectKind.Above, 45, isInclusive: false, scope: PitchSelectScope.Selection);
        Assert.Equal(["0.1.0:59", "0.1.1:64", "0.1.2:64", "1.1.0:64", "1.1.1:64", "1.1.2:64", "1.1.3:64"], Picked(screen));

        screen.Selection.Clear();
        Select(screen, PitchSelectKind.Above, 45, isInclusive: false, scope: PitchSelectScope.Selection);
        Assert.Equal(["0.0.2:50", "0.0.3:55", "0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));
    }

    [Fact]
    public void SelectedNoteInsideTheSelection_IsThatNoteOnly()
    {
        var screen = Open();
        screen.Selection.SelectNote(BeatAt(screen, 0, 1, 2).Notes.First(note => (int)note.RealValue == 64));

        Select(screen, PitchSelectKind.Above, 40, isInclusive: true, scope: PitchSelectScope.Selection);

        Assert.Equal(["0.1.2:64"], Picked(screen));
    }

    [Fact]
    public void TheModeSwitch_DecidesHowTheResultJoinsTheOldSelection()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 0, 0, 0));

        screen.Selection.Mode = SelectionMode.Add;
        Select(screen, PitchSelectKind.Above, 59, isInclusive: false);
        Assert.Equal(["0.0.0:40", "0.1.1:64", "0.1.2:64"], Picked(screen));

        screen.Selection.Mode = SelectionMode.Subtract;
        Select(screen, PitchSelectKind.Above, 59, isInclusive: false);
        Assert.Equal(["0.0.0:40"], Picked(screen));

        screen.Selection.Mode = SelectionMode.New;
        Select(screen, PitchSelectKind.Below, 41);
        Assert.Equal(["0.0.0:40", "0.1.2:40"], Picked(screen));
    }

    [Fact]
    public void SelectedNotePitch_IsTheFirstSelectedNote_TheHighestOfAChord_AndNullWithNoNote()
    {
        var screen = Open();
        Assert.Null(PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));

        screen.Selection.SelectBeat(BeatAt(screen, 0, 1, 3));
        Assert.Null(PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));

        screen.Selection.SelectBeat(BeatAt(screen, 0, 1, 2));
        Assert.Equal(64, PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));

        screen.Selection.SelectNote(BeatAt(screen, 0, 0, 1).Notes[0]);
        Assert.Equal(45, PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));
    }
}
