using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Counts what belongs to the song, its bars and the beats of each track's first staff and is not in the MusicXML file (the marks of notes are
/// counted while the notes are written).
/// </summary>
internal static class MusicXmlSongLosses
{
    public static void Count(Score score, MusicXmlDropped dropped)
    {
        CountBars(score, dropped);
        dropped.Add("gradual tempo mark", MapLosses.GradualTempos(score));
        dropped.Add("chord name", MapLosses.NamesThatAreNoChord(score));
        foreach (var track in score.Tracks)
        {
            CountBeats(track, dropped);
            CountStaffMarks(track, dropped);
        }

        var information = SongInformation.Of(score);
        string[] besideTheTitle =
        [
            information.Subtitle, information.Artist, information.Album, information.Words, information.Music,
            information.Copyright, information.Transcriber, information.Notice, information.Instructions,
        ];
        dropped.Add("song information entry", besideTheTitle.Count(entry => !string.IsNullOrWhiteSpace(entry)));
    }

    private static void CountBars(Score score, MusicXmlDropped dropped)
    {
        foreach (var bar in score.MasterBars)
        {
            dropped.Add(MusicXmlDropped.Jump, bar.Directions?.Count() ?? 0);
            dropped.Add("fermata", bar.Fermata is null ? 0 : (int)bar.Fermata.Size);
        }
    }

    private static void CountBeats(Track track, MusicXmlDropped dropped)
    {
        var beats = track.Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        dropped.Add("lyric syllable", beats.Sum(beat => beat.Lyrics?.Count(syllable => !string.IsNullOrWhiteSpace(syllable)) ?? 0));
        dropped.Add("chord box", beats.Count(beat => ChordWriting.HasDiagram(beat.Chord)));
        dropped.Add("text", beats.Count(MapLosses.HasOwnText));
        CountChanges(track, dropped);
    }

    /// <summary>The marks that each staff of a track has for itself.</summary>
    private static void CountStaffMarks(Track track, MusicXmlDropped dropped)
    {
        var bars = track.Staves.SelectMany(staff => staff.Bars).ToList();
        dropped.Add("slash", bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Count(beat => beat.Slashed));
        // A "hold" only carries a press on over a bar.
        dropped.Add("sustain pedal", bars.Sum(bar => bar.SustainPedals.Count(mark => mark.PedalType != SustainPedalMarkerType.Hold)));
    }

    /// <summary>Dynamics, hairpins, octave signs and sound changes are counted where they change, not on every beat they last.</summary>
    private static void CountChanges(Track track, MusicXmlDropped dropped)
    {
        var bars = track.Staves[0].Bars.ToList();
        int voiceCount = bars.Count == 0 ? 0 : bars.Max(bar => bar.Voices.Count);
        for (int voiceIndex = 0; voiceIndex < voiceCount; voiceIndex++)
        {
            var beats = bars.Where(bar => voiceIndex < bar.Voices.Count).SelectMany(bar => bar.Voices[voiceIndex].Beats).Where(beat => !beat.IsEmpty).ToList();
            // A rest has no loudness of its own: a file may give it any.
            var loudness = beats.Where(beat => beat.Notes.Count > 0).Select(beat => beat.Dynamics);
            dropped.Add("dynamic change", ChangesOf(loudness, DynamicValue.F).Count());
            dropped.Add("crescendo or diminuendo", ChangesOf(beats.Select(beat => beat.Crescendo), CrescendoType.None).Count(type => type != CrescendoType.None));
            dropped.Add("octave sign", ChangesOf(beats.Select(beat => beat.Ottava), Ottavia.Regular).Count(sign => sign != Ottavia.Regular));
        }

        var sounds = bars.SelectMany(bar => bar.Voices.SelectMany(voice => voice.Beats).OrderBy(beat => beat.PlaybackStart))
            .SelectMany(beat => beat.Automations)
            .Where(automation => automation.Type == AutomationType.Instrument)
            .Select(automation => (int)automation.Value);
        dropped.Add("sound change", ChangesOf(sounds, (int)track.PlaybackInfo.Program).Count());
    }

    /// <summary>The values that differ from the one before them; the first is compared with <paramref name="start"/>.</summary>
    private static IEnumerable<T> ChangesOf<T>(IEnumerable<T> values, T start)
    {
        var current = start;
        foreach (var value in values)
        {
            if (!EqualityComparer<T>.Default.Equals(value, current))
            {
                current = value;
                yield return value;
            }
        }
    }
}
