# Fixed Issues

Issues found while building the regression suite that have been fixed but not yet shipped on `main`.
Written in plain language for release notes and future review. Open findings stay in
[TEST_FINDINGS.md](TEST_FINDINGS.md).

Once a fix ships on `main`, its row and section are deleted. Its number stays retired, so a new finding
never reuses it; numbers up to 73 are retired.

| # | Area | Issue | Commit |
|---|---|---|---|
| 45 | Playback / Handover | A looping sound with an added filter and a decorator multiplied its effect list, and Unity's refusal logs, at every loop seam | pending |
| 49 | Teardown | Stop/Pause/SetVolume/SetPitch on a player handle threw once the SoundManager was destroyed | pending |
| 51 | Volume / Master | Setting the master volume at once during a master fade did not stop the fade, which then overrode the new volume | pending |
| 53 | Easing | A fade's last frame could stop short of its target, or write NaN to the mixer | pending |
| 60 | Playback / Validation | Playing on a null or destroyed follow target threw a raw NullReferenceException | pending |
| 69 | Editor / Core data | A corrupted legacy core-data file threw out of user-data generation | pending |
| 74 | Volume / Mixer | On newer Unity patches, a sound's attack could be swallowed when its pooled mixer track changed level as it started | pending |
| 75 | Editor / Compatibility | BroAudio's editor code did not compile on Unity 2020.3, the declared minimum version (issue reporter) | pending |
| 76 | Editor / Mixer | Adding a mixer track crashed the Editor when the mixer's snapshot had been renamed | pending |
| 77 | Playback / Handover | The cross-fade between Chained clips and between seamless loops could dip or swell | pending |
| 78 | Playback / BGM | The first beat of a looping BGM reached the AudioReverbZones, and so did every loop after the first | pending |

---

## 45. Looping sounds with an added filter multiplied their effect list at every seam

**What was wrong:** A looping sound hands its state to a fresh player at each seam, including filters added
through `AddLowPassEffect` and friends. That transfer ran once per attached
decorator (BGM, Dominator) plus once more. Unity allows only one filter of each type per GameObject, so every
extra copy was refused with an untagged console message, yet each still added an entry to the player's list.
The list doubled or tripled at every seam, so a long-running loop did exponentially more work and logging
at each one.

**How it's fixed:** The receiving player skips any filter type it already has, so repeated transfers are
harmless and one filter with one entry carries across every seam.

## 49. Player handles threw during teardown

**What was wrong:** Holding an `IAudioPlayer` and calling `Stop`, `Pause`, `UnPause`, `SetVolume` or
`SetPitch` on it after the SoundManager was destroyed, typically from `OnDestroy` or on application quit,
threw a `BroAudioException`. The handle tried to check a setting on the destroyed manager before deciding to
do nothing.

**How it's fixed:** The handle checks that the manager still exists first, so these calls are silent no-ops
during teardown, like the matching `BroAudio.*` calls.

## 51. A master fade overrode a volume set after it

**What was wrong:** Calling `BroAudio.SetVolume(volume)` without a fade while an earlier master fade was still
running set the new volume for one frame, then the old fade carried on to its own target. The same happened
when the new volume equalled the current one, for example while the game was paused: the fade resumed as soon as
the game did.

**How it's fixed:** Setting the master volume always stops the running master fade first, so the last call wins.

## 53. Fades could end short of their target, or on NaN

**What was wrong:** The easing function meant to clamp its input to 0–1 but discarded the clamped value.
Several ramps (master volume, effect parameters) evaluate one step past the end on their last frame, so
curves that turn back down past the end, including the default fade-out curve, stopped slightly short of
the target, and `InCirc` wrote NaN to the mixer, leaving the master stage broken until a zero-fade
`SetVolume`.

**How it's fixed:** The clamp is applied, so every ramp ends exactly on its target.

## 60. A null or destroyed follow target threw

**What was wrong:** `BroAudio.Play(id, transform)` with a null or destroyed `Transform` threw a
`NullReferenceException` before any validation, where every other invalid input logs an error and returns
an inactive player.

**How it's fixed:** The follow target is checked first: the call logs an error and returns the inactive
player.

## 69. A corrupted legacy core-data file aborted user-data generation

**What was wrong:** When upgrading from an old BroAudio version, the user-data generator reads the legacy
core-data JSON. If that file was malformed, `TryParseCoreData` threw instead of returning false, and
generation stopped.

**How it's fixed:** A parse error logs a warning and returns false, so generation falls back to the default
output path.

## 74. Sharp attacks were swallowed on newer Unity patches

**What was wrong:** BroAudio set each sound's level on the pooled mixer track it borrowed, in the same frame the
sound started. From Unity 6000.0.84f1, 6000.3.25f1, 6000.6.2f1 and 6000.7.0b1 on, the mixer fades a track's level
in over a few milliseconds instead of jumping, so the first milliseconds of the sound were lost. Sounds with an
effect turned on lost them on every Unity version, because the mixer has always faded effect sends in.

**How it's fixed:** A sound no longer changes its track as it starts. Idle tracks wait in every position a sound
can start from: at full level, silent for a fade-in, or routed through the effects. Each sound takes one that is
already where it needs it, and its starting volume goes on the AudioSource, which applies at once. The track then
does every later volume change, as before.

**Still limited:** a sound boosted above 100% reaches its boost over a few milliseconds on those versions. When more
than a dozen sounds of the same kind start at the same moment, the extra ones can lose some of their attack on
those versions, or start slightly loud on the others.

## 75. The editor code did not compile on Unity 2020.3

**What was wrong:** The issue reporter used two things Unity 2020.3 doesn't have: the `NamedBuildTarget`
overload of `PlayerSettings.GetScriptingBackend`, and deconstructing a dictionary entry in a `foreach`
(`KeyValuePair.Deconstruct`). The whole BroAudio editor assembly failed to compile on 2020.3, the minimum
version in `package.json`, so the package couldn't be used there at all.

**How it's fixed:** Editors before 2022.3 use the `BuildTargetGroup` overload, matching how
`ScriptingDefinesUtility` already handles this, and the loop reads each entry's `Key` and `Value`.

## 76. Adding a mixer track crashed the Editor when the snapshot was renamed

**What was wrong:** Adding tracks from Preferences or the Dev Tools window looked up the mixer's snapshot by its
default name to copy the level of an existing track. In a project that had renamed the snapshot, Unity was
handed no snapshot at all and the whole Editor crashed.

**How it's fixed:** The level is now copied through the snapshot the mixer starts with, whatever its name. If the
mixer has none, the new track keeps Unity's default level.

## 77. The cross-fade between two clips could dip or swell

**What was wrong:** When a Chained sound moves from its Start clip to its Loop clip, or a seamless loop repeats,
one sound fades out while the next fades in. Each fade began on whichever frame noticed that it was due, so the
two were out of step by a different amount every time, and the mix dipped or swelled. The first clip could also
end before its fade-out did, with a small click.

**How it's fixed:** A fade that begins a little late now starts at the level it should have reached by then on the
audio clock. It still ends on time, and the two stay in step.

## 78. A looping BGM could be heard through reverb zones

**What was wrong:** BGM is meant to ignore Unity's AudioReverbZones and to play at the highest priority. A looping
sound is scheduled a moment ahead, but these two settings were applied only on the frame that noticed it had started,
so the first beat still went to the reverb zone around the listener. Every loop after the first never got them at all,
because the next player is prepared before it learns that it is playing BGM.

**How it's fixed:** Both settings are now applied before the sound is scheduled, and each loop tells the next one that
it is BGM.
