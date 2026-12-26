using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Lengthen into gaps (legato): each selected note or chord lasts until the next note of its voice starts. The rests right after it (over bar lines,
/// up to the next note or the end of the voice) are taken into its length, so notes stay where they are and the rests disappear; a length that is
/// not one written note value is cut into tied pieces (and at a bar line). Each voice is changed on its own, from its first selected beat. A rest
/// before a selected note stays, as does the rest after a note that is not selected. Refused: a voice with a tuplet or a grace note in the changed
/// range, a tie that reaches out of it, and a selection with no rest after any selected note (a voice without one stays as it is). Built on <see cref="DisplaceCommand"/>; undo puts every beat back.
/// </summary>
public sealed class LengthenIntoGapsCommand(IReadOnlyList<SelectedItem> selected) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    protected override bool IsBehindLongNotes => true;

    public override string Description => "Lengthen into gaps";

    protected override string Verb => "lengthened";

    protected override bool HandsOverRestMarks => true;

    protected override string CheckSettings() => "";

    protected override string CheckShift(int total) => "";

    /// <summary>The range goes on over the plain rests after the last selected beat, as far as the next note.</summary>
    protected override Beat LastBeatOf(Beat lastSelected)
    {
        var last = lastSelected;
        while (last.NextBeat is { } next && IsPlainRest(next))
        {
            last = next;
        }

        return last;
    }

    protected override List<Span> Spans(List<Beat> beats, int total)
    {
        var score = beats[0].Voice.Bar.Staff.Track.Score;
        var selectedBeats = Items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().ToHashSet();
        var spans = new List<Span>();
        bool isFilling = false;
        int start = 0;
        int filled = 0;
        foreach (var beat in beats)
        {
            int length = (int)Math.Round(beat.DisplayDuration);
            if (isFilling && IsPlainRest(beat))
            {
                // A rest with a text, chord name or lyrics keeps its place: the note goes on there as a tied piece.
                if (HeldRestMarks.HasMarks(beat))
                {
                    spans.Add(new Span(spans[^1].Source, start, length, GoesOn: true));
                }
                else
                {
                    spans[^1] = spans[^1] with { Length = spans[^1].Length + length };
                }

                filled++;
            }
            else
            {
                spans.Add(new Span(beat, start, length));
                isFilling = beat.Notes.Count > 0 && selectedBeats.Contains(beat);
            }

            start += length;
        }

        if (filled == 0)
        {
            NothingToDo = "No selected note has a rest after it to fill.";
        }

        return spans;
    }

    internal static bool IsPlainRest(Beat beat) =>
        beat.Notes.Count == 0 && !beat.IsEmpty && !beat.Voice.IsEmpty && beat.TupletNumerator <= 1 && beat.TupletDenominator <= 1;
}
