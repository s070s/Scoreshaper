using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// For a change that moves the later music of the selected tracks only: whether that music did move while another track has notes behind the selection,
/// which stayed where they were. The two no longer stand together then. Taken before the change and asked after it.
/// </summary>
internal sealed class LaterMusic
{
    private const double TickTolerance = 1;

    private sealed record VoiceStarts(int Track, int Staff, int Voice, List<double> Behind);

    private readonly List<VoiceStarts> before = [];
    private readonly List<VoiceStarts> others = [];

    public static LaterMusic Take(Score score, IReadOnlyList<SelectedItem> items)
    {
        var later = new LaterMusic();
        var selected = items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().ToList();
        if (selected.Count == 0)
        {
            return later;
        }

        var barStarts = BarStarts(score);
        double end = selected.Max(beat => barStarts[(int)beat.Voice.Bar.Index] + StartInBar(beat) + BarRules.WrittenLength(beat));
        var voices = items.Select(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)).Distinct();
        foreach (var (track, staff, voice) in voices)
        {
            if (score.Tracks.ElementAtOrDefault(track)?.Staves.ElementAtOrDefault(staff) is { } found)
            {
                later.before.Add(new VoiceStarts(track, staff, voice, Behind(StrikeStarts(found, voice), end)));
            }
        }

        var selectedTracks = items.Select(item => item.Position.Track).ToHashSet();
        foreach (var staff in score.Tracks.Where(track => !selectedTracks.Contains((int)track.Index)).SelectMany(track => track.Staves))
        {
            var staffVoices = Enumerable.Range(0, MostVoices(staff));
            later.others.AddRange(staffVoices.Select(voice => new VoiceStarts((int)staff.Track.Index, (int)staff.Index, voice, Behind(StrikeStarts(staff, voice), end))));
        }

        return later;
    }

    /// <summary>False also when the whole band moved together, although a track that is silent in the selected bars was not selected.</summary>
    public bool LeftOthersBehind(Score score) =>
        before.Any(voice => HasMoved(score, voice)) && others.Any(voice => voice.Behind.Count > 0 && !HasMoved(score, voice));

    /// <summary>A later note has left its place, or the last one now stands elsewhere (copies can fill the old places).</summary>
    private static bool HasMoved(Score score, VoiceStarts voice)
    {
        if (voice.Behind.Count == 0)
        {
            return false;
        }

        var now = StrikeStarts(score.Tracks[voice.Track].Staves[voice.Staff], voice.Voice);
        bool IsStruckStill(double start) => now.Any(other => Math.Abs(other - start) <= TickTolerance);
        return !voice.Behind.All(IsStruckStill) || Math.Abs(now[^1] - voice.Behind[^1]) > TickTolerance;
    }

    private static List<double> Behind(List<double> starts, double end) => [.. starts.Where(start => start >= end - TickTolerance)];

    private static int MostVoices(Staff staff) => staff.Bars.Count == 0 ? 0 : staff.Bars.Max(bar => bar.Voices.Count);

    /// <summary>The time, in ticks from the start of the song, of every beat of the voice that strikes a note (a held note is not struck), in order.</summary>
    private static List<double> StrikeStarts(Staff staff, int voiceIndex)
    {
        var barStarts = BarStarts(staff.Track.Score);
        var starts = new List<double>();
        foreach (var bar in staff.Bars)
        {
            double time = barStarts[(int)bar.Index];
            foreach (var beat in bar.Voices.ElementAtOrDefault(voiceIndex)?.Beats ?? [])
            {
                if (beat.Notes.Any(note => !note.IsTieDestination))
                {
                    starts.Add(time);
                }

                time += BarRules.WrittenLength(beat);
            }
        }

        return starts;
    }

    private static double StartInBar(Beat beat) => beat.Voice.Beats.Take((int)beat.Index).Sum(BarRules.WrittenLength);

    private static List<double> BarStarts(Score score)
    {
        var starts = new List<double>();
        double time = 0;
        foreach (var masterBar in score.MasterBars)
        {
            starts.Add(time);
            time += masterBar.CalculateDuration();
        }

        return starts;
    }
}
