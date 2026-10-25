# Volume and pitch

A developer changes loudness or pitch for everything, for one audio type, or for one sound, either instantly
or with a fade. They hear the change on the sounds that are already playing.

## Sub-features

- `vol-global`: `SetVolume(vol[, fade])` scales every sound.
- `vol-type`: `SetVolume(BroAudioType.X, vol[, fade])` scales only that type.
- `vol-sound`: `SetVolume(id, vol[, fade])` scales one sound.
- `pitch`: `SetPitch(pitch[, type][, fade])` and `SetPitch(id, pitch)` change the pitch.

## How to get to it (user POV)

- Game code: the `BroAudio.SetVolume` / `BroAudio.SetPitch` overloads.
- Scene UI: a `SoundVolume` component bound to a Slider (*GameObject > BroAudio > Sound Volume*).

## Driving it with bro.sh

Preconditions:

- Fresh Play Mode with `BGM` playing (see play-stop). Note its `group=TrackN` from `voices`.

- **Baseline.** Run `bro.sh mixer TrackN` and `bro.sh voices`. These are the before values.
- **Per type.** Run `bro.sh eval 'Ami.BroAudio.BroAudio.SetVolume(Ami.BroAudio.BroAudioType.Music, 0.25f); return "ok";'`.
  Read `mixer TrackN` again: it has dropped by about 12 dB (linear 0.25 ≈ −12 dB) from the baseline.
- **Other type is untouched.** Play `Beach` (Ambience) as well, and repeat the per-type call for Music.
  Beach's track dB doesn't change.
- **Fade.** Run `SetVolume(Ami.BroAudio.BroAudioType.Music, 1f, 3f)`, then read `mixer TrackN` at ~1 s and
  at ≥4 s. The value climbs back to the baseline.
- **Pitch.** Run `bro.sh eval 'Ami.BroAudio.BroAudio.SetPitch(Ami.BroAudio.BroAudioType.Music, 1.5f); return "ok";'`.
  `voices` shows `pitch=1.5` on the BGM voice, or the track `_Pitch` mixer parameter changes, depending on
  the pitch setting in the runtime settings.
- **Proof.** Before and after `mixer` readings for the affected track and one unaffected track.

## Gotchas

- `AudioSource.volume` is linear, and BroAudio applies loudness on the mixer track in dB. Read the change
  from `mixer TrackN`, not from `vol=` in `voices`.
- A handover moves the voice to another track, so take `TrackN` again from `voices` right before each mixer
  read.
- Volume and pitch set by type persist for the rest of the Play session. Stop and replay before the next
  recipe.
