using System.Collections;
using Ami.BroAudio.Data;
using Ami.BroAudio.Runtime;
using Ami.Extension;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ami.BroAudio.Tests
{
    /// <summary>
    /// Pins the authored clip-volume * MasterVolume product from <c>SetupClipVolume</c>, which entities
    /// elsewhere in the suite leave at 1 * 1.
    /// <para>
    /// A player's starting level lands on <c>AudioSource.volume</c> (linear) with its pooled track at 0 dB, and later
    /// changes move on the track; the applied level is the product of the two.
    /// </para>
    /// </summary>
    public class AuthoredVolumeTests : BroAudioTestFixture
    {

        [UnityTest]
        public IEnumerator Play_WithAuthoredClipAndMasterVolume_AppliesTheirProductNotEitherFactorAlone()
        {
            // Dropping either factor reads 0.5, dropping both reads 1; both are far from 0.25.
            const float ClipVolume = 0.5f;
            const float MasterVolume = 0.5f;
            const float ExpectedProduct = ClipVolume * MasterVolume; // 0.25

            AudioEntity entity = TestAudioLibrary.CreateEntityWithVolume("AuthoredVolSfx", BroAudioType.SFX, ClipVolume, MasterVolume, NewClip(3f));
            Track(entity);
            SoundID id = IdOf(entity);

            IAudioPlayer player = BroAudio.Play(id);
            yield return WaitForPlaybackStart(player);

            Assert.AreEqual(ExpectedProduct, player.GetVolume(), LinearTolerance,
                "A freshly played entity with a non-default authored clip volume and MasterVolume should read their product, not either factor alone or full volume.");

            Assert.AreEqual(ExpectedProduct, AppliedLevel(player), LinearTolerance,
                "The authored clip*master product must reach the mix, not just IAudioPlayer.GetVolume()'s linear bookkeeping.");
            Assert.AreEqual(ExpectedProduct, player.AudioSource.volume, LinearTolerance,
                "A starting level at or below full volume belongs on the AudioSource, which applies it exactly at the voice's onset.");
        }

        [UnityTest]
        public IEnumerator SetVolume_ComposesMultiplicativelyWithTheAuthoredClipAndMasterVolume()
        {
            const float ClipVolume = 0.6f;
            const float MasterVolume = 0.5f;
            const float AuthoredProduct = ClipVolume * MasterVolume; // 0.3

            AudioEntity entity = TestAudioLibrary.CreateEntityWithVolume("ComposedVolSfx", BroAudioType.SFX, ClipVolume, MasterVolume, NewClip(3f));
            Track(entity);
            SoundID id = IdOf(entity);

            IAudioPlayer player = BroAudio.Play(id);
            yield return WaitForPlaybackStart(player);

            Assert.AreEqual(AuthoredProduct, player.GetVolume(), LinearTolerance,
                "The authored product must already be in the linear product before any SetVolume call.");

            BroAudio.SetVolume(id, 0.4f, 0f);
            yield return WaitFrames(1);
            Assert.AreEqual(AuthoredProduct * 0.4f, player.GetVolume(), LinearTolerance,
                "Per-SoundID volume must multiply the authored clip*master product, not replace it.");

            BroAudio.SetVolume(BroAudioType.SFX, 0.7f, 0f);
            yield return WaitFrames(1);
            Assert.AreEqual(AuthoredProduct * 0.4f * 0.7f, player.GetVolume(), LinearTolerance,
                "Per-BroAudioType volume must further multiply the same running product, authored volume included.");

            Assert.AreEqual(AuthoredProduct * 0.4f * 0.7f, AppliedLevel(player), LinearTolerance,
                "The composed authored*per-id*per-type product must reach the mix, not just IAudioPlayer.GetVolume()'s linear bookkeeping.");
            Assert.AreEqual(AuthoredProduct, player.AudioSource.volume, LinearTolerance,
                "Changes after the voice has started move on the track; the AudioSource holds the starting level.");
        }
    }
}