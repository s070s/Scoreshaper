"""Transcribes one test-set case with one method and writes the found notes as JSON (for evaluate.mjs).

Usage: python transcribe.py <method> <case folder> <output.json>
Methods:
  whole-basicpitch      Basic Pitch (ONNX) on the full mix, quiet overtones left out
  raw-<method>          a Basic Pitch method without leaving out overtones
  stems-basicpitch      Demucs htdemucs splits the mix; Basic Pitch on the bass, other and vocals stems,
                        band onsets on the drum stem
  truestems-basicpitch  Basic Pitch on the test set's own rendered stems (the best case for "stems first")
  second-cqt            simple spectrum method (no trained model): note starts plus loud pitches in a constant-Q spectrum
  mono-pyin             librosa pYIN pitch track cut into notes (single lines only)
  mono-pesto            PESTO pitch track cut into notes (single lines only)
  drums-bands-whole     drum hits from onsets in three frequency bands of the full mix (no trained model)
  drums-bands-stem      the same on the Demucs drum stem
  tempo-beatthis        beat_this beats and downbeats (small model) on the full mix
  tempo-librosa         librosa beat tracker on the full mix
Every run is limited to 4 threads; the JSON holds the time taken and the peak memory of this process.
"""
import os

THREADS = 4
# The thread limits must be set before numpy, torch and onnxruntime are first imported.
for variable in ("OMP_NUM_THREADS", "MKL_NUM_THREADS", "OPENBLAS_NUM_THREADS", "NUMBA_NUM_THREADS"):
    os.environ[variable] = str(THREADS)

import ctypes
import ctypes.wintypes
import json
import sys
import time
from pathlib import Path

import numpy as np

SAMPLE_RATE = 22050
MIN_NOTE_SECONDS = 0.058  # shortest note kept: a 16th at 140 BPM is 0.107 s


class ProcessMemoryCounters(ctypes.Structure):
    _fields_ = [
        ("cb", ctypes.wintypes.DWORD), ("PageFaultCount", ctypes.wintypes.DWORD),
        ("PeakWorkingSetSize", ctypes.c_size_t), ("WorkingSetSize", ctypes.c_size_t),
        ("QuotaPeakPagedPoolUsage", ctypes.c_size_t), ("QuotaPagedPoolUsage", ctypes.c_size_t),
        ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t), ("QuotaNonPagedPoolUsage", ctypes.c_size_t),
        ("PagefileUsage", ctypes.c_size_t), ("PeakPagefileUsage", ctypes.c_size_t),
    ]


def peak_memory_mb():
    counters = ProcessMemoryCounters()
    counters.cb = ctypes.sizeof(counters)
    get_current_process = ctypes.windll.kernel32.GetCurrentProcess
    get_current_process.restype = ctypes.wintypes.HANDLE
    get_memory_info = ctypes.windll.psapi.GetProcessMemoryInfo
    get_memory_info.argtypes = [ctypes.wintypes.HANDLE, ctypes.POINTER(ProcessMemoryCounters), ctypes.wintypes.DWORD]
    get_memory_info(get_current_process(), ctypes.byref(counters), counters.cb)
    return counters.PeakWorkingSetSize / 1e6


def load_mono(path, sample_rate=SAMPLE_RATE):
    import librosa
    audio, _ = librosa.load(path, sr=sample_rate, mono=True)
    return audio


# ---------- Basic Pitch ----------

def limit_onnx_threads():
    """Basic Pitch makes its own ONNX session; this gives every new session the 4-thread limit."""
    import onnxruntime

    if getattr(onnxruntime, "_limited", False):
        return
    original_session = onnxruntime.InferenceSession

    def limited_session(*args, **kwargs):
        options = kwargs.pop("sess_options", None) or onnxruntime.SessionOptions()
        options.intra_op_num_threads = THREADS
        options.inter_op_num_threads = 1
        return original_session(*args, sess_options=options, **kwargs)

    onnxruntime.InferenceSession = limited_session
    onnxruntime._limited = True


def basic_pitch_notes(audio_path):
    limit_onnx_threads()
    import basic_pitch
    from basic_pitch.inference import predict

    model_path = Path(basic_pitch.__file__).parent / "saved_models" / "icassp_2022" / "nmp.onnx"
    _, _, note_events = predict(str(audio_path), str(model_path), minimum_note_length=MIN_NOTE_SECONDS * 1000)
    notes = [
        {"pitch": int(pitch), "start": float(start), "end": float(end), "isDrum": False, "amplitude": float(amplitude)}
        for start, end, pitch, amplitude, _bends in note_events
    ]
    return notes if KEEP_OVERTONES else drop_quiet_overtones(notes)


