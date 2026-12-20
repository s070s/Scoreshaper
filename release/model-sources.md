# Audio Add-on: model files and where they come from

The Audio Add-on ships two ONNX model files in its `models` folder (source: `src/GuitarProWizard.AudioAddon/models/`). Each has a
SHA-256 that the add-on checks before it uses the file (`ModelFiles.cs`, `OnnxModel.cs`) and that
`tests/GuitarProWizard.Tests/Audio/ModelFilesTests.cs` pins. When a file changes, change all four places (this file, `ModelFiles.cs`,
the test, and the file itself) in one commit.

Downloaded on 2026-12-20 (all downloads went to a temp folder, never into the repository).

## Basic Pitch (notes) - `basic_pitch_nmp.onnx`

| | |
|---|---|
| What | Spotify's Basic Pitch note model, the file `nmp.onnx`, unchanged (only the file name got the prefix `basic_pitch_`) |
| Source | https://github.com/spotify/basic-pitch, tag `v0.4.0` (commit `9991303bba609a3b93089d13ec80d1d495083596`), path `basic_pitch/saved_models/icassp_2022/nmp.onnx` |
| Same file in | the official wheel `basic_pitch-0.4.0-py2.py3-none-any.whl` on PyPI (wheel SHA-256 `738adb503aae7fdfc7d1e1511aa0ce35052315f260a19531ef4c356708425db0`) |
| Licence | Apache-2.0 (the repository's `LICENSE`) with its `NOTICE`; both texts are in the add-on's `THIRD-PARTY-NOTICES.txt` |
| Size | 230444 bytes (0.23 MB) |
| SHA-256 | `2c3c1d144bfa61ad236e92e169c13535c880469a12a047d4e73451f2c059a0ec` |
| Format | ONNX opset 15 (`ai.onnx.ml` 2), IR 8, made with tf2onnx 1.15.1 by Spotify |
| Input | `serving_default_input_2:0`, shape (batch, 43844, 1): 2 s of mono sound at 22050 Hz |
| Outputs | `StatefulPartitionedCall:1` notes (172 frames x 88 notes from MIDI 21), `:2` onsets (172 x 88), `:0` contours (172 x 264) |
| Training-data note | trained partly on research-only music (see docs/research/AUDIO-RESEARCH.md); the owner accepted this on 2026-12-20 |

## beat_this small (beats and downbeats) - `beat_this_small0.onnx`

| | |
|---|---|
| What | The "small0" model of Beat This! (about 8 MB), converted from PyTorch to ONNX by `release/convert-beat-this.py` |
| Source code | https://github.com/CPJKU/beat_this, commit `b95c8ab0c58c2d9fcfd40508ae8dffbc05ac4f5c` (version 1.1.0) |
| Checkpoint | https://cloud.cp.jku.at/public.php/dav/files/7ik4RrBKTS273gp/small0.ckpt, 8451101 bytes, SHA-256 `6074be2c4d490c5f6101fcc374a1ec72ae93456e23bb6019783b849f5dc7d47b` (the script refuses any other file; the checkpoint is not kept in the repository) |
| Licence | MIT, copyright (c) 2024 Institute of Computational Perception, JKU Linz, Austria (code and weights; the authors warn that some training audio is copyrighted or under limited Creative Commons licences) |
| Size | 10555598 bytes (10.1 MB; the ONNX file holds the weights as 32-bit numbers plus the graph) |
| SHA-256 | `79e48ca6496e702037377546e542618c57e8d9a347fc381edcb424850fde5906` |
| Format | ONNX opset 17, exported with the classic exporter (`dynamo=False`) and dynamic batch and frame axes |
| Input | `spectrogram`, shape (batch, frames, 128): the log-mel spectrogram at 50 frames a second (the add-on computes it) |
| Outputs | `beat` and `downbeat`, shape (batch, frames): logits, one value per frame |
| Check | the script compares the ONNX file with PyTorch at 300, 1500 and 2203 frames; the largest difference was 4.5e-06 |

### Reproducing the conversion

The same package versions give the same file, byte for byte. The script exports twice and refuses to finish when the two files
differ, so it proves its own hash on every run. Versions used for the recorded hash:

- Python 3.12.11 in a fresh virtual environment (`python -I`)
- torch 2.16.0+cpu, onnx 1.24.0, onnxruntime 1.32.0, onnxscript 0.7.2, numpy 2.5.5, einops 0.8.2, rotary-embedding-torch 0.9.2, soxr 1.2.0

```
uv venv <temp>\venvs\au2 --python 3.12
uv pip install --python <temp>\venvs\au2\Scripts\python.exe --index-url https://download.pytorch.org/whl/cpu --extra-index-url https://pypi.org/simple --index-strategy unsafe-best-match torch torchaudio numpy einops rotary-embedding-torch soxr onnx onnxruntime onnxscript
git clone https://github.com/CPJKU/beat_this <temp>\downloads\beatthis\src   (then check out b95c8ab0c58c2d9fcfd40508ae8dffbc05ac4f5c)
<temp>\venvs\au2\Scripts\python.exe -I release\convert-beat-this.py --source <temp>\downloads\beatthis\src --work <temp>\downloads\beatthis
```

It writes `src/GuitarProWizard.AudioAddon/models/beat_this_small0.onnx` and prints its SHA-256.

## ONNX Runtime (runs both models)

Microsoft.ML.OnnxRuntime 1.32.0 (CPU), MIT, from NuGet; the add-on ships only its managed DLL and the win-x64 `onnxruntime.dll`.
The package's own third-party notices file is copied into the add-on's folder by `release/make-addon.ps1`.
