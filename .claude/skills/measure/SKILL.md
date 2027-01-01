---
name: measure
description: "Size and language stats (tokei), benchmarks (hyperfine). Use for repo sizing and every performance claim."
---

- Measure: `tokei` (`-s lines`, `-o json | jq -c .Total`, `-e <dir>`) for size/language stats, never `wc`/`cloc`; `hyperfine -N -w 3 -r 10 '<cmd a>' '<cmd b>' --export-markdown <temp>/bench.md` for every performance claim (before/after); heavy job. Finding out why something is slow → skill performance-engineering.
