using AlphaTab.Model;

namespace GuitarProWizard.Core.Pitch;

using GuitarProWizard.Core.Music;

/// <summary>
/// The chords of a track that one hand could hold before a change of pitch or tuning and cannot after it. Open strings, dead notes and
/// harmonics need no finger in the measure. Take it with <see cref="Before"/>, change the song, then ask for the <see cref="Sentence"/>.
/// </summary>
internal sealed class ChordReach
{
    // One fret more than the hand is still a long reach; from two more on the chord is named.
    private const int WidestUnnamed = ChordSearch.HandStretch + 1;

    private readonly Track track;
    private readonly List<Beat> inReach;
    private readonly List<int> stringsBefore;

    private ChordReach(Track track)
    {
        this.track = track;
        inReach = track.Staves.Where(staff => staff.IsStringed)
            .SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Where(beat => StretchOf(beat) <= ChordSearch.HandStretch)
            .ToList();
        stringsBefore = OpenPitches(track);
    }

    public static ChordReach Before(Track track) => new(track);

    /// <summary>One sentence about the chords that left the hand's reach since <see cref="Before"/>, or "".</summary>
    public string Sentence()
    {
        var lost = inReach.Where(beat => StretchOf(beat) > WidestUnnamed).ToList();
        if (lost.Count == 0)
        {
            return "";
        }

        int firstBar = lost.Min(beat => (int)beat.Voice.Bar.Index) + 1;
        bool isNewTuning = !OpenPitches(track).SequenceEqual(stringsBefore);
        string after = isNewTuning ? "in the new tuning" : "after the move";
        string remedy = isNewTuning ? "choose another tuning" : "move the song by another amount";
        string chords = lost.Count == 1 ? "1 chord" : $"{lost.Count} chords";
        string them = lost.Count == 1 ? "it" : "them";
        return $"Track \"{ShownTrackNames.Of(track)}\": {chords} cannot be reached by one hand {after}, first in bar {firstBar}. Check {them} in the Editor or {remedy}.";
    }

    private static int StretchOf(Beat beat) =>
        ChordSearch.StretchOf(beat.Notes.Where(note => note.IsStringed && !note.IsDead && !note.IsHarmonic).Select(note => (int)note.Fret));

    /// <summary>The open strings with the capo of every stringed staff.</summary>
    private static List<int> OpenPitches(Track track) =>
        track.Staves.Where(staff => staff.IsStringed).SelectMany(staff => Tunings.LowToHigh(staff).Select(open => open + (int)staff.Capo)).ToList();
}
