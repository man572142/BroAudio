# Audio effects

A developer muffles or thins out sounds on the fly, for example a low-pass when the player goes underwater.
They can apply it globally or per audio type with `SetEffect`, or let one "dominator" sound duck or filter
everything else while it plays.

## Sub-features

- `fx-lowpass`: `SetEffect(Effect.LowPass(freq[, fade]), type)` lowers `Effect_LowPass`.
- `fx-highpass`: `SetEffect(Effect.HighPass(...))` raises `Effect_HighPass`.
- `fx-reset`: `Effect.ResetLowPass()` / `ResetHighPass()` returns the parameter to neutral.
- `fx-dominator`: `Play(id).AsDominator().LowPassOthers(freq)` / `QuietOthers(vol)` / `HighPassOthers(freq)`
  filters or ducks every other sound while the dominator plays.

## How to get to it (user POV)

- Game code: `BroAudio.SetEffect(Effect.X(...), BroAudioType.Y)`.
- Game code: chaining `.AsDominator().LowPassOthers(...)` onto a play.
- Inspector: an entity's effect track settings in the Library Manager, and the Audio Effect editor
  (*Tools > BroAudio > Audio Effect Editor*).

## Driving it with bro.sh

Preconditions:

- Fresh Play Mode with `BGM` playing.
- `bro.sh mixer Effect_LowPass Main_LowPass` reads `22000.00` for both.

- **Low-pass by type.** Run `bro.sh eval 'Ami.BroAudio.BroAudio.SetEffect(Ami.BroAudio.Effect.LowPass(800f), Ami.BroAudio.BroAudioType.Music); return "ok";'`.
  `bro.sh mixer Effect_LowPass` reads `800.00`.
- **Reset.** Run `bro.sh eval 'Ami.BroAudio.BroAudio.SetEffect(Ami.BroAudio.Effect.ResetLowPass(), Ami.BroAudio.BroAudioType.Music); return "ok";'`.
  `Effect_LowPass` reads `22000.00` again.
- **Dominator.** Run `bro.sh eval 'var p=Ami.BroAudio.BroAudio.Play(ID(Explosion)); Ami.BroAudio.BroAudioChainingMethod.LowPassOthers(Ami.BroAudio.BroAudioChainingMethod.AsDominator(p), 500f, 0f); return p.IsActive.ToString();'`.
  It returns `True`, and the very next `bro.sh mixer Main_LowPass` reads `500.00`. Once the Explosion has
  finished, `Main_LowPass` goes back to `22000.00`.
- **Proof.** Before, during and after `mixer` readings, and `bro.sh log` with no
  `Exposed name does not exist` for a BroAudio parameter.

## Gotchas

- `SetEffect` uses `Effect_*` parameters (the Effect track). A dominator uses `Main_*` parameters (the Main
  track). Read the right one.
- `Explosion` is short, so read `Main_LowPass` in the call right after the play, or the dominator may already
  be gone.
- `SetEffect(Effect.None)` is not a "reset all". Don't use it as cleanup, and leave Play Mode instead.
- The `mixer` helper reports `<not exposed>` and Unity logs `Exposed name does not exist` for a wrong
  parameter name. That's a typo in the recipe, not a product failure.
