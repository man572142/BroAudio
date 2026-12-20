using System;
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

#if !UNITY_WEBGL
        /// <summary>
        /// While routed, the player's level is the anchor (<see cref="AudioSource"/>.volume) times its track's level. A
        /// mixer write ramps over one DSP buffer (group volumes from Unity 6.6, sends always), so a voice heard through that
        /// ramp loses its attack, while the source applies exactly when the voice starts. Until the voice starts, the
        /// anchor takes its level and the track stays at rest; only what the source can't carry moves the track:
        /// silence (a fade-in then runs on the track), a boost past full volume, an effect send. A voice is never heard
        /// before its track has settled (<see cref="_trackSettledDspTime"/>). Once it starts, the anchor holds and every
        /// change moves on the track, which glides between frames where the source would step.
        /// </summary>
        private float _sourceAnchor = AudioConstant.FullVolume;
#endif

        /// <summary>When the track reaches the last level written to it.</summary>
        private double _trackSettledDspTime = 0d;

        private float CurrentLevel => _clipVolume.Current * _trackVolume.Current * _audioTypeVolume.Current;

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

            vol = vol.ClampDecibel(true);
            if (!TryGetMixerDecibelVolume(out float current) || !Mathf.Approximately(current, vol))
            {
                MarkTrackMoved();
            }
            _mixerDecibelVolume = vol;
            return mixer.SafeSetFloat(VolumeParaName, _mixerDecibelVolume);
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
            float level = CurrentLevel;
            if (!TryGetMixerAndTrack(out _, out _))
            {
                AudioSource.volume = level.ClampNormalize();
                return;
            }

            if (!HasStartedPlaying)
            {
                SetSourceAnchor(ToSourceAnchor(level));
            }
            else if (level > _sourceAnchor * AudioConstant.MaxVolume)
            {
                // The track is at its boost ceiling, so the source carries the rest.
                SetSourceAnchor(level / AudioConstant.MaxVolume);
            }
            TrySetMixerDecibelVolume((level / _sourceAnchor).ToDecibel());
#endif
        }

#if !UNITY_WEBGL
        /// <summary>The anchor a voice starts on: its level, which the source can carry up to full volume, but not silence.</summary>
        private static float ToSourceAnchor(float level)
        {
            return level < AudioConstant.MinVolume ? AudioConstant.FullVolume : Mathf.Min(level, AudioConstant.FullVolume);
        }

        private void SetSourceAnchor(float anchor)
        {
            _sourceAnchor = anchor;
            AudioSource.volume = anchor;
        }
#endif

        private void MarkTrackMoved()
        {
            _trackSettledDspTime = AudioSettings.dspTime + SoundManager.Instance.TrackSettleTime;
        }

        IAudioPlayer IVolumeSettable.SetVolume(float vol, float fadeTime)
        {
            SetVolumeInternal(_trackVolume, vol, fadeTime);
            return this;
        }

        float IAudioPlayer.GetVolume()
        {
            return CurrentLevel;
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

        /// <summary>
        /// Puts a borrowed track back at rest (see <see cref="AudioTrackObjectPool"/>) before it returns to the pool.
        /// </summary>
        private void ResetTrackBeforeReturn(AudioMixer mixer)
        {
            mixer.SafeSetFloat(GetCurrentTrackName(), AudioConstant.FullDecibelVolume);
            if (IsUsingTrackEffect)
            {
                mixer.SafeSetFloat(GetSendParaName(), AudioConstant.MinDecibelVolume);
            }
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
            AudioSource.volume = (CurrentLevel * masterVolume).ClampNormalize();
        }
#endif
    }
}