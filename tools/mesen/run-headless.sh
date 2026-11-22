#!/usr/bin/env bash
# run-headless.sh: runs a capture script in Mesen's headless test runner until it finishes normally (exit 0), up to N tries.
# Usage (from the repository root, Git Bash): tools/mesen/run-headless.sh <script.lua> <output folder> [tries=4]
# The output folder is created and passed as AXELAY_CAPTURE_DIR (scripts that honour it write there, e.g. log-ship.lua).
# Mesen sometimes ends a run early with exit code 127, at random frames, more often the more a script logs per step
# (cause unknown; writing did not stop it): hence the retries. Write into captures/ anyway (not synced).
set -u
script=$(cd "$(dirname "$1")" && pwd -W)/$(basename "$1")
out=$2
tries=${3:-4}
mkdir -p "$out"
out=$(cd "$out" && pwd -W)
cd "$(dirname "$0")/../../Mesen" || exit 2
for try in $(seq 1 "$tries"); do
  before=$(ls "$out" | wc -l)
  AXELAY_CAPTURE_DIR="$out" timeout ${AXELAY_TIMEOUT:-600} ./Mesen.exe --testrunner "Axelay (USA).sfc" "$script" > /dev/null 2>&1
  e=$?
  newest=$(ls -t "$out"/*.csv 2>/dev/null | head -1)
  steps=0
  [ -n "$newest" ] && steps=$(grep -c '^l' "$newest" < /dev/null)
  echo "try $try: Mesen exit $e, newest $newest, step rows $steps (files before $before)"
  [ "$e" -eq 0 ] && exit 0
done
exit 1
