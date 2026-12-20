using System.Collections;
using Ami.BroAudio.Runtime;
using Ami.BroAudio.Tools;
using Ami.Extension;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;
using Reflected = Ami.BroAudio.Tests.TestAudioLibrary.Reflected;

namespace Ami.BroAudio.Tests
{
#if !UNITY_WEBGL
    /// <summary>
    /// A recycled mixer track must return to the pool at rest (ResetTrackBeforeReturn): dry at 0 dB with its send
    /// muted, or, when its player was effect-routed, dry muted with the send at 0 dB. A player's starting level lives
    /// on its AudioSource, so a borrower that finds its track routed its way changes no mixer level at its onset.
    /// <para>
    /// The tests rely on the pool being LIFO and on the base fixture draining every player, so the only track
    /// returned is the test's own. No tracks on WebGL.
    /// </para>
    /// </summary>
    public class MixerTrackRecycleTests : BroAudioTestFixture
    {
        [UnityTest]
        public IEnumerator Recycle_ReturnsTheTrackAtFullVolume_AndTheNextPlayTakesThatSameTrack()
        {
            AudioMixer mixer = SoundManager.Instance.AudioMixer;
            SoundID firstId = NewSound("TrackRecycleSfx1", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer first = BroAudio.Play(firstId);
            yield return WaitForPlaybackStart(first, "the first playback to start");

            AudioPlayer firstInstance = InstanceOf(first);
            AudioMixerGroup track = HeldGenericTrack(firstInstance);
            string trackName = track.name;

            // A boost puts the track off 0 dB, so reading 0 dB afterwards is the recycle's doing.
            first.SetVolume(AudioConstant.MaxVolume, 0f);
            yield return WaitFrames(1);
            Assert.AreEqual(AudioConstant.MaxDecibelVolume, ReadDb(mixer, trackName), DecibelTolerance,
                $"Precondition: a boosted player should carry its boost on {trackName}.");

            BroAudio.Stop(firstId, 0f);
            yield return WaitForRecycle(first, "the first player to be recycled");

            Assert.IsFalse(firstInstance.GetComponent<AudioSource>().outputAudioMixerGroup,
                "A recycled player must let go of its track.");
            Assert.AreEqual(AudioConstant.FullDecibelVolume, ReadDb(mixer, trackName), DecibelTolerance,
                $"{trackName} should go back to the pool at 0 dB, so its next borrower does not start at the previous sound's boost.");

            SoundID secondId = NewSound("TrackRecycleSfx2", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer second = BroAudio.Play(secondId);
            yield return WaitForPlaybackStart(second, "the second playback to start");

            AudioMixerGroup secondTrack = HeldGenericTrack(InstanceOf(second));
            Assert.AreEqual(track, secondTrack,
                $"The track pool is LIFO and this test returned the only track, so the next Play() should take " +
                $"{trackName} again; it took {secondTrack.name}.");
            Assert.AreEqual(AudioConstant.FullDecibelVolume, ReadDb(mixer, trackName), DecibelTolerance,
                $"A full-volume borrower should find {trackName} already at 0 dB.");
        }

        [UnityTest]
        public IEnumerator Recycle_WhileRoutedThroughTheEffectSend_ReturnsTheTrackEffectRouted_AndTheNextEffectRoutedPlayTakesIt()
        {
            AudioMixer mixer = SoundManager.Instance.AudioMixer;

            // Routes every later SFX Play() through the effect send.
            BroAudio.SetEffect(Effect.LowPass(800f), BroAudioType.SFX);
            yield return WaitFrames(1);

            SoundID firstId = NewSound("SendRecycleSfx1", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer first = BroAudio.Play(firstId);
            yield return WaitForPlaybackStart(first, "the first playback to start");

            AudioPlayer firstInstance = InstanceOf(first);
            Assert.IsTrue(firstInstance.IsUsingTrackEffect, "Precondition: a player started after SetEffect(LowPass) should use the effect send.");
            AudioMixerGroup track = HeldGenericTrack(firstInstance);
            string trackName = track.name;
            string sendName = trackName + BroName.EffectParaNameSuffix;
            AssertRouting(mixer, trackName, AudioConstant.MinDecibelVolume, AudioConstant.FullDecibelVolume,
                "Precondition: a full-volume player routed through the send");

            BroAudio.Stop(firstId, 0f);
            yield return WaitForRecycle(first, "the first player to be recycled");

            AssertRouting(mixer, trackName, AudioConstant.MinDecibelVolume, AudioConstant.FullDecibelVolume,
                $"{trackName} returned by an effect-routed player, resting effect-routed so the next such borrower changes no level at its onset,");

            SoundID secondId = NewSound("SendRecycleSfx2", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer second = BroAudio.Play(secondId);
            yield return WaitForPlaybackStart(second, "the second playback to start");

            AudioPlayer secondInstance = InstanceOf(second);
            AudioMixerGroup secondTrack = HeldGenericTrack(secondInstance);
            Assert.AreEqual(track, secondTrack,
                $"The next effect-routed Play() should take {trackName}, the one track resting effect-routed; it took {secondTrack.name}.");
            Assert.IsTrue(secondInstance.IsUsingTrackEffect, "The next SFX player should also use the effect send.");
            AssertRouting(mixer, trackName, AudioConstant.MinDecibelVolume, AudioConstant.FullDecibelVolume, "The next borrower");
        }

        [UnityTest]
        public IEnumerator Play_OfADryPlayer_PassesOverATrackRestingEffectRouted()
        {
            AudioMixer mixer = SoundManager.Instance.AudioMixer;
            BroAudio.SetEffect(Effect.LowPass(800f), BroAudioType.SFX);
            yield return WaitFrames(1);

            SoundID wetId = NewSound("RoutingPreferenceSfx", BroAudioType.SFX, NewClip(3f));
            IAudioPlayer wet = BroAudio.Play(wetId);
            yield return WaitForPlaybackStart(wet, "the effect-routed playback to start");
            AudioMixerGroup wetTrack = HeldGenericTrack(InstanceOf(wet));
            BroAudio.Stop(wetId, 0f);
            yield return WaitForRecycle(wet, "the effect-routed player to be recycled");

            IAudioPlayer dry = BroAudio.Play(NewSound("RoutingPreferenceUI", BroAudioType.UI, NewClip(3f)));
            yield return WaitForPlaybackStart(dry, "the dry playback to start");
            AudioPlayer dryInstance = InstanceOf(dry);
            Assert.IsFalse(dryInstance.IsUsingTrackEffect, "Precondition: a UI player should not use the SFX effect send.");
            AudioMixerGroup dryTrack = HeldGenericTrack(dryInstance);
            Assert.AreNotEqual(wetTrack, dryTrack,
                $"A dry player should take a track resting dry, not {wetTrack.name}, the last returned but resting effect-routed.");
            AssertRouting(mixer, dryTrack.name, AudioConstant.FullDecibelVolume, AudioConstant.MinDecibelVolume, "A dry borrower");
            AssertRouting(mixer, wetTrack.name, AudioConstant.MinDecibelVolume, AudioConstant.FullDecibelVolume,
                $"{wetTrack.name}, still idle,");
        }

        /// <summary>
        /// Drives a small pool of its own: exhausting the manager's takes enough voices for Unity to virtualize them,
        /// which moves tracks on its own.
        /// </summary>
        [Test]
        public void TopUpEffectRoutedSpares_WithFewIdleTracks_LeavesHalfOfThemDry()
        {
            SoundManager manager = SoundManager.Instance;
            AudioMixer mixer = manager.AudioMixer;
            AudioMixerGroup[] fewTracks = new AudioMixerGroup[4];
            System.Array.Copy(mixer.FindMatchingGroups(BroName.GenericTrackName), fewTracks, fewTracks.Length);
            AudioTrackObjectPool managerPool = TestAudioLibrary.GetPrivateField<AudioTrackObjectPool>(manager, Reflected.SoundManager.AudioTrackPool);
            managerPool.RestIdleTracks(mixer);
            try
            {
                AudioTrackObjectPool pool = new AudioTrackObjectPool(fewTracks);
                pool.TopUpEffectRoutedSpares(mixer);

                for (int i = 0; i < 2; i++)
                {
                    AudioMixerGroup dryTrack = pool.Extract(false, out bool isEffectRouted);
                    Assert.IsFalse(isEffectRouted, $"Dry borrower {i} should find a track resting dry; it took {dryTrack.name}.");
                    AssertRouting(mixer, dryTrack.name, AudioConstant.FullDecibelVolume, AudioConstant.MinDecibelVolume, $"Dry borrower {i}");
                }
                for (int i = 0; i < 2; i++)
                {
                    AudioMixerGroup wetTrack = pool.Extract(true, out bool isEffectRouted);
                    Assert.IsTrue(isEffectRouted, $"Effect-routed borrower {i} should find a spare; it took {wetTrack.name}.");
                    AssertRouting(mixer, wetTrack.name, AudioConstant.MinDecibelVolume, AudioConstant.FullDecibelVolume, $"Effect-routed borrower {i}");
                }
            }
            finally
            {
                // The manager's pool owns the same groups and still has them down as resting dry.
                managerPool.RestIdleTracks(mixer);
            }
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

        private static float ReadDb(AudioMixer mixer, string parameterName)
        {
            Assert.IsTrue(mixer.GetFloat(parameterName, out float db), $"{parameterName} should be an exposed mixer parameter.");
            return db;
        }
    }
#endif
}