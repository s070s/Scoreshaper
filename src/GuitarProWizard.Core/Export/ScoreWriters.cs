using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Export;

/// <summary>Guitar Pro 7 ".gp" bytes (opens in Guitar Pro 7 and 8).</summary>
public static class GuitarProWriter
{
    public const string Extension = ".gp";

    private const int LowestMidiPitch = 0;
    private const int HighestMidiPitch = 127;

    public static byte[] ToBytes(Score score)
    {
        try
        {
            return TimeLimit.Run(() => AlphaTabBytes.ExportGuitarPro(score), "The Guitar Pro writer (alphaTab) did not finish for this part");
        }
        catch (Exception error) when (error is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            string hint = HasPitchOutsideMidiRange(score)
                ? " A note in this part sounds outside the normal pitch range (0-127)."
                : "";
            throw new InvalidDataException($"The Guitar Pro writer (alphaTab) could not save this part.{hint}", error);
        }
    }

    private static bool HasPitchOutsideMidiRange(Score score)
    {
        var notes = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
        return notes.Any(note => !note.IsPercussion && (note.RealValue < LowestMidiPitch || note.RealValue > HighestMidiPitch));
    }
}

/// <summary>Standard MIDI File type 1 ".mid" bytes with all tracks of the score.</summary>
public static class MidiWriter
{
    public const string Extension = ".mid";

    public static byte[] ToBytes(Score score) =>
        TimeLimit.Run(() => Generate(score), "The MIDI writer (alphaTab) did not finish for this part");

    private static byte[] Generate(Score score)
    {
        var midiFile = new MidiFile { Format = MidiFileFormat.MultiTrack };
        // SMF1 mode: MIDI 2.0 note-bend events cannot be stored in a standard MIDI file.
        var handler = new AlphaSynthMidiFileHandler(midiFile, true);
        var generator = new MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), handler);
        generator.Generate();
        return AlphaTabBytes.ToArray(midiFile.ToBinary());
    }
}

/// <summary>
/// alphaTab can loop forever on rare content; such a part fails with a clear reason instead of blocking the batch.
/// The stuck work cannot be stopped in .NET, so it runs on a background thread that ends with the program.
/// </summary>
public static class TimeLimit
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public static T Run<T>(Func<T> work, string whatFailed)
    {
        T? result = default;
        Exception? failure = null;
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
        })
        {
            IsBackground = true,
        };
        thread.Start();
        if (!thread.Join(Limit))
        {
            throw new InvalidDataException($"{whatFailed} within {Limit.TotalSeconds:0} seconds and was stopped.");
        }

        if (failure != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result!;
    }
}
