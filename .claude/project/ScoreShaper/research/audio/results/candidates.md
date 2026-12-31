# ScoreShaper audio-to-notes add-on: candidate models (research 2026-12-06)

All facts below were read on 2026-12-06 from GitHub (gh api), PyPI JSON, NuGet API, Hugging Face API, the sigsep/magenta/arXiv pages. "not stated" = no official page said it. "NC" = non-commercial data or licence.
Reference limits: add-on <= ~500 MB, RAM <= 4 GB, 3-min mix <= 6 min on a 2017 4-core CPU.
Could not be reached: zenodo.org (all Zenodo-hosted dataset/weight licence pages timed out), onnxruntime GitHub repo (API 404), MT3 checkpoint bucket (404).

## 1. Stem separation

| Name | Code licence | Weights licence | Training data | Sizes | ONNX | Release | Verdict |
|---|---|---|---|---|---|---|---|
| Demucs htdemucs / htdemucs_ft / mdx_extra (adefossez/demucs; facebookresearch/demucs archived) | MIT: https://github.com/adefossez/demucs/blob/main/LICENSE | README says "The license of the weights is not clear": https://github.com/adefossez/demucs#license | htdemucs: MUSDB18-HQ + 800 extra songs (README). MUSDB18 tracks are academic-use only; 46 tracks MedleyDB CC BY-NC-SA 4.0 (https://sigsep.github.io/datasets/musdb.html). Extra 800 songs: Meta internal, licence not stated | HF safetensors: htdemucs 84.0 MB, htdemucs_6s 54.9 MB, htdemucs_ft 4x84 MB, mdx_extra 4x167 MB (https://huggingface.co/adefossez/HTDemucs). Wheels: demucs 0.1 MB + torch cp312 win 126.7 MB | Community only: sevagh/demucs.onnx (MIT, last push 2026-02-08, STFT moved outside net): https://github.com/sevagh/demucs.onnx ; no prebuilt .onnx release assets | PyPI 4.1.0 (README: 11/07/2026); repo push 2026-10-26; no GitHub releases | licence doubt: author says weight licence unclear (MUSDB research-only data, Meta data); htdemucs_6s "likely CC-NC-BY" per README. RAM/speed: not stated in README read |
| Open-Unmix (sigsep/open-unmix-pytorch) | MIT: https://github.com/sigsep/open-unmix-pytorch/blob/master/LICENSE | umxl: "only licensed for non-commercial use (CC BY-NC-SA 4.0)" (README https://github.com/sigsep/open-unmix-pytorch#pre-trained-models). umxhq/umx: not stated (Zenodo pages unreachable) | umxl private stems; umxhq MUSDB18-HQ (academic use only per sigsep page) | wheel openunmix 0.04 MB + torch; weight sizes not confirmed | none in repo | v1.3.0 2024-04-16 | out: umxl NC; umxhq trained on research-only MUSDB, weights licence not stated; 4 stems only, quality below Demucs (README table: SDR 5.3) |
| Spleeter 2/4/5 stems (deezer/spleeter) | MIT: https://github.com/deezer/spleeter/blob/master/LICENSE | not stated (README License section covers code only; https://github.com/deezer/spleeter#license) | "large private dataset" (https://github.com/deezer/spleeter/wiki/Separation-Performances); Demucs README table lists 25k songs. Licence of that data: not stated | Release v1.4.0 archives: 2stems 73.1 MB, 4stems 146.3 MB, 5stems 182.8 MB (finetune variants 216-537 MB); needs TensorFlow (cp312 win wheel 375 MB) | Community: sherpa-onnx (Apache-2.0) ships Spleeter 2stems ONNX only: fp16 35.2 MB, int8 48.6 MB, fp32 74.6 MB (https://github.com/k2-fsa/sherpa-onnx/releases/tag/source-separation-models); wheel sherpa_onnx 2.0.3 cp312 win 2.4 MB; C# API listed in sherpa docs. No 4-stem ONNX found | v2.3.0 2021-09-03; repo push 2026-10-28 | licence doubt: weights licence not stated, data private. Smallest/fastest; vocals+accompaniment only in ONNX. Best candidate "may be sold" for measuring |
| UVR MDX-Net ONNX (via nomadkaraoke/python-audio-separator, sherpa-onnx) | audio-separator MIT: https://github.com/nomadkaraoke/python-audio-separator/blob/main/LICENSE (README: honour MIT of UVR by crediting UVR) | specific weight files: not stated | not stated | sherpa release ONNX: 29.7-66.7 MB each (UVR_MDXNET_1_9703 29.7 MB, Inst_HQ 59-66.7 MB, Voc_FT 66.7 MB) | yes (.onnx native) | audio-separator v0.49.1 2026-12-01 | licence doubt: weight terms and data not stated; vocal/instrumental only |
| BS-/Mel-RoFormer weights (ZFTurbo/Music-Source-Separation-Training, MIT) | MIT: https://github.com/ZFTurbo/Music-Source-Separation-Training/blob/main/LICENSE | per-weight licence not stated in docs/pretrained_models.md (community weights from viperx, KimberleyJensen etc.) | not stated | not read | ONNX conversion via separate repo ZFTurbo/MSS_ONNX_TensorRT (README link) | v1.0.24 2026-11-30 | out: weight licences not stated; RoFormer models are large and slow on CPU (no official CPU figure) |

