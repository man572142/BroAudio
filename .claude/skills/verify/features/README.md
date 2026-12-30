# BroAudio verification map

This folder is the maintained source for verifying what a BroAudio user (a Unity game developer) sees. Read
this index before you drive, then follow the matching feature file as the recipe. Every command goes through
`.claude/skills/verify/bro.sh` from the repo root; [../SKILL.md](../SKILL.md) covers launch, doctor and cleanup.

## Baseline preconditions

- `bro.sh launch` printed `ready`, and `bro.sh doctor` shows this repo's path with `compilationFailed: false`.
- No other agent is driving the Editor (no `test run`, `script recompile` or other verify session running).
- Runtime recipes start from a fresh `bro.sh play` (where it applies, stop first). Leaving Play Mode resets
  every runtime state change.
- The demo library is present at `Assets/BroAudio/Samples/Demo/AudioAssets/Demo/`. The recipes use the
  shorthand `ID(<Name>)` for
  `new Ami.BroAudio.SoundID(UnityEditor.AssetDatabase.LoadAssetAtPath<Ami.BroAudio.Data.AudioEntity>("Assets/BroAudio/Samples/Demo/AudioAssets/Demo/<Name>.asset"))`.
  Expand it in full when you run eval.
- `export VERIFY_OUT=Logs/verify/<UTC stamp>-<feature-id>` before the first recorded step.

## Driving conventions

- Call the public facade, `Ami.BroAudio.BroAudio.*`, plus the chaining extensions as statics
  (`Ami.BroAudio.BroAudioChainingMethod.X(player, …)`). Never call internals, reflection or test fixtures.
- Each `eval` is its own compilation, so find a sound again through its `SoundID` instead of holding a
  player across calls.
- Read state before the action, run the action, then read state again. A fade's end state takes a later
  call, at least 1 s after the fade time.
- Any asset an editor journey changes is restored with `git checkout -- <that path>` before cleanup.

## Proof and skip reporting

- A runtime proof is the `transcript.md` in `$VERIFY_OUT`: the before reading, the action's return value,
  and the after reading of `voices` / `mixer`, plus `bro.sh log` showing no new `[BroAudio]` error.
- An editor-window proof is a `capture editor_window` image of the window, plus an `eval` that reads back the asset it
  changed.
- Record the feature ID and the entry point next to each artifact.
- An entry point you couldn't reach is reported with the command you tried and the precondition that wasn't
  met. Never claim it as verified through a different path.

## Feature entry contract

Each feature file starts with an H1 and one paragraph on the user-visible behavior, followed by exactly four
H2s in this order: `Sub-features`, `How to get to it (user POV)`, `Driving it with bro.sh` (opening with
`Preconditions:`), and `Gotchas`.

## Features

- [Play and stop a sound](./play-stop.md): play, stop, pause/unpause and fades on an authored entity.
- [Background music](./bgm.md): `AsBGM` and its transitions, where a new BGM replaces the current one.
- [Volume and pitch](./volume-pitch.md): global, per-type and per-sound volume and pitch, as seen on the
  mixer and the voice.
- [Audio effects](./effects.md): `SetEffect` low/high-pass, and dominator players that duck or filter the
  others.
- [Library Manager](./library-manager.md): the authoring window where users create and edit sounds.
