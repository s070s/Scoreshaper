using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A part of a MusicXML or alphaTex song can have a drum staff and a normal staff. A Guitar Pro file holds the drum kit for a whole
/// track, so such a track cannot be saved as one: its drum staves get a track of their own right after it.
/// </summary>
internal static class MixedDrumTrackSplitter
{
    private const string DrumNameEnding = " drums";
    private const int DrumChannel = 9;

    private static readonly ConditionalWeakTable<Score, List<string>> Splits = new();

    public static void Fix(Score score)
    {
        if (!score.Tracks.Any(IsMixed))
        {
            return;
        }

        var tracks = new List<Track>();
        var sentences = new List<string>();
        foreach (var track in score.Tracks)
        {
            tracks.Add(track);
            if (!IsMixed(track))
            {
                continue;
            }

            var drums = MoveDrumStaves(track);
            tracks.Add(drums);
            sentences.Add($"The drums of \"{track.Name}\" are now a track of their own, \"{drums.Name}\".");
        }

        TrackLayout.SetOrder(score, tracks);
        // The normal track may still lie on the drum channel, and the new track needs a place in the numbering.
        ChannelFixer.Number(score);
        Splits.AddOrUpdate(score, sentences);
    }

    /// <summary>What to tell the user about the tracks of a loaded song: nothing, or one sentence for each part that became two tracks.</summary>
    public static IEnumerable<string> WarningsFor(Score score) => Splits.TryGetValue(score, out var sentences) ? sentences : [];

    private static bool IsMixed(Track track) => track.Staves.Any(staff => staff.IsPercussion) && track.Staves.Any(IsTuneStaff);

    // A staff of a drum track that only lacks the drum mark (a Guitar Pro file can hold one) has no notes with a pitch, so it stays.
    private static bool IsTuneStaff(Staff staff)
    {
        var notes = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
        return !staff.IsPercussion && notes.Exists(note => note.IsStringed || note.IsPiano) && !notes.Exists(note => note.IsPercussion);
    }

    /// <summary>Takes the drum staves and the drum list out of the track and returns them as a new track.</summary>
    private static Track MoveDrumStaves(Track track)
    {
        string name = track.Name + DrumNameEnding;
        var drums = new Track { Name = name, ShortName = TrackLayout.ShortNameOf(name), PlaybackInfo = DrumSoundOf(track.PlaybackInfo) };
        foreach (var staff in track.Staves.Where(staff => staff.IsPercussion).ToList())
        {
            track.Staves.Remove(staff);
            drums.AddStaff(staff);
        }

        for (int index = 0; index < track.Staves.Count; index++)
        {
            track.Staves[index].Index = index;
        }

        foreach (var drum in track.PercussionArticulations)
        {
            drums.PercussionArticulations.Add(drum);
        }

        track.PercussionArticulations.Clear();
        // Any channel but the drum channel: the numbering that follows gives the track its own.
        track.PlaybackInfo.PrimaryChannel = 0;
        track.PlaybackInfo.SecondaryChannel = 0;
        return drums;
    }

    private static PlaybackInformation DrumSoundOf(PlaybackInformation source) => new()
    {
        Volume = source.Volume,
        Balance = source.Balance,
        Port = source.Port,
        IsMute = source.IsMute,
        IsSolo = source.IsSolo,
        PrimaryChannel = DrumChannel,
        SecondaryChannel = DrumChannel,
    };
}
