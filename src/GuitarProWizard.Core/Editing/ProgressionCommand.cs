using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>One chord of a progression: the chord (with its voicing), the name or numeral written above its first beat ("" = none), and where its beats start (ticks from the first selected bar).</summary>
public sealed record ProgressionSlot(ChordSpec Spec, string Label, IReadOnlyList<int> BeatStarts, IReadOnlyList<int>? TiedStarts = null);

/// <summary>
/// Writes a chord progression over whole bars, as one undo step: first the rhythm (a note for each beat of every chord, a pattern written through
/// <see cref="WritePatternCommand"/> over the selected bars, whose music is replaced), then each chord on its beats with the Chord builder's own placement
/// (<see cref="ChordBuilderCommand"/>), the chord's label above its first beat. A refused chord build takes everything back.
/// </summary>
public sealed class ProgressionCommand(PatternNotes rhythm, BeatPosition start, IReadOnlyList<ProgressionSlot> slots, IReadOnlyList<SelectedItem>? replaced = null) : IEditCommand
{
    private readonly List<IEditCommand> applied = [];

    public string Description => "Generate chord progression";

    public EditResult Apply(Score score)
    {
        applied.Clear();
        var write = new WritePatternCommand("Chord progression", rhythm, start, false, replaced);
        var written = write.Apply(score);
        if (!written.Success)
        {
            return written;
        }

        applied.Add(write);
        var positions = BeatPositions(score);
        var messages = new List<string> { written.Message };
        var ids = new IdSource(score);
        var shapes = new ShapeCache();
        foreach (var slot in slots)
        {
            var beats = slot.BeatStarts.Select(tick => positions[tick]).ToList();
            var builds = new List<ChordBuilderCommand> { new([new SelectedItem(beats[0], null)], slot.Spec, slot.Label, ids, shapes) };
            if (beats.Count > 1)
            {
                builds.Add(new([.. beats.Skip(1).Select(position => new SelectedItem(position, null))], slot.Spec, null, ids, shapes));
            }

            foreach (var build in builds)
            {
                var built = build.Apply(score);
                if (!built.Success)
                {
                    Undo(score);
                    return built;
                }

                applied.Add(build);
                messages.Add(built.Message);
            }
        }

        TieContinuations(score, positions);
        // Every chord can say the same thing, such as that the voicing cannot be played: once is enough.
        string message = string.Join(" ", messages.Where(text => text.Length > 0).Distinct());
        return written with { Message = message };
    }

    /// <summary>The later pieces of a held chord that is longer than one written length are tied to the piece before (undone with the written bars).</summary>
    private void TieContinuations(Score score, Dictionary<int, BeatPosition> positions)
    {
        var tiedBeats = slots.SelectMany(slot => slot.TiedStarts ?? []).Select(tick => positions[tick]).ToList();
        foreach (var position in tiedBeats)
        {
            var beat = score.Tracks[position.Track].Staves[position.Staff].Bars[position.Bar].Voices[position.Voice].Beats[position.Beat];
            foreach (var note in beat.Notes)
            {
                note.IsTieDestination = true;
            }
        }

        BarRules.Finish(tiedBeats.Select(position => score.Tracks[position.Track].Staves[position.Staff].Bars[position.Bar]).Distinct());
    }

    public void Undo(Score score)
    {
        for (int index = applied.Count - 1; index >= 0; index--)
        {
            applied[index].Undo(score);
        }

        applied.Clear();
    }

    /// <summary>The position of each beat of the written bars by its start (ticks from the first selected bar).</summary>
    private Dictionary<int, BeatPosition> BeatPositions(Score score)
    {
        var positions = new Dictionary<int, BeatPosition>();
        var bars = score.Tracks[start.Track].Staves[start.Staff].Bars;
        int barStart = 0;
        for (int bar = start.Bar; barStart < rhythm.LengthTicks && bar < bars.Count; bar++)
        {
            foreach (var beat in bars[bar].Voices[start.Voice].Beats)
            {
                positions[barStart + (int)Math.Round(beat.DisplayStart)] = new BeatPosition(start.Track, start.Staff, bar, start.Voice, (int)beat.Index);
            }

            barStart += (int)score.MasterBars[bar].CalculateDuration();
        }

        return positions;
    }
}
