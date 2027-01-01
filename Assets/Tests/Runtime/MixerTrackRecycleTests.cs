using System.Collections;
using System.Collections.Generic;
using Ami.BroAudio.Data;
using Ami.BroAudio.Runtime;
using Ami.BroAudio.Tools;
using Ami.Extension;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;

namespace Ami.BroAudio.Tests
{
#if !UNITY_WEBGL
    /// <summary>
    /// The contract of <see cref="AudioTrackObjectPool"/>: a sound takes a track that already rests where the sound
    /// starts, whatever was played before it. No tracks on WebGL.
    /// </summary>
    public class MixerTrackRecycleTests : BroAudioTestFixture
    {
        private const float HalfVolume = 0.5f;

        /// <summary>The pool tests move tracks that the manager's own pool also holds.</summary>
        [TearDown]
        public void RestTheManagersIdleTracks()
        {
            if (SoundManager.HasInstance)
            {
                TestAudioLibrary.GetPrivateField<AudioTrackObjectPool>(SoundManager.Instance, TestAudioLibrary.Reflected.SoundManager.AudioTrackPool).RestIdleTracks();
            }
        }

        [UnityTest]
        public IEnumerator Play_TakesATrackThatAlreadyRestsWhereTheSoundStarts([Values] IdleTrackState startState)
        {
            AudioMixer mixer = SoundManager.Instance.AudioMixer;
            AudioEntity entity = NewEntity("StartStateSfx", BroAudioType.SFX, NewClip(3f));
            entity.Clips[0].Volume = HalfVolume;
            if (startState == IdleTrackState.Silent)
            {
                entity.Clips[0].FadeIn = 2f;
            }
            else if (startState == IdleTrackState.EffectRouted)
            {
                BroAudio.SetEffect(Effect.LowPass(800f), BroAudioType.SFX);
                yield return WaitFrames(1);
            }

            Dictionary<string, (float dry, float send)> levelsBefore = new Dictionary<string, (float dry, float send)>();
            foreach (AudioMixerGroup track in mixer.FindMatchingGroups(BroName.GenericTrackName))
            {
                levelsBefore[track.name] = ReadLevels(mixer, track.name);
            }

            IAudioPlayer player = BroAudio.Play(IdOf(entity));
            yield return WaitForPlaybackStart(player);

            AudioPlayer instance = InstanceOf(player);
            string held = HeldGenericTrackName(instance);
            AssertLevels(startState, levelsBefore[held], $"{held}, before the sound started,");
            float sourceVolume = instance.GetComponent<AudioSource>().volume;
            if (startState == IdleTrackState.Silent)
            {
                Assert.AreEqual(AudioConstant.FullVolume, sourceVolume, "The track fades the sound in by itself, so the source shouldn't hold any of it back.");
            }
            else
            {
                AssertLevels(startState, ReadLevels(mixer, held), $"{held}, once the sound started,");
                Assert.AreEqual(HalfVolume, sourceVolume, "The volume the sound starts at should be on the source.");
            }
        }

