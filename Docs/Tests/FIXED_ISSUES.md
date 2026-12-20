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
| 74 | Volume / Mixer | From Unity 6.6, a sound's attack could be swallowed when its pooled mixer track changed level as it started | pending |
| 75 | Editor / Compatibility | BroAudio's editor code did not compile on Unity 2020.3, the declared minimum version (issue reporter) | pending |
| 76 | Editor / Mixer | Adding a mixer track crashed the Editor when the mixer's snapshot had been renamed | pending |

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

## 74. Sharp attacks were swallowed on Unity 6.6

**What was wrong:** BroAudio set each sound's level on the pooled mixer track it borrowed, in the same frame the
sound started. From Unity 6.6 the mixer fades a track's level in over a few milliseconds instead of jumping,
so a sound whose energy sits in its first moments (a hit, a click, a footstep) lost most of its attack.
Effect sends fade the same way on every Unity version, so sounds played with a track effect lost theirs too.

**How it's fixed:** A sound's starting level now goes on its AudioSource, which applies it exactly when the
sound starts. Later volume changes and fades move the track. Idle tracks wait at full level, already routed
the way their last sound used them, so a new sound rarely needs to change its track as it starts.

Two cases needed more. A sound played in the very first frame uses its track as the mixer asset saved it, which
was muted: the shipped mixer now saves its tracks at full level, and updating a project raises the ones still
muted in its own copy. The first sounds played after turning on a track effect found no track routed through it:
BroAudio now keeps a few idle tracks routed through the effect while any audio type uses one, and fewer when
idle tracks run short, so other sounds still find a free one. A sound played within a few milliseconds of
turning the effect on, or a burst larger than those spare tracks, can still lose some of its attack.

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
