using System.Collections.Generic;
using Ami.Extension;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Debug;

namespace Ami.BroAudio.Runtime
{
    /// <summary>
    /// Idle tracks rest at full volume and dry, the level a voice that starts at once needs (see
    /// <c>AudioPlayer._sourceAnchor</c>). A returned track has just been reset to rest, and that write ramps like any
    /// other, so the track that has rested longest is lent first.
    /// </summary>
    public class AudioTrackObjectPool : ObjectPool<AudioMixerGroup>
    {
        private readonly AudioMixerGroup[] _audioMixerGroups = null;
        private readonly bool _isDominator = false;
        private readonly double _settleTime;
        /// <summary>The DSP time each idle track in <see cref="ObjectPool{T}.Pool"/> settles at rest, in return order.</summary>
        private readonly List<double> _restDspTimes = new List<double>();
        private int _usedTrackCount = 0;

        public AudioTrackObjectPool(AudioMixerGroup[] audioMixerGroups, double settleTime, bool isDominator = false) : base(null, audioMixerGroups.Length)
        {
            _audioMixerGroups = audioMixerGroups;
            _settleTime = settleTime;
            _isDominator = isDominator;
        }

        /// <param name="restDspTime">When the track settles at rest; a voice on it isn't heard before then.</param>
        public AudioMixerGroup Extract(out double restDspTime)
        {
            restDspTime = 0d;
            bool canCreate = _usedTrackCount < _audioMixerGroups.Length;
            if (Pool.Count == 0 || (canCreate && _restDspTimes[0] > AudioSettings.dspTime))
            {
                // A never-used track rests as the mixer asset authors it.
                return CreateObject();
            }

            AudioMixerGroup track = Pool[0];
            restDspTime = _restDspTimes[0];
            Pool.RemoveAt(0);
            _restDspTimes.RemoveAt(0);
            return track;
        }

        public override AudioMixerGroup Extract() => Extract(out _);

        /// <summary>Takes back a track its borrower has just reset to rest.</summary>
        public override void Recycle(AudioMixerGroup track)
        {
            Pool.Add(track);
            _restDspTimes.Add(AudioSettings.dspTime + _settleTime);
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