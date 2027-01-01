using System.IO.Compression;
using AlphaTab;
using AlphaTab.Core.EcmaScript;
using AlphaTab.Exporter;
using AlphaTab.Importer;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Loading;

/// <summary>Loads scores with alphaTab. A fresh deep copy = loading the bytes again.</summary>
public static class ScoreReader
{
    // Guitar, bass and drums: drum tracks use their own lookup tables, so the warm-up must include one.
    private const string WarmUpSong = "\\title \"Warm-up\" . " +
        "\\track \"Guitar\" :4 0.6 2.6 3.6 0.6 | " +
        "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 r r | " +
        "\\track \"Drums\" \\instrument percussion :4 36 38 42 38 |";

    /// <summary>
    /// alphaTab fills shared lookup tables on first use and is not thread-safe while doing so; using every part once
    /// here (the runtime runs this only once, on one thread) makes later parallel use safe.
    /// </summary>
    static ScoreReader()
    {
        // The same code the writers run, on this thread: a writer's time-limit thread would wait for this warm-up.
        var score = ImportAlphaTex(WarmUpSong);
        Import(AlphaTabBytes.ExportGuitarPro(score), OldTextCodePage.Western, warnings: null);
        Export.MidiWriter.Generate(score);
    }

    /// <summary>
    /// Every alphaTab import starts by resetting alphaTab's global id counters. Two imports at the same time can
    /// therefore give two notes or beats of one song the same id, which breaks loading at random. Imports run one
    /// at a time; everything else (building, writing, checking) stays parallel.
    /// </summary>
    private static readonly Lock ImportLock = new();

    /// <summary>New alphaTab settings per call, so parallel files never share state.</summary>
    public static AlphaTab.Settings CreateAlphaTabSettings() => new();

    /// <summary>Reads alphaTex text (used for small test songs and the warm-up).</summary>
    public static Score ImportAlphaTex(string alphaTex)
    {
        lock (ImportLock)
        {
            var importer = new AlphaTexImporter();
            importer.InitFromString(alphaTex, CreateAlphaTabSettings());
            var score = importer.ReadScore();
            // Before the drum repair: alphaTab marks a drum track of a text with a number that is another kit.
            foreach (var track in score.Tracks.Where(track => track.IsPercussion))
            {
                DrumKitFixer.UseStandardKit(track);
            }

            // Blocks F to J and L of the order at Import, and of K the double lines.
            DoubleBarFixer.Fix(score);
            RepairDrumsAndStrings(score, fileBytes: null);
            LetRingAndPalmMute.GiveNotesTheBeatMarks(score);
            BendSimplifier.Fix(score);
            RepairChannelsAndSoundMarks(score);
            MixedDrumTrackSplitter.Fix(score);
            HeldNoteFixer.Fix(score);
            UniqueIds.Ensure(score);
            return score;
        }
    }

    /// <summary>
    /// Reads alphaTex that ScoreShaper wrote itself from a file. A text the library refuses is then our fault, not the file's, and is told as one.
    /// </summary>
    internal static Score ImportOwnAlphaTex(string alphaTex)
    {
        try
        {
            return ImportAlphaTex(alphaTex);
        }
        catch (Exception error) when (error is not (InvalidDataException or OutOfMemoryException))
        {
            throw new InvalidOperationException("The song text made from this file could not be read.", error);
        }
    }

