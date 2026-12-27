using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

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

    /// <summary>
    /// Puts the Editor's cursor on the beat of its active voice that sounds at the tick, so a copy of the score is pasted where the roll's menu was
    /// opened (FR-E12). The cursor stays when the bar has no beat.
    /// </summary>
    public static void MoveCursorToTick(EditorScreen screen, RollTimeMap time, int track, long tick, int staff)
    {
        if (BeatAt(screen.Score, time, track, tick, staff, screen.Cursor.ActiveVoice) is { } position && Selection.Find(screen.Score, position) is { } beat)
        {
            screen.Cursor.MoveTo(beat, null, null, null);
        }
    }

    /// <summary>The tempo at the tick as plain words ("120 BPM", FR-M22).</summary>
    public static string TempoText(Score score, long tick) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(TempoAtTick(score, tick))} BPM");

    /// <summary>What the tempo words depend on, so they are worked out again only when it changes: the quarter note (a gradual change steps there) and the marks passed.</summary>
    public static (long Quarter, int MarksPassed) TempoPlace(RollRulerMarks marks, long tick) =>
        (tick / BeatChunker.TicksPerQuarter, marks.TempoLine.Count(change => change.Tick <= tick));

    // All of these ask the one rule for tempo marks, which counts gradual changes as they sound.

    /// <summary>The tempo at the tick in beats per minute (a quarter note).</summary>
    public static double TempoAtTick(Score score, double tick) => new TempoCurve(score).At(tick);

    /// <summary>The tempo at the start of the bar: what the Tempo box and the Tempo window show.</summary>
    public static double TempoAtStartOf(Score score, int bar)
    {
        var tempos = new TempoCurve(score);
        return tempos.At(tempos.BarStart(Math.Clamp(bar, 0, score.MasterBars.Count)));
    }

    /// <summary>The tempo the bar ends with, which the next bar carries on.</summary>
    public static double TempoAt(Score score, int bar)
    {
        var tempos = new TempoCurve(score);
        return tempos.At(tempos.BarStart(Math.Clamp(bar + 1, 0, score.MasterBars.Count)) - 1);
    }
}
