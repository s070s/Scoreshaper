using AlphaTab.Model;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Fix-ups after bars were taken out of their song: tempo and sound carry-over, ties across gaps, moved section markers,
/// pickup bar, and broken repeat blocks / alternate endings (closed by removing the broken signs, with a note).
/// </summary>
public static class PartFixer
{
    private const string PickupAsFullBar =
        "The pickup bar comes again here as a full bar, because no time signature can show its length. " +
        "To keep it short, change the pickup in the Editor to whole sixteenths and process the song again.";

    public static void Apply(
        Score part, IReadOnlyList<int> sourceBars, IReadOnlyList<int> trackIndexes, BarPool pool, bool removeRepeatSigns,
        List<string> warnings, bool isSpeedUp = false, IReadOnlyList<int>? songBars = null)
    {
        double partTempo = -1;
        bool changedBarLengths = false;
        var partSounds = trackIndexes.Select(_ => new Dictionary<AutomationType, double>()).ToList();
        for (int position = 0; position < sourceBars.Count; position++)
        {
            var masterBar = part.MasterBars[position];
            bool startsAfterGap = StartsAfterGap(sourceBars, position);
            if (startsAfterGap)
            {
                CarryTempo(masterBar, pool.BarInfos[sourceBars[position]], partTempo);
                ClearTiesAcrossGap(part, position);
                MoveMarkerFromRemovedBars(masterBar, sourceBars, position, pool);
            }

            for (int partTrack = 0; partTrack < trackIndexes.Count; partTrack++)
            {
                var sourceSounds = pool.SoundsAtBarStart[trackIndexes[partTrack]][sourceBars[position]];
                SoundCarrier.CarryIntoBar(part.Tracks[partTrack], position, startsAfterGap, sourceSounds, partSounds[partTrack]);
            }

            partTempo = CurrentTempo(masterBar, partTempo);
            bool isSongPickup = position == 0 && sourceBars[0] == 0;
            if (masterBar.IsAnacrusis && !isSongPickup)
            {
                GiveRealLength(masterBar, pool.PickupLengths[sourceBars[position]], warnings);
                changedBarLengths = true;
            }
        }

        if (changedBarLengths)
        {
            // alphaTab counts where a bar starts when the bar is added, so the later starts are counted again.
            Editing.BarLayout.SetStarts(part);
        }

        MendPedals(part, sourceBars, trackIndexes, pool);

        // A tie out of the last bar would point into the song the bars came from, and the MIDI writer would hold it past the end.
        ClearTiesAcrossGap(part, sourceBars.Count);
        DropTiesWithoutTheirNote(part, sourceBars);
        GapLinks.TakeOff(part, sourceBars, pool);

        FixInvalidKeySignatures(part, warnings);
        JumpFixer.Apply(part, sourceBars, pool, removeRepeatSigns, isSpeedUp, songBars, warnings);
        if (removeRepeatSigns)
        {
            RemoveAllRepeatSigns(part);
            return;
        }

        RepeatFixer.CloseBrokenRepeats(part, sourceBars, pool, warnings);
    }

    /// <summary>A pedal that goes on over a gap, or starts or ends in bars that are not in the part, gets its marks at the gap, the part's start and its end.</summary>
    private static void MendPedals(Score part, IReadOnlyList<int> sourceBars, IReadOnlyList<int> trackIndexes, BarPool pool)
    {
        for (int position = 0; position <= sourceBars.Count; position++)
        {
            if (position == sourceBars.Count || StartsAfterGap(sourceBars, position))
            {
                MendPedalsAt(part, position, sourceBars, trackIndexes, pool);
            }
        }
    }

    private static void MendPedalsAt(Score part, int position, IReadOnlyList<int> sourceBars, IReadOnlyList<int> trackIndexes, BarPool pool)
    {
        // The song bars on the two sides of the cut: the one after the bar before it, and the one that now follows.
        int cutFrom = position > 0 ? sourceBars[position - 1] + 1 : 0;
        int? cutTo = position < sourceBars.Count ? sourceBars[position] : null;
        for (int partTrack = 0; partTrack < trackIndexes.Count; partTrack++)
        {
            var staves = part.Tracks[partTrack].Staves;
            for (int staff = 0; staff < staves.Count; staff++)
            {
                var isDown = pool.PedalDownAtBarStarts[trackIndexes[partTrack]][staff];
                var lifts = pool.PedalLiftsInBars[trackIndexes[partTrack]][staff];
                bool wasLifted = cutTo > cutFrom && lifts.AsSpan(cutFrom, cutTo.Value - cutFrom).Contains(true);
                var before = position > 0 ? staves[staff].Bars[position - 1] : null;
                var after = cutTo is null ? null : staves[staff].Bars[position];
                Editing.PedalCuts.Mend(before, after, isDown[cutFrom], cutTo is { } next && isDown[next], wasLifted);
            }
        }
    }

