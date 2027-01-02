using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What Select by criteria asks for. Every criterion that is set must hold (AND); one left null (or None) is not applied.
/// It is a plain-words front of <see cref="NoteFilter"/>, which does the matching (see its notes for pitch, interval, length and velocity).
/// Choices where the task left room:
/// - Pitch: <see cref="PitchClass"/> (0 = C ... 11 = B) with no <see cref="Octave"/> is any octave; with an octave it is that one note.
///   An octave alone is the 12 notes C to B of it (C4 = middle C, octave 4 = MIDI 60 to 71). They narrow the lowest and highest pitch, never widen them.
/// - Interval: null = not asked; Any/Up/Down asks for a note that has an earlier note in its voice (the first note of a voice never matches).
///   With no sizes, any size counts.
/// - A technique picks the notes that have it; <see cref="Keyswitch"/> picks the notes with exactly that keyswitch note.
/// </summary>
public sealed record SelectByCriteria
{
    private const int SemitonesPerOctave = 12;

    public NoteFilterTarget Target { get; init; } = NoteFilterTarget.Notes;

    public int? LowestPitch { get; init; }

    public int? HighestPitch { get; init; }

    public int? PitchClass { get; init; }

    public int? Octave { get; init; }

    public IntervalDirection? Interval { get; init; }

    public int? SmallestInterval { get; init; }

    public int? LargestInterval { get; init; }

    public int? ShortestTicks { get; init; }

    public int? LongestTicks { get; init; }

    public int? LowestVelocity { get; init; }

    public int? HighestVelocity { get; init; }

    public NoteTechnique Technique { get; init; } = NoteTechnique.None;

    /// <summary>True = only notes with a keyswitch, false = only notes without; null = either.</summary>
    public bool? HasKeyswitch { get; init; }

    public int? Keyswitch { get; init; }

    /// <summary>The filter that does what these criteria ask.</summary>
    public NoteFilter ToFilter()
    {
        int? lowest = LowestPitch;
        int? highest = HighestPitch;
        if (Octave is { } octave)
        {
            int octaveLowest = (octave + 1) * SemitonesPerOctave;
            lowest = Math.Max(lowest ?? octaveLowest, octaveLowest);
            highest = Math.Min(highest ?? octaveLowest + SemitonesPerOctave - 1, octaveLowest + SemitonesPerOctave - 1);
        }

        bool asksInterval = Interval is not null;
        return new NoteFilter
        {
            Target = Target,
            LowestPitch = lowest,
            HighestPitch = highest,
            PitchClasses = PitchClass is { } pitchClass ? [pitchClass] : null,
            SmallestInterval = asksInterval ? SmallestInterval ?? 0 : null,
            LargestInterval = asksInterval ? LargestInterval : null,
            Direction = Interval ?? IntervalDirection.Any,
            ShortestTicks = ShortestTicks,
            LongestTicks = LongestTicks,
            LowestVelocity = LowestVelocity,
            HighestVelocity = HighestVelocity,
            Techniques = Technique,
            HasKeyswitch = HasKeyswitch,
            Keyswitch = Keyswitch,
        };
    }
}

/// <summary>
/// Select All by Criteria: picks the notes (or rests) that match every criterion, in the selection or the whole active track, and joins them to
/// the selection the way the mode switch says (<see cref="Selection.CombineByMode"/>); a result with nothing in it leaves the selection as it was.
/// Scope Selection searches the selected notes and beats (a selected note is that note only); with nothing selected it searches the active track.
/// </summary>
public static class SelectBy
{
    /// <summary>The notes or rests that match, in song order. Criteria that cannot match anything (a lowest above a highest) find nothing.</summary>
    public static IReadOnlyList<SelectedItem> Find(Score score, Selection selection, int activeTrack, SelectByCriteria criteria, PitchSelectScope scope)
    {
        var filter = criteria.ToFilter();
        if (filter.Problem().Length > 0)
        {
            return [];
        }

        bool isSelectionScope = scope == PitchSelectScope.Selection && !selection.IsEmpty;
        var found = filter.Find(score, isSelectionScope ? selection : null);
        var searched = found.Where(item => isSelectionScope || item.Position.Track == activeTrack).ToList();
        return selection.Takeable(score, searched, isSelectionScope, activeTrack);
    }

