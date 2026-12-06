using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ami.BroAudio.Tests
{
#if !UNITY_WEBGL
    /// <summary>
    /// A clip whose energy sits in its first ~10ms must reach the listener intact through a recycled pooled track
    /// (the onset constraint on <c>AudioPlayer._sourceAnchor</c>).
    /// <para>
    /// Measures the final mix at the listener: the same clip played through a plain, unrouted AudioSource is the
    /// reference, then each BroAudio play of it is compared against that energy. Fails while the onset is lost.
    /// </para>
    /// </summary>
    public class TrackOnsetAttenuationTests : BroAudioTestFixture
    {
        private const float ImpactSeconds = 0.01f;
        private const float ClipSeconds = 0.2f;
        private const float ImpactFrequency = 1000f;
        /// <summary>Below the level where Unity 6.6's routed path compresses peaks, which isn't onset loss.</summary>
        private const float ImpactAmplitude = 0.3f;
        private const int PlayCount = 8;

        /// <summary>Realtime for the audio thread to flush a finished voice through to the listener.</summary>
        private const float FlushSeconds = 0.25f;

        /// <summary>Loss below this is mixer rounding, not a missing onset; losing the 10ms impact costs tens of dB.</summary>
        private const float AllowedLossDb = 1.5f;

        [UnityTest]
        public IEnumerator Play_OfAClipWhoseEnergyIsInItsFirst10ms_IsNotAttenuatedByTheRecycledTrack()
        {
            yield return RequireRealtimeAudioClock();

            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            AudioClip clip = Track(NewImpactClip());

            AudioSource reference = Track(new GameObject("UnroutedReference")).AddComponent<AudioSource>();
            reference.playOnAwake = false;
            reference.spatialBlend = 0f;
            reference.clip = clip;

            capture.ResetEnergy();
            reference.Play();
            yield return WaitUntilOrTimeout(() => !reference.isPlaying, "the reference playback to finish");
            yield return new WaitForSecondsRealtime(FlushSeconds);
            double referenceEnergy = capture.ResetEnergy();
            Assert.Greater(referenceEnergy, 0d, "Precondition: the listener capture should hear the unrouted reference.");

            SoundID id = NewSound("TransientSfx", BroAudioType.SFX, clip);
            List<string> results = new List<string>();
            int attenuatedPlays = 0;
            for (int i = 0; i < PlayCount; i++)
            {
                IAudioPlayer player = BroAudio.Play(id);
                yield return WaitForPlaybackStart(player, $"play {i} to start");
                yield return WaitForRecycle(player, $"play {i} to be recycled");
                yield return new WaitForSecondsRealtime(FlushSeconds);

                double energy = capture.ResetEnergy();
                float lossDb = energy > 0d ? (float)(10d * System.Math.Log10(referenceEnergy / energy)) : float.PositiveInfinity;
                if (lossDb > AllowedLossDb)
                {
                    attenuatedPlays++;
                }
                results.Add($"play {i}: -{lossDb:F1} dB");
            }

            string report = string.Join(", ", results);
            Debug.Log("[BroAudioTests] Onset loss vs the unrouted reference: " + report);
            Assert.AreEqual(0, attenuatedPlays,
                $"{attenuatedPlays}/{PlayCount} plays lost more than {AllowedLossDb} dB of a {ImpactSeconds * 1000f}ms impact " +
                $"against the same clip played unrouted ({report}).");
        }

        /// <summary>A sharp-edged sine burst followed by silence: all of the clip's energy is in its onset.</summary>
        private static AudioClip NewImpactClip()
        {
            int sampleRate = TestAudioLibrary.SampleRate;
            int sampleCount = Mathf.RoundToInt(ClipSeconds * sampleRate);
            int impactSamples = Mathf.RoundToInt(ImpactSeconds * sampleRate);
            float[] data = new float[sampleCount];
            for (int i = 0; i < impactSamples; i++)
            {
                data[i] = Mathf.Sin(2f * Mathf.PI * ImpactFrequency * i / sampleRate) * ImpactAmplitude;
            }

            AudioClip clip = AudioClip.Create("ImpactClip", sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Sums the squared samples of the final mix; lives on the listener's GameObject.</summary>
        private class MixCapture : MonoBehaviour
        {
            private readonly object _lock = new object();
            private double _energy;

            /// <summary>Returns the energy heard since the last reset.</summary>
            public double ResetEnergy()
            {
                lock (_lock)
                {
                    double energy = _energy;
                    _energy = 0d;
                    return energy;
                }
            }

            private void OnAudioFilterRead(float[] data, int channels)
            {
                double sum = 0d;
                for (int i = 0; i < data.Length; i++)
                {
                    sum += data[i] * data[i];
                }

                lock (_lock)
                {
                    _energy += sum;
                }
            }
        }
    }
#endif
}
