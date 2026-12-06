#if !UNITY_WEBGL
using UnityEngine.Audio;
using Ami.Extension;

namespace Ami.BroAudio.Runtime
{
    public partial class AudioPlayer
    {
        /// <summary>
        /// How long an <see cref="AudioSource"/> must stay continuously virtual (inaudible)
        /// before its track is released back to the pool, to avoid thrashing on sources that
        /// flicker around the virtualization threshold.
        /// </summary>
        private const float VirtualReleaseGracePeriod = 0.5f;

        private float _virtualElapsed = 0f;
        private bool _trackReleasedByVirtual = false;

        /// <summary>
        /// Frees a Generic track back to the pool while the source is virtualized by Unity,
        /// and re-acquires one (re-applying volume/effect routing) when it becomes audible again.
        /// This increases the effective capacity of the limited track pool.
        /// </summary>
        private void MonitorVirtualTrack()
        {
            if (!HasStartedPlaying || IsStopping || TrackType != AudioTrackType.Generic || !IsPlaying)
            {
                return;
            }

            if (AudioSource.isVirtual)
            {
                if (TryGetMixerAndTrack(out _, out _))
                {
                    _virtualElapsed += Utility.GetDeltaTime();
                    if (_virtualElapsed >= VirtualReleaseGracePeriod)
                    {
                        ReleaseVirtualTrack();
                    }
                }
            }
            else
            {
                _virtualElapsed = 0f;
                if (_trackReleasedByVirtual)
                {
                    ReacquireVirtualTrack();
                }
            }
        }

        private void ReleaseVirtualTrack()
        {
            if (!TryGetMixerAndTrack(out var mixer, out var track))
            {
                return;
            }

            ResetTrackBeforeReturn(mixer);
            Mixer?.ReturnTrack(AudioTrackType.Generic, track, RestsEffectRouted);
            AudioSource.volume = UnroutedSourceLevel;
            AudioTrack = null;
            _trackReleasedByVirtual = true;
            _virtualElapsed = 0f;
        }

        private void ReacquireVirtualTrack()
        {
            var track = Mixer.GetTrack(AudioTrackType.Generic, IsUsingTrackEffect, out bool isTrackEffectRouted);
            if (track == null)
            {
                // Pool still exhausted; stay released and retry next frame. The source remains
                // audible but unrouted, same as the existing pool-exhaustion behavior.
                return;
            }

            AudioTrack = track;
            _trackReleasedByVirtual = false;

            if (_proxyVolume.HasValue)
            {
                AudioSource.volume = _proxyVolume.Value;
            }
            else
            {
                // The source already carries the level, and a track at rest adds nothing: keep it as the anchor.
                SetSourceAnchor(ToAnchor(AudioSource.volume));
            }
            MatchTrackRouting(track.audioMixer, isTrackEffectRouted);

            // _mixerDecibelVolume is UnSet, so UpdateVolume recomputes from the faders and writes
            // to VolumeParaName, which routes to the send param automatically when effects are active.
            UpdateVolume();
        }
    }
}
#endif
