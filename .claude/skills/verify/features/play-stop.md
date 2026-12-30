# Play and stop a sound

A developer plays a Library Manager-authored sound by its `SoundID`. They hear it start on a pooled
`AudioPlayer` routed to a BroAudio mixer track, and it goes silent when they stop it, pause it, or let it
fade out.

## Sub-features

- `play-basic`: `BroAudio.Play(id)` returns an active player, and a voice starts playing the entity's clip.
- `play-stop`: `BroAudio.Stop(id)` ends the voice, and `HasAnyPlayingInstances(id)` turns false.
- `play-stop-type`: `BroAudio.Stop(BroAudioType.X)` stops every sound of that type.
- `play-pause`: `Pause(id)` holds the voice's `time`, and `UnPause(id)` resumes from that position.
- `play-fade`: `Play(id, fadeIn)` and `Stop(id, fadeOut)` ramp the track volume rather than cutting it.
- `play-soundsource`: a `SoundSource` component with *Play On Enable* plays its sound when enabled.

## How to get to it (user POV)

- Game code: `BroAudio.Play(soundID)` or `soundID.Play()`, including the `position` / `followTarget` /
  `fadeIn` overloads.
- Game code: `BroAudio.Stop`, `Pause` and `UnPause`, by `SoundID` or by `BroAudioType`.
- Scene authoring: *GameObject > BroAudio > Sound Source*, then set the sound and enable the object.

## Driving it with bro.sh

Preconditions:

- Play Mode was just entered (`bro.sh play`), and `bro.sh voices` prints `(no playing voices)`.

- **Play.** Run `bro.sh eval 'var p=Ami.BroAudio.BroAudio.Play(ID(BGM)); return p.IsActive+" "+p.ID;'`.
  It returns `True BGM`. Then `bro.sh voices` shows one `AudioPlayer(Clone)` with `clip=fALLING`, `vol` > 0,
  and `group=TrackN`.
- **It's really audible.** Run `bro.sh voices` again a second or more later. `t=` has advanced. Run
  `bro.sh mixer TrackN` with that voice's group: it reads above `-80.00`.
- **Pause / unpause.** Run `bro.sh eval 'Ami.BroAudio.BroAudio.Pause(ID(BGM)); return "paused";'`. Run
  `voices` twice, ≥1 s apart. Both print `(no playing voices)`, because a paused source isn't
  `isPlaying`. Then run `bro.sh eval 'Ami.BroAudio.BroAudio.UnPause(ID(BGM)); return "resumed";'`, and
  `voices` shows BGM back with `t` advancing. For a resume-position proof, read `t` immediately before
  `Pause` and again immediately after `UnPause`. Allow for the pause fade-out, during which `t` keeps
  advancing.
- **Stop.** Run `bro.sh eval 'Ami.BroAudio.BroAudio.Stop(ID(BGM)); return Ami.BroAudio.BroAudio.HasAnyPlayingInstances(ID(BGM));'`.
  It returns `False` right away, even while the stop fade is still running. The proof is `voices` ≥1 s
  later printing `(no playing voices)`.
- **Fade.** Run `bro.sh eval 'Ami.BroAudio.BroAudio.Play(ID(BGM), 3f); return "ok";'`, then `mixer TrackN`
  at roughly 0.5 s, 1.5 s and 4 s. The dB value rises and then holds.
- **Stop by type.** Play `BGM` (Music) and `Beach` (Ambience). Run
  `bro.sh eval 'Ami.BroAudio.BroAudio.Stop(Ami.BroAudio.BroAudioType.Music); return "ok";'`. After ≥1 s,
  `voices` shows only the Beach clip.
- **SoundSource.** The CLI's scene commands fail in Play Mode, so set the object up in Edit Mode. Create it
  with `unity cmd gameobject create`, turn it off with `unity cmd gameobject set_active`, and add the
  component with `unity cmd component add` (type `Ami.BroAudio.SoundSource`). Then set `_sound._entity` and
  `_playOnEnable` with `unity cmd component set_field`. After `bro.sh play`, run
  `bro.sh eval 'foreach(var s in UnityEngine.Object.FindObjectsByType<Ami.BroAudio.SoundSource>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None)) s.gameObject.SetActive(true); return "on";'`
  and check `voices`. Delete the object with `unity cmd gameobject delete` after `bro.sh stop`.
- **Proof.** Keep `$VERIFY_OUT/transcript.md` with the before/after `voices` readings, and finish with
  `bro.sh log 20` showing no new `[BroAudio]` error.

## Gotchas

- Git Bash rewrites an argument that starts with `/` into a Windows path, so pass a hierarchy path to
  `--target` without the leading slash.
- `BGM` loops by player handover, so its voice moves between `Track1` and `Track2` and `t` jumps back at the
  loop point. Compare readings close together, or follow the sound by `SoundID`.
- Short SFX (`Explosion`, `Shoot`) can finish between two `eval` calls, so use `BGM` or an Ambience loop
  when you need a voice that's still there on the next read.
- `p.IsPlaying` can read `False` in the same eval as `Play`, because playback starts on a later frame.
  Assert on the next call.
- The global playback group rejects a second play of the same authored ID within 0.04 s. Two `Play` calls
  in one eval only start one voice.