## 2. Polyphonic / instrument transcription

| Name | Code licence | Weights licence | Training data (licence) | Sizes | ONNX | Release | Verdict |
|---|---|---|---|---|---|---|---|
| Basic Pitch (spotify/basic-pitch) | Apache-2.0: https://github.com/spotify/basic-pitch/blob/main/LICENSE | not stated separately; README "software is licensed under Apache 2.0" (https://github.com/spotify/basic-pitch#copyright-and-license) | Paper (https://arxiv.org/abs/2203.09893, ar5iv text): GuitarSet, MAESTRO, Slakh (redux), iKala, MedleyDB. MAESTRO = CC BY-NC-SA 4.0 (https://magenta.tensorflow.org/datasets/maestro). MedleyDB tracks BY-NC-SA 4.0 (sigsep page). GuitarSet/Slakh/iKala licences: not confirmed (Zenodo unreachable) | Repo ships ONNX `basic_pitch/saved_models/icassp_2022/nmp.onnx` 230,444 bytes (also tflite 204 KB, TF saved_model, CoreML). 16,782 parameters. Wheel basic_pitch 0.76 MB | Official ONNX in repo | v0.4.0 2024-08-16; push 2025-11-13 | licence doubt: weights trained on NC data (MAESTRO, MedleyDB); weights licence not separately stated. Fits size/speed: paper 7 min 45 s file in ~24 s, 951 MB peak on 2017 4-core MacBook Pro |
| MT3 (magenta/mt3) | Apache-2.0: https://github.com/magenta/mt3/blob/main/LICENSE | not stated; checkpoint bucket URL 404 for me; size not stated | not stated in README (papers: Slakh, MAESTRO etc.) | not stated | none (T5X/JAX) | no releases; push 2026-10-27 | out: T5X/JAX, no CPU figure, no ONNX, weight licence/size not stated |
| YourMT3 / YourMT3+ (mimbres/YourMT3) | GPL-3.0: https://github.com/mimbres/YourMT3/blob/main/LICENSE (GitHub SPDX) | not stated on GitHub; HF Space card says license: apache-2.0 (https://huggingface.co/spaces/mimbres/YourMT3/raw/main/README.md) | multi-dataset, per-dataset licences not stated in README | HF Space checkpoints 361-758 MB each | none | no releases; push 2024-11-29 | out: GPL-3.0 code (cannot ship in closed app), checkpoints exceed 500 MB budget |
| Omnizart (Music-and-Culture-Technology-Lab/omnizart) | MIT: https://github.com/Music-and-Culture-Technology-Lab/omnizart/blob/main/LICENSE | not stated (checkpoints committed in repo, no separate licence) | piano: MAESTRO (CC BY-NC-SA 4.0); multi-instrument: MusicNet; drum: 1,454 clips from Wei et al. 2021; per paper.md | Repo checkpoints (saved_model.pb): music_pop 4.4 MB, music_piano 4.0 MB, drum_keras 1.8 MB, vocal_contour 4.0 MB, vocal_semi 14.3 MB, chord 23.1 MB, beat_blstm 5.1 MB (+variables not summed). PyPI sdist 10.6 MB; needs tensorflow (375 MB), madmom (sdist only, builds C), tf-keras | TF only; deps list sherpa-onnx but no ONNX models found | v0.6.3 2026-05-31 | licence doubt: weights licence not stated, trained on NC MAESTRO/MusicNet-type data. README: drum model has "unknown bugs" for training |
| ByteDance piano_transcription | README states "Apache 2.0" (no LICENSE file in repo; GitHub SPDX none): https://github.com/bytedance/piano_transcription#license | not stated | MAESTRO v2.0.0 (CC BY-NC-SA 4.0) | weights on Zenodo (unreachable), not confirmed | none | archived; push 2023-08-18 | out: piano only, archived, NC training data |
| GuitarSet-trained guitar model | none found in these docs | - | GuitarSet licence not confirmed (Zenodo unreachable) | - | - | - | out: no maintained sellable model found; GuitarSet is only a training source inside Basic Pitch |

