using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Makes the first bar a pickup bar of the given length in sixteenths (shorter than the time signature), for every track, or (0) takes the pickup away and completes the bar
/// with rests. Notes of the bar that reach past the new end are cut off (the Pickup bar window asks first, naming them); the rest of the bar is filled with rests. Only the
/// first bar can be a pickup: a Guitar Pro file keeps the flag of that bar only. One undo step.
/// </summary>
public sealed class PickupBarCommand(int sixteenths) : IEditCommand, ICarriesMarks
{
    /// <summary>The length of one sixteenth note in ticks.</summary>
    public const int TicksPerSixteenth = BeatChunker.TicksPerWhole / 16;

    private const double TickTolerance = 0.5;
    private const string TieProblem = "A tied note leaves the first bar after the pickup's end: take the tie off first.";

    private bool wasPickup;
    private List<(Voice Voice, List<Beat> Beats)> oldVoices = [];
    private BeatSnapshot? beatsBefore;
    private NoteMarks? marks;
    private BarMarks? barMarks;
    private HeldRunMarks? restMarks;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => sixteenths == 0 ? "Remove pickup bar" : "Set pickup bar";

    /// <summary>How long the first bar is now, in sixteenths: 0 when it is no pickup bar (a pickup that is no whole number of sixteenths is rounded).</summary>
    public static int CurrentSixteenths(Score score) =>
        score.MasterBars.Count > 0 && score.MasterBars[0].IsAnacrusis ? (int)Math.Round(score.MasterBars[0].CalculateDuration() / TicksPerSixteenth) : 0;

    /// <summary>The notes the first bar would lose with a pickup of this length, by track name (a track with none is not listed).</summary>
    public static List<(string Track, int Notes)> Lost(Score score, int sixteenths)
    {
        if (score.MasterBars.Count == 0 || sixteenths <= 0)
        {
            return [];
        }

        int newTicks = sixteenths * TicksPerSixteenth;
        if (TakesFromFront(score, newTicks))
        {
            return [];
        }

        var lost = new List<(string, int)>();
        foreach (var track in score.Tracks)
        {
            var voices = track.Staves.SelectMany(staff => staff.Bars[0].Voices).Where(voice => !voice.IsEmpty);
            int notes = voices.SelectMany(voice => voice.Beats.Skip(KeptBeats(voice, newTicks))).Sum(beat => beat.Notes.Count);
            if (notes > 0)
            {
                lost.Add((track.Name, notes));
            }
        }

        return lost;
    }

