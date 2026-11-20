using System.IO.Compression;
using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Export;

/// <summary>Guitar Pro 7 ".gp" bytes (opens in Guitar Pro 7 and 8).</summary>
public static class GuitarProWriter
{
    public const string Extension = ".gp";

    public static byte[] ToBytes(Score score)
    {
        try
        {
            byte[] written = TimeLimit.Run(() => AlphaTabBytes.ExportGuitarPro(score), "The Guitar Pro writer (alphaTab) did not finish for this part");
            return WithRightChecksums(written);
        }
        catch (Exception error) when (error is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            string hint = HasPitchOutsideMidiRange(score)
                ? " A note in this part sounds outside the normal pitch range (0-127)."
                : "";
            throw new InvalidDataException($"The Guitar Pro writer (alphaTab) could not save this part.{hint}", error);
        }
    }

    /// <summary>
    /// alphaTab's zip writer stores a wrong CRC-32 for every entry, which 7-Zip and unzip report as "bad CRC". Packing the
    /// same entries again with the .NET zip classes stores the right ones; the content is not changed.
    /// </summary>
    private static byte[] WithRightChecksums(byte[] alphaTabZip)
    {
        using var input = new ZipArchive(new MemoryStream(alphaTabZip), ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var repacked = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                var newEntry = repacked.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                using var from = entry.Open();
                using var to = newEntry.Open();
                from.CopyTo(to);
            }
        }

        return output.ToArray();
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

        if (format != OutputFormat.Midi)
        {
            extensions.Add(GuitarProWriter.Extension);
        }

        if (format != OutputFormat.GuitarPro)
        {
            extensions.Add(MidiWriter.Extension);
        }

        if (makeSheets)
        {
            extensions.Add(Sheets.SheetWriter.Extension);
        }

        return extensions;
    }
}

/// <summary>Standard MIDI File type 1 ".mid" bytes with all tracks of the score.</summary>
public static class MidiWriter
{
    public const string Extension = ".mid";

    public static byte[] ToBytes(Score score) =>
        TimeLimit.Run(() => Generate(score), "The MIDI writer (alphaTab) did not finish for this part");

    /// <summary>Runs alphaTab's MIDI writer on this thread (ToBytes adds the time limit; the warm-up calls this directly).</summary>
    internal static byte[] Generate(Score score)
    {
        RemoveEmptyInstrumentChanges(score);
        var midiFile = new MidiFile { Format = MidiFileFormat.MultiTrack };
        // SMF1 mode: MIDI 2.0 note-bend events cannot be stored in a standard MIDI file.
        var handler = new AlphaSynthMidiFileHandler(midiFile, true);
        var generator = new MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), handler);
        generator.Generate();
        return MidiTrackEndFixer.Fix(AlphaTabBytes.ToArray(midiFile.ToBinary()));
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
/// alphaTab can loop forever on rare content; such a part fails with a clear reason instead of blocking the batch.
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

            throw new InvalidDataException($"{whatFailed} within {limit.TotalSeconds:0} seconds and was stopped.");
        }

        if (failure != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result!;
    }
}
