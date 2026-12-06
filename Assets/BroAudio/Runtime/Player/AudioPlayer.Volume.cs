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

#if !UNITY_WEBGL
        /// <summary>
        /// Largest gain, in dB, that one re-anchor step moves from the track onto the source.
        /// </summary>
        private const float ReanchorStepDecibel = 2f;

        /// <summary>
        /// While routed, the player's level is <see cref="AudioSource"/>.volume (the anchor) times its track's level.
        /// The anchor follows the level until the voice starts and then holds, so every later change moves on the
        /// track. Don't change the track in the frame its voice starts: from Unity 6.6 the mixer ramps a group's
        /// volume over one DSP buffer, and an attack played through that ramp is swallowed.
        /// </summary>
        private float _sourceAnchor = AudioConstant.FullVolume;

        /// <summary>
        /// A volume written through <see cref="IAudioPlayer.AudioSource"/>: it owns <see cref="AudioSource"/>.volume
        /// and multiplies the player's level, which then lies wholly on the track, so no anchor is kept. A write in the
        /// frame the voice starts moves the track then, at the cost <see cref="_sourceAnchor"/> describes.
        /// </summary>
        private float? _proxyVolume = null;
        private int _onsetFrame = -1;
        private double _trackSettledDspTime = 0d;
        private Coroutine _anchorCoroutine = null;

        /// <summary>
        /// The voice hasn't been heard yet, so its starting level still belongs on the source. Includes the frame
        /// playback starts in, which the audio thread consumes together with Play().
        /// </summary>
        private bool IsBeforeOnset => !HasStartedPlaying || Time.frameCount == _onsetFrame;

        /// <summary>
        /// Time for a mixer write to finish ramping: the ramp lasts one DSP buffer, and dspTime moves in whole buffers.
        /// </summary>
        private static double MixerRampSettleTime
        {
            get
            {
                AudioSettings.GetDSPBufferSize(out int bufferLength, out _);
                return 2d * bufferLength / AudioSettings.outputSampleRate;
            }
        }
#endif

        private float CurrentLevel => _clipVolume.Current * _trackVolume.Current * _audioTypeVolume.Current;
        private float TargetLevel => _clipVolume.Target * _trackVolume.Target * _audioTypeVolume.Target;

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
            float level = CurrentLevel;
            if (!TryGetMixerAndTrack(out _, out _))
            {
                // Unrouted (track pool exhausted, or the track was released while virtual): the source carries it all.
                AudioSource.volume = UnroutedSourceLevel;
                return;
            }

            if (_proxyVolume.HasValue)
            {
                TrySetMixerDecibelVolume(level.ToDecibel());
                return;
            }

            if (IsBeforeOnset)
            {
                SetSourceAnchor(ToAnchor(level));
                if (_sourceAnchor > 0f)
                {
                    TrySetMixerDecibelVolume((level / _sourceAnchor).ToDecibel());
                }
                // A silent start leaves the track at rest: nothing is heard through it yet.
                return;
            }

            if (_sourceAnchor <= 0f)
            {
                MuteTrackUnderSilentAnchor();
                if (ToAnchor(Mathf.Max(level, TargetLevel)) > 0f)
                {
                    StartAnchorRoutine();
                }
                return;
            }

            TrySetMixerDecibelVolume((level / _sourceAnchor).ToDecibel());
            if (level > _sourceAnchor * AudioConstant.MaxVolume)
            {
                StartAnchorRoutine();
            }
#endif
        }

        private void OnProxyVolumeModified()
        {
#if !UNITY_WEBGL
            _proxyVolume = AudioSource.volume;
            StopAnchorRoutine();
            UpdateVolume(true);
#endif
        }

