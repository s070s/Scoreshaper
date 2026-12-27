using System.Globalization;
using System.Text;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Midi;

/// <summary>The chords of one written track, voice by voice, after the strings were chosen and unknown drum sounds removed.</summary>
public sealed record WrittenTrack(List<List<Chord>> Voices, bool IsDrums, bool IsFretted);

/// <summary>
/// Writes a <see cref="MidiSong"/> as alphaTex, alphaTab's text format for music. alphaTab then builds a proper song
/// from it (ties, drum sounds, tunings), so the rest of the app treats it like any Guitar Pro file.
/// </summary>
public static class MidiToAlphaTex
{
    // General MIDI drum sounds alphaTab can write (Acoustic Bass Drum to Open Triangle).
    internal const int LowestDrumSound = 35;
    internal const int HighestDrumSound = 81;

    // C0. The keys below it play no note on any instrument (sound libraries switch the playing style with them), and alphaTex cannot write them.
    private const int LowestPlayedPitch = 12;
    // Notes that start no further apart than this are meant as one chord (a strum, uneven playing).
    private const int StrumMilliseconds = 15;

    // In a single line a gap shorter than this, or than this share of a beat when that is longer, is no pause.
    private const double ShortGapSeconds = 0.08;
    private const int ShortGapsInABeat = 8;

    // A setting such as \tuning or \tempo would read a following "(chord)" as more of its own values, so every bar starts
    // with a duration marker after its settings (settings must come before it). Every beat carries its own length anyway.
    private const string BarContentStart = ":4 ";

    // A song may end with silent bars; an end mark far behind the last note adds no more than this.
    private const int MostSilentBarsAtTheEnd = 100;
    // Bars, their length and the tracks multiply: above this a tiny damaged file would fill the memory with rests.
    private const int MostWholeNotes = 1_000_000;
    private const int StepsPerWholeNote = 4 * BarLayout.StepsPerQuarter;

    public static string Write(MidiSong song, List<string> warnings) => Write(song, warnings, out _);

    /// <summary>
    /// Writes the alphaTex; <paramref name="written"/> gets the chords of each written track (same order as the tracks), as they were written.
    /// Without <paramref name="finerPlaces"/> nothing is written finer than a 32nd note or a 16th-note triplet. With
    /// <paramref name="tuningLowestNote"/> the tuning is chosen for that note, and notes below the tuning are left out.
    /// </summary>
    public static string Write(MidiSong song, List<string> warnings, out List<WrittenTrack> written, SingleLine? singleLine = null, bool finerPlaces = true,
        int? tuningLowestNote = null)
    {
        // Before the parts are counted and the end of the song is worked out.
        bool hasSwitchKeys = LeaveOutSwitchKeys(song, warnings);
        var parts = song.Parts.Where(part => part.Notes.Count > 0).ToList();
        if (parts.Count == 0)
        {
            throw new InvalidDataException(hasSwitchKeys
                ? "This MIDI file has only notes below C0, where no instrument plays."
                : "This MIDI file has no notes.");
        }

        int endStep = BarLayout.StepAtOrAfter(parts.SelectMany(part => part.Notes).Max(note => note.EndTick), song.TicksPerQuarter);
        int endMarkStep = BarLayout.StepAtOrAfter(song.EndTick, song.TicksPerQuarter);
        // One spare bar: a start can be rounded up onto the end of the last bar. More for the silent bars up to the end mark.
        // The bars nothing needs are cut off below.
        int spareBars = endMarkStep > endStep ? MostSilentBarsAtTheEnd + 1 : 1;
        var bars = BarLayout.Build(song, endStep, warnings, spareBars);
        RefuseTooMuchMusic(bars, endStep, parts.Count);
        var text = new StringBuilder();
        if (song.Title.Length > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"\\title {Quote(song.Title)} ");
        }

