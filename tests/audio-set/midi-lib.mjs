// Small Standard MIDI File reader and writer for the audio test set (no packages needed).
// Reads type 0/1 files into notes with times in seconds; writes type 1 files from tracks of events.

const TICKS_PER_BEAT = 480;
const DEFAULT_TEMPO = 500000; // microseconds per beat (120 BPM)

function readVariableLength(bytes, position) {
    let value = 0;
    let byte;
    do {
        byte = bytes[position];
        position += 1;
        value = (value << 7) | (byte & 0x7f);
    } while (byte & 0x80);
    return [value, position];
}

function writeVariableLength(value) {
    const bytes = [value & 0x7f];
    let rest = value >> 7;
    while (rest > 0) {
        bytes.unshift((rest & 0x7f) | 0x80);
        rest >>= 7;
    }
    return bytes;
}

function readBigEndian(bytes, position, length) {
    let value = 0;
    for (let index = 0; index < length; index += 1) value = value * 256 + bytes[position + index];
    return value;
}

/** Every event of every track with its absolute tick: { tick, track, kind, ... }. */
function readEvents(bytes) {
    const division = readBigEndian(bytes, 12, 2);
    const events = [];
    let position = 14;
    let trackIndex = 0;
    while (position + 8 <= bytes.length) {
        const chunkLength = readBigEndian(bytes, position + 4, 4);
        const isTrack = String.fromCharCode(...bytes.slice(position, position + 4)) === 'MTrk';
        const end = position + 8 + chunkLength;
        if (isTrack) {
            readTrack(bytes, position + 8, end, trackIndex, events);
            trackIndex += 1;
        }
        position = end;
    }
    return { division, events };
}

function readTrack(bytes, start, end, trackIndex, events) {
    let position = start;
    let tick = 0;
    let runningStatus = 0;
    let name = null;
    while (position < end) {
        let delta;
        [delta, position] = readVariableLength(bytes, position);
        tick += delta;
        let status = bytes[position];
        if (status === 0xff) {
            const type = bytes[position + 1];
            let length;
            let dataStart;
            [length, dataStart] = readVariableLength(bytes, position + 2);
            const data = bytes.slice(dataStart, dataStart + length);
            if (type === 0x51) events.push({ tick, track: trackIndex, kind: 'tempo', value: readBigEndian(data, 0, 3) });
            if (type === 0x03 && name === null) name = Buffer.from(data).toString('latin1');
            position = dataStart + length;
            continue;
        }
        if (status === 0xf0 || status === 0xf7) {
            let length;
            let dataStart;
            [length, dataStart] = readVariableLength(bytes, position + 1);
            position = dataStart + length;
            continue;
        }
        if (status & 0x80) {
            runningStatus = status;
            position += 1;
        } else {
            status = runningStatus;
        }
        const type = status & 0xf0;
        const channel = status & 0x0f;
        const dataLength = type === 0xc0 || type === 0xd0 ? 1 : 2;
        const first = bytes[position];
        const second = bytes[position + 1];
        position += dataLength;
        if (type === 0x90 && second > 0) events.push({ tick, track: trackIndex, kind: 'on', channel, pitch: first, velocity: second });
        else if (type === 0x80 || type === 0x90) events.push({ tick, track: trackIndex, kind: 'off', channel, pitch: first });
        else if (type === 0xc0) events.push({ tick, track: trackIndex, kind: 'program', channel, value: first });
    }
    events.push({ tick: 0, track: trackIndex, kind: 'name', value: name });
}

/** Seconds for each tick, following every tempo change. */
function makeTickToSeconds(division, events) {
    const changes = events.filter((event) => event.kind === 'tempo').sort((a, b) => a.tick - b.tick);
    return (tick) => {
        let seconds = 0;
        let lastTick = 0;
        let tempo = DEFAULT_TEMPO;
        for (const change of changes) {
            if (change.tick >= tick) break;
            seconds += ((change.tick - lastTick) * tempo) / division / 1e6;
            lastTick = change.tick;
            tempo = change.value;
        }
        return seconds + ((tick - lastTick) * tempo) / division / 1e6;
    };
}

/**
 * The notes of a MIDI file: { track, trackName, channel, program, isDrum, pitch, start, end } in seconds,
 * plus the first tempo in BPM.
 */
