using System.IO.Compression;
using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Export;

/// <summary>Guitar Pro 7 ".gp" bytes (opens in Guitar Pro 7 and 8).</summary>
public static class GuitarProWriter
{
    public const string Extension = ".gp";

    private const double TicksPerQuarter = 960;

    /// <summary>
    /// Written as a comment into the Encoding element of every new file: such a file holds the sounding key in its bars. The number goes up only when the
    /// meaning of a stored value changes.
    /// </summary>
    public const string AppMark = "Saved by ScoreShaper, format 1";

    // Without the number, so that a file of a later format counts as marked too.
    private const string AppMarkStart = "<!-- Saved by ScoreShaper, format ";
    private const string EncodingEnd = "</Encoding>";

    /// <summary>Whether the text of score.gpif has the app's mark. Only the Encoding element is looked at: a song may hold these words as its title.</summary>
    public static bool HasAppMark(string scoreText)
    {
        int start = scoreText.IndexOf("<Encoding>", StringComparison.Ordinal);
        int end = start < 0 ? -1 : scoreText.IndexOf(EncodingEnd, start, StringComparison.Ordinal);
        return end >= 0 && scoreText[start..end].Contains(AppMarkStart, StringComparison.Ordinal);
    }

    /// <summary>Whether the bytes of a file have the app's mark.</summary>
    public static bool HasAppMark(byte[] file) => ScoreText.Of(file) is { } scoreText && HasAppMark(scoreText);

    private static string WithAppMark(string scoreText)
    {
        int end = scoreText.IndexOf(EncodingEnd, StringComparison.Ordinal);
        return end < 0 ? scoreText : scoreText.Insert(end, $"<!-- {AppMark} -->");
    }

    /// <summary>What alphaTab's writer cannot put into score.gpif. The song is only read.</summary>
    private static string Finished(string scoreText, Score score) =>
        WithAppMark(GpifInvertedStems.Write(GpifInstrumentNames.Write(GpifOpenStrings.Write(
            GpifNoteNames.Write(GpifPlayingTimes.Write(GpifConcertKeys.Write(GpifStartLevels.Write(scoreText, score), score), score), score)), score), score));

    public static byte[] ToBytes(Score score)
    {
        SetSoundChangePlaces(score);
        var limits = GuitarProLimits.Apply(score);
        try
        {
            byte[] written = TimeLimit.Run(() => AlphaTabBytes.ExportGuitarPro(score), "The Guitar Pro file of this part could not be written");
            // alphaTab's zip writer stores a wrong CRC-32 for every entry (7-Zip and unzip say "bad CRC"); packing the same
            // entries again stores the right ones and changes no content.
            return GpifText.MakeReadable(ScoreReader.Repack(written, CompressionLevel.Optimal), text => Finished(text, score));
        }
        catch (Exception error) when (error is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            string hint = HasPitchOutsideMidiRange(score)
                ? " A note in this part is higher or lower than a MIDI file can hold (notes go from 0 to 127)."
                : "";
            throw new InvalidDataException($"The Guitar Pro file of this part could not be written.{hint} {ErrorText.TryAgainOrSupport}", error);
        }
        finally
        {
            limits.Restore();
        }
    }

    /// <summary>
    /// The file gives the place of a sound change in quarter notes from the start of its bar. The beat that holds the change is the only truth for it: a
    /// number kept from the opened file is wrong as soon as the beat moves.
    /// </summary>
    private static void SetSoundChangePlaces(Score score)
    {
        foreach (var beat in Building.ScoreFacts.AllBeats(score))
        {
            foreach (var change in beat.Automations.Where(mark => mark.Type is AutomationType.Instrument or AutomationType.Bank))
            {
                change.RatioPosition = beat.PlaybackStart / TicksPerQuarter;
            }
        }
    }

    private static bool HasPitchOutsideMidiRange(Score score)
    {
        return Building.ScoreFacts.AllNotes(score).Any(note => !note.IsPercussion && (note.RealValue < Music.MusicLimits.LowestMidiNumber || note.RealValue > Music.MusicLimits.HighestMidiNumber));
    }
}

