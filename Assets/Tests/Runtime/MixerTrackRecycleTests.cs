using System.Collections;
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
    /// A recycled mixer track must return to the pool at rest (ResetTrackBeforeReturn): dry at 0 dB with its send
    /// muted, however its player left it. A voice that starts at once carries its level on its AudioSource, so it
    /// relies on finding its track at rest. No tracks on WebGL.
    /// </summary>
    public class MixerTrackRecycleTests : BroAudioTestFixture
    {
        [UnityTest]
        public IEnumerator Recycle_OfABoostedPlayer_ReturnsTheTrackAtRest()
        {
            AudioMixer mixer = SoundManager.Instance.AudioMixer;
            SoundID firstId = NewSound("TrackRecycleSfx1", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer first = BroAudio.Play(firstId);
            yield return WaitForPlaybackStart(first, "the first playback to start");

            AudioPlayer firstInstance = InstanceOf(first);
            string trackName = HeldGenericTrack(firstInstance).name;

            // A boost puts the track off 0 dB, so reading 0 dB afterwards is the recycle's doing.
            first.SetVolume(AudioConstant.MaxVolume, 0f);
            yield return WaitFrames(1);
            Assert.AreEqual(AudioConstant.MaxDecibelVolume, ReadDb(mixer, trackName), DecibelTolerance,
                $"Precondition: a boosted player should carry its boost on {trackName}.");

            BroAudio.Stop(firstId, 0f);
            yield return WaitForRecycle(first, "the first player to be recycled");

            Assert.IsFalse(firstInstance.GetComponent<AudioSource>().outputAudioMixerGroup,
                "A recycled player must let go of its track.");
            AssertRouting(mixer, trackName, AudioConstant.FullDecibelVolume, AudioConstant.MinDecibelVolume,
                $"{trackName} returned by a boosted player");
        }

        [UnityTest]
        public IEnumerator Recycle_WhileRoutedThroughTheEffectSend_ReturnsTheTrackDry()
        {
            AudioMixer mixer = SoundManager.Instance.AudioMixer;

            // Routes every later SFX Play() through the effect send.
            BroAudio.SetEffect(Effect.LowPass(800f), BroAudioType.SFX);
            yield return WaitFrames(1);

            SoundID id = NewSound("SendRecycleSfx", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer player = BroAudio.Play(id);
            yield return WaitForPlaybackStart(player, "the playback to start");

            AudioPlayer instance = InstanceOf(player);
            Assert.IsTrue(instance.IsUsingTrackEffect, "Precondition: a player started after SetEffect(LowPass) should use the effect send.");
            string trackName = HeldGenericTrack(instance).name;
            AssertRouting(mixer, trackName, AudioConstant.MinDecibelVolume, AudioConstant.FullDecibelVolume,
                "Precondition: a full-volume player routed through the send");

            BroAudio.Stop(id, 0f);
            yield return WaitForRecycle(player, "the player to be recycled");

            AssertRouting(mixer, trackName, AudioConstant.FullDecibelVolume, AudioConstant.MinDecibelVolume,
                $"{trackName} returned by an effect-routed player");
        }

        /// <summary>
        /// A returned track's reset ramps like any mixer write. While it does, the pool lends a never-used track, which
        /// rests as the mixer asset authors it; once none is left, it lends the oldest returned and says when it settles.
        /// Drives a pool of its own, which never writes to the mixer.
        /// </summary>
        [Test]
        public void Extract_WhileTheReturnedTrackIsSettling_LendsANeverUsedTrackFirst()
        {
            const double LongerThanTheTest = 60d;
            AudioMixerGroup[] twoTracks = new AudioMixerGroup[2];
            System.Array.Copy(SoundManager.Instance.AudioMixer.FindMatchingGroups(BroName.GenericTrackName), twoTracks, twoTracks.Length);
            AudioTrackObjectPool pool = new AudioTrackObjectPool(twoTracks, LongerThanTheTest);

            AudioMixerGroup returned = pool.Extract(out _);
            pool.Recycle(returned);

            AudioMixerGroup neverUsed = pool.Extract(out double neverUsedRestDspTime);
            Assert.AreNotEqual(returned, neverUsed, "A track still settling should be passed over while a never-used one is left.");
            Assert.LessOrEqual(neverUsedRestDspTime, AudioSettings.dspTime, "A never-used track should already be at rest.");

            AudioMixerGroup settling = pool.Extract(out double settlingRestDspTime);
            Assert.AreEqual(returned, settling, "With every track used, the pool should lend the one returned.");
            Assert.Greater(settlingRestDspTime, AudioSettings.dspTime, "The pool should say the lent track is still settling.");
        }

        private static void AssertRouting(AudioMixer mixer, string trackName, float dryDb, float sendDb, string subject)
        {
            string sendName = trackName + BroName.EffectParaNameSuffix;
            Assert.AreEqual(dryDb, ReadDb(mixer, trackName), DecibelTolerance, $"{subject}: {trackName} should be at {dryDb} dB.");
            Assert.AreEqual(sendDb, ReadDb(mixer, sendName), DecibelTolerance, $"{subject}: {sendName} should be at {sendDb} dB.");
        }

        /// <summary>
        /// The generic track the player's AudioSource is routed to. Read off the concrete player rather than
        /// the public AudioSource proxy, which logs an error once the handle has been recycled.
        /// </summary>
        private static AudioMixerGroup HeldGenericTrack(AudioPlayer player)
        {
            Assert.IsTrue(player, "Precondition: the handle should resolve to a live player.");
            AudioMixerGroup track = player.GetComponent<AudioSource>().outputAudioMixerGroup;
            Assert.IsTrue(track, "Precondition: the player should hold a pooled mixer track.");
            StringAssert.StartsWith(BroName.GenericTrackName, track.name, "Precondition: the player should hold a generic track.");
            return track;
        }
    }
#endif
}