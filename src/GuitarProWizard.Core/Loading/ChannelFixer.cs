using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MIDI has 16 sound channels (0 to 15, 9 for the drums), but alphaTab also hands out higher numbers. Written to MIDI, 16 becomes 0
/// again, so two tracks share one channel and the later one sets the instrument of both. Every loaded song therefore gets channels
/// that fit: they are numbered again only when they are wrong, so a good song stays as it is.
/// </summary>
public static class ChannelFixer
{
    private const int DrumChannel = 9;
    private const int HighestChannel = 15;
    private const int MostTracksWithTwoChannels = 7;

    private static readonly int[] PitchedChannels = [.. Enumerable.Range(0, HighestChannel + 1).Where(channel => channel != DrumChannel)];

    public static void Fix(Score score)
    {
        GiveEachTrackItsOwnSettings(score);
        if (!HasGoodChannels(score))
        {
            Number(score);
        }
    }

    /// <summary>True when tracks with different instruments play on one channel (only with more tracks than there are channels).</summary>
    public static bool SharesSound(Score score) =>
        PitchedTracks(score).GroupBy(track => (int)track.PlaybackInfo.PrimaryChannel)
            .Any(sharers => sharers.Select(track => track.PlaybackInfo.Program).Distinct().Count() > 1);

    /// <summary>
    /// Numbers the channels of all tracks in song order: two for each pitched track when there are enough (the second one carries its
    /// bends), else one, else one for several tracks.
    /// </summary>
    public static void Number(Score score)
    {
        foreach (var drums in score.Tracks.Where(track => track.IsPercussion))
        {
            SetChannels(drums, DrumChannel, DrumChannel);
        }

        var tracks = PitchedTracks(score).ToList();
        if (tracks.Count <= MostTracksWithTwoChannels)
        {
            GiveTwoChannelsEach(tracks);
        }
        else if (tracks.Count <= PitchedChannels.Length)
        {
            GiveOneChannelEach(tracks);
        }
        else
        {
            ShareChannels(tracks);
        }
    }

    /// <summary>
    /// For a .gp3, .gp4 or .gp5 song: tracks on one channel also share mute and solo, so alphaTab leaves the last track's marks on all of them.
    /// Each track gets its own settings and the two marks of its own header in the file.
    /// </summary>
    internal static void KeepOldTrackMarks(Score score, OldFileSong song)
    {
        GiveEachTrackItsOwnSettings(score);
        foreach (var track in song.Tracks)
        {
            track.Track.PlaybackInfo.IsMute = track.IsMute;
            track.Track.PlaybackInfo.IsSolo = track.IsSolo;
        }
    }

    // A track whose first channel is the drum channel keeps it: the piano roll shows such a track as drum rows on purpose.
    private static IEnumerable<Track> PitchedTracks(Score score) =>
        score.Tracks.Where(track => !track.IsPercussion && (int)track.PlaybackInfo.PrimaryChannel != DrumChannel);

    /// <summary>Old files give tracks on one channel the same settings object, so a change of one track would change the other.</summary>
    private static void GiveEachTrackItsOwnSettings(Score score)
    {
        var taken = new HashSet<PlaybackInformation>();
        foreach (var track in score.Tracks)
        {
            if (!taken.Add(track.PlaybackInfo))
            {
                track.PlaybackInfo = CopyOf(track.PlaybackInfo);
            }
        }
    }

    private static PlaybackInformation CopyOf(PlaybackInformation source) => new()
    {
        Program = source.Program,
        Bank = source.Bank,
        Volume = source.Volume,
        Balance = source.Balance,
        Port = source.Port,
        PrimaryChannel = source.PrimaryChannel,
        SecondaryChannel = source.SecondaryChannel,
        IsMute = source.IsMute,
        IsSolo = source.IsSolo,
    };

    private static bool HasGoodChannels(Score score)
    {
        bool isOutOfRange = score.Tracks.SelectMany(ChannelsOf).Any(channel => channel < 0 || channel > HighestChannel);
        var pitched = PitchedTracks(score).ToList();
        var used = pitched.SelectMany(track => ChannelsOf(track).Distinct()).ToList();
        bool isOnDrums = used.Contains(DrumChannel);
        bool isShared = used.Distinct().Count() < used.Count;
        return !isOutOfRange && !isOnDrums && !isShared;
    }

    private static int[] ChannelsOf(Track track) => [(int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel];

    private static void SetChannels(Track track, int primary, int secondary)
    {
        track.PlaybackInfo.PrimaryChannel = primary;
        track.PlaybackInfo.SecondaryChannel = secondary;
    }

    private static void GiveTwoChannelsEach(List<Track> tracks)
    {
        for (int index = 0; index < tracks.Count; index++)
        {
            SetChannels(tracks[index], PitchedChannels[2 * index], PitchedChannels[(2 * index) + 1]);
        }
    }

    private static void GiveOneChannelEach(List<Track> tracks)
    {
        // The channels left over go to the tracks that bend; the last one stays free, so a track can still be added.
        var spare = new Queue<int>(PitchedChannels.Skip(tracks.Count).SkipLast(1));
        for (int index = 0; index < tracks.Count; index++)
        {
            int primary = PitchedChannels[index];
            int secondary = spare.Count > 0 && NeedsSecondChannel(tracks[index]) ? spare.Dequeue() : primary;
            SetChannels(tracks[index], primary, secondary);
        }
    }

    // What alphaTab's MIDI writer plays on the second channel.
    private static bool NeedsSecondChannel(Track track) =>
        Building.ScoreFacts.AllBeats(track).Any(beat =>
            beat.HasWhammyBar || beat.Vibrato != VibratoType.None || beat.Notes.Any(note => note.HasBend));

    /// <summary>Tracks that sound the same share first; when that is not enough, all tracks of one instrument share.</summary>
    private static void ShareChannels(List<Track> tracks)
    {
        var groups = tracks.GroupBy(track => (track.PlaybackInfo.Program, track.PlaybackInfo.Volume, track.PlaybackInfo.Balance))
            .Select(group => group.ToList()).ToList();
        if (groups.Count > PitchedChannels.Length)
        {
            groups = tracks.GroupBy(track => track.PlaybackInfo.Program).Select(group => group.ToList()).ToList();
        }

        for (int index = 0; index < groups.Count; index++)
        {
            int channel = PitchedChannels[index % PitchedChannels.Length];
            groups[index].ForEach(track => SetChannels(track, channel, channel));
        }
    }
}
