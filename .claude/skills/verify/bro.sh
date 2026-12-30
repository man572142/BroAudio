#!/usr/bin/env bash
# Drives the one Unity Editor attached to this project through the `unity` CLI (com.unity.pipeline).
# Usage: bro.sh <launch|doctor|play|stop|eval|voices|mixer|log|cleanup> [args]
# Evidence: every eval/voices/mixer/log call appends to $VERIFY_OUT (default Logs/verify/latest).
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
export WIN_ROOT="$(cygpath -w "$ROOT" 2>/dev/null || echo "$ROOT")"
STATE="$ROOT/Logs/verify"
OUT="${VERIFY_OUT:-$STATE/latest}"
mkdir -p "$STATE"
cd "$ROOT"

ucmd() { unity cmd "$@" --result-only; }

editor_row() { unity status --format tsv 2>/dev/null | awk -F'\t' 'tolower($3)==tolower(ENVIRON["WIN_ROOT"])'; }

wait_for() { # wait_for <seconds> <grep-pattern> <command...>
  local n=$1 pat=$2; shift 2
  for _ in $(seq 1 "$n"); do "$@" 2>/dev/null | grep -q "$pat" && return 0; sleep 1; done
  echo "timeout waiting for $pat from: $*" >&2; return 1
}

record() { # record <label> <command...>: run, print, and append to the evidence log
  local label=$1 res; shift; res="$("$@" 2>&1)"; mkdir -p "$OUT"
  printf '### %s  (%s)\n%s\n\n' "$label" "$(date -u +%FT%TZ)" "$res" >> "$OUT/transcript.md"
  printf '%s\n' "$res"
}

case "${1:-}" in
  launch)
    if [ -n "$(editor_row)" ]; then
      echo "attached: an Editor already holds this project (not started by verify; cleanup will leave it open)"
    else
      unity open "$ROOT" >/dev/null
      wait_for 600 ready editor_row || exit 1
      editor_row | awk -F'\t' '{print $5}' > "$STATE/.launched-pid"
      echo "launched Editor pid $(cat "$STATE/.launched-pid")"
    fi
    wait_for 600 '"status": *"ready"' ucmd editor status || exit 1
    ucmd editor set_auto_tick --enabled true >/dev/null
    echo ready ;;
  doctor)
    row="$(editor_row)"; [ -n "$row" ] || { echo "FAIL: no Editor attached to $ROOT (run: bro.sh launch)"; exit 1; }
    echo "editor: $row"
    ucmd editor status
    ucmd console status
    grep -m1 '"version"' Assets/BroAudio/package.json
    ucmd script eval --code 'return "BroAudio asm loaded: " + typeof(Ami.BroAudio.BroAudio).Assembly.GetName().Name + ", SoundManager live: " + Ami.BroAudio.Runtime.SoundManager.HasInstance;' ;;
  play)
    ucmd editor.playmode start >/dev/null
    wait_for 60 '"playMode": *"playing"' ucmd editor status && echo playing ;;
  stop)
    ucmd editor.playmode stop >/dev/null
    wait_for 60 '"playMode": *"stopped"' ucmd editor status && echo stopped ;;
  eval)   # eval '<C# body ending in return ...>'   or   eval -f file.cs
    if [ "${2:-}" = "-f" ]; then record "eval -f $3" ucmd script eval --file "$3"
    else record "eval: $2" ucmd script eval --code "$2"; fi ;;
  voices) # every playing AudioSource: the audible end state
    record voices ucmd script eval --code 'string s=""; foreach(var a in UnityEngine.Object.FindObjectsByType<UnityEngine.AudioSource>(UnityEngine.FindObjectsSortMode.None)) if(a.isPlaying) s+=a.gameObject.name+" clip="+(a.clip?a.clip.name:"-")+" vol="+a.volume+" pitch="+a.pitch+" t="+a.time.ToString("F2")+" group="+(a.outputAudioMixerGroup?a.outputAudioMixerGroup.name:"-")+"\n"; return s==""?"(no playing voices)":s;' ;;
  mixer)  # mixer <exposedParam>...: read BroAudioMixer exposed parameters (dB / Hz)
    shift; names="$(printf '"%s",' "$@")"
    record "mixer $*" ucmd script eval --code 'if(!Ami.BroAudio.Runtime.SoundManager.HasInstance) return "no SoundManager (enter Play Mode)"; var m=Ami.BroAudio.Runtime.SoundManager.Instance.AudioMixer; string s=""; foreach(var n in new[]{'"${names%,}"'}){ s+=n+"="+(m.GetFloat(n,out float v)?v.ToString("F2"):"<not exposed>")+"\n";} return s;' ;;
  log)    # log [tail]: BroAudio console lines plus errors
    record console bash -c "unity cmd console get --tail ${2:-50} --result-only | grep -E '\"(level|message)\"'" ;;
  cleanup)
    ucmd editor status 2>/dev/null | grep -q '"playMode": *"stopped"' || ucmd editor.playmode stop >/dev/null
    if [ -f "$STATE/.launched-pid" ]; then
      pid="$(cat "$STATE/.launched-pid")"
      # Exits without saving. `unity cmd editor quit` refuses while a scene has unsaved changes.
      if editor_row | awk -F'\t' -v p="$pid" '$5==p' | grep -q .; then unity close "$WIN_ROOT" --timeout 90; fi
      rm -f "$STATE/.launched-pid"
    else
      echo "Editor not started by verify; left running"
    fi
    echo "evidence kept in $STATE" ;;
  *) sed -n 2,4p "$0"; exit 2 ;;
esac
