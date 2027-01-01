#!/usr/bin/env bash
# Builds, runs and records the show-me demo in this checkout's Unity Editor, and builds its page.
#   install         copy the demo template to Assets/ShowMe (keeps an existing ShowMeCases.cs)
#   build           compile, then create the sounds and the scene
#   record <label>  play every take of every case, save it as version <label>, and screenshot the demo
#   page            turn the recordings into the page
#   preview         check that nothing is left to write, and make a self-contained copy of the page
#   swap <ref>      put another commit's BroAudio in the project, with its tests and mixer, after a backup
#   restore         undo swap
#   remove          delete Assets/ShowMe
# Output goes to $SHOW_ME_OUT, default Logs/show-me/latest. To gather several checkouts, give them the same absolute path.
set -uo pipefail

SKILL="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$SKILL/../../.." && pwd)"
BRO="$SKILL/../verify/bro.sh"
DEMO="$ROOT/Assets/ShowMe"
SWAP="$ROOT/Logs/show-me/.swap"
PACKAGE=Assets/BroAudio
# The tests call internals, so they only compile with the package of their own commit. Their other assets stay:
# without them, Unity drops the references that tracked project assets have to them.
CODE=("$PACKAGE" 'Assets/Tests/*.cs*' 'Assets/Tests/*.asmdef*')
# The user's own copies of the mixer and settings. Git ignores them, so only a backup can bring them back.
USER_DATA=("$PACKAGE/Resources" "$PACKAGE/Editor/Resources")
cd "$ROOT"
OUT="$(realpath -m "${SHOW_ME_OUT:-Logs/show-me/latest}")"
# Several Editors can be open: this makes the CLI, and bro.sh, use the one of this checkout.
export UNITY_PROJECT_PATH="$(cygpath -m "$ROOT" 2>/dev/null || echo "$ROOT")"

die() { echo "FAIL: $*" >&2; exit 1; }
native() { cygpath -m "$1" 2>/dev/null || echo "$1"; }
ueval() { # ueval <C#>: prints the result, fails when it doesn't compile or throws
  local res; res="$(unity cmd script eval --timeout 120 --result-only --code "$1")" || { echo "$res" >&2; return 1; }
  sed 's/^"\(.*\)"$/\1/' <<< "$res"
}

warm_up() { # The first eval after a domain reload compiles for longer than the CLI waits, so spend one on nothing.
  for _ in $(seq 30); do ueval 'return "ok";' > /dev/null 2>&1 && return; sleep 1; done
  die "the Editor doesn't answer"
}

compile() {
  local status=""
  unity cmd editor status > /dev/null 2>&1 || die "no Editor for $ROOT: run bro.sh launch"
  ueval 'UnityEditor.AssetDatabase.Refresh(); return "ok";' > /dev/null 2>&1 # A compile cuts this call off.
  sleep 2
  for _ in $(seq 200); do
    unity cmd script recompile > /dev/null 2>&1 && break
    # Refused while scripts have compile errors, and fails during a domain reload. Only the first is final.
    status="$(unity cmd script recompile_status --result-only 2>/dev/null)"
    grep -q '"failed": *true' <<< "$status" && die "scripts don't compile: $status"
    sleep 1
  done
  for _ in $(seq 200); do
    status="$(unity cmd script recompile_status --result-only 2>/dev/null)"
    if grep -qE '"status": *"(completed|up_to_date)"' <<< "$status"; then
      grep -q '"failed": *true' <<< "$status" && die "scripts don't compile: $status"
      # Stays true from an earlier failure until the domain has reloaded.
      if grep -q '"compilationFailed": *false' <<< "$status"; then warm_up; return; fi
    fi
    sleep 1
  done
  die "the compile didn't finish: $status"
}

restore_package() {
  local ref; ref="$(cat "$SWAP/ref")"
  git restore --worktree -- "${CODE[@]}"
  # Files only the other commit has are untracked here, so git leaves them.
  git diff --name-only -z --no-renames --diff-filter=A HEAD "$ref" -- "${CODE[@]}" | xargs -0 -r rm -f --
  local dir
  for dir in "${USER_DATA[@]}"; do
    [ -d "$SWAP/$dir" ] || continue
    cp -a "$SWAP/$dir/." "$dir/"
    diff -r "$SWAP/$dir" "$dir" || die "$dir differs from its backup in $SWAP/$dir, which is kept"
  done
  rm -rf "$SWAP"
}

