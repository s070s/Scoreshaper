using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Where a chord of step entry comes from. Only the keys of a MIDI keyboard are drum numbers on a drum staff.</summary>
public enum RollKeySource
{
    ComputerKeyboard,
    MidiKeyboard,
    ChordLibrary,
}

/// <summary>
/// Step entry from the computer keyboard (FR-N03): each finished chord of played keys becomes notes of the grid step at the cursor, and the next chord goes one
/// step on. The rules are here, without any window; the roll's view model plays the keys and applies the edit. One chord is one <see cref="RollChangeCommand"/>,
/// so one undo step (BR-GE42).
/// </summary>
public sealed class RollStepEntry
{
    private const int DefaultStepTicks = 240;
    private const string NotPitched = "The computer keyboard enters pitched notes. Choose a track that is not drums.";
    private const string NoChordOnDrums = "A chord goes into a track that is not drums.";
    private const string AllThere = "These notes are already there.";

    private long? nextTick;
    private long cursorTickWhenSet;

    /// <summary>
    /// Where the next chord goes: one step after the last chord, as long as the Editor's cursor has not moved since. When the cursor moved (a click, an arrow
    /// key, another song) the notes go at the cursor again.
    /// </summary>
    public long TickFor(long cursorTick) => nextTick is { } next && cursorTickWhenSet == cursorTick ? next : cursorTick;

    /// <summary>A chord was entered: the next one goes at <paramref name="nextChordTick"/> while the cursor stays at <paramref name="cursorTickNow"/> (the roll may move it to the new place first).</summary>
    public void Entered(long cursorTickNow, long nextChordTick)
    {
        cursorTickWhenSet = cursorTickNow;
        nextTick = nextChordTick;
    }

    /// <summary>Forgets the step place (the keyboard mode was switched off, or another track or song is shown): the next chord goes at the cursor.</summary>
    public void Reset() => nextTick = null;

    /// <summary>The length of a step: the grid step of the roll (FR-N03 default "The grid step"), a sixteenth note when the roll has none.</summary>
    public static int StepTicks(RollKeyContext context) => context.GridStepTicks > 0 ? context.GridStepTicks : DefaultStepTicks;

    /// <summary>
    /// The edit that enters the chord <paramref name="pitches"/> at <paramref name="tick"/>, each note one step long at <paramref name="velocity"/> (FR-N29), as one
    /// undo step. A note that ends after the last bar adds the bars it needs, as drawing does (FR-A21). A pitch that already sounds there is left out; refused when
    /// none is left, with no pitch, or on a drum track unless the keys come from a MIDI keyboard: there each key is a drum number of the kit of
    /// <paramref name="staff"/>, and a key without a drum refuses the whole chord.
    /// </summary>
    public static RollKeyEdit EnterChord(RollModel model, RollKeyContext context, long tick, IReadOnlyList<int> pitches, int velocity) =>
        EnterChord(model, context, tick, pitches.Select(pitch => new PlayedKey(pitch, velocity)).ToList());

    /// <summary>The same edit for keys that each have their own velocity, as played on a MIDI keyboard (FR-N05): every note keeps the velocity of its key.</summary>
    public static RollKeyEdit EnterChord(
        RollModel model, RollKeyContext context, long tick, IReadOnlyList<PlayedKey> keys, RollKeySource source = RollKeySource.ComputerKeyboard, Staff? staff = null)
    {
        string drumProblem = context.IsDrumStaff ? DrumProblem(keys, source, staff) : "";
        if (drumProblem.Length > 0)
        {
            return RollKeyEdit.Refused(drumProblem);
        }

        var newKeys = keys.DistinctBy(key => key.Pitch).Where(key => key.Pitch is >= 0 and <= RollViewport.MaxPitch && !model.HasNoteWrittenAt(tick, key.Pitch)).ToList();
        if (newKeys.Count == 0)
        {
            return RollKeyEdit.Refused(AllThere);
        }

        int ticks = (int)(TickAfterRest(model.Time, tick, context) - tick);
        var added = newKeys.Select(key => new RollNoteChange(tick, ticks, ticks, key.Pitch, Velocity: key.Velocity)).ToList();
        var command = new RollChangeCommand(
            context.TrackIndex, context.StaffIndex, context.VoiceIndex, [], added, ChordDescription(newKeys.Count), context.GridStepTicks, context.TripletGrid, addsBarsAtEnd: true);
        return new RollKeyEdit(command, "", new RollArea(tick, tick + ticks, newKeys.Min(key => key.Pitch), newKeys.Max(key => key.Pitch)));
    }

    private static string DrumProblem(IReadOnlyList<PlayedKey> keys, RollKeySource source, Staff? staff)
    {
        if (source == RollKeySource.ChordLibrary)
        {
            return NoChordOnDrums;
        }

        if (source != RollKeySource.MidiKeyboard || staff is null)
        {
            return NotPitched;
        }

        var notDrums = keys.Select(key => key.Pitch).Distinct().Where(pitch => DrumKit.IndexOf(staff, pitch) < 0).Order().ToList();
        return notDrums.Count == 0 ? "" : EnterPlayedKeysCommand.NotDrumsSentence(notDrums);
    }

    /// <summary>The place one step on from <paramref name="tick"/>: where the next chord goes, and the place after a rest at it: one step on, with no note (BR-GH11).</summary>
    public static long TickAfterRest(RollTimeMap time, long tick, RollKeyContext context)
    {
        if (context.TripletGrid.IsNone || context.GridStepTicks <= 0 || time.BarCount == 0)
        {
            return tick + StepTicks(context);
        }

        return RollGrid.StepFrom(time, tick, context.TripletGrid.ExactStepTicks(context.GridStepTicks), 1);
    }

    private static string ChordDescription(int noteCount) => noteCount == 1 ? "Enter note from the keyboard" : "Enter chord from the keyboard";
}