## 3. Monophonic pitch (sung lead)

| Name | Code licence | Weights licence | Training data | Sizes | ONNX | Release | Verdict |
|---|---|---|---|---|---|---|---|
| CREPE (marl/crepe) | MIT: https://github.com/marl/crepe/blob/master/LICENSE | not stated | MIR-1K, Bach10, RWC-Synth, MedleyDB (NC-SA), MDB-STEM-Synth, NSynth (README list; licences of each not confirmed) | PyPI crepe 0.0.16 sdist 0.017 MB (model files not in repo tree; capacity tiny..full selectable); needs TF/keras | none | v0.0.7 2018-07-13; PyPI 0.0.16 | licence doubt: trained partly on MedleyDB (NC) |
| torchcrepe (maxrmorrison/torchcrepe) | MIT: https://github.com/maxrmorrison/torchcrepe/blob/master/LICENSE | converted CREPE weights, not stated separately | as CREPE | assets in repo: full.pth 89.0 MB, tiny.pth 1.96 MB; wheel 72.3 MB | none | PyPI 0.0.24; push 2025-05-16 | licence doubt (as CREPE) |
| PESTO (SonyCSLParis/pesto) | LGPL-3.0: https://github.com/SonyCSLParis/pesto/blob/master/LICENSE | not stated | pretrained "mir-1k_g7" trained on MIR-1K (README); MIR-1K licence not confirmed | weights in repo: mir-1k_g7.ckpt 535 KB, mir-1k.ckpt 124 KB; wheel pesto_pitch 2.0.1 0.63 MB; needs torch | README documents own ONNX export (realtime.export_onnx), ~0.7 ms/frame, no prebuilt file | v0.1.0 2023-10-17 (PyPI 2.0.1); push 2025-10-15 | licence doubt: LGPL-3.0 (dynamic use only) and weights terms not stated. README speed: ~13 s for a file at 10 ms step (~12x realtime), CPU model not stated. Tiny: fits |
| pYIN in librosa (librosa/librosa) | ISC: https://github.com/librosa/librosa/blob/main/LICENSE.md | no weights | - | librosa 0.30 MB (+numpy, scipy, numba, llvmlite) | not needed (pure algorithm) | 1.0.1 2026-11-12 | fits limits and selling (no model) |

## 4. Drums

| Name | Code licence | Weights licence | Data | Verdict |
|---|---|---|---|---|
| ADTOF (MZehren/ADTOF) | CC BY-NC-SA 4.0 for the whole repository content (README + LICENSE): https://github.com/MZehren/ADTOF/blob/master/LICENSE | same (repo content incl. adtof/models, 5.4 MB TF data file) | ADTOF dataset from rhythm-game charts, copyright flagged by authors | out: NC-SA 4.0 |
| Omnizart drum | see section 2 | not stated | 1,454 clips (Wei et al. 2021) | licence doubt; model only 1.8 MB (.pb) |
| Other (stem split of drums via Demucs, then onset detection in librosa) | - | - | - | fallback with no extra model |

## 5. Beat / tempo / downbeat

