using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Music;

/// <summary>Turns alphaTab tracks into plain note lists per bar (bar fingerprints) for analysis and matching.</summary>
public static class MusicReader
{
    public static SongMusic Read(Score score, IReadOnlyList<int> trackIndexes, CompareMode compareMode)
    {
        int barCount = score.MasterBars.Count;
        var tracks = new List<TrackMusic>();
        foreach (int trackIndex in trackIndexes)
        {
            var track = score.Tracks[trackIndex];
            var bars = new List<BarMusic>(barCount);
            for (int barIndex = 0; barIndex < barCount; barIndex++)
            {
                bars.Add(ReadBar(track, barIndex, compareMode));
            }

            tracks.Add(new TrackMusic
            {
                TrackIndex = trackIndex,
                Name = track.Name ?? "",
                IsDrums = track.IsPercussion,
                Bars = bars,
            });
        }

        return new SongMusic { Tracks = tracks, BarCount = barCount };
    }

    private static BarMusic ReadBar(Track track, int barIndex, CompareMode compareMode)
    {
        var notes = new List<NoteEvent>();
        foreach (var staff in track.Staves)
        {
            if (barIndex >= staff.Bars.Count)
            {
                continue;
            }

            foreach (var voice in staff.Bars[barIndex].Voices)
            {
                AddVoiceNotes(voice, compareMode, notes);
            }
        }

        notes.Sort((left, right) => left.Start != right.Start
            ? left.Start.CompareTo(right.Start)
            : left.Pitch.CompareTo(right.Pitch));
        return new BarMusic(notes);
    }

    private static void AddVoiceNotes(Voice voice, CompareMode compareMode, List<NoteEvent> notes)
    {
        foreach (var beat in voice.Beats)
        {
            if (beat.IsRest)
            {
                continue;
            }

            foreach (var note in beat.Notes)
            {
                string technique = compareMode == CompareMode.Exact ? DescribeTechnique(beat, note) : "";
                notes.Add(new NoteEvent(
                    (int)beat.PlaybackStart,
                    (int)beat.PlaybackDuration,
                    SoundingPitch(note),
                    technique));
            }
        }
    }

    /// <summary>Sounding MIDI pitch; drums use their drum sound number.</summary>
    public static int SoundingPitch(Note note)
    {
        if (note.IsPercussion)
        {
            return (int)note.PercussionArticulation;
        }

        return (int)note.RealValue;
    }

    private static string DescribeTechnique(Beat beat, Note note)
    {
        var text = new StringBuilder();
        if (note.HasBend) text.Append("bend").Append((int)note.BendType).Append(';');
        if (note.SlideInType != SlideInType.None) text.Append("slidein").Append((int)note.SlideInType).Append(';');
        if (note.SlideOutType != SlideOutType.None) text.Append("slideout").Append((int)note.SlideOutType).Append(';');
        if (note.IsHammerPullOrigin) text.Append("hammer;");
        if (note.IsPalmMute || beat.IsPalmMute) text.Append("palm;");
        if (note.IsHarmonic) text.Append("harm").Append((int)note.HarmonicType).Append(';');
        if (note.IsGhost) text.Append("ghost;");
        if (note.IsDead) text.Append("dead;");
        if (note.Accentuated != AccentuationType.None) text.Append("acc").Append((int)note.Accentuated).Append(';');
        if (note.IsStaccato) text.Append("stacc;");
        if (note.Vibrato != VibratoType.None || beat.Vibrato != VibratoType.None) text.Append("vib;");
        if (note.IsLetRing || beat.IsLetRing) text.Append("ring;");
        if (note.IsTrill) text.Append("trill;");
        if (beat.IsTremolo) text.Append("trem;");
        if (beat.HasWhammyBar) text.Append("whammy;");
        if (beat.Tap || beat.Slap || beat.Pop) text.Append("tap;");
        text.Append("dyn").Append((int)note.Dynamics);
        return text.ToString();
    }
}