    // A MusicXML file can give single bars a numbering rule, which would win over the choice of the song on the page.
    private static void LeaveBarNumbersToTheSong(Score score)
    {
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            bar.BarNumberDisplay = null;
        }
    }

    private const int MostReadings = 3;

    /// <summary>
    /// alphaTab numbers notes from a counter that all threads share, so a note made elsewhere during a reading can double a number. Steps of the import
    /// follow the numbers, so the same bytes are read again, at most <see cref="MostReadings"/> times in all.
    /// </summary>
    public static Score ReadUntilNotesAreNumberedOnce(Func<Score> read)
    {
        var score = read();
        for (int reading = 1; reading < MostReadings && UniqueIds.HasDoubleNoteNumber(score); reading++)
        {
            score = read();
        }

        return score;
    }

    public static Score Load(byte[] bytes) => Load(bytes, OldTextCodePage.OfThisPc);

    /// <summary><paramref name="warnings"/> gets what the reading changed and the user has to hear about.</summary>
    public static Score Load(byte[] bytes, List<string> warnings) => Load(bytes, OldTextCodePage.OfThisPc, warnings);

    /// <summary><paramref name="pcCodePage"/> is the Windows code page for the texts of old Guitar Pro files.</summary>
    public static Score Load(byte[] bytes, int pcCodePage, List<string>? warnings = null)
    {
        ReadFailures.CheckHoldsContent(bytes);
        try
        {
            return Import(bytes, pcCodePage, warnings);
        }
        catch (Exception firstError) when (FileSignatures.IsZip(bytes))
        {
            // alphaTab's own unzip fails on some Guitar Pro 7/8 files; retry with the archive stored uncompressed.
            byte[] repacked;
            try
            {
                repacked = Repack(bytes, CompressionLevel.NoCompression);
            }
            catch (InvalidDataException)
            {
                // Rethrown as it was, so its origin (alphaTab, not this line) stays known.
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(firstError).Throw();
                throw; // Never reached; the compiler does not know that the line above always throws.
            }

            // The new archive has the names of the file list, which can differ from those the guard saw in front of the entries.
            NestingGuard.Check(repacked);
            return Import(repacked, pcCodePage, warnings);
        }
    }

    public static Score LoadFile(string path) => Load(ReadSongFile(path));

    /// <summary>
    /// The largest song file that is read. Real songs are well below 1 MB, and even Guitar Pro files with recorded
    /// audio stay far below this; a bigger file is a wrong or damaged file that would only use up the memory.
    /// </summary>
    public const long LargestSongFileBytes = 200L * 1024 * 1024;

    /// <summary>Reads a song file's bytes, refusing files too big to be a song.</summary>
    public static byte[] ReadSongFile(string path)
    {
        long size = new FileInfo(path).Length;
        if (size > LargestSongFileBytes)
        {
            throw new InvalidDataException(ReadFailures.TooBig(size / (1024 * 1024), LargestSongFileBytes / (1024 * 1024)));
        }

        return File.ReadAllBytes(path);
    }

    // The one order of the repairs: put a new step into its block, and keep every "before" and "after" comment true.
    // A  before alphaTab reads: MusicXmlText, MusicXmlTimewise (one form for every later step), MusicXmlNoteOrder, MusicXmlSoundName,
    //    MusicXmlTremolo (every later step sees its short notes), BendPlace, MusicXmlJump.RemoveSignWords, MusicXmlCue, MusicXmlLeadingSkip, MusicXmlHarmony (only change bytes).
    // B  old Guitar Pro: OldGuitarProText (makes a new song, so first), OldGuitarProReader (matches before notes go), ChannelFixer.KeepOldTrackMarks,
    //    OldHeldNote.LinkHeldNotes (before the words), OldLyrics, OldSongWords, DottedAccent, OldBeatMark, OldLoudness, OldOwnLength (ties linked), OldTempo,
    //    OldKey, OldBeamGroup, OldEnding, TempoFixer.MakeOldMarksJumps, PutTempoMarksInTimeOrder, OldMix, OldHeldNote.FillHeldNotes (words and loudness laid),
    //    OldMutedGrace (take notes out: after the reader's values), OldGraceChordJoiner (false notes gone, drum notes still on strings),
    //    OldChordBox (no whole-song finish), OldGraceBend (the grace notes have their last frets), then for every file but MusicXML
    //    UnknownFinger (only the old reader gives that value; changes only finger numbers).
    // C  .gp/.gpx: SoundChangePlaces, GpifTimer, GpifSongWords, MixChange, GpifPlayingTimes and StemDirection (beats still where the score text has them), ChordBox.OpenTheOpenStrings.
    // D  MusicXML: BarLength (first: the steps after it place marks by the length of the bar), Pedal, Jump,
    //    Harmony.ReplaceSigns, SectionName, Clef (all staves of the file there), Note (first of the notes: file order; also the falls, scoops and short notes and instrument changes), HiddenNote (before the
    //    voices), RepeatSign (the notes are matched, and it empties bars), Voice,
    //    Muted (ties linked), BeatLength, Beam (written lengths done), LinkedStaff, ChordPlace, Space, Instrument, Finger (sound known), LaterPickup (note lengths done),
    //    then after every finish and with the bar lengths done: Tempo, Loudness, Sound, Arpeggio, MarkLine,
    //    TextPlace, VerseOrder (all words of the song are laid).
    //    HeldBend stands after Muted (ties linked).
    // E  RepeatCount (changes only the repeat counts), VoicelessBar. From here on nothing finishes the whole song again: that would cut bends a second time.
    // F  drums: DrumKit, StaffLines (strings already off drum staves).
    // G  strings: Capo (first: the steps after it see the real strings), MissingStrings (drums known), Transposition (at the end: needs all strings).
    //    After F and G, MusicXML only: StemDirection (drum staves known).
    // H  bends: LetRingAndPalmMute, BendSimplifier.
    // I  ChannelFixer (needs the drum tracks and the tracks that bend).
    // J  marks: HeardSound (after every step that adds marks), StartVolume (sees all volume changes).
    // K  ConcertKey, MissingChord, DoubleBar, TakeOffLastSlur, TrackView, OldClef (strings, notes and written octaves done), MusicXML written octave (StaffLines), MixedDrumTrackSplitter (the steps before match tracks to the file),
    //    ChordBox.StartAtTheLowestDot (frets and strings done).
    // L  OldHarmonic, HeldNote (needs the harmonics), OldRestLoudness (after every step that takes notes out or moves them), then only
    //    FullPickup (all notes and rests are there), RollSustainPedals (kinds of pedal marks), then SyncPointRule (the repeats are final), then UniqueIds (the last: after every step that makes a note or a beat).
    private static Score Import(byte[] bytes, int pcCodePage, List<string>? warnings)
    {
        // A. Before anything looks into a MusicXML file: its text as UTF-8, with every letter written out.
        bytes = MusicXmlTextFixer.Fix(bytes);
        bytes = MusicXmlTimewiseFixer.Fix(bytes);
        // MusicXML: the marks and words of a note that stand before its length go behind it.
        bytes = MusicXmlNoteOrderFixer.Fix(bytes);
        // MusicXML: a part that names its instrument in words only gets the MIDI numbers, which alphaTab and the steps below read.
        (bytes, var pianoNames) = MusicXmlSoundNameFixer.Fix(bytes);
        // MusicXML: a tremolo between two notes is written out as short notes.
        bytes = MusicXmlTremoloFixer.Fix(bytes);
        // MusicXML: a syllable that goes on gets the hyphen that alphaTab does not read from its own element.
        bytes = MusicXmlLyricFixer.Fix(bytes);
        lock (ImportLock)
        {
            Score score;
            using (BigLoadMemory.StartFor(bytes))
            {
                // alphaTab cuts the middle points of a bend while it reads, so their places are moved to the start or end before.
                // MusicXML: words that a jump sign says are taken out, and cue notes become rests, whose time alphaTab keeps.
                byte[] signed = MusicXmlJumpFixer.RemoveSignWords(BendPlaceFixer.Fix(bytes));
                byte[] rested = MusicXmlCueFixer.Fix(signed);
                // Only alphaTab reads the joined skips: the steps below count the places of the file as it is.
                byte[] readable = MusicXmlHarmonyFixer.Fix(MusicXmlLeadingSkipFixer.Fix(rested));
                // Before any step: each reading makes a new song from the same bytes.
                score = ReadUntilNotesAreNumberedOnce(() => ScoreLoader.LoadScoreFromBytes(readable, CreateAlphaTabSettings()));

                // B. The second reading with the right letters makes a new song, so it comes first.
                score = OldGuitarProText.ReadAgainWhenBroken(score, bytes, pcCodePage);
            }

            MusicXmlSoundNameFixer.Remember(score, pianoNames);

            // Old Guitar Pro files: right after the reading, on the song with the right letters.
            // Read before any repair takes a note out or moves it; null for any other file.
            var oldSong = OldGuitarProReader.Read(score, bytes);
            if (oldSong is not null)
            {
                ChannelFixer.KeepOldTrackMarks(score, oldSong);
                // Before the words are laid: a held note gets no syllable.
                OldHeldNoteFixer.LinkHeldNotes(oldSong);
            }

            OldLyricsFixer.Fix(score, bytes);
            OldSongWords.AddToNotices(score, bytes, pcCodePage);
            DottedAccentFixer.Fix(score, bytes);
            if (oldSong is not null)
            {
                OldBeatMarkFixer.Fix(oldSong);
                // Before any note is taken out: the mark of a beat is the loudness most of its struck notes have in the file.
                OldLoudnessFixer.Fix(oldSong);
                // After the loudness, and after the ties are linked: a held note's length in the file is of its first part only.
                OldOwnLengthFixer.Fix(oldSong);
                OldTempoFixer.Fix(score, oldSong, pcCodePage);
                OldKeyFixer.Fix(score, oldSong);
                OldBeamGroupFixer.Fix(score, oldSong);
            }

            // Only these versions leave the numbers of the endings to the reader.
            if (FileSignatures.OldGuitarProVersion(bytes) is 3 or 4)
            {
                OldEndingFixer.Fix(score, oldSong);
            }

            TempoFixer.MakeOldMarksJumps(score, bytes);
            // After every repair that adds tempo marks to these files; the MusicXML repair below adds its marks in order.
            PutTempoMarksInTimeOrder(score);
            OldMixFixer.Fix(score, oldSong);
            if (oldSong is not null)
            {
                // After the words, accents and loudness are laid, and before muted and false notes go.
                OldHeldNoteFixer.FillHeldNotes(score);
                // Before the drum repair, which would make a drum of the note.
                OldMutedGraceFixer.Fix(oldSong);
            }

            // After the muted grace notes, and after the byte reader has matched the notes that are taken out here.
            OldMutedGraceFixer.FixFretsBelowZero(score, FileSignatures.OldGuitarProVersion(bytes) is >= 3 and <= 5);

            // Also for an old file that could not be followed: a chord without finger positions has no box.
            if (FileSignatures.OldGuitarProVersion(bytes) is >= 3 and <= 5)
            {
                // After the false notes are gone, and before the drum repair takes the strings off drum notes.
                OldGraceChordJoiner.Join(score);
                OldChordBoxFixer.Fix(score, oldSong);
            }

            if (oldSong is not null)
            {
                // After the muted grace notes got their frets and the grace chords are joined.
                OldGraceBendFixer.Fix(oldSong);
            }

            // A fingering 0 of a MusicXML file is really written as 0.
            if (!FileSignatures.IsMusicXml(bytes))
            {
                UnknownFingerFixer.Fix(score);
            }

            // C. Guitar Pro 6 to 8: the song's text, read once for the repairs below; null for any other file.
            string? scoreText = ScoreText.Of(bytes);
            // Guitar Pro 6 to 8 only: the other formats hang their sound changes on the right beats already.
            if (FileSignatures.IsGuitarPro6To8(bytes))
            {
                SoundChangePlaces.Fix(score);
                // The time marks of the file count seconds, alphaTab thousandths.
                GpifTimerFixer.Fix(score);
            }

            // Words the file does not want under the notes, which alphaTab lays there all the same.
            GpifSongWords.Fix(score, scoreText);

            // Before the start volume repair, which sees the volume changes it adds.
            MixChangeFixer.Fix(score, scoreText);
            // The arpeggio times and trill speeds, while every beat and note still stands where the score text has it.
            GpifPlayingTimesFixer.Fix(score, scoreText);
            // Only the text of a Guitar Pro 6 to 8 file is there.
            StemDirectionFixer.TakeOffAutomatic(score, scoreText);
            if (FileSignatures.IsGuitarPro6To8(bytes))
            {
                bool isOwnFile = scoreText is not null && Export.GuitarProWriter.HasAppMark(scoreText);
                ChordBoxFixer.OpenTheOpenStrings(score, isOwnFile);
                RingBarreFixer.Fix(score, scoreText);
            }

            // D. The XML of a MusicXML file, read and taken apart once for the repairs below; null for any other file.
            var musicXml = MusicXmlContent.TryRead(bytes);
            if (musicXml is not null)
            {
                // Before every step that places a mark by the length of its bar.
                MusicXmlBarLengthFixer.Fix(score, musicXml);
                // Before the note repair, which finishes the song again and so links the pedal marks.
                MusicXmlPedalFixer.Fix(score, musicXml);
                MusicXmlJumpFixer.Fix(score, musicXml);
                MusicXmlHarmonyFixer.ReplaceSigns(score);
                MusicXmlSectionNameFixer.Fix(score);
                MusicXmlCreditFixer.Fix(score, musicXml.Document);
                // While every staff of the file is there.
                MusicXmlClefFixer.Fix(score, musicXml);
                // Where another program began its lines: this page has another width, and the bars per line could not overrule them.
                score.Tracks.ToList().ForEach(track => track.LineBreaks = null);
            }

            // First of the MusicXML note repairs: it matches the notes to the file while they are still the ones alphaTab read.
            var fingers = MusicXmlNoteFixer.Fix(score, bytes, musicXml);
            if (musicXml is not null)
            {
                // Before the unused voices are left out: a voice of hidden notes is used.
                HiddenNoteFixer.Fix(score);
                // After the notes are matched to the file, and before the unused voices: a marked bar is emptied.
                MusicXmlRepeatSignFixer.Fix(score, musicXml);
            }

            MusicXmlVoiceFixer.Fix(score, bytes);
            if (musicXml is not null)
            {
                // After the ties are linked, which a muted note follows.
                MusicXmlMutedFixer.Fix(score);
                // A normal head is no head of its own: it must follow a new length.
                NoteHeads.TakeNormalOff(score);
                // After the note repair, which finishes the song and so links the slides.
                MusicXmlLegatoSlideFixer.Fix(score);
                // After the ties are linked: a held bend goes on from the note before.
                MusicXmlHeldBendFixer.Fix(score);
            }

            BeatLengthFixer.Fix(score);
            if (musicXml is not null)
            {
                // After the repairs of the written lengths.
                MusicXmlBeamFixer.Fix(score);
                // Before the chord names are placed, which need the staves that stay.
                MusicXmlLinkedStaffFixer.Fix(score);
                MusicXmlChordPlaceFixer.Fix(score, bytes);
                // Before the sound of a part is chosen by the words of its name.
                MusicXmlSpaceFixer.Fix(score);
            }

            // Before the drum and name rules read the names.
            MusicXmlSpaceFixer.TidyTrackNames(score);
            MusicXmlInstrumentFixer.Fix(score, bytes);
            // After the sound of the parts: a piano counts its fingers another way.
            MusicXmlFingerFixer.Fix(fingers);
            // After the repairs of the note lengths, which give a short bar its length.
            LaterPickupFixer.Fix(score);
            if (musicXml is not null)
            {
                // After every repair that finishes the song again, and after the bars have their lengths.
                MusicXmlTempoFixer.Fix(score, musicXml);
                MusicXmlLoudnessFixer.Fix(score, musicXml);
                ShowDynamicsCommand.ShowForNoteMarks(score, musicXml.Document);
                // Before the start volume repair, which sees the volume changes it adds.
                MusicXmlSoundFixer.Fix(score, musicXml);
                MusicXmlArpeggioFixer.Fix(score, musicXml);
                MusicXmlEndingFixer.Fix(score, musicXml);
                // After every repair that moves beats: the lines of palm mute and let ring are found by the places of the beats.
                MusicXmlMarkLineFixer.Fix(score, musicXml);
                MusicXmlTextPlaceFixer.Fix(score, bytes);
                // After every step that lays or moves words.
                MusicXmlVerseOrderFixer.Fix(score, musicXml);
            }

            // E.
            RepeatCountFixer.Fix(score, warnings);
            // Before the drum and bend repairs: it finishes the song again, which would cut bends a second time.
            VoicelessBarFixer.Fix(score);

            // F and G.
            RepairDrumsAndStrings(score, bytes);
            if (musicXml is not null)
            {
                // After the drum repairs: some drum staves are known only then, and they keep their stems.
                StemDirectionFixer.TakeOffAll(score);
            }

            // H.
            LetRingAndPalmMute.GiveNotesTheBeatMarks(score);
            BendSimplifier.StraightenSmallWhammies(score, scoreText);
            BendSimplifier.Fix(score, oldSong, FileSignatures.OldGuitarProVersion(bytes) is >= 3 and <= 5);
            // I and J.
            RepairChannelsAndSoundMarks(score);

            // K.
            ConcertKeyFixer.Fix(score, bytes, scoreText, musicXml?.Document);
            MissingChordFixer.Fix(score);
            DoubleBarFixer.Fix(score);
            // A slur saved on the last beat of the song leads nowhere, and the bar cannot be drawn with it.
            NewPart.TakeOffLastSlur(score);
            TrackViewFixer.Fix(score);
            // After every repair that changes strings, notes or the written octave.
            OldClefFixer.Fix(score, bytes);
            LeaveBarNumbersToTheSong(score);
            if (musicXml is not null)
            {
                // After the keys: the written octave of guitar and bass, which the file does not name for a tab staff.
                StaffLinesFixer.GiveMusicXmlOctave(score);
            }

            // The repairs above match the tracks to the parts of the file.
            MixedDrumTrackSplitter.Fix(score);
            // After every repair that changes a fret or a string.
            ChordBoxFixer.StartAtTheLowestDot(score);

            // L. After every repair that changes a fret or a string.
            OldHarmonicFixer.Fix(score, FileSignatures.OldGuitarProVersion(bytes), oldSong);
            // After the pitch repairs of old harmonics: a held note takes the harmonic and the x of the first note of its tie.
            HeldNoteFixer.Fix(score);
            if (FileSignatures.OldGuitarProVersion(bytes) is >= 3 and <= 5)
            {
                // After every step that takes notes out or moves them.
                OldRestLoudnessFixer.Fix(score);
            }

            // After every step that moves or takes out notes, and before the sync points are laid on the bars.
            FullPickupFixer.Fix(score);
            // After everything: each finishing of the song can make a held pedal of a press again. Changes only the kind of pedal marks.
            RollSustainPedals.TurnPressingHoldsIntoDowns(score);
            // A mark of the recording for a round that is never played would stop every save.
            SyncPointRule.Apply(score);
            // alphaTab numbers from counters that every thread shares, so a note or beat made elsewhere can double a number.
            UniqueIds.Ensure(score);
            return score;
        }
    }

    // Blocks F and G of the order at Import.
    private static void RepairDrumsAndStrings(Score score, byte[]? fileBytes)
    {
        DrumKitFixer.Fix(score, fileBytes);
        // After the drum repair, which takes the strings off drum staves.
        StaffLinesFixer.Fix(score);
        // After the drum repair, whose strings are all 0, and before the capo, which counts from the strings.
        SilentStringFixer.Fix(score, fileBytes);
        CapoFixer.Fix(score);
        // After the drum repairs, and before the steps that work with strings.
        MissingStringsFixer.Fix(score);
        TranspositionFixer.Fix(score);
    }

    // Blocks I and J of the order at Import.
    private static void RepairChannelsAndSoundMarks(Score score)
    {
        ChannelFixer.Fix(score);
        // After every step that adds or moves sound, volume and pan changes.
        HeardSoundFixer.Fix(score);
        StartVolumeFixer.Fix(score);
    }

    // The tracks of an old song add their tempo marks one after the other, and several parts of the app take the last one in the list as the latest.
    private static void PutTempoMarksInTimeOrder(Score score)
    {
        foreach (var marks in score.MasterBars.Select(bar => bar.TempoAutomations).Where(marks => marks.Count > 1))
        {
            // A stable sort: marks at one place keep their order, so the last of them still counts.
            var inOrder = marks.OrderBy(mark => mark.RatioPosition).ToList();
            marks.Clear();
            foreach (var mark in inOrder)
            {
                marks.Add(mark);
            }
        }
    }

    /// <summary>The same entries packed again with the .NET zip classes (which store the right CRC-32 for each).</summary>
    public static byte[] Repack(byte[] bytes, CompressionLevel level)
    {
        using var input = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var repacked = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                var newEntry = repacked.CreateEntry(entry.FullName, level);
                using var from = entry.Open();
                using var to = newEntry.Open();
                from.CopyTo(to);
            }
        }

        return output.ToArray();
    }
}

