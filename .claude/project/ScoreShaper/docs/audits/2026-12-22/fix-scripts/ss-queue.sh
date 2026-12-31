#!/usr/bin/env bash
# Queues ss-group.sh for a heavy place. It keeps its place in line for three hours (after 30 minutes it would go back to the end), then queues again:
#   bash <this file> <lane letter> "<red filter>" "<green filter>" [app] [stubs folder]
# Any other exit code is the group's own result.
here="$(cd "$(dirname "$0")" && pwd)"
for try in 1 2; do
  HEAVY_GATE_MAX_WAIT_MS=10800000 HEAVY_POLL_MS=10000 node "C:/Users/GS/.claude/scripts/heavy.mjs" --gate -- bash "$here/ss-group.sh" "$@"
  code=$?
  [ $code -eq 75 ] || exit $code
  echo "QUEUE: no place in three hours (try $try), queued again"
done
exit 75
