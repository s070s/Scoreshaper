using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// What the play line of the roll stands on (FR-M03, FR-C24, FR-M18): the notes that are lit under it, the bar that the "whole bar" style highlights,
/// the tempo in force, and the beat of the Editor's cursor that a click on the ruler puts the play position on (FR-M04). Plain rules, no WPF.
/// </summary>
public static class RollPlayLine
{
    private const int HighestPitch = 127;

    /// <summary>The notes of the edited voice that sound at the tick (it is from a note's start up to, but not including, its end); notes of other voices are faint and never lit.</summary>
    public static IReadOnlyList<RollNote> LitNotes(RollModel model, long tick) =>
        [.. model.NotesIn(tick, tick + 1, 0, HighestPitch).Where(note => !note.IsFaint)];

    /// <summary>The ticks the "whole bar" play line highlights: the bar that holds the tick. Null for a song without bars.</summary>
    public static RollTimeRange? BarBand(RollTimeMap time, long tick)
    {
        if (time.BarCount == 0)
        {
            return null;
        }

        int bar = time.BarAt(tick);
        return new RollTimeRange(time.BarStart(bar), time.BarEnd(bar));
    }

    /// <summary>
    /// The beat that a click at the tick lands on, in the voice the cursor edits (voice 1 in a bar without it, as the cursor reads it): the last
    /// beat that starts at or before the tick, so a click inside a long note lands on that note's beat. Null when the bar has no beats.
    /// </summary>
    public static BeatPosition? BeatAt(Score score, RollTimeMap time, int track, long tick, int staff = 0, int voice = 0)
    {
        if (time.BarCount == 0 || track < 0 || track >= score.Tracks.Count)
        {
            return null;
        }

        int bar = time.BarAt(tick);
        var bars = score.Tracks[track].Staves[staff].Bars;
        if (bar >= bars.Count)
        {
            return null;
        }

        long tickInBar = tick - time.BarStart(bar);
        var voices = bars[bar].Voices;
        int voiceIndex = voice < voices.Count && !voices[voice].IsEmpty ? voice : 0;
        var beats = voices[voiceIndex].Beats;
        int found = -1;
        for (int index = 0; index < beats.Count; index++)
        {
            if (beats[index].DisplayStart > tickInBar)
            {
                break;
            }

            found = index;
        }

        return found < 0 ? null : new BeatPosition(track, staff, bar, voiceIndex, found);
    }

    /// <summary>The tempo in force in the bar as plain words ("120 bpm"): the last tempo mark at or before the bar, else the song's first tempo (FR-M22).</summary>
    public static string TempoText(Score score, int bar) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(TempoAt(score, bar))} BPM");

    /// <summary>The tempo in force in the bar in beats per minute (a quarter note): the last tempo mark at or before the bar, else the song's first tempo.</summary>
    public static double TempoAt(Score score, int bar)
    {
        double tempo = score.Tempo;
        int last = Math.Min(bar, score.MasterBars.Count - 1);
        for (int index = 0; index <= last; index++)
        {
            foreach (var automation in score.MasterBars[index].TempoAutomations)
            {
                tempo = automation.Value;
            }
        }

        return tempo;
    }
}
