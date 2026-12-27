using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One Guitar Pro bend shape of the Bend dialog, as the points of a curve over the note (position 0 to 60, height in quarter tones: 4 is a whole tone, up from the
/// note's pitch). <paramref name="Points"/> gets the height. A release and a hold continue a bend: their height is where the bend before them ended.
/// </summary>
public sealed record GuitarBendKind(string Name, Func<int, IReadOnlyList<(int Offset, int Value)>> Points, bool IsPreBend = false, bool IsContinuation = false, bool IsUnison = false, bool IsCustom = false)
{
    public const int EndOffset = 60;
    private const int RiseOffset = 15;
    private const int MiddleOffset = 30;

    /// <summary>Rises to the height in the first quarter of the note, then holds it.</summary>
    public static readonly GuitarBendKind Bend = new("Bend", height => [(0, 0), (RiseOffset, height), (EndOffset, height)]);

    /// <summary>Rises to the height half way through the note and comes back to the pitch.</summary>
    public static readonly GuitarBendKind BendAndRelease = new("Bend and release", height => [(0, 0), (MiddleOffset, height), (EndOffset, 0)]);

    /// <summary>Starts at the height and holds it.</summary>
    public static readonly GuitarBendKind PreBend = new("Pre-bend", height => [(0, height), (EndOffset, height)], IsPreBend: true);

    /// <summary>Starts at the height, holds it half way through the note and comes back to the pitch.</summary>
    public static readonly GuitarBendKind PreBendAndRelease = new("Pre-bend and release", height => [(0, height), (MiddleOffset, height), (EndOffset, 0)], IsPreBend: true);

    /// <summary>On the note tied after a bent note: comes back from where the bend ended to the pitch.</summary>
    public static readonly GuitarBendKind Release = new("Release", height => [(0, height), (EndOffset, 0)], IsContinuation: true);

    /// <summary>On the note tied after a bent note: holds where the bend ended.</summary>
    public static readonly GuitarBendKind Hold = new("Hold", height => [(0, height), (EndOffset, height)], IsContinuation: true);

    /// <summary>On the lower of two selected notes of one chord, on neighbouring strings: rises (as a bend does) to the pitch of the other note, whose height is that gap.</summary>
    public static readonly GuitarBendKind Unison = new("Unison bend", height => [(0, 0), (RiseOffset, height), (EndOffset, height)], IsUnison: true);

    /// <summary>The name of the kind a curve of the bend graph has, when it is none of the others.</summary>
    public const string CustomName = "Custom curve";

    /// <summary>A curve of the bend graph (any points on the grid): written as it is, whatever its height.</summary>
    public static GuitarBendKind Custom(IReadOnlyList<(int Offset, int Value)> points) => new(CustomName, _ => points, IsCustom: true);

    public static readonly IReadOnlyList<GuitarBendKind> All = [Bend, BendAndRelease, PreBend, PreBendAndRelease, Release, Hold, Unison];
}

/// <summary>What the Bend dialog asks: the shape and its height in quarter tones, or no shape for "No bend".</summary>
public sealed record GuitarBendSettings(GuitarBendKind? Kind, int Quarters)
{
    /// <summary>The heights the dialog lists, in quarter tones: 1/4 (a slight bend), 1/2, 3/4, 1, 1 1/2, 2, 2 1/2 and 3 tones.</summary>
    public static readonly IReadOnlyList<int> Heights = [1, 2, 3, 4, 6, 8, 10, 12];

    /// <summary>The heights a pre-bend is offered in: 1/2, 1 and 1 1/2 tones.</summary>
    public static readonly IReadOnlyList<int> PreBendHeights = [2, 4, 6];

    public static readonly GuitarBendSettings Default = new(GuitarBendKind.Bend, 4);

    /// <summary>The settings of a curve of the bend graph: its highest point is the height the track's Bend up limit is checked against.</summary>
    public static GuitarBendSettings ForCurve(IReadOnlyList<(int Offset, int Value)> points) => new(GuitarBendKind.Custom(points), points.Max(point => point.Value));
}

/// <summary>
/// Bend (the Bend dialog): the selected notes get a Guitar Pro bend of one shape and height; the fret stays and alphaTab draws the bend above it, a Guitar Pro save keeps it and
/// the MIDI file plays it. A bend goes on a held note too when its curve starts at the height the tie has there, once for a selected tie (on its first selected note); a release or hold goes on a note tied after a bent note and takes its height from where that bend ended. A
/// height above the track's Bend up limit is refused with the sentence that names the limit, a drum track and a keyboard track are refused. A note shorter than 1/16 is skipped and named. A pre-bend is 1/2, 1 or 1 1/2 tones.
/// A bend replaces a slide on the same note (the message says so); a vibrato stays. A beat that cannot take the bend is skipped and named. One undo step.
/// Only the selected notes of a chord bend (the others stay), each with the same height. A unison bend needs exactly two selected notes of one chord on neighbouring strings
/// with different pitches: the lower one bends up to the pitch of the other, and the height is that gap.
/// </summary>
public sealed class GuitarBendCommand(IReadOnlyList<SelectedItem> items, GuitarBendSettings settings) : NoteEffectCommand(items)
{
    private const int QuartersPerSemitone = 2;

    /// <summary>The refusal for a track without strings (a piano, flute or voice track), for the window and the roll's Shape.</summary>
    internal const string NeedsStringsSentence = "This bend needs a track with strings. Bend and vibrato (Tools, Pitch bend) works on this track.";

    // For a unison bend: the note that bends and its height, found from the two selected notes before the run.
    private Note? unisonNote;
    private int quarters = settings.Quarters;
    private bool changedHeldPart;
    // Worked out in song order before anything is written, as the first write changes what the song says: the height each planned note
    // gets, and the height it ends at, for a Hold or Release on the note tied after it.
    private readonly Dictionary<Note, int> plannedHeights = [];
    private readonly Dictionary<Note, int> plannedEnds = [];
    private HashSet<Note> chosen = [];

    protected override bool FollowsSongOrder => true;

    public override string Description => "Add bend";

    protected override string NothingChangesSentence => "The selected notes have this bend already.";

    protected override string SettingsProblem => settings.Kind switch
    {
        null => "Choose a kind of bend.",
        { IsContinuation: true } => "",
        { IsUnison: true } => "",
        { IsCustom: true } custom => BendGraph.Problem(custom.Points(settings.Quarters)),
        { IsPreBend: true } when !GuitarBendSettings.PreBendHeights.Contains(settings.Quarters) => "A pre-bend is 1/2, 1 or 1 1/2 tones. For another height choose the type Custom curve and shape it on the graph.",
        _ => GuitarBendSettings.Heights.Contains(settings.Quarters) ? "" : "A bend is 1/4 to 3 tones high.",
    };

    protected override string RefusalFor(IReadOnlyCollection<Beat> beats)
    {
        var staves = beats.Select(beat => beat.Voice.Bar.Staff).Distinct().ToList();
        if (staves.Any(staff => staff.IsPercussion))
        {
            return "A drum track has no bends.";
        }

        if (staves.Any(staff => !staff.IsStringed))
        {
            return NeedsStringsSentence;
        }

        if (settings.Kind is not { IsContinuation: false })
        {
            return "";
        }

        // A release or hold takes its height from the bend before it, which was already inside the limit.
        var tooHigh = staves.Select(staff => RollBendLimits.OfTrack(staff.Track.Name)).FirstOrDefault(limit => quarters > limit.UpSemitones * QuartersPerSemitone);
        return tooHigh?.Sentence ?? "";
    }

    private static bool IsTooShort(Beat beat) => beat.Duration > Duration.Sixteenth;

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (IsTooShort(beat))
        {
            return EffectPlan.Skip;
        }

        if (settings.Kind is { IsUnison: true })
        {
            return PlanUnison(beat);
        }

        if (!beat.Voice.Bar.Staff.IsStringed || notes.Any(note => HeightFor(note) is null))
        {
            return EffectPlan.Skip;
        }

        foreach (var note in notes)
        {
            Remember(note, HeightFor(note)!.Value);
        }

        return notes.All(note => IsAsAsked(note, plannedHeights[note])) ? EffectPlan.Already : EffectPlan.Write;
    }

    private void Remember(Note note, int height)
    {
        plannedHeights[note] = height;
        int end = settings.Kind!.Points(height)[^1].Value;
        plannedEnds[note] = end;
        if (end != 0)
        {
            return;
        }

        // Back at the fretted note: a note tied further on has nothing to release, up to one that starts a bend of its own.
        var after = SkipRules.TieOf(note).SkipWhile(part => part != note).Skip(1);
        foreach (var part in after.TakeWhile(part => part.BendPoints is not { Count: > 0 } points || points[0].Value != 0))
        {
            plannedEnds[part] = 0;
        }
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes)
    {
        // alphaTab writes a run of three or more grace notes as 1/32 notes.
        if (IsTooShort(beat))
        {
            return beat.GraceType == GraceType.None ? SkipReason.TooShortToBend : SkipReason.Grace;
        }

        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            return SkipRules.PitchReasonFor(beat, chosen: notes);
        }

        if (settings.Kind is { IsContinuation: true })
        {
            return SkipReason.NoBendToContinue;
        }

        return notes.Any(note => note.IsTieDestination && IsChosenEarlier(note)) ? SkipReason.BendOnTiedNote : SkipReason.HeldBendStart;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in settings.Kind is { IsUnison: true } ? [unisonNote!] : notes)
        {
            BendSlideExclusion.ClearBend(note);
            BendSlideExclusion.ClearSlides(note);
            BendSlideExclusion.Write(note, settings.Kind!.Points(plannedHeights[note]));
            changedHeldPart |= BendSlideExclusion.CarryToHeldParts(note, note.BendPoints![^1].Value).Count > 0;
        }
    }

    // A slide the bend replaces links to its target note, the exact curve of a tie is on its first note and its held parts can change too: all go back on an undo.
    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => note.SlideTarget).OfType<Note>().Concat(notes.SelectMany(SkipRules.TieOf)).Select(touched => touched.Beat);

    /// <summary>A bend and a slide cannot be on the same note: the bend replaces the slide, and the message says on how many notes.</summary>
    public override EditResult Apply(Score score)
    {
        var selected = BendSlideExclusion.Selected(score, SelectedItems);
        string unisonProblem = settings.Kind is { IsUnison: true } ? FindUnison(selected) : "";
        if (unisonProblem.Length > 0)
        {
            return EditResult.Refused(unisonProblem);
        }

        var slid = selected.Where(BendSlideExclusion.HasSlide).ToList();
        changedHeldPart = false;
        plannedHeights.Clear();
        plannedEnds.Clear();
        chosen = [.. selected];
        var result = base.Apply(score);
        var said = BendSlideExclusion.Say(result, slid.Count(note => !BendSlideExclusion.HasSlide(note)), "bend", "slide");
        return BendSlideExclusion.SayHeld(said, changedHeldPart);
    }

    /// <summary>Finds the note a unison bend bends and its height; the sentence that says why not when the selection is not two notes of one chord on neighbouring strings with different pitches.</summary>
    private string FindUnison(List<Note> selected)
    {
        if (selected.Count != 2 || selected[0].Beat != selected[1].Beat)
        {
            return "A unison bend needs exactly two selected notes of one chord.";
        }

        if (Math.Abs(selected[0].String - selected[1].String) != 1)
        {
            return "A unison bend needs two notes on neighbouring strings.";
        }

        int gap = (int)Math.Abs(selected[0].RealValue - selected[1].RealValue);
        if (gap == 0)
        {
            return "The two notes sound the same pitch already, so there is nothing to bend.";
        }

        unisonNote = selected[0].RealValue < selected[1].RealValue ? selected[0] : selected[1];
        quarters = gap * QuartersPerSemitone;
        return GuitarBendSettings.Heights.Contains(quarters) ? "" : "A bend is 1/4 to 3 tones high.";
    }

    private EffectPlan PlanUnison(Beat beat)
    {
        if (!beat.Voice.Bar.Staff.IsStringed || (unisonNote!.IsTieDestination && !CanStartOnHeld(unisonNote)))
        {
            return EffectPlan.Skip;
        }

        plannedHeights[unisonNote] = quarters;
        return IsAsAsked(unisonNote, quarters) ? EffectPlan.Already : EffectPlan.Write;
    }

    /// <summary>
    /// The height this note gets in quarter tones; null when the note cannot take this kind (a curve that does not start where the held note is; a release
    /// or hold with no bend before it).
    /// </summary>
    private int? HeightFor(Note note)
    {
        if (settings.Kind is not { IsContinuation: true })
        {
            return !note.IsTieDestination || CanStartOnHeld(note) ? quarters : null;
        }

        int height = note.IsTieDestination ? HeldHeight(note) : 0;
        return height == 0 ? null : height;
    }

    /// <summary>A held note is not struck again: a bend goes on it only when its curve starts where the note before ends, and once for a selected tie.</summary>
    private bool CanStartOnHeld(Note note) =>
        !settings.Kind!.IsPreBend && !IsChosenEarlier(note) && settings.Kind.Points(quarters)[0].Value == HeldHeight(note);

    private bool IsChosenEarlier(Note note) => SkipRules.TieOf(note).TakeWhile(part => part != note).Any(chosen.Contains);

    /// <summary>The height at which a held note begins: where the nearest part before it that has a curve ends (as planned by this run), else 0.</summary>
    private int HeldHeight(Note note)
    {
        for (var part = note.TieOrigin; part is not null && part != note; part = part.TieOrigin)
        {
            if (plannedEnds.TryGetValue(part, out int planned))
            {
                return planned;
            }

            if (part.BendPoints is { Count: > 0 } points)
            {
                return (int)points[^1].Value;
            }
        }

        return 0;
    }


    // Both sides are compared as the window draws them, so a bend that only stands on the note with other points (a file's, or a plain two-point one) is not written again.
    private bool IsAsAsked(Note note, int height) =>
        !BendSlideExclusion.HasExactCurve(SkipRules.FirstOfTie(note)) && BendGraph.ReadPoints(note).SequenceEqual(BendGraph.AsDrawn(BendGraph.ForFile(settings.Kind!.Points(height))));
}