#if !UNITY_WEBGL
        /// <summary>The source level of a player with no track, which plays straight to the listener.</summary>
        private float UnroutedSourceLevel => (CurrentLevel * (_proxyVolume ?? AudioConstant.FullVolume)).ClampNormalize();

        /// <summary>
        /// The source level that carries <paramref name="level"/>: clamped to full volume, and 0 below the mixer's
        /// floor, where the track couldn't bring it up to the level anyway.
        /// </summary>
        private static float ToAnchor(float level)
        {
            return level < AudioConstant.MinVolume ? 0f : Mathf.Min(level, AudioConstant.FullVolume);
        }

        private void SetSourceAnchor(float anchor)
        {
            _sourceAnchor = anchor;
            AudioSource.volume = anchor;
        }

        /// <summary>
        /// A source at 0 can't carry any level, so the anchor must be raised; the track is muted first, and the anchor
        /// rises only once that mute has finished ramping, or the raise would be heard at full level.
        /// </summary>
        private void MuteTrackUnderSilentAnchor()
        {
            if (!Mathf.Approximately(_mixerDecibelVolume, AudioConstant.MinDecibelVolume))
            {
                TrySetMixerDecibelVolume(AudioConstant.MinDecibelVolume);
                _trackSettledDspTime = AudioSettings.dspTime + MixerRampSettleTime;
            }
        }

        private void StartAnchorRoutine()
        {
            if (_anchorCoroutine == null)
            {
                _anchorCoroutine = StartCoroutine(RaiseAnchor());
            }
        }

        /// <summary>
        /// Moves gain from the track onto the source when the track alone can't carry the level: from a silent
        /// anchor, or past the track's +20 dB ceiling. Each step waits for the previous track write to settle, and an
        /// upward step on a track pinned at its ceiling only raises the output, by at most <see cref="ReanchorStepDecibel"/>.
        /// </summary>
        private IEnumerator RaiseAnchor()
        {
            float stepRatio = ReanchorStepDecibel.ToNormalizeVolume();
            do
            {
                yield return null;
                while (AudioSettings.dspTime < _trackSettledDspTime)
                {
                    yield return null;
                }
            }
            while (TryStepAnchorUp(stepRatio));
            _anchorCoroutine = null;
        }

        private bool TryStepAnchorUp(float stepRatio)
        {
            if (!TryGetMixerAndTrack(out _, out _) || IsBeforeOnset || _proxyVolume.HasValue)
            {
                return false;
            }

            float level = CurrentLevel;
            float wanted = ToAnchor(Mathf.Max(level, TargetLevel));
            float anchor;
            if (_sourceAnchor <= 0f)
            {
                anchor = wanted;
            }
            else if (level > _sourceAnchor * AudioConstant.MaxVolume)
            {
                anchor = Mathf.Min(wanted, _sourceAnchor * stepRatio);
            }
            else
            {
                return false;
            }

            if (anchor <= _sourceAnchor)
            {
                return false;
            }
            SetSourceAnchor(anchor);
            TrySetMixerDecibelVolume((level / anchor).ToDecibel());
            _trackSettledDspTime = AudioSettings.dspTime + MixerRampSettleTime;
            return true;
        }

        private void StopAnchorRoutine()
        {
            this.SafeStopCoroutine(_anchorCoroutine);
            _anchorCoroutine = null;
        }

        private void ResetSourceAnchor()
        {
            StopAnchorRoutine();
            _sourceAnchor = AudioConstant.FullVolume;
            _proxyVolume = null;
            _onsetFrame = -1;
            _trackSettledDspTime = 0d;
        }
#endif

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
        /// Tracks are pooled and shared across audio types, and a borrower relies on finding its track at rest:
        /// dry at 0 dB with the send muted, or (effect-routed) dry muted with the send at 0 dB.
        /// </summary>
        private void ResetTrackBeforeReturn(AudioMixer mixer)
        {
            if (RestsEffectRouted)
            {
                mixer.SafeSetFloat(GetCurrentTrackName(), AudioConstant.MinDecibelVolume);
                mixer.SafeSetFloat(GetSendParaName(), AudioConstant.FullDecibelVolume);
            }
            else
            {
                mixer.SafeSetFloat(GetCurrentTrackName(), AudioConstant.FullDecibelVolume);
            }
            _mixerDecibelVolume = UnSetMixerDecibelVolume; // this player no longer owns the value on that track
        }

        /// <summary>Only Generic tracks have an effect send to rest on.</summary>
        private bool RestsEffectRouted => IsUsingTrackEffect && TrackType == AudioTrackType.Generic;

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
            AudioSource.volume = AudioExtension.ClampNormalize(_clipVolume.Current * _trackVolume.Current * _audioTypeVolume.Current * masterVolume);
        }
#endif
    }
}