---
name: jq-yq
description: "Query and edit JSON (jq), YAML, TOML, XML, CSV (yq). Use whenever structured data is read or changed."
---

- JSON: `jq` (`-r`, `-c`, `-e` to assert, `keys`/`length`/`.[:3]` to sample), never regex; pwsh: single-quote filters. Change a value in place: `yq -i -o json '.key = "v"' f.json` (`-I 4` for 4-space files), then check `git diff`: it splits one-line lists over several lines (jq does too), changes `1.0` and rounds integers over 15 digits; a file with such numbers: `jq -b '.key = "v"' f.json > <temp>/f.json` (`--indent 4` for 4-space files), then copy it back over `f.json`.
- YAML/TOML/XML/CSV: `yq` (mikefarah; jq-like, not jq): `yq '.a.b' f.yaml`, `-p toml`/`-p xml` input, `-o json` → pipe to jq, `yq ea` multi-doc; edit in place `yq -i '.key = "v"' f.yaml` (keeps comments; check `git diff` for quote/line-ending churn); never regex or hand-edits on structured files.
