using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Makes the first bar a pickup bar of the given length in sixteenths (shorter than the time signature), for every track, or (0) takes the pickup away and completes the bar
/// with rests in front of its notes, so they stay as far from bar 2 as they were. Notes of the bar that reach past the new end of a shorter bar are cut off (the Pickup bar
/// window asks first, naming them) and the rest of it is filled with rests; a cut inside a tuplet is refused. Only the first bar can be a pickup: a Guitar Pro file keeps
/// the flag of that bar only. One undo step.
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
        // A pickup that is refused cuts nothing off, so the window has nothing to ask about.
        if (TakesFromFront(score, newTicks) || CutTuplet(score, newTicks) is not null)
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

    /// <summary>"" when this pickup can be set, else the sentence that says why not: the window looks before it asks about notes to cut off.</summary>
    public string Problem(Score score)
    {
        if (score.MasterBars.Count == 0)
        {
            return BarLayout.NoSuchBar(score);
        }

        var first = score.MasterBars[0];
        int fullTicks = FullTicks(first);
        int newTicks = sixteenths == 0 ? fullTicks : sixteenths * TicksPerSixteenth;
        if (sixteenths < 0 || (sixteenths > 0 && newTicks >= fullTicks))
        {
            return $"A pickup bar is shorter than the bar: type 1 to {(fullTicks - 1) / TicksPerSixteenth} sixteenths, or 0 for none.";
        }

        if (sixteenths == 0 ? !first.IsAnacrusis : CurrentSixteenths(score) == sixteenths)
        {
            return sixteenths == 0 ? "The first bar is not a pickup bar." : $"The first bar is a pickup of {sixteenths} sixteenths already.";
        }

        string tupletProblem = sixteenths > 0 ? TupletProblem(score, fullTicks) : "";
        if (tupletProblem.Length > 0 || TakesFromFront(score, newTicks))
        {
            return tupletProblem;
        }

        // Only the notes of the first bar can be tied into bar 2; the stand-in voices of an empty bar hold none.
        var cut = UsedVoices(score).SelectMany(voice => voice.Beats.Skip(KeptBeats(voice, newTicks))).SelectMany(beat => beat.Notes);
        bool cutsTie = cut.Any(note => note.TieDestination is { } destination && destination.Beat.Voice.Bar.Index > 0);
        return cutsTie ? TieProblem : "";
    }

    private static int FullTicks(MasterBar bar) => (int)(bar.TimeSignatureNumerator * BeatChunker.TicksPerWhole / bar.TimeSignatureDenominator);

    public EditResult Apply(Score score)
    {
        string problem = Problem(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var first = score.MasterBars[0];
        int newTicks = sixteenths == 0 ? FullTicks(first) : sixteenths * TicksPerSixteenth;
        var voices = UsedVoices(score);
        // No track gives the bar a length: the stand-in of every staff is made into rests of the new length.
        if (voices.Count == 0 && sixteenths > 0)
        {
            voices = StandInVoices(score);
        }

        bool takesFront = TakesFromFront(score, newTicks);
        var cut = takesFront ? [] : voices.SelectMany(voice => voice.Beats.Skip(KeptBeats(voice, newTicks))).SelectMany(beat => beat.Notes).ToList();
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
        // A pickup is the end of its bar, so what a longer one gains goes in front of the notes.
        int addedInFront = Math.Max(0, (int)Math.Round(newTicks - oldTicks));
        foreach (var voice in voices)
        {
            CutBefore(voice, removedInFront, oldTicks, ids);
            CutAfter(voice, newTicks);
            bool movesLater = addedInFront > 0 && !voice.Beats.All(LengthenIntoGapsCommand.HasNothingToPlay);
            // The new rests go in last: they have no length before the bar is finished, so the filling step would add their time again.
            TimeSignatureCommand.FitVoice(voice, movesLater ? newTicks - addedInFront : newTicks, ids);
            if (movesLater)
            {
                PutRestsInFront(voice, addedInFront, ids);
            }
        }

        BarMarks.Move(score, oldTicks, newTicks, removedInFront - addedInFront);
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

    private static List<Voice> StandInVoices(Score score) => [.. BarLayout.StavesOf(score).Select(staff => staff.Bars[0].Voices[0])];

    /// <summary>"" when the new end cuts no tuplet, else the sentence that says so and names the next longer pickup that cuts none.</summary>
    private string TupletProblem(Score score, int fullTicks)
    {
        if (CutTuplet(score, sixteenths * TicksPerSixteenth) is not { } beat)
        {
            return "";
        }

        string unit = sixteenths == 1 ? "sixteenth" : "sixteenths";
        string kind = beat.TupletNumerator == 3 && beat.TupletDenominator == 2 ? "triplet" : "tuplet";
        string problem = $"A pickup of {sixteenths} {unit} ends inside a {kind} of track {beat.Voice.Bar.Staff.Track.Name}";
        for (int longer = sixteenths + 1; longer * TicksPerSixteenth < fullTicks; longer++)
        {
            if (CutTuplet(score, longer * TicksPerSixteenth) is null)
            {
                return $"{problem}: choose {longer}.";
            }
        }

        return $"{problem}.";
    }

    /// <summary>The first tuplet beat that a cut at the end would go through, in a voice that has notes (a voice of rests is written new); null when there is none.</summary>
    private static Beat? CutTuplet(Score score, int newTicks) =>
        TakesFromFront(score, newTicks)
            ? null
            : UsedVoices(score).Where(voice => voice.Beats.Any(beat => beat.Notes.Count > 0)).SelectMany(voice => voice.Beats)
                .FirstOrDefault(beat => beat.HasTuplet && LiesInside(beat, newTicks));

    private static bool LiesInside(Beat beat, int tick)
    {
        var (start, end) = TupletTime.WrittenSpan(beat);
        return tick - start > 1 && end - tick > 1;
    }

    /// <summary>
    /// Puts rests of <paramref name="ticks"/> before the first beat. The volume, pan and sound changes of the old first beat go to the first rest, so that
    /// they still count from the start of the song.
    /// </summary>
    private static void PutRestsInFront(Voice voice, int ticks, IdSource ids)
    {
        var first = voice.Beats[0];
        var pieces = BeatChunker.RestPieces(ticks);
        for (int index = 0; index < pieces.Count; index++)
        {
            RhythmCommand.InsertRest(voice, index, pieces[index].Duration, pieces[index].Dots, ids);
        }

        if (pieces.Count == 0)
        {
            return;
        }

        var rest = voice.Beats[0];
        foreach (var mark in first.Automations.ToList())
        {
            // The name of a sound stands above the beat that changes to it.
            if (SoundChangeSpot.IsNamed(first, mark))
            {
                rest.Text = first.Text;
                first.Text = null;
            }

            first.Automations.Remove(mark);
            rest.Automations.Add(mark);
        }
    }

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
                foreach (var piece in pieces)
                {
                    piece.Voice = voice;
                    // The voice is measured before the bar is finished, and a new beat has no length until then.
                    piece.UpdateDurations();
                }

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
        private List<(Automation Mark, double Ratio)> syncPlaces = [];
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
                syncPlaces = [.. SyncPointRule.FullListOf(first).Select(mark => (mark, mark.RatioPosition))],
                fermatas = [.. FermataOffsets(first).Select(offset => (offset, first.Fermata!.Get(offset)!))],
            };
        }

        /// <param name="removedInFront">By how many ticks the music of the first bar moved earlier; less than 0 when it moved later.</param>
        public static void Move(Score score, double oldTicks, int newTicks, double removedInFront)
        {
            MoveTempos(score, oldTicks, newTicks, removedInFront);
            // A pedal mark past the end goes to the end of the pickup.
            foreach (var pedal in FirstBarPedals(score))
            {
                pedal.RatioPosition = Math.Clamp(((pedal.RatioPosition * oldTicks) - removedInFront) / newTicks, 0, 1);
            }

            var first = score.MasterBars[0];
            MoveSyncPoints(first, oldTicks, newTicks, removedInFront);
            if (removedInFront != 0)
            {
                MoveFermatas(first, removedInFront);
                return;
            }

            foreach (double offset in FermataOffsets(first).Where(offset => offset >= newTicks - TickTolerance))
            {
                first.Fermata!.Delete(offset);
            }
        }

        /// <summary>A mark that ties the recording to a place that is cut off goes; the others keep the time of their note.</summary>
        private static void MoveSyncPoints(MasterBar first, double oldTicks, int newTicks, double removedInFront)
        {
            var marks = SyncPointRule.FullListOf(first).ToList();
            if (marks.Count == 0)
            {
                return;
            }

            double NewTick(Automation mark) => (mark.RatioPosition * oldTicks) - removedInFront;
            var kept = marks.Where(mark => NewTick(mark) > -TickTolerance && NewTick(mark) < newTicks - TickTolerance).ToList();
            kept.ForEach(mark => mark.RatioPosition = Math.Max(0, NewTick(mark)) / newTicks);
            SyncPointRule.SetFullList(first, kept);
            if (kept.Count == 0)
            {
                // The rule leaves the bars alone when no list holds a mark, so this bar is emptied here.
                first.SyncPoints = null;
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
            if (syncPlaces.Count > 0)
            {
                syncPlaces.ForEach(place => place.Mark.RatioPosition = place.Ratio);
                SyncPointRule.SetFullList(first, syncPlaces.Select(place => place.Mark));
            }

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
                // The tempo at the very start is the song's from its first tick: it stays there when the music moves later.
                if (removedInFront < 0 && tempo.RatioPosition <= 0)
                {
                    continue;
                }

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
    public static (string Question, string Button, bool Removes)? Question(EditorScreen screen, ToolValues values)
    {
        var lost = PickupBarCommand.Lost(screen.Score, values.Int(PickupKey));
        if (lost.Count == 0)
        {
            return null;
        }

        string list = string.Join("\n", lost.Select(entry => $"{entry.Track}: {entry.Notes} {(entry.Notes == 1 ? "note" : "notes")}"));
        return ($"These notes of the first bar come after the end of the pickup or reach over it, and are cut off:\n\n{list}\n\nUndo brings them back.", "Cut them off", true);
    }

    /// <summary>The refusal the run would end in, "" when it goes through.</summary>
    public static string Check(EditorScreen screen, ToolValues values) => new PickupBarCommand(values.Int(PickupKey)).Problem(screen.Score);

    /// <summary>The window's sentence for a first bar that is short by its time signature and has no pickup mark; "" for every other song.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var score = screen.Score;
        if (score.MasterBars.Count == 0 || score.MasterBars[0].IsAnacrusis || !BarInfoReader.IsShortFirstBar(score, score.MasterBars[0]))
        {
            return "";
        }

        var first = score.MasterBars[0];
        return $"The first bar is a short bar of {first.TimeSignatureNumerator}/{first.TimeSignatureDenominator}. How to move the bar lines stands in the guide under Audio input.";
    }

    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new PickupBarCommand(values.Int(PickupKey)));
}
