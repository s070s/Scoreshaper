using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>A written dynamics mark (ppp to fff) at a tick: the velocity it stands for (BR-GB41), drawn as a faint band in the velocity lane.</summary>
public sealed record RollDynamicsMark(long Tick, int Velocity)
{
    // alphaTab's dynamics ppp to fff are the velocities 15, 31, ... 127: 16 apart (as in NoteFilter.VelocityOf).
    private const int PppVelocity = 15;
    private const int VelocityStep = 16;

    /// <summary>The velocity a dynamics value stands for.</summary>
    public static int VelocityOf(DynamicValue dynamics) => PppVelocity + ((int)dynamics * VelocityStep);

    /// <summary>
    /// The marks of the edited voice of the model's staff, in time order: one where a beat with notes differs in dynamics from the one before
    /// (the song starts at f, alphaTab's default, so a song without marks has none). Rests show no mark, so they do not count.
    /// </summary>
    public static IReadOnlyList<RollDynamicsMark> From(Score score, RollModel model) =>
        [.. RollDynamicsLane.Beats(score, model).Where(beat => beat.IsChange).Select(beat => new RollDynamicsMark(beat.Tick, VelocityOf(beat.Dynamics)))];
}
