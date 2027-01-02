using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Polyrhythm tool: two lines that divide the same span evenly, line A into <c>notesA</c> notes and line B into <c>notesB</c>
/// notes (3 against 2 is a triplet against two plain notes). The span is one beat or one bar and repeats over the selected bars. A line whose notes are not a
/// written note value is written as a tuplet of notes of the next written length (3 in 2, 2 in 3, 5, 6 or 7 in 4, 9 in 8); a ratio that no tuplet can write is
/// refused and named. A note is a pitch (or drum sound in a drum track), one for each line. One line, or both lines (line A in the first voice and line B in a
/// second voice of the track, or line B in a new track), go into the selected bars through <see cref="WritePatternCommand"/>: the tuplet notes are written as
/// tuplet beats (<see cref="StepTuplet"/>).
/// </summary>
public static class PolyrhythmTool
{
    /// <summary>The group of the generator tools in the Tools menus.</summary>
    public const string Group = PatternLibraryTool.Group;

    internal const string ToolName = "Polyrhythm";

    internal const string LineAOnly = "Line A only";
    internal const string LineBOnly = "Line B only";
    internal const string TwoVoices = "Both lines: two voices of the track";
    internal const string TwoTracks = "Both lines: line B on a new track";

    private const string LibraryFolder = "Polyrhythms";
    private const string NotesAKey = "notesA";
    private const string NotesBKey = "notesB";
    private const string SpanKey = "span";
    private const string LinesKey = "lines";
    private const string PitchAKey = "pitchA";
    private const string PitchBKey = "pitchB";
    private const string DrumAKey = "drumA";
    private const string DrumBKey = "drumB";
    private const string BeatSpan = "One beat";
    private const string BarSpan = "One bar";
    private const int MostNotes = 12;
    private const int ClosedHiHat = 4;

    /// <summary>The note values a tuplet can be written in, as ticks (whole to sixty-fourth).</summary>
    private static readonly int[] WrittenTicks = [3840, 1920, 960, 480, 240, 120, 60];

    /// <summary>How a line is written: as plain notes (no tuplet) or as the notes of a tuplet.</summary>
    private sealed record LineShape(StepTuplet? Tuplet);

    private static bool WritesLineA(ToolValues values) => values.Text(LinesKey) != LineBOnly;

    private static bool WritesLineB(ToolValues values) => values.Text(LinesKey) != LineAOnly;

