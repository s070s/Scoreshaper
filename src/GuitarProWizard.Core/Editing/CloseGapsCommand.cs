using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Close Gaps: the rests from the first selected beat to the last selected beat of each voice are deleted, and the music after them moves earlier, so
/// the passage gets shorter. The music after the selection goes on moving up to the next empty bar or the end of the song; the bars are laid out
/// again on the same bar lines (a beat that crosses a bar line is cut at it into tied pieces) and the space that opens at the end is filled with
/// rests. Each voice is changed on its own. Refused: a voice with a tuplet or a grace note in the changed range, a tie that reaches out of it, and a
/// selection with no rest in it. Built on <see cref="DisplaceCommand"/>; undo puts every beat back.
/// </summary>
public sealed class CloseGapsCommand(IReadOnlyList<SelectedItem> selected) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    public override string Description => "Close gaps";

    protected override string Verb => "closed";

    protected override string CheckSettings() => "";

    protected override string CheckShift(int total) => "";

    /// <summary>The range goes on over the bars after the selection, while the voice has notes or rests in them.</summary>
    protected override Beat LastBeatOf(Beat lastSelected)
    {
        var bars = lastSelected.Voice.Bar.Staff.Bars;
        int voiceIndex = (int)lastSelected.Voice.Index;
        int barIndex = (int)lastSelected.Voice.Bar.Index;
        while (barIndex + 1 < bars.Count && bars[barIndex + 1].Voices.ElementAtOrDefault(voiceIndex) is { IsEmpty: false })
        {
            barIndex++;
        }

        return bars[barIndex].Voices[voiceIndex].Beats[^1];
    }

    protected override List<Span> Spans(List<Beat> beats, int total)
    {
        var score = beats[0].Voice.Bar.Staff.Track.Score;
        var selectedBeats = Items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().ToHashSet();
        int lastSelected = beats.FindLastIndex(selectedBeats.Contains);
        var spans = new List<Span>();
        int start = 0;
        int removed = 0;
        for (int index = 0; index < beats.Count; index++)
        {
            int length = (int)Math.Round(beats[index].DisplayDuration);
            if (index <= lastSelected && LengthenIntoGapsCommand.IsPlainRest(beats[index]))
            {
                removed += length;
                continue;
            }

            spans.Add(new Span(beats[index], start, length));
            start += length;
        }

        if (removed == 0)
        {
            SpanProblem = "The selection has no rests to close.";
            return [];
        }

        AddRest(spans, start, total);
        return spans;
    }
}
