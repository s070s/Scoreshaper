using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a Randomize run changes: a property is off when its amount is null, and left alone then.
/// </summary>
/// <param name="LengthPercent">How long each note sounds may change by up to this percent, either way (the sound length, MIDI only).</param>
/// <param name="VelocityPercent">Each velocity may change by up to this percent of itself, either way, kept to 1-127.</param>
/// <param name="StartTicks">Each note may start up to this many ticks earlier or later (its MIDI timing offset); its end stays where it is unless the ends move too.</param>
/// <param name="EndTicks">Each note may end up to this many ticks earlier or later (its MIDI sound length); its start stays where it is unless the starts move too.</param>
public sealed record RandomizeSettings(int? LengthPercent = null, int? VelocityPercent = null, int? StartTicks = null, int? EndTicks = null)
{
    /// <summary>True when at least one property is on.</summary>
    public bool IsAnyOn => LengthPercent is not null || VelocityPercent is not null || StartTicks is not null || EndTicks is not null;
}

/// <summary>
/// Randomize: changes the chosen properties of the selected notes by random amounts inside the asked ranges. The same seed on the same
/// notes gives the same result, and one draw is made per property per note whether or not it is on, so switching one property on or off does
/// not change what the others get. Pitch and rhythm of the notation stay as they are; the values are the exact per-note MIDI values
/// (<see cref="NotePerformances"/>). One undo step: undo puts every note's earlier values back.
/// </summary>
public sealed class RandomizeCommand(IReadOnlyList<SelectedItem> items, RandomizeSettings settings, int seed) : IEditCommand
{
    private const int PercentBase = 100;
    private const string NothingChangesSentence = "No selected note changes with these settings.";

    private readonly PerformanceChanges changes = new();

    public string Description => "Randomize";

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var random = new Random(seed);
        changes.Clear();
        foreach (var note in notes)
        {
            double lengthFraction = HumanizeNotes.DrawFraction(random);
            double velocityFraction = HumanizeNotes.DrawFraction(random);
            int startChange = HumanizeNotes.Draw(random, settings.StartTicks ?? 0);
            int endChange = HumanizeNotes.Draw(random, settings.EndTicks ?? 0);
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            changes.Write(note, WithTiming(note, now with { Velocity = NewVelocity(note, now, velocityFraction) }, lengthFraction, startChange, endChange));
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused(NothingChangesSentence);
    }

    public void Undo(Score score) => changes.Undo();

    private int? NewVelocity(Note note, NotePerformance now, double fraction)
    {
        if (settings.VelocityPercent is not { } percent)
        {
            return now.Velocity;
        }

        int velocity = VelocityNotes.Clamp(Scaled(VelocityNotes.Of(note), percent, fraction));
        return velocity == VelocityNotes.Of(note) ? now.Velocity : velocity;
    }

    /// <summary>
    /// The note's timing values after the length percent, then the start and end moves: the start is the timing offset, the end is the offset
    /// plus the sound length. A start that moves leaves the end where it is, and the other way round. The sound never gets shorter than one
    /// tick: the edge that did not move gives way, or the end when both moved.
    /// </summary>
    private NotePerformance WithTiming(Note note, NotePerformance now, double lengthFraction, int startChange, int endChange)
    {
        if (settings.LengthPercent is null && settings.StartTicks is null && settings.EndTicks is null)
        {
            return now;
        }

        int length = SoundLength(note, now);
        int newLength = settings.LengthPercent is { } percent ? Math.Max(1, Scaled(length, percent, lengthFraction)) : length;
        int start = now.OffsetTicks + startChange;
        int end = now.OffsetTicks + newLength + endChange;
        if (end - start < 1)
        {
            if (settings.EndTicks is null)
            {
                start = end - 1;
            }
            else
            {
                end = start + 1;
            }
        }

        return now with { OffsetTicks = start, LengthTicks = end - start == length ? now.LengthTicks : end - start };
    }

    /// <summary>How long the note sounds now: its exact sound length, else the length the beat plays.</summary>
    private static int SoundLength(Note note, NotePerformance now) => now.LengthTicks ?? (int)note.Beat.PlaybackDuration;

    private static int Scaled(int value, int percent, double fraction) =>
        (int)Math.Round(value * (1 + (fraction * percent / PercentBase)), MidpointRounding.AwayFromZero);
}
