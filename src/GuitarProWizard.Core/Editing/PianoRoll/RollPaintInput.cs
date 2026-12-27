using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The marks of the ruler: tempo changes at their ticks; time-signature changes, repeat signs, endings and the song's section names (FR-A33) at their bars (counted from 0).</summary>
public sealed record RollRulerMarks(
    IReadOnlyList<(long Tick, string Text)> Tempos,
    IReadOnlyList<(int Bar, string Text)> TimeSignatures,
    IReadOnlyList<(int Bar, bool IsStart)> Repeats,
    IReadOnlyList<(int Bar, string Text)> Sections)
{
    public static RollRulerMarks None { get; } = new([], [], [], []);

    /// <summary>The endings of the repeats (BR-GL9): each run of bars with the same ending numbers, with its text such as "1. 2.".</summary>
    public IReadOnlyList<(int FirstBar, int LastBar, string Text)> Endings { get; init; } = [];

    /// <summary>The song's chord names (FR-S14), each at the tick of its beat, in time order; a tick that two tracks name takes the first track's name.</summary>
    public IReadOnlyList<(long Tick, string Text)> Chords { get; init; } = [];

    /// <summary>Every tempo of the song (FR-S15) at the tick it starts, in time order, for the tempo line; a tempo that repeats the one before is left out.</summary>
    public IReadOnlyList<(long Tick, double BeatsPerMinute)> TempoLine { get; init; } = [];

    /// <summary>The section and the written chord that apply at the tick, for the status line over the ruler; "" when there is neither.</summary>
    public string NamesAt(RollTimeMap time, long tick)
    {
        var section = Sections
            .Where(mark => mark.Bar >= 0 && mark.Bar < time.BarCount && time.BarStart(mark.Bar) <= tick)
            .OrderBy(mark => mark.Bar)
            .LastOrDefault();
        var chord = Chords.Where(mark => mark.Tick <= tick).OrderBy(mark => mark.Tick).LastOrDefault();
        return string.Join("   ", new[] { section.Text, chord.Text }.Where(text => !string.IsNullOrEmpty(text)));
    }

    /// <summary>Reads the marks from the master bars: a tempo is marked where it differs from the one before, a time signature where it differs from the previous bar's (and in the first bar).</summary>
    public static RollRulerMarks From(Score score)
    {
        var tempos = new List<(long Tick, string Text)>();
        var signatures = new List<(int Bar, string Text)>();
        var repeats = new List<(int Bar, bool IsStart)>();
        var sections = new List<(int Bar, string Text)>();
        var tempoLine = new List<(long Tick, double BeatsPerMinute)>();
        double? lastTempo = null;
        (int Numerator, int Denominator)? lastSignature = null;
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            var masterBar = score.MasterBars[bar];
            foreach (var automation in masterBar.TempoAutomations.OrderBy(mark => mark.RatioPosition))
            {
                if (lastTempo != automation.Value)
                {
                    long tick = (long)Math.Round(masterBar.Start + (automation.RatioPosition * masterBar.CalculateDuration()));
                    tempos.Add((tick, string.Create(CultureInfo.InvariantCulture, $"{Math.Round(automation.Value)} BPM")));
                    tempoLine.Add((tick, automation.Value));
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

            string sectionName = SectionMarker.TitleOf(masterBar.Section);
            if (sectionName.Length > 0)
            {
                sections.Add((bar, sectionName));
            }
        }

        return new RollRulerMarks(tempos, signatures, repeats, sections) { Chords = ChordsOf(score), TempoLine = tempoLine, Endings = EndingsOf(score) };
    }

    private static List<(int FirstBar, int LastBar, string Text)> EndingsOf(Score score)
    {
        var endings = new List<(int FirstBar, int LastBar, string Text)>();
        int before = 0;
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            int numbers = (int)score.MasterBars[bar].AlternateEndings;
            if (numbers != 0 && numbers == before)
            {
                endings[^1] = endings[^1] with { LastBar = bar };
            }
            else if (numbers != 0)
            {
                endings.Add((bar, bar, LineMarks.EndingText(numbers)));
            }

            before = numbers;
        }

        return endings;
    }

    /// <summary>The room left of a text of the ruler and between two of them.</summary>
    public const double TextGap = 3;

    /// <summary>
    /// Where the time signatures and tempo texts of the row stand (their left x), worked out for the whole song so a text never moves when its neighbour
    /// scrolls out of view. A tempo at the start of a bar with a time signature stands behind it; a tempo that would touch a text before it, or a
    /// later time signature, is left out.
    /// </summary>
    public IReadOnlyList<(string Text, double X)> PlaceTexts(RollViewport view, RollTimeMap time, Func<string, double> widthOf)
    {
        var signatures = TimeSignatures.Where(mark => mark.Bar >= 0 && mark.Bar < time.BarCount)
            .Select(mark => (Tick: time.BarStart(mark.Bar), mark.Text, Left: view.XOf(time.BarStart(mark.Bar)) + TextGap, Width: widthOf(mark.Text)))
            .ToList();
        var placed = signatures.Select(mark => (mark.Text, X: mark.Left)).ToList();
        double lastRight = double.NegativeInfinity;
        foreach (var (tick, text) in Tempos)
        {
            double width = widthOf(text);
            var own = signatures.Where(mark => mark.Tick == tick).ToList();
            double left = own.Count > 0 ? own[0].Left + own[0].Width + TextGap : view.XOf(tick) + TextGap;
            bool touches = left < lastRight + TextGap
                || signatures.Any(mark => mark.Tick != tick && left < mark.Left + mark.Width && left + width > mark.Left);
            if (touches)
            {
                continue;
            }

            placed.Add((text, left));
            lastRight = left + width;
        }

        return placed;
    }

    /// <summary>
    /// Where each ending stands on the upper row: its line from the start of its first bar to the end of its last, and its text behind the bar number. The text
    /// is "" when it would run past the first bar, where the next bar number stands or the ending is over.
    /// </summary>
    public IReadOnlyList<(double Left, double Right, double TextX, string Text)> PlaceEndings(RollViewport view, RollTimeMap time, Func<string, double> widthOf)
    {
        return Endings.Where(ending => ending.FirstBar >= 0 && ending.LastBar < time.BarCount).Select(ending =>
        {
            double left = view.XOf(time.BarStart(ending.FirstBar));
            double textX = left + TextGap + widthOf((ending.FirstBar + 1).ToString(CultureInfo.InvariantCulture)) + (2 * TextGap);
            bool fits = textX + widthOf(ending.Text) <= view.XOf(time.BarEnd(ending.FirstBar));
            return (left, view.XOf(time.BarEnd(ending.LastBar)), textX, fits ? ending.Text : "");
        }).ToList();
    }

    /// <summary>The chord names written above the beats of every track, at their ticks; the first track that names a tick gives its name.</summary>
    private static List<(long Tick, string Text)> ChordsOf(Score score)
    {
        var names = new SortedDictionary<long, string>();
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves).Where(staff => staff.Chords is not null))
        {
            foreach (var beat in staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => !string.IsNullOrEmpty(beat.ChordId)))
            {
                string name = staff.Chords!.Get(beat.ChordId!)?.Name.Trim() ?? "";
                long tick = (long)Math.Round(beat.Voice.Bar.MasterBar.Start + beat.DisplayStart);
                if (name.Length > 0)
                {
                    names.TryAdd(tick, name);
                }
            }
        }

        return [.. names.Select(pair => (pair.Key, pair.Value))];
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
    double GridStepTicks,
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
    /// <summary>The tool of the roll: it decides whether one selected note shows the repeat button.</summary>
    public RollTool Tool { get; init; } = RollTool.Select;

    /// <summary>What decides the colour of the note bars (FR-K24, FR-Q02); the velocity as before unless the view says otherwise.</summary>
    public RollNoteColourMode ColourMode { get; init; } = RollNoteColourMode.Velocity;

    /// <summary>Notes of voices 2 to 4 take their <see cref="VoiceColours"/> while the colouring is by velocity (View menu, Colour voices); the screen only.</summary>
    public bool ColourVoices { get; init; }

    /// <summary>The colour the person gave the track shown (<see cref="TrackColours"/>): its notes take it unless a colouring by pitch, string or bend, or the red of out of range, decides; null = the usual note colour.</summary>
    public SKColor? TrackColour { get; init; }

    /// <summary>The colour numbers the person gave the tracks of the song (<see cref="RollTrackColours.ChosenIn"/>), for the faint notes of the other tracks; null = none.</summary>
    public IReadOnlyList<int?>? ChosenColours { get; init; }

    /// <summary>What the lane panel shows (FR-K06).</summary>
    public RollLaneKind LaneKind { get; init; } = RollLaneKind.Velocity;

    /// <summary>The written dynamics of every beat, for the dynamics lane (<see cref="RollDynamicsLane.Beats"/>); null = none.</summary>
    public IReadOnlyList<RollDynamicsBeat>? DynamicsBeats { get; init; }

    /// <summary>The notes as they were before the tool whose settings are open changed them (FR-L07), drawn faintly where they differ from the notes now; null = none.</summary>
    public RollModel? Original { get; init; }

    /// <summary>The bars of the shown staff with a wrong length (<see cref="WrongBarsOf"/>): the ruler tints their cells. Null = none.</summary>
    public IReadOnlySet<int>? WrongBars { get; init; }

    /// <summary>The bars of one staff that the score marks as too short or too long.</summary>
    public static IReadOnlySet<int> WrongBarsOf(IEnumerable<SongCheckProblem> problems, int track, int staff) =>
        problems.Where(problem => problem.TrackIndex == track && problem.StaffIndex == staff).Select(problem => problem.BarIndex).ToHashSet();

    /// <summary>True when the note is outside the track's range; the same rule as the score's red notes (<see cref="TrackRanges.IsOutside"/>): a dead note never is.</summary>
    public bool IsOutOfRange(RollNote note) => RollStatusWords.IsOutside(note, Range);
}