/// <summary>The file endings each output format makes, in the order they are written.</summary>
public static class OutputFormats
{
    /// <param name="makeSheets">Also a printed sheet (.pdf) for each set of files.</param>
    public static List<string> ExtensionsFor(OutputFormat format, bool makeSheets = false)
    {
        var extensions = new List<string>();
        if (format == OutputFormat.CatalogOnly)
        {
            return extensions;
        }

        if (format == OutputFormat.MusicXml)
        {
            extensions.Add(MusicXmlWriter.Extension);
        }
        else if (format == OutputFormat.TextTab)
        {
            extensions.Add(TextTabWriter.Extension);
        }
        else
        {
            AddGuitarProAndMidi(format, extensions);
        }

        if (makeSheets)
        {
            extensions.Add(Sheets.SheetWriter.Extension);
        }

        return extensions;
    }

    private static void AddGuitarProAndMidi(OutputFormat format, List<string> extensions)
    {
        if (format != OutputFormat.Midi)
        {
            extensions.Add(GuitarProWriter.Extension);
        }

        if (format != OutputFormat.GuitarPro)
        {
            extensions.Add(MidiWriter.Extension);
        }
    }
}

/// <summary>A bar as it is played (a repeat plays its bars again): its start and end in MIDI ticks.</summary>
/// <remarks><c>BeatsPerMinute</c> is the tempo written at the bar's start, without the hold of a fermata; 0 when it is not known.</remarks>
public sealed record PlayedMasterBar(double StartTick, double EndTick, MasterBar Bar, double BeatsPerMinute = 0);

/// <summary>Standard MIDI File type 1 ".mid" bytes with all tracks of the score.</summary>
public static class MidiWriter
{
    public const string Extension = ".mid";

    private const string WriterStuck = "The MIDI file of this part could not be written";

    public static byte[] ToBytes(Score score) => TimeLimit.Run(() => Generate(score), WriterStuck);

    /// <summary>The same bytes, and the bars in the order they are played with their ticks, from one run of the writer (playing needs both).</summary>
    public static byte[] ToBytes(Score score, out IReadOnlyList<PlayedMasterBar> playedBars)
    {
        var (bytes, bars) = TimeLimit.Run(() => GenerateWithBars(score), WriterStuck);
        playedBars = bars;
        return bytes;
    }

    /// <summary>
    /// The MIDI of the whole song without the MIDI tracks of the tracks hidden in the editor. Written whole first, so the shown tracks keep everything
    /// the song in memory holds (a copy through a Guitar Pro file would lose its volume changes, trill speeds and mixer levels).
    /// </summary>
    public static byte[] ToBytesOfShownTracks(Score score) => TimeLimit.Run(() =>
    {
        var draft = Draft(score, leavesOutHiddenTracks: true);
        return Finish(draft.Bytes, draft.TrackNames, score.Title);
    }, WriterStuck);

    /// <summary>Runs alphaTab's MIDI writer on this thread (ToBytes adds the time limit; the warm-up calls this directly).</summary>
    internal static byte[] Generate(Score score) => GenerateWithBars(score).Bytes;

    private static (byte[] Bytes, IReadOnlyList<PlayedMasterBar> PlayedBars) GenerateWithBars(Score score)
    {
        var draft = Draft(score);
        return (Finish(draft.Bytes, draft.TrackNames, score.Title), draft.PlayedBars);
    }

    /// <summary>
    /// What the writer makes from the score itself (the only part that reads it): the MIDI before the end markers are moved and the tracks are named, the
    /// bars as played, and the track names. <see cref="Finish"/> needs nothing of the score, so it may run on another thread while the score is edited.
    /// Runs on this thread, without the time limit (<see cref="ToBytesInTwoSteps"/> adds it).
    /// </summary>
    /// <param name="TickShift">How far the music was moved from its bars' ticks; always 0, as <see cref="PairedNotesHandler"/> moves nothing.</param>
    public sealed record MidiDraft(byte[] Bytes, IReadOnlyList<PlayedMasterBar> PlayedBars, IReadOnlyList<string> TrackNames, double TickShift);

