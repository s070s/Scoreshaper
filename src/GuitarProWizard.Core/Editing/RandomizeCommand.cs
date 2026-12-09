using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a Randomize run changes: a property is off when its amount is null, and left alone then.
/// </summary>
/// <param name="LengthPercent">How long each note sounds may change by up to this percent, either way (the sound length, MIDI only).</param>
/// <param name="VelocityPercent">Each velocity may change by up to this percent of itself, either way, kept to 1-127.</param>
public sealed record RandomizeSettings(int? LengthPercent = null, int? VelocityPercent = null)
{
    /// <summary>True when at least one property is on.</summary>
    public bool IsAnyOn => LengthPercent is not null || VelocityPercent is not null;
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
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            changes.Write(note, now with
            {
                Velocity = NewVelocity(note, now, velocityFraction),
                LengthTicks = NewLength(note, now, lengthFraction),
            });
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

    private int? NewLength(Note note, NotePerformance now, double fraction)
    {
        if (settings.LengthPercent is not { } percent)
        {
            return now.LengthTicks;
        }

        int length = Math.Max(1, Scaled(SoundLength(note, now), percent, fraction));
        return length == SoundLength(note, now) ? now.LengthTicks : length;
    }

    /// <summary>How long the note sounds now: its exact sound length, else the length the beat plays.</summary>
    private static int SoundLength(Note note, NotePerformance now) => now.LengthTicks ?? (int)note.Beat.PlaybackDuration;

    private static int Scaled(int value, int percent, double fraction) =>
        (int)Math.Round(value * (1 + (fraction * percent / PercentBase)), MidpointRounding.AwayFromZero);
}