    /// <summary>Selects the matches in the mode of the switch. "" when the selection changed, else the sentence that says why not.</summary>
    public static string Run(Score score, Selection selection, int activeTrack, SelectByCriteria criteria, PitchSelectScope scope)
    {
        string problem = ProblemOf(criteria);
        if (problem.Length == 0)
        {
            problem = VoiceProblem(score, selection, activeTrack, criteria, scope);
        }

        return problem.Length > 0 ? problem : selection.CombineByMode(score, Find(score, selection, activeTrack, criteria, scope));
    }

    private static string VoiceProblem(Score score, Selection selection, int activeTrack, SelectByCriteria criteria, PitchSelectScope scope) =>
        selection.OnlyOtherVoicesMatch(
            range => Find(score, range, activeTrack, criteria, scope).Count, criteria.Target == NoteFilterTarget.Rests ? "rest" : "note");

    /// <summary>"" when the criteria can match something, else the sentence that names the rows that contradict each other (the run and the preview both say it).</summary>
    public static string ProblemOf(SelectByCriteria criteria)
    {
        var filter = criteria.ToFilter();
        if (filter.Problem().Length == 0)
        {
            return "";
        }

        if (filter.LowestPitch > filter.HighestPitch)
        {
            return criteria.Octave is null ? "Lowest pitch is above Highest pitch." : "Octave is outside the range of Lowest pitch and Highest pitch.";
        }

        if (filter.SmallestInterval > filter.LargestInterval)
        {
            return "Smallest step in semitones is above Largest step in semitones.";
        }

        if (filter.ShortestTicks > filter.LongestTicks)
        {
            return "Shortest length is longer than Longest length.";
        }

        return filter.LowestVelocity > filter.HighestVelocity ? "Lowest velocity is above Highest velocity." : filter.Problem();
    }

    private const string NotesChoice = "Notes";
    private const string RestsChoice = "Rests";
    private const string AnyChoice = "Any";
    private const string AnyNoteChoice = "Any note";
    private const string AnyOctaveChoice = "Any octave";
    private const string NotUsedChoice = "Not used";
    private const string HasKeyswitchChoice = "Has one";
    private const string HasNoKeyswitchChoice = "Has none";
    private const string ThisKeyswitchChoice = "This note";
    private const string ActiveTrackChoice = "Active track";
    private const string SelectionChoice = "Selection";
    private const int LowestOctave = -1;
    private const int HighestOctave = 9;
    private const int SemitonesPerOctave = 12;

    // The written lengths a dialog can name: a quarter note is 960 ticks.
    private static readonly (string Name, int Ticks)[] Lengths =
    [
        ("1/64", 60), ("1/32", 120), ("1/16", 240), ("1/8", 480), ("1/4", 960), ("1/2", 1920), ("Whole", 3840),
    ];

    internal static readonly (string Name, NoteTechnique Technique)[] Techniques =
    [
        ("Hammer-on or pull-off", NoteTechnique.HammerOnOrPullOff), ("Slide", NoteTechnique.Slide), ("Bend", NoteTechnique.Bend),
        ("Vibrato", NoteTechnique.Vibrato), ("Palm mute", NoteTechnique.PalmMute), ("Let ring", NoteTechnique.LetRing),
        ("Staccato", NoteTechnique.Staccato), ("Accent", NoteTechnique.Accent), ("Ghost", NoteTechnique.Ghost),
        ("Dead", NoteTechnique.Dead), ("Harmonic", NoteTechnique.Harmonic), ("Tie", NoteTechnique.Tie),
        ("Heavy accent", NoteTechnique.HeavyAccent), ("Tenuto", NoteTechnique.Tenuto), ("Trill", NoteTechnique.Trill),
        ("Left-hand tap", NoteTechnique.LeftHandTap), ("Ornament", NoteTechnique.Ornament), ("Tapping", NoteTechnique.Tapping),
        ("Slap", NoteTechnique.Slap), ("Pop", NoteTechnique.Pop), ("Pick stroke", NoteTechnique.PickStroke), ("Strum", NoteTechnique.Strum),
        ("Tremolo picking", NoteTechnique.TremoloPicking), ("Whammy bar", NoteTechnique.WhammyBar), ("Fade", NoteTechnique.Fade),
        ("Wah-wah", NoteTechnique.WahPedal), ("Golpe", NoteTechnique.Golpe), ("Rasgueado", NoteTechnique.Rasgueado),
    ];