    /// <summary>
    /// Takes out of the song what the writer would take out of it (instrument changes with no instrument), so a later <see cref="ToBytesInTwoSteps"/> on
    /// another thread only reads the song. Run it on the thread that owns the song.
    /// </summary>
    public static void TidyForWriting(Score score) => RemoveEmptyInstrumentChanges(score);

    /// <summary>
    /// The first step of <see cref="ToBytes(Score, out IReadOnlyList{PlayedMasterBar})"/> under the time limit; the caller runs <see cref="Finish"/> later.
    /// With <paramref name="playsRepeats"/> false the song is made straight through: each bar once in the order written, repeats, endings and jumps left out.
    /// </summary>
    public static MidiDraft ToBytesInTwoSteps(Score score, bool playsRepeats = true) => TimeLimit.Run(() => Draft(score, playsRepeats), WriterStuck);

    /// <summary>The second step: the end markers and the track names, on the bytes only. A file to keep gets the song's title too.</summary>
    public static byte[] Finish(byte[] draftBytes, IReadOnlyList<string> trackNames, string title = "") =>
        MidiTrackNamer.Name(MidiTrackEndFixer.Fix(draftBytes), trackNames, OldTextCodePage.OfThisPc, title);

    private static MidiDraft Draft(Score score, bool playsRepeats = true, bool leavesOutHiddenTracks = false)
    {
        // Asked first: on such jumps the writer below would go round until the time limit and keep a core busy after it.
        string endless = Validation.JumpCheck.EndlessProblem(score);
        if (endless.Length > 0)
        {
            throw new InvalidDataException(endless);
        }

        RemoveEmptyInstrumentChanges(score);
        var (midiFile, handler, generator) = PlayWithSlides(score, playsRepeats);
        double tickShift = handler.Inner.TickShift;
        // First: the steps below read where each note starts and stops.
        ShortNotes.Apply(score, midiFile, generator.TickLookup, tickShift, handler.Pairs);
        NoteStrokes.StopAtTies(score, midiFile, generator.TickLookup, tickShift, handler.Pairs);
        NoteStrokes.StrumsAtTies(score, midiFile, generator.TickLookup, tickShift, handler.Pairs);
        NoteStrokes.AtPickingSpeed(score, midiFile, generator.TickLookup, tickShift, handler.Pairs);
        // While the wheel events still are where alphaTab wrote them; the marks it leaves out first, so a legato slide moves them with the rest.
        LeftOutMarks.Apply(score, midiFile, generator.TickLookup, tickShift, handler);
        LegatoSlideWheel.Apply(score, midiFile, generator.TickLookup, tickShift, handler.WheelKeys);
        // After the strokes and before the exact values, which look for the grace notes at their new times.
        OpeningGraces.Apply(score, midiFile, handler.Pairs);
        // Before the exact values, which look for the notes at their new times.
        GraceSwing.Apply(score, midiFile, generator.TickLookup, tickShift, handler.Pairs);
        ArpeggioSpread.Apply(score, midiFile, generator.TickLookup, tickShift, handler.Pairs);
        NotePerformanceMidi.Apply(score, midiFile, generator.TickLookup, tickShift, handler);
        // Before the fermatas, which slow the tempo the gradual change has reached.
        GradualTempo.Apply(score, midiFile, generator.TickLookup, tickShift);
        // After the gradual changes, so no tick gets two tempos.
        JumpBackChanges.RestoreTempo(score, midiFile, generator.TickLookup, tickShift);
        FermataHold.Apply(score, midiFile, generator.TickLookup, tickShift);
        OrnamentNeighbours.Apply(score, midiFile, generator.TickLookup, tickShift, handler.Pairs);
        SustainPedalMidi.Apply(score, midiFile, generator.TickLookup, tickShift);
        // Before the mixer, which takes the later of two values at a tick for a change of the song.
        ReplacedStartVolume.Apply(score, midiFile);
        // Before the hairpins and the fades, which work on the volumes as they sound.
        MixerChanges.Apply(score, midiFile, generator.TickLookup, tickShift);
        // After the mixer, whose levels it writes itself, and before the hairpins.
        JumpBackChanges.RestoreSounds(score, midiFile, generator.TickLookup, tickShift);
        HairpinSwell.Apply(score, midiFile, generator.TickLookup, tickShift);
        FadeVolumeReset.Apply(score, midiFile, generator.TickLookup, tickShift);
        PickupSignature.Apply(score, midiFile, generator.TickLookup, handler.Inner);
        AddConductorTrack(midiFile);
        var writtenTracks = leavesOutHiddenTracks ? RemoveHiddenTracks(score, midiFile) : [.. score.Tracks];
        // Last, so the conductor track is rounded with the others.
        RoundToWholeTicks(midiFile);
        var curve = new Music.TempoCurve(score);
        IReadOnlyList<PlayedMasterBar> playedBars =
        [
            .. generator.TickLookup.MasterBars.Select(played =>
                new PlayedMasterBar(played.Start, played.End, played.MasterBar, curve.At(curve.BarStart((int)played.MasterBar.Index)))),
        ];
        byte[] bytes = AlphaTabBytes.ToArray(midiFile.ToBinary());
        return new MidiDraft(bytes, playedBars, [.. writtenTracks.Select(track => track.Name)], tickShift);
    }

