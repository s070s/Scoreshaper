using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Two guitars often play the same riff, which a merge would write twice on top of itself and which uses up the voices of a bar.
/// A voice that plays what an earlier voice of the bar plays is emptied before the merge: stretches of bars in which the same two
/// voices are equal, as far as no tie, slide, hammer-on or slur of the later one goes over an edge into a bar that stays.
/// </summary>
internal static class EqualVoices
{
    /// <summary>Empties the later voices and gives back one sentence for each pair of tracks.</summary>
    public static List<string> LeaveOut(IReadOnlyList<Staff> staves, int barCount)
    {
        var barsLeftOut = new Dictionary<(Track Later, Track Earlier), HashSet<int>>();
        var voicesLeftOut = new List<Voice>();
        foreach (var (pair, bars) in FindEqualBars(staves, barCount))
        {
            var tracks = (staves[pair.Later.StaffNumber].Track, staves[pair.Earlier.StaffNumber].Track);
            foreach (int barIndex in BarsToLeaveOut(staves, pair.Later, bars))
            {
                voicesLeftOut.Add(VoiceAt(staves, pair.Later, barIndex));
                barsLeftOut.TryAdd(tracks, []);
                barsLeftOut[tracks].Add(barIndex);
            }
        }

        // Emptied only now, because a voice without notes would change which bars count as equal.
        voicesLeftOut.ForEach(Empty);
        return barsLeftOut.Select(entry => Sentence(entry.Key.Later, entry.Key.Earlier, entry.Value.Count)).ToList();
    }

    private static string Sentence(Track later, Track earlier, int bars)
    {
        string written = bars == 1 ? "1 bar, which is written once" : $"{bars} bars, which are written once";
        return $"{later.Name} plays the same as {earlier.Name} in {written}.";
    }

    /// <summary>For each later and earlier voice the bars, in order, in which the later one plays what the earlier one plays.</summary>
    private static Dictionary<(VoicePlace Later, VoicePlace Earlier), List<int>> FindEqualBars(IReadOnlyList<Staff> staves, int barCount)
    {
        var barsOfPairs = new Dictionary<(VoicePlace Later, VoicePlace Earlier), List<int>>();
        for (int barIndex = 0; barIndex < barCount; barIndex++)
        {
            var firstPlaces = new Dictionary<string, VoicePlace>();
            foreach (var place in PlacesWithNotes(staves, barIndex))
            {
                string music = MusicOf(VoiceAt(staves, place, barIndex));
                if (firstPlaces.TryAdd(music, place))
                {
                    continue;
                }

                var pair = (place, firstPlaces[music]);
                barsOfPairs.TryAdd(pair, []);
                barsOfPairs[pair].Add(barIndex);
            }
        }

        return barsOfPairs;
    }

    private static IEnumerable<VoicePlace> PlacesWithNotes(IReadOnlyList<Staff> staves, int barIndex)
    {
        for (int staffNumber = 0; staffNumber < staves.Count; staffNumber++)
        {
            var voices = staves[staffNumber].Bars[barIndex].Voices;
            for (int voiceIndex = 0; voiceIndex < voices.Count; voiceIndex++)
            {
                if (voices[voiceIndex].Beats.Any(beat => beat.Notes.Count > 0))
                {
                    yield return new VoicePlace(staffNumber, voiceIndex);
                }
            }
        }
    }

    private static Voice VoiceAt(IReadOnlyList<Staff> staves, VoicePlace place, int barIndex) =>
        staves[place.StaffNumber].Bars[barIndex].Voices[place.VoiceIndex];

    /// <summary>Everything two voices must share to count as equal; other marks may differ.</summary>
    private static string MusicOf(Voice voice) => string.Join("|", voice.Beats.Select(MusicOf));

    private static string MusicOf(Beat beat)
    {
        string rhythm = $"{beat.Duration},{beat.Dots},{beat.TupletNumerator}/{beat.TupletDenominator},{beat.GraceType}";
        string whammy = string.Join(" ", beat.WhammyBarPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? []);
        var notes = beat.Notes.Select(MusicOf).Order(StringComparer.Ordinal);
        return $"{rhythm};{whammy};{string.Join(" ", notes)}";
    }

    private static string MusicOf(Note note)
    {
        int pitch = note.IsPercussion ? DrumSounds.SoundingPitch(note) : (int)MusicReader.TieStart(note).RealValue;
        string bend = string.Join(",", note.BendPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? []);
        bool isNaturalHarmonic = note.HarmonicType == HarmonicType.Natural;
        return $"{pitch}/{note.IsTieDestination}/{note.IsDead}/{bend}/{isNaturalHarmonic}";
    }

    /// <summary>The bars of each run of equal bars that can be left out.</summary>
    private static IEnumerable<int> BarsToLeaveOut(IReadOnlyList<Staff> staves, VoicePlace place, List<int> bars)
    {
        int first = 0;
        for (int index = 1; index <= bars.Count; index++)
        {
            if (index < bars.Count && bars[index] == bars[index - 1] + 1)
            {
                continue;
            }

            var (start, end) = Shorten(staves, place, bars[first], bars[index - 1]);
            for (int barIndex = start; barIndex <= end; barIndex++)
            {
                yield return barIndex;
            }

            first = index;
        }
    }

    /// <summary>Takes bars off the ends until nothing of the later voice is joined to a bar outside; the start is past the end when none is left.</summary>
    private static (int Start, int End) Shorten(IReadOnlyList<Staff> staves, VoicePlace place, int start, int end)
    {
        bool isShorter = true;
        while (isShorter)
        {
            isShorter = false;
            for (int barIndex = start; barIndex <= end; barIndex++)
            {
                var joined = JoinedBars(VoiceAt(staves, place, barIndex)).ToList();
                if (joined.Any(other => other < start))
                {
                    start = barIndex + 1;
                    isShorter = true;
                }

                if (joined.Any(other => other > end))
                {
                    end = barIndex - 1;
                    isShorter = true;
                }
            }
        }

        return (start, end);
    }

    /// <summary>The bars that a tie, slide, hammer-on, slur or legato of this voice reaches.</summary>
    private static IEnumerable<int> JoinedBars(Voice voice)
    {
        foreach (var beat in voice.Beats)
        {
            if (beat.IsLegatoOrigin && beat.NextBeat is { } next)
            {
                yield return (int)next.Voice.Bar.Index;
            }

            if (beat.PreviousBeat is { IsLegatoOrigin: true } previous)
            {
                yield return (int)previous.Voice.Bar.Index;
            }

            foreach (var other in beat.Notes.SelectMany(JoinedNotesOf))
            {
                yield return (int)other.Beat.Voice.Bar.Index;
            }
        }
    }

    private static IEnumerable<Note> JoinedNotesOf(Note note)
    {
        Note?[] joined =
        [
            note.TieOrigin, note.TieDestination, note.SlideOrigin, note.SlideTarget,
            note.HammerPullOrigin, note.HammerPullDestination, note.SlurOrigin, note.SlurDestination,
        ];
        return joined.OfType<Note>();
    }

    /// <summary>Leaves only rests that say nothing, so the merge takes the voice for an empty one.</summary>
    private static void Empty(Voice voice)
    {
        foreach (var beat in voice.Beats)
        {
            foreach (var note in beat.Notes.ToList())
            {
                beat.RemoveNote(note);
            }

            beat.Text = null;
            beat.ChordId = null;
            beat.Lyrics = null;
        }
    }

    /// <summary>A voice slot of one of the merged staves.</summary>
    private readonly record struct VoicePlace(int StaffNumber, int VoiceIndex);
}