/// <summary>Source bytes of a song (original file, or a Guitar Pro 7 snapshot after changes).</summary>
public sealed class ScoreSource
{
    private readonly Lazy<byte[]> bytes;

    public ScoreSource(byte[] bytes)
    {
        this.bytes = new Lazy<byte[]>(bytes);
    }

    /// <summary>Bytes made on first use (for a snapshot that is often never needed).</summary>
    public ScoreSource(Func<byte[]> makeBytes)
    {
        bytes = new Lazy<byte[]>(makeBytes);
    }

    public byte[] Bytes => bytes.Value;

    /// <summary>A source whose bytes are a Guitar Pro 7 snapshot of the score, made with the safe writer on first use.</summary>
    public static ScoreSource SnapshotOf(Score score) => new(() => ScoreCopier.SnapshotBytes(score));

    /// <summary>Loads a new independent copy and remembers its bytes, so copying it unchanged is a cheap reload.</summary>
    public Score LoadFresh()
    {
        var score = ScoreCopier.LoadBytes(Bytes);
        ScoreCopier.RememberSourceBytes(score, Bytes);
        return score;
    }
}

public static class ScoreCopier
{
    // Scores still equal to the bytes they were loaded from; weak keys so scores can be freed.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Score, byte[]> UnchangedSources = new();