    /// <summary>
    /// A pickup is as long as its notes only while it is marked as one, which only the file's first bar can be. Anywhere
    /// else it gets the time signature of its length, or it would be a full bar with silence after its notes.
    /// </summary>
    private static void GiveRealLength(MasterBar masterBar, double pickupTicks, List<string> warnings)
    {
        masterBar.IsAnacrusis = false;
        if (pickupTicks == masterBar.CalculateDuration())
        {
            return;
        }

        var signature = BeatChunker.TimeSignatureFor((int)Math.Round(pickupTicks), (int)masterBar.TimeSignatureDenominator);
        if (signature is null)
        {
            if (!warnings.Contains(PickupAsFullBar))
            {
                warnings.Add(PickupAsFullBar);
            }

            return;
        }

        masterBar.TimeSignatureNumerator = signature.Value.Numerator;
        masterBar.TimeSignatureDenominator = signature.Value.Denominator;
        masterBar.TimeSignatureCommon = false;
        masterBar.BeamingRules = null;
    }

    /// <summary>
    /// Writes the tempo in effect at the bar's start, unless the bar sets its own tempo right at its start. A bar inside a gradual tempo change gets a
    /// gradual mark, so the change goes on to its end.
    /// </summary>
    private static void CarryTempo(MasterBar masterBar, Music.BarInfo source, double partTempo)
    {
        bool setsTempoAtStart = Music.BarInfoReader.TempoSetAtStart(masterBar) != null;
        if (setsTempoAtStart || (source.Tempo == partTempo && !source.IsTempoGradual))
        {
            return;
        }

        // Inserted first so a tempo change later in the bar still follows it.
        masterBar.TempoAutomations.Insert(0, new Automation
        {
            Type = AutomationType.Tempo,
            Value = source.Tempo,
            RatioPosition = 0,
            IsLinear = source.IsTempoGradual,
        });
    }

    private static double CurrentTempo(MasterBar masterBar, double partTempo) => Music.BarInfoReader.TempoAtEnd(masterBar) ?? partTempo;

    /// <summary>Ties into a bar that is no longer next to it are cleared on both sides (position may be the part's end).</summary>
    private static void ClearTiesAcrossGap(Score part, int position)
    {
        foreach (var track in part.Tracks)
        {
            foreach (var staff in track.Staves)
            {
                if (position < staff.Bars.Count)
                {
                    ClearTieDestinations(staff.Bars[position]);
                }

                if (position > 0)
                {
                    ClearTieOrigins(staff.Bars[position - 1]);
                }
            }
        }
    }

    /// <summary>Drops every tie in the bar whose string had no note earlier in the bar (the bar before it is another).</summary>
    internal static void ClearTieDestinations(Bar bar)
    {
        foreach (var voice in bar.Voices)
        {
            DropTiesWithoutTheirNote(voice, []);
        }
    }

    internal static bool StartsAfterGap(IReadOnlyList<int> sourceBars, int position) =>
        position == 0 || sourceBars[position] != sourceBars[position - 1] + 1;

    /// <summary>
    /// alphaTab ties a tied note to the last note before it on the same string, even one before a gap, and gives it
    /// that note's fret. A tie is kept only when its string had a note in the same voice since the last gap.
    /// </summary>
    private static void DropTiesWithoutTheirNote(Score part, IReadOnlyList<int> sourceBars)
    {
        foreach (var staff in part.Tracks.SelectMany(track => track.Staves))
        {
            var playedLinesPerVoice = new List<HashSet<int>>();
            for (int position = 0; position < sourceBars.Count; position++)
            {
                if (StartsAfterGap(sourceBars, position))
                {
                    playedLinesPerVoice.Clear();
                }

                var voices = staff.Bars[position].Voices;
                for (int voiceIndex = 0; voiceIndex < voices.Count; voiceIndex++)
                {
                    if (voiceIndex == playedLinesPerVoice.Count)
                    {
                        playedLinesPerVoice.Add([]);
                    }

                    DropTiesWithoutTheirNote(voices[voiceIndex], playedLinesPerVoice[voiceIndex]);
                }
            }
        }
    }