# Basic Pitch often adds the octave (12), twelfth (19) and double octave (24) of a guitar note as notes of their own.
OVERTONE_STEPS = (12, 19, 24)
KEEP_OVERTONES = False  # set by the "raw-" methods


def drop_quiet_overtones(notes):
    """Leaves out a note that starts with a louder note 12, 19 or 24 semitones below it (within 50 ms)."""
    kept = []
    for note in notes:
        is_overtone = any(
            note["pitch"] - lower["pitch"] in OVERTONE_STEPS
            and abs(note["start"] - lower["start"]) <= 0.05
            and lower["amplitude"] > note["amplitude"]
            for lower in notes
        )
        if not is_overtone:
            kept.append(note)
    return kept


# ---------- Demucs ----------

def demucs_stems(mix_path, output_folder):
    """Splits the mix into drums, bass, other and vocals; returns the stem WAV paths. Stems made by an earlier method
    on the same case are reused (the time of the split is in the stems-basicpitch result)."""
    names = ("drums", "bass", "other", "vocals")
    cached = {name: output_folder / f"{name}.wav" for name in names}
    if all(path.exists() for path in cached.values()):
        return cached
    import soundfile
    import torch
    from demucs.apply import apply_model
    from demucs.pretrained import get_model

    torch.set_num_threads(THREADS)
    model = get_model("htdemucs")
    model.eval()
    audio, sample_rate = soundfile.read(str(mix_path), dtype="float32", always_2d=True)
    if sample_rate != model.samplerate:
        raise ValueError(f"expected {model.samplerate} Hz, got {sample_rate}")
    wav = torch.from_numpy(audio.T.copy())
    reference = wav.mean(0)
    wav = (wav - reference.mean()) / reference.std()
    with torch.no_grad():
        sources = apply_model(model, wav[None], device="cpu", split=True, overlap=0.25, progress=False)[0]
    sources = sources * reference.std() + reference.mean()
    output_folder.mkdir(parents=True, exist_ok=True)
    paths = {}
    for name, source in zip(model.sources, sources):
        path = output_folder / f"{name}.wav"
        soundfile.write(str(path), source.numpy().T, sample_rate)
        paths[name] = path
    return paths


# ---------- Simple methods without a trained model ----------

def onset_times(audio, sample_rate=SAMPLE_RATE):
    import librosa
    return librosa.onset.onset_detect(y=audio, sr=sample_rate, units="time", backtrack=False)


def cqt_notes(audio_path):
    """At each note start, the pitches whose constant-Q energy jumps up and is loud enough; a note ends at the next
    start where it is no longer loud. A plain signal-processing method, used as the cross-check's second way."""
    import librosa

    audio = load_mono(audio_path)
    hop = 256
    lowest = librosa.note_to_hz("E1")
    spectrum = np.abs(librosa.cqt(audio, sr=SAMPLE_RATE, hop_length=hop, fmin=lowest, n_bins=84, bins_per_octave=12))
    decibels = librosa.amplitude_to_db(spectrum, ref=np.max)
    lowest_pitch = int(round(librosa.hz_to_midi(lowest)))
    starts = onset_times(audio)
    frames = librosa.time_to_frames(starts, sr=SAMPLE_RATE, hop_length=hop)
    loud = decibels > -30
    notes = []
    open_notes = {}
    for start, frame in zip(starts, frames):
        after = min(decibels.shape[1] - 1, frame + 3)
        before = max(0, frame - 2)
        jump = decibels[:, after] - decibels[:, before]
        column = decibels[:, after]
        # A pitch is a peak of the column (not the shoulder of a neighbour) that is loud and rose.
        peaks = [
            index for index in range(1, len(column) - 1)
            if column[index] >= column[index - 1] and column[index] >= column[index + 1]
            and loud[index, after] and jump[index] > 6
        ]
        peaks = drop_overtones(peaks, column)
        for pitch_index in list(open_notes):
            if not loud[pitch_index, after] or pitch_index in peaks:
                notes.append(make_note(open_notes.pop(pitch_index), start, lowest_pitch + pitch_index))
        for pitch_index in peaks:
            open_notes[pitch_index] = float(start)
    end_time = len(audio) / SAMPLE_RATE
    for pitch_index, start in open_notes.items():
        notes.append(make_note(start, end_time, lowest_pitch + pitch_index))
    return [note for note in notes if note["end"] - note["start"] >= MIN_NOTE_SECONDS]