    // A black key is one entry under both spellings; its key (below) is the sharp name the settings files kept before.
    private static readonly string[] NoteLetters = [.. Enumerable.Range(0, SemitonesPerOctave).Select(KeyNames.PitchClassNameBothWays)];

    private static readonly string[] NoteLetterKeys = [.. Enumerable.Range(0, SemitonesPerOctave).Select(pitchClass => KeyNames.PitchClassName(pitchClass, false))];

    // The lengths' keys are the names the settings files kept before the words were spelled out.
    private static readonly string[] LengthKeys = ["any", "64th", "32nd", "16th", "Eighth", "Quarter", "Half", "Whole"];

    private static readonly string[] IntervalChoices = [NotUsedChoice, nameof(IntervalDirection.Up), nameof(IntervalDirection.Down), "Either way"];

    private static readonly string[] OctaveChoices =
        [AnyOctaveChoice, .. Enumerable.Range(LowestOctave, HighestOctave - LowestOctave + 1).Select(octave => octave.ToString(CultureInfo.InvariantCulture))];

    private static readonly string[] LengthChoices = [AnyChoice, .. Lengths.Select(length => length.Name)];

    private static readonly string[] TechniqueChoices = [AnyChoice, .. Techniques.Select(technique => technique.Name)];

    // A rest has no pitch, velocity, technique or keyswitch.
    private static bool IsForNotes(ToolValues values) => values.Text("target") != RestsChoice;

