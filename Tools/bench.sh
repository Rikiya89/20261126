#!/usr/bin/env bash
# TERRAFORGE benchmark (PLAN.md T2.2): build a development Standalone player, run the 20 s scripted orbit at 1920×1080,
# write Logs/bench.json. Prints PASS bench / FAIL bench (… UNMEASURED). Never estimates.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
mkdir -p Logs

if [[ -n "${UNITY_PATH:-}" && -x "${UNITY_PATH}" ]]; then UNITY="$UNITY_PATH"; else
  VER="$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '[:space:]')"
  UNITY="/Applications/Unity/Hub/Editor/$VER/Unity.app/Contents/MacOS/Unity"
  [[ -x "$UNITY" ]] || UNITY="$HOME/Unity/Hub/Editor/$VER/Editor/Unity"
fi
[[ -x "$UNITY" ]] || { echo "FAIL bench (Unity not found; set UNITY_PATH) — UNMEASURED"; exit 1; }
if pgrep -f "Unity.app/Contents/MacOS/Unity .*${ROOT}( |$)" >/dev/null 2>&1; then
  echo "FAIL bench (project is open in the Unity Editor; close it first) — UNMEASURED"; exit 1
fi

if [[ "${SKIP_BUILD:-0}" != "1" ]]; then
  "$UNITY" -batchmode -nographics -projectPath "$ROOT" -executeMethod Terraforge.Editor.BenchmarkBuild.BuildFromCommandLine \
    -logFile Logs/bench_build.log >/dev/null 2>&1
  RC=$?
  if [[ $RC -ne 0 ]]; then echo "FAIL bench build (Unity exit $RC, see Logs/bench_build.log) — UNMEASURED"; exit 1; fi
  echo "PASS bench build"
fi

case "$(uname -s)" in
  Darwin) BIN="$(ls Builds/Bench/Terraforge.app/Contents/MacOS/* 2>/dev/null | head -1)";;
  *) BIN="Builds/Bench/Terraforge.exe";;
esac
[[ -n "$BIN" && -x "$BIN" ]] || { echo "FAIL bench (player binary not found) — UNMEASURED"; exit 1; }

rm -f Logs/bench.json
"$BIN" -terraforgeBenchmark -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 \
  -benchOut "$ROOT/Logs/bench.json" -logFile "$ROOT/Logs/bench_player.log"
RC=$?
if [[ ! -s Logs/bench.json ]]; then echo "FAIL bench (player exit $RC, no Logs/bench.json; see Logs/bench_player.log) — UNMEASURED"; exit 1; fi
if [[ "${BENCH_LAYERS:-1}" == "1" ]]; then
  rm -f Logs/bench_layers.json
  "$BIN" -terraforgeBenchmark -benchAllLayers -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 \
    -benchOut "$ROOT/Logs/bench_layers.json" -logFile "$ROOT/Logs/bench_player_layers.log"
  [[ -s Logs/bench_layers.json ]] && python3 -c "import json;b=json.load(open('Logs/bench_layers.json'));print('INFO all-layers run:',{k:b.get(k) for k in ('frames','frame_ms_avg','frame_ms_p95','frame_ms_p99','frames_with_gc_alloc','peak_total_used_memory_mb')})" \
    || echo "INFO all-layers run: no Logs/bench_layers.json (see Logs/bench_player_layers.log) — UNMEASURED"
fi
python3 - Logs/bench.json <<'PY' || exit 1
import json, sys
b = json.load(open(sys.argv[1]))
if b.get("status") != "OK" or b.get("frames", 0) == 0:
    print(f"FAIL bench ({b.get('error', 'no frames')}) — UNMEASURED"); sys.exit(1)
for k in ("build", "screen", "frames", "fps_avg", "frame_ms_avg", "frame_ms_p95", "frame_ms_p99",
          "gc_alloc_bytes_per_frame_avg", "frames_with_gc_alloc", "peak_total_used_memory_mb"):
    print(f"INFO {k} = {b.get(k)}")
print("PASS bench")
PY
