using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Random pattern tool: a random rhythm (<see cref="RandomRhythm"/>) with random pitches (<see cref="RandomPitches"/>)
/// over the selected bars, written into those bars (their music is replaced) or into a new track (<see cref="WritePatternCommand"/>). The seed makes a run
/// repeatable; the dialog's Roll button picks a new one. A pitch the track cannot play is never chosen; a bar whose chord has no tone in the range uses nothing
/// and the tool says so.
/// </summary>
public static class RandomPatternTool
{
    /// <summary>The group of the generator tools in the Tools menus.</summary>
    public const string Group = PatternLibraryTool.Group;

    internal const string ToolName = "Random pattern";

    private const string LibraryFolder = "Random patterns";
    private const string GridKey = "grid";
    private const string DensityKey = "density";
    private const string LongestKey = "longest";
    private const string LowestKey = "lowest";
    private const string HighestKey = "highest";
    private const string SourceKey = "source";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string CustomKey = "custom";
    private const string ChordsKey = "chords";
    private const string ScaleNotes = "Scale notes";
    private const string ChordNotes = "Chord tones only";
    private const string AnyNotes = "Any note";
    private const int DefaultDensity = 60;
    private const int MostSteps = 8;
    private const int DefaultLongest = 2;

    private static readonly string[] SourceChoices = [ScaleNotes, ChordNotes, AnyNotes];

