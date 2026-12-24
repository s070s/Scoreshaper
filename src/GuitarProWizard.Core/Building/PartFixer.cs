using AlphaTab.Model;
using RepeatBlock = GuitarProWizard.Core.Analysis.RepeatBlock;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Fix-ups after bars were taken out of their song: tempo and sound carry-over, ties across gaps, moved section markers,
/// pickup bar, and broken repeat blocks / alternate endings (closed by removing the broken signs, with a warning).
/// </summary>
public static class PartFixer
{
    public static void Apply(
        Score part, IReadOnlyList<int> sourceBars, IReadOnlyList<int> trackIndexes, BarPool pool, bool removeRepeatSigns,
        List<string> warnings)
    {
        double partTempo = -1;
        var partSounds = trackIndexes.Select(_ => new Dictionary<AutomationType, double>()).ToList();
        for (int position = 0; position < sourceBars.Count; position++)
        {
            var masterBar = part.MasterBars[position];
            bool startsAfterGap = StartsAfterGap(sourceBars, position);
            if (startsAfterGap)
            {
                CarryTempo(masterBar, pool.BarInfos[sourceBars[position]].Tempo, partTempo);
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
            if (!isSongPickup)
            {
                masterBar.IsAnacrusis = false;
            }
        }

        // A tie out of the last bar would point into the song the bars came from, and the MIDI writer would hold it past the end.
        ClearTiesAcrossGap(part, sourceBars.Count);
        DropTiesWithoutTheirNote(part, sourceBars);

        FixInvalidKeySignatures(part, warnings);
        if (removeRepeatSigns)
        {
            RemoveAllRepeatSigns(part);
            return;
        }

        RepeatFixer.CloseBrokenRepeats(part, sourceBars, pool.RepeatBlocks, warnings);
    }

    /// <summary>Writes the tempo in effect at the bar's start, unless the bar sets its own tempo right at its start.</summary>
    private static void CarryTempo(MasterBar masterBar, double tempoAtStart, double partTempo)
    {
        bool setsTempoAtStart = Music.BarInfoReader.TempoSetAtStart(masterBar) != null;
        if (setsTempoAtStart || tempoAtStart == partTempo)
        {
            return;
        }

        // Inserted first so a tempo change later in the bar still follows it.
        masterBar.TempoAutomations.Insert(0, new Automation
        {
            Type = AutomationType.Tempo,
            Value = tempoAtStart,
            RatioPosition = 0,
            IsLinear = false,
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
                note.IsTieDestination = false;
                note.TieOrigin = null;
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

/// <summary>Keeps only complete repeat blocks inside a part; broken signs are removed with a warning.</summary>
public static class RepeatFixer
{
    /// <param name="songBlocks">The song's repeat blocks (RepeatBlockFinder), which say where each repeat really starts.</param>
    public static void CloseBrokenRepeats(
        Score part, IReadOnlyList<int> sourceBars, IReadOnlyList<RepeatBlock> songBlocks, List<string> warnings)
    {
        var bars = part.MasterBars;
        var insideValidRepeat = new bool[bars.Count];
        int openStart = -1;
        for (int position = 0; position < bars.Count; position++)
        {
            var masterBar = bars[position];
            if (masterBar.IsRepeatStart)
            {
                RemoveUnclosedStart(bars, openStart, warnings);
                openStart = position;
            }

            if (!masterBar.IsRepeatEnd)
            {
                continue;
            }

            int blockStart = openStart >= 0 ? openStart : SongBlockStartInPart(position, sourceBars, songBlocks);
            if (blockStart < 0 || HasGap(sourceBars, blockStart, position))
            {
                masterBar.RepeatCount = 0;
                RemoveUnclosedStart(bars, openStart, warnings);
                warnings.Add($"Repeat end at bar {sourceBars[position] + 1} had no matching start in this part; repeat sign removed.");
            }
            else
            {
                MarkRange(insideValidRepeat, blockStart, position);
            }

            openStart = -1;
        }

        RemoveUnclosedStart(bars, openStart, warnings);
        RemoveStrayAlternateEndings(bars, insideValidRepeat, sourceBars, warnings);
    }

    /// <summary>
    /// A repeat end without a start sign in the part: the part position of the bar where the song's repeat block really
    /// starts (the song start, after the previous block, or the block an alternate ending belongs to). -1 = not in the part.
    /// </summary>
    private static int SongBlockStartInPart(int position, IReadOnlyList<int> sourceBars, IReadOnlyList<RepeatBlock> songBlocks)
    {
        int sourceBar = sourceBars[position];
        var block = songBlocks.FirstOrDefault(candidate => candidate.StartBar <= sourceBar && sourceBar <= candidate.EndBar);
        if (block == null)
        {
            return -1;
        }

        for (int candidate = position; candidate >= 0; candidate--)
        {
            if (sourceBars[candidate] == block.StartBar)
            {
                return candidate;
            }
        }

        return -1;
    }

    private static bool HasGap(IReadOnlyList<int> sourceBars, int from, int to)
    {
        for (int position = from + 1; position <= to; position++)
        {
            if (sourceBars[position] != sourceBars[position - 1] + 1)
            {
                return true;
            }
        }

        return false;
    }

    private static void MarkRange(bool[] marks, int from, int to)
    {
        for (int position = from; position <= to; position++)
        {
            marks[position] = true;
        }
    }

    private static void RemoveUnclosedStart(IList<MasterBar> bars, int openStart, List<string> warnings)
    {
        if (openStart < 0 || !bars[openStart].IsRepeatStart)
        {
            return;
        }

        bars[openStart].IsRepeatStart = false;
        warnings.Add($"Repeat start in part bar {openStart + 1} had no end in this part; repeat sign removed.");
    }

    /// <summary>Alternate endings stay only inside a complete repeat or directly after one.</summary>
    private static void RemoveStrayAlternateEndings(
        IList<MasterBar> bars, bool[] insideValidRepeat, IReadOnlyList<int> sourceBars, List<string> warnings)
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
            warnings.Add($"Alternate ending at bar {sourceBars[position] + 1} lost its repeat in this part; ending removed.");
        }
    }
}
