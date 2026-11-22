#!/usr/bin/env bash
# run-stage.sh: runs log-stage.lua segment by segment (each with retries) until a segment fails or <last> is done.
# Usage (repository root, Git Bash): tools/mesen/run-stage.sh <output folder> <first segment> <last segment> [tries=5]
# Segment n > 0 needs stage-state-n.mss/.txt in the folder (written by segment n - 1). Segment length: AXELAY_SEGMENT_FRAMES.
set -u
out=$1; first=$2; last=$3; tries=${4:-5}
for s in $(seq "$first" "$last"); do
  AXELAY_SEGMENT=$s "$(dirname "$0")/run-headless.sh" "$(dirname "$0")/log-stage.lua" "$out" "$tries" || { echo "segment $s failed"; exit 1; }
  [ -f "$out/stage-state-$((s + 1)).mss" ] || { echo "segment $s left no state"; exit 1; }
done
