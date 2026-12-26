using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// What a Guitar Pro file cannot hold and another format can (MusicXML): a loudness outside ppp to fff, and a tremolo or roll with other than 1 to 3 strokes.
/// <see cref="Apply"/> gives the song the nearest the file has, for the moment of a write; <see cref="Restore"/> puts the song back.
/// </summary>
internal sealed class GuitarProLimits
{
    private const int MostStrokes = 3;

    private readonly List<Action> undo = [];

    /// <summary>One part of a warning for each kind that was changed, with the number of marks.</summary>
    public List<string> Parts { get; } = [];

    public static GuitarProLimits Apply(Score score)
    {
        var limits = new GuitarProLimits();
        var beats = ScoreFacts.AllBeats(score).ToList();
        limits.RoundLoudness(beats);
        limits.RoundStrokes(beats);
        return limits;
    }

    /// <summary>The sentence about what a Guitar Pro file of the song rounds, or nothing. The song stays as it is.</summary>
    public static IEnumerable<string> WarningsFor(Score score)
    {
        var limits = Apply(score);
        limits.Restore();
        return limits.Parts.Count == 0
            ? []
            : [$"Guitar Pro cannot hold every mark exactly, so some were rounded: {string.Join(", ", limits.Parts)}."];
    }

    public void Restore()
    {
        foreach (var action in Enumerable.Reverse(undo))
        {
            action();
        }

        undo.Clear();
    }

    private void RoundLoudness(List<Beat> beats)
    {
        var outside = beats.Where(beat => Nearest(beat.Dynamics) != beat.Dynamics).ToList();
        // Counted before any change. A loudness that lasts is one mark for all beats that carry it on; an accent counts on its own beat.
        int marks = outside.Count(beat => !IsLasting(beat.Dynamics) || DynamicCommand.CarriedTo(beat) != beat.Dynamics);
        foreach (var beat in outside)
        {
            SetDynamics(beat, Nearest(beat.Dynamics));
        }

        if (marks > 0)
        {
            Parts.Add($"{marks} loudness {(marks == 1 ? "mark" : "marks")} became the nearest one Guitar Pro has");
        }
    }

    private void RoundStrokes(List<Beat> beats)
    {
        int rounded = 0;
        foreach (var picking in beats.Select(beat => beat.TremoloPicking).OfType<TremoloPickingEffect>())
        {
            var before = picking.Marks;
            if (before >= 1 && before <= MostStrokes)
            {
                continue;
            }

            picking.Marks = MostStrokes;
            undo.Add(() => picking.Marks = before);
            rounded++;
        }

        if (rounded > 0)
        {
            Parts.Add($"{rounded} {(rounded == 1 ? "tremolo or roll" : "tremolos or rolls")} got {MostStrokes} strokes");
        }
    }

    // n, pppp and softer, ffff and louder: a loudness that holds until the next mark. The others outside the range are accents.
    private static bool IsLasting(DynamicValue mark) =>
        mark == DynamicValue.N || mark.ToString().StartsWith("PPPP", StringComparison.Ordinal) || mark.ToString().StartsWith("FFFF", StringComparison.Ordinal);

    private static DynamicValue Nearest(DynamicValue mark)
    {
        if (mark <= DynamicValue.FFF)
        {
            return mark;
        }

        if (IsLasting(mark))
        {
            return mark.ToString().StartsWith('F') ? DynamicValue.FFF : DynamicValue.PPP;
        }

        // An accent is played loud on its note; these also end soft.
        return mark is DynamicValue.SFP or DynamicValue.SFPP or DynamicValue.SFZP ? DynamicValue.P : DynamicValue.F;
    }

    private void SetDynamics(Beat beat, DynamicValue dynamics)
    {
        var old = beat.Dynamics;
        var oldNotes = beat.Notes.Select(note => (note, note.Dynamics)).ToList();
        beat.Dynamics = dynamics;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = dynamics;
        }

        undo.Add(() =>
        {
            beat.Dynamics = old;
            foreach (var (note, noteDynamics) in oldNotes)
            {
                note.Dynamics = noteDynamics;
            }
        });
    }
}
