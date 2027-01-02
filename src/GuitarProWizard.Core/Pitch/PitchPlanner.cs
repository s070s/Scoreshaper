using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Pitch;

/// <summary>The plan for one song, or why the song must wait for a key choice.</summary>
public sealed class PlannedPitch
{
    public PitchPlan Plan { get; init; } = new();

    /// <summary>Set when "Move to key" cannot run because several keys fit equally well and none was picked.</summary>
    public string NeedsKeyChoice { get; init; } = "";

    public List<string> Warnings { get; init; } = [];
}

/// <summary>Turns the Pitch settings and the song's key into a PitchPlan (spec "Pitch").</summary>
public static class PitchPlanner
{
    private const int HalfOctave = 6;

    /// <param name="chosenKey">The key picked for this song with Choose keys in the results, or "".</param>
    /// <param name="unsavedTracks">Indexes of the tracks that no saved file holds (see <see cref="PitchPlan.UnsavedTracks"/>); null = every track is saved.</param>
    public static PlannedPitch Plan(Score score, KeyResult key, PitchSettings settings, string chosenKey, IReadOnlySet<int>? unsavedTracks = null)
    {
        unsavedTracks ??= new HashSet<int>();
        var warnings = new List<string>();
        var (semitones, fromKey, toKey, waitReason) = PlanMove(key, settings, chosenKey, warnings);
        if (waitReason.Length > 0)
        {
            return new PlannedPitch { NeedsKeyChoice = waitReason, Warnings = warnings };
        }

        var tunings = PlanRetune(score, settings, semitones, unsavedTracks, warnings);
        bool isKeyAsked = settings.Mode == TransposeMode.ToKey && toKey is not null;
        var plan = new PitchPlan
        {
            Semitones = semitones,
            NewTunings = tunings,
            UnsavedTracks = unsavedTracks,
            FromKey = fromKey,
            ToKey = toKey,
            IsKeyAsked = isKeyAsked,
        };
        return new PlannedPitch { Plan = plan, Warnings = warnings };
    }

    private static (int Semitones, MusicalKey? From, MusicalKey? To, string WaitReason) PlanMove(
        KeyResult key, PitchSettings settings, string chosenKey, List<string> warnings)
    {
        if (settings.Mode == TransposeMode.BySemitones)
        {
            MusicalKey? newKey = key.Key is MusicalKey certainKey ? KeyNames.Shift(certainKey, settings.Semitones) : null;
            return (settings.Semitones, key.Key, newKey, "");
        }

        if (settings.Mode != TransposeMode.ToKey || !KeyNames.TryParse(settings.TargetKey, out MusicalKey target))
        {
            return (0, null, null, "");
        }

        if (!key.HasNotes)
        {
            warnings.Add("The song has no pitched notes, so it was not moved to a key.");
            return (0, null, null, "");
        }

        var songKey = SongKey(key, chosenKey, warnings);
        if (songKey == null)
        {
            return (0, null, null, WaitReason(key));
        }

        int semitones = Distance(songKey.Value.Class, target.Class, settings.Direction);
        if (semitones == 0)
        {
            warnings.Add($"Already in {target.Text}");
        }

        return (semitones, songKey, target, "");
    }

    /// <summary>Why a song with a tied key waits; the file's key signature is named but never used to settle the tie.</summary>
    private static string WaitReason(KeyResult key)
    {
        string signatureNote = key.FileSignatureKey is MusicalKey signed ? $" The file's key signature says {signed.SentenceText}." : "";
        return $"Key unclear ({key.Text}): the song {key.FitText}.{signatureNote} Pick its key with Choose keys in the results, then press \"Move chosen songs\".";
    }

    /// <summary>The certain key, or for an unclear key the picked one when it is one of the keys that fit.</summary>
    private static MusicalKey? SongKey(KeyResult key, string chosenKey, List<string> warnings)
    {
        if (key.Key != null || chosenKey.Length == 0)
        {
            return key.Key;
        }

        if (KeyNames.TryParse(chosenKey, out MusicalKey chosen))
        {
            var match = key.Candidates.Where(candidate => candidate.Class == chosen.Class).ToList();
            if (match.Count == 1)
            {
                warnings.Add($"key chosen earlier: {match[0].Text}");
                return match[0];
            }
        }

        warnings.Add($"The picked key {chosenKey} is not one of this song's keys ({key.Text}), so it was not used.");
        return null;
    }

