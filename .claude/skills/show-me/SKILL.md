---
name: show-me
description: Turn BroAudio issues into something a person can hear and see - a Play Mode demo scene that triggers each issue live beside a correct reference, plus an HTML page with the recordings, a case-by-version overview and the details. Use when the user wants to hear, see or try an issue themselves, asks to demonstrate or explain bugs or review findings with a demo, or wants to confirm by ear that a fix works.
---

# Show me

One run turns a set of issues into two outputs:

1. **The demo**: a scene the user runs. Pick a case, read When / Listen for / Why / Status, press Play live, compare the issue with its **reference**.
2. **The page**: an artifact with an overview of case by version and, per case, the details and the demo's real recordings.

The reader is a developer who will judge with their own ears. Write plainly and practically: what happens, when, why. Describe the mechanism itself instead of an analogy for it.

The UI, recording, drawing and page are done in `demo/` and `page/`. You write two files per run: `ShowMeCases.cs` and the page's `cases.js`. `.claude/skills/show-me/show-me.sh` does the rest; run it without arguments for its commands. It drives the Editor through the [verify](../verify/SKILL.md) skill: read its Launch, Doctor and Drive sections first, and tell the user before you start in an Editor of theirs, because it plays sounds aloud. Wait while tests run in any open Editor, another checkout's included: the `unity` CLI can probe them all, and the error that leaves in their console fails tests.

## 1. Choose the cases

One case per symptom. For each, find:

- **The trigger**, in public `BroAudio` / `IAudioPlayer` calls only. An issue that no public call reaches is no case: say so in the summary instead.
- **The reference**: the closest calls that behave correctly, so that the issue is the only difference to hear.
- **The measure**: one number that tells the two apart, taken against the sound's own clip (`DbAgainstClip`, `Percent`). A comparison with another run hides a fault that both have.

Done when every issue you were given has a case or a stated reason for having none.

## 2. Build the demo

```bash
export UNITY_PROJECT_PATH="$(pwd -W)"   # several Editors can be open: use this checkout's
S=.claude/skills/show-me/show-me.sh
.claude/skills/verify/bro.sh launch
$S install            # then write Assets/ShowMe/ShowMeCases.cs
$S build
$S record <label>
```

`ShowMeCases.cs` holds the sounds and the cases; its sample shows the format, `ShowMe.cs` documents each field and helper. In a run's coroutine:

- `StartRecording()` after any setup the listener shouldn't hear, `MarkFault("First beat", 0.1f)` where the fault belongs, in the reference too, and `MeasureFromHere()` when only the rest counts.
- `Code` shows the calls that `Play` makes. Change them together.
- Choose a sound that exposes the fault: a sharp attack for a lost start, a steady tone for a wrong level. For an issue tied to authored data, use the real entity through `ExistingEntity`.
- Give a case with a result that differs between plays an odd number of `Takes`, and a `Score` to order them by. The page shows the middle take and says so.
- An issue to see rather than hear gets `Look` without `Listen`, and `State` for a live value. Its page lanes show `shot-<label>-<case>-<run>.png` from the page folder, which you capture yourself.

Done when the measured results tell every issue from its reference, the references measure clean, and you have looked at every `demo-<n>.png` in the recording's folder. If an issue doesn't reproduce, report that as its result.

## 3. Compare the versions

Record one label for each combination of code and Unity version that the status depends on: at least the code before the change and with it, on every Unity version that behaves differently. Only call an issue new when the code before the change was recorded without it, under the same conditions.

- **Other code**: `$S swap <ref>`, `$S build`, `$S record <label>`, then `$S restore`. Swap backs up the user's own mixer and settings, which git ignores, and refuses to run over uncommitted changes. It needs a commit, so commit a fix before you compare it.
- **Another Unity version**: open a separate worktree with it, because Unity rewrites project files on an upgrade. Copy `ShowMeCases.cs` there and set `SHOW_ME_OUT` to the same absolute folder in both.
- **An Editor the `unity` CLI can't drive**: ask the user to build and record from the Tools > Show Me menu, then move `Logs/show-me/rec/<version>` to `$SHOW_ME_OUT/rec/<label>`.

After the last version, update each `Status` in the demo with what you found, and build it once more.

Done when `restore` reports no changed files, and every version that a status names has a recording.

## 4. Write the page

`$S page` packs the recordings and drafts the page from the demo's text in `Logs/show-me/latest/page/`. Later runs only replace the recordings, so what you write stays. If you change the cases, record every label again.

- `index.html`: replace each `TODO`. The first paragraph is the conclusion: what to act on first, what is new, what is older.
- `cases.js`: name the versions, set `reference` to a version whose reference runs measured clean, and turn each cell into a verdict of a few words, or `OK`. Add the detail that the demo had no room for, such as a workaround. Set `zoom` where the fault is too short to see in the whole recording.

`$S preview` lists what is still to write and makes the self-contained `preview.html`. Open that one in the browser pane, which doesn't load a local page's other files. Check that every lane draws and has its measured text, that Play works, and that light, dark and phone width read well.

Publish `index.html`, `versions.js`, `cases.js` and the `rec-*.js` and `shot-*.png` files as one artifact with `publish_files`. Then open it and check that the recordings load there too. Without an artifact tool, give the user `preview.html`.

## 5. Hand over

- Leave `Assets/ShowMe/` in place, uncommitted, for the user to run; `$S remove` deletes it once they are done.
- Finish with `bro.sh cleanup`, unless the user is about to run the demo in that Editor.
- Report the page link, how to open the demo (project folder, Unity version, `Assets/ShowMe/Generated/ShowMe.unity`), and one line per case with its status. Name what you couldn't reproduce or didn't test.
