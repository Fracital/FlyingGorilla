#!/usr/bin/env bash
set -euo pipefail

PROJECT_DIR="${PROJECT_DIR:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
UNITY_VERSION="${UNITY_VERSION:-6000.5.10f1}"
UNITY_BIN="${UNITY_BIN:-$HOME/Unity/Hub/Editor/$UNITY_VERSION/Editor/Unity}"
OUTPUT_DIR="${OUTPUT_DIR:-$HOME/Downloads/gorillagame/meal/meal}"
LOG_FILE="${LOG_FILE:-/tmp/fg-webgl-build.log}"

[ -x "$UNITY_BIN" ] || { echo "build: Unity not executable at $UNITY_BIN" >&2; exit 1; }
[ -d "$PROJECT_DIR/Assets" ] || { echo "build: no Unity project at $PROJECT_DIR" >&2; exit 1; }

echo "build: validating account layout and cache gates"
node --test \
  "$PROJECT_DIR/server/deploy/test_account_form.cjs" \
  "$PROJECT_DIR/server/deploy/test_gameplay_shortcuts.cjs" \
  "$PROJECT_DIR/server/deploy/test_cache.cjs"

# Batchmode cannot take the project lock while the editor has it open.
if [ -f "$PROJECT_DIR/Temp/UnityLockfile" ] && fuser "$PROJECT_DIR/Temp/UnityLockfile" >/dev/null 2>&1; then
  echo "build: Unity editor has $PROJECT_DIR open; close it first" >&2
  exit 1
fi

# Stale output would let removed asset files survive into a publish.
rm -rf "$OUTPUT_DIR"
mkdir -p "$OUTPUT_DIR"

echo "build: $UNITY_VERSION -> $OUTPUT_DIR (log: $LOG_FILE)"
set +e
"$UNITY_BIN" \
  -batchmode \
  -nographics \
  -quit \
  -silent-crashes \
  -projectPath "$PROJECT_DIR" \
  -executeMethod WebGLBuild.BuildFromCommandLine \
  -buildOutput "$OUTPUT_DIR" \
  -logFile "$LOG_FILE"
status=$?
set -e

if [ $status -ne 0 ]; then
  echo "build: Unity exited $status; last log lines:" >&2
  tail -40 "$LOG_FILE" >&2 || true
  exit $status
fi

for required in index.html Build; do
  [ -e "$OUTPUT_DIR/$required" ] || { echo "build: missing $required in $OUTPUT_DIR" >&2; exit 1; }
done

echo "build: hashing assets and installing cache gate"
node "$(dirname "${BASH_SOURCE[0]}")/prepare_build.cjs" "$OUTPUT_DIR"

echo "build: done. Publish with:"
echo "  bash $(dirname "${BASH_SOURCE[0]}")/publish-latest.sh --source $OUTPUT_DIR --host giftshop --deploy --confirm-latest-only"
