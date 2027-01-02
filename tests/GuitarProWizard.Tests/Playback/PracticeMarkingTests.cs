using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Playback;

// The marking helpers behind the Now playing bar's practice controls: x position to bar, Shift+arrow to range, loop due check.
public sealed class PracticeMarkingTests
{
    private const double SecondsTolerance = 0.001;
    private const double StripWidth = 1000;

    private static string Bars(int barCount, int beatsPerBar) =>
        string.Join(" | ", Enumerable.Range(0, barCount).Select(_ => ":4 " + string.Join(" ", Enumerable.Range(0, beatsPerBar).Select(fret => $"{fret}.6"))));

    // Bars 1-2 in 4/4 at 120 (2 s each), bars 3-4 in 3/4 at 60 (3 s each): 10 s in all.
    private static NotePreview ChangingPreview() => NotePreview.From(MidiFileReader.Read(MidiWriter.ToBytes(TestSongs.FromAlphaTex(
        $"\\title \"T\" \\tempo 120 \\track \"Guitar\" \\ts 4 4 {Bars(2, 4)} | \\tempo 60 \\ts 3 4 {Bars(2, 3)} |"))));

    [Fact]
    public void Preview_CountsBarsAndFindsTheirEdges()
    {
        var preview = ChangingPreview();

        Assert.Equal(4, preview.BarCount);
        Assert.Equal(4, preview.BarStartSeconds(3), SecondsTolerance);
        Assert.Equal(7, preview.BarEndSeconds(3), SecondsTolerance);
        Assert.Equal(preview.DurationSeconds, preview.BarEndSeconds(4), SecondsTolerance);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(150, 1)]
    [InlineData(250, 2)]
    [InlineData(400, 3)]
    [InlineData(750, 4)]
    [InlineData(1000, 4)]
    [InlineData(-30, 1)]
    [InlineData(5000, 4)]
    public void BarAtX_MapsThePositionToItsBar(double x, int expectedBar)
    {
        Assert.Equal(expectedBar, StripBars.BarAtX(ChangingPreview(), x, StripWidth));
    }

    [Fact]
    public void EdgesOf_CoverWholeBars()
    {
        var edges = StripBars.EdgesOf(ChangingPreview(), new BarRange(2, 3), StripWidth);

        Assert.Equal(200, edges.Left, SecondsTolerance);
        Assert.Equal(700, edges.Right, SecondsTolerance);
    }

    [Fact]
    public void Marker_DragInEitherDirectionGivesTheSameRange()
    {
        var marker = new BarMarker();

        marker.Set(4, 2);

        Assert.Equal(new BarRange(2, 4), marker.Range);
    }

    [Fact]
    public void Marker_FirstShiftRightMarksThePositionBarAndTheNext()
    {
        var marker = new BarMarker();

        Assert.Equal(new BarRange(3, 4), marker.Extend(1, positionBar: 3, barCount: 8));
    }

    [Fact]
    public void Marker_FirstShiftLeftMarksThePreviousBarAndThePositionBar()
    {
        var marker = new BarMarker();

        Assert.Equal(new BarRange(2, 3), marker.Extend(-1, positionBar: 3, barCount: 8));
    }

    [Fact]
    public void Marker_NextKeysMoveTheFarEndAndTurnPastTheStartBar()
    {
        var marker = new BarMarker();
        marker.Extend(1, 3, 8);
        marker.Extend(1, 3, 8);

        Assert.Equal(new BarRange(3, 5), marker.Range);

        marker.Extend(-1, 3, 8);
        marker.Extend(-1, 3, 8);
        marker.Extend(-1, 3, 8);

        Assert.Equal(new BarRange(2, 3), marker.Range);
    }

    [Fact]
    public void Marker_StaysInsideTheBarsOfThePart()
    {
        var marker = new BarMarker();
        marker.Extend(1, positionBar: 4, barCount: 4);
        marker.Extend(1, positionBar: 4, barCount: 4);

        Assert.Equal(new BarRange(4, 4), marker.Range);

        var first = new BarMarker();
        first.Extend(-1, positionBar: 1, barCount: 4);

        Assert.Equal(new BarRange(1, 1), first.Range);
    }

    [Fact]
    public void Marker_ClearEndsTheMark()
    {
        var marker = new BarMarker();
        marker.Set(2, 3);

        marker.Clear();

        Assert.Null(marker.Range);
    }

    [Theory]
    [InlineData(70, 4.0, 4.0 * 100 / 70)]
    [InlineData(100, 4.0, 4.0)]
    public void TimeMap_MovesBetweenStripAndPracticeTime(int speed, double stripSeconds, double expectedPractice)
    {
        var map = new PracticeTimeMap(speed);

        Assert.Equal(expectedPractice, map.ToPractice(stripSeconds).TotalSeconds, SecondsTolerance);
        Assert.Equal(stripSeconds, map.ToStripSeconds(map.ToPractice(stripSeconds)), SecondsTolerance);
    }

    [Fact]
    public void TimeMap_NeverGoesBeforeTheStartOfTheStrip()
    {
        var map = new PracticeTimeMap(85);

        Assert.Equal(TimeSpan.Zero, map.ToPractice(0));
        Assert.Equal(0, map.ToStripSeconds(TimeSpan.Zero));
    }

