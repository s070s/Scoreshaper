"""Level of the Demucs drum stem against the whole mix, per case: tells audio with drums from audio without.

Usage: python measure-drum-levels.py <cases folder> <Demucs stems folder (SS_AUDIO_WORK/demucs)> <output.json>
"""
import json
import sys
from pathlib import Path

import numpy as np
import soundfile


def level(samples):
    return float(np.sqrt(np.mean(np.square(samples))))


def main():
    if len(sys.argv) != 4:
        print(__doc__)
        sys.exit(1)
    cases_folder, stems_folder, output_path = (Path(argument) for argument in sys.argv[1:])
    levels = {}
    for case_stems in sorted(path for path in stems_folder.iterdir() if (path / "drums.wav").exists()):
        mix, _ = soundfile.read(str(cases_folder / case_stems.name / "mix.wav"))
        drums, _ = soundfile.read(str(case_stems / "drums.wav"))
        levels[case_stems.name] = round(20 * np.log10(level(drums) / level(mix)), 1)
        print(f"{case_stems.name:18s} drum stem against the mix: {levels[case_stems.name]:6.1f} dB")
    output_path.write_text(json.dumps(levels, indent=1) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