export function readMidiNotes(bytes) {
    const { division, events } = readEvents(bytes);
    events.sort((a, b) => a.tick - b.tick);
    const toSeconds = makeTickToSeconds(division, events);
    const names = new Map(events.filter((event) => event.kind === 'name').map((event) => [event.track, event.value]));
    const programs = new Map();
    const open = new Map();
    const notes = [];
    for (const event of events) {
        if (event.kind === 'program') programs.set(event.channel, event.value);
        if (event.kind !== 'on' && event.kind !== 'off') continue;
        const key = `${event.track}/${event.channel}/${event.pitch}`;
        if (event.kind === 'on') {
            if (!open.has(key)) open.set(key, []);
            open.get(key).push(event);
            continue;
        }
        const started = open.get(key)?.shift();
        if (!started) continue;
        notes.push({
            track: event.track,
            trackName: names.get(event.track) ?? null,
            channel: event.channel,
            program: programs.get(event.channel) ?? 0,
            isDrum: event.channel === 9,
            pitch: event.pitch,
            start: toSeconds(started.tick),
            end: toSeconds(event.tick),
        });
    }
    const firstTempo = events.find((event) => event.kind === 'tempo');
    const bpm = 60e6 / (firstTempo ? firstTempo.value : DEFAULT_TEMPO);
    notes.sort((a, b) => a.start - b.start || a.pitch - b.pitch);
    return { notes, bpm };
}

/**
 * A type 1 MIDI file. Each track: { name, channel, program, events: [{ beat, type: 'note'|'bend', ... }] }.
 * A note: { beat, type: 'note', pitch, beats, velocity }. A bend: { beat, type: 'bend', semitones } (range ±2).
 */
export function writeMidi({ bpm, beatsPerBar = 4, tracks }) {
    const chunks = [conductorTrack(bpm, beatsPerBar), ...tracks.map(instrumentTrack)];
    const header = [0x4d, 0x54, 0x68, 0x64, 0, 0, 0, 6, 0, 1, 0, chunks.length, TICKS_PER_BEAT >> 8, TICKS_PER_BEAT & 0xff];
    return Buffer.from([...header, ...chunks.flat()]);
}

function conductorTrack(bpm, beatsPerBar) {
    const tempo = Math.round(60e6 / bpm);
    const body = [
        0, 0xff, 0x51, 3, (tempo >> 16) & 0xff, (tempo >> 8) & 0xff, tempo & 0xff,
        0, 0xff, 0x58, 4, beatsPerBar, 2, 24, 8,
        0, 0xff, 0x2f, 0,
    ];
    return trackChunk(body);
}

function instrumentTrack(track) {
    const timed = [];
    for (const event of track.events) {
        const tick = Math.round(event.beat * TICKS_PER_BEAT);
        if (event.type === 'note') {
            const endTick = tick + Math.round(event.beats * TICKS_PER_BEAT);
            timed.push({ tick, order: 1, bytes: [0x90 | track.channel, event.pitch, event.velocity ?? 96] });
            timed.push({ tick: endTick, order: 0, bytes: [0x80 | track.channel, event.pitch, 0] });
        } else if (event.type === 'bend') {
            const value = Math.max(0, Math.min(16383, Math.round(8192 + (event.semitones / 2) * 8191)));
            timed.push({ tick, order: 0, bytes: [0xe0 | track.channel, value & 0x7f, value >> 7] });
        }
    }
    timed.sort((a, b) => a.tick - b.tick || a.order - b.order);
    const name = [...Buffer.from(track.name, 'latin1')];
    const body = [0, 0xff, 0x03, ...writeVariableLength(name.length), ...name];
    if (track.channel !== 9) body.push(0, 0xc0 | track.channel, track.program);
    let lastTick = 0;
    for (const event of timed) {
        body.push(...writeVariableLength(event.tick - lastTick), ...event.bytes);
        lastTick = event.tick;
    }
    body.push(0, 0xff, 0x2f, 0);
    return trackChunk(body);
}

function trackChunk(body) {
    const length = body.length;
    return [0x4d, 0x54, 0x72, 0x6b, (length >>> 24) & 0xff, (length >> 16) & 0xff, (length >> 8) & 0xff, length & 0xff, ...body];
}
