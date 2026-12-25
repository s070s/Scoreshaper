using AlphaTab.Midi;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab's MIDI handler, remembering which note-off belongs to which note-on. All notes of one pitch share one key, so the pair cannot be read
/// from the events afterwards. Everything but the notes goes straight to alphaTab's own handler.
/// </summary>
internal sealed class PairedNotesHandler(MidiFile midiFile) : IMidiFileHandler
{
    private const double HighestMidiValue = 127;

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

    public void AddControlChange(double track, double tick, double channel, ControllerType controller, double value) =>
        Inner.AddControlChange(track, tick, channel, controller, value);

    public void AddProgramChange(double track, double tick, double channel, double program) => Inner.AddProgramChange(track, tick, channel, program);

    public void AddTempo(double tick, double tempo) => Inner.AddTempo(tick, tempo);

    public void AddNoteBend(double track, double tick, double channel, double key, double value) => Inner.AddNoteBend(track, tick, channel, key, value);

    public void AddBend(double track, double tick, double channel, double value) => Inner.AddBend(track, tick, channel, value);

    public void FinishTrack(double track, double tick) => Inner.FinishTrack(track, tick);
}
