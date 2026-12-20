using System.Collections.Generic;
using Ami.Extension;
using UnityEngine.Audio;
using static UnityEngine.Debug;
using static Ami.BroAudio.Tools.BroName;

namespace Ami.BroAudio.Runtime
{
    public class AudioTrackObjectPool : ObjectPool<AudioMixerGroup>
    {
        /// <summary>How many effect-routed plays can start at once, on top of reused tracks, before one has to open its send.</summary>
        private const int SpareEffectRoutedTracks = 4;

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
        /// Opens the sends of a few idle tracks ahead of the effect-routed plays that will need them. The spares never
        /// outnumber the idle tracks left dry, so a nearly exhausted pool still has dry tracks for dry players.
        /// </summary>
        public void TopUpEffectRoutedSpares(AudioMixer mixer)
        {
            while (_effectRoutedTracks.Count < SpareEffectRoutedTracks && IdleDryTrackCount > _effectRoutedTracks.Count + 1)
            {
                AudioMixerGroup track = TakeIdleDryTrack();
                mixer.ChangeChannel(track.name, track.name + EffectParaNameSuffix, AudioConstant.FullDecibelVolume);
                _effectRoutedTracks.Add(track);
                // Borrowers search from the end, so a send that has just started opening is taken last.
                Pool.Insert(0, track);
            }
        }

        /// <summary>Counts never-used tracks too: they rest dry.</summary>
        private int IdleDryTrackCount => _audioMixerGroups.Length - _usedTrackCount + Pool.Count - _effectRoutedTracks.Count;

        private AudioMixerGroup TakeIdleDryTrack()
        {
            if (_usedTrackCount < _audioMixerGroups.Length)
            {
                return CreateObject();
            }

            int index = Pool.FindIndex(x => !_effectRoutedTracks.Contains(x));
            AudioMixerGroup track = Pool[index];
            Pool.RemoveAt(index);
            return track;
        }

        /// <summary>
        /// Resets every track that isn't borrowed to rest dry: the track at 0 dB and its send (Generic tracks only) muted.
        /// </summary>
        public void RestIdleTracks(AudioMixer mixer)
        {
            for (int i = 0; i < _audioMixerGroups.Length; i++)
            {
                AudioMixerGroup track = _audioMixerGroups[i];
                if (i < _usedTrackCount && !Pool.Contains(track))
                {
                    continue;
                }
                mixer.SafeSetFloat(track.name, AudioConstant.FullDecibelVolume);
                if (!_isDominator)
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