        [UnityTest]
        public IEnumerator Recycle_OfABoostedPlayer_PutsItsTrackBackToRest()
        {
            AudioMixer mixer = SoundManager.Instance.AudioMixer;
            SoundID id = NewSound("BoostedSfx", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer player = BroAudio.Play(id);
            yield return WaitForPlaybackStart(player);

            AudioPlayer instance = InstanceOf(player);
            string trackName = HeldGenericTrackName(instance);
            player.SetVolume(AudioConstant.MaxVolume, 0f);
            yield return WaitFrames(1);
            Assert.AreEqual(AudioConstant.MaxDecibelVolume, ReadDb(mixer, trackName), DecibelTolerance,
                $"Precondition: a boosted player should carry its boost on {trackName}.");

            BroAudio.Stop(id, 0f);
            yield return WaitForRecycle(player);

            Assert.IsFalse(instance.GetComponent<AudioSource>().outputAudioMixerGroup, "A recycled player must let go of its track.");
            (float dry, float send) levels = ReadLevels(mixer, trackName);
            Assert.IsTrue(IsAt(IdleTrackState.Dry, levels) || IsAt(IdleTrackState.Silent, levels) || IsAt(IdleTrackState.EffectRouted, levels),
                $"{trackName} rests at {levels.dry} dB with its send at {levels.send} dB, where no sound starts.");
        }

        [Test]
        public void Extract_ManyOfOneState_StillLeavesTracksForTheOtherStates([Values] IdleTrackState wanted)
        {
            const int TrackCount = 9;
            AudioTrackObjectPool pool = NewPool(TrackCount, out AudioMixer mixer);
            for (int i = 0; i < TrackCount / 3; i++)
            {
                AssertExtracts(pool, mixer, wanted);
            }

            foreach (IdleTrackState state in new[] { IdleTrackState.Dry, IdleTrackState.Silent, IdleTrackState.EffectRouted })
            {
                AssertExtracts(pool, mixer, state);
            }
        }

        [Test]
        public void Extract_LendsEveryTrackOnce_ThenWarnsAndReturnsNull()
        {
            const int TrackCount = 5;
            AudioTrackObjectPool pool = NewPool(TrackCount, out AudioMixer mixer);
            HashSet<string> lent = new HashSet<string>();
            for (int i = 0; i < TrackCount; i++)
            {
                lent.Add(AssertExtracts(pool, mixer, IdleTrackState.Dry).name);
            }
            Assert.AreEqual(TrackCount, lent.Count, "Each track should be lent to one borrower at a time.");

            LogAssert.Expect(LogType.Warning, TestAudioLibrary.BroAudioLogPrefix);
            Assert.IsNull(pool.Extract(IdleTrackState.Dry));
        }

        [Test]
        public void Extract_AfterRecycle_TakesTheTrackThatHasRestedLongest()
        {
            AudioTrackObjectPool pool = NewPool(6, out _);
            AudioMixerGroup justReturned = pool.Extract(IdleTrackState.Dry);
            pool.Recycle(justReturned);

            Assert.AreNotEqual(justReturned, pool.Extract(IdleTrackState.Dry), $"{justReturned.name} may still be moving to rest.");
        }

        private static AudioTrackObjectPool NewPool(int trackCount, out AudioMixer mixer)
        {
            mixer = SoundManager.Instance.AudioMixer;
            AudioMixerGroup[] tracks = new AudioMixerGroup[trackCount];
            System.Array.Copy(mixer.FindMatchingGroups(BroName.GenericTrackName), tracks, trackCount);
            AudioTrackObjectPool pool = new AudioTrackObjectPool(mixer, tracks);
            pool.RestIdleTracks();
            return pool;
        }

        private static AudioMixerGroup AssertExtracts(AudioTrackObjectPool pool, AudioMixer mixer, IdleTrackState state)
        {
            AudioMixerGroup track = pool.Extract(state);
            Assert.IsTrue(track, $"The pool should still have a track for a sound that starts {state}.");
            AssertLevels(state, ReadLevels(mixer, track.name), track.name);
            return track;
        }

        private static (float dry, float send) ReadLevels(AudioMixer mixer, string trackName)
            => (ReadDb(mixer, trackName), ReadDb(mixer, trackName + BroName.EffectParaNameSuffix));

        private static bool IsAt(IdleTrackState state, (float dry, float send) levels)
        {
            float dry = state == IdleTrackState.Dry ? AudioConstant.FullDecibelVolume : AudioConstant.MinDecibelVolume;
            float send = state == IdleTrackState.EffectRouted ? AudioConstant.FullDecibelVolume : AudioConstant.MinDecibelVolume;
            return Mathf.Abs(levels.dry - dry) <= DecibelTolerance && Mathf.Abs(levels.send - send) <= DecibelTolerance;
        }

        private static void AssertLevels(IdleTrackState state, (float dry, float send) levels, string subject)
            => Assert.IsTrue(IsAt(state, levels), $"{subject} should rest {state}, but is at {levels.dry} dB with its send at {levels.send} dB.");

        /// <summary>
        /// The name of the generic track the player's AudioSource is routed to. Read off the concrete player rather than
        /// the public AudioSource proxy, which logs an error once the handle has been recycled.
        /// </summary>
        private static string HeldGenericTrackName(AudioPlayer player)
        {
            Assert.IsTrue(player, "Precondition: the handle should resolve to a live player.");
            AudioMixerGroup track = player.GetComponent<AudioSource>().outputAudioMixerGroup;
            Assert.IsTrue(track, "Precondition: the player should hold a pooled mixer track.");
            StringAssert.StartsWith(BroName.GenericTrackName, track.name, "Precondition: the player should hold a generic track.");
            return track.name;
        }
    }
#endif
}