---
name: verify
description: Drive BroAudio (Unity audio middleware) the way a game developer uses it — enter Play Mode in the live Unity Editor, call the public BroAudio API on authored sounds, and capture voice, mixer and console state as proof. Use to confirm a runtime or editor change actually works in the Editor, not just in the test suite.
---

# Verify BroAudio in the live Editor

BroAudio is a library, so "the app" is the Unity Editor running this project. A user's path is: author sounds
in the Library Manager, then call `BroAudio.Play(soundID)` (and friends) from game code in Play Mode. This
skill reproduces that path through the `unity` CLI, which talks to the Editor via the `com.unity.pipeline`
package already in `Packages/manifest.json`.

Every step goes through `.claude/skills/verify/bro.sh` (run from the repo root, Git Bash):

| Command | Does |
|---|---|
| `bro.sh launch` | Attach to the Editor holding this project, or open one and wait until it's ready. Turns on autotick so the Editor keeps running while unfocused. |
| `bro.sh doctor` | Read-only: Editor row, play/compile state, console counts, package version, whether `SoundManager` is live. |
| `bro.sh play` / `bro.sh stop` | Enter / exit Play Mode and wait until the change has happened. |
| `bro.sh eval '<C#>'` | Run a C# body in the Editor (must `return` a value). `bro.sh eval -f file.cs` runs a file. |
| `bro.sh voices` | Every `AudioSource` that is playing: clip, volume, pitch, time, mixer group. This is the audible end state. |
| `bro.sh mixer <param>...` | Read `BroAudioMixer` exposed parameters (`Track1`, `Effect_LowPass`, `Main_LowPass`, …). |
| `bro.sh log [n]` | The last *n* console messages, without stack traces. |
| `bro.sh cleanup` | Exit Play Mode, and quit the Editor only if `launch` started it. |

## Launch

```bash
.claude/skills/verify/bro.sh launch
```

It's ready when the script prints `ready`: the Editor row in `unity status` reads `ready` and `editor status`
reports `"status": "ready"`. A cold open of this project imports and compiles before that happens, which takes
minutes, so `launch` waits up to 10 min. Launching opens the GUI Editor; Unity won't let a second Editor open
the same project.

**Isolation: there is only one instance.** Unity locks the project to one Editor, and every `unity cmd` from
every agent hits that same Editor. If `launch` prints `attached:`, the Editor belongs to the user. Driving it
enters Play Mode in their session, so tell them before you start. Never run two verification drives (or a
drive alongside `test run` / `script recompile`) at once; results interleave. Subagents can write code, but only one
session drives the Editor.

## Doctor

```bash
.claude/skills/verify/bro.sh doctor
```

The instance is worth driving when: the row's project path is this repo, `compilationFailed` is `false`, and
the eval line prints `BroAudio asm loaded`. `SoundManager live: True` only appears in Play Mode. If eval
reports a compile error naming a BroAudio type, the scripts are broken: fix that before you drive anything.
After you edit code, run `unity cmd script recompile` and poll `unity cmd script recompile_status` until
it says `"completed"` or `"up_to_date"`. Waiting only for `"compiling"` to disappear isn't enough, because
`"triggered"` comes first. `script recompile` fails while scripts have compile errors, so don't retry it in a
loop: `script recompile_status` then says `"failed": true` and lists them.
Do this before `play`, or you'll be driving stale assemblies.

## Drive

The user path is an **authored** `AudioEntity` (a Library Manager asset) wrapped in a `SoundID` and passed to
the public `Ami.BroAudio.BroAudio` facade. The demo library has real entities under
`Assets/BroAudio/Samples/Demo/AudioAssets/Demo/<Name>.asset`: `BGM` (Music), `Beach` / `DesertWind`
(Ambience), `UISound` (UI), and `Explosion` / `Shoot` / `Footsteps` / … (SFX). To list them:

```bash
.claude/skills/verify/bro.sh eval 'string s=""; foreach(var g in UnityEditor.AssetDatabase.FindAssets("t:AudioEntity")){var p=UnityEditor.AssetDatabase.GUIDToAssetPath(g); var e=UnityEditor.AssetDatabase.LoadAssetAtPath<Ami.BroAudio.Data.AudioEntity>(p); s+=p+" | "+e.AudioType+"\n";} return s;'
```

The basic loop, in Play Mode:

```bash
B=.claude/skills/verify/bro.sh
$B play
$B eval 'var id=new Ami.BroAudio.SoundID(UnityEditor.AssetDatabase.LoadAssetAtPath<Ami.BroAudio.Data.AudioEntity>("Assets/BroAudio/Samples/Demo/AudioAssets/Demo/BGM.asset")); var p=Ami.BroAudio.BroAudio.Play(id); return p.IsActive+" "+p.ID;'
$B voices
```

