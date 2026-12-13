using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The marks of the ruler: tempo and time-signature changes, repeat signs and the song's section names (FR-A33), each at its bar (counted from 0).</summary>
public sealed record RollRulerMarks(
    IReadOnlyList<(int Bar, string Text)> Tempos,
    IReadOnlyList<(int Bar, string Text)> TimeSignatures,
    IReadOnlyList<(int Bar, bool IsStart)> Repeats,
    IReadOnlyList<(int Bar, string Text)> Sections)
{
    public static RollRulerMarks None { get; } = new([], [], [], []);

    /// <summary>Reads the marks from the master bars: a tempo is marked where it differs from the one before, a time signature where it differs from the previous bar's (and in the first bar).</summary>
    public static RollRulerMarks From(Score score)
    {
        var tempos = new List<(int Bar, string Text)>();
        var signatures = new List<(int Bar, string Text)>();
        var repeats = new List<(int Bar, bool IsStart)>();
        var sections = new List<(int Bar, string Text)>();
        double? lastTempo = null;
        (int Numerator, int Denominator)? lastSignature = null;
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            var masterBar = score.MasterBars[bar];
            foreach (var automation in masterBar.TempoAutomations)
            {
                if (lastTempo != automation.Value)
                {
                    tempos.Add((bar, string.Create(CultureInfo.InvariantCulture, $"{Math.Round(automation.Value)} bpm")));
                    lastTempo = automation.Value;
                }
            }

            var signature = ((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator);
            if (lastSignature != signature)
            {
                signatures.Add((bar, string.Create(CultureInfo.InvariantCulture, $"{signature.Item1}/{signature.Item2}")));
                lastSignature = signature;
            }

            if (masterBar.IsRepeatStart)
            {
                repeats.Add((bar, true));
            }

            if (masterBar.RepeatCount > 0)
            {
                repeats.Add((bar, false));
            }

            string sectionName = SectionName(masterBar.Section);
            if (sectionName.Length > 0)
            {
                sections.Add((bar, sectionName));
            }
        }

        return new RollRulerMarks(tempos, signatures, repeats, sections);
    }

    /// <summary>The name of a section as the score shows it: its text, else its short marker (A, B, Verse); "" when it has neither.</summary>
    private static string SectionName(Section? section)
    {
        if (section is null)
        {
            return "";
        }

        return !string.IsNullOrWhiteSpace(section.Text) ? section.Text.Trim() : (section.Marker ?? "").Trim();
    }
}

/// <summary>
/// Everything one paint of the roll needs. <paramref name="GridStepTicks"/> is the grid step in ticks (0 draws no step lines);
/// <paramref name="IsDrumStaff"/> turns off the black-key rows and shows drum names on the key column;
/// <paramref name="Range"/> is the track's pitch range (<see cref="TrackRanges.Of"/>), null when it has none;
/// <paramref name="Dynamics"/> are the written dynamics marks for the velocity lane's faint band (<see cref="RollDynamicsMark.From"/>);
/// <paramref name="LanePreview"/> are the velocities a lane drag would set, drawn instead of the notes' own;
/// <paramref name="ScaleView"/> says which scale's rows are tinted (null = none; never on a drum staff);
/// <paramref name="Strings"/> are the strings of a guitar or bass staff (<see cref="RollStrings.ViewOf"/>, null = none): they shade the rows no string can
/// play (FR-Q06), mark the open strings and the capo on the key column (FR-Q05, Q07) and number the strings inside the notes as Guitar Pro does;
/// <paramref name="OtherTracks"/> are the notes of the other visible tracks, drawn faintly behind the notes in their track's colour (FR-A29, FR-A30; null = none);
/// <paramref name="TimeSelection"/> is the stretch of time chosen on the ruler, whose arrows and x the ruler shows (FR-D08; null = none);
/// <paramref name="ShowDegrees"/> numbers the rows of the lit scale in the key column, 1 for its root (FR-I08);
/// <paramref name="PitchLabelShift"/> is added to every pitch the key column and the note labels name, so a transposing instrument can show its written pitch (FR-S11);
/// <paramref name="ShowsHands"/> draws the notes below middle C of a keyboard track in the left-hand colour (FR-S03);
/// <paramref name="Pedals"/> are the stretches with the sustain pedal down, drawn as a bar under the notes (FR-S01; null = none).
/// </summary>
public sealed record RollPaintInput(
    RollModel Model,
    RollViewport View,
    RollColours Colours,
    IReadOnlySet<SelectedItem> Selected,
    int GridStepTicks,
    RollRulerMarks Marks,
    bool IsDrumStaff = false,
    PitchRange? Range = null,
    IReadOnlyList<RollDynamicsMark>? Dynamics = null,
    IReadOnlyList<(SelectedItem Item, int Velocity)>? LanePreview = null,
    RollScaleView? ScaleView = null,
    RollStringView? Strings = null,
    RollOtherTracks? OtherTracks = null,
    RollTimeRange? TimeSelection = null,
    bool ShowDegrees = false,
    int PitchLabelShift = 0,
    bool ShowsHands = false,
    IReadOnlyList<RollPedalSpan>? Pedals = null)
{
    /// <summary>What decides the colour of the note bars (FR-K24, FR-Q02); the velocity as before unless the view says otherwise.</summary>
    public RollNoteColourMode ColourMode { get; init; } = RollNoteColourMode.Velocity;

    /// <summary>What the lane panel shows (FR-K06).</summary>
    public RollLaneKind LaneKind { get; init; } = RollLaneKind.Velocity;

    /// <summary>The written dynamics of every beat, for the dynamics lane (<see cref="RollDynamicsLane.Beats"/>); null = none.</summary>
    public IReadOnlyList<RollDynamicsBeat>? DynamicsBeats { get; init; }

    /// <summary>The notes as they were before the tool whose settings are open changed them (FR-L07), drawn faintly where they differ from the notes now; null = none.</summary>
    public RollModel? Original { get; init; }

    /// <summary>True when the note is outside the track's range; the same rule as the score's red notes (<see cref="TrackRanges.IsOutside"/>): a dead note never is.</summary>
    public bool IsOutOfRange(RollNote note) => !note.IsDead && Range is not null && !Range.Contains(note.Pitch);
}
