using AlphaTab.Model;
using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a song has and a MIDI file cannot hold, counted by name for one sentence. A list of its own: what a Guitar Pro save compares
/// (<see cref="Stage2Marks"/>) also holds things every MIDI song has, such as its title and drum sounds.
/// </summary>
public static class MidiSaveLosses
{
    /// <summary>The sentence for a MIDI save of the song, or "" when the file loses none of these.</summary>
    public static string Sentence(Score score)
    {
        var beats = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        var notes = beats.SelectMany(beat => beat.Notes).ToList();
        (string Name, int Count)[] counts =
        [
            ("gradual tempo marks", MapLosses.GradualTempos(score)),
            ("chord names", MapLosses.NamesThatAreNoChord(score)),
            ("chord boxes", beats.Count(beat => ChordWriting.HasDiagram(beat.Chord))),
            ("lyrics", beats.Count(beat => beat.Lyrics?.Any(syllable => !string.IsNullOrWhiteSpace(syllable)) == true)),
            ("texts", beats.Count(MapLosses.HasOwnText)),
            ("fingerings", notes.Count(HasFingering)),
            ("palm mute", notes.Count(note => note.IsPalmMute)),
            ("let ring", notes.Count(note => note.IsLetRing)),
            ("dead note", notes.Count(note => note.IsDead)),
            ("ghost note", notes.Count(note => note.IsGhost)),
            ("hammer-on or pull-off", notes.Count(note => note.IsHammerPullOrigin)),
            ("slap", beats.Count(beat => beat.Slap)),
            ("pop", beats.Count(beat => beat.Pop)),
            ("tapping", beats.Count(beat => beat.Tap)),
        ];

        var found = counts.Where(entry => entry.Count > 0).Select(entry => $"{entry.Name} ({entry.Count})").ToList();
        return found.Count == 0 ? "" : $"A MIDI file does not hold: {string.Join(", ", found)}. Use Save as with Guitar Pro (.gp) to keep them.";
    }

    // Unknown is "no finger written"; every other value is one the musician chose.
    private static bool HasFingering(Note note) => note.LeftHandFinger != Fingers.Unknown || note.RightHandFinger != Fingers.Unknown;
}
