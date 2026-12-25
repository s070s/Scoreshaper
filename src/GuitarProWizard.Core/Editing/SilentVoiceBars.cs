using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Brings every bar of the voices that are laid out again to the length the bar has: a silent or missing bar gets rests, a short one gets rests at its
/// end and a long one loses plain rests there. So every track starts every bar together after the layout. Afterwards the bars that lie wholly in time
/// that was silent before are unused again.
/// </summary>
internal sealed class SilentVoiceBars
{
    /// <summary>Lengths that differ by less than this are the same: the exact places of tuplet notes can add up to a hair off.</summary>
    private const double SameLengthTicks = 1;

    private readonly BarRebuild filled = new();
    private readonly BarRebuild emptied = new();
    private readonly List<(Staff Staff, int Voice)> voices;

    /// <summary>For each voice the stretches in which it had nothing, in ticks from the start of the run, first to last.</summary>
    private readonly Dictionary<(Staff Staff, int Voice), List<(double Start, double End)>> silences = [];

    /// <summary>The second to fourth voices that were silent or missing in a bar of the run: they keep only rests somebody wrote.</summary>
    private readonly HashSet<(Staff Staff, int Voice)> partlySilent = [];

    /// <summary>The beats those voices had before the run was filled.</summary>
    private readonly HashSet<Beat> written = [];

    private readonly List<Bar> emptiedBars = [];
    private IdSource ids = null!;
    private double? nextVoiceId;

    private SilentVoiceBars(List<(Staff Staff, int Voice)> voices) => this.voices = voices;

    /// <summary>The bars that got rests or lost some.</summary>
    public List<Bar> FilledBars { get; } = [];

    /// <summary>The voices of every staff that have notes in at least one bar of the run.</summary>
    public static SilentVoiceBars WithMusic(Score score, List<MasterBar> run)
    {
        var found = new List<(Staff Staff, int Voice)>();
        foreach (var staff in BarLayout.StavesOf(score))
        {
            var bars = run.Select(masterBar => staff.Bars[(int)masterBar.Index]).ToList();
            for (int index = 0; index < AddVoiceCommand.MostVoices; index++)
            {
                if (bars.Any(bar => bar.Voices.ElementAtOrDefault(index) is { IsEmpty: false } voice && voice.Beats.Any(beat => beat.Notes.Count > 0)))
                {
                    found.Add((staff, index));
                }
            }
        }

        return new SilentVoiceBars(found);
    }