How eval behaves:
- Each `eval` is a separate compilation, so locals don't survive between calls. To act on a player you
  started earlier, look it up again through the API with the same `SoundID` (`BroAudio.Stop(id)`,
  `BroAudio.HasAnyPlayingInstances(id)`), or read scene state (`voices`).
- Frames advance between `eval` calls but not inside one, so a fade or delay is observed by calling again
  later. Fades run on capped `Time.deltaTime`, so allow ≥1 s of slack before asserting a fade finished.
- `BroAudio.*` play verbs throw outside Play Mode (`SoundManager.Instance`). Run `play` first.
- The first `eval` after a domain reload takes far longer than the rest (Roslyn warm-up). Run
  `unity cmd script eval --code 'return 1;' --timeout 120` once after `play`, before any recorded step.
- The chaining API is made of extension methods, and those only resolve with `using Ami.BroAudio;` at the
  start of the code. Without it, `p.AsDominator()` binds to the `internal` interface member and fails with
  "inaccessible due to its protection level". Fully qualified static calls work too:
  `Ami.BroAudio.BroAudioChainingMethod.AsBGM(p)`.
- A successful eval prints the bare value as JSON, for example `"ok"`. One that doesn't compile or throws
  prints `"success": false` with the reason in `"message"`. An eval that throws has already run the lines
  before the throw.

Feature-specific recipes live in [features/README.md](features/README.md). Read the feature file before
driving it, and drive **every** entry point it lists, not only the convenient one.

## Evidence

`bro.sh eval/voices/mixer/log` append each call, its timestamp and its result to
`$VERIFY_OUT/transcript.md`. The default is `Logs/verify/latest/`. Give each proof its own folder:

```bash
export VERIFY_OUT="Logs/verify/$(date -u +%Y%m%dT%H%M%SZ)-<feature>"
```

`Logs/` is git-ignored and survives both `cleanup` and quitting the Editor. Point the user at that path when
you report.

What counts as proof:
- Go through the public `Ami.BroAudio.BroAudio` / `IAudioPlayer` API with an authored entity. Calling
  internals, reflection or test-fixture helpers (`BroAudioTestFixture`, `TestAudioLibrary`) proves something
  else.
- Record the action and the state before and after it: `voices` (or `mixer`) before the call, the call's
  return value, then `voices` / `mixer` again. A lone final snapshot proves nothing.
- Check side effects as well as what's visible. Mixer parameters, the track a voice is routed to, and the
  console (`bro.sh log`) should show no new `[BroAudio]` errors or exceptions caused by the drive.
- You can't hear the audio, so prove it audibly happened with `voices`: `isPlaying`, the clip, `time`
  advancing between two reads, a non-zero volume, and a group that isn't at -80 dB (`mixer TrackN`).
- Editor windows (Library Manager etc.) don't show in `capture game_view`. To prove one, open it with
  `unity cmd editor invoke_menu --path <menu path>`, capture it with `unity cmd capture editor_window
  --window <title or type name> --output-path <png>`, look at the image, and check the asset change it should
  make with an `eval` that reads the asset.
- Don't use mocks. Everything here runs against the real `SoundManager` and `BroAudioMixer`.

## Cleanup

```bash
.claude/skills/verify/bro.sh cleanup
```

Leaving Play Mode resets all runtime state. The Editor is closed (`unity close`, no save) only when
`Logs/verify/.launched-pid` matches the PID that `unity status` shows. A user-owned Editor stays open. Never
kill `Unity.exe` by name. Evidence folders under `Logs/verify/` stay. If a drive changed an asset (Library
Manager journeys), revert that asset with `git checkout -- <path>`, and only that path, before you finish.

## Gotchas

- Opening the Editor runs `BroUserDataGenerator`, which logs `Copied <x>.meta to …/Resources`. That's
  expected and doesn't change the git working tree.
- An `OverflowException` from `UnityEditor.Scripting.APIUpdater.AssemblyDependencyGraph` at startup is
  Unity-internal, not BroAudio.
- The default scene has no `AudioListener`, so Unity logs that there are no listeners. Voices still play and
  report state, so don't treat that log as a failure.
- Loops hand over to a fresh player rather than using `AudioSource.loop`, so a looping sound's voice changes
  `AudioPlayer(Clone)` and mixer track (`Track1` → `Track2`) at the loop point. Track a sound by its
  `SoundID`, not by its player or track.
