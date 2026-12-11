#!/usr/bin/env bash
# Build -> install -> launch Wizard's Chess on a tethered Quest, in one command.
#
#   ./deploy.sh              build, install, launch
#   ./deploy.sh --no-build   skip the build, just reinstall + launch the existing APK
#   ./deploy.sh --log        also stream the app's Unity log afterwards
#   ./deploy.sh --no-build --log
#
# Unity must NOT have the project open: batchmode cannot take the Library lock.

set -euo pipefail

UNITY="/c/Program Files/Unity/Hub/Editor/6000.3.27f2/Editor/Unity.exe"
PROJECT="C:/git/3D_Chess/3D_Chess"
APK="c:/git/3D_Chess/3D_Chess/Builds/WizardsChess.apk"
PKG="com.MixedRealityETHZ.Chess_3d"
BUILD_LOG="c:/git/3D_Chess/3D_Chess/Builds/lastbuild.log"

do_build=1
do_log=0
for arg in "$@"; do
  case "$arg" in
    --no-build) do_build=0 ;;
    --log)      do_log=1 ;;
    -h|--help)  sed -n '2,10p' "$0"; exit 0 ;;
    *)          echo "unknown option: $arg" >&2; exit 2 ;;
  esac
done

step() { printf '\n\033[1m==> %s\033[0m\n' "$1"; }

# --- device ---------------------------------------------------------------
# Must be a Quest, not "whatever is plugged in". A phone on the same cable would
# otherwise happily receive a VR build.
step "Checking device"
SERIAL="${QUEST_SERIAL:-}"

if [ -z "$SERIAL" ]; then
  quests=""
  others=""
  while read -r serial state; do
    [ "$state" = "device" ] || continue
    maker=$(adb -s "$serial" shell getprop ro.product.manufacturer 2>/dev/null | tr -d '[:cntrl:]')
    model=$(adb -s "$serial" shell getprop ro.product.model 2>/dev/null | tr -d '[:cntrl:]')
    case "$maker" in
      [Oo]culus|[Mm]eta) quests="$quests $serial" ;;
      *)                 others="$others $serial($maker $model)" ;;
    esac
  done < <(adb devices | awk 'NR>1 && NF==2')

  set -- $quests
  if [ "$#" -eq 0 ]; then
    echo "No Quest connected." >&2
    [ -n "$others" ] && echo "Ignored non-Quest devices:$others" >&2
    exit 1
  fi
  if [ "$#" -gt 1 ]; then
    echo "More than one Quest:$quests" >&2
    echo "Pick one with QUEST_SERIAL=<serial> $0" >&2
    exit 1
  fi
  SERIAL="$1"
fi

ADB="adb -s $SERIAL"
echo "  $SERIAL ($($ADB shell getprop ro.product.model 2>/dev/null | tr -d '[:cntrl:]'))"

# --- build ----------------------------------------------------------------
if [ "$do_build" -eq 1 ]; then
  step "Building (IL2CPP + Gradle, expect several minutes)"
  before=$(stat -c %Y "$APK" 2>/dev/null || echo 0)
  started=$SECONDS

  set +e
  "$UNITY" -batchmode -nographics -buildTarget Android \
           -projectPath "$PROJECT" \
           -executeMethod QuestBuild.BuildAPK \
           -logFile "$BUILD_LOG"
  unity_exit=$?
  set -e

  # Unity's exit code alone is not conclusive, so confirm the marker too.
  if [ "$unity_exit" -ne 0 ] || ! grep -q "BUILD_SUCCESS" "$BUILD_LOG"; then
    echo "BUILD FAILED (unity exit $unity_exit). Compiler errors, if any:" >&2
    grep -E "error CS|BUILD_FAILED|CommandInvokationFailure" "$BUILD_LOG" | head -30 >&2
    echo "Full log: $BUILD_LOG" >&2
    exit 1
  fi

  after=$(stat -c %Y "$APK" 2>/dev/null || echo 0)
  if [ "$after" = "$before" ]; then
    echo "APK timestamp did not change - refusing to deploy a stale build." >&2
    exit 1
  fi
  echo "  built in $((SECONDS - started))s"
fi

if [ ! -f "$APK" ]; then
  echo "No APK at $APK - run without --no-build first." >&2
  exit 1
fi
printf '  APK: %s MB, %s\n' \
  "$(( $(stat -c %s "$APK") / 1024 / 1024 ))" "$(date -r "$APK" '+%Y-%m-%d %H:%M')"

# --- install --------------------------------------------------------------
step "Installing"
# The build runs Unity's own adb, which restarts the adb server; for a few seconds after
# that the headset is "not found" even though it never left the cable.
for _ in $(seq 1 15); do
  [ "$($ADB get-state 2>/dev/null)" = "device" ] && break
  sleep 2
done
# adb prints "device not found" to stderr but still exits 0, so the exit code alone is
# not proof. Require the literal Success line, or we would report a phantom deployment.
out=$($ADB install -r "$APK" 2>&1) || true
echo "$out"
if ! grep -q "^Success" <<<"$out"; then
  echo "Install FAILED - nothing was deployed." >&2
  exit 1
fi

# --- launch ---------------------------------------------------------------
step "Launching"
# Ask the package for its launcher activity instead of hard-coding it: Unity 6 switched
# from UnityPlayerActivity to UnityPlayerGameActivity.
ACTIVITY=$($ADB shell cmd package resolve-activity --brief "$PKG" | tr -d '\r' | tail -1)
$ADB shell am start -n "$ACTIVITY" >/dev/null
sleep 3
if pid=$($ADB shell pidof "$PKG" 2>/dev/null) && [ -n "$pid" ]; then
  echo "  running (pid $pid) - put the headset on"
else
  echo "  WARNING: process not found; it may have crashed on startup." >&2
  echo "  Recent errors:" >&2
  $ADB logcat -d -s Unity:E AndroidRuntime:E | tail -20 >&2
  exit 1
fi

# --- logs -----------------------------------------------------------------
if [ "$do_log" -eq 1 ]; then
  step "Streaming log (Ctrl-C to stop)"
  $ADB logcat -c
  $ADB logcat -s Unity:V AndroidRuntime:E
fi
