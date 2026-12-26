using System.Collections.Generic;
using Ami.Extension;
using UnityEngine.Audio;
using static UnityEngine.Debug;
using static Ami.BroAudio.Tools.BroName;

namespace Ami.BroAudio.Runtime
{
    /// <summary>
    /// Lends out mixer tracks, and owns their levels while they're idle.
    /// <para>
    /// A mixer level takes one DSP buffer to move: sends on every Unity version, group volumes from Unity 6.6. A track
    /// moved as its sound starts would swallow the sound's attack, or leak it ahead of a fade-in. So idle tracks rest
    /// in every state a sound can start from, in equal numbers, and each sound takes one that is already there.
    /// </para>
    /// </summary>
    public class AudioTrackObjectPool
    {
        private readonly AudioMixer _mixer;
        private readonly bool _isDominator;
        private readonly Queue<AudioMixerGroup>[] _idleTracks;

        public AudioTrackObjectPool(AudioMixer mixer, AudioMixerGroup[] tracks, bool isDominator = false)
        {
            _mixer = mixer;
            _isDominator = isDominator;
            // Dominator tracks have no effect send.
            _idleTracks = new Queue<AudioMixerGroup>[isDominator ? (int)IdleTrackState.EffectRouted : (int)IdleTrackState.EffectRouted + 1];
            for (int i = 0; i < _idleTracks.Length; i++)
            {
                _idleTracks[i] = new Queue<AudioMixerGroup>();
            }
            // The shipped mixer authors its tracks in this order, for the sounds that start before the mixer accepts SetFloat.
            for (int i = 0; i < tracks.Length; i++)
            {
                _idleTracks[i % _idleTracks.Length].Enqueue(tracks[i]);
            }
        }

        /// <summary>
        /// Takes the track that has rested the longest in <paramref name="state"/>.
        /// </summary>
        /// <returns>Null if every track is in use.</returns>
        public AudioMixerGroup Extract(IdleTrackState state)
        {
            Queue<AudioMixerGroup> tracks = _idleTracks[(int)state];
            if (tracks.Count == 0 && !TryMoveOneTo(state))
            {
                LogExhausted();
                return null;
            }

            AudioMixerGroup track = tracks.Dequeue();
            if (GetFullestState().Count > tracks.Count + 1)
            {
                TryMoveOneTo(state);
            }
            return track;
        }

        public void Recycle(AudioMixerGroup track)
        {
            int scarcest = 0;
            for (int i = 1; i < _idleTracks.Length; i++)
            {
                if (_idleTracks[i].Count < _idleTracks[scarcest].Count)
                {
                    scarcest = i;
                }
            }
            Rest(track, (IdleTrackState)scarcest);
        }

        /// <summary>
        /// Sets the level of every idle track, whatever the mixer asset authors.
        /// </summary>
        public void RestIdleTracks()
        {
            for (int i = 0; i < _idleTracks.Length; i++)
            {
                foreach (AudioMixerGroup track in _idleTracks[i])
                {
                    SetLevel(track, (IdleTrackState)i);
                }
            }
        }

        private bool TryMoveOneTo(IdleTrackState state)
        {
            Queue<AudioMixerGroup> fullest = GetFullestState();
            if (fullest.Count == 0)
            {
                return false;
            }
            Rest(fullest.Dequeue(), state);
            return true;
        }

        private Queue<AudioMixerGroup> GetFullestState()
        {
            Queue<AudioMixerGroup> fullest = _idleTracks[0];
            for (int i = 1; i < _idleTracks.Length; i++)
            {
                if (_idleTracks[i].Count > fullest.Count)
                {
                    fullest = _idleTracks[i];
                }
            }
            return fullest;
        }

        private void Rest(AudioMixerGroup track, IdleTrackState state)
        {
            SetLevel(track, state);
            _idleTracks[(int)state].Enqueue(track);
        }

        private void SetLevel(AudioMixerGroup track, IdleTrackState state)
        {
            string trackName = track.name;
            _mixer.SafeSetFloat(trackName, state == IdleTrackState.Dry ? AudioConstant.FullDecibelVolume : AudioConstant.MinDecibelVolume);
            if (!_isDominator)
            {
                _mixer.SafeSetFloat(trackName + EffectParaNameSuffix, state == IdleTrackState.EffectRouted ? AudioConstant.FullDecibelVolume : AudioConstant.MinDecibelVolume);
            }
        }

        private void LogExhausted()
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
        }
    }
}