    public EditResult Apply(Score score)
    {
        if (score.MasterBars.Count == 0)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        var first = score.MasterBars[0];
        int fullTicks = (int)(first.TimeSignatureNumerator * BeatChunker.TicksPerWhole / first.TimeSignatureDenominator);
        int newTicks = sixteenths == 0 ? fullTicks : sixteenths * TicksPerSixteenth;
        if (sixteenths < 0 || (sixteenths > 0 && newTicks >= fullTicks))
        {
            return EditResult.Refused($"A pickup bar is shorter than the bar: type 1 to {(fullTicks - 1) / TicksPerSixteenth} sixteenths, or 0 for none.");
        }

        if (sixteenths == 0 ? !first.IsAnacrusis : CurrentSixteenths(score) == sixteenths)
        {
            return EditResult.Refused(sixteenths == 0 ? "The first bar is not a pickup bar." : $"The first bar is a pickup of {sixteenths} sixteenths already.");
        }

        var voices = UsedVoices(score);
        bool takesFront = TakesFromFront(score, newTicks);
        var cut = takesFront ? [] : voices.SelectMany(voice => voice.Beats.Skip(KeptBeats(voice, newTicks))).SelectMany(beat => beat.Notes).ToList();
        if (cut.Any(note => note.TieDestination is { } destination && destination.Beat.Voice.Bar.Index > 0))
        {
            return EditResult.Refused(TieProblem);
        }

        wasPickup = first.IsAnacrusis;
        oldVoices = voices.Select(voice => (voice, voice.Beats.ToList())).ToList();
        // A later command may change these beats and its undo may swap them for copies, so undo puts back copies of what they held now, not the beats themselves.
        beatsBefore = BeatSnapshot.Take(oldVoices.SelectMany(entry => entry.Beats));
        marks = NoteMarks.Take(BarLayout.Neighbourhood(score, 0, 1), keepsLinks: true);
        var held = HeldNotes.At(BarLayout.Neighbourhood(score, 0, 1).Where(bar => bar.Index == 1));
        barMarks = BarMarks.Take(score);
        restMarks = HeldRunMarks.Take(BarLayout.StavesOf(score), 0, 1);
        // Read before the bar changes: a tempo and a pedal mark have their place as a share of this length.
        double oldTicks = first.CalculateDuration();
        first.IsAnacrusis = sixteenths > 0;
        // A kept note must not go on sounding into a note that is cut.
        cut.ForEach(TieRelease.Release);
        var ids = new IdSource(score);
        double removedInFront = takesFront ? oldTicks - newTicks : 0;
        foreach (var voice in voices)
        {
            CutBefore(voice, removedInFront, oldTicks, ids);
            CutAfter(voice, newTicks);
            TimeSignatureCommand.FitVoice(voice, newTicks, ids);
        }

        BarMarks.Move(score, oldTicks, newTicks, removedInFront);
        BarLayout.Settle(score, 0, 1);
        var saidOfMarks = restMarks.PlaceInPickup(newTicks, removedInFront);
        string struck = HeldNotes.StruckSentence(held.Count(note => !note.IsTieDestination));
        return EditResult.Done([0]) with { Message = string.Join(" ", saidOfMarks.Prepend(struck).Where(sentence => sentence.Length > 0)) };
    }

    public void Undo(Score score)
    {
        restMarks?.Undo();
        score.MasterBars[0].IsAnacrusis = wasPickup;
        foreach (var (voice, beats) in oldVoices)
        {
            voice.Beats.Clear();
            foreach (var beat in beats)
            {
                voice.Beats.Add(beat);
            }

            RhythmCommand.Renumber(voice, 0);
        }

        beatsBefore?.Restore();
        barMarks?.Restore(score);
        BarLayout.Settle(score, 0, 1);
        marks?.RestoreAfterFinishing();
    }

    private static List<Voice> UsedVoices(Score score) =>
        [.. BarLayout.StavesOf(score).SelectMany(staff => staff.Bars[0].Voices).Where(voice => !voice.IsEmpty)];

    /// <summary>
    /// True when a cut at the end would lose a note and every used voice begins with rests for the time that has to go: the bar is a lead-in typed at the
    /// end of the bar, so that time comes off the front.
    /// </summary>
    private static bool TakesFromFront(Score score, int newTicks)
    {
        var voices = UsedVoices(score);
        double oldTicks = score.MasterBars[0].CalculateDuration();
        bool losesNotes = voices.Any(voice => voice.Beats.Skip(KeptBeats(voice, newTicks)).Any(beat => beat.Notes.Count > 0));
        return newTicks < oldTicks && losesNotes && voices.All(voice => BeginsWithRests(voice, oldTicks - newTicks, oldTicks));
    }

    private static bool BeginsWithRests(Voice voice, double gone, double barTicks)
    {
        double start = 0;
        foreach (var beat in voice.Beats)
        {
            if (beat.Notes.Count > 0 || beat.HasTuplet)
            {
                return false;
            }

            double end = start + LengthInBar(beat, barTicks);
            if (end >= gone - TickTolerance)
            {
                return end <= gone + TickTolerance || SplitBarCommand.IsExactInRests((int)Math.Round(end - gone));
            }

            start = end;
        }

        return false;
    }

