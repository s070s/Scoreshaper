#!/usr/bin/env bash
# bash ss-test-joined.sh <folder>: the related tests and the accuracy gate of the joined state in that folder.
bash /tmp/claude/ss-related-now.sh "$1"; related=$?
bash /tmp/claude/ss-accuracy-at.sh "$1"; accuracy=$?
echo "RELATED exit $related, ACCURACY exit $accuracy"
[ $related -eq 0 ] && [ $accuracy -eq 0 ]
