using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// Proves a pitch change is exact. Before the change it records every note (track, bar, voice, beat, sounding pitch
/// moved by the plan, playing techniques); after the change the saved and re-opened song must hold exactly those notes,
/// with every guitar and bass note on its own string within the frets (two voices share none at the same time, unless the
/// song already did), and every retuned staff in its new tuning.
/// </summary>
public sealed class PitchVerifier
{
    private readonly List<NoteFact> expected;
    private readonly Dictionary<(int Track, int Staff), int[]> expectedTunings;
    private readonly Dictionary<(int Track, int Staff), int> fretLimits;
    /// <summary>The places where the unchanged song already had two voices on one string.</summary>
    private readonly HashSet<VoiceMeeting> oldClashes;

    private readonly record struct NoteFact(int Track, int Staff, int Bar, int Voice, int Beat, int Pitch, string Techniques);

    /// <summary>Two beats of different voices that sound at the same time.</summary>
    private readonly record struct VoiceMeeting(int Track, int Staff, int Bar, int FirstVoice, int FirstBeat, int SecondVoice, int SecondBeat);

    private const int DeadNotePitch = -1;

    private PitchVerifier(
        List<NoteFact> expected, Dictionary<(int, int), int[]> expectedTunings, Dictionary<(int, int), int> fretLimits, HashSet<VoiceMeeting> oldClashes)
    {
        this.expected = expected;
        this.expectedTunings = expectedTunings;
        this.fretLimits = fretLimits;
        this.oldClashes = oldClashes;
    }

    /// <summary>Call before changing the song.</summary>
    public static PitchVerifier Before(Score score, PitchPlan plan)
    {
        var tunings = plan.NewTunings.ToDictionary(pair => pair.Key, pair => pair.Value.LowToHigh);
        // Only staves the plan changes get the string and fret check; old files may hold odd strings on untouched tracks.
        var limits = new Dictionary<(int, int), int>();
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            var staves = score.Tracks[trackIndex].Staves;
            for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
            {
                if (IsChangedByPlan(staves[staffIndex], (trackIndex, staffIndex), plan))
                {
                    limits[(trackIndex, staffIndex)] = Repitcher.FretLimit(staves[staffIndex]);
                }
            }
        }

