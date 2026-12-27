using AlphaTab.Midi;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab's MIDI handler, remembering which note-off belongs to which note-on. All notes of one pitch share one key, so the pair cannot be read
/// from the events afterwards. Everything but the notes goes straight to alphaTab's own handler.
/// </summary>
internal sealed class PairedNotesHandler(MidiFile midiFile) : IMidiFileHandler
{
    private const double HighestMidiValue = 127;

    // alphaTab's own limit, one above what a file can hold; LegatoSlideWheel puts every value inside the file's range.
    private const double HighestWheelValue = 16384;

    public AlphaSynthMidiFileHandler Inner { get; } = new(midiFile, true); // SMF1 mode: MIDI 2.0 note-bend events cannot be stored in a standard MIDI file.

    public Dictionary<NoteOnEvent, NoteOffEvent> Pairs { get; } = [];

    // As alphaTab's handler writes a note, keeping the two events.
    public void AddNote(double track, double start, double length, double key, double velocity, double channel)
    {
        start += Inner.TickShift;
        var on = new NoteOnEvent(track, start, channel, Math.Clamp(key, 0, HighestMidiValue), Math.Clamp(velocity, 0, HighestMidiValue));
        var off = new NoteOffEvent(track, start + length, channel, Math.Clamp(key, 0, HighestMidiValue), Math.Clamp(velocity, 0, HighestMidiValue));
        midiFile.AddEvent(on);
        midiFile.AddEvent(off);
        Pairs[on] = off;
    }

    // alphaTab moves the whole song later to make room for grace notes before the first beat. Not done: OpeningGraces gives them their room.
    public void AddTickShift(double tickShift)
    {
    }

    public void AddTimeSignature(double tick, double timeSignatureNumerator, double timeSignatureDenominator) =>
        Inner.AddTimeSignature(tick, timeSignatureNumerator, timeSignatureDenominator);

    public void AddRest(double track, double tick, double channel) => Inner.AddRest(track, tick, channel);

    // The loudest level and the farthest pan of the song give 128, one more than a file can hold.
    public void AddControlChange(double track, double tick, double channel, ControllerType controller, double value) =>
        Inner.AddControlChange(track, tick, channel, controller, Math.Min(value, HighestMidiValue));

    public void AddProgramChange(double track, double tick, double channel, double program) => Inner.AddProgramChange(track, tick, channel, program);

    public void AddTempo(double tick, double tempo) => Inner.AddTempo(tick, tempo);

    /// <summary>For each wheel event that one note made, that note's key.</summary>
    public Dictionary<PitchBendEvent, double> WheelKeys { get; } = [];

    // As alphaTab's handler writes it without MIDI 2.0 (one wheel for the channel), keeping the event and its key.
    public void AddNoteBend(double track, double tick, double channel, double key, double value)
    {
        var bend = new PitchBendEvent(track, tick + Inner.TickShift, channel, Math.Floor(Math.Min(value, HighestWheelValue)));
        midiFile.AddEvent(bend);
        WheelKeys[bend] = key;
    }

    /// <summary>The wheel events made for a whole channel: the whammy bar and the vibrato of a beat.</summary>
    public HashSet<PitchBendEvent> ChannelBends { get; } = [];

    // As alphaTab's handler writes it, keeping the event.
    public void AddBend(double track, double tick, double channel, double value)
    {
        var bend = new PitchBendEvent(track, tick + Inner.TickShift, channel, Math.Floor(Math.Min(value, HighestWheelValue)));
        midiFile.AddEvent(bend);
        ChannelBends.Add(bend);
    }

    public void FinishTrack(double track, double tick) => Inner.FinishTrack(track, tick);
}
