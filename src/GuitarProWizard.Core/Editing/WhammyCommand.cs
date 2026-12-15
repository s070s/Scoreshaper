using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One whammy bar shape of the Whammy bar dialog, as the points of a curve over the beat (position 0 to 60, height in quarter tones: 4 is a whole tone). The height
/// is how far the bar goes from the pitch, down (negative) or up (positive).
/// </summary>
public sealed record WhammyKind(string Name, Func<int, IReadOnlyList<(int Offset, int Value)>> Points)
{
    public const int EndOffset = 60;
    private const int QuickOffset = 15;
    private const int MiddleOffset = 30;

    /// <summary>Goes from the pitch to the height over the whole beat and stays there.</summary>
    public static readonly WhammyKind Dive = new("Dive", height => [(0, 0), (EndOffset, height)]);

    /// <summary>Goes to the height and back to the pitch.</summary>
    public static readonly WhammyKind Dip = new("Dip", height => [(0, 0), (MiddleOffset, height), (EndOffset, 0)]);

    /// <summary>Starts at the height and comes back to the pitch over the whole beat.</summary>
    public static readonly WhammyKind Rise = new("Rise", height => [(0, height), (EndOffset, 0)]);

    /// <summary>Starts at the height and comes up to the pitch quickly, then holds it.</summary>
    public static readonly WhammyKind Scoop = new("Scoop", height => [(0, height), (QuickOffset, 0), (EndOffset, 0)]);

    /// <summary>A dip below the pitch with no return: goes to the height quickly and stays there (a slackened string).</summary>
    public static readonly WhammyKind Slack = new("Slack", height => [(0, 0), (QuickOffset, height), (EndOffset, height)]);

    public static readonly IReadOnlyList<WhammyKind> All = [Dive, Dip, Rise, Scoop, Slack];
}

/// <summary>What the Whammy bar dialog asks: the shape and its height in quarter tones, or no shape to take the whammy bar off.</summary>
public sealed record WhammySettings(WhammyKind? Kind, int Quarters)
{
    public const int LowestQuarters = -12;
    public const int HighestQuarters = 4;

    /// <summary>What the dialog starts with: a dive down one whole tone.</summary>
    public static readonly WhammySettings Default = new(WhammyKind.Dive, -4);
}

/// <summary>
/// Whammy bar (the Whammy bar dialog): the beat of each selected note gets one whammy bar curve over its whole length, so a chord takes it together, or loses its
/// whammy bar. The curve is the song's own beat setting, so a Guitar Pro save keeps it and the roll draws it. A drum beat and a beat of a track without strings
/// are skipped and named. One undo step.
/// </summary>
public sealed class WhammyCommand(IReadOnlyList<SelectedItem> items, WhammySettings settings) : NoteEffectCommand(items)
{
    public override string Description => settings.Kind is null ? "Remove whammy bar" : "Add whammy bar";

    protected override string NothingChangesSentence => settings.Kind is null ? "The selected notes have no whammy bar." : "The selected notes have this whammy bar already.";

    protected override string SettingsProblem =>
        settings.Kind is null || (settings.Quarters is >= WhammySettings.LowestQuarters and <= WhammySettings.HighestQuarters && settings.Quarters != 0)
            ? ""
            : "The whammy bar goes from 3 tones down to 1 tone up.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion || !staff.IsStringed)
        {
            return EffectPlan.Skip;
        }

        return IsAsAsked(beat) ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        Clear(beat);
        if (settings.Kind is null)
        {
            return;
        }

        foreach (var (offset, value) in settings.Kind.Points(settings.Quarters))
        {
            beat.AddWhammyBarPoint(new BendPoint(offset, value));
        }
    }

    /// <summary>Takes the whammy bar off a beat, with the values alphaTab works out from its points.</summary>
    internal static void Clear(Beat beat)
    {
        beat.WhammyBarType = WhammyType.None;
        beat.WhammyBarPoints?.Clear();
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
        beat.IsContinuedWhammy = false;
    }

    private bool IsAsAsked(Beat beat)
    {
        var have = beat.WhammyBarPoints ?? [];
        if (settings.Kind is null)
        {
            return have.Count == 0 && beat.WhammyBarType == WhammyType.None;
        }

        var want = settings.Kind.Points(settings.Quarters);
        return have.Count == want.Count && have.Zip(want).All(pair => pair.First.Offset == pair.Second.Offset && pair.First.Value == pair.Second.Value);
    }
}
