using AlphaTab.Model;
using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Polymeter tool: a cycle of <c>cycle</c> steps (of one grid length, a quarter note = one beat) repeats from the start of the
/// selected bars to their end without caring where the bar lines are, so a 5-step cycle over 4/4 shifts against the bar from bar to bar. The cycle comes from a
/// Euclidean rhythm, a seeded random rhythm or the first steps of the first selected bar (its notes and pitches). A hit is a note of one step; a miss is a rest; a note
/// stops at its bar line, and a step that a bar line cuts counts as a whole step of the cycle. The cycle goes into the selected bars (their music is replaced) or, as the
/// second of two tracks, into a new track that runs against the first, which stays as it is (<see cref="WritePatternCommand"/>).
/// </summary>
public static class PolymeterTool
{
    /// <summary>The group of the generator tools in the Tools menus.</summary>
    public const string Group = PatternLibraryTool.Group;

    internal const string ToolName = "Polymeter";

    private const string LibraryFolder = "Polymeters";
    private const string CycleKey = "cycle";
    private const string GridKey = "grid";
    private const string SourceKey = "source";
    private const string HitsKey = "hits";
    private const string RotationKey = "rotation";
    private const string DensityKey = "density";
    private const string PitchKey = "pitch";
    private const string DrumKey = "drum";
    private const string TracksKey = "tracks";
    private const string OneTrack = "One track (replace the selected bars)";
    private const string TwoTracks = "Two tracks (cycle on a new track)";
    private const string EuclidSource = "Euclidean rhythm";
    private const string RandomSource = "Random rhythm";
    private const string SelectionSource = "First selected bar";
    private const int DefaultCycle = 5;
    private const int MostSteps = 64;
    private const int DefaultHits = 3;
    private const int DefaultDensity = 50;
    private const int PercentBase = 100;