    /// <summary>A whole-bar rest is as long as its bar, whatever is written.</summary>
    private static double LengthInBar(Beat beat, double barTicks) => FullBarRest.IsNeeded(beat) ? barTicks : BarRules.WrittenLength(beat);

    /// <summary>Takes <paramref name="gone"/> ticks of rests off the start of the voice; a rest that is only partly in the way becomes shorter.</summary>
    private static void CutBefore(Voice voice, double gone, double barTicks, IdSource ids)
    {
        double start = 0;
        while (start < gone - TickTolerance)
        {
            var rest = voice.Beats[0];
            double end = start + LengthInBar(rest, barTicks);
            voice.Beats.RemoveAt(0);
            if (end > gone + TickTolerance)
            {
                var pieces = SplitBarCommand.Pieces(rest, (int)Math.Round(end - gone), ids);
                pieces.ForEach(piece => piece.Voice = voice);
                for (int index = 0; index < pieces.Count; index++)
                {
                    voice.Beats.Insert(index, pieces[index]);
                }
            }

            start = end;
        }

        RhythmCommand.Renumber(voice, 0);
    }

    /// <summary>How many beats from the start of the voice end inside the new length (a beat that reaches over the end is not kept).</summary>
    private static int KeptBeats(Voice voice, int newTicks)
    {
        double end = 0;
        int kept = 0;
        foreach (var beat in voice.Beats)
        {
            end += BarRules.WrittenLength(beat);
            if (end - newTicks > TickTolerance)
            {
                break;
            }

            kept++;
        }

        // A grace note belongs to the note behind it: it goes when that note is cut.
        while (kept > 0 && kept < voice.Beats.Count && voice.Beats[kept - 1].GraceType != GraceType.None)
        {
            kept--;
        }

        return kept;
    }

    private static void CutAfter(Voice voice, int newTicks)
    {
        int kept = KeptBeats(voice, newTicks);
        while (voice.Beats.Count > kept)
        {
            voice.Beats.RemoveAt(voice.Beats.Count - 1);
        }
    }

    /// <summary>The tempo, pedal and fermata marks of the first bar (and the tempo marks of bar 2), moved to their times in the new length, and as they were.</summary>
    private sealed class BarMarks
    {
        private List<(MasterBar Bar, List<Automation> Marks)> tempos = [];
        private List<(Automation Mark, double Ratio)> tempoPlaces = [];
        private List<(SustainPedalMarker Mark, double Ratio)> pedalPlaces = [];
        private List<(double Offset, Fermata Mark)> fermatas = [];

        public static BarMarks Take(Score score)
        {
            var bars = score.MasterBars.Take(2).ToList();
            var first = bars[0];
            return new BarMarks
            {
                tempos = [.. bars.Select(bar => (bar, bar.TempoAutomations.ToList()))],
                tempoPlaces = [.. bars.SelectMany(bar => bar.TempoAutomations).Select(mark => (mark, mark.RatioPosition))],
                pedalPlaces = [.. FirstBarPedals(score).Select(mark => (mark, mark.RatioPosition))],
                fermatas = [.. FermataOffsets(first).Select(offset => (offset, first.Fermata!.Get(offset)!))],
            };
        }

        /// <param name="removedInFront">By how many ticks the music of the first bar moved earlier.</param>
        public static void Move(Score score, double oldTicks, int newTicks, double removedInFront)
        {
            MoveTempos(score, oldTicks, newTicks, removedInFront);
            // A pedal mark past the end goes to the end of the pickup.
            foreach (var pedal in FirstBarPedals(score))
            {
                pedal.RatioPosition = Math.Clamp(((pedal.RatioPosition * oldTicks) - removedInFront) / newTicks, 0, 1);
            }

            var first = score.MasterBars[0];
            if (removedInFront > 0)
            {
                MoveFermatas(first, removedInFront);
                return;
            }

            foreach (double offset in FermataOffsets(first).Where(offset => offset >= newTicks - TickTolerance))
            {
                first.Fermata!.Delete(offset);
            }
        }

