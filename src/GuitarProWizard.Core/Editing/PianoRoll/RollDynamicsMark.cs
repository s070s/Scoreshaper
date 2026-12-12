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
    /// The marks of the edited voice of the model's staff, in time order: one where the beats' dynamics differ from the beat before
    /// (the song starts at f, alphaTab's default, so a song without marks has none).
    /// </summary>
    public static IReadOnlyList<RollDynamicsMark> From(Score score, RollModel model)
    {
        var marks = new List<RollDynamicsMark>();
        var staff = score.Tracks[model.TrackIndex].Staves[model.StaffIndex];
        var previous = DynamicValue.F;
        for (int bar = 0; bar < staff.Bars.Count && bar < model.Time.BarCount; bar++)
        {
            var voices = staff.Bars[bar].Voices;
            if (model.EditedVoice >= voices.Count)
            {
                continue;
            }

            foreach (var beat in voices[model.EditedVoice].Beats)
            {
                if (beat.Dynamics == previous)
                {
                    continue;
                }

                previous = beat.Dynamics;
                marks.Add(new RollDynamicsMark(model.Time.BarStart(bar) + (long)Math.Round(beat.DisplayStart), VelocityOf(previous)));
            }
        }

        return marks;
    }
}
