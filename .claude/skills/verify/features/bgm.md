# Background music

A developer marks a play as background music. Only one BGM plays at a time: starting another one replaces
it, using the chosen transition (an immediate cut, fade-in only, fade-out only, or a crossfade).

## Sub-features

- `bgm-single`: a second `AsBGM()` play replaces the first instead of layering on top of it.
- `bgm-transition`: `SetTransition(Transition.X[, fade])` sets how the replacement happens.
- `bgm-always`: with the runtime setting *Always Play Music As BGM* on, a Music-type sound acts as BGM even
  without calling `AsBGM()`.

## How to get to it (user POV)

- Game code: `BroAudio.Play(id).AsBGM().SetTransition(Transition.CrossFade, 2f)`.
- Preferences window (*Tools > BroAudio > Preferences*): the *Always Play Music As BGM* toggle.

## Driving it with bro.sh

Preconditions:

- Fresh Play Mode, with no voices playing.
- The second BGM is an Ambience loop (`Beach` or `DesertWind`), because the demo library has only one Music
  entity.

- **First BGM.** Run `bro.sh eval 'Ami.BroAudio.BroAudioChainingMethod.AsBGM(Ami.BroAudio.BroAudio.Play(ID(BGM))); return "ok";'`.
  `voices` shows `fALLING`.
- **Replace immediately.** Run `bro.sh eval 'var m=Ami.BroAudio.BroAudioChainingMethod.AsBGM(Ami.BroAudio.BroAudio.Play(ID(Beach))); Ami.BroAudio.BroAudioChainingMethod.SetTransition(m, Ami.BroAudio.Transition.Immediate); return "ok";'`.
  On the next `voices`, only the Beach clip is playing.
- **Crossfade.** Restart from `BGM`, then play `Beach` as BGM with
  `SetTransition(m, Ami.BroAudio.Transition.CrossFade, 3f)`. A `voices` read at ~1 s shows both clips
  playing. One at ≥4 s shows only Beach.
- **Proof.** The transcript shows `voices` before the replacement, right after it, and once the transition
  has finished.

## Gotchas

- `AsBGM` and `SetTransition` are extension methods. Call them as statics on `BroAudioChainingMethod` or
  start the code with `using Ami.BroAudio;` (see SKILL.md), or eval fails to compile.
- Turning on *Always Play Music As BGM* writes the `BroRuntimeSetting` asset. Restore it with
  `git checkout -- Assets/BroAudio/Resources/BroRuntimeSetting.asset` afterwards.
