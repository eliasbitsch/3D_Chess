# Local credentials

This repository is public. No credential belongs in a tracked file; these two stay on your machine.

| Credential | Where it lives | Needed for |
|---|---|---|
| Wit.ai client token | `3D_Chess/Assets/Resources/WitClientToken.txt` (git-ignored) | only the old Wit voice input, which is switched off in `MainScene`; Whisper needs no token |
| Wit.ai server token | `3D_Chess/ProjectSettings/wit.config` (git-ignored, written by the Voice SDK) | only for editing or training the Wit app from the Unity Editor |

## Use your own Wit.ai app

1. On <https://wit.ai/apps> create an app or open yours, then open Management > Settings.
2. Copy the **Client Access Token** into `3D_Chess/Assets/Resources/WitClientToken.txt`, nothing else in the file.
3. `WitTokenLoader` hands it to the voice service when a scene loads. If the file is missing while the
   Wit voice input is switched on, the log says `[Voice] No Wit.ai token ...` and the rest of the game keeps working.

The token ends up inside the APK, so do not publish an APK that was built with it.
Do not paste the token into `ChessVoice.asset`. If you enter a server token in the Wit window of the
Editor, the SDK writes the client token into that asset; discard the change with
`git checkout -- 3D_Chess/Assets/ChessVoice.asset`.

## Meta AI Agent Bridge (`DevAgentSettings.asset`)

`3D_Chess/Assets/Resources/DevAgentSettings.asset` is git-ignored. The Meta XR SDK creates the file
when the Editor opens the project and writes the access token of this computer into it, on every start. There is
nothing to fill in. In a fresh clone the AI Assistant panel of the Immersive Debugger is off; switch it on under
Project Settings > Meta XR > Immersive Debugger.

## Check

`sh tools/check-secrets.sh --install` once per clone. Commits and pushes with a filled token field are then refused.