| Name | Code licence | Weights licence | Training data | Sizes | Release | Verdict |
|---|---|---|---|---|---|---|
| beat_this (CPJKU/beat_this) | MIT: https://github.com/CPJKU/beat_this/blob/main/LICENSE | "code and the published model weights are released under the MIT license" (README License section) | Annotations repo lists asap, ballroom, beatles, candombe, filosax, groove_midi, gtzan, guitarset, hainsworth, harmonix, hjdb, jaah, rwc, simac, smc, tapcorrect (https://github.com/CPJKU/beat_this_annotations). README: "some of the training files are fully copyrighted or under limited Creative Commons licenses, and it is up to the user to assess" | final0 ~78 MB, small0 ~8.1 MB (README, downloaded from cloud.cp.jku.at); wheel 0.04 MB + torch | v1.1.0 2026-04-14 | licence doubt (authors flag training data) but best-licensed; ONNX: none official; small0 fits budget |
| madmom (CPJKU/madmom) | BSD-2-clause for code: https://github.com/CPJKU/madmom/blob/main/LICENSE | model/data files CC BY-NC-SA 4.0 (README + LICENSE) | - | v0.16.1 2018-11-14; PyPI sdist only | out: models NC |
| BeatNet (mjhydri/BeatNet) | CC-BY-4.0 (repo): https://github.com/mjhydri/BeatNet | same repo; models in repo 1.6 MB each | datasets: not stated in README | whl 9.2 MB (dist/), uses madmom + particle filter | v1.2.0 in README (no GitHub release); push 2026-04-13 | licence doubt: CC BY on software is unusual, depends on madmom (NC models) |
| librosa beat_track | ISC (see above) | no weights | - | - | 1.0.1 | fits limits and selling (no model; lower accuracy) |