    // A Guitar Pro file has no place for the exact MIDI values of the notes (a MIDI song has them), so they stay beside a snapshot's
    // bytes, listed by the note's number in song order. Only in memory: no file that is written to disk gets them.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], NotePerformance?[]> SnapshotValues = new();

    // The same for the volume and pan changes inside the song, listed by their places.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], List<Editing.LevelChange>> SnapshotLevels = new();

    /// <summary>The song as Guitar Pro 7 bytes, for a copy made inside the app: <see cref="LoadBytes"/> gives its notes their exact values and its volume and pan changes back.</summary>
    public static byte[] SnapshotBytes(Score score)
    {
        byte[] bytes = Export.GuitarProWriter.ToBytes(score);
        var notes = ScoreFacts.AllNotes(score).ToList();
        if (notes.Exists(NotePerformances.Has))
        {
            SnapshotValues.AddOrUpdate(bytes, notes.Select(NotePerformances.Get).ToArray());
        }

        var levels = Editing.SongLevelChanges.Of(score);
        if (levels.Count > 0)
        {
            SnapshotLevels.AddOrUpdate(bytes, levels);
        }

        return bytes;
    }

    /// <summary>Loads a song from bytes; bytes made by <see cref="SnapshotBytes"/> also give the notes their exact values.</summary>
    public static Score LoadBytes(byte[] bytes)
    {
        var score = ScoreReader.Load(bytes);
        if (SnapshotLevels.TryGetValue(bytes, out var levels))
        {
            Editing.SongLevelChanges.Replace(score, levels);
        }

        if (!SnapshotValues.TryGetValue(bytes, out var values))
        {
            return score;
        }

        var notes = ScoreFacts.AllNotes(score).ToList();
        // A copy that reads back with other notes gets no values rather than wrong ones.
        if (notes.Count == values.Length)
        {
            for (int index = 0; index < notes.Count; index++)
            {
                NotePerformances.Set(notes[index], values[index]);
            }
        }

        return score;
    }

