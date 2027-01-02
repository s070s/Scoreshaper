using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Music;

/// <summary>Turns alphaTab tracks into plain note lists per bar (bar fingerprints) for analysis and matching.</summary>
public static class MusicReader
{
    /// <summary>Ends the Technique of a note tied to a note before it in the same bar that does not last up to it.</summary>
    public const string TiedMark = "tie;";

    private const string LoudnessMark = "dyn";
    private const char MarkEnd = ';';
    // Tick values are cut to whole numbers, so a tuplet's note can end one tick beside the next one.
    private const int RoundingTicks = 1;

    /// <summary>Ends the Technique of a note held over from the bar before; a part that is cut there strikes it.</summary>
    public const string HeldOverMark = "held;";

    // Drum list ids 34 and 40 only name another sound number of a plain snare hit.
    private static readonly int[] PlainSnareIds = [34, 40];

    /// <param name="countsDrumPairsAsOne">For whole songs only: the two kick and the two snare numbers count as one drum where a track uses just one of them.</param>
    public static SongMusic Read(Score score, IReadOnlyList<int> trackIndexes, CompareMode compareMode, bool countsDrumPairsAsOne = false)
    {
        int barCount = score.MasterBars.Count;
        var tracks = new List<TrackMusic>();
        foreach (int trackIndex in trackIndexes)
        {
            var track = score.Tracks[trackIndex];
            Func<Note, int> pitchOf = countsDrumPairsAsOne ? DrumSounds.WholeSongPitchOf(track) : SoundingPitch;
            var bars = new List<BarMusic>(barCount);
            for (int barIndex = 0; barIndex < barCount; barIndex++)
            {
                bars.Add(ReadBar(track, barIndex, compareMode, pitchOf));
            }

            tracks.Add(new TrackMusic
            {
                TrackIndex = trackIndex,
                Name = track.Name ?? "",
                IsDrums = track.IsPercussion,
                Bars = bars,
            });
        }

        var meters = score.MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)).ToList();
        return new SongMusic { Tracks = tracks, BarCount = barCount, Meters = meters };
    }

    private static BarMusic ReadBar(Track track, int barIndex, CompareMode compareMode, Func<Note, int> pitchOf)
    {
        var notes = new List<NoteEvent>();
        foreach (var staff in track.Staves)
        {
            if (barIndex >= staff.Bars.Count)
            {
                continue;
            }

            // A bar marked "repeat the previous bar" sounds like that bar, so it is neither empty nor different.
            foreach (var voice in SimileWriter.PlayedBar(staff.Bars[barIndex]).Voices)
            {
                AddVoiceNotes(voice, compareMode, pitchOf, notes);
            }
        }

        // A full order, so two voices with the same note give the same list whichever comes first.
        notes.Sort(CompareNotes);
        return new BarMusic(notes);
    }

    private static int CompareNotes(NoteEvent left, NoteEvent right)
    {
        int order = (left.Start, left.Pitch, left.Duration).CompareTo((right.Start, right.Pitch, right.Duration));
        return order != 0 ? order : string.CompareOrdinal(left.Technique, right.Technique);
    }

    private static void AddVoiceNotes(Voice voice, CompareMode compareMode, Func<Note, int> pitchOf, List<NoteEvent> notes)
    {
        // For each string (or pitch) of this voice: where its last note stands in the list.
        var lastOnLine = new Dictionary<int, int>();
        foreach (var beat in voice.Beats)
        {
            if (beat.IsRest)
            {
                continue;
            }

            var (start, duration) = SoundedTiming.Of(beat);
            foreach (var note in beat.Notes)
            {
                string technique = compareMode == CompareMode.Exact ? DescribeTechnique(beat, note) : "";
                int line = PartFixer.NoteLine(note);
                bool playedInThisBar = lastOnLine.TryGetValue(line, out int held);
                if (note.IsTieDestination && playedInThisBar && LastsUpTo(notes[held], start))
                {
                    notes[held] = HeldOn(notes[held], start + duration, technique);
                    continue;
                }

                string tie = TieText(note, playedInThisBar);
                lastOnLine[line] = notes.Count;
                // The fret under an x is a number nobody sees or hears, so it is no pitch. A drum keeps its sound.
                int pitch = note.IsDead && !note.IsPercussion ? NoteEvent.MutedPitch : pitchOf(note);
                notes.Add(new NoteEvent(start, duration, pitch, technique + tie));
            }
        }
    }

    private static bool LastsUpTo(NoteEvent earlier, int start) => Math.Abs(earlier.Start + earlier.Duration - start) <= RoundingTicks;

    /// <summary>
    /// The one long note of a note and the tie that holds it up to <paramref name="end"/>. A mark that only the held part
    /// has is added; the held part is not struck, so its loudness is not heard.
    /// </summary>
    private static NoteEvent HeldOn(NoteEvent earlier, int end, string heldTechnique)
    {
        var known = earlier.Technique.Split(MarkEnd);
        var added = heldTechnique.Split(MarkEnd, StringSplitOptions.RemoveEmptyEntries)
            .Where(mark => !mark.StartsWith(LoudnessMark, StringComparison.Ordinal) && !known.Contains(mark))
            .Select(mark => mark + MarkEnd);
        return earlier with { Duration = end - earlier.Start, Technique = earlier.Technique + string.Concat(added) };
    }

    /// <summary>A held note and a struck one are different rhythm, in every compare mode.</summary>
    private static string TieText(Note note, bool playedInThisBar)
    {
        if (!note.IsTieDestination)
        {
            return "";
        }

        return playedInThisBar ? TiedMark : HeldOverMark;
    }

    /// <summary>
    /// Sounding MIDI pitch; drums use their drum sound number (General MIDI). Newer files store a drum note as an index
    /// into the track's drum list, older ones store the sound number itself; both give the sound number here.
    /// </summary>
    public static int SoundingPitch(Note note)
    {
        if (!note.IsPercussion)
        {
            return (int)note.RealValue;
        }

        int index = (int)note.PercussionArticulation;
        var articulations = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        bool isListIndex = index >= 0 && index < articulations.Count;
        return isListIndex ? (int)articulations[index].OutputMidiNumber : index;
    }

    /// <summary>
    /// The note a tie starts from. A tied note only holds that note on, so it sounds at the first note's pitch even when
    /// a file gives it another fret.
    /// </summary>
    public static Note TieStart(Note note)
    {
        var start = note;
        var seen = new HashSet<Note>();
        while (start.IsTieDestination && start.TieOrigin != null && IsOnOneString(start, start.TieOrigin) && seen.Add(start))
        {
            start = start.TieOrigin;
        }

        return start;
    }

    /// <summary>A tie holds a note on its string; some files tie notes on two strings, which is not a real tie.</summary>
    internal static bool IsOnOneString(Note note, Note origin) => !note.IsStringed || !origin.IsStringed || note.String == origin.String;

    private static string DescribeTechnique(Beat beat, Note note)
    {
        var text = new StringBuilder();
        DescribeNote(note, text);
        DescribeBeat(beat, text);
        if (note.IsPalmMute || beat.IsPalmMute) text.Append("palm;");
        if (note.IsLetRing || beat.IsLetRing) text.Append("ring;");
        if (note.Vibrato == VibratoType.Slight || beat.Vibrato == VibratoType.Slight) text.Append("vib;");
        if (note.Vibrato == VibratoType.Wide || beat.Vibrato == VibratoType.Wide) text.Append("widevib;");
        DescribeDrumStrike(note, text);
        text.Append(LoudnessMark).Append((int)note.Dynamics).Append(MarkEnd);
        return text.ToString();
    }

    private static void DescribeNote(Note note, StringBuilder text)
    {
        if (note.HasBend) text.Append("bend").Append((int)note.BendType).Append(PointsText(note.BendPoints)).Append(';');
        if (note.SlideInType != SlideInType.None) text.Append("slidein").Append((int)note.SlideInType).Append(';');
        if (note.SlideOutType != SlideOutType.None) text.Append("slideout").Append((int)note.SlideOutType).Append(';');
        if (note.IsHammerPullOrigin) text.Append("hammer;");
        if (note.IsHarmonic) text.Append("harm").Append((int)note.HarmonicType).Append(';');
        if (note.IsGhost) text.Append("ghost;");
        if (note.IsDead) text.Append("dead;");
        if (note.Accentuated != AccentuationType.None) text.Append("acc").Append((int)note.Accentuated).Append(';');
        if (note.IsStaccato) text.Append("stacc;");
        if (note.IsLeftHandTapped) text.Append("lefttap;");
        if (note.Ornament != NoteOrnament.None) text.Append("orn").Append((int)note.Ornament).Append(';');
        // The trill note is counted from the note itself, so a moved copy still matches.
        if (note.IsTrill) text.Append(CultureInfo.InvariantCulture, $"trill{note.TrillValue - note.RealValue}/{(int)note.TrillSpeed};");
    }

    private static void DescribeBeat(Beat beat, StringBuilder text)
    {
        if (beat.HasWhammyBar) text.Append("whammy").Append(PointsText(beat.WhammyBarPoints)).Append(';');
        if (beat.TremoloPicking is { } tremolo) text.Append("trem").Append((int)tremolo.Marks).Append('/').Append((int)tremolo.Style).Append(';');
        if (beat.Tap) text.Append("tap;");
        if (beat.Slap) text.Append("slap;");
        if (beat.Pop) text.Append("pop;");
        if (beat.BrushType != BrushType.None) text.Append("brush").Append((int)beat.BrushType).Append(';');
        if (beat.PickStroke != PickStroke.None) text.Append("pick").Append((int)beat.PickStroke).Append(';');
        if (beat.Fade != FadeType.None) text.Append("fade").Append((int)beat.Fade).Append(';');
        if (beat.WahPedal != WahPedal.None) text.Append("wah").Append((int)beat.WahPedal).Append(';');
        if (beat.Rasgueado != Rasgueado.None) text.Append("rasg").Append((int)beat.Rasgueado).Append(';');
        if (beat.Golpe != GolpeType.None) text.Append("golpe").Append((int)beat.Golpe).Append(';');
        if (beat.Crescendo != CrescendoType.None) text.Append("cresc").Append((int)beat.Crescendo).Append(';');
    }

    private static string PointsText(IList<BendPoint>? points) => points == null
        ? ""
        : string.Concat(points.Select(point => string.Create(CultureInfo.InvariantCulture, $"[{point.Offset}:{point.Value}]")));

    /// <summary>A half-open hi-hat, a rim shot or a choked crash has the sound number of the plain drum but another id.</summary>
    private static void DescribeDrumStrike(Note note, StringBuilder text)
    {
        if (!note.IsPercussion)
        {
            return;
        }

        var articulations = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int index = (int)note.PercussionArticulation;
        if (index < 0 || index >= articulations.Count)
        {
            return;
        }

        int id = (int)articulations[index].Id;
        if (id != (int)articulations[index].OutputMidiNumber && !PlainSnareIds.Contains(id))
        {
            text.Append("hit").Append(id).Append(';');
        }
    }
}
