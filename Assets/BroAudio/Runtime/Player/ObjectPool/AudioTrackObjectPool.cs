using System.Collections.Generic;
using Ami.Extension;
using UnityEngine.Audio;
using static UnityEngine.Debug;
using static Ami.BroAudio.Tools.BroName;

namespace Ami.BroAudio.Runtime
{
    public class AudioTrackObjectPool : ObjectPool<AudioMixerGroup>
    {
        private AudioMixerGroup[] _audioMixerGroups = null;
        private int _usedTrackCount = 0;
        private readonly bool _isDominator = false;

        /// <summary>
        /// Idle tracks keep the routing their last player reset them to, so a borrower can take one already routed
        /// its way. Sends are bound by the onset constraint on <c>AudioPlayer._sourceAnchor</c> on every Unity version.
        /// </summary>
        private readonly HashSet<AudioMixerGroup> _effectRoutedTracks = new HashSet<AudioMixerGroup>();

        public AudioTrackObjectPool(AudioMixerGroup[] audioMixerGroups, bool isDominator = false) : base(null, audioMixerGroups.Length)
        {
            _audioMixerGroups = audioMixerGroups;
            _isDominator = isDominator;
        }

        public AudioMixerGroup Extract(bool preferEffectRouted, out bool isEffectRouted)
        {
            AudioMixerGroup track = null;
            for (int i = Pool.Count - 1; i >= 0; i--)
            {
                if (_effectRoutedTracks.Contains(Pool[i]) == preferEffectRouted)
                {
                    track = Pool[i];
                    Pool.RemoveAt(i);
                    break;
                }
            }

            if (!track)
            {
                // Never-used tracks rest dry.
                track = !preferEffectRouted && _usedTrackCount < _audioMixerGroups.Length ? CreateObject() : Extract();
            }
            isEffectRouted = track && _effectRoutedTracks.Remove(track);
            return track;
        }

        public void Recycle(AudioMixerGroup track, bool isEffectRouted)
        {
            if (isEffectRouted)
            {
                _effectRoutedTracks.Add(track);
            }
            Recycle(track);
        }

        /// <summary>
        /// Resets every track that isn't borrowed to rest dry: the track at 0 dB and, if it has one, its send muted.
        /// </summary>
        public void RestIdleTracks(AudioMixer mixer, bool hasSend)
        {
            for (int i = 0; i < _audioMixerGroups.Length; i++)
            {
                AudioMixerGroup track = _audioMixerGroups[i];
                if (i < _usedTrackCount && !Pool.Contains(track))
                {
                    continue;
                }
                mixer.SafeSetFloat(track.name, AudioConstant.FullDecibelVolume);
                if (hasSend)
                {
                    mixer.SafeSetFloat(track.name + EffectParaNameSuffix, AudioConstant.MinDecibelVolume);
                }
                _effectRoutedTracks.Remove(track);
            }
        }

        protected override AudioMixerGroup CreateObject()
        {
            if (_usedTrackCount >= _audioMixerGroups.Length)
            {
                if(_isDominator)
                {
                    LogWarning(Utility.LogTitle + "You have used up all the [Dominator] tracks. If you need more tracks, please click the [Add Dominator Track] button in Tool/BroAudio/Preference.");
                }
                else
                {
                    LogWarning(Utility.LogTitle + "You have reached the limit of BroAudio tracks count, which is way beyond the MaxRealVoices count. " +
                    "That means the sound will be inaudible, and also uncontrollable. For more information, please check the documentation");
                }
                return null;
            }

            AudioMixerGroup audioMixerGroup = _audioMixerGroups[_usedTrackCount];
            _usedTrackCount++;
            return audioMixerGroup;
        }

        protected override void DestroyObject(AudioMixerGroup track)
        {
            // max pool size equals to track count. there is no track will be destroy.
        }
    }
}