    /// <summary>
    /// Independent copy of a finished score: a reload of its source bytes while unchanged, otherwise an in-memory
    /// Guitar Pro 7 round trip (much slower).
    /// </summary>
    public static Score DeepCopy(Score score)
    {
        // The safe writer: a time limit and a clear reason when alphaTab cannot save the score.
        Score copy = LoadBytes(UnchangedSources.TryGetValue(score, out byte[]? bytes) ? bytes : SnapshotBytes(score));
        Music.KeptTracks.CopyMarks(score, copy);
        Music.SongTrackNumbers.CopyNumbers(score, copy);
        return copy;
    }

    public static void RememberSourceBytes(Score score, byte[] bytes) => UnchangedSources.AddOrUpdate(score, bytes);

    /// <summary>Call after changing a score loaded with ScoreSource.LoadFresh.</summary>
    public static void ForgetSourceBytes(Score score) => UnchangedSources.Remove(score);
}

public static class AlphaTabBytes
{
    public static byte[] ToArray(Uint8Array array)
    {
        var bytes = new byte[(int)array.Length];
        Array.Copy(array.Buffer.Raw, (int)array.ByteOffset, bytes, 0, bytes.Length);
        return bytes;
    }

    public static byte[] ExportGuitarPro(Score score)
    {
        // Here and not only after opening: alphaTab leaves held pedal marks out of the file.
        RollSustainPedals.TurnPressingHoldsIntoDowns(score);
        // The file links bars, voices, beats and notes by id.
        UniqueIds.Ensure(score);
        return ToArray(new Gp7Exporter().Export(score, ScoreReader.CreateAlphaTabSettings()));
    }
}