    /// <summary>Walks the voice's notes in order; a tied note whose line is not in playedLines loses its tie.</summary>
    private static void DropTiesWithoutTheirNote(Voice voice, HashSet<int> playedLines)
    {
        foreach (var note in voice.Beats.SelectMany(beat => beat.Notes))
        {
            int line = NoteLine(note);
            if (note.IsTieDestination && !playedLines.Contains(line))
            {
                // The note before is out of reach of the player, but not yet of the program.
                var sound = Editing.HeldBend.Read(note);
                note.IsTieDestination = false;
                note.TieOrigin = null;
                Editing.HeldBend.Strike(note, sound);
            }

            playedLines.Add(line);
        }
    }

    /// <summary>The string a note is on; a note without a string (drums, keys) goes by its pitch, kept apart by sign.</summary>
    internal static int NoteLine(Note note) => note.IsStringed ? (int)note.String : -1 - (int)note.RealValue;

    private static void ClearTieOrigins(Bar bar)
    {
        foreach (var voice in bar.Voices)
        {
            if (voice.Beats.Count == 0)
            {
                continue;
            }

            var lastBeat = voice.Beats[voice.Beats.Count - 1];
            // A slur to the next beat (Guitar Pro "legato") would point into the song too; alphaTab cannot draw it.
            lastBeat.IsLegatoOrigin = false;
            foreach (var note in lastBeat.Notes)
            {
                if (note.TieDestination is not null)
                {
                    // The exact length stands for the whole tie, and its held part is not here.
                    Editing.NoteLength.ForgetExactLength(Editing.SkipRules.FirstOfTie(note));
                }

                note.TieDestination = null;
            }
        }
    }

    /// <summary>
    /// A section marker on a removed bar moves to the next kept bar. A part that starts inside a section starts with
    /// that section's marker, so a marker on left-out bars before the part (or the section the part starts in) is kept.
    /// </summary>
    private static void MoveMarkerFromRemovedBars(MasterBar masterBar, IReadOnlyList<int> sourceBars, int position, BarPool pool)
    {
        if (masterBar.Section != null)
        {
            return;
        }

        int firstRemoved = position == 0 ? 0 : sourceBars[position - 1] + 1;
        int lastRemoved = sourceBars[position] - 1;
        for (int barIndex = lastRemoved; barIndex >= firstRemoved; barIndex--)
        {
            var section = pool.Sections[barIndex];
            if (section != null)
            {
                masterBar.Section = new Section { Marker = section.Marker, Text = section.Text };
                return;
            }
        }
    }

    /// <summary>
    /// Some old files store a key outside 7 flats..7 sharps; the Guitar Pro writer cannot spell notes in such a key,
    /// so it becomes C major (sound is unchanged; only the written accidentals differ).
    /// </summary>
    private static void FixInvalidKeySignatures(Score part, List<string> warnings)
    {
        const int MostAccidentals = 7;
        bool changed = false;
        foreach (var masterBar in part.MasterBars)
        {
            if (Math.Abs((int)masterBar.KeySignature) > MostAccidentals)
            {
                masterBar.KeySignature = KeySignature.C;
                changed = true;
            }
        }

        foreach (var bar in ScoreFacts.AllBars(part))
        {
            if (Math.Abs((int)bar.KeySignature) > MostAccidentals)
            {
                bar.KeySignature = KeySignature.C;
                changed = true;
            }
        }

        if (changed)
        {
            warnings.Add("An invalid key signature was replaced by C major.");
        }
    }

    private static void RemoveAllRepeatSigns(Score part)
    {
        foreach (var masterBar in part.MasterBars)
        {
            masterBar.IsRepeatStart = false;
            masterBar.RepeatCount = 0;
            masterBar.AlternateEndings = 0;
        }
    }
}