    [Fact]
    public void TimeMap_AgreesWithThePracticeMidiForTheLoopBars()
    {
        byte[] midi = MidiWriter.ToBytes(TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 \\track \"Guitar\" \\ts 4 4 {Bars(4, 4)} |"));
        var preview = NotePreview.From(MidiFileReader.Read(midi));
        Assert.True(PracticePlayback.TryMake(midi, new PracticeRequest(70, true, 2, 3), out var result, out string problem), problem);
        var map = new PracticeTimeMap(70);

        Assert.Equal(map.ToPractice(preview.BarStartSeconds(2)).TotalSeconds, result!.Loop!.Start.TotalSeconds, SecondsTolerance);
        Assert.Equal(map.ToPractice(preview.BarEndSeconds(3)).TotalSeconds, result.Loop.End.TotalSeconds, SecondsTolerance);
    }

    [Theory]
    [InlineData(1000, false)]
    [InlineData(4879, false)]
    [InlineData(4880, true)]
    [InlineData(5000, true)]
    [InlineData(6000, true)]
    public void LoopCheck_IsDueWithinTheLeadOfTheEnd(int positionMilliseconds, bool expectedDue)
    {
        bool isDue = PracticeLoopCheck.IsDue(
            TimeSpan.FromMilliseconds(positionMilliseconds), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(120));

        Assert.Equal(expectedDue, isDue);
    }


    // The App cannot be referenced here, so the wiring of the results is read from its source.
    [Fact]
    public void Results_StopIsOnWhileAPartPlays_AndIsToldWhenThatChanges()
    {
        string play = Editing.AppSource.File("ViewModels", "MainViewModel.Play.cs");

        Assert.Contains("private bool CanStop() => PlayingRow != null || SelectedResult != null;", play, StringComparison.Ordinal);
        Assert.Contains("[NotifyCanExecuteChangedFor(nameof(PlayCommand), nameof(StopSoundCommand))]\n    private ResultRow? playingRow;", play, StringComparison.Ordinal);
    }

    [Fact]
    public void Results_ClickBeforeEveryPlay_ButNotWhenASpeedChangeStartsThePartAgain()
    {
        string play = Editing.AppSource.File("ViewModels", "MainViewModel.Play.cs");
        string practice = Editing.AppSource.File("ViewModels", "MainViewModel.Practice.cs");

        Assert.Contains("PracticePlayback.CountInAt(", play, StringComparison.Ordinal);
        Assert.Contains("OnPracticeSpeedPercentChanged(int value) => RestartPlaying(withCountIn: false);", practice, StringComparison.Ordinal);
        Assert.DoesNotContain("countInJumpAt", practice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, 6, false, 6)]
    [InlineData(70, 6, false, 6)]
    [InlineData(100, 4, false, 4)]
    [InlineData(100, 3, false, 4)]
    [InlineData(100, 8, false, 4)]
    [InlineData(100, 9, false, 4)]
    [InlineData(70, 9, false, 4)]
    [InlineData(100, 6, true, 4)]
    public void WithALoop_TheSoundStartsAtTheLineOnlyInsideIt(int speed, double lineSeconds, bool fromLoopStart, double startsAtSeconds)
    {
        var map = new PracticeTimeMap(speed);
        var loop = new PracticeLoop(map.ToPractice(4), map.ToPractice(8));

        Assert.Equal(map.ToPractice(startsAtSeconds), PracticeLoopStart.Of(loop, map.ToPractice(lineSeconds), fromLoopStart));
    }

    [Fact]
    public void WithoutALoop_TheSoundStartsAtTheLine() =>
        Assert.Equal(TimeSpan.FromSeconds(6), PracticeLoopStart.Of(null, TimeSpan.FromSeconds(6), fromLoopStart: true));

    [Fact]
    public void ACancelledDrag_BringsBackTheMarkFromBeforeIt()
    {
        var marker = new BarMarker();
        marker.Set(5, 3);

        marker.StartDrag();
        marker.Set(8, 9);
        marker.CancelDrag();

        Assert.Equal(new BarRange(3, 5), marker.Range);
        // The far end is bar 3 again, so the keys go on from there.
        Assert.Equal(new BarRange(2, 5), marker.Extend(-1, 1, 20));

        marker.Clear();
        marker.StartDrag();
        marker.Set(1, 2);
        marker.CancelDrag();
        Assert.Null(marker.Range);
    }

    [Fact]
    public void Esc_EndsADragOnTheNotesStrip_BeforeTheMouseIsLetGo()
    {
        string strip = AppSource.File("PartPreview.cs");

        Assert.Contains("e.Key == Key.Escape && isDragging", strip, StringComparison.Ordinal);
        int cancel = strip.IndexOf("private void CancelDrag()", StringComparison.Ordinal);
        Assert.True(strip.IndexOf("markDrag.Finish();", cancel, StringComparison.Ordinal) < strip.IndexOf("ReleaseMouseCapture();", cancel, StringComparison.Ordinal));
        Assert.Contains("CancelScoreDrag() || CancelOverviewDrag()", AppSource.File("EditorView.xaml.cs"), StringComparison.Ordinal);
    }
}