    /// <summary>The settings of the Polyrhythm dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(NotesAKey, "Line A notes in the span", 3, 1, MostNotes).ShownOnlyWhen(WritesLineA),
        ToolField.Number(NotesBKey, "Line B notes in the span", 2, 1, MostNotes).ShownOnlyWhen(WritesLineB),
        ToolField.Choice(SpanKey, "Span", BeatSpan, BeatSpan, BarSpan).WithKeys("beat", "bar"),
        ToolField.Choice(LinesKey, "Write into", LineAOnly, LineAOnly, LineBOnly, TwoVoices, TwoTracks).WithKeys("line-a", "line-b", "two-voices", "two-tracks"),
        ToolField.Pitch(PitchAKey, "Pitch of line A", "E2").ShownOnlyWhen(WritesLineA),
        ToolField.Pitch(PitchBKey, "Pitch of line B", "B2").ShownOnlyWhen(WritesLineB),
        ToolField.Choice(DrumAKey, "Drum sound of line A", EuclidTool.DrumSounds[0].Words, [.. EuclidTool.DrumSounds.Select(sound => sound.Words)]).Explained("Used in a drum track.").WithKeys(EuclidTool.DrumKeys).ShownOnlyWhen(WritesLineA),
        ToolField.Choice(DrumBKey, "Drum sound of line B", EuclidTool.DrumSounds[ClosedHiHat].Words, [.. EuclidTool.DrumSounds.Select(sound => sound.Words)]).Explained("Used in a drum track.").WithKeys(EuclidTool.DrumKeys).ShownOnlyWhen(WritesLineB),
        FollowMaps.Field(MapKinds.Scale | MapKinds.Chords, MapKinds.Scale | MapKinds.Chords).Explained("Each hit goes to the nearest note of the chord of the song map at its place, or of the scale there. Used in a track with strings."),
        .. ToolLibrary.Fields,
    ];

    /// <summary>The settings a saved polyrhythm holds: everything.</summary>
    private static readonly string[] SettingKeys = [NotesAKey, NotesBKey, SpanKey, LinesKey, PitchAKey, PitchBKey, DrumAKey, DrumBKey, FollowMaps.Key];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Polyrhythm, LibraryFolder, Fields, SettingKeys);

    /// <summary>
    /// Writes the line (or both lines) over the selected bars (with the settings of the library pattern they name, when asked), as one undo step; the settings can be
    /// saved to the Pattern library first. A success message names what could not be written.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Polyrhythm, LibraryFolder, Fields, SettingKeys, dialogValues, saves: true);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return EditResult.Refused(problem);
        }

        string lines = values.Text(LinesKey);
        var replaced = Replaced(lines, plan.Value.Span);
        var result = screen.Apply(Command(lines, plan.Value, replaced));
        return GeneratorSpan.Say(result, GeneratorSpan.OtherVoicesSentence(replaced, isReplaced: true));
    }

    /// <summary>The selected beats of other voices that go. With two voices, the first two are both written by the tool itself.</summary>
    private static IReadOnlyList<SelectedItem> Replaced(string lines, GeneratorSpan span) =>
        lines == TwoVoices ? [.. span.OtherBeats.Where(item => item.Position.Voice > 1)] : span.OtherBeats;

    /// <summary>The command for the chosen lines: one line, or line A in the first voice with line B in a second voice, or line A in the selected bars with line B in a new track.</summary>
    private static IEditCommand Command(string lines, (PatternNotes A, PatternNotes B, GeneratorSpan Span) plan, IReadOnlyList<SelectedItem> replaced)
    {
        var start = plan.Span.Start;
        var firstVoice = start with { Voice = 0 };
        return lines switch
        {
            LineBOnly => new WritePatternCommand(ToolName, plan.B, start, false, replaced),
            TwoVoices => new EntryCommand([
                new WritePatternCommand(ToolName, plan.A, firstVoice, false, replaced),
                new AddSecondVoiceCommand(firstVoice, plan.Span.BarTicks.Count),
                new WritePatternCommand(ToolName, plan.B, start with { Voice = 1 }, false)]),
            TwoTracks => new EntryCommand([new WritePatternCommand(ToolName, plan.A, start, false, replaced), new WritePatternCommand(ToolName, plan.B, start, true)]),
            _ => new WritePatternCommand(ToolName, plan.A, start, false, replaced),
        };
    }

    /// <summary>The sentence under the settings: the ratio, the span and how many notes go where.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, problem) = ToolLibrary.Resolve(PatternKinds.Polyrhythm, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        var plan = problem.Length > 0 ? null : Plan(screen, values, out problem);
        if (plan is null)
        {
            return problem;
        }

        int bars = plan.Value.Span.BarTicks.Count;
        string lines = values.Text(LinesKey);
        int notes = lines switch { LineBOnly => plan.Value.B.Steps.Count, LineAOnly => plan.Value.A.Steps.Count, _ => plan.Value.A.Steps.Count + plan.Value.B.Steps.Count };
        string where = lines == TwoTracks ? "the selected bars and a new track" : "the selected bars";
        string what = lines switch
        {
            LineAOnly => $"Line A, {values.Int(NotesAKey)}",
            LineBOnly => $"Line B, {values.Int(NotesBKey)}",
            _ => $"{values.Int(NotesAKey)} against {values.Int(NotesBKey)}",
        };
        string sentence = $"{what} in {values.Text(SpanKey).ToLowerInvariant()} over {bars} {(bars == 1 ? "bar" : "bars")}: {notes} {(notes == 1 ? "note goes" : "notes go")} into {where}.";
        return GeneratorSpan.Joined(sentence, GeneratorSpan.OtherVoicesSentence(Replaced(lines, plan.Value.Span), isReplaced: true));
    }

    /// <summary>The two lines over the selected bars, or null with the sentence that says why not.</summary>
    internal static (PatternNotes A, PatternNotes B, GeneratorSpan Span)? Plan(EditorScreen screen, ToolValues values, out string problem)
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

        bool perBeat = values.Text(SpanKey) == BeatSpan;
        string lines = values.Text(LinesKey);
        bool needA = lines != LineBOnly;
        bool needB = lines != LineAOnly;
        List<PatternStep> noSteps = [];
        problem = "";
        var stepsA = needA ? LineSteps(screen.Score, span, values, perBeat, PitchAKey, DrumAKey, NotesAKey, "A", out problem) : noSteps;
        var stepsB = stepsA is null || !needB ? noSteps : LineSteps(screen.Score, span, values, perBeat, PitchBKey, DrumBKey, NotesBKey, "B", out problem);
        return stepsA is null || stepsB is null ? null : (Notes(span, isDrum, span.OnTheMap(screen, values, stepsA)), Notes(span, isDrum, span.OnTheMap(screen, values, stepsB)), span);
    }

    /// <summary>One line over every bar: its sound first, then its notes; null and the sentence when either cannot be made.</summary>
    private static List<PatternStep>? LineSteps(Score score, GeneratorSpan span, ToolValues values, bool perBeat, string pitchKey, string drumKey, string notesKey, string line, out string problem)
    {
        int? sound = SoundOf(span.Staff, values, pitchKey, drumKey, out problem);
        return sound is null ? null : LineSteps(score, span.Start.Bar, span.BarTicks, perBeat, values.Int(notesKey), sound.Value, line, out problem);
    }

    private static PatternNotes Notes(GeneratorSpan span, bool isDrum, List<PatternStep> steps) => new(span.Ticks, isDrum, 0, "Major", steps);

    /// <summary>The drum sound (drum track) or the pitch of a line; null and the sentence when the track cannot play it.</summary>
    private static int? SoundOf(Staff staff, ToolValues values, string pitchKey, string drumKey, out string problem)
    {
        problem = "";
        if (staff.IsPercussion)
        {
            return Array.Find(EuclidTool.DrumSounds, entry => entry.Words == values.Text(drumKey)).Sound;
        }

        int pitch = values.Pitch(pitchKey);
        if (GeneratorSpan.IsPlayable(staff, pitch))
        {
            return pitch;
        }

        problem = $"The pitch {values.Text(pitchKey)} cannot be played on the strings of this track.";
        return null;
    }

    /// <summary>The notes of one line over every bar: the span (a beat, or the bar) is divided evenly into <paramref name="notes"/> notes, written plain or as a tuplet.</summary>
    private static List<PatternStep>? LineSteps(Score score, int firstBar, IReadOnlyList<int> barTicks, bool perBeat, int notes, int sound, string line, out string problem)
    {
        problem = "";
        var steps = new List<PatternStep>();
        int barStart = 0;
        for (int index = 0; index < barTicks.Count; index++)
        {
            int ticks = barTicks[index];
            var masterBar = score.MasterBars[firstBar + index];
            int unit = perBeat ? BeatChunker.BeatTicksFor((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator) : ticks;
            if (perBeat && ticks % unit != 0)
            {
                string bar = Counts.WithArticle($"{masterBar.TimeSignatureNumerator}/{masterBar.TimeSignatureDenominator} bar");
                problem = $"{char.ToUpperInvariant(bar[0])}{bar[1..]} is not a whole number of beats: choose one bar as the span.";
                return null;
            }

            var shape = ShapeOf(unit, notes);
            if (shape is null)
            {
                string span = perBeat ? "a beat" : "the bar";
                problem = $"Line {line}: {notes} notes in {span} cannot be written: change the ratio.";
                return null;
            }

            for (int start = barStart; start < barStart + ticks; start += unit)
            {
                steps.AddRange(Enumerable.Range(0, notes).Select(index => new PatternStep(
                    start + (int)Math.Round((double)index * unit / notes), (int)Math.Round((double)(index + 1) * unit / notes) - (int)Math.Round((double)index * unit / notes), [sound], null, shape.Tuplet)));
            }

            barStart += ticks;
        }

        return steps;
    }

    /// <summary>How <paramref name="notes"/> equal notes are written over <paramref name="unit"/> ticks: plain (no tuplet) when one written length is that long, else a tuplet of the longest note value that fits; null when no tuplet can.</summary>
    private static LineShape? ShapeOf(int unit, int notes)
    {
        if (unit % notes == 0 && BeatChunker.RestPieces(unit / notes) is [var single] && single.Ticks == unit / notes)
        {
            return new LineShape(null);
        }

        foreach (int written in WrittenTicks.Where(ticks => unit % ticks == 0))
        {
            int inTimeOf = unit / written;
            if (TupletCommand.Allowed.Contains((notes, inTimeOf)))
            {
                return new LineShape(new StepTuplet(notes, inTimeOf, written));
            }
        }

        return OtherShapeOf(unit, notes);
    }

    /// <summary>
    /// A tuplet of the Other tuplet window: the one note length for which the notes are more than the plain notes of that length, but fewer than twice
    /// as many. A longer or shorter length would give a ratio that nobody can read (7:3 quarters for 7 notes).
    /// </summary>
    private static LineShape? OtherShapeOf(int unit, int notes)
    {
        foreach (int written in WrittenTicks.Where(ticks => unit % ticks == 0))
        {
            int inTimeOf = unit / written;
            if (inTimeOf < notes && notes < 2 * inTimeOf && CustomTuplet.Problem(notes, inTimeOf).Length == 0)
            {
                return new LineShape(new StepTuplet(notes, inTimeOf, written));
            }
        }

        return null;
    }
}