/// <summary>Keeps only complete repeat blocks inside a part; broken signs are removed, and one note says so.</summary>
public static class RepeatFixer
{
    /// <summary>What was taken off the part's signs, for the part's one note.</summary>
    private sealed class Removal
    {
        public bool RemovedSign { get; set; }

        public bool LeftOutBars { get; set; }
    }

    public static void CloseBrokenRepeats(Score part, IReadOnlyList<int> sourceBars, BarPool pool, List<string> warnings)
    {
        var bars = part.MasterBars;
        var removal = new Removal();
        var insideValidRepeat = new bool[bars.Count];
        var keptStarts = CloseRepeatEnds(bars, sourceBars, pool, insideValidRepeat, removal);
        RemoveUnclosedStarts(bars, sourceBars, pool, keptStarts, removal);
        RemoveStrayAlternateEndings(bars, insideValidRepeat, sourceBars, removal);
        if (removal.RemovedSign)
        {
            warnings.Add(removal.LeftOutBars ? InformationNote.RepeatBarsLeftOut : InformationNote.RepeatCut);
        }
    }

    /// <summary>
    /// Keeps each repeat end whose repeat is in the part without a gap. A repeat without a start sign gets one, because
    /// the player would go back to the first bar of the file; a whole song in its own order stays as it is.
    /// </summary>
    /// <returns>The part positions where a kept repeat begins.</returns>
    private static HashSet<int> CloseRepeatEnds(
        IList<MasterBar> bars, IReadOnlyList<int> sourceBars, BarPool pool, bool[] insideValidRepeat, Removal removal)
    {
        bool isWholeSong = sourceBars.Count == pool.BarCount && sourceBars.SequenceEqual(Enumerable.Range(0, pool.BarCount));
        var keptStarts = new HashSet<int>();
        var earlierSourceBars = new HashSet<int>();
        int firstPositionAfterGap = 0;
        for (int position = 0; position < bars.Count; position++)
        {
            firstPositionAfterGap = PartFixer.StartsAfterGap(sourceBars, position) ? position : firstPositionAfterGap;
            earlierSourceBars.Add(sourceBars[position]);
            if (!bars[position].IsRepeatEnd)
            {
                continue;
            }

            int songStart = pool.RepeatStarts[sourceBars[position]];
            int start = position - (sourceBars[position] - songStart);
            if (start < firstPositionAfterGap)
            {
                bars[position].RepeatCount = 0;
                removal.RemovedSign = true;
                removal.LeftOutBars |= earlierSourceBars.Contains(songStart);
                continue;
            }

            MarkRange(insideValidRepeat, start, position);
            keptStarts.Add(start);
            if (!isWholeSong && start > 0)
            {
                bars[start].IsRepeatStart = true;
            }
        }

        return keptStarts;
    }

    /// <summary>A start the song itself never closes changes nothing when it goes, so it gets no note.</summary>
    private static void RemoveUnclosedStarts(
        IList<MasterBar> bars, IReadOnlyList<int> sourceBars, BarPool pool, HashSet<int> keptStarts, Removal removal)
    {
        for (int position = 0; position < bars.Count; position++)
        {
            if (!bars[position].IsRepeatStart || keptStarts.Contains(position))
            {
                continue;
            }

            bars[position].IsRepeatStart = false;
            removal.RemovedSign |= pool.ClosedRepeatStarts.Contains(sourceBars[position]);
        }
    }

    private static void MarkRange(bool[] marks, int from, int to)
    {
        for (int position = from; position <= to; position++)
        {
            marks[position] = true;
        }
    }

    /// <summary>Alternate endings stay only inside a complete repeat or directly after one.</summary>
    private static void RemoveStrayAlternateEndings(
        IList<MasterBar> bars, bool[] insideValidRepeat, IReadOnlyList<int> sourceBars, Removal removal)
    {
        for (int position = 0; position < bars.Count; position++)
        {
            if (bars[position].AlternateEndings == 0)
            {
                continue;
            }

            bool follows = position > 0
                && (insideValidRepeat[position - 1] || bars[position - 1].AlternateEndings != 0)
                && sourceBars[position] == sourceBars[position - 1] + 1;
            if (insideValidRepeat[position] || follows)
            {
                insideValidRepeat[position] = true;
                continue;
            }

            bars[position].AlternateEndings = 0;
            removal.RemovedSign = true;
        }
    }
}