    /// <summary>The settings of the Select by criteria dialog. Each one left at its default asks nothing: the ends of a range, "Any", "Not used".</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice("target", "Select", NotesChoice, NotesChoice, RestsChoice).WithKeys("notes", "rests"),
        ToolField.Choice("noteName", "Note name", AnyNoteChoice, [AnyNoteChoice, .. NoteLetters]).WithKeys(["any", .. NoteLetterKeys]).ShownOnlyWhen(IsForNotes),
        ToolField.Choice("octave", "Octave", AnyOctaveChoice, OctaveChoices).WithKeysThenNames("any").ShownOnlyWhen(IsForNotes),
        ToolField.Pitch("lowestPitch", "Lowest pitch", NoteNames.ToName(MusicLimits.LowestMidiNumber)).ShownOnlyWhen(IsForNotes),
        ToolField.Pitch("highestPitch", "Highest pitch", NoteNames.ToName(MusicLimits.HighestMidiNumber)).ShownOnlyWhen(IsForNotes),
        ToolField.Number("lowestVelocity", "Lowest velocity", NotePerformance.MinVelocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity).ShownOnlyWhen(IsForNotes),
        ToolField.Number("highestVelocity", "Highest velocity", NotePerformance.MaxVelocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity).ShownOnlyWhen(IsForNotes),
        ToolField.Choice("interval", "Step from the note before", NotUsedChoice, IntervalChoices).WithKeys("not-used", "up", "down", "either").ShownOnlyWhen(IsForNotes),
        ToolField.Number("smallestInterval", "Smallest step in semitones", 0, 0, MusicLimits.HighestMidiNumber).ShownOnlyWhen(values => values.Text("interval") != NotUsedChoice).ShownOnlyWhen(IsForNotes),
        ToolField.Number("largestInterval", "Largest step in semitones", MusicLimits.HighestMidiNumber, 0, MusicLimits.HighestMidiNumber).ShownOnlyWhen(values => values.Text("interval") != NotUsedChoice).ShownOnlyWhen(IsForNotes),
        ToolField.Choice("shortest", "Shortest length", AnyChoice, LengthChoices).WithKeys(LengthKeys),
        ToolField.Choice("longest", "Longest length", AnyChoice, LengthChoices).WithKeys(LengthKeys),
        ToolField.Choice("technique", "Technique", AnyChoice, TechniqueChoices).WithKeysThenNames("any").ShownOnlyWhen(IsForNotes),
        ToolField.Choice("keyswitch", "Keyswitch", AnyChoice, AnyChoice, HasKeyswitchChoice, HasNoKeyswitchChoice, ThisKeyswitchChoice).WithKeys("any", "has-one", "has-none", "this-note").ShownOnlyWhen(IsForNotes),
        ToolField.Pitch("keyswitchNote", "Keyswitch note", NoteNames.ToName(SemitonesPerOctave)).ShownOnlyWhen("keyswitch", ThisKeyswitchChoice).ShownOnlyWhen(IsForNotes),
        ToolField.Choice("scope", "Look in", ActiveTrackChoice, ActiveTrackChoice, SelectionChoice).WithKeys("active-track", "selection"),
    ];

    /// <summary>The criteria a dialog's settings stand for. The ends of a range ask nothing, so they are left out (a rest has no pitch or velocity to compare).</summary>
    public static SelectByCriteria ReadCriteria(ToolValues dialogValues)
    {
        // A hidden row keeps its value; it counts as not set.
        var values = Fields.Where(field => !field.IsShown(dialogValues)).Aggregate(dialogValues, (current, field) => current.With(field.Key, field.Default));
        int lowestPitch = TypedPitch(values.Text("lowestPitch"));
        int highestPitch = TypedPitch(values.Text("highestPitch"));
        int lowestVelocity = values.Int("lowestVelocity");
        int highestVelocity = values.Int("highestVelocity");
        int letter = Array.IndexOf(NoteLetters, values.Text("noteName"));
        string keyswitch = values.Text("keyswitch");
        return new SelectByCriteria
        {
            Target = values.Text("target") == RestsChoice ? NoteFilterTarget.Rests : NoteFilterTarget.Notes,
            PitchClass = letter >= 0 ? letter : null,
            Octave = int.TryParse(values.Text("octave"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int octave) ? octave : null,
            LowestPitch = lowestPitch > MusicLimits.LowestMidiNumber ? lowestPitch : null,
            HighestPitch = highestPitch < MusicLimits.HighestMidiNumber ? highestPitch : null,
            LowestVelocity = lowestVelocity > NotePerformance.MinVelocity ? lowestVelocity : null,
            HighestVelocity = highestVelocity < NotePerformance.MaxVelocity ? highestVelocity : null,
            Interval = values.Text("interval") switch
            {
                NotUsedChoice => null,
                nameof(IntervalDirection.Up) => IntervalDirection.Up,
                nameof(IntervalDirection.Down) => IntervalDirection.Down,
                _ => IntervalDirection.Any,
            },
            SmallestInterval = values.Int("smallestInterval"),
            LargestInterval = values.Int("largestInterval"),
            ShortestTicks = TicksOf(values.Text("shortest")),
            LongestTicks = TicksOf(values.Text("longest")),
            Technique = Techniques.FirstOrDefault(technique => technique.Name == values.Text("technique")).Technique,
            HasKeyswitch = keyswitch switch
            {
                HasKeyswitchChoice => true,
                HasNoKeyswitchChoice => false,
                _ => null,
            },
            Keyswitch = keyswitch == ThisKeyswitchChoice ? TypedPitch(values.Text("keyswitchNote")) : null,
        };
    }

    private static int? TicksOf(string lengthName) => Lengths.Where(length => length.Name == lengthName).Select(length => (int?)length.Ticks).FirstOrDefault();

    /// <summary>The MIDI number of a typed note name; the dialog has checked the name, so the 0 for a bad one is never used.</summary>
    private static int TypedPitch(string name) => NoteNames.TryParse(name, out int pitch) ? pitch : 0;

    private static PitchSelectScope ScopeOf(ToolValues values) => values.Text("scope") == SelectionChoice ? PitchSelectScope.Selection : PitchSelectScope.ActiveTrack;

    /// <summary>Runs the tool with its dialog settings: "" when the selection changed, else the sentence that says why not.</summary>
    public static string RunTool(EditorScreen screen, ToolValues values) =>
        Run(screen.Score, screen.Selection, screen.ActiveTrack, ReadCriteria(values), ScopeOf(values));

    /// <summary>The sentence under the settings: how many notes (or rests) OK would pick.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var criteria = ReadCriteria(values);
        string problem = ProblemOf(criteria);
        if (problem.Length > 0)
        {
            return problem;
        }

        string voiceProblem = VoiceProblem(screen.Score, screen.Selection, screen.ActiveTrack, criteria, ScopeOf(values));
        if (voiceProblem.Length > 0)
        {
            return voiceProblem;
        }

        int count = Find(screen.Score, screen.Selection, screen.ActiveTrack, criteria, ScopeOf(values)).Count;
        string noun = criteria.Target == NoteFilterTarget.Rests ? "rest" : "note";
        return $"{count} {noun}{(count == 1 ? " matches" : "s match")}.";
    }
}