    /// <summary>Semitones from one key to another: the shorter way (-5 to +6), always up (0 to 11) or always down (0 to -11).</summary>
    public static int Distance(int fromClass, int toClass, TransposeDirection direction)
    {
        int up = KeyNames.Modulo(toClass - fromClass, KeyNames.KeyCount);
        return direction switch
        {
            TransposeDirection.Up => up,
            TransposeDirection.Down => up == 0 ? 0 : up - KeyNames.KeyCount,
            _ => up > HalfOctave ? up - KeyNames.KeyCount : up,
        };
    }

    /// <summary>
    /// The new tunings; with Same frets every retuned track's strings move by the song's semitones. A track that is not played on strings
    /// (a piano or singer written as tab) goes with the song in the same way, unless the retune rule names it, so it never blocks a move.
    /// </summary>
    public static Dictionary<(int Track, int Staff), NewTuning> PlanRetune(
        Score score, PitchSettings settings, int semitones, IReadOnlySet<int> unsavedTracks, List<string> warnings)
    {
        var tunings = new Dictionary<(int Track, int Staff), NewTuning>();
        var rule = settings.Retune == RetuneTarget.Off ? null : TrackRule.Parse(settings.RetuneTracks);
        _ = Tunings.TryParseCustom(settings.CustomTuning, out int[] custom, out _);
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            var track = score.Tracks[trackIndex];
            var staves = track.Staves.Select((staff, index) => (Staff: staff, Index: index))
                .Where(entry => entry.Staff.IsStringed && !entry.Staff.IsPercussion)
                .ToList();
            // Same frets moves the strings of every tab track (keys and vocals written as tab too), so each move fits.
            bool isNamed = rule?.Matches(track) == true;
            bool goesWithSong = semitones != 0 && !isNamed && !InstrumentFamilies.PlaysOnStrings(track);
            bool isShifted = settings.Retune == RetuneTarget.SameFrets || goesWithSong;
            bool chosen = isShifted || isNamed;
            // A track without tab notes (keys written as plain notes) has nothing to keep on its strings.
            bool hasTabNotes = staves.Count > 0 && Building.ScoreFacts.AllBeats(track).Any(beat => beat.Notes.Any(note => note.IsStringed));
            if (track.IsPercussion || unsavedTracks.Contains(trackIndex) || !chosen || !hasTabNotes)
            {
                continue;
            }

            bool isBass = Tunings.IsBass(track);
            foreach (var (staff, staffIndex) in staves)
            {
                // Only a track with two tab staves has to say which one is meant.
                string shownName = ShownTrackNames.Of(track);
                string name = staves.Count > 1 ? $"{shownName}, staff {staffIndex + 1}" : shownName;
                int[]? target = isShifted
                    ? Tunings.LowToHigh(staff).Select(pitch => pitch + semitones).ToArray()
                    : Tunings.TargetFor(settings.Retune, staff.Tuning.Count, isBass, custom, Tunings.LowToHigh(staff).Max());
                if (target == null)
                {
                    warnings.Add($"{name} {UnchangedNote.LeftAsItIs}: {Tunings.WhyNoTuningFor(settings.Retune, custom, staff.Tuning.Count)}");
                    continue;
                }

                if (!isShifted && target.SequenceEqual(Tunings.LowToHigh(staff)))
                {
                    AddAlreadyTuned(warnings, Tunings.RetuneName(target, isBass), name);
                }

                tunings[(trackIndex, staffIndex)] = new NewTuning(target, Tunings.NameOf(target, isBass)) { GoesWithSong = goesWithSong };
            }
        }

        return tunings;
    }

    private static void AddAlreadyTuned(List<string> warnings, string tuningName, string trackName) =>
        warnings.Add($"Already in {(tuningName == "Standard" ? "standard" : tuningName)} tuning ({trackName})");
}
