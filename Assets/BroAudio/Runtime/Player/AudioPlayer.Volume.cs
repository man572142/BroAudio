using System;
using System.Collections;
using Ami.Extension;
using UnityEngine;
using UnityEngine.Audio;

namespace Ami.BroAudio.Runtime
{
    [RequireComponent(typeof(AudioSource))]
    public partial class AudioPlayer : MonoBehaviour, IAudioPlayer, IPlayable, IRecyclable<AudioPlayer>, IAudioBus
    {
        public const float DefaultClipVolume = 0f;
        public const float DefaultTrackVolume = AudioConstant.FullVolume;
        public const float UnSetMixerDecibelVolume = float.MinValue;

        /// <summary>
        /// The playback volume of an audio track, it will be set by SetVolume() function.
        /// </summary>
        private Fader _trackVolume = null;

        /// <summary>
        /// The playback volume of an audio clip, it's determined by the clip's property settings, such as Fade In/Out.
        /// </summary>
        private Fader _clipVolume = null;

        /// <summary>
        /// The playback volume of the audio type this player belongs to, this is used when being set by SetVolume(BroAudioType)
        /// </summary>
        private Fader _audioTypeVolume = null;

        private float _mixerDecibelVolume = UnSetMixerDecibelVolume;
        private bool _isWaitingForMixerInitialization = false;

        private float CurrentVolume => _clipVolume.Current * _trackVolume.Current * _audioTypeVolume.Current;

        /// <summary>
        /// Try get the final decibel volume that is set in the mixer.
        /// </summary>
        private bool TryGetMixerDecibelVolume(out float vol)
        {
            if (Mathf.Approximately(_mixerDecibelVolume, UnSetMixerDecibelVolume) && TryGetMixerAndTrack(out var mixer, out _)
                && mixer.SafeGetFloat(VolumeParaName, out float currentVol))
            {
                _mixerDecibelVolume = currentVol;
            }
            vol = _mixerDecibelVolume;
            return vol > UnSetMixerDecibelVolume;
        }

        /// <summary>
        /// Set the final decibel volume that is set in the mixer.
        /// </summary>
        private bool TrySetMixerDecibelVolume(float vol)
        {
            if (!TryGetMixerAndTrack(out var mixer, out _))
            {
                return false;
            }

            _mixerDecibelVolume = vol.ClampDecibel(true);

            if (Mixer.WaitForAudioMixerInitialization != null)
            {
                if (!_isWaitingForMixerInitialization)
                {
                    _isWaitingForMixerInitialization = true;
                    StartCoroutine(DelaySetMixerVolume());
                }
                return true;
            }

            return mixer.SafeSetFloat(VolumeParaName, _mixerDecibelVolume);
        }

        private IEnumerator DelaySetMixerVolume()
        {
            yield return Mixer.WaitForAudioMixerInitialization;
            if (TryGetMixerAndTrack(out var mixer, out _))
            {
                mixer.SafeSetFloat(VolumeParaName, _mixerDecibelVolume);
            }
            _isWaitingForMixerInitialization = false;
        }

        private void InitVolumeModule()
        {
            _trackVolume = new Fader(DefaultTrackVolume, this);
            _clipVolume = new Fader(DefaultClipVolume, this);
            _audioTypeVolume = new Fader(DefaultTrackVolume, this);
        }

        public void UpdateVolume(bool forceUpdate = false)
        {
            if (!HasStartedPlaying && !forceUpdate)
            {
                return;
            }
#if UNITY_WEBGL
            UpdateWebGLVolume();
#else
            float vol = CurrentVolume;
            if (!TryGetMixerAndTrack(out _, out _))
            {
                AudioSource.volume = vol.ClampNormalize();
                return;
            }
            // The source holds the level it started at (see TryBorrowTrack) and the track moves from there. The source
            // only rises when the track, at its loudest, can't reach the volume by itself.
            AudioSource.volume = Mathf.Max(AudioSource.volume, vol / AudioConstant.MaxVolume);
            TrySetMixerDecibelVolume((vol / AudioSource.volume).ToDecibel());
#endif
        }

        IAudioPlayer IVolumeSettable.SetVolume(float vol, float fadeTime)
        {
            SetVolumeInternal(_trackVolume, vol, fadeTime);
            return this;
        }

        float IAudioPlayer.GetVolume()
        {
            return CurrentVolume;
        }

        public void SetAudioTypeVolume(float vol, float fadeTime)
        {
            SetVolumeInternal(_audioTypeVolume, vol, fadeTime);
        }

        private void SetVolumeInternal(Fader module, float vol, float fadeTime)
        {
            module.SetTarget(vol);
            if (fadeTime > 0f)
            {
                Ease ease = module.Current < vol ? SoundManager.FadeInEase : SoundManager.FadeOutEase;
                module.Fade(fadeTime, ease);
            }
            else
            {
                module.Complete(vol);
            }
        }

#if !UNITY_WEBGL
        /// <summary>
        /// Borrows a track that already rests where this player's sound starts, and puts the starting volume on the
        /// source. A sound that starts silent keeps its source at full volume and leaves the whole fade to the track.
        /// </summary>
        private bool TryBorrowTrack()
        {
            float vol = CurrentVolume;
            bool startsSilent = vol <= AudioConstant.MinVolume;
            IdleTrackState startState = startsSilent ? IdleTrackState.Silent :
                IsUsingTrackEffect ? IdleTrackState.EffectRouted : IdleTrackState.Dry;

            AudioMixerGroup track = Mixer.GetTrack(TrackType, startState);
            if (!track)
            {
                return false;
            }
            AudioTrack = track;
            AudioSource.volume = startsSilent ? AudioConstant.FullVolume : vol.ClampNormalize();
            return true;
        }
#endif

        private void ReturnTrack()
        {
            if (!TryGetMixerAndTrack(out _, out var track))
            {
                return;
            }
            Mixer?.ReturnTrack(TrackType, track);
            AudioTrack = null;
            _mixerDecibelVolume = UnSetMixerDecibelVolume; // this player no longer owns the value on that track
        }

        private void ResetVolume()
        {
            _clipVolume.Complete(DefaultClipVolume, false);
            _trackVolume.Complete(DefaultTrackVolume, false);
            _audioTypeVolume.Complete(DefaultTrackVolume, false);
            UpdateVolume();
        }

#if UNITY_WEBGL
        public void UpdateWebGLVolume()
        {
            float masterVolume = SoundManager.Instance.WebGLMasterVolume;
            AudioSource.volume = AudioExtension.ClampNormalize(CurrentVolume * masterVolume);
        }
#endif
    }
}