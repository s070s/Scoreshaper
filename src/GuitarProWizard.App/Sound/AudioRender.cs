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

    /// <summary>The end of the tail over which the sound fades to silence: a long cymbal or bell still sounds where the file stops.</summary>
    private const int FadeMilliseconds = 500;

    private const int BlockSamples = 4096;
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
        var sounding = new SoundingKeys();
        var drums = start.Sound.Drums;
        int? drumPan = drums.PanChunk(silent);
        // As the player does: the drum channel is at full when something sounds on it.
        if (drums.HasNotes || start.CountIn is not null)
        {
            settings.Add(new TimedMessage(0, DrumMix.FullVolumeSetting.Packed));
        }

        // The player's tolerance at both edges: the note times are whole microseconds, a start worked out from the tempo is not.
        double stretchStart = from - PlaybackEngine.EdgeToleranceMilliseconds;
        double noteOnsBefore = (start.Until ?? double.PositiveInfinity) - PlaybackEngine.EdgeToleranceMilliseconds;
        var events = start.Sound.Events;
        for (int index = 0; index < events.Count; index++)
        {
            SoundEvent message = events[index];
            if (message.Milliseconds < stretchStart)
            {
                if (message.Kind is not (SoundEvent.NoteOnKind or SoundEvent.NoteOffKind) && drums.AsSent(index, message, drumPan) is { } setting)
                {
                    settings.Add(new TimedMessage(0, setting.Packed));
                }

                continue;
            }

            if (start.Until is { } limit && message.Milliseconds >= limit)
            {
                break;
            }

            bool belongsAfterTheEnd = message.IsNoteOn && message.Milliseconds >= noteOnsBefore;
            if (belongsAfterTheEnd || drums.AsSent(index, message, drumPan) is not { } sounded)
            {
                continue;
            }

            Add(song, sounded, lead + Math.Max(0, message.Milliseconds - from), silent, sounding);
        }

        if (start.Until is { } end)
        {
            song.AddRange(sounding.EndAll().SelectMany(ended => NoteOffs(ended.Channel, ended.Key, ended.Offs, lead + end - from)));
        }

        var clicks = start.CountIn?.Clicks.Select(click => new TimedMessage(click.Milliseconds, click.Packed)) ?? [];
        return [.. settings, .. clicks, .. song];
    }

    /// <summary>
    /// Adds the message unless it has no place in the file: a note-on of a silent track, or the note-off of a note that was left out. A note-off waits while
    /// another note of its key sounds (<see cref="SoundingKeys"/>).
    /// </summary>
    private static void Add(List<TimedMessage> song, SoundEvent message, double milliseconds, HashSet<int> silent, SoundingKeys sounding)
    {
        if (message.IsNoteOn)
        {
            if (silent.Contains(message.Chunk))
            {
                return;
            }

            song.AddRange(NoteOffs(message.Channel, message.Data1, sounding.Start(message), milliseconds));
        }
        else if (message.IsNoteOff)
        {
            int offs = sounding.End(message);
            if (offs == 0)
            {
                return;
            }

            song.AddRange(NoteOffs(message.Channel, message.Data1, offs - 1, milliseconds));
        }

        song.Add(new TimedMessage(milliseconds, message.Packed));
    }

    private static IEnumerable<TimedMessage> NoteOffs(int channel, int key, int count, double milliseconds) =>
        Enumerable.Repeat(new TimedMessage(milliseconds, SoundEvent.Of(milliseconds, 0, SoundEvent.NoteOffKind, channel, key, 0).Packed), count);

    /// <summary>
    /// True when the file would hold at least one sound (a song or a track with no notes in the stretch makes no file). The metronome's clicks
    /// count for the file of the whole mix, not for the file of one track; the count-in's clicks never do (they are not in the song's sound).
    /// </summary>
    public static bool HasNotes(PlayStart start, bool isOneTrack) =>
        ChunksWithNotes(start).Any(chunk => !(isOneTrack && chunk == ClickTrack.ClickChunk));

    /// <summary>The MIDI tracks with a note in the stretch, without the silent ones: one pass over the events for all tracks.</summary>
    public static HashSet<int> ChunksWithNotes(PlayStart start)
    {
        var silent = start.SilentChunks.ToHashSet();
        double stretchStart = start.Milliseconds - PlaybackEngine.EdgeToleranceMilliseconds;
        double noteOnsBefore = (start.Until ?? double.PositiveInfinity) - PlaybackEngine.EdgeToleranceMilliseconds;
        return [.. start.Sound.Events
            .Where(message => message.IsNoteOn && message.Milliseconds >= stretchStart && message.Milliseconds < noteOnsBefore && !silent.Contains(message.Chunk))
            .Select(message => message.Chunk)];
    }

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
        int fadeSamples = Math.Min(total, SamplesAt(FadeMilliseconds, synth.SampleRate));
        FadeToSilence(left.AsSpan(total - fadeSamples));
        FadeToSilence(right.AsSpan(total - fadeSamples));
        return new RenderedSound(left, right, synth.SampleRate);
    }

    /// <summary>Lowers the samples evenly, down to zero at the last one.</summary>
    private static void FadeToSilence(Span<float> samples)
    {
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] *= (samples.Length - 1 - index) / (float)samples.Length;
        }
    }

    /// <summary>The length of the song part of the file in milliseconds: the count-in and the stretch played (the whole song up to its last message when no end is given).</summary>
    public static double SongMillisecondsOf(PlayStart start) =>
        (start.CountIn?.LengthMilliseconds ?? 0) + Math.Max(0, (start.Until ?? start.Sound.LengthMilliseconds) - start.Milliseconds);

    private static int SamplesAt(double milliseconds, int sampleRate) => (int)Math.Ceiling(milliseconds * sampleRate / MillisecondsPerSecond);
}
