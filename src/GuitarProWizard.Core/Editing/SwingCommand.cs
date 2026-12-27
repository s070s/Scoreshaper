using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which notes swing: the off-beat eighth notes (the second of every pair of eighths) or the off-beat sixteenth notes.</summary>
public enum SwingUnit
{
    Eighth,
    Sixteenth,
}

/// <summary>The swing a bar was given: the unit and the amount in percent (50 = straight, about 67 = triplet feel, 75 = dotted feel).</summary>
public sealed record SwingMark(SwingUnit Unit, int Amount);

/// <summary>
/// The swing of each bar, worked out from its notes: every swung note carries its own delay (<see cref="NotePerformance.SwingTicks"/>), so a MIDI save
/// does not swing twice. A Guitar Pro save turns the swing of a bar into the nearest triplet-feel mark (<see cref="FeelOf"/>).
/// </summary>
public static class SwingMarks
{
    /// <summary>The least and most swing the tool gives, in percent of the pair of notes.</summary>
    public const int Straight = 50;
    public const int Hardest = 75;

    /// <summary>The most swing the roll's settings gave on their old scale (percent: 0 was straight, this the triplet feel, amount 66); kept to convert old saved settings.</summary>
    public const int RollMostPercent = 66;

    internal const int EighthTicks = 480;
    internal const int SixteenthTicks = 240;

    private const int PercentBase = 100;
    private const double OnGridTolerance = 0.5;
    private const double TripletAmount = 200.0 / 3;
    private const double MidwayToTriplet = (Straight + TripletAmount) / 2;
    private const double MidwayToDotted = (TripletAmount + Hardest) / 2;

    /// <summary>The swing amount (50 to 66) of an old saved roll swing setting: 0 percent is straight (50), <see cref="RollMostPercent"/> is the triplet feel (66).</summary>
    public static int AmountOfRollPercent(int percent) => Straight + (percent * (RollMostPercent - Straight) / RollMostPercent);

    /// <summary>The swing most off-beat notes of the bar have, over all tracks; null when none of them is swung. A swung note moved onto a beat does not count.</summary>
    public static SwingMark? Get(MasterBar bar)
    {
        var notes = bar.Score.Tracks.SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars[(int)bar.Index].Voices)
            .SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes);
        return notes.Select(MarkOf).OfType<SwingMark>()
            .GroupBy(mark => mark)
            .OrderByDescending(same => same.Count())
            .FirstOrDefault()?.Key;
    }

    /// <summary>How many ticks the off-beat note of a pair of <paramref name="unitTicks"/> notes starts later at this amount (50 = none).</summary>
    internal static int DelayTicks(int unitTicks, int amount) => unitTicks * 2 * (amount - Straight) / PercentBase;

    /// <summary>
    /// True when the note swings: it is the second of a pair of <paramref name="unitTicks"/> notes and at least that long. A shorter note and a note
    /// in a tuplet stay straight, as with a swing sign: delayed alone it would run into the next note. So does every note of a bar whose beat does
    /// not hold whole pairs (<see cref="FitsBar"/>).
    /// </summary>
    internal static bool IsOffBeat(Note note, int unitTicks)
    {
        // A grace note stands where its main note does and goes along with it: it has no place of its own.
        if (note.Beat.GraceType != GraceType.None || VoiceFlow.IsTuplet(note.Beat) || LengthWithTies(note) < unitTicks - OnGridTolerance)
        {
            return false;
        }

        return FitsBar(note.Beat.Voice.Bar.MasterBar, unitTicks) && IsOffBeatPlace(TupletTime.StartInMeasure(note.Beat), unitTicks);
    }

    /// <summary>False where a beat of three cannot hold whole pairs: 1/8 in 6/8, 9/8 and 12/8, 1/8 and 1/16 in 6/16, 9/16 and 12/16.</summary>
    internal static bool FitsBar(MasterBar bar, int unitTicks)
    {
        bool isBeatOfThree = (int)bar.TimeSignatureNumerator is 6 or 9 or 12 && MeterGrid.IsCompound(bar);
        return !isBeatOfThree || MeterGrid.BeatTicks(bar) % (unitTicks * 2) == 0;
    }

    /// <summary>True when the place (ticks from the start of the measure) is the second of a pair of <paramref name="unitTicks"/>.</summary>
    internal static bool IsOffBeatPlace(double startInMeasure, int unitTicks) =>
        Math.Abs((startInMeasure % (unitTicks * 2)) - unitTicks) < OnGridTolerance;

    /// <summary>The note's values with this swing delay in place of the swing they had; the rest of the timing offset stays.</summary>
    internal static NotePerformance WithSwing(NotePerformance now, int delayTicks) =>
        now with { OffsetTicks = now.OffsetTicks - now.SwingTicks + delayTicks, SwingTicks = delayTicks };

    /// <summary>The written length of the note with the notes tied after it.</summary>
    private static double LengthWithTies(Note note)
    {
        double ticks = note.Beat.DisplayDuration;
        for (var tied = note.TieDestination; tied is not null; tied = tied.TieDestination)
        {
            ticks += tied.Beat.DisplayDuration;
        }

        return ticks;
    }

    private static SwingMark? MarkOf(Note note)
    {
        int delay = NotePerformances.Get(note)?.SwingTicks ?? 0;
        if (delay == 0)
        {
            return null;
        }

        if (IsOffBeat(note, EighthTicks))
        {
            return new SwingMark(SwingUnit.Eighth, AmountOf(delay, EighthTicks));
        }

        return IsOffBeat(note, SixteenthTicks) ? new SwingMark(SwingUnit.Sixteenth, AmountOf(delay, SixteenthTicks)) : null;
    }

    private static int AmountOf(int delayTicks, int unitTicks) => Straight + (int)Math.Round((double)delayTicks * PercentBase / (unitTicks * 2));

    /// <summary>The triplet feel nearest to the swing: straight below 58 percent, triplet up to 70, dotted above (the same for sixteenths).</summary>
    public static TripletFeel FeelOf(SwingMark mark)
    {
        bool isEighth = mark.Unit == SwingUnit.Eighth;
        if (mark.Amount < MidwayToTriplet)
        {
            return TripletFeel.NoTripletFeel;
        }

        bool isTriplet = mark.Amount < MidwayToDotted;
        return isTriplet ? (isEighth ? TripletFeel.Triplet8th : TripletFeel.Triplet16th) : (isEighth ? TripletFeel.Dotted8th : TripletFeel.Dotted16th);
    }
}

