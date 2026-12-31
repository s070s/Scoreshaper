#!/usr/bin/env bash
# Renders the SS-UX-PROPOSAL mock-ups to PNG with headless Edge (no window, no focus change).
# Usage: bash render-mocks.sh [page numbers...]   (default: all pages)
# Output: docs/research/UX-PROPOSAL/<NN>-<name>-<width>-<theme>.png
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
out_dir="$(cd "$here/../../docs/research/UX-PROPOSAL" && pwd)"
source_url="file:///$(cygpath -m "$out_dir/mock-source.html")"
edge="/c/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"

# Browser temp files go to the shared scratch folder, never the repo.
profiles="$(cygpath -m "${TEMP:-/tmp}")/claude/browser-profiles"
mkdir -p "$profiles"
export TEMP="$profiles" TMP="$profiles"

names=(x first-start results-drag running first-run-done editor editor-audio-check audio-addon audio-choose audio-progress audio-result settings-look save-over-dialog delete-undo help-menu keyboard-shortcuts)
pages=("$@")
if [ ${#pages[@]} -eq 0 ]; then pages=(1 2 3 4 5 6 7 8 9 10 11 12 13 14 15); fi

for page in "${pages[@]}"; do
  for size in 1366x768 1920x1080; do
    for theme in light dark; do
      file="$(printf '%02d' "$page")-${names[$page]}-${size%x*}-${theme}.png"
      rm -f "$out_dir/$file"
      # Edge sometimes exits without a picture while its previous instance still holds the profile: try up to 3 times.
      for attempt in 1 2 3; do
        timeout 60 "$edge" --headless=new --disable-gpu --hide-scrollbars --no-first-run --force-device-scale-factor=1 \
          --user-data-dir="$profiles/persistent/scoreshaper-ux-mocks" --virtual-time-budget=3000 \
          --window-size="${size/x/,}" --screenshot="$(cygpath -m "$out_dir/$file")" \
          "${source_url}?p=${page}&t=${theme}" >/dev/null 2>&1 || true
        if [ -s "$out_dir/$file" ]; then break; fi
        sleep 2
      done
      if [ ! -s "$out_dir/$file" ]; then echo "FAILED $file"; exit 1; fi
      echo "$file"
    done
  done
done