def drop_overtones(peaks, column):
    """Leaves out a peak 12, 19 or 24 bins above a kept peak that is about as loud (octave, twelfth, double octave)."""
    kept = []
    for index in sorted(peaks):
        is_overtone = any(index - lower in (12, 19, 24) and column[lower] >= column[index] - 3 for lower in kept)
        if not is_overtone:
            kept.append(index)
    return kept


def make_note(start, end, pitch):
    return {"pitch": int(pitch), "start": float(start), "end": float(end), "isDrum": False}


def pitch_track_to_notes(times, midi_pitches, voiced, onsets):
    """Cuts a frame-by-frame pitch track into notes: a new note at a detected start or where the rounded pitch
    changes."""
    notes = []
    current = None
    onset_frames = set(np.searchsorted(times, onsets).tolist())
    for index, (time_point, pitch, is_voiced) in enumerate(zip(times, midi_pitches, voiced)):
        rounded = int(round(float(pitch))) if is_voiced and np.isfinite(pitch) else None
        starts_here = index in onset_frames
        if current and (rounded != current["pitch"] or starts_here):
            current["end"] = float(time_point)
            notes.append(current)
            current = None
        if rounded is not None and current is None:
            current = make_note(time_point, time_point, rounded)
    if current:
        current["end"] = float(times[-1])
        notes.append(current)
    return [note for note in notes if note["end"] - note["start"] >= MIN_NOTE_SECONDS]


def pyin_notes(audio_path):
    import librosa

    audio = load_mono(audio_path)
    hop = 256
    frequencies, voiced, _ = librosa.pyin(
        audio, sr=SAMPLE_RATE, fmin=librosa.note_to_hz("E1"), fmax=librosa.note_to_hz("C7"), hop_length=hop
    )
    times = librosa.times_like(frequencies, sr=SAMPLE_RATE, hop_length=hop)
    return pitch_track_to_notes(times, librosa.hz_to_midi(frequencies), voiced, onset_times(audio))


def pesto_notes(audio_path):
    import pesto
    import torch

    torch.set_num_threads(THREADS)
    audio = load_mono(audio_path)
    step_milliseconds = 10.0
    times, pitches, confidence, _ = pesto.predict(torch.from_numpy(audio), SAMPLE_RATE, step_size=step_milliseconds, convert_to_freq=False)
    seconds = times.numpy() / 1000.0  # PESTO gives the frame times in milliseconds
    # PESTO's confidence is about 0.11 in silence, 0.5-1 on a voice and 0.2-0.3 on a clean guitar.
    voiced = confidence.numpy() > PESTO_VOICED
    return pitch_track_to_notes(seconds, pitches.numpy(), voiced, onset_times(audio))


PESTO_VOICED = 0.15


# Drum pieces by band: kick below 150 Hz, snare 150-2500 Hz, hi-hat above 6000 Hz (General MIDI pitches).
DRUM_BANDS = [("kick", 36, 30, 150), ("snare", 38, 150, 2500), ("hihat", 42, 6000, 11000)]


def band_drum_hits(audio_path):
    import librosa

    audio = load_mono(audio_path)
    hop = 256
    spectrum = np.abs(librosa.stft(audio, n_fft=2048, hop_length=hop))
    frequencies = librosa.fft_frequencies(sr=SAMPLE_RATE, n_fft=2048)
    hits = []
    for _piece, pitch, low, high in DRUM_BANDS:
        band = spectrum[(frequencies >= low) & (frequencies < high)]
        strength = librosa.onset.onset_strength(S=librosa.amplitude_to_db(band, ref=np.max), sr=SAMPLE_RATE, hop_length=hop)
        times = librosa.onset.onset_detect(onset_envelope=strength, sr=SAMPLE_RATE, hop_length=hop, units="time", delta=0.2)
        hits.extend({"pitch": pitch, "start": float(moment), "end": float(moment) + 0.1, "isDrum": True} for moment in times)
    return sorted(hits, key=lambda hit: hit["start"])


# ---------- Tempo, bars and key ----------

def tempo_from_beats(beats):
    if len(beats) < 2:
        return None
    return float(60.0 / np.median(np.diff(beats)))