case "${1:-}" in
  install)
    mkdir -p "$DEMO/Editor"
    cp "$SKILL/demo/ShowMe.cs" "$DEMO/"
    cp "$SKILL/demo/Editor/ShowMeSetup.cs" "$DEMO/Editor/"
    [ -f "$DEMO/ShowMeCases.cs" ] || cp "$SKILL/demo/ShowMeCases.cs" "$DEMO/"
    echo "write the cases in Assets/ShowMe/ShowMeCases.cs" ;;
  build)
    compile
    ueval 'ShowMeSetup.TryBuild(); return "ok";' > /dev/null 2>&1
    for _ in $(seq 60); do
      res="$(ueval 'return ShowMeSetup.BuildResult ?? "no result";' 2>/dev/null)" && break
      sleep 1
    done
    [ "$res" = built ] || die "$res"
    echo built ;;
  record)
    label="${2:?usage: record <label>}"; dir="$OUT/rec/$label"
    [[ $label =~ ^[A-Za-z0-9._-]+$ ]] || die "use letters, digits, dots and dashes in the label"
    rm -f "$dir/manifest.json"
    [ "$(ueval 'return UnityEditor.EditorApplication.isPlaying ? "yes" : "no";')" = yes ] && die "leave Play Mode first"
    ueval 'if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ShowMeSetup.ScenePath) UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ShowMeSetup.ScenePath); return "ok";' > /dev/null || die "build the demo first"
    "$BRO" play || die "Play Mode didn't start"
    warm_up
    ueval "ShowMe.Instance.Record(\"$(native "$dir")\"); return \"ok\";" > /dev/null || die "the recording didn't start"
    while [ ! -f "$dir/manifest.json" ]; do
      sleep 2
      [ "$(ueval 'return ShowMe.Instance && ShowMe.Instance.IsRecording ? "yes" : "no";')" = yes ] || [ -f "$dir/manifest.json" ] || die "the recording stopped early: see bro.sh log"
    done
    ueval 'return ShowMe.Instance.GetReport();' | sed 's/\\r//g;s/\\n/\n/g'
    "$BRO" stop
    echo "$dir" ;;
  page) node "$SKILL/page/pack.js" "$OUT" ;;
  preview) node "$SKILL/page/pack.js" "$OUT" preview ;;
  swap)
    ref="$(git rev-parse --verify "${2:?usage: swap <ref>}^{commit}")" || exit 1
    if [ -f "$SWAP/ref" ]; then restore_package; fi
    [ -z "$(git status --porcelain -- "${CODE[@]}")" ] || die "${CODE[*]} have uncommitted changes"
    for dir in "${USER_DATA[@]}"; do
      [ -d "$dir" ] && mkdir -p "$SWAP/$dir" && cp -a "$dir/." "$SWAP/$dir/"
    done
    mkdir -p "$SWAP"; echo "$ref" > "$SWAP/ref"
    git restore --source="$ref" --worktree -- "${CODE[@]}" || die "git restore"
    # Compile first: the updater of either version may edit the mixer that is there while it compiles.
    compile
    cp "$PACKAGE/Resources~/BroAudioMixer.mixer" "$PACKAGE/Resources/BroAudioMixer.mixer"
    # The version stamp keeps the updater away from the new mixer.
    ueval 'UnityEditor.AssetDatabase.ImportAsset("Assets/BroAudio/Resources/BroAudioMixer.mixer", UnityEditor.ImportAssetOptions.ForceUpdate); Ami.BroAudio.Editor.BroVersion.UpdateVersion(); return "ok";' > /dev/null || die "the mixer of $2 wasn't imported"
    echo "BroAudio is now $2. Run build again before you record." ;;
  restore)
    [ -f "$SWAP/ref" ] || die "nothing is swapped"
    restore_package
    compile
    changed="$(git status --short --untracked-files=no)"
    echo "restored${changed:+, but these tracked files differ from HEAD. Check whether Unity changed them during the swap:
$changed}" ;;
  remove)
    [ -f "$SWAP/ref" ] && die "restore first"
    rm -rf "$DEMO" "$DEMO.meta"
    echo "removed; recordings and page are still in $OUT" ;;
  *) sed -n 2,13p "$0"; exit 2 ;;
esac
