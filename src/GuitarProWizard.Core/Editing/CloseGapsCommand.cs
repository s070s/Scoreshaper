using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Close gaps: the rests from the first selected beat to the last selected beat of each voice are deleted, and the music after them moves earlier, so
/// the passage gets shorter. The music after the selection goes on moving up to the next empty bar or the end of the song; the bars are laid out
/// again on the same bar lines (a beat that crosses a bar line is cut at it into tied pieces) and the space that opens at the end is filled with
/// rests. Each voice is changed on its own. A tuplet group moves as one piece (a bar line exactly in its middle writes it as two groups), a rest inside
/// it stays, and a grace note goes with the start of its note. Refused: a selection with only part of a tuplet, a tuplet that is not complete, a bar
/// line anywhere else in one, a tie that reaches into the changed range behind its first beat (a note held over either edge stays held or is struck
/// again), and a selection with no rest in any voice (a voice without one stays as it is). When the voices close different amounts, the result message says how far each one moved. Built on <see cref="DisplaceCommand"/>; undo puts every beat back.
/// </summary>
public sealed class CloseGapsCommand(IReadOnlyList<SelectedItem> selected) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    protected override bool KeepsChangesAtTheirTime => false;

    protected override bool HandsOverRestMarks => true;

    protected override bool ClosesGaps => true;

    protected override bool SaysWhenMarksStay => true;

    protected override bool KeepsFirstBeat => true;

    protected override bool TakesRestingVoices => true;

    private readonly List<(string Voice, int Ticks, int BeatTicks)> moves = [];

    public override string Description => "Close gaps";

    public override EditResult Apply(Score score)
    {
        moves.Clear();
        var later = LaterMusic.Take(score, Items);
        var result = base.Apply(score);
        if (!result.Success)
        {
            return result;
        }

        bool differ = moves.Select(move => move.Ticks).Distinct().Count() > 1;
        string message = differ ? $"{result.Message} {MovesSentence()}".Trim() : result.Message;
        if (later.LeftOthersBehind(score))
        {
            message = $"{message} The other tracks did not move.".Trim();
        }

        return result with { Message = message };
    }

    /// <summary>"Lead Guitar moved 1 beat earlier, Bass did not move": what each voice's music did.</summary>
    private string MovesSentence()
    {
        var parts = moves.Select(move => move.Ticks == 0 ? $"{move.Voice} did not move" : $"{move.Voice} moved {Beats(move.Ticks, move.BeatTicks)} earlier");
        return string.Join(", ", parts) + ".";
    }

    private static string Beats(int ticks, int beatTicks)
    {
        double beats = Math.Round((double)ticks / beatTicks, 2);
        return $"{beats.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} {(beats == 1 ? "beat" : "beats")}";
    }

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
        int index = 0;
        foreach (var block in MovedBlocks.Of(beats))
        {
            // Only a plain rest on its own goes: a rest inside a group belongs to the group.
            if (index <= lastSelected && block is [var only] && LengthenIntoGapsCommand.IsPlainRest(only))
            {
                removed += MovedBlocks.LengthOf(block);
            }
            else
            {
                start = AddBlock(spans, block, start);
            }

            index += block.Count;
        }

        var voice = beats[0].Voice;
        var masterBar = voice.Bar.MasterBar;
        string name = voice.Index == 0 ? voice.Bar.Staff.Track.Name : $"{voice.Bar.Staff.Track.Name} (voice {voice.Index + 1})";
        moves.Add((name, removed, BeatChunker.BeatTicksFor((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator)));
        if (removed == 0)
        {
            NothingToDo = "The selection has no rests to close.";
            return [];
        }

        MovedBy = -removed;
        AddRest(spans, start, total);
        return spans;
    }
}