    /// <summary>
    /// A file holds whole ticks only. alphaTab cuts off what is behind the point of each step to the next event, and these parts would add up along
    /// a track (rasgueado strokes, a tempo mark between two ticks). Rounding keeps the order, and no event is off by more than half a tick.
    /// </summary>
    private static void RoundToWholeTicks(MidiFile midiFile)
    {
        foreach (var midiEvent in midiFile.Tracks.SelectMany(track => track.Events))
        {
            midiEvent.Tick = Math.Round(midiEvent.Tick);
        }
    }

    /// <summary>Takes the MIDI tracks of the hidden tracks out (the writer makes one per track, after the tempo track); returns the tracks that stay.</summary>
    private static List<Track> RemoveHiddenTracks(Score score, MidiFile midiFile)
    {
        int tempoTracks = midiFile.Tracks.Count - score.Tracks.Count;
        for (int index = score.Tracks.Count - 1; index >= 0; index--)
        {
            if (!score.Tracks[index].IsVisibleOnMultiTrack)
            {
                midiFile.Tracks.RemoveAt(tempoTracks + index);
            }
        }

        return score.Tracks.Where(track => track.IsVisibleOnMultiTrack).ToList();
    }

    /// <summary>alphaTab's writer run over the song as it is played; the master bars of the bars it played are the song's own.</summary>
    private static (MidiFile File, PairedNotesHandler Handler, MidiFileGenerator Generator) PlayWithSlides(Score score, bool playsRepeats)
    {
        var played = LegatoSlides.AsPlayed(score);
        var made = playsRepeats ? PlayAsWritten(played) : PlayInOrder(played, [.. Enumerable.Range(0, played.MasterBars.Count)]);
        foreach (var bar in made.Generator.TickLookup.MasterBars)
        {
            // The steps after the writer compare the song's own master bars, also when a copy was played.
            bar.MasterBar = score.MasterBars[(int)bar.MasterBar.Index];
        }

        return made;
    }

    /// <summary>The song with its repeats and jumps, in the order of <see cref="PlayedBarOrder"/> where alphaTab's own order is not the written one.</summary>
    private static (MidiFile File, PairedNotesHandler Handler, MidiFileGenerator Generator) PlayAsWritten(Score score)
    {
        var written = Play(score);
        var playedOrder = written.Generator.TickLookup.MasterBars.Select(played => (int)played.MasterBar.Index).ToList();
        // Written again, not cut: a sound or time signature change that a left-out ending had first must still be written.
        return PlayedBarOrder.Correction(score, playedOrder) is { } order ? PlayInOrder(score, order) : written;
    }