/// <summary>
/// Apply swing: the off-beat notes of the unit (the second eighth, or the second sixteenth, of every pair counted from the start of the measure) start later,
/// so the pair splits amount : (100 - amount) instead of 50 : 50. The delay is added to the note's MIDI timing offset (50 percent adds nothing); the
/// notation stays as it is, so pitch, string and rhythm never change and no beat can be skipped. The note remembers the delay
/// (<see cref="NotePerformance.SwingTicks"/>), from which <see cref="SwingMarks"/> works out the triplet feel a Guitar Pro save carries. A second Apply
/// swing first takes off what the note carries, so the amount set is the amount heard (50 takes the swing away). Notes shorter than the unit, in a tuplet or off the pair
/// grid are left alone, and so are bars whose beat does not hold whole pairs (50 percent takes their swing and sign away too). A triplet-feel sign on a bar it works on is first turned into such delays in every track and voice, so it is not counted twice.
/// Undo puts every note's earlier values and the signs back.
/// </summary>
public sealed class SwingCommand(IReadOnlyList<SelectedItem> items, SwingUnit unit, int amount) : IEditCommand
{
    private const int TripletEighthDelay = 160;
    private const int DottedEighthDelay = 240;

    private readonly PerformanceChanges changes = new();
    private readonly List<(MasterBar Bar, TripletFeel Feel)> clearedSigns = [];

    public string Description => "Apply swing";

    /// <summary>After a refusal: true when no selected note could swing, false when they have this swing already.</summary>
    internal bool FoundNoOffBeatNote { get; private set; }

    /// <summary>After a refusal: true when the beat of no chosen bar holds this swing.</summary>
    internal bool RefusedForBars { get; private set; }