        if (song.Artist.Length > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"\\artist {Quote(song.Artist)} ");
        }

        // Only the first tempo: MidiImporter puts every later change at its place in the finished song.
        double firstTempo = Math.Round(song.Tempos[0].BeatsPerMinute, 2);
        text.Append(CultureInfo.InvariantCulture, $"\\tempo {firstTempo} . ");
        Func<long, long, bool>? isClearlyApart = finerPlaces ? (from, to) => IsClearlyApart(song, from, to) : null;
        var tracks = new List<PreparedTrack>();
        for (int index = 0; index < parts.Count; index++)
        {
            // Time signatures belong to the whole song; writing them once, in the first track, is enough.
            var grid = RhythmGrid.Build(bars, parts[index], song.TicksPerQuarter, isClearlyApart);
            // A single line comes from a recording: its times are heard ones, so its beats take 16th places where they can.
            if (singleLine is not null && !parts[index].IsDrums)
            {
                grid = grid.WithSixteenthBeats(parts[index].Notes, song.TicksPerQuarter, tick => SecondsPerQuarter(song, tick));
            }

            var track = PrepareTrack(parts[index], grid, bars, warnings, singleLine, finerPlaces, tuningLowestNote,
                (endTick, nextStartTick) => IsShortGap(song, endTick, nextStartTick));
            WarnAboutCrowdedNotes(parts[index].Name, track.Written.Voices, song, bars, warnings);
            tracks.Add(track);
        }

        written = tracks.Select(track => track.Written).ToList();
        var neededBars = bars.Take(CountBarsToWrite(bars, written, endMarkStep)).ToList();
        for (int index = 0; index < tracks.Count; index++)
        {
            AppendTrack(text, tracks[index], neededBars, writeBarSettings: index == 0);
        }

        return text.ToString();
    }

    /// <summary>A part with its grid, strings and voices, ready to be written as text.</summary>
    private sealed record PreparedTrack(MidiPart Part, RhythmGrid Grid, Tuning Tuning, WrittenTrack Written);

    private static void RefuseTooMuchMusic(List<BarSlot> bars, int endStep, int trackCount)
    {
        long wholeNotes = bars.Where(bar => bar.Start < endStep).Sum(bar => (long)bar.Length) / StepsPerWholeNote;
        if (wholeNotes * trackCount <= MostWholeNotes)
        {
            return;
        }

        throw new InvalidDataException(
            $"This MIDI file is longer than {MostWholeNotes:N0} whole notes over all its tracks (a note probably lasts far too long), so it was not read.");
    }

    /// <summary>The bars the notes need, then the silent ones up to the end mark of the file.</summary>
    private static int CountBarsToWrite(List<BarSlot> bars, List<WrittenTrack> tracks, int endMarkStep)
    {
        int count = CountNeededBars(bars, tracks);
        int mostBars = Math.Min(bars.Count, count + MostSilentBarsAtTheEnd);
        // A silent bar counts when the end mark reaches its end; one grid step is allowed for the rounding.
        while (count < mostBars && bars[count].End <= endMarkStep + 1)
        {
            count++;
        }

        // A long bar that was cut stays whole.
        while (count < bars.Count && bars[count - 1].GoesOn)
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// The bars up to the last one that a written note needs: one starts in it, or a pitched note goes on into it. The end of a drum hit
    /// is only a written length. One bar always stays.
    /// </summary>
    private static int CountNeededBars(List<BarSlot> bars, List<WrittenTrack> tracks)
    {
        int lastStep = tracks.SelectMany(StepsThatNeedABar).DefaultIfEmpty(0).Max();
        return BarAt(bars, lastStep) + 1;
    }

    private static IEnumerable<int> StepsThatNeedABar(WrittenTrack track) =>
        track.Voices.SelectMany(voice => voice)
            .Where(chord => track.IsFretted ? chord.Places.Any(place => place is not null) : chord.Pitches.Count > 0)
            .Select(chord => track.IsDrums ? chord.Start : chord.End - 1);

    /// <summary>Takes the notes below C0 out of every pitched part, with a warning for each; true when there were any.</summary>
    private static bool LeaveOutSwitchKeys(MidiSong song, List<string> warnings)
    {
        var parts = song.Parts.Where(part => !part.IsDrums && part.Notes.Exists(IsSwitchKey)).ToList();
        if (parts.Count == 0)
        {
            return false;
        }

        // Bars up to the last switch key, only to number them; what the layout warns about is said for the song itself.
        long lastStart = parts.SelectMany(part => part.Notes).Max(note => note.StartTick);
        var bars = BarLayout.Build(song, BarLayout.StepAtOrAfter(lastStart, song.TicksPerQuarter) + 1, []);
        foreach (var part in parts)
        {
            WarnAboutSwitchKeys(part, song.TicksPerQuarter, bars, warnings);
            part.Notes.RemoveAll(IsSwitchKey);
        }

        return true;
    }

    private static bool IsSwitchKey(MidiNote note) => note.Pitch < LowestPlayedPitch;

    private static void WarnAboutSwitchKeys(MidiPart part, int ticksPerQuarter, List<BarSlot> bars, List<string> warnings)
    {
        var keys = part.Notes.Where(IsSwitchKey).ToList();
        var barsLeftOut = new SortedSet<int>(keys.Select(note => BarAt(bars, (int)(note.StartTick * BarLayout.StepsPerQuarter / ticksPerQuarter))));
        string notes = keys.Count == 1 ? "1 note below C0 was" : $"{keys.Count} notes below C0 were";
        warnings.Add($"{part.Name}: {notes} left out of {BarRanges.Describe([.. barsLeftOut])}. "
            + "No instrument plays there; sound libraries use these keys as switches.");
    }

    private static PreparedTrack PrepareTrack(MidiPart part, RhythmGrid grid, List<BarSlot> bars, List<string> warnings, SingleLine? singleLine,
        bool isMidiFile, int? tuningLowestNote, Func<long, long, bool> isShortGap)
    {
        // Only a song made from a recording is written without finer places; its note ends are heard ones and stay.
        var voices = VoiceBuilder.Build(part, grid, warnings, singleLine, lengthenShortEnds: isMidiFile, isShortGap);
        var family = part.IsDrums ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(part.Program);
        var tuning = part.IsDrums ? new Tuning([]) : TabPlanner.ChooseTuning(family, tuningLowestNote ?? part.Notes.Min(note => note.Pitch));
        var crowdedOut = new LeftOutNotes();
        var unwritable = new LeftOutNotes();
        if (tuning.IsFretted)
        {
            PlaceOnStrings(voices, tuning, bars, crowdedOut, unwritable);
        }

        if (part.IsDrums)
        {
            RemoveUnknownDrumSounds(voices, bars, unwritable);
        }

        WarnAboutLeftOutNotes(part, tuning, crowdedOut, unwritable, warnings);
        return new PreparedTrack(part, grid, tuning, new WrittenTrack(voices, part.IsDrums, tuning.IsFretted));
    }

    /// <summary>Notes left out for one reason: how many, and the bars (0-based) they were in.</summary>
    private sealed class LeftOutNotes
    {
        public int Count { get; private set; }

        public SortedSet<int> Bars { get; } = [];

        // The bar of the step is looked for only when a note was left out: it walks the bars.
        public void Add(int count, List<BarSlot> bars, int step)
        {
            if (count == 0)
            {
                return;
            }

            Count += count;
            Bars.Add(BarAt(bars, step));
        }
    }

    /// <summary>One sentence for each reason: a chord with more notes than free strings, and a note the track cannot play at all.</summary>
    private static void WarnAboutLeftOutNotes(MidiPart part, Tuning tuning, LeftOutNotes crowdedOut, LeftOutNotes unwritable, List<string> warnings)
    {
        if (crowdedOut.Count > 0)
        {
            string notes = crowdedOut.Count == 1 ? "1 note had no free string in its chord and was" : $"{crowdedOut.Count} notes had no free string in their chord and were";
            warnings.Add($"{part.Name}: {notes} left out of {BarRanges.Describe([.. crowdedOut.Bars])}.");
        }

        if (unwritable.Count > 0)
        {
            string notes = unwritable.Count == 1 ? "1 note could not be written" : $"{unwritable.Count} notes could not be written";
            string verb = unwritable.Count == 1 ? "was" : "were";
            warnings.Add($"{part.Name}: {notes} ({DescribeLimit(part, tuning)}) and {verb} left out of {BarRanges.Describe([.. unwritable.Bars])}.");
        }
    }

    private static void AppendTrack(StringBuilder text, PreparedTrack track, List<BarSlot> bars, bool writeBarSettings)
    {
        var (part, grid, tuning, written) = track;
        var voices = written.Voices;
        var family = part.IsDrums ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(part.Program);
        text.Append(CultureInfo.InvariantCulture, $"\\track {Quote(part.Name)} ");
        text.Append(part.IsDrums ? "\\instrument percussion " : $"\\instrument {part.Program} ");
        if (tuning.IsFretted)
        {
            text.Append(CultureInfo.InvariantCulture, $"\\tuning {string.Join(" ", tuning.OpenStrings.Select(NoteNames.ToName))} ");
        }

        // alphaTab names no clef for these itself: a bass would be drawn in the treble clef, and so would drums.
        text.Append(family == InstrumentFamily.Bass ? "\\clef bass " : part.IsDrums ? "\\clef neutral " : "");

        // alphaTab ignores the next "\\voice" of a track of one bar unless the first voice has one too.
        if (voices.Count > 1)
        {
            text.Append("\\voice ");
        }

        for (int voiceIndex = 0; voiceIndex < voices.Count; voiceIndex++)
        {
            if (voiceIndex > 0)
            {
                text.Append("\\voice ");
            }

            AppendVoice(text, voices[voiceIndex], bars, grid, tuning, part.IsDrums, writeBarSettings && voiceIndex == 0);
        }
    }

    /// <summary>Notes played one after the other that the grid puts on one place, where they look like a chord nobody played.</summary>
    private static void WarnAboutCrowdedNotes(string name, List<List<Chord>> voices, MidiSong song, List<BarSlot> bars, List<string> warnings)
    {
        int count = 0;
        var crowdedBars = new SortedSet<int>();
        // The held rest of a cut chord starts no note.
        foreach (var place in voices.SelectMany(voice => voice).Where(chord => !chord.IsHeldOn).GroupBy(chord => chord.Start))
        {
            var notes = place.SelectMany(chord => chord.Sources.Values).DistinctBy(note => note.Pitch).ToList();
            if (notes.Count > 1 && IsClearlyApart(song, notes.Min(note => note.StartTick), notes.Max(note => note.StartTick)))
            {
                count += notes.Count;
                crowdedBars.Add(BarAt(bars, place.Key));
            }
        }

        if (count > 0)
        {
            warnings.Add($"{name}: {count} notes in {BarRanges.Describe([.. crowdedBars])} were too fast to be written one after the other and stand on top of each other.");
        }
    }

    private static bool IsClearlyApart(MidiSong song, long fromTick, long toTick)
    {
        double beatsPerMinute = song.Tempos.Last(tempo => tempo.Tick <= fromTick).BeatsPerMinute;
        double milliseconds = (toTick - fromTick) * 60_000.0 / (beatsPerMinute * song.TicksPerQuarter);
        return milliseconds > StrumMilliseconds;
    }

    private static double SecondsPerQuarter(MidiSong song, long tick) => 60 / song.Tempos.Last(tempo => tempo.Tick <= tick).BeatsPerMinute;

    private static bool IsShortGap(MidiSong song, long endTick, long nextStartTick)
    {
        double secondsPerQuarter = SecondsPerQuarter(song, endTick);
        double gapSeconds = (nextStartTick - endTick) * secondsPerQuarter / song.TicksPerQuarter;
        return gapSeconds < Math.Max(ShortGapSeconds, secondsPerQuarter / ShortGapsInABeat);
    }

    private static string DescribeLimit(MidiPart part, Tuning tuning) =>
        part.IsDrums ? "drum sounds the program does not know" : $"outside {tuning.OpenStrings.Length} strings and {MusicLimits.HighestFret} frets";

    /// <summary>The bar (0-based) a step of the song falls in.</summary>
    private static int BarAt(List<BarSlot> bars, int step)
    {
        int index = bars.FindIndex(bar => step < bar.End);
        return index < 0 ? bars.Count - 1 : index;
    }

    /// <summary>
    /// Chooses strings and frets for the whole track at once, the chords of all voices that start together as one. A note that got no
    /// string is counted in <paramref name="crowdedOut"/> when it lies on the neck, else in <paramref name="unwritable"/>.
    /// </summary>
    private static void PlaceOnStrings(
        List<List<Chord>> voices, Tuning tuning, List<BarSlot> bars, LeftOutNotes crowdedOut, LeftOutNotes unwritable)
    {
        var together = voices.SelectMany(voice => voice).GroupBy(chord => chord.Start).OrderBy(group => group.Key)
            .Select(group => group.ToList()).ToList();
        var moments = together.Select(chords => new VoiceMoment(
            chords[0].Start,
            chords.SelectMany(chord => chord.Pitches).ToList(),
            chords.SelectMany(chord => chord.Pitches.Select(_ => chord.End)).ToList(),
            tuning,
            [])).ToList();
        var places = TabPlanner.PlaceVoice(moments);

        for (int index = 0; index < together.Count; index++)
        {
            GiveBack(together[index], places[index], tuning);
            foreach (var chord in together[index])
            {
                CountNotPlaced(chord, tuning, bars, crowdedOut, unwritable);
            }
        }

        EndRingingNotes(voices, together);
    }

    private static void CountNotPlaced(Chord chord, Tuning tuning, List<BarSlot> bars, LeftOutNotes crowdedOut, LeftOutNotes unwritable)
    {
        int lowest = tuning.OpenStrings.Min();
        int highest = tuning.OpenStrings.Max() + MusicLimits.HighestFret;
        var notPlaced = Enumerable.Range(0, chord.Places.Length).Where(index => chord.Places[index] is null).Select(index => chord.Pitches[index]).ToList();
        int offTheNeck = notPlaced.Count(pitch => pitch < lowest || pitch > highest);
        unwritable.Add(offTheNeck, bars, chord.Start);
        crowdedOut.Add(notPlaced.Count - offTheNeck, bars, chord.Start);
    }

    /// <summary>A string holds one note: where a new note has to take a string that still rings, the ringing note ends there.</summary>
    private static void EndRingingNotes(List<List<Chord>> voices, List<List<Chord>> moments)
    {
        var ringing = new List<Chord>();
        foreach (var chords in moments)
        {
            int start = chords[0].Start;
            var taken = chords.SelectMany(chord => chord.Places).OfType<FretPlace>().Select(place => place.String).ToHashSet();
            ringing.RemoveAll(chord => chord.End <= start);
            var cut = ringing.Where(chord => chord.Places.Any(place => place is not null && taken.Contains(place.String))).ToList();
            foreach (var chord in cut)
            {
                ringing.Remove(chord);
                if (CutAt(voices, chord, start, taken) is { } rest)
                {
                    ringing.Add(rest);
                }
            }

            ringing.AddRange(chords);
        }
    }

    /// <summary>
    /// Ends the chord at <paramref name="start"/>. The notes on other strings go on as a second chord of the same voice, tied to the first;
    /// null when there is no such note.
    /// </summary>
    private static Chord? CutAt(List<List<Chord>> voices, Chord chord, int start, HashSet<int> taken)
    {
        int end = chord.End;
        chord.End = start;
        var kept = Enumerable.Range(0, chord.Pitches.Count)
            .Where(index => chord.Places[index] is { } place && !taken.Contains(place.String))
            .ToList();
        if (kept.Count == 0)
        {
            return null;
        }

        var rest = new Chord { Start = start, End = end, IsHeldOn = true, Places = kept.Select(index => chord.Places[index]).ToArray() };
        foreach (int pitch in kept.Select(index => chord.Pitches[index]))
        {
            rest.Pitches.Add(pitch);
            rest.Sources.Add(pitch, chord.Sources[pitch]);
        }

        chord.GoesOnAs = rest;
        var voice = voices.First(candidate => candidate.Contains(chord));
        voice.Insert(voice.IndexOf(chord) + 1, rest);
        return rest;
    }

    /// <summary>Gives each chord of one moment its own places back.</summary>
    private static void GiveBack(List<Chord> chords, FretPlace?[] places, Tuning tuning)
    {
        int first = 0;
        foreach (var chord in chords)
        {
            chord.Places = places.Skip(first).Take(chord.Pitches.Count).ToArray();
            first += chord.Pitches.Count;
            // Two voices can want the same string at once; they are separate beats, so a note is not dropped for that.
            if (chords.Count > 1 && chord.Places.Contains(null))
            {
                int hand = TabPlanner.HandPositionAfter(places, 1);
                chord.Places = TabPlanner.PlaceChord(chord.Pitches, tuning, hand);
            }
        }
    }

    private static void RemoveUnknownDrumSounds(List<List<Chord>> voices, List<BarSlot> bars, LeftOutNotes leftOut)
    {
        foreach (var chord in voices.SelectMany(voice => voice))
        {
            int removedFromChord = chord.Pitches.RemoveAll(pitch => pitch < LowestDrumSound || pitch > HighestDrumSound);
            leftOut.Add(removedFromChord, bars, chord.Start);
        }
    }

    private static void AppendVoice(StringBuilder text, List<Chord> voice, List<BarSlot> bars, RhythmGrid grid, Tuning tuning, bool isDrums, bool writeBarSettings)
    {
        int chordIndex = 0;
        BarSlot? previous = null;
        foreach (var bar in bars)
        {
            if (writeBarSettings)
            {
                AppendBarSettings(text, bar, previous);
            }

            text.Append(BarContentStart);
            chordIndex = AppendBar(text, voice, chordIndex, bar, grid, tuning, isDrums);
            text.Append("| ");
            previous = bar;
        }
    }

    private static void AppendBarSettings(StringBuilder text, BarSlot bar, BarSlot? previous)
    {
        bool newSignature = previous is null
            ? bar.Numerator != 4 || bar.Denominator != 4
            : bar.Numerator != previous.Numerator || bar.Denominator != previous.Denominator;
        if (newSignature)
        {
            text.Append(CultureInfo.InvariantCulture, $"\\ts {bar.Numerator} {bar.Denominator} ");
        }
    }

    /// <summary>Writes one bar of one voice and returns the first chord that is not finished yet.</summary>
    private static int AppendBar(StringBuilder text, List<Chord> voice, int chordIndex, BarSlot bar, RhythmGrid grid, Tuning tuning, bool isDrums)
    {
        int cursor = bar.Start;
        while (chordIndex < voice.Count && voice[chordIndex].Start < bar.End)
        {
            var chord = voice[chordIndex];
            int pieceStart = Math.Max(chord.Start, cursor);
            int pieceEnd = Math.Min(chord.End, bar.End);
            AppendRests(text, grid, cursor, pieceStart);
            var lengths = grid.SplitIntoNotes(pieceStart, pieceEnd);
            AppendChord(text, chord, lengths, tiedFromBefore: chord.IsHeldOn || chord.Start < bar.Start, tuning, isDrums);
            cursor = Math.Max(cursor, pieceEnd);
            if (chord.End > bar.End)
            {
                // The chord carries on into the next bar, where it continues as tied notes.
                return chordIndex;
            }

            chordIndex++;
        }

        AppendRests(text, grid, cursor, bar.End);
        return chordIndex;
    }

    private static void AppendRests(StringBuilder text, RhythmGrid grid, int start, int end)
    {
        foreach (var length in grid.SplitIntoNotes(start, end))
        {
            AppendBeat(text, "r", length);
        }
    }

    /// <summary>A chord longer than one written note is written as several notes tied together.</summary>
    private static void AppendChord(StringBuilder text, Chord chord, List<NoteLength> lengths, bool tiedFromBefore, Tuning tuning, bool isDrums)
    {
        bool tied = tiedFromBefore;
        foreach (var length in lengths)
        {
            string notes = isDrums && tied ? "" : ChordNotes(chord, tied, tuning, isDrums);
            AppendBeat(text, notes.Length == 0 ? "r" : $"({notes})", length);
            tied = true;
        }
    }

    private static string ChordNotes(Chord chord, bool tied, Tuning tuning, bool isDrums)
    {
        if (isDrums)
        {
            return string.Join(" ", chord.Pitches);
        }

        if (!tuning.IsFretted)
        {
            return string.Join(" ", chord.Pitches.Select(pitch => NoteNames.ToName(pitch) + (tied ? "{t}" : "")));
        }

        var places = chord.Places.Where(place => place is not null).Select(place => place!);
        return string.Join(" ", places.Select(place => tied ? $"-.{place.String}" : $"{place.Fret}.{place.String}"));
    }

    private static void AppendBeat(StringBuilder text, string content, NoteLength length)
    {
        text.Append(content).Append('.').Append(length.Value.ToString(CultureInfo.InvariantCulture));
        string effect = length.Dotted ? "{d} " : length.Triplet ? "{tu 3} " : "";
        text.Append(' ').Append(effect);
    }

    private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
