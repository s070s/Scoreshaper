using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>How far a random pitch may move from the note's own pitch: up to Amount semitones either way, or (with a scale) up to Amount scale steps either way, so the result is a note of the scale.</summary>
public sealed record RandomPitchRange(int Amount, ScaleChoice? Scale = null);

/// <summary>
/// What a Randomize run changes: a property is off when its amount is null, and left alone then.
/// </summary>
/// <param name="LengthPercent">How long each note sounds may change by up to this percent, either way (the sound length, MIDI only).</param>
/// <param name="VelocityPoints">Each velocity may change by up to this many points (as in Humanize), either way, kept to 1-127.</param>
/// <param name="StartTicks">Each note may start up to this many ticks earlier or later (its MIDI timing offset); its end stays where it is unless the ends move too.</param>
/// <param name="EndTicks">Each note may end up to this many ticks earlier or later (its MIDI sound length); its start stays where it is unless the starts move too.</param>
/// <param name="Pitch">Each pitch may change inside this range (<see cref="RandomPitchRange"/>); a beat with no playable result keeps its pitches and is listed.</param>
public sealed record RandomizeSettings(int? LengthPercent = null, int? VelocityPoints = null, int? StartTicks = null, int? EndTicks = null, RandomPitchRange? Pitch = null)
{
    /// <summary>True when a property other than the pitch is on (these are the per-note MIDI values).</summary>
    public bool IsAnyValueOn => LengthPercent is not null || VelocityPoints is not null || StartTicks is not null || EndTicks is not null;

    /// <summary>True when at least one property is on.</summary>
    public bool IsAnyOn => IsAnyValueOn || Pitch is not null;
}

/// <summary>
/// Gives the selected notes random new pitches inside a <see cref="RandomPitchRange"/>, as the other pitch tools do (<see cref="RemapNotesCommand"/>:
/// a playable string and fret for every changed note, else the beat is skipped and listed). The same seed on the same notes gives the same pitches.
/// </summary>
public sealed class RandomizePitchCommand(IReadOnlyList<SelectedItem> items, RandomPitchRange range, int seed) : RemapNotesCommand(items)
{
    private Random random = new(seed);
    // One draw for each held note: its parts must get the same new pitch.
    private readonly Dictionary<Note, int> tieAmounts = [];

    public override string Description => "Randomize pitch";

    protected override string NothingChangesSentence => "No selected note changes pitch with this range.";