    public EditResult Apply(Score score)
    {
        if (amount is < SwingMarks.Straight or > SwingMarks.Hardest)
        {
            return EditResult.Refused($"Swing is {SwingMarks.Straight} to {SwingMarks.Hardest}%.");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        int unitTicks = unit == SwingUnit.Eighth ? SwingMarks.EighthTicks : SwingMarks.SixteenthTicks;
        int delay = SwingMarks.DelayTicks(unitTicks, amount);
        changes.Clear();
        clearedSigns.Clear();
        var mainNotes = notes.Where(note => note.Beat.GraceType == GraceType.None).ToList();
        var unfit = mainNotes.Where(note => !SwingMarks.FitsBar(note.Beat.Voice.Bar.MasterBar, unitTicks)).ToList();
        bool isStraight = amount == SwingMarks.Straight;
        RefusedForBars = !isStraight && unfit.Count > 0 && unfit.Count == mainNotes.Count;
        if (RefusedForBars)
        {
            return EditResult.Refused(NoFitSentence(unfit));
        }

        var offBeat = notes.Where(note => SwingMarks.IsOffBeat(note, unitTicks)).ToList();
        if (isStraight)
        {
            // Straight takes swing away, so in a bar without pairs every chosen note loses what it carries.
            offBeat.AddRange(unfit);
        }

        FoundNoOffBeatNote = offBeat.Count == 0;
        var signedBars = offBeat.Select(note => note.Beat.Voice.Bar.MasterBar).Where(bar => bar.TripletFeel != TripletFeel.NoTripletFeel).Distinct().ToList();
        signedBars.ForEach(bar => TurnSignIntoDelays(score, bar));
        foreach (var beatNotes in offBeat.GroupBy(note => note.Beat))
        {
            SwingBeat([.. beatNotes], delay);
        }

        if (!changes.Any)
        {
            RestoreSigns();
            return EditResult.Refused("No selected note is an off-beat note that swings with this amount.");
        }

        var changedBars = changes.Bars.Concat(clearedSigns.Select(sign => (int)sign.Bar.Index)).Distinct().Order().ToList();
        int leftBars = isStraight ? 0 : unfit.Select(note => note.Beat.Voice.Bar.MasterBar).Distinct().Count();
        string left = leftBars == 0 ? "" : $"{Counts.Of(leftBars, "bar", "was left as it is: this swing does not fit its beats", "were left as they are: this swing does not fit their beats")}.";
        return EditResult.Done(changedBars) with { Message = left };
    }

    private string NoFitSentence(List<Note> unfit)
    {
        var bar = unfit.Select(note => note.Beat.Voice.Bar.MasterBar).MinBy(masterBar => masterBar.Index)!;
        if (unit == SwingUnit.Eighth && (int)bar.TimeSignatureDenominator == 8)
        {
            return "In 6/8, 9/8 and 12/8 a beat has three eighths, so 1/8 swing does not fit. Choose 1/16.";
        }

        return $"Bar {bar.Index + 1} is in {bar.TimeSignatureNumerator}/{bar.TimeSignatureDenominator}: this swing does not fit its beats.";
    }

    public void Undo(Score score)
    {
        changes.Undo();
        RestoreSigns();
    }

    private void RestoreSigns() => clearedSigns.ForEach(sign => sign.Bar.TripletFeel = sign.Feel);

    /// <summary>Gives the notes the sign moves the delay it plays, and takes the sign off the bar.</summary>
    private void TurnSignIntoDelays(Score score, MasterBar masterBar)
    {
        var (unitTicks, delay) = PlayOf(masterBar.TripletFeel);
        clearedSigns.Add((masterBar, masterBar.TripletFeel));
        masterBar.TripletFeel = TripletFeel.NoTripletFeel;
        var voices = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars[(int)masterBar.Index].Voices);
        foreach (var note in voices.SelectMany(voice => MovedBySign(voice, unitTicks)).SelectMany(beat => beat.Notes))
        {
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            changes.Write(note, now with { OffsetTicks = now.OffsetTicks + delay, SwingTicks = now.SwingTicks + delay });
        }
    }

    /// <summary>The unit of a sign and how much later (less than 0: earlier) it plays the second note of each pair.</summary>
    internal static (int UnitTicks, int Delay) PlayOf(TripletFeel feel) => feel switch
    {
        TripletFeel.Triplet8th => (SwingMarks.EighthTicks, TripletEighthDelay),
        TripletFeel.Dotted8th => (SwingMarks.EighthTicks, DottedEighthDelay),
        TripletFeel.Scottish8th => (SwingMarks.EighthTicks, -DottedEighthDelay),
        TripletFeel.Triplet16th => (SwingMarks.SixteenthTicks, TripletEighthDelay / 2),
        TripletFeel.Dotted16th => (SwingMarks.SixteenthTicks, DottedEighthDelay / 2),
        _ => (SwingMarks.SixteenthTicks, -DottedEighthDelay / 2),
    };

    /// <summary>The beats alphaTab moves for a sign: the second of two beats exactly as long as the unit, the first of them on the pair grid.</summary>
    internal static IEnumerable<Beat> MovedBySign(Voice voice, int unitTicks) => voice.Beats.Zip(voice.Beats.Skip(1))
        .Where(pair => pair.First.PlaybackDuration == unitTicks && pair.Second.PlaybackDuration == unitTicks
            && pair.First.PlaybackStart % (unitTicks * 2) == 0 && pair.Second.PlaybackStart == pair.First.PlaybackStart + unitTicks)
        .Select(pair => pair.Second);

    /// <summary>Swings the notes of one beat. Its grace notes move by as much as the first of them, so they keep their distance.</summary>
    private void SwingBeat(List<Note> notes, int delay)
    {
        int before = OffsetOf(notes[0]);
        foreach (var note in notes)
        {
            changes.Write(note, SwingMarks.WithSwing(NotePerformances.Get(note) ?? new NotePerformance(), delay));
        }

        int moved = OffsetOf(notes[0]) - before;
        foreach (var grace in GraceNotesBefore.Of(notes))
        {
            var now = NotePerformances.Get(grace) ?? new NotePerformance();
            changes.Write(grace, now with { OffsetTicks = now.OffsetTicks + moved, SwingTicks = delay });
        }
    }

    private static int OffsetOf(Note note) => NotePerformances.Get(note)?.OffsetTicks ?? 0;
}