        private static void MoveFermatas(MasterBar first, double removedInFront)
        {
            var moved = FermataOffsets(first).Order().Select(offset => (Offset: offset, Mark: first.Fermata!.Get(offset)!)).ToList();
            moved.ForEach(fermata => first.Fermata!.Delete(fermata.Offset));
            moved.ForEach(fermata => first.AddFermata(Math.Max(0, fermata.Offset - removedInFront), fermata.Mark));
        }

        public void Restore(Score score)
        {
            tempoPlaces.ForEach(place => place.Mark.RatioPosition = place.Ratio);
            foreach (var (bar, marks) in tempos)
            {
                bar.TempoAutomations.Clear();
                marks.ForEach(bar.TempoAutomations.Add);
            }

            pedalPlaces.ForEach(place => place.Mark.RatioPosition = place.Ratio);
            var first = score.MasterBars[0];
            // All again in the old order, which a saved file keeps.
            FermataOffsets(first).ForEach(offset => first.Fermata!.Delete(offset));
            fermatas.ForEach(fermata => first.AddFermata(fermata.Offset, fermata.Mark));
        }

        private static List<SustainPedalMarker> FirstBarPedals(Score score) => [.. BarLayout.StavesOf(score).SelectMany(staff => staff.Bars[0].SustainPedals)];

        private static List<double> FermataOffsets(MasterBar bar) => bar.Fermata?.Keys().ToList() ?? [];

        /// <summary>A tempo past the new end goes to the start of bar 2, the latest one first, unless bar 2 has a tempo there: the song goes on at the right speed.</summary>
        private static void MoveTempos(Score score, double oldTicks, int newTicks, double removedInFront)
        {
            var first = score.MasterBars[0];
            var second = score.MasterBars.Count > 1 ? score.MasterBars[1] : null;
            foreach (var tempo in first.TempoAutomations.OrderByDescending(mark => mark.RatioPosition).ToList())
            {
                double tick = Math.Max(0, (tempo.RatioPosition * oldTicks) - removedInFront);
                if (tick < newTicks - TickTolerance)
                {
                    tempo.RatioPosition = tick / newTicks;
                    continue;
                }

                first.TempoAutomations.Remove(tempo);
                if (second is not null && !second.TempoAutomations.Any(mark => mark.RatioPosition <= 0))
                {
                    tempo.RatioPosition = 0;
                    second.TempoAutomations.Insert(0, tempo);
                }
            }
        }
    }
}

/// <summary>The settings, the question and the run of the Pickup bar window (Bar menu): the length of the first bar in sixteenths, 0 for none.</summary>
public static class PickupTool
{
    internal const string PickupKey = "pickup";

    private const int MostSixteenths = 511;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(PickupKey, "Pickup in 1/16", 0, 0, MostSixteenths)
            .Explained("How long the first bar is, in sixteenth notes, shorter than the time signature (4 is one beat of 4/4). 0 makes it a full bar again."),
    ];

    /// <summary>The window opens with the pickup the song has now (0 for none), never with what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [PickupKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        [(PickupKey, PickupBarCommand.CurrentSixteenths(screen.Score).ToString(CultureInfo.InvariantCulture))];

    /// <summary>The question before notes are cut off: it names the tracks and how many notes each loses; none when only rests go.</summary>
    public static (string Question, string Button)? Question(EditorScreen screen, ToolValues values)
    {
        var lost = PickupBarCommand.Lost(screen.Score, values.Int(PickupKey));
        if (lost.Count == 0)
        {
            return null;
        }

        string list = string.Join("\n", lost.Select(entry => $"{entry.Track}: {entry.Notes} {(entry.Notes == 1 ? "note" : "notes")}"));
        return ($"These notes of the first bar come after the end of the pickup or reach over it, and are cut off:\n\n{list}\n\nUndo brings them back.", "Cut them off");
    }

    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new PickupBarCommand(values.Int(PickupKey)));
}
