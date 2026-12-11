#!/usr/bin/env bash
# Bring up voice recognition for Wizard's Chess: Whisper server + tunnel to the Quest.
#
#   ./start-voice.sh            server + tunnel (USB or wireless adb)
#   ./start-voice.sh --wireless with the Quest on USB: also switch it to wireless adb,
#                               so the cable can be pulled afterwards
#
# voice-proxy.py (:8011) forwards to Whisper (:8001, GPU) and filters loop transcripts.
# The headset finds it on its own, in this order:
#   1. 127.0.0.1:8001 through 'adb reverse' (USB or wireless adb) - passes any firewall,
#      because adb is opened from the laptop side.
#   2. The WLAN address announced by the proxy's UDP beacon (port 8012) - needs the
#      one-time rule from tools/allow-voice-firewall.ps1, because public WLANs block
#      inbound traffic.
#   3. Whisper on the headset itself, if neither answers.

set -euo pipefail

PORT=8001          # headset side of the adb tunnel; also the ai-stack container port
PROXY_PORT=8011    # voice-proxy.py, what the headset actually talks to
PYTHON="$(cygpath -w "$(command -v python)")"   # uv-managed default Python; voice-proxy.py needs only the stdlib
step() { printf '\n\033[1m==> %s\033[0m\n' "$1"; }

# --- server ---------------------------------------------------------------
# First choice: the whisper.cpp server of the dictation tool (large-v3-turbo on the GPU,
# port 8006). It runs natively, needs no Docker and no extra disk, and takes the language
# per request, so its German default does not matter. Fallback: the ai-stack container.
step "Whisper server"
WCPP_DIR="$HOME/tools/voice-tools/whispercpp"
WCPP_PORT=8006
wcpp_up() { curl -s -m 3 "http://127.0.0.1:$WCPP_PORT/" | grep -q "Whisper.cpp"; }

if ! wcpp_up && [ -x "$WCPP_DIR/whisper-server.exe" ]; then
  echo "  starting whisper.cpp on :$WCPP_PORT"
  W="$(cygpath -w "$WCPP_DIR")"
  powershell -NoProfile -Command "Start-Process '$W\\whisper-server.exe' -WindowStyle Hidden -ArgumentList '-m','$W\\models\\ggml-large-v3-turbo-q8_0.bin','-l','de','-nt','--host','127.0.0.1','--port','$WCPP_PORT','--inference-path','/v1/audio/transcriptions'"
  for _ in $(seq 1 30); do wcpp_up && break; sleep 1; done
fi

if wcpp_up; then
  UPSTREAM="http://127.0.0.1:$WCPP_PORT"
  echo "  whisper.cpp (large-v3-turbo, GPU) on $UPSTREAM"
else
  echo "  no whisper.cpp - falling back to the ai-stack container on :$PORT"
  # WSL shuts itself down once no wsl process is left and takes the container with it.
  # A hidden 'sleep infinity' keeps the VM alive.
  if ! powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='wsl.exe'\" | ? CommandLine -match 'sleep infinity'" | grep -q .; then
    powershell -NoProfile -Command "Start-Process wsl.exe -ArgumentList '-e','sleep','infinity' -WindowStyle Hidden"
    sleep 2
  fi
  wsl -e bash -lc 'cd ~/ai-stack && ./ai up stt' >/dev/null
  # A container started while WSL was still coming up can lose the GPU ("GPU access blocked
  # by the operating system"). /v1/models still answers 200, but every transcription then
  # fails with 500 (int8_float16 on CPU). Recreating the container brings the GPU back.
  if ! wsl -e docker exec ai-stack-stt nvidia-smi -L >/dev/null 2>&1; then
    echo "  container lost the GPU - recreating"
    wsl -e bash -lc 'cd ~/ai-stack && docker compose -f stack/docker-compose.yml up -d --force-recreate stt' >/dev/null 2>&1
  fi
  for _ in $(seq 1 60); do
    code=$(curl -s -m 3 -o /dev/null -w '%{http_code}' "http://127.0.0.1:$PORT/v1/models" || true)
    [ "$code" = 200 ] && break
    sleep 2
  done
  [ "$code" = 200 ] || { echo "Server not answering on :$PORT" >&2; exit 1; }
  UPSTREAM="http://127.0.0.1:$PORT"
  echo "  up on $UPSTREAM/v1"
fi

# --- filter ---------------------------------------------------------------
# voice-proxy.py sits between headset and server and drops Whisper's loop output
# ("the king the queen the the king ..."), which the app would otherwise display.
step "Transcript filter"
HERE="$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)"
# Always restart it, so a changed voice-proxy.py is actually what runs.
powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='python.exe'\" | ? CommandLine -match 'voice-proxy.py' | % { Stop-Process -Id \$_.ProcessId -Force }" || true
if ! curl -s -m 3 -o /dev/null "http://127.0.0.1:$PROXY_PORT/v1/models"; then
  powershell -NoProfile -Command "Start-Process '$PYTHON' -ArgumentList '-I','$HERE\\voice-proxy.py','--listen','$PROXY_PORT','--upstream','$UPSTREAM','--log','$HERE\\3D_Chess\\Builds\\voice-proxy.log' -WindowStyle Hidden"
  sleep 2
fi
curl -s -m 3 -o /dev/null "http://127.0.0.1:$PROXY_PORT/v1/models" || { echo "voice-proxy did not start" >&2; exit 1; }
echo "  up on :$PROXY_PORT -> $UPSTREAM (log: 3D_Chess/Builds/voice-proxy.log)"

if powershell -NoProfile -Command "if (Get-NetFirewallRule -DisplayName \"Wizard's Chess voice (TCP 8011)\" -ErrorAction SilentlyContinue) { exit 0 } else { exit 1 }"; then
  echo "  WLAN: firewall rule present, headset can find the laptop by beacon"
else
  echo "  WLAN: no firewall rule - only the adb tunnel works." >&2
  echo "        Once: powershell -ExecutionPolicy Bypass -File tools\\allow-voice-firewall.ps1" >&2
fi

# --- quest ----------------------------------------------------------------
step "Quest"
quest=""
while read -r serial state; do
  [ "$state" = device ] || continue
  maker=$(adb -s "$serial" shell getprop ro.product.manufacturer 2>/dev/null | tr -d '[:cntrl:]')
  case "$maker" in [Oo]culus|[Mm]eta) quest="$serial"; break ;; esac
done < <(adb devices | awk 'NR>1 && NF==2')
if [ -z "$quest" ]; then
  echo "  no Quest on adb - the headset will use the WLAN beacon (or its own Whisper)"
  exit 0
fi

if [ "${1:-}" = "--wireless" ] && [[ "$quest" != *:* ]]; then
  ip=$(adb -s "$quest" shell ip -4 addr show wlan0 | awk '/inet /{sub(/\/.*/,"",$2); print $2}')
  adb -s "$quest" tcpip 5555 >/dev/null
  sleep 3
  adb connect "$ip:5555" | grep -q connected || { echo "adb connect $ip failed" >&2; exit 1; }
  quest="$ip:5555"
fi
echo "  $quest"

# --- tunnel ---------------------------------------------------------------
step "Tunnel"
adb -s "$quest" reverse tcp:$PORT tcp:$PROXY_PORT >/dev/null
if adb -s "$quest" shell "(printf 'GET /v1/models HTTP/1.0\r\n\r\n'; sleep 4) | toybox nc -w 6 127.0.0.1 $PORT" | grep -q whisper; then
  echo "  headset reaches the server - voice is ready"
else
  echo "  tunnel set, but the headset got no answer" >&2
  exit 1
fi
