#!/usr/bin/env bash
# TERRAFORGE capture (PLAN.md T1.14): batchmode WITH graphics, Play mode, every render mode at 1920×1080 and 2560×1440
# → Docs/screenshots/<mode>_<w>x<h>.png. Exits non-zero if Unity fails or any file is missing.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
mkdir -p Logs Docs/screenshots

if [[ -n "${UNITY_PATH:-}" && -x "${UNITY_PATH}" ]]; then UNITY="$UNITY_PATH"; else
  VER="$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '[:space:]')"
  UNITY="/Applications/Unity/Hub/Editor/$VER/Unity.app/Contents/MacOS/Unity"
  [[ -x "$UNITY" ]] || UNITY="$HOME/Unity/Hub/Editor/$VER/Editor/Unity"
fi
[[ -x "$UNITY" ]] || { echo "FAIL capture (Unity not found; set UNITY_PATH)"; exit 1; }
if pgrep -f "Unity.app/Contents/MacOS/Unity .*${ROOT}( |$)" >/dev/null 2>&1; then
  echo "FAIL capture (project is open in the Unity Editor; close it first)"; exit 1
fi

"$UNITY" -batchmode -projectPath "$ROOT" -executeMethod Terraforge.Editor.CaptureTool.CaptureFromCommandLine \
  -logFile Logs/capture.log >/dev/null 2>&1
RC=$?
MISSING=0
for mode in solid wireframe contours elevation slope aspect suitability resource geology infrastructure scan presentation contourpulse; do
  for size in 1920x1080 2560x1440; do
    f="Docs/screenshots/${mode}_${size}.png"
    if [[ -s "$f" ]]; then echo "PASS $f"; else echo "FAIL $f"; MISSING=1; fi
  done
done
if [[ $RC -ne 0 || $MISSING -ne 0 ]]; then echo "FAIL capture (Unity exit $RC, see Logs/capture.log)"; exit 1; fi
echo "PASS capture"
