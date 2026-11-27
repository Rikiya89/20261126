#!/usr/bin/env bash
# TERRAFORGE reel (PLAN.md §11.6): Unity frame recorder → Pillow code panel → ffmpeg composite → Docs/reel/terraforge_reel.mp4.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [[ -n "${UNITY_PATH:-}" && -x "${UNITY_PATH}" ]]; then UNITY="$UNITY_PATH"; else
  VER="$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '[:space:]')"
  UNITY="/Applications/Unity/Hub/Editor/$VER/Unity.app/Contents/MacOS/Unity"
  [[ -x "$UNITY" ]] || UNITY="$HOME/Unity/Hub/Editor/$VER/Editor/Unity"
fi
[[ -x "$UNITY" ]] || { echo "FAIL reel (Unity not found; set UNITY_PATH)"; exit 1; }
if pgrep -f "Unity.app/Contents/MacOS/Unity .*${ROOT}( |$)" >/dev/null 2>&1; then
  echo "FAIL reel (project is open in the Unity Editor; close it first)"; exit 1
fi
command -v ffmpeg >/dev/null && command -v ffprobe >/dev/null || { echo "FAIL reel (ffmpeg/ffprobe not found)"; exit 1; }

OUT=Docs/reel
rm -rf Logs/reel && mkdir -p Logs/reel/game Logs/reel/panel "$OUT"

"$UNITY" -batchmode -projectPath "$ROOT" -executeMethod Terraforge.Editor.CaptureTool.ReelFromCommandLine \
  -logFile Logs/reel.log >/dev/null 2>&1
RC=$?
if [[ $RC -ne 0 ]]; then echo "FAIL reel (Unity exit $RC, see Logs/reel.log)"; exit 1; fi

NG=$(ls Logs/reel/game/game_*.png 2>/dev/null | wc -l | tr -d ' ')
[[ "$NG" == "300" ]] || { echo "FAIL reel (game frames $NG != 300)"; exit 1; }
python3 Tools/reel_panel.py --out Logs/reel/panel || { echo "FAIL reel (panel)"; exit 1; }
NP=$(ls Logs/reel/panel/panel_*.png 2>/dev/null | wc -l | tr -d ' ')
[[ "$NP" == "300" ]] || { echo "FAIL reel (panel frames $NP != 300)"; exit 1; }

ffmpeg -y -loglevel error -framerate 30 -i Logs/reel/panel/panel_%04d.png -framerate 30 -i Logs/reel/game/game_%04d.png \
  -filter_complex "[1:v]scale=1080:608:flags=lanczos[g];[0:v][g]overlay=0:280,format=yuv420p[v]" -map "[v]" \
  -c:v libx264 -preset slow -crf 18 -r 30 -movflags +faststart "$OUT/terraforge_reel.mp4" \
  || { echo "FAIL reel (ffmpeg encode)"; exit 1; }

INFO="$(ffprobe -v error -select_streams v:0 -count_frames -show_entries stream=codec_name,width,height,r_frame_rate,nb_read_frames,pix_fmt -of default=nw=1 "$OUT/terraforge_reel.mp4")"
OK=1
for want in codec_name=h264 width=1080 height=1920 r_frame_rate=30/1 nb_read_frames=300 pix_fmt=yuv420p; do
  if grep -qx "$want" <<<"$INFO"; then echo "PASS $want"; else echo "FAIL $want"; OK=0; fi
done

ffmpeg -y -loglevel error -i "$OUT/terraforge_reel.mp4" -vf "select=eq(n\,120)" -frames:v 1 Logs/reel/cover_raw.png \
  && python3 Tools/reel_panel.py --cover Logs/reel/cover_raw.png "$OUT/terraforge_reel_cover.png" || OK=0
ffmpeg -y -loglevel error -i "$OUT/terraforge_reel.mp4" \
  -vf "select='eq(n,0)+eq(n,37)+eq(n,74)+eq(n,75)+eq(n,150)+eq(n,225)+eq(n,299)',scale=360:640,tile=7x1" \
  -frames:v 1 -fps_mode vfr "$OUT/check_sheet.png" || OK=0
[[ -s "$OUT/terraforge_reel_cover.png" && -s "$OUT/check_sheet.png" ]] || OK=0

if [[ $OK -eq 1 ]]; then echo "PASS reel"; else echo "FAIL reel (see above)"; exit 1; fi