        var clashes = limits.Keys
            .SelectMany(key => Clashes(score.Tracks[key.Item1].Staves[key.Item2], key.Item1, key.Item2))
            .Select(clash => clash.Meeting)
            .ToHashSet();
        return new PitchVerifier(Facts(score, plan.Semitones, plan.UnsavedTracks), tunings, limits, clashes);
    }

    /// <summary>A guitar or bass staff gets new frets when the song moves or it gets a tuning with as many strings.</summary>
    private static bool IsChangedByPlan(Staff staff, (int Track, int Staff) place, PitchPlan plan)
    {
        if (!staff.IsStringed || staff.IsPercussion || staff.Track.IsPercussion || plan.UnsavedTracks.Contains(place.Track))
        {
            return false;
        }

        bool retuned = plan.NewTunings.TryGetValue(place, out NewTuning? tuning)
            && tuning.LowToHigh.Length == staff.Tuning.Count
            && !tuning.LowToHigh.SequenceEqual(Tunings.LowToHigh(staff));
        return plan.Semitones != 0 || retuned;
    }

    /// <summary>"" when the changed song is exactly as planned, otherwise the first difference found.</summary>
    public string Check(Score changed)
    {
        var actual = Facts(changed, 0, new HashSet<int>());
        if (actual.Count != expected.Count)
        {
            return $"Pitch check failed: the song had {expected.Count} notes before the change and {actual.Count} after.";
        }

        for (int index = 0; index < actual.Count; index++)
        {
            if (actual[index] != expected[index])
            {
                return Difference(changed, expected[index], actual[index]);
            }
        }

        return CheckStringsAndTunings(changed);
    }

    private static string Difference(Score score, NoteFact wanted, NoteFact found)
    {
        string track = score.Tracks.Count > wanted.Track ? ShownTrackNames.Of(score.Tracks[wanted.Track]) : "";
        string what = wanted.Pitch != found.Pitch
            ? $"expected {PitchName(wanted.Pitch)} but found {PitchName(found.Pitch)}"
            : $"a playing technique changed (\"{wanted.Techniques}\" became \"{found.Techniques}\")";
        return $"Pitch check failed in bar {wanted.Bar + 1}, track \"{track}\": {what}.";
    }

    private static string PitchName(int pitch) => pitch == DeadNotePitch ? "a dead note" : NoteNames.ToName(pitch);

    private string CheckStringsAndTunings(Score score)
    {
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            var track = score.Tracks[trackIndex];
            for (int staffIndex = 0; staffIndex < track.Staves.Count; staffIndex++)
            {
                var staff = track.Staves[staffIndex];
                if (!staff.IsStringed || staff.IsPercussion)
                {
                    continue;
                }

                // Guitar Pro 7 files keep a tuning only for guitars and basses; keys or synth parts written as tab come
                // back with another tuning, so for them only the pitches (checked above) count.
                var family = InstrumentFamilies.Of(track);
                bool keepsTuning = family is InstrumentFamily.Guitars or InstrumentFamily.Bass;
                if (keepsTuning && expectedTunings.TryGetValue((trackIndex, staffIndex), out int[]? tuning) && !Tunings.LowToHigh(staff).SequenceEqual(tuning))
                {
                    return $"Pitch check failed: track \"{ShownTrackNames.Of(track)}\" did not get its new tuning.";
                }

                if (!fretLimits.TryGetValue((trackIndex, staffIndex), out int fretLimit))
                {
                    continue;
                }

                string problem = CheckFrets(staff, ShownTrackNames.Of(track), fretLimit);
                if (problem.Length == 0)
                {
                    problem = CheckVoices(staff, trackIndex, staffIndex);
                }

                if (problem.Length > 0)
                {
                    return problem;
                }
            }
        }

        return "";
    }

    private static string CheckFrets(Staff staff, string trackName, int fretLimit)
    {
        foreach (var bar in staff.Bars)
        {
            foreach (var beat in bar.Voices.SelectMany(voice => voice.Beats))
            {
                var strings = new HashSet<int>();
                foreach (var note in beat.Notes.Where(IsFretted))
                {
                    string where = $"Pitch check failed in bar {bar.Index + 1}, track \"{trackName}\"";
                    bool fretFits = note.Fret >= 0 && note.Fret <= fretLimit;
                    if (!fretFits || note.String > staff.Tuning.Count)
                    {
                        // A string the staff does not have keeps its own number: counted from the top it would be 0 or less.
                        int shown = note.String > staff.Tuning.Count ? (int)note.String : StaffPitch.Label(staff, (int)note.String);
                        return $"{where}: a note is on string {shown}, fret {note.Fret} (the staff has {staff.Tuning.Count} strings and frets 0-{fretLimit}).";
                    }

                    if (!strings.Add((int)note.String))
                    {
                        return $"{where}: two notes at the same time are on string {StaffPitch.Label(staff, (int)note.String)}.";
                    }
                }
            }
        }

        return "";
    }

    private string CheckVoices(Staff staff, int trackIndex, int staffIndex)
    {
        foreach (var (meeting, stringNumber) in Clashes(staff, trackIndex, staffIndex))
        {
            if (!oldClashes.Contains(meeting))
            {
                string trackName = ShownTrackNames.Of(staff.Track);
                return $"Pitch check failed in bar {meeting.Bar + 1}, track \"{trackName}\": two notes at the same time are on string {StaffPitch.Label(staff, stringNumber)}.";
            }
        }

        return "";
    }

    /// <summary>Where two voices of the staff use one string at the same time, by the start and end of their beats.</summary>
    private static IEnumerable<(VoiceMeeting Meeting, int String)> Clashes(Staff staff, int trackIndex, int staffIndex) =>
        staff.Bars.SelectMany(VoiceOverlaps.Of).SelectMany(pair =>
        {
            var (first, second) = pair;
            var meeting = new VoiceMeeting(trackIndex, staffIndex, (int)first.Voice.Bar.Index,
                (int)first.Voice.Index, (int)first.Index, (int)second.Voice.Index, (int)second.Index);
            return Strings(first).Intersect(Strings(second)).Select(stringNumber => (meeting, stringNumber));
        });

    private static IEnumerable<int> Strings(Beat beat) => beat.Notes.Where(IsFretted).Select(note => (int)note.String);

    // Dead notes and tied notes are not fretted: they have no pitch or only hold the note before.
    private static bool IsFretted(Note note) => note.IsStringed && !note.IsDead && !note.IsTieDestination;

    /// <summary>Every note in song order; pitched notes are moved by the semitones, drums stay.</summary>
    private static List<NoteFact> Facts(Score score, int semitones, IReadOnlySet<int> unmovedTracks)
    {
        var facts = new List<NoteFact>();
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            var track = score.Tracks[trackIndex];
            int move = track.IsPercussion || unmovedTracks.Contains(trackIndex) ? 0 : semitones;
            for (int staffIndex = 0; staffIndex < track.Staves.Count; staffIndex++)
            {
                foreach (var bar in track.Staves[staffIndex].Bars)
                {
                    AddBarFacts(bar, trackIndex, staffIndex, move, facts);
                }
            }
        }

        return facts;
    }

    private static void AddBarFacts(Bar bar, int trackIndex, int staffIndex, int semitones, List<NoteFact> facts)
    {
        for (int voiceIndex = 0; voiceIndex < bar.Voices.Count; voiceIndex++)
        {
            var beats = bar.Voices[voiceIndex].Beats;
            for (int beatIndex = 0; beatIndex < beats.Count; beatIndex++)
            {
                var notes = beats[beatIndex].Notes
                    .Select(note => new NoteFact(trackIndex, staffIndex, (int)bar.Index, voiceIndex, beatIndex, PitchOf(note, semitones), Techniques(note)))
                    .OrderBy(fact => fact.Pitch)
                    .ThenBy(fact => fact.Techniques, StringComparer.Ordinal);
                facts.AddRange(notes);
            }
        }
    }

    private static int PitchOf(Note note, int semitones)
    {
        if (note.IsDead)
        {
            return DeadNotePitch;
        }

        // A tied note sounds at its tie's first note (see MusicReader.TieStart).
        return MusicReader.SoundingPitch(MusicReader.TieStart(note)) + (note.IsPercussion ? 0 : semitones);
    }

    /// <summary>
    /// The note's playing techniques. A natural harmonic may become an artificial one of the same pitch, so only
    /// "harmonic or not" is compared. A bend is compared by the pitches it reaches (start, highest, lowest and end),
    /// because alphaTab reads a saved curve back with simpler timing ("wait, then bend up" becomes "bend up").
    /// </summary>
    private static string Techniques(Note note)
    {
        if (note.IsPercussion)
        {
            // Drums never change, and slide or hammer-on marks on drum notes mean nothing (the .gp format drops them).
            return "";
        }

        var text = new StringBuilder();
        text.Append(note.IsHarmonic ? "harmonic;" : "");
        text.Append(note.HasBend ? $"bend[{BendCurve(note)}];" : "");
        text.Append(CultureInfo.InvariantCulture, $"slide{(int)note.SlideInType}/{(int)note.SlideOutType};");
        text.Append(note.IsHammerPullOrigin ? "hammer;" : "");
        text.Append(note.IsTieDestination ? "tied;" : "");
        text.Append(note.IsGhost ? "ghost;" : "");
        text.Append(note.IsPalmMute ? "palm;" : "");
        text.Append(note.IsLetRing ? "ring;" : "");
        text.Append(note.IsStaccato ? "staccato;" : "");
        text.Append(CultureInfo.InvariantCulture, $"vibrato{(int)note.Vibrato};accent{(int)note.Accentuated};");
        text.Append(note.IsTrill ? $"trill{(int)note.TrillValue - (int)note.RealValueWithoutHarmonic};" : "");
        return text.ToString();
    }

    /// <summary>"start/highest/lowest/end" heights of the bend, in quarter tones.</summary>
    private static string BendCurve(Note note)
    {
        var heights = (note.BendPoints ?? []).Select(point => point.Value).ToList();
        return heights.Count == 0 ? "" : $"{heights[0]}/{heights.Max()}/{heights.Min()}/{heights[^1]}";
    }
}