def beats_per_bar(beats, downbeats):
    if len(downbeats) < 2:
        return None
    counts = [int(np.sum((beats >= first) & (beats < second))) for first, second in zip(downbeats[:-1], downbeats[1:])]
    return int(np.median(counts))


def beat_this_tempo(audio_path):
    import torch
    from beat_this.inference import File2Beats

    torch.set_num_threads(THREADS)
    beats, downbeats = File2Beats(checkpoint_path="small0", device="cpu", dbn=False)(str(audio_path))
    return {"bpm": tempo_from_beats(beats), "beats": len(beats), "downbeats": len(downbeats), "beatsPerBar": beats_per_bar(beats, downbeats)}


def librosa_tempo(audio_path):
    import librosa

    audio = load_mono(audio_path)
    _, beats = librosa.beat.beat_track(y=audio, sr=SAMPLE_RATE, units="time")
    return {"bpm": tempo_from_beats(beats), "beats": len(beats)}


MAJOR_PROFILE = np.array([6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88])
MINOR_PROFILE = np.array([6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17])


def key_of_notes(notes):
    """Krumhansl-Kessler key profiles on note durations (pitched notes only); reported as tonic + mode."""
    weights = np.zeros(12)
    for note in notes:
        if not note["isDrum"]:
            weights[note["pitch"] % 12] += note["end"] - note["start"]
    if weights.sum() == 0:
        return None
    best = None
    for tonic in range(12):
        for mode, profile in (("major", MAJOR_PROFILE), ("minor", MINOR_PROFILE)):
            correlation = np.corrcoef(weights, np.roll(profile, tonic))[0, 1]
            if best is None or correlation > best[0]:
                best = (correlation, tonic, mode)
    return {"tonic": best[1], "mode": best[2]}


# ---------- Methods ----------

def run(method, case_folder, work_folder):
    mix = case_folder / "mix.wav"
    stems_folder = case_folder / "stems"
    if method == "whole-basicpitch":
        return {"notes": basic_pitch_notes(mix), "pitched": True}
    if method == "stems-basicpitch":
        stems = demucs_stems(mix, work_folder / "demucs" / case_folder.name)
        notes = []
        for name in ("bass", "other", "vocals"):
            notes.extend(basic_pitch_notes(stems[name]))
        notes.extend(band_drum_hits(stems["drums"]))
        return {"notes": notes, "pitched": True}
    if method == "truestems-basicpitch":
        notes = []
        for stem in sorted(stems_folder.glob("*.wav")):
            notes.extend(band_drum_hits(stem) if stem.stem == "drums" else basic_pitch_notes(stem))
        return {"notes": notes, "pitched": True}
    if method == "second-cqt":
        return {"notes": cqt_notes(mix), "pitched": True}
    if method == "mono-pyin":
        return {"notes": pyin_notes(mix), "pitched": True}
    if method == "mono-pesto":
        return {"notes": pesto_notes(mix), "pitched": True}
    if method == "drums-bands-whole":
        return {"notes": band_drum_hits(mix), "drums": True}
    if method == "drums-bands-stem":
        stems = demucs_stems(mix, work_folder / "demucs" / case_folder.name)
        return {"notes": band_drum_hits(stems["drums"]), "drums": True}
    if method == "tempo-beatthis":
        return {"notes": [], **beat_this_tempo(mix)}
    if method == "tempo-librosa":
        return {"notes": [], **librosa_tempo(mix)}
    raise ValueError(f"unknown method {method}")


def main():
    if len(sys.argv) != 4:
        print(__doc__)
        sys.exit(1)
    method, case_folder, output_path = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    if method.startswith("raw-"):
        global KEEP_OVERTONES
        KEEP_OVERTONES = True
        method = method[len("raw-"):]
    work_folder = Path(os.environ.get("SS_AUDIO_WORK", output_path.parent))
    started = time.perf_counter()
    result = run(method, case_folder, work_folder)
    result["seconds"] = round(time.perf_counter() - started, 2)
    if any(not note["isDrum"] for note in result["notes"]):
        result["key"] = key_of_notes(result["notes"])
    result["peakMB"] = round(peak_memory_mb())
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text(json.dumps(result) + "\n", encoding="utf-8", newline="\n")
    print(f"{method} {case_folder.name}: {len(result['notes'])} notes, {result['seconds']} s, {result['peakMB']} MB")


if __name__ == "__main__":
    main()