    /// <summary>The bars of the song in the given order, without repeat signs, endings and jumps.</summary>
    private static (MidiFile File, PairedNotesHandler Handler, MidiFileGenerator Generator) PlayInOrder(Score score, List<int> order)
    {
        var inOrder = Play(PlayedOrderView.Of(score, order));
        foreach (var played in inOrder.Generator.TickLookup.MasterBars)
        {
            // The steps after the writer compare the song's own master bars.
            played.MasterBar = score.MasterBars[order[(int)played.MasterBar.Index]];
        }

        return inOrder;
    }

    /// <summary>alphaTab's writer run over the song.</summary>
    private static (MidiFile File, PairedNotesHandler Handler, MidiFileGenerator Generator) Play(Score score)
    {
        var midiFile = new MidiFile { Format = MidiFileFormat.MultiTrack };
        var handler = new PairedNotesHandler(midiFile);
        var generator = new MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), handler);
        generator.Generate();
        return (midiFile, handler, generator);
    }

    /// <summary>
    /// Moves the song's tempo and time signatures into a first track of their own, the usual layout. alphaTab puts them
    /// in the first instrument's track, and music programs then show that track's name as the song title instead.
    /// </summary>
    private static void AddConductorTrack(MidiFile midiFile)
    {
        if (midiFile.Tracks.Count == 0)
        {
            return;
        }

        var firstTrack = midiFile.Tracks[0];
        var songEvents = firstTrack.Events.Where(midiEvent => midiEvent is TempoChangeEvent or TimeSignatureEvent).ToList();
        if (songEvents.Count == 0)
        {
            return;
        }

        var conductor = new MidiTrack();
        foreach (var songEvent in songEvents)
        {
            firstTrack.Events.Remove(songEvent);
            conductor.Events.Add(songEvent);
        }

        midiFile.Tracks.Insert(0, conductor);
    }

    /// <summary>
    /// Guitar Pro 3-5 files use instrument -1 for "no change"; alphaTab would write it as instrument 255, which is not
    /// a MIDI value. Removing it changes nothing that is heard.
    /// </summary>
    private static void RemoveEmptyInstrumentChanges(Score score)
    {
        foreach (var beat in Building.ScoreFacts.AllBeats(score))
        {
            var emptyChanges = beat.Automations.Where(Building.SoundCarrier.IsEmptyInstrumentChange).ToList();
            foreach (var change in emptyChanges)
            {
                beat.Automations.Remove(change);
            }
        }
    }
}

/// <summary>
/// alphaTab can loop forever on rare content. Its writers and its finish step after bars or tracks moved run under this
/// limit, so such a part or song fails with a clear reason instead of blocking the batch.
/// The stuck work cannot be stopped in .NET, so it runs on a background thread that ends with the program.
/// </summary>
public static class TimeLimit
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    // States of one piece of work, so "stuck" is counted once and uncounted once even when both sides race.
    private const int Waiting = 0;
    private const int GaveUp = 1;
    private const int Ended = 2;

    private static int stuckCount;

    /// <summary>Work that passed its time limit and is still running in the background; each keeps one processor core busy.</summary>
    public static int StuckCount => Volatile.Read(ref stuckCount);

    public static T Run<T>(Func<T> work, string whatFailed) => Run(work, whatFailed, Limit);

    public static T Run<T>(Func<T> work, string whatFailed, TimeSpan limit)
    {
        T? result = default;
        Exception? failure = null;
        int state = Waiting;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                if (Interlocked.Exchange(ref state, Ended) == GaveUp)
                {
                    Interlocked.Decrement(ref stuckCount);
                }
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
        if (!thread.Join(limit))
        {
            if (Interlocked.CompareExchange(ref state, GaveUp, Waiting) == Waiting)
            {
                Interlocked.Increment(ref stuckCount);
            }

            throw new InvalidDataException($"{whatFailed} within {limit.TotalSeconds:0} seconds, so ScoreShaper stopped it. {ErrorText.TryAgainOrSupport}");
        }

        if (failure != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result!;
    }
}