    protected override void Prepare(Dictionary<Beat, List<Note>> notesByBeat)
    {
        random = new Random(seed);
        tieAmounts.Clear();
    }

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => Moved((int)note.RealValue, AmountFor(note))).ToList();

    // The draws are needed only while the run is planned, so the Undo list does not keep them.
    private protected override void WrittenBeats(IReadOnlyList<Beat> beats)
    {
        tieAmounts.Clear();
        base.WrittenBeats(beats);
    }

    private int AmountFor(Note note)
    {
        var first = SkipRules.FirstOfTie(note);
        if (!tieAmounts.TryGetValue(first, out int amount))
        {
            amount = random.Next(-range.Amount, range.Amount + 1);
            tieAmounts[first] = amount;
        }

        return amount;
    }

    private int Moved(int pitch, int amount) =>
        range.Scale is { } scale ? DiatonicStep.Step(pitch, scale, amount, OutsideDirection.Up) : pitch + amount;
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
    private RandomizePitchCommand? pitchCommand;

    public string Description => "Randomize";

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        pitchCommand = null;
        var pitchResult = ApplyPitch(score);
        changes.Clear();

        // The notes found before the pitch run are the ones: it may put a note on another string, where its old key no longer finds it.
        var random = new Random(seed);
        List<Note> valued = settings.IsAnyValueOn ? notes : [];
        foreach (var note in valued)
        {
            double lengthFraction = HumanizeNotes.DrawFraction(random);
            double velocityFraction = HumanizeNotes.DrawFraction(random);
            int startChange = HumanizeNotes.Draw(random, settings.StartTicks ?? 0);
            int endChange = HumanizeNotes.Draw(random, settings.EndTicks ?? 0);
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            changes.Write(note, WithTiming(note, now with { Velocity = NewVelocity(note, now, velocityFraction) }, lengthFraction, startChange, endChange));
        }

        if (!changes.Any && pitchCommand is null)
        {
            return EditResult.Refused(pitchResult is { Message.Length: > 0 } ? pitchResult.Message : NothingChangesSentence);
        }

        var bars = changes.Bars.Union(pitchResult?.ChangedBars ?? []).Order().ToList();
        return EditResult.Done(bars) with { Message = pitchResult?.Message ?? "" };
    }

    /// <summary>Undo runs the steps of Apply backwards: the MIDI values first, then the pitches.</summary>
    public void Undo(Score score)
    {
        changes.Undo();
        pitchCommand?.Undo(score);
    }

    /// <summary>The pitch part of a run with this number (a number of its own, apart from the one of the other properties).</summary>
    internal static RandomizePitchCommand PitchPart(IReadOnlyList<SelectedItem> items, RandomPitchRange range, int seed) => new(items, range, seed + 1);

    /// <summary>Runs the pitch part when it is on. <see cref="pitchCommand"/> stays set only when it changed something; the result is null when the pitch is off.</summary>
    private EditResult? ApplyPitch(Score score)
    {
        if (settings.Pitch is not { } range)
        {
            return null;
        }

        var command = PitchPart(items, range, seed);
        var result = command.Apply(score);
        pitchCommand = result.Success ? command : null;
        return result;
    }

    private int? NewVelocity(Note note, NotePerformance now, double fraction)
    {
        if (settings.VelocityPoints is not { } points)
        {
            return now.Velocity;
        }

        int velocity = VelocityNotes.Clamp(VelocityNotes.Of(note) + (int)Math.Round(fraction * points, MidpointRounding.AwayFromZero));
        return velocity == VelocityNotes.Of(note) ? now.Velocity : velocity;
    }

    /// <summary>
    /// The note's timing values after the length percent, then the start and end moves: the start is the timing offset, the end is the offset
    /// plus the sound length. A start that moves leaves the end where it is, and the other way round. The sound never gets shorter than
    /// <see cref="NoteLength.ShortestSound"/>: the edge that did not move gives way, or the end when both moved.
    /// </summary>
    private NotePerformance WithTiming(Note note, NotePerformance now, double lengthFraction, int startChange, int endChange)
    {
        if (settings.LengthPercent is null && settings.StartTicks is null && settings.EndTicks is null)
        {
            return now;
        }

        // A mark or the grace note decides how long this note sounds: only its start moves, and no length is stored.
        if (NoteLength.KeepsItsLength(note))
        {
            return now with { OffsetTicks = now.OffsetTicks + startChange };
        }

        int length = SoundLength(note, now);
        int shortest = NoteLength.ShortestSound(length);
        int newLength = settings.LengthPercent is { } percent ? Math.Max(shortest, Scaled(length, percent, lengthFraction)) : length;
        int start = now.OffsetTicks + startChange;
        int end = now.OffsetTicks + newLength + endChange;
        if (end - start < shortest)
        {
            if (settings.EndTicks is null)
            {
                start = end - shortest;
            }
            else
            {
                end = start + shortest;
            }
        }

        return now with { OffsetTicks = start, LengthTicks = end - start == length ? now.LengthTicks : NoteLength.StoredTicks(note, end - start) };
    }

    /// <summary>How long the note sounds now: its exact sound length, else the length it is written, with the notes tied after it.</summary>
    private static int SoundLength(Note note, NotePerformance now) => now.LengthTicks ?? NoteLength.UnstoredTicks(note);

    private static int Scaled(int value, int percent, double fraction) =>
        (int)Math.Round(value * (1 + (fraction * percent / PercentBase)), MidpointRounding.AwayFromZero);
}
