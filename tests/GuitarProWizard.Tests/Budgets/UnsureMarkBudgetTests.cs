using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Audio;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>R1-U08-003: an edit of a song with 1,000 unsure notes and 1,000 bars stays under one second.</summary>
[Collection(BudgetCollection.Name)]
public sealed class UnsureMarkBudgetTests(ITestOutputHelper output)
{
    private const double MostMilliseconds = 1000;
    private const int MarkCount = 1000;
    private const int Edits = 5;

    [BudgetFact]
    public void AnEditWithAThousandUnsureNotes_StaysUnderASecond()
    {
        BudgetSupport.UseNormalPriority();
        var score = BudgetSupport.ThousandBarScore();
        var unsure = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes)
            .Where(note => !note.IsTieDestination).Take(MarkCount).ToArray();
        using var screen = UnsureSongs.Open(score, unsure);
        Assert.Equal(MarkCount, screen.Review!.Left);
        var last = unsure[^1];
        var position = BeatPosition.Of(last.Beat);
        int stringNumber = (int)last.String;

        var times = Enumerable.Range(0, Edits)
            .Select(run => BudgetSupport.Milliseconds(() => Assert.True(screen.Apply(new SetFretCommand(position, stringNumber, 1 + (run % 2))).Success)))
            .ToList();

        output.WriteLine(BudgetSupport.Line("edit with 1,000 marks", times));
        Assert.True(times.Max() < MostMilliseconds, $"{times.Max():0} ms");
    }
}
