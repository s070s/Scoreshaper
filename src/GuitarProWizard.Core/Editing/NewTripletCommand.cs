using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The triplet button at the end of the song: one new bar in all tracks (and the chosen voice in it) whose first beats are three rests in the time of two,
/// each of the chosen length; the rest of the bar is filled with rests. One undo step. A triplet that does not fit in one bar is refused before anything
/// changes, so the undo and the redo list stay as they were. <paramref name="place"/> names the track, the staff and the voice typing goes to.
/// </summary>
public sealed class NewTripletCommand(BeatPosition place, Duration length) : IEditCommand
{
    private const int Notes = 3;
    private const int InTimeOf = 2;

    private readonly List<IEditCommand> done = [];

    public string Description => "Make triplet";

    public EditResult Apply(Score score)
    {
        var last = score.MasterBars[^1];
        int barTicks = (int)last.TimeSignatureNumerator * BeatChunker.TicksPerWhole / (int)last.TimeSignatureDenominator;
        int tripletTicks = InTimeOf * RhythmCommand.Ticks(length, 0);
        if (tripletTicks > barTicks)
        {
            return EditResult.Refused($"A 1/{(int)length} triplet does not fit in one bar.");
        }

        int bar = score.MasterBars.Count;
        done.Clear();
        foreach (var step in StepsThatMakeTheBar(bar))
        {
            var result = step.Apply(score);
            if (!result.Success)
            {
                Undo(score);
                return result;
            }

            done.Add(step);
        }

        var written = score.Tracks[place.Track].Staves[place.Staff].Bars[bar];
        Write(score, written.Voices[place.Voice], barTicks - tripletTicks);
        BarRules.Finish([written]);
        NoteCommand.RefreshBars([written]);
        return EditResult.Done([bar]);
    }

    // The three rests go with the bar.
    public void Undo(Score score)
    {
        for (int step = done.Count - 1; step >= 0; step--)
        {
            done[step].Undo(score);
        }

        done.Clear();
    }

    private List<IEditCommand> StepsThatMakeTheBar(int bar)
    {
        List<IEditCommand> steps = [new InsertBarsCommand(bar, 1)];
        for (int voice = 1; voice <= place.Voice; voice++)
        {
            steps.Add(new AddVoiceCommand(place with { Bar = bar, Voice = 0, Beat = 0 }, 1) { Slot = voice });
        }

        return steps;
    }

    private void Write(Score score, Voice voice, int ticksLeft)
    {
        var ids = new IdSource(score);
        voice.Beats.Clear();
        for (int note = 0; note < Notes; note++)
        {
            RhythmCommand.InsertRest(voice, note, length, 0, ids);
            voice.Beats[note].TupletNumerator = Notes;
            voice.Beats[note].TupletDenominator = InTimeOf;
        }

        foreach (var piece in BeatChunker.RestPieces(ticksLeft))
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
        }
    }
}
