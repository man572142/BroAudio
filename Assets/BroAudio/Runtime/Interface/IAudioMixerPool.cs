using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

namespace Ami.BroAudio.Runtime
{
    public interface IAudioMixerPool
    {
        /// <param name="preferEffectRouted">Prefer an idle track that rests effect-routed (dry muted, send open).</param>
        /// <param name="isEffectRouted">Whether the returned track rests effect-routed.</param>
        internal AudioMixerGroup GetTrack(AudioTrackType trackType, bool preferEffectRouted, out bool isEffectRouted);
        /// <param name="isEffectRouted">Whether the track was reset to rest effect-routed.</param>
        internal void ReturnTrack(AudioTrackType trackType, AudioMixerGroup track, bool isEffectRouted);
        internal void ReturnPlayer(AudioPlayer player);
        
        /// <summary>
        /// This workaround resolves an old Unity issue where AudioMixer.SetFloat() doesn't work in the first Awake() and OnEnable() of the game. See https://discussions.unity.com/t/audiomixer-setfloat-doesnt-work-on-awake/579429/57 
        /// </summary>
        internal WaitForEndOfFrame WaitForAudioMixerInitialization { get; }
    } 
}