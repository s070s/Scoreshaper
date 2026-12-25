using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The voices that are silent or missing in some bars of a run. For a new time signature they get rests there, as long as the bar was before, so they can
/// be laid out with the others; afterwards the bars that hold only rests nobody wrote are unused again.
/// </summary>
internal sealed class SilentVoiceBars
{
    private readonly BarRebuild filled = new();
    private readonly BarRebuild emptied = new();
    private readonly List<(Staff Staff, int Voice)> voices;
    private readonly HashSet<Beat> written = [];
    private readonly List<Bar> emptiedBars = [];
    private double? nextVoiceId;

    private SilentVoiceBars(List<(Staff Staff, int Voice)> voices) => this.voices = voices;

    /// <summary>The bars that got rests.</summary>
    public List<Bar> FilledBars { get; } = [];

    /// <summary>Voices 2 to 4 of every staff that have notes in at least one bar of the run and are silent or missing in another.</summary>
    public static SilentVoiceBars OfLaterVoices(Score score, List<MasterBar> run)
    {
        var found = new List<(Staff Staff, int Voice)>();
        foreach (var staff in BarLayout.StavesOf(score))
        {
            var bars = run.Select(masterBar => staff.Bars[(int)masterBar.Index]).ToList();
            for (int index = 1; index < AddVoiceCommand.MostVoices; index++)
            {
                var inBars = bars.Select(bar => bar.Voices.ElementAtOrDefault(index)).ToList();
                bool hasNotes = inBars.Any(voice => voice is { IsEmpty: false } && voice.Beats.Any(beat => beat.Notes.Count > 0));
                if (hasNotes && inBars.Any(voice => voice is null || voice.IsEmpty))
                {
                    found.Add((staff, index));
                }
            }
        }

        return new SilentVoiceBars(found);
    }

    /// <summary>Puts rests into the silent bars; <paramref name="barTicks"/> has the length each bar of the run had before the new time signature.</summary>
    public void Fill(List<MasterBar> run, IReadOnlyList<int> barTicks)
    {
        foreach (var (staff, voiceIndex) in voices)
        {
            var ids = new IdSource(staff.Track.Score);
            for (int number = 0; number < run.Count; number++)
            {
                var bar = staff.Bars[(int)run[number].Index];
                AddMissingVoices(bar, voiceIndex, ids);
                FillVoice(bar.Voices[voiceIndex], barTicks[number], ids);
            }
        }

        // A new beat has no length in ticks until its bar is finished, and the layout counts with it.
        BarRules.Finish(FilledBars);
    }

    /// <summary>Makes the bars of these voices that hold no note and no written rest unused again.</summary>
    public void EmptyRestBars(int firstBar, int barCount)
    {
        foreach (var (staff, voiceIndex) in voices)
        {
            var ids = new IdSource(staff.Track.Score);
            foreach (var bar in staff.Bars.Skip(firstBar).Take(barCount))
            {
                var voice = bar.Voices.ElementAtOrDefault(voiceIndex);
                if (voice is null || voice.IsEmpty || voice.Beats.Any(beat => beat.Notes.Count > 0 || written.Contains(beat)))
                {
                    continue;
                }

                var standIn = new Beat { IsEmpty = true, Duration = Duration.Quarter, Id = ids.TakeBeatId(), Dynamics = DynamicValue.F };
                foreach (var rest in voice.Beats)
                {
                    BarRebuild.CarrySounds(rest, standIn);
                }

                emptied.SetBeats(voice, [standIn]);
                emptiedBars.Add(bar);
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
        foreach (var bar in bars)
        {
            bar.Finish(settings);
        }

        LetRingAndPalmMute.SetOnRests(bars.SelectMany(bar => bar.Voices));
    }

    /// <summary>Takes <see cref="EmptyRestBars"/> back.</summary>
    public void UndoEmptying() => emptied.Undo();

    /// <summary>Takes <see cref="Fill"/> back.</summary>
    public void UndoFilling() => filled.Undo();

    private void AddMissingVoices(Bar bar, int voiceIndex, IdSource ids)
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

    private void FillVoice(Voice voice, int ticks, IdSource ids)
    {
        if (!voice.IsEmpty)
        {
            written.UnionWith(voice.Beats);
            return;
        }

        // A pickup in which nothing has a length has no time to fill.
        if (ticks == 0)
        {
            return;
        }

        var rests = BarRebuild.EmptySpace(ticks, ids, RestLoudness.At(voice, 0));
        rests.ForEach(rest => rest.IsEmpty = false);
        if (voice.Beats.Count > 0)
        {
            BarRebuild.CarrySounds(voice.Beats[0], rests[0]);
        }

        filled.SetBeats(voice, rests);
        FilledBars.Add(voice.Bar);
    }
}
