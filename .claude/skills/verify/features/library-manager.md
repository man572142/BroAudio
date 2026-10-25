# Library Manager

The Library Manager is the main authoring window. In it, a developer creates `AudioAsset` libraries, adds
entities (sounds), drags clips in, and sets each sound's type, volume, loop and playback options. Every
`SoundID` in game code refers to one of those entities.

## Sub-features

- `lm-open`: the window opens from the menu and lists the project's `AudioAsset`s.
- `lm-edit-entity`: changing an entity field (for example master volume) is saved to that entity's `.asset`.
- `lm-new-entity`: adding an entity creates an asset that plays through the `play-stop` recipe.

## How to get to it (user POV)

- Menu *Tools > BroAudio > Library Manager*.
- Double-click an `AudioAsset` in the Project window.

## Driving it with bro.sh

Preconditions:

- Edit Mode (`bro.sh stop`). `git status --short Assets/BroAudio/Samples/Demo/AudioAssets` is clean.
- Computer-use access to the Unity Editor app, for screenshots and clicks. IMGUI windows have no
  accessibility handles that the CLI can reach.

- **Open.** Run `unity cmd menu --path "Tools/BroAudio/Library Manager"`, then take a computer-use
  screenshot. A window titled *Library Manager* shows the `Demo` asset and its entity list (`BGM`, `Beach`,
  …).
- **Edit an entity.** Through computer-use, select `UISound` and change its master volume. Then run
  `bro.sh eval 'return UnityEditor.AssetDatabase.LoadAssetAtPath<Ami.BroAudio.Data.AudioEntity>("Assets/BroAudio/Samples/Demo/AudioAssets/Demo/UISound.asset").MasterVolume.ToString();'`
  and `git diff --stat Assets/BroAudio/Samples/Demo/AudioAssets/Demo/UISound.asset`. Both show the new value.
- **Plays as edited.** Run `bro.sh play` and play `UISound` through the play-stop recipe, then read its track
  with `mixer`.
- **Proof.** The screenshot before and after the edit, the eval read-back, and the `git diff`.
- **Restore.** Run `git checkout -- Assets/BroAudio/Samples/Demo/AudioAssets`.

## Gotchas

- `capture_game_view` / `screenshot` capture only the Game and Scene views, never editor windows. Use a
  computer-use screenshot.
- Assets are written when the window saves them (on losing focus or closing it), so close the window or
  run `unity cmd save_all` before reading the asset back.
- `unity cmd menu` needs the full menu path. Run it with no `--path` to list the valid paths.
