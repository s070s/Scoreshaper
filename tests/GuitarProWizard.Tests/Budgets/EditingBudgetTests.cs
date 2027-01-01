using System.Diagnostics;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Editing;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>The speed targets of one edit command and of one click on the score (MAINTAINING.md, "Budget tests").</summary>
[Collection(BudgetCollection.Name)]
[Trait("Category", "Budget")]
public sealed class EditingBudgetTests(ITestOutputHelper output)
{
    private const int Bars = 400;
    private const double PageWidth = 1200;

    [BudgetFact]
    public void OneCommandOnA400BarSong_TakesUnderOneMillisecondAtTheMedian()
    {
        const int Runs = 50;
        var score = TestSongs.FromBarFrets(Enumerable.Repeat(5, Bars).ToArray());
        var times = new List<double>();
        for (int run = 0; run < Runs; run++)
        {
            int fret = run % 2 == 0 ? 3 : 5;
            var command = new TestEditCommand(0, Bars / 2, 0, beat => beat.Notes[0].Fret = fret, "Set fret");
            long start = Stopwatch.GetTimestamp();
            Assert.True(command.Apply(score).Success);
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        double median = times.Order().ElementAt(Runs / 2);
        output.WriteLine($"{Bars} bars, {Runs} runs: median {median:F3} ms, worst {times.Max():F3} ms");
        Assert.True(median < 1, $"median {median:F3} ms");
    }

    [BudgetFact]
    public void FindingTheNoteUnderAClick_TakesUnderAHundredthOfAMillisecond()
    {
        var score = TestSongs.FromAlphaTex(HitTestTests.Band(Bars, threeTracks: false));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var clicks = new List<(IReadOnlyList<EditorLine> Lines, double X, double Y)>();
        for (int first = 0; first < score.MasterBars.Count; first += page.BarsPerStep)
        {
            var lines = page.DrawWindow(first);
            clicks.AddRange(lines.SelectMany(line => line.Notes.Select(note => (lines, line.Left + note.Box.X + (note.Box.Width / 2), line.Top + note.Box.Y + (note.Box.Height / 2)))));
        }

        // Only the lookups are timed, after one round that warms them up.
        const int Rounds = 5;
        clicks.ForEach(click => HitTest.Find(click.Lines, click.X, click.Y, 1));
        var watch = Stopwatch.StartNew();
        for (int round = 0; round < Rounds; round++)
        {
            clicks.ForEach(click => HitTest.Find(click.Lines, click.X, click.Y, 1));
        }

        watch.Stop();
        double milliseconds = watch.Elapsed.TotalMilliseconds / (clicks.Count * Rounds);
        output.WriteLine($"{score.MasterBars.Count} bars: {clicks.Count * Rounds} lookups, {milliseconds:0.0000} ms each");
        Assert.True(milliseconds < 0.01, $"{milliseconds:0.0000} ms each");
    }
}
