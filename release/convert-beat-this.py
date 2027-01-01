"""Converts the beat_this "small0" model (CPJKU/beat_this, MIT) to the ONNX file the Audio Add-on ships.

The PyTorch checkpoint is downloaded into a temp folder, checked against the SHA-256 pinned below, converted and then left
there: it is never kept in the repository. The ONNX file is written to src/GuitarProWizard.AudioAddon/models/ and its SHA-256 is
printed; release/model-sources.md records it and tests/GuitarProWizard.Tests/Audio/ModelFilesTests.cs pins it.

Run it in a fresh virtual environment (never the global Python), with the packages and versions listed in release/model-sources.md:

    py -3.12 -m venv <temp>/venvs/au2
    <temp>/venvs/au2/Scripts/pip install torch torchaudio numpy einops rotary-embedding-torch soxr onnx onnxruntime onnxscript
    git clone https://github.com/CPJKU/beat_this <temp>/downloads/beatthis/src     (then: git checkout <commit in model-sources.md>)
    <temp>/venvs/au2/Scripts/python -I release/convert-beat-this.py --source <temp>/downloads/beatthis/src --work <temp>/downloads/beatthis

The same torch, onnx and beat_this versions give the same file, byte for byte; the script runs the export twice and refuses
to finish when the two files differ.
"""

import argparse
import hashlib
import shutil
import sys
import urllib.request
from pathlib import Path

CHECKPOINT_NAME = "small0"
CHECKPOINT_URL = "https://cloud.cp.jku.at/public.php/dav/files/7ik4RrBKTS273gp/small0.ckpt"
CHECKPOINT_SHA256 = "6074be2c4d490c5f6101fcc374a1ec72ae93456e23bb6019783b849f5dc7d47b"
OUTPUT_NAME = "beat_this_small0.onnx"
OPSET = 17
SPECTROGRAM_BINS = 128  # the model's input is (batch, frames, 128 mel bins); the frontend that makes it lives in the add-on
EXAMPLE_FRAMES = 1500  # a 30 s excerpt at 50 frames a second, the length the model was trained on
CHECK_FRAMES = (300, 1500, 2203)  # the converted file must also agree with PyTorch on other lengths
MAX_DIFFERENCE = 1e-3

REPOSITORY_FOLDER = Path(__file__).resolve().parent.parent
DEFAULT_OUTPUT = REPOSITORY_FOLDER / "src" / "GuitarProWizard.AudioAddon" / "models" / OUTPUT_NAME


def sha256_of(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def download_checkpoint(work_folder):
    checkpoint = work_folder / f"beat_this-{CHECKPOINT_NAME}.ckpt"
    if not checkpoint.exists():
        print(f"Downloading {CHECKPOINT_URL}")
        urllib.request.urlretrieve(CHECKPOINT_URL, checkpoint)
    actual = sha256_of(checkpoint)
    if actual != CHECKPOINT_SHA256:
        sys.exit(f"The checkpoint has SHA-256 {actual}, not the pinned {CHECKPOINT_SHA256}; nothing was converted.")
    print(f"Checkpoint {checkpoint.name}: {checkpoint.stat().st_size} bytes, SHA-256 {actual}")
    return checkpoint


def as_tuple_model(model):
    """The model answers with a dictionary; ONNX wants plain outputs: (beat, downbeat) logits."""
    import torch

    class BeatAndDownbeat(torch.nn.Module):
        def __init__(self, inner):
            super().__init__()
            self.inner = inner

        def forward(self, spectrogram):
            answer = self.inner(spectrogram)
            return answer["beat"], answer["downbeat"]

    return BeatAndDownbeat(model).eval()


def export(model, output):
    import torch

    example = torch.zeros(1, EXAMPLE_FRAMES, SPECTROGRAM_BINS)
    torch.onnx.export(
        model,
        (example,),
        str(output),
        opset_version=OPSET,
        dynamo=False,
        input_names=["spectrogram"],
        output_names=["beat", "downbeat"],
        dynamic_axes={
            "spectrogram": {0: "batch", 1: "frames"},
            "beat": {0: "batch", 1: "frames"},
            "downbeat": {0: "batch", 1: "frames"},
        },
    )


def check_against_torch(model, output):
    import numpy
    import onnxruntime
    import torch

    session = onnxruntime.InferenceSession(str(output), providers=["CPUExecutionProvider"])
    generator = torch.Generator().manual_seed(1234)
    for frames in CHECK_FRAMES:
        spectrogram = torch.rand(1, frames, SPECTROGRAM_BINS, generator=generator) * 4
        with torch.no_grad():
            expected_beat, expected_downbeat = model(spectrogram)
        beat, downbeat = session.run(None, {"spectrogram": spectrogram.numpy()})
        difference = max(
            float(numpy.abs(beat - expected_beat.numpy()).max()),
            float(numpy.abs(downbeat - expected_downbeat.numpy()).max()),
        )
        print(f"  {frames} frames: largest difference to PyTorch {difference:.2e}")
        if difference > MAX_DIFFERENCE:
            sys.exit(f"The ONNX file differs from PyTorch by {difference} at {frames} frames; nothing was kept.")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--source", required=True, type=Path, help="a checkout of github.com/CPJKU/beat_this")
    parser.add_argument("--work", required=True, type=Path, help="a temp folder for the checkpoint (outside the repository)")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    arguments = parser.parse_args()

    sys.path.insert(0, str(arguments.source))  # python -I ignores PYTHONPATH
    import onnx
    import torch
    from beat_this.inference import load_model

    arguments.work.mkdir(parents=True, exist_ok=True)
    arguments.output.parent.mkdir(parents=True, exist_ok=True)
    checkpoint = download_checkpoint(arguments.work)

    def fresh_model():
        # A new model for every export: the rotary embedding keeps a cache that the first trace fills.
        return as_tuple_model(load_model(str(checkpoint), "cpu"))

    # Both copies are made and checked in the work folder, so a bad file never takes the place of the shipped one.
    first_copy = arguments.work / OUTPUT_NAME
    second_copy = arguments.work / ("again-" + OUTPUT_NAME)
    export(fresh_model(), first_copy)
    export(fresh_model(), second_copy)
    first_hash, second_hash = sha256_of(first_copy), sha256_of(second_copy)
    if first_hash != second_hash:
        sys.exit(f"Two exports of the same model differ ({first_hash} and {second_hash}); the conversion is not reproducible.")

    print("Checking the ONNX file against PyTorch")
    check_against_torch(fresh_model(), first_copy)

    opsets = {entry.domain or "ai.onnx": entry.version for entry in onnx.load(str(first_copy)).opset_import}
    shutil.copyfile(first_copy, arguments.output)
    print(f"torch {torch.__version__}, onnx {onnx.__version__}")
    print(f"{arguments.output.name}: {arguments.output.stat().st_size} bytes, opset {opsets}, SHA-256 {first_hash}")


if __name__ == "__main__":
    main()
