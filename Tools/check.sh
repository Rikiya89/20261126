#!/usr/bin/env bash
# TERRAFORGE harness (PLAN.md T0.3): compile, EditMode tests, dataset hash. Exits non-zero on any failure.
set -uo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
LOG_DIR="$ROOT/Logs/check"
mkdir -p "$LOG_DIR"
FAILED=0

resolve_unity() {
  if [[ -n "${UNITY_PATH:-}" && -x "${UNITY_PATH}" ]]; then
    echo "$UNITY_PATH"; return 0
  fi
  local ver
  ver="$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '[:space:]')"
  local candidates=(
    "/Applications/Unity/Hub/Editor/$ver/Unity.app/Contents/MacOS/Unity"
    "$HOME/Unity/Hub/Editor/$ver/Editor/Unity"
  )
  for c in "${candidates[@]}"; do
    if [[ -x "$c" ]]; then
      echo "INFO UNITY_PATH unset or invalid; using Hub install for $ver: $c" >&2
      echo "$c"; return 0
    fi
  done
  return 1
}

UNITY="$(resolve_unity)" || { echo "FAIL unity (UNITY_PATH not set and no Hub install matches ProjectVersion.txt)"; exit 1; }

if pgrep -f "Unity.app/Contents/MacOS/Unity .*${ROOT}( |$)" >/dev/null 2>&1 \
   || pgrep -f "/Editor/Unity .*${ROOT}( |$)" >/dev/null 2>&1; then
  echo "FAIL compile (project is open in the Unity Editor; close it before running check.sh)"
  exit 1
fi

lock_hint() {
  grep -qiE "another Unity instance is running|Multiple Unity instances cannot open the same project" "$1" 2>/dev/null \
    && echo "      (project is locked by another Unity instance)"
}

# --- compile -----------------------------------------------------------------
COMPILE_LOG="$LOG_DIR/compile.log"
"$UNITY" -batchmode -nographics -quit -projectPath "$ROOT" -logFile "$COMPILE_LOG" >/dev/null 2>&1
RC=$?
if grep -qE "error CS[0-9]+" "$COMPILE_LOG" 2>/dev/null; then
  echo "FAIL compile"
  grep -E "error CS[0-9]+" "$COMPILE_LOG" | sort -u | head -30 | sed 's/^/      /'
  FAILED=1
elif [[ $RC -ne 0 ]]; then
  echo "FAIL compile (Unity exit code $RC, see Logs/check/compile.log)"
  lock_hint "$COMPILE_LOG"
  FAILED=1
else
  echo "PASS compile"
fi

# --- EditMode tests ----------------------------------------------------------
RESULTS="$LOG_DIR/editmode.xml"
if [[ $FAILED -eq 0 ]]; then
  rm -f "$RESULTS"
  "$UNITY" -batchmode -projectPath "$ROOT" -runTests -testPlatform EditMode \
    -testResults "$RESULTS" -logFile "$LOG_DIR/editmode.log" >/dev/null 2>&1
  RC=$?
  if [[ ! -s "$RESULTS" ]]; then
    echo "FAIL editmode n=0 (no results file; Unity exit code $RC, see Logs/check/editmode.log)"
    lock_hint "$LOG_DIR/editmode.log"
    FAILED=1
  else
    python3 - "$RESULTS" <<'PY' || FAILED=1
import sys, xml.etree.ElementTree as ET
root = ET.parse(sys.argv[1]).getroot()
cases = root.iter("test-case")
n = bad = 0
for tc in cases:
    n += 1
    name = tc.get("name")
    result = tc.get("result", "")
    if result == "Passed":
        print(f"PASS {name}")
    else:
        bad += 1
        label = result.upper() if result != "Failed" else "FAIL"
        print(f"FAIL {name}" + ("" if label == "FAIL" else f" ({label})"))
        msg = tc.find("./failure/message")
        if msg is not None and msg.text:
            for line in msg.text.strip().splitlines()[:6]:
                print(f"      {line}")
if n == 0 or bad:
    print(f"FAIL editmode n={n} failed={bad}")
    sys.exit(1)
print(f"PASS editmode n={n}")
PY
  fi
else
  echo "FAIL editmode (skipped: compile failed)"
fi

# --- dataset -----------------------------------------------------------------
python3 - "$ROOT/Assets/StreamingAssets/Terraforge" <<'PY' || FAILED=1
import hashlib, json, os, sys
d = sys.argv[1]
try:
    meta = json.load(open(os.path.join(d, "fuji_dem_z14.json"), encoding="utf-8"))
    raw = os.path.join(d, "fuji_dem_z14.raw")
    size = os.path.getsize(raw)
    expected = meta["width"] * meta["height"] * 4
    if size != expected:
        print(f"FAIL data (size {size} != {expected})"); sys.exit(1)
    h = hashlib.sha256()
    with open(raw, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    if h.hexdigest() != meta["sha256"]:
        print(f"FAIL data (sha256 {h.hexdigest()} != {meta['sha256']})"); sys.exit(1)
except Exception as e:
    print(f"FAIL data ({e})"); sys.exit(1)
print("PASS data")
PY

exit $FAILED
