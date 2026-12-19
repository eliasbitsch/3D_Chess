# Handover

**Date:** 2026-12-12 · **Branch:** `unity-6.3` (pushed, not merged into `main`)
**Status:** Unity 6.3 build runs on the Quest 3 and was verified by Elias (voice via laptop
Whisper, sound in intro and game). Five later commits on the branch are not device-tested yet.

## Done

- Unity 6000.3.27f2 build works headless: URP Render Graph, GameActivity, OpenXR Composition
  Layers and the hidden Meta OpenXR life-cycle feature are set in `QuestBuild.ApplyUnity6Requirements()`.
- Voice backend `Auto`: laptop Whisper first, found by adb tunnel, UDP beacon (udp/8012) or the
  last address; headset whisper.cpp as fallback (`VoiceServerFinder`, `RemoteWhisperVoiceSource`).
- Laptop side: `voice-proxy.py` on 0.0.0.0:8011 with beacon, upstream = the dictation tool's
  whisper.cpp server on :8006 (large-v3-turbo, GPU). Firewall rule via `tools/allow-voice-firewall.ps1` is set.

## 2026-12-19 (branch unity-6.3-tests)

- EditMode tests in `3D_Chess/Assets/Tests/Editor` (Assembly-CSharp-Editor, internals via
  `Assets/Scripts/AssemblyInfo.cs`): transcript \uXXXX decoding, voice matcher on spoken moves and noise,
  engine result only for its own position (`ChessAIController.ResultStillValid`, pulled out of Update).
  `uq test chess3d -Platform EditMode`: tests=10 passed=10.
- APK built headless from this branch (c4600fe) on 2026-12-19 03:57: `3D_Chess/Builds/WizardsChess.apk`
  (BUILD_SUCCESS, 257 MB). Install without rebuilding: `./deploy.sh --no-build` (headset on first).
- Older items checked in MainScene: the legacy VoiceMoveInterpreter (doubled "Say your move") and the
  DebugAxisGizmo on the wand are both disabled (m_Enabled: 0); confirm on the headset, then strike them.
- So the Quest check of the five commits only needs: one voice move with an apostrophe word, an engine
  move of an untouched piece lands upright, reset (hold B) while the engine thinks, then merge.

## Open

- [ ] Build and test on the Quest with the five commits from 2026-12-11 23:19-23:21
      (`9ff4e2b`, `1c2ed18`, `8a4ca52`, `47befbb`, `420d3d6`: voice turn display/check announce,
      engine stale search results, snap zero quaternion, transcript \uXXXX decoding, proxy log dir).
- [ ] Merge `unity-6.3` into `main` once that build passes.
- [x] Stale `ProjectSettings/` in the repo root (2022.3): not in git (ignored by `/ProjectSettings/`), only a
      local leftover on the laptop; can be deleted by hand, nothing to commit (checked 2026-12-19).
- [ ] Video-game-style tutorial (interactive: wait for the player to press A / move a piece before the
      next step). Today the narrator only explains on a timer (`Narrator.cs`).
- [ ] Older open items: doubled "Say your move" text, debug axes on the wand, pawn promotion model swap.

## Traps

- **Launch the app only with the headset on.** `deploy.sh` starts it right away; if the Quest is
  lying on the table (no tracking, Guardian dialog in front), the app's audio stream never starts
  and the game is silent until it is restarted while worn. Not a code bug - cost an hour on 2026-12-11.
- C: had 1.3 GB free and one build failed on it; a build needs several GB. Unity's upm download
  cache was deleted to make room.
- Batchmode never runs `EditorApplication.delayCall`; any package that enables itself that way
  must be enabled explicitly in `QuestBuild`.

## Continue

```bash
cd /c/git/3D_Chess
./start-voice.sh        # whisper.cpp :8006 + proxy :8011 + beacon + adb tunnel
./deploy.sh             # build (~7 min), install, launch - put the headset on first
adb -s 2G0YC5ZH0J0244 logcat -s Unity | grep -E "\[Voice\]|\[RemoteWhisper\]"
```