    /// <summary>The settings of the Polymeter dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(CycleKey, "Cycle length (steps)", DefaultCycle, 1, MostSteps),
        ToolField.Choice(GridKey, "Step length", RandomRhythm.Grids[1].Words, [.. RandomRhythm.Grids.Select(grid => grid.Words)]).WithKeys(RandomRhythm.GridKeys),
        ToolField.Choice(SourceKey, "Cycle comes from", EuclidSource, EuclidSource, RandomSource, SelectionSource).WithKeys("euclid", "random", "selection"),
        ToolField.Number(HitsKey, "Hits", DefaultHits, 1, MostSteps).Explained("How many steps of the cycle get a hit, spread as evenly as possible.").ShownOnlyWhen(SourceKey, EuclidSource),
        ToolField.Number(RotationKey, "Rotation", 0, -MostSteps, MostSteps).Explained("Steps later; a negative number is steps earlier.").ShownOnlyWhen(SourceKey, EuclidSource),
        ToolField.Number(DensityKey, "Density (%)", DefaultDensity, 1, PercentBase).Explained("The percent of steps that get a note.").ShownOnlyWhen(SourceKey, RandomSource),
        ToolField.Pitch(PitchKey, "Pitch of a hit", "E2").Explained("Used in a track with strings. A drum track uses Drum sound instead.").ShownOnlyWhen(SourceKey, EuclidSource, RandomSource),
        ToolField.Choice(DrumKey, "Drum sound", EuclidTool.DrumSounds[0].Words, [.. EuclidTool.DrumSounds.Select(sound => sound.Words)]).Explained("Used in a drum track.").WithKeys(EuclidTool.DrumKeys).ShownOnlyWhen(SourceKey, EuclidSource, RandomSource),
        FollowMaps.Field(MapKinds.Scale | MapKinds.Chords, MapKinds.Scale | MapKinds.Chords).Explained("Each hit goes to the nearest note of the chord of the song map at its place, or of the scale there. Used in a track with strings.")
            .ShownOnlyWhen(SourceKey, EuclidSource, RandomSource),
        ToolField.Choice(TracksKey, "Write into", OneTrack, OneTrack, TwoTracks).WithKeys("one-track", "two-tracks"),
        HumanizeNotes.SeedField.ShownOnlyWhen(SourceKey, RandomSource),
        .. ToolLibrary.Fields,
    ];

    /// <summary>The settings a saved polymeter holds: everything but the seed.</summary>
    private static readonly string[] SettingKeys = [CycleKey, GridKey, SourceKey, HitsKey, RotationKey, DensityKey, PitchKey, DrumKey, FollowMaps.Key, TracksKey];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Polymeter, LibraryFolder, Fields, SettingKeys);

    /// <summary>
    /// Writes the cycle over the selected bars or into a new track (with the settings of the library pattern they name, when asked), as one undo step; the settings
    /// can be saved to the Pattern library first. A success message names what could not be written.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Polymeter, LibraryFolder, Fields, SettingKeys, dialogValues, saves: true);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return EditResult.Refused(problem);
        }

        // A cycle read from the selected bar comes from one voice only, so the other voice is not in the new music and stays.
        bool isReplaced = values.Text(SourceKey) != SelectionSource;
        var others = OtherVoices(values, plan.Value.Span);
        IReadOnlyList<SelectedItem> replaced = isReplaced ? others : [];
        var written = screen.Apply(new WritePatternCommand(ToolName, plan.Value.Pattern, plan.Value.Span.Start, values.Text(TracksKey) == TwoTracks, replaced));
        string sentence = GeneratorSpan.Joined(LeftOutSentence(plan.Value.LeftOut), GeneratorSpan.OtherVoicesSentence(others, isReplaced));
        return GeneratorSpan.Say(written, sentence);
    }

    /// <summary>The selected beats of other voices in the bars the cycle writes over: none for two tracks, which leave the bars as they are.</summary>
    private static IReadOnlyList<SelectedItem> OtherVoices(ToolValues values, GeneratorSpan span) =>
        values.Text(TracksKey) == TwoTracks ? [] : span.OtherBeats;

    /// <summary>"" or how many notes of the first selected bar no step of the cycle could take.</summary>
    private static string LeftOutSentence(int count)
    {
        if (count == 0)
        {
            return "";
        }

        string notes = count == 1 ? "1 note of the bar lies between the steps and is left out" : $"{count} notes of the bar lie between the steps and are left out";
        return $"{notes}: choose a shorter step length.";
    }

    /// <summary>The sentence under the settings: the cycle drawn with x for a hit and . for a miss, and what goes where.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Polymeter, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return problem;
        }

        int bars = plan.Value.Span.BarTicks.Count;
        int notes = plan.Value.Pattern.Steps.Count;
        string where = values.Text(TracksKey) == TwoTracks ? "a new track" : "the selected bars";
        string drawn = $"{plan.Value.Cycle} repeats over {bars} {(bars == 1 ? "bar" : "bars")}: {notes} {(notes == 1 ? "note goes" : "notes go")} into {where}.";
        string voices = GeneratorSpan.OtherVoicesSentence(OtherVoices(values, plan.Value.Span), values.Text(SourceKey) != SelectionSource);
        return GeneratorSpan.Joined(GeneratorSpan.Joined(drawn, LeftOutSentence(plan.Value.LeftOut)), voices);
    }

    /// <summary>The pattern the settings make over the selected bars, with the cycle drawn, or null with the sentence that says why not.</summary>
    private static (PatternNotes Pattern, GeneratorSpan Span, string Cycle, int LeftOut)? Plan(EditorScreen screen, ToolValues values, out string problem)
    {
        var span = GeneratorSpan.From(screen.Score, screen.Selection.Items, out problem);
        if (span is null)
        {
            return null;
        }

        bool isDrum = span.Staff.IsPercussion;
        if (!isDrum && !span.Staff.IsStringed)
        {
            problem = "A pattern goes into a track with strings or a drum track: select its bars.";
            return null;
        }

        int stepTicks = Array.Find(RandomRhythm.Grids, grid => grid.Words == values.Text(GridKey)).Ticks;
        var cycle = Cycle(screen, span, values, stepTicks, out int leftOut, out problem);
        if (cycle is null)
        {
            return null;
        }

        var notes = CycleNotes(span.BarTicks, stepTicks, cycle);
        // A cycle taken from the song keeps its own notes.
        notes = values.Text(SourceKey) == SelectionSource ? notes : span.OnTheMap(screen, values, notes);
        string drawn = string.Concat(cycle.Select(step => step is null ? '.' : 'x'));
        return (new PatternNotes(span.Ticks, isDrum, 0, "Major", notes), span, drawn, leftOut);
    }

    /// <summary>The hit of each step of the cycle (null = a rest; only its notes and their marks count), or null with the sentence that says why there is no cycle.</summary>
    private static PatternStep?[]? Cycle(EditorScreen screen, GeneratorSpan span, ToolValues values, int stepTicks, out int leftOut, out string problem)
    {
        leftOut = 0;
        int length = values.Int(CycleKey);
        string source = values.Text(SourceKey);
        problem = "";
        if (source == SelectionSource)
        {
            var captured = SelectedCycle(screen, span, length, stepTicks, out leftOut, out problem);
            if (captured is null || captured.Any(step => step is not null))
            {
                return captured;
            }

            problem = $"The first {length} steps of the bar have no notes: choose a longer cycle.";
            return null;
        }

        int[] sound = [SoundOf(span.Staff, values, out problem)];
        if (problem.Length > 0)
        {
            return null;
        }

        var hits = source == RandomSource ? RandomHits(values, length) : Euclid.Pattern(values.Int(HitsKey), length, values.Int(RotationKey));
        if (source == EuclidSource && values.Int(HitsKey) > length)
        {
            problem = "The hits cannot be more than the cycle length.";
            return null;
        }

        if (!hits.Contains(true))
        {
            problem = "The density gives no notes: raise it.";
            return null;
        }

        return [.. hits.Select(hit => hit ? new PatternStep(0, 0, sound) : null)];
    }

    /// <summary>The drum sound (drum track) or the pitch the hits play; 0 and the sentence when the track cannot play it.</summary>
    private static int SoundOf(Staff staff, ToolValues values, out string problem)
    {
        problem = "";
        if (staff.IsPercussion)
        {
            return Array.Find(EuclidTool.DrumSounds, entry => entry.Words == values.Text(DrumKey)).Sound;
        }

        int pitch = values.Pitch(PitchKey);
        if (!GeneratorSpan.IsPlayable(staff, pitch))
        {
            problem = $"The pitch {values.Text(PitchKey)} cannot be played on the strings of this track.";
        }

        return pitch;
    }

    private static bool[] RandomHits(ToolValues values, int length)
    {
        var random = new Random(values.Int(HumanizeNotes.SeedKey));
        int density = values.Int(DensityKey);
        return [.. Enumerable.Range(0, length).Select(_ => random.Next(PercentBase) < density)];
    }

    /// <summary>
    /// The first steps of the first selected bar: a step gets the notes that start nearest to it (the later ones on a tie, so notes on the step always
    /// win); the rest are misses. <paramref name="leftOut"/> counts the notes that another one took the step from.
    /// </summary>
    private static PatternStep?[]? SelectedCycle(EditorScreen screen, GeneratorSpan span, int length, int stepTicks, out int leftOut, out string problem)
    {
        leftOut = 0;
        var captured = OstinatoTool.BarMotif(screen, span, out problem);
        if (captured is null)
        {
            return null;
        }

        var cycle = new PatternStep?[length];
        var distances = new int[length];
        // A rest inside a tuplet is a miss like any rest.
        foreach (var step in captured.Steps.Where(step => step.Pitches.Count > 0))
        {
            int index = (int)Math.Floor(((double)step.Start / stepTicks) + 0.5);
            if (index >= length)
            {
                continue;
            }

            int distance = Math.Abs(step.Start - (index * stepTicks));
            if (cycle[index] is not null && distance > distances[index])
            {
                leftOut += step.Pitches.Count;
                continue;
            }

            leftOut += cycle[index]?.Pitches.Count ?? 0;
            cycle[index] = step;
            distances[index] = distance;
        }

        return cycle;
    }

    /// <summary>A note for each hit of the cycle, which runs on across the bar lines, one step long and cut short at the end of its bar.</summary>
    private static List<PatternStep> CycleNotes(IReadOnlyList<int> barTicks, int stepTicks, PatternStep?[] cycle)
    {
        var notes = new List<PatternStep>();
        int barStart = 0;
        int step = 0;
        foreach (int ticks in barTicks)
        {
            for (int start = barStart; start < barStart + ticks; start += stepTicks, step++)
            {
                if (cycle[step % cycle.Length] is { } hit)
                {
                    notes.Add(hit with { Start = start, Length = Math.Min(stepTicks, barStart + ticks - start), Tuplet = null });
                }
            }

            barStart += ticks;
        }

        return notes;
    }
}
