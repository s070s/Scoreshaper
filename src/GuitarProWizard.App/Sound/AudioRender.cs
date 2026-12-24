using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using MeltySynth;

namespace GuitarProWizard.App.Sound;

/// <summary>One channel message at its time in the audio file (milliseconds from the start of the file).</summary>
public readonly record struct TimedMessage(double Milliseconds, int Packed);

/// <summary>
/// Makes the song's audio without a sound device: the messages the player sends (<see cref="PlayStart"/>: the sound with the metronome's clicks, the silent tracks,
/// the count-in, the stretch to play) are put in order with their times in the file, and the sampled synth renders them to arrays. Nothing here is random, so the
/// same song gives the same samples every time.
/// </summary>
public static class AudioRender
{
    /// <summary>The seconds after the last note that the file goes on, so the sound rings out (two seconds).</summary>
    public const int TailMilliseconds = 2000;

    private const int ChannelCount = 16;
    private const int KeyCount = 128;
    private const int BlockSamples = 4096;
    private const int KindMask = 0xF0;
    private const int DataMask = 0x7F;
    private const int VelocityShift = 16;
    private const double MillisecondsPerSecond = 1000.0;
    private const double WholePercent = 100.0;

    /// <summary>
    /// The messages of the file in time order. The count-in's clicks come first, then the settings of the place playing starts at (instrument, volume, pan, bend: the
    /// notes before it are left out), then the song from there; a note of a silent track is left out with its note-off, and a note still sounding at the end of
    /// the stretch is ended there. The song's time <see cref="PlayStart.Milliseconds"/> is the time after the count-in.
    /// </summary>
    public static IReadOnlyList<TimedMessage> MessagesOf(PlayStart start)
    {
        double from = start.Milliseconds;
        double lead = start.CountIn?.LengthMilliseconds ?? 0;
        var silent = start.SilentChunks.ToHashSet();
        var settings = new List<TimedMessage>();
        var song = new List<TimedMessage>();
        var sounding = new int[ChannelCount, KeyCount];
        // The player's tolerance at both edges: the note times are whole microseconds, a start worked out from the tempo is not.
        double stretchStart = from - PlaybackEngine.EdgeToleranceMilliseconds;
        double noteOnsBefore = (start.Until ?? double.PositiveInfinity) - PlaybackEngine.EdgeToleranceMilliseconds;
        foreach (SoundEvent message in start.Sound.Events)
        {
            if (message.Milliseconds < stretchStart)
            {
                if (message.Kind is not (SoundEvent.NoteOnKind or SoundEvent.NoteOffKind))
                {
                    settings.Add(new TimedMessage(0, message.Packed));
                }

                continue;
            }

            if (start.Until is { } limit && message.Milliseconds >= limit)
            {
                break;
            }

            bool belongsAfterTheEnd = message.IsNoteOn && message.Milliseconds >= noteOnsBefore;
            if (belongsAfterTheEnd || IsLeftOut(message, silent, sounding))
            {
                continue;
            }

            song.Add(new TimedMessage(lead + Math.Max(0, message.Milliseconds - from), message.Packed));
        }

        if (start.Until is { } end)
        {
            song.AddRange(EndsOfSoundingNotes(sounding, lead + end - from));
        }

        var clicks = start.CountIn?.Clicks.Select(click => new TimedMessage(click.Milliseconds, click.Packed)) ?? [];
        return [.. settings, .. clicks, .. song];
    }

    /// <summary>True when the message has no place in the file: a note-on of a silent track, or the note-off of a note that was left out. Counts the notes that sound.</summary>
    private static bool IsLeftOut(SoundEvent message, HashSet<int> silent, int[,] sounding)
    {
        if (message.IsNoteOn)
        {
            if (silent.Contains(message.Chunk))
            {
                return true;
            }

            sounding[message.Channel, message.Data1]++;
        }
        else if (message.IsNoteOff)
        {
            if (sounding[message.Channel, message.Data1] == 0)
            {
                return true;
            }

            sounding[message.Channel, message.Data1]--;
        }

        return false;
    }

    private static IEnumerable<TimedMessage> EndsOfSoundingNotes(int[,] sounding, double milliseconds)
    {
        for (int channel = 0; channel < ChannelCount; channel++)
        {
            for (int key = 0; key < KeyCount; key++)
            {
                for (int count = 0; count < sounding[channel, key]; count++)
                {
                    yield return new TimedMessage(milliseconds, SoundEvent.Of(milliseconds, 0, SoundEvent.NoteOffKind, channel, key, 0).Packed);
                }
            }
        }
    }

    /// <summary>True when the file would hold at least one note (a song or a track with no notes in the stretch makes no file).</summary>
    public static bool HasNotes(IReadOnlyList<TimedMessage> messages) => messages.Any(message => (message.Packed & KindMask) == SoundEvent.NoteOnKind && ((message.Packed >> VelocityShift) & DataMask) > 0);

    /// <summary>
    /// Renders the messages with a new synth over the bank, then the tail. <paramref name="progress"/> gets the whole percent done (0 to 100) each time it changes;
    /// a cancelled <paramref name="cancel"/> stops the work with an <see cref="OperationCanceledException"/>.
    /// </summary>
    public static RenderedSound Render(SoundFont bank, IReadOnlyList<TimedMessage> messages, double songMilliseconds, Action<int>? progress, CancellationToken cancel)
    {
        var synth = new SampledSynth(bank);
        int total = SamplesAt(songMilliseconds + TailMilliseconds, synth.SampleRate);
        var left = new float[total];
        var right = new float[total];
        int done = 0;
        int lastPercent = -1;
        void RenderTo(int due)
        {
            while (done < due)
            {
                cancel.ThrowIfCancellationRequested();
                int count = Math.Min(BlockSamples, due - done);
                synth.Render(left.AsSpan(done, count), right.AsSpan(done, count));
                done += count;
                int percent = (int)(done * WholePercent / total);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress?.Invoke(percent);
                }
            }
        }

        foreach (TimedMessage message in messages)
        {
            RenderTo(Math.Min(total, SamplesAt(message.Milliseconds, synth.SampleRate)));
            synth.Send(message.Packed);
        }

        RenderTo(total);
        return new RenderedSound(left, right, synth.SampleRate);
    }

    /// <summary>The length of the song part of the file in milliseconds: the count-in and the stretch played (the whole song up to its last message when no end is given).</summary>
    public static double SongMillisecondsOf(PlayStart start) =>
        (start.CountIn?.LengthMilliseconds ?? 0) + Math.Max(0, (start.Until ?? start.Sound.LengthMilliseconds) - start.Milliseconds);

    private static int SamplesAt(double milliseconds, int sampleRate) => (int)Math.Ceiling(milliseconds * sampleRate / MillisecondsPerSecond);
}
