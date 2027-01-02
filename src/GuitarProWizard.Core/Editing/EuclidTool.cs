using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Euclidean pattern tool: <c>hits</c> hits spread over <c>steps</c> steps of one grid length with a rotation
/// (<see cref="Euclid"/>), repeated from the start of the selected bars to their end. Each hit is a note of one step with the chosen pitch (or the chosen drum
/// sound in a drum track); each miss is a rest. The pattern goes into the selected bars (their music is replaced) or a new track
/// (<see cref="WritePatternCommand"/>); a note stops at its bar line.
/// </summary>
public static class EuclidTool
{
    /// <summary>The group of the generator tools in the Tools menus.</summary>
    public const string Group = PatternLibraryTool.Group;

    internal const string ToolName = "Euclidean pattern";

    private const string LibraryFolder = "Euclidean patterns";
    private const string HitsKey = "hits";
    private const string StepsKey = "steps";
    private const string RotationKey = "rotation";
    private const string GridKey = "grid";
    private const string PitchKey = "pitch";
    private const string DrumKey = "drum";
    private const int DefaultHits = 3;
    private const int DefaultSteps = 8;
    private const int MostSteps = 64;

    /// <summary>The fixed keys of <see cref="DrumSounds"/> that a settings file keeps instead of the shown words.</summary>
    internal static readonly string[] DrumKeys =
    [
        "kick", "side-stick", "snare", "hand-clap", "closed-hi-hat", "pedal-hi-hat", "low-tom", "open-hi-hat", "mid-tom", "crash", "high-tom", "ride",
        "crash-2", "ride-bell", "floor-tom", "cowbell", "tambourine", "hi-hat-splash",
    ];

    private const string SplashWords = "Splash cymbal";

    /// <summary>The words a file may hold for a drum that has another name now; any other text stays as it is.</summary>
    internal static string NewWordsOf(string savedWords) => savedWords == "Hi-hat splash" ? SplashWords : savedWords;

    /// <summary>The standard kit of 18 drums with their General MIDI numbers: the 12 the Percussion pane always had, then Crash 2, Ride bell, Floor tom, Cowbell, Tambourine and Splash cymbal.</summary>
    public static readonly (string Words, int Sound)[] DrumSounds =
    [
        ("Kick", 36), ("Side stick", 37), ("Snare", 38), ("Hand clap", 39), ("Closed hi-hat", 42), ("Pedal hi-hat", 44),
        ("Low tom", 45), ("Open hi-hat", 46), ("Mid tom", 47), ("Crash", 49), ("High tom", 50), ("Ride", 51),
        ("Crash 2", 57), ("Ride bell", 53), ("Floor tom", 43), ("Cowbell", 56), ("Tambourine", 54), (SplashWords, 55),
    ];

