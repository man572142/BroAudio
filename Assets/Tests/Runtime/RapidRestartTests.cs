using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Ami.BroAudio.Tests
{
    public class RapidRestartTests : BroAudioTestFixture
    {
        private const int RestartsPerFrame = 3;

        [UnityTest]
        public IEnumerator Restart_ViaCachedHandle_SeveralTimesInOneFrame_LastPlayStartsWithoutError()
        {
            SoundID id = NewAssetBackedSound("RestartHandleSfx", BroAudioType.SFX, NewClip(3f));

            IAudioPlayer player = null;
            for (int i = 0; i < RestartsPerFrame; i++)
            {
                player?.Stop();
                player = BroAudio.Play(id);
            }

            yield return WaitForPlaybackStart(player, "the last restart to start playing");
            yield return WaitFrames(2);
            Assert.IsTrue(player.IsPlaying, "The last restart must keep playing; the stale queue entry used to end it.");
            Assert.AreEqual(1, CountActivePlayers(id), "Exactly one voice should remain for the restarted sound.");
        }

        [UnityTest]
        public IEnumerator Restart_ViaStopById_SeveralTimesInOneFrame_LastPlayStartsWithoutError()
        {
            SoundID id = NewAssetBackedSound("RestartIdSfx", BroAudioType.SFX, NewClip(3f));

            IAudioPlayer player = null;
            for (int i = 0; i < RestartsPerFrame; i++)
            {
                BroAudio.Stop(id);
                player = BroAudio.Play(id);
            }

            yield return WaitForPlaybackStart(player, "the last restart to start playing");
            yield return WaitFrames(2);
            Assert.IsTrue(player.IsPlaying, "The last restart must keep playing.");
            Assert.AreEqual(1, CountActivePlayers(id), "Exactly one voice should remain for the restarted sound.");
        }

        [UnityTest]
        public IEnumerator Restart_ViaStopByType_InOneFrame_LastPlayStartsWithoutError()
        {
            SoundID id = NewAssetBackedSound("RestartTypeSfx", BroAudioType.SFX, NewClip(3f));

            IAudioPlayer player = BroAudio.Play(id);
            BroAudio.Stop(BroAudioType.SFX);
            player = BroAudio.Play(id);

            yield return WaitForPlaybackStart(player, "the replay after the type stop to start playing");
            yield return WaitFrames(2);
            Assert.IsTrue(player.IsPlaying, "The replay after the type stop must keep playing.");
            Assert.AreEqual(1, CountActivePlayers(id), "Exactly one voice should remain for the replayed sound.");
        }

        [UnityTest]
        public IEnumerator PlayThenStop_InOneFrame_LeavesNoVoiceAndLogsNoError()
        {
            SoundID id = NewAssetBackedSound("PlayStopSfx", BroAudioType.SFX, NewClip(3f));

            IAudioPlayer player = BroAudio.Play(id);
            player.Stop();

            yield return WaitFrames(3);
            Assert.IsFalse(player.IsActive, "A play stopped before it started must stay ended.");
            Assert.AreEqual(0, CountActivePlayers(id), "No voice should start for a play stopped in the same frame.");
        }

        private static int CountActivePlayers(SoundID id)
        {
            int count = 0;
            foreach (var player in CurrentAudioPlayers())
            {
                if (player.IsActive && player.ID.Equals(id))
                {
                    count++;
                }
            }
            return count;
        }
    }
}