## 6. Reading audio and runtime in .NET
- NAudio: MIT (nuspec license MIT: https://api.nuget.org/v3-flatcontainer/naudio/3.3.0/naudio.nuspec; repo naudio/NAudio SPDX MIT); stable 3.3.0, repo release v3.3.0 2026-10-19. Windows Media Foundation reader for mp3/aac/wma; no FFmpeg needed.
- FFmpeg: GitHub SPDX NOASSERTION (LGPL or GPL depending on build; not read in detail): only needed for formats Media Foundation lacks.
- Microsoft.ML.OnnxRuntime 1.32.0: nuspec licence MIT (file LICENSE): https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime/1.32.0/microsoft.ml.onnxruntime.nuspec ; nupkg 184.4 MB (all platforms; the win-x64 native part is much smaller but not measured). Python onnxruntime 1.32.0 win cp312 wheel 16.6 MB.

## 7. Test-set tools
- FluidSynth v2.6.3 (2026-11-22): LGPL-2.1 https://raw.githubusercontent.com/FluidSynth/fluidsynth/master/LICENSE ; asset `fluidsynth-v2.6.3-win10-x64-cpp11.zip` 2.73 MB.
- GeneralUser GS 2.0.3: licence v2.0 "use ... without restriction ... private or commercial" but author says sample origins cannot be 100% confirmed: https://github.com/mrbumpy409/GeneralUser-GS/blob/main/documentation/LICENSE.txt ; `GeneralUser-GS.sf2` 32.3 MB (repo file).
- MuseScore General: MIT per https://ftp.osuosl.org/pub/musescore/soundfont/MuseScore_General/MuseScore_General_License.md ; sf2 206 MB, sf3 38 MB (https://ftp.osuosl.org/pub/musescore/soundfont/MuseScore_General/).
- FluidR3_GM: MIT is stated in the MuseScore licence file above ("as was FluidR3"); original FluidR3 download page not read.

## One-line verdicts
- Demucs: licence doubt (weights unclear). Open-Unmix: out (umxl NC, umxhq research data). Spleeter (+sherpa ONNX 2 stems): licence doubt (weights licence not stated), best size. UVR MDX ONNX: licence doubt. RoFormer: out.
- Basic Pitch: licence doubt (NC training data), fits size/speed, official ONNX. MT3: out. YourMT3: out (GPL, size). Omnizart: licence doubt, TF-only. ByteDance piano: out.
- CREPE/torchcrepe: licence doubt. PESTO: licence doubt (LGPL, weights not stated). librosa pYIN: fits limits and selling.
- ADTOF: out (NC-SA). Omnizart drum: licence doubt.
- beat_this: licence doubt (authors flag data), best option. madmom: out. BeatNet: licence doubt. librosa beat_track: fits limits and selling.
- NAudio, ONNX Runtime, FluidSynth, GeneralUser GS, MuseScore General: fit.

## DOWNLOAD LIST (Python 3.12 via uv, temp folder; sizes from PyPI/GitHub/HF metadata)
Note: `basic-pitch` pins tensorflow<2.15.1 (no cp312 wheel expected): install it with `--no-deps` and run the ONNX file with onnxruntime.

| # | Item | Source | Licence | MB |
|---|---|---|---|---|
| 1 | onnxruntime 1.32.0 cp312 win_amd64 wheel | https://pypi.org/project/onnxruntime/1.32.0/ | MIT | 16.6 |
| 2 | basic-pitch 0.4.0 wheel (contains nmp.onnx 0.23 MB) | https://pypi.org/project/basic-pitch/0.4.0/ | Apache-2.0 | 0.76 |
| 3 | sherpa-onnx 2.0.3 cp312 win wheel | https://pypi.org/project/sherpa-onnx/ | Apache-2.0 | 2.4 |
| 4 | sherpa-onnx-spleeter-2stems-fp16.tar.bz2 (separator) | https://github.com/k2-fsa/sherpa-onnx/releases/tag/source-separation-models | Spleeter code MIT; weights not stated | 35.2 |
| 5 | torch 2.15.0 cp312 win_amd64 wheel | https://pypi.org/project/torch/ | BSD-3 and others (SPDX list on PyPI) | 126.7 |
| 6 | torchaudio 2.11.1 wheel | PyPI | BSD | 0.3 |
| 7 | pesto-pitch 2.0.1 wheel (weights inside) | https://pypi.org/project/pesto-pitch/ | LGPL-3.0 | 0.63 |
| 8 | beat-this 1.1.0 wheel + einops + rotary-embedding-torch + soxr | PyPI | MIT | 0.7 |
| 9 | beat_this checkpoints small0 (8.1) and final0 (78), auto-downloaded from https://cloud.cp.jku.at/index.php/s/7ik4RrBKTS273gp | README | MIT | 86.1 |
| 10 | librosa 1.0.1 + numpy 2.5.5 + scipy 1.18.1 + numba 0.68.1 + llvmlite 0.50.0 + scikit-learn 1.9.1 (pYIN, beat_track, resampling) | PyPI | ISC / BSD | 102.2 |
| 11 | Second transcriber, Omnizart 0.6.3 sdist (checkpoints inside; also drums, vocal melody) | https://pypi.org/project/omnizart/ | MIT | 10.6 |
| 12 | tensorflow 2.22.0 cp312 win wheel + tf-keras 1.6 + h5py 3.1 + hmmlearn 0.1 + pretty_midi 5.5 + mir_eval 0.1 (for Omnizart) | PyPI | Apache-2.0 etc. | 385.4 |
| 13 | fluidsynth-v2.6.3-win10-x64-cpp11.zip | https://github.com/FluidSynth/fluidsynth/releases/tag/v2.6.3 | LGPL-2.1 | 2.7 |
| 14 | GeneralUser-GS.sf2 | https://github.com/mrbumpy409/GeneralUser-GS | GeneralUser GS licence v2.0 | 32.3 |

Total of listed items: about 802 MB (sum 16.6+0.76+2.4+35.2+126.7+0.3+0.63+0.7+86.1+102.2+10.6+385.4+2.7+32.3 = 802.6). Not summed: other small pure-Python dependencies (tqdm, omegaconf, soundfile, mir_eval etc.) and tensorflow's own dependencies.
Optional for quality comparison (not in total): htdemucs weight `955717e8.safetensors` 84.0 MB from https://huggingface.co/adefossez/HTDemucs + demucs 4.1.0 wheel 0.1 MB (needs torch already listed; licence of weights unclear).
Omnizart needs madmom (sdist only, needs a C compiler): if it fails to build, drop item 11-12 and use the ByteDance/Basic Pitch cross-check manually.

## Points not confirmed
1. Zenodo-hosted licences (MUSDB18-HQ record, GuitarSet, Slakh2100, iKala, MIR-1K, umxhq weights, ByteDance weights): Zenodo unreachable.
2. Weight licences not stated: Spleeter, Basic Pitch (separately), Omnizart, MT3, UVR/RoFormer files, PESTO, CREPE.
3. MT3 checkpoint size; Open-Unmix weight sizes; Demucs CPU speed/RAM; ONNX Runtime GitHub LICENSE URL (repo not reachable via API); FluidR3_GM original licence page.
4. Whether any NC-trained weights are legally derivative (a legal question, not answered by the sources).
5. Measured speed on the reference PC: none yet, only Basic Pitch paper figures and PESTO README figures.