    /// <summary>The settings a saved Euclidean pattern holds: everything.</summary>
    private static readonly string[] SettingKeys = [HitsKey, StepsKey, RotationKey, GridKey, PitchKey, DrumKey, FollowMaps.Key, GeneratorSpan.TargetKey];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Euclid, LibraryFolder, Fields, SettingKeys);

    /// <summary>The settings of the Euclidean pattern dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(HitsKey, "Hits", DefaultHits, 1, MostSteps),
        ToolField.Number(StepsKey, "Steps", DefaultSteps, 1, MostSteps),
        ToolField.Number(RotationKey, "Rotation", 0, -MostSteps, MostSteps).Explained("Steps later; a negative number is steps earlier."),
        ToolField.Choice(GridKey, "Step length", RandomRhythm.Grids[1].Words, [.. RandomRhythm.Grids.Select(grid => grid.Words)]).WithKeys(RandomRhythm.GridKeys),
        ToolField.Pitch(PitchKey, "Pitch of a hit", "E2"),
        ToolField.Choice(DrumKey, "Drum sound", DrumSounds[0].Words, [.. DrumSounds.Select(sound => sound.Words)]).Explained("Used in a drum track.").WithKeys(EuclidTool.DrumKeys),
        FollowMaps.Field(MapKinds.Scale | MapKinds.Chords, MapKinds.Scale | MapKinds.Chords).Explained("Each hit goes to the nearest note of the chord of the song map at its place, or of the scale there. Used in a track with strings."),
        GeneratorSpan.TargetField,
        .. ToolLibrary.Fields,
    ];

    /// <summary>
    /// Writes the pattern over the selected bars (with the settings of the library pattern they name, when asked), as one undo step; the settings can be
    /// saved to the Pattern library first. A success message names what could not be written.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Euclid, LibraryFolder, Fields, SettingKeys, dialogValues, saves: true);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return EditResult.Refused(problem);
        }

        var replaced = plan.Value.Span.ReplacedBy(values);
        var result = screen.Apply(new WritePatternCommand(ToolName, plan.Value.Pattern, plan.Value.Span.Start, GeneratorSpan.IsNewTrack(values), replaced));
        return GeneratorSpan.Say(result, GeneratorSpan.OtherVoicesSentence(replaced, isReplaced: true));
    }

    /// <summary>The sentence under the settings: the pattern drawn with x for a hit and . for a miss, and where it goes.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Euclid, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return problem;
        }

        if (plan.Value.Pattern.Steps.Count == 0)
        {
            return WritePatternCommand.NoNotes;
        }

        string drawn = string.Concat(Euclid.Pattern(values.Int(HitsKey), values.Int(StepsKey), values.Int(RotationKey)).Select(hit => hit ? 'x' : '.'));
        int bars = plan.Value.Span.BarTicks.Count;
        string where = GeneratorSpan.IsNewTrack(values) ? "a new track" : "the selected bars";
        string sentence = $"{drawn} repeats over {bars} {(bars == 1 ? "bar" : "bars")}: {plan.Value.Pattern.Steps.Count} {(plan.Value.Pattern.Steps.Count == 1 ? "note goes" : "notes go")} into {where}.";
        return GeneratorSpan.Joined(sentence, GeneratorSpan.OtherVoicesSentence(plan.Value.Span.ReplacedBy(values), isReplaced: true));
    }

    /// <summary>The pattern the settings make over the selected bars, or null with the sentence that says why not.</summary>
    private static (PatternNotes Pattern, GeneratorSpan Span)? Plan(EditorScreen screen, ToolValues values, out string problem)
    {
        var span = GeneratorSpan.From(screen.Score, screen.Selection.Items, out problem);
        if (span is null)
        {
            return null;
        }

        int hits = values.Int(HitsKey);
        int steps = values.Int(StepsKey);
        if (hits > steps)
        {
            problem = "The hits cannot be more than the steps.";
            return null;
        }

        bool isDrum = span.Staff.IsPercussion;
        if (!isDrum && !span.Staff.IsStringed)
        {
            problem = "A pattern goes into a track with strings or a drum track: select its bars.";
            return null;
        }

        int sound = isDrum ? Array.Find(DrumSounds, entry => entry.Words == values.Text(DrumKey)).Sound : values.Pitch(PitchKey);
        if (!isDrum && !GeneratorSpan.IsPlayable(span.Staff, sound))
        {
            problem = $"The pitch {values.Text(PitchKey)} cannot be played on the strings of this track.";
            return null;
        }

        int stepTicks = Array.Find(RandomRhythm.Grids, grid => grid.Words == values.Text(GridKey)).Ticks;
        var hitsByStep = Euclid.Pattern(hits, steps, values.Int(RotationKey));
        var notes = span.OnTheMap(screen, values, HitNotes(span.BarTicks, stepTicks, hitsByStep, sound));
        return (new PatternNotes(span.Ticks, isDrum, 0, "Major", notes), span);
    }

    /// <summary>A note for each hit of the pattern, one step long, cut short at the end of its bar. The pattern starts again at every bar, so a bar that is not 8 steps long ends it early.</summary>
    private static List<PatternStep> HitNotes(IReadOnlyList<int> barTicks, int stepTicks, bool[] hitsByStep, int sound)
    {
        var notes = new List<PatternStep>();
        int barStart = 0;
        foreach (int ticks in barTicks)
        {
            for (int start = barStart, step = 0; start < barStart + ticks; start += stepTicks, step++)
            {
                if (hitsByStep[step % hitsByStep.Length])
                {
                    notes.Add(new PatternStep(start, Math.Min(stepTicks, barStart + ticks - start), [sound]));
                }
            }

            barStart += ticks;
        }

        return notes;
    }
}