    /// <summary>The settings of the Random pattern dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(GridKey, "Step length", RandomRhythm.Grids[1].Words, [.. RandomRhythm.Grids.Select(grid => grid.Words)]).WithKeys(RandomRhythm.GridKeys),
        ToolField.Number(DensityKey, "Density (%)", DefaultDensity, 0, 100).Explained("The percent of steps that get a note."),
        ToolField.Number(LongestKey, "Longest note (steps)", DefaultLongest, 1, MostSteps),
        ToolField.Pitch(LowestKey, "Lowest note", "E2"),
        ToolField.Pitch(HighestKey, "Highest note", "E4"),
        ToolField.Choice(SourceKey, "Notes allowed", ScaleNotes, SourceChoices).WithKeys("scale", "chord-tones", "any"),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.ScaleNames).NamesAreData().ShownOnlyWhen(SourceKey, ScaleNotes, ChordNotes),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).WithKeys(ScaleRemapTool.RootKeys).ShownOnlyWhen(SourceKey, ScaleNotes, ChordNotes),
        ToolField.NoteSet(CustomKey, "Custom notes", ScaleRemapTool.MajorScaleMask).Explained(ScaleRemapTool.CustomNotesHint).ShownOnlyWhen(SourceKey, ScaleNotes, ChordNotes).ShownOnlyWhen(ScaleKey, ScaleTable.CustomName),
        ToolField.ChordList(ChordsKey, "Chords for chord tones", "", BarChords.TypedProblem, (ScaleKey, RootKey, CustomKey), true).Explained("With no chords added, the chord names of the song are used.").ShownOnlyWhen(SourceKey, ChordNotes),
        FollowMaps.Field(MapKinds.Scale | MapKinds.Chords, MapKinds.Scale | MapKinds.Chords).ShownOnlyWhen(SourceKey, ScaleNotes, ChordNotes),
        GeneratorSpan.TargetField,
        HumanizeNotes.SeedField,
        .. ToolLibrary.Fields,
    ];

    /// <summary>The settings a saved random pattern holds: everything but the seed.</summary>
    private static readonly string[] SettingKeys = [GridKey, DensityKey, LongestKey, LowestKey, HighestKey, SourceKey, ScaleKey, RootKey, CustomKey, ChordsKey, FollowMaps.Key, GeneratorSpan.TargetKey];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Random, LibraryFolder, Fields, SettingKeys);

    /// <summary>
    /// Writes a random pattern over the selected bars (with the settings of the library pattern they name, when asked), as one undo step; the settings can be
    /// saved to the Pattern library first. A success message names what could not be written.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, libraryProblem) = ToolLibrary.Resolve(PatternKinds.Random, LibraryFolder, Fields, SettingKeys, dialogValues, saves: true);
        var plan = libraryProblem.Length > 0 ? null : Plan(screen, values, out libraryProblem);
        if (plan is null)
        {
            return EditResult.Refused(libraryProblem);
        }

        var replaced = plan.Value.Span.ReplacedBy(values);
        var written = screen.Apply(new WritePatternCommand(ToolName, plan.Value.Pattern, plan.Value.Span.Start, GeneratorSpan.IsNewTrack(values), replaced));
        var result = GeneratorSpan.Say(written, GeneratorSpan.OtherVoicesSentence(replaced, isReplaced: true));
        return result.Success && plan.Value.Notes.Length > 0 ? result with { Message = $"{plan.Value.Notes} {result.Message}".Trim() } : result;
    }

    /// <summary>The sentence under the settings: how many notes over how many bars, and where they go.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Random, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return problem;
        }

        int count = plan.Value.Pattern.Steps.Count;
        int bars = plan.Value.Span.BarTicks.Count;
        string where = GeneratorSpan.IsNewTrack(values) ? "a new track" : "the selected bars";
        var (onChords, note) = ChordSentences(screen, values, plan.Value.Chords);
        string sentence = $"{Counts.Of(count, "random note")} over {Counts.Of(bars, "bar")}{onChords} {(count == 1 ? "goes" : "go")} into {where}.";
        string voices = GeneratorSpan.OtherVoicesSentence(plan.Value.Span.ReplacedBy(values), isReplaced: true);
        return string.Join(" ", new[] { sentence, voices, plan.Value.BareBars, note }.Where(part => part.Length > 0));
    }

    /// <summary>For chord tones: the words that name the chords, and the sentence about a numeral with "b" (both "" for the other sources).</summary>
    private static (string OnChords, string Note) ChordSentences(EditorScreen screen, ToolValues values, IReadOnlyList<ChordSpec?>? chords)
    {
        if (chords is null)
        {
            return ("", "");
        }

        var touched = ScaleRemapTool.TouchedBars(screen);
        bool useFlats = ChordBuilderTool.SongKey(screen.Score, touched).UseFlats;
        var songScale = DiatonicStep.SongScaleOf(screen.Score, touched);
        string note = BarChords.LoweredNumeralNote(screen.Score, values.Text(ChordsKey), songScale, useFlats, touched);
        return ($" on the chords {BarChords.Names(chords, useFlats)}", note);
    }

    /// <summary>The pattern the settings make over the selected bars and the sentences about the chord names, or null with the sentence that says why not.</summary>
    private static (PatternNotes Pattern, GeneratorSpan Span, IReadOnlyList<ChordSpec?>? Chords, string BareBars, string Notes)? Plan(EditorScreen screen, ToolValues values, out string problem)
    {
        var span = GeneratorSpan.From(screen.Score, screen.Selection.Items, out problem);
        if (span is null)
        {
            return null;
        }

        if (!span.Staff.IsStringed)
        {
            problem = "A random pattern goes into a track with strings: select its bars.";
            return null;
        }

        int lowest = values.Pitch(LowestKey);
        int highest = values.Pitch(HighestKey);
        if (lowest > highest)
        {
            problem = "The lowest pitch must not be above the highest pitch.";
            return null;
        }

        int stepTicks = Array.Find(RandomRhythm.Grids, grid => grid.Words == values.Text(GridKey)).Ticks;
        int seed = values.Int(HumanizeNotes.SeedKey);
        var rhythm = RandomRhythm.Build(span.BarTicks, stepTicks, values.Int(DensityKey), values.Int(LongestKey), seed);
        if (rhythm.Count == 0)
        {
            problem = "The density gives no notes: raise it.";
            return null;
        }

        var scale = ScaleRemapTool.ReadChoice(screen, values, ScaleKey, RootKey, CustomKey);
        var source = values.Text(SourceKey) switch { ChordNotes => PitchSource.ChordTones, AnyNotes => PitchSource.AnyNote, _ => PitchSource.Scale };
        var unknown = new List<string>();
        var severalChords = new List<int>();
        var songScale = DiatonicStep.SongScaleOf(screen.Score, ScaleRemapTool.TouchedBars(screen));
        var chords = source == PitchSource.ChordTones
            ? BarChords.Read(screen.Score, span.Staff, span.Start.Bar, span.BarTicks.Count, values.Text(ChordsKey), unknown, songScale, severalChords)
            : [.. span.BarTicks.Select(_ => (ChordSpec?)null)];
        // A song names a chord where it changes, so it holds until the next name; a typed "-" asks for no chord in its bar.
        if (string.IsNullOrWhiteSpace(values.Text(ChordsKey)))
        {
            chords = BarChords.CarryForward(chords);
        }

        var harmony = HarmonySource.Of(screen, values, scale, place => chords[place.Bar - span.Start.Bar]);
        IReadOnlyList<int> AtTick(int bar, int tick)
        {
            var (scaleThere, chordThere) = harmony.At(span.PlaceAt(tick));
            return RandomPitches.Candidates(lowest, highest, source, scaleThere, chordThere, pitch => GeneratorSpan.IsPlayable(span.Staff, pitch));
        }

        var steps = RandomPitches.Assign(rhythm, span.BarTicks, AtTick, seed, out problem, span.Start.Bar);
        bool usesChords = source == PitchSource.ChordTones;
        var named = usesChords ? harmony.ChordsIn(span.Start.Bar, span.BarTicks.Count) : null;
        string bareBars = usesChords ? BareBarsSentence(harmony, span) : "";
        if (harmony.MapChordAt(span.PlaceAt(span.Ticks - 1)) is not null)
        {
            severalChords.Clear(); // each note takes the chord of its own place
        }

        string notChords = unknown.Count == 0 ? "" : $"Not chords, so the bars keep the chord before: {string.Join(", ", unknown)}.";
        string notes = string.Join(" ", new[] { notChords, OstinatoTool.SeveralChords(severalChords), bareBars }.Where(part => part.Length > 0));
        return steps is null ? null : (new PatternNotes(span.Ticks, false, 0, "Major", steps), span, named, bareBars, notes);
    }

    /// <summary>The sentence about the bars of a chord tone run that have no chord, or "".</summary>
    private static string BareBarsSentence(HarmonySource harmony, GeneratorSpan span)
    {
        var bare = Enumerable.Range(span.Start.Bar, span.BarTicks.Count).Where(bar => harmony.ChordsIn(bar, 1).All(chord => chord is null)).Select(bar => bar + 1).ToList();
        return bare.Count == 0 ? "" : $"{OstinatoTool.BarsWithoutChord(bare)}: notes of the scale are used there.";
    }
}
