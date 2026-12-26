using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What the lane panel under the notes shows (FR-K06). The view only; the song never changes.</summary>
public enum RollLaneKind
{
    /// <summary>The exact velocity of every note, which can be dragged (the usual lane).</summary>
    Velocity,

    /// <summary>The written dynamics (ppp to fff) of every beat, as the score shows them; read only.</summary>
    Dynamics,
}

/// <summary>The written dynamics of one beat of the edited voice and where it sounds.</summary>
public sealed record RollDynamicsBeat(long Tick, DynamicValue Dynamics, bool IsChange)
{
    /// <summary>The velocity the dynamics stand for (BR-GB41), which fixes the height of its bar in the lane.</summary>
    public int Velocity => RollDynamicsMark.VelocityOf(Dynamics);

    /// <summary>The mark as the score writes it: "ppp", "mf", "fff".</summary>
    public string Text => Dynamics.ToString().ToLowerInvariant();
}

/// <summary>The words and the reading of the lane kinds (FR-K06).</summary>
public static class RollDynamicsLane
{
    /// <summary>The words of the kinds, as the menus and the tool's choice list show them.</summary>
    public static IReadOnlyList<(RollLaneKind Kind, string Name)> Choices { get; } =
    [
        (RollLaneKind.Velocity, "Velocity"),
        (RollLaneKind.Dynamics, "Dynamics"),
    ];

    /// <summary>The kind the settings start with: the velocity lane.</summary>
    public static RollLaneKind Default => RollLaneKind.Velocity;

    /// <summary>The words of a kind.</summary>
    public static string NameOf(RollLaneKind kind) => Choices.First(choice => choice.Kind == kind).Name;

    /// <summary>The kind with these words; the default one when no kind has them (an old or edited settings file).</summary>
    public static RollLaneKind Named(string? name) =>
        Choices.Where(choice => choice.Name == name).Select(choice => choice.Kind).DefaultIfEmpty(Default).First();

    /// <summary>
    /// The written dynamics of every beat that has a note, in the edited voice of the model's staff, in time order. The song starts at f (alphaTab's
    /// default), so the first beat is a change only when it differs from that. <see cref="RollDynamicsMark.From"/> is made of the changes.
    /// </summary>
    public static IReadOnlyList<RollDynamicsBeat> Beats(Score score, RollModel model)
    {
        var beats = new List<RollDynamicsBeat>();
        var staff = score.Tracks[model.TrackIndex].Staves[model.StaffIndex];
        var previous = DynamicValue.F;
        for (int bar = 0; bar < staff.Bars.Count && bar < model.Time.BarCount; bar++)
        {
            var voices = staff.Bars[bar].Voices;
            if (model.EditedVoice >= voices.Count)
            {
                continue;
            }

            foreach (var beat in voices[model.EditedVoice].Beats.Where(beat => !beat.IsRest))
            {
                bool isChange = beat.Dynamics != previous;
                previous = beat.Dynamics;
                beats.Add(new RollDynamicsBeat(model.Time.BarStart(bar) + (long)Math.Round(beat.DisplayStart), beat.Dynamics, isChange));
            }
        }

        return beats;
    }
}