    /// <summary>The voices of the chosen places.</summary>
    public static SilentVoiceBars Of(Score score, IEnumerable<SelectedItem> items) => new(items
        .Select(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)).Distinct()
        .Select(place => (score.Tracks[place.Track].Staves[place.Staff], place.Voice)).ToList());

    /// <summary>
    /// Makes every bar of the run as long as <paramref name="barTicks"/> says (the length it had before a new time signature). "" when done, else
    /// the refusal sentence; <see cref="UndoFilling"/> takes back what was done until then.
    /// </summary>
    public string Fill(List<MasterBar> run, IReadOnlyList<int> barTicks)
    {
        string problem = "";
        foreach (var (staff, voiceIndex) in voices)
        {
            ids = new IdSource(staff.Track.Score);
            var quiet = silences[(staff, voiceIndex)] = [];
            double start = 0;
            bool isSilentBar = false;
            for (int number = 0; number < run.Count && problem.Length == 0; number++)
            {
                var bar = staff.Bars[(int)run[number].Index];
                AddMissingVoices(bar, voiceIndex);
                var voice = bar.Voices[voiceIndex];
                isSilentBar = voice.IsEmpty;
                Remember((staff, voiceIndex), voice);
                double had = isSilentBar ? 0 : BarRules.WrittenLength(voice);
                problem = isSilentBar ? FillSilent(voice, barTicks[number]) : EvenOut(voice, barTicks[number]);
                KeepRestLength(voice, barTicks[number]);
                if (had < barTicks[number])
                {
                    quiet.Add((start + had, start + barTicks[number]));
                }

                start += barTicks[number];
            }

            // A second to fourth voice has nothing behind the run either, and neither has a first voice whose last bar is silent.
            if (voiceIndex > 0 || isSilentBar)
            {
                quiet.Add((start, double.MaxValue));
            }
        }

        // A new beat has no length in ticks until its bar is finished, and the layout counts with it.
        BarRules.Finish(FilledBars.Distinct().ToList());
        return problem;
    }

    /// <summary>Puts rests at the end of every short bar of these voices; silent and long bars stay as they are.</summary>
    public void FillShortBars(List<MasterBar> bars)
    {
        foreach (var (staff, voiceIndex) in voices)
        {
            ids = new IdSource(staff.Track.Score);
            var shortVoices = bars.Select(masterBar => staff.Bars[(int)masterBar.Index].Voices.ElementAtOrDefault(voiceIndex))
                .Where(voice => voice is { IsEmpty: false } && BarRules.LengthOf(voice.Bar.MasterBar) - BarRules.WrittenLength(voice) >= SameLengthTicks);
            foreach (var voice in shortVoices.ToList())
            {
                EvenOut(voice!, (int)BarRules.LengthOf(voice!.Bar.MasterBar));
            }
        }

        BarRules.Finish(FilledBars.Distinct().ToList());
    }

    /// <summary>
    /// Makes rest bars unused again: in a second to fourth voice that was silent somewhere those that hold no written rest, else those that lie wholly
    /// in silent time.
    /// </summary>
    public void EmptyRestBars(int firstBar, int barCount)
    {
        foreach (var (staff, voiceIndex) in voices)
        {
            ids = new IdSource(staff.Track.Score);
            double start = 0;
            foreach (var bar in staff.Bars.Skip(firstBar).Take(barCount))
            {
                double end = start + BarRules.LengthOf(bar.MasterBar);
                var voice = bar.Voices.ElementAtOrDefault(voiceIndex);
                bool isUnwritten = partlySilent.Contains((staff, voiceIndex))
                    ? !voice?.Beats.Any(written.Contains) ?? false
                    : IsSilent(silences[(staff, voiceIndex)], start, end);
                if (voice is { IsEmpty: false } && voice.Beats.All(beat => beat.Notes.Count == 0) && isUnwritten)
                {
                    Empty(voice);
                }

                start = end;
            }
        }

        BarRules.Finish(emptiedBars);
    }

    /// <summary>
    /// Call this when the voices are in their last state. A bar keeps the mark that it had two voices until the whole bar is finished, and the file saves it.
    /// </summary>
    public void RecountVoices()
    {
        var settings = ScoreReader.CreateAlphaTabSettings();
        // The undo takes the added bars out again.
        var bars = FilledBars.Concat(emptiedBars).Distinct().Where(bar => bar.Staff.Bars.Contains(bar)).ToList();
        BarRules.FinishWholeBars(bars, settings);
    }

    /// <summary>Takes <see cref="EmptyRestBars"/> back.</summary>
    public void UndoEmptying() => emptied.Undo();

    /// <summary>Takes <see cref="Fill"/> and <see cref="FillShortBars"/> back.</summary>
    public void UndoFilling() => filled.Undo();

    private void Remember((Staff Staff, int Voice) place, Voice voice)
    {
        if (place.Voice == 0)
        {
            return;
        }

        if (voice.IsEmpty)
        {
            partlySilent.Add(place);
        }
        else
        {
            written.UnionWith(voice.Beats);
        }
    }

    /// <summary>A whole rest alone in its bar always lasts as long as the bar, so it is written as two or more rests that keep its time.</summary>
    private void KeepRestLength(Voice voice, int ticks)
    {
        if (voice.IsEmpty || voice.Beats is not [{ Duration: Duration.Whole, Notes.Count: 0 } alone] || ticks == 0)
        {
            return;
        }

        var rests = BarRebuild.EmptySpace(ticks, ids, RestLoudness.At(voice, 0));
        if (rests is [{ Duration: Duration.Whole }])
        {
            rests = [.. BarRebuild.EmptySpace(ticks / 2, ids, RestLoudness.At(voice, 0)), .. BarRebuild.EmptySpace(ticks / 2, ids, RestLoudness.At(voice, 0))];
        }

        rests.ForEach(rest => rest.IsEmpty = false);
        BarRebuild.CarrySounds(alone, rests[0]);
        rests[0].Text = alone.Text;
        filled.SetBeats(voice, rests);
        FilledBars.Add(voice.Bar);
    }

    private static bool IsSilent(List<(double Start, double End)> quiet, double from, double to)
    {
        double covered = from;
        foreach (var (start, end) in quiet)
        {
            if (start <= covered + SameLengthTicks && end > covered)
            {
                covered = end;
            }
        }

        return covered >= to - SameLengthTicks;
    }

    private void Empty(Voice voice)
    {
        var standIn = new Beat { IsEmpty = true, Duration = Duration.Quarter, Id = ids.TakeBeatId(), Dynamics = DynamicValue.F };
        foreach (var rest in voice.Beats)
        {
            BarRebuild.CarrySounds(rest, standIn);
        }

        standIn.Text = voice.Beats[0].Text;
        emptied.SetBeats(voice, [standIn]);
        emptiedBars.Add(voice.Bar);
    }

    private void AddMissingVoices(Bar bar, int voiceIndex)
    {
        while (bar.Voices.Count <= voiceIndex)
        {
            nextVoiceId ??= ScoreFacts.AllBars(bar.Staff.Track.Score).SelectMany(each => each.Voices).Max(each => each.Id) + 1;
            var voice = new Voice { Id = nextVoiceId.Value };
            nextVoiceId++;
            bar.AddVoice(voice);
            ScoreFacts.AddEmptyBeat(voice);
            voice.Beats[0].Id = ids.TakeBeatId();
            filled.Remember(() => bar.Voices.Remove(voice));
        }
    }

    private string FillSilent(Voice voice, int ticks)
    {
        // A pickup in which nothing has a length has no time to fill.
        if (ticks == 0)
        {
            return "";
        }

        var rests = BarRebuild.EmptySpace(ticks, ids, RestLoudness.At(voice, 0));
        rests.ForEach(rest => rest.IsEmpty = false);
        if (voice.Beats.Count > 0)
        {
            BarRebuild.CarrySounds(voice.Beats[0], rests[0]);
            rests[0].Text = voice.Beats[0].Text;
        }

        filled.SetBeats(voice, rests);
        FilledBars.Add(voice.Bar);
        return "";
    }

    private string EvenOut(Voice voice, int ticks)
    {
        double length = BarRules.WrittenLength(voice);
        if (Math.Abs(length - ticks) < SameLengthTicks)
        {
            return "";
        }

        filled.KeepForUndo(voice);
        FilledBars.Add(voice.Bar);
        if (length > ticks)
        {
            length = TimeSignatureCommand.TrimRestsPastEnd(voice, ticks, length, ids);
        }

        if (length - ticks >= SameLengthTicks)
        {
            string track = ArrangeIntoBarsCommand.NameOf(voice.Bar.Staff.Track);
            return $"Bar {voice.Bar.Index + 1} of {track} holds more than its time signature allows, so nothing was changed: shorten it first.";
        }

        foreach (var piece in BeatChunker.RestPieces(Math.Max((int)Math.Round(ticks - length), 0)))
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
        }

        return "";
    }
}
