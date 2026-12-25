using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The snare and the kick a drum track uses. General MIDI has two of each (38 and 40, 36 and 35): the one the track's hits use is its main one; with
/// both or none it is 38 and 36. A drum is known by its id, whatever number the Kit map gave it. Worked out once for a track and forgotten at every edit.
/// </summary>
internal static class MainDrums
{
    private const int AcousticKickId = 35;
    private const int KickId = 36;
    private const int SnareId = 38;
    private const int ElectricSnareId = 40;

    /// <summary>The ids of the main drums, the numbers they play, and the numbers of the second snare and kick when the track uses both.</summary>
    public sealed record Answer(int Snare, int Kick, int SnareSound, int KickSound, int? SecondSnareSound, int? SecondKickSound)
    {
        /// <summary>The number of the track's snare or kick for one of its two General MIDI numbers; any other number as it is.</summary>
        public int SoundFor(int sound) => sound switch
        {
            SnareId or ElectricSnareId => SnareSound,
            AcousticKickId or KickId => KickSound,
            _ => sound,
        };
    }

    private static readonly ConditionalWeakTable<Track, Answer> Answers = [];

    /// <summary>The snare id a track had when it last had a plain snare hit: it stays when every hit became a rim shot.</summary>
    private static readonly ConditionalWeakTable<Track, object> LastSnares = [];

    public static bool IsSnareId(int id) => id is SnareId or ElectricSnareId;

    /// <summary>True when the two ids are the two snares or the two kicks.</summary>
    public static bool HasPair(IReadOnlyCollection<int> ids) =>
        (ids.Contains(SnareId) && ids.Contains(ElectricSnareId)) || (ids.Contains(KickId) && ids.Contains(AcousticKickId));

    public static void ForgetAll() => Answers.Clear();

    public static Answer Of(Track track) => Answers.GetValue(track, WorkOut);

    private static Answer WorkOut(Track track)
    {
        var drums = track.PercussionArticulations;
        var used = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Where(note => note.IsPercussion)
            .Select(note => IdOf(track, (int)note.PercussionArticulation)).ToHashSet();
        int snare = MainSnare(track, used);
        int kick = used.Contains(AcousticKickId) && !used.Contains(KickId) ? AcousticKickId : KickId;
        int? secondSnare = used.Contains(SnareId) && used.Contains(ElectricSnareId) ? SoundOf(drums, ElectricSnareId) : null;
        int? secondKick = used.Contains(KickId) && used.Contains(AcousticKickId) ? SoundOf(drums, AcousticKickId) : null;
        return new Answer(snare, kick, SoundOf(drums, snare), SoundOf(drums, kick), secondSnare, secondKick);
    }

    private static int MainSnare(Track track, HashSet<int> used)
    {
        if (!used.Any(IsSnareId))
        {
            bool hasRimShot = used.Contains(RimShots.RimShotId);
            return hasRimShot && LastSnares.TryGetValue(track, out var last) ? (int)last : SnareId;
        }

        int snare = used.Contains(ElectricSnareId) && !used.Contains(SnareId) ? ElectricSnareId : SnareId;
        LastSnares.AddOrUpdate(track, snare);
        return snare;
    }

    /// <summary>The drum id of what a note stores: the place in the drum list, or the number itself on a track without a list.</summary>
    private static int IdOf(Track track, int stored)
    {
        var drums = track.PercussionArticulations;
        return stored >= 0 && stored < drums.Count ? (int)drums[stored].Id : stored;
    }

    private static int SoundOf(IList<InstrumentArticulation> drums, int id)
    {
        var drum = drums.FirstOrDefault(candidate => (int)candidate.Id == id);
        return drum is null ? id : (int)drum.OutputMidiNumber;
    }
}
