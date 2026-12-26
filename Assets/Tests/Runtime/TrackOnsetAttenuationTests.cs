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
    /// What reaches the listener as a sound starts on a pooled track (the constraint on <see cref="AudioTrackObjectPool"/>):
    /// an attack arrives intact, dry or effect-routed, and a fade-in rises from silence without a burst or a gap.
    /// <para>
    /// Measures the final mix at the listener. Attacks are compared with a reference by energy: the same clip through a
    /// plain, unrouted AudioSource, or through a send that was already open.
    /// </para>
    /// </summary>
    public class TrackOnsetAttenuationTests : BroAudioTestFixture
    {
        private const float ImpactSeconds = 0.01f;
        private const float ClipSeconds = 0.2f;
        private const float ImpactFrequency = 1000f;
        /// <summary>Below the level where Unity 6.6's routed path compresses peaks, which isn't onset loss.</summary>
        private const float ToneAmplitude = 0.3f;
        private const int PlayCount = 8;

        /// <summary>Realtime for the audio thread to flush a finished voice through to the listener.</summary>
        private const float FlushSeconds = 0.25f;

        /// <summary>Loss below this is mixer rounding, not a missing onset; losing the 10ms impact costs tens of dB.</summary>
        private const float AllowedLossDb = 1.5f;

        [UnityTest]
        public IEnumerator Play_OfAClipWhoseEnergyIsInItsFirst10ms_IsNotAttenuatedByTheTrack([Values(1f, 0.25f)] float clipVolume)
        {
            yield return RequireRealtimeAudioClock();

            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            AudioClip clip = Track(NewImpactClip());

            double referenceEnergy = 0d;
            yield return MeasureUnrouted(capture, clip, energy => referenceEnergy = energy);

            AudioEntity entity = NewEntity("TransientSfx", BroAudioType.SFX, clip);
            entity.Clips[0].Volume = clipVolume;
            SoundID id = IdOf(entity);
            referenceEnergy *= clipVolume * clipVolume;
            List<string> results = new List<string>();
            int attenuatedPlays = 0;
            for (int i = 0; i < PlayCount; i++)
            {
                float deviationDb = 0f;
                yield return MeasurePlay(capture, id, energy => deviationDb = ToDeviationDb(energy, referenceEnergy));
                if (deviationDb < -AllowedLossDb)
                {
                    attenuatedPlays++;
                }
                results.Add($"play {i}: {deviationDb:F1} dB");
            }

            string report = string.Join(", ", results);
            Debug.Log("[BroAudioTests] Onset loss vs the unrouted reference: " + report);
            Assert.AreEqual(0, attenuatedPlays,
                $"{attenuatedPlays}/{PlayCount} plays lost more than {AllowedLossDb} dB of a {ImpactSeconds * 1000f}ms impact " +
                $"against the same clip played unrouted ({report}).");
        }

        /// <summary>
        /// A level still moving to silence as the sound starts lets the first milliseconds through at full volume.
        /// </summary>
        [UnityTest]
        public IEnumerator Play_WithAFadeIn_RisesFromSilence()
        {
            yield return RequireRealtimeAudioClock();

            const float FadeInSeconds = 2f;
            const float ListenSeconds = 0.15f;
            // The fade itself stays far below this for as long as the test listens.
            const float BurstLevel = ToneAmplitude * 0.2f;
            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            AudioEntity entity = NewEntity("FadeInSfx", BroAudioType.SFX, Track(NewTone(ImpactFrequency, FadeInSeconds + 1f)));
            entity.Clips[0].FadeIn = FadeInSeconds;
            SoundID id = IdOf(entity);

            List<string> results = new List<string>();
            int bursts = 0;
            bool isAudible = false;
            for (int i = 0; i < PlayCount; i++)
            {
                capture.TakeSamples();
                IAudioPlayer player = BroAudio.Play(id);
                yield return WaitForPlaybackStart(player, "the fade-in to start");
                yield return new WaitForSecondsRealtime(ListenSeconds);
                float peak = 0f;
                foreach (float sample in capture.TakeSamples())
                {
                    peak = Mathf.Max(peak, Mathf.Abs(sample));
                }
                isAudible |= peak > 0f;
                bursts += peak > BurstLevel ? 1 : 0;
                results.Add($"{peak / ToneAmplitude:P1}");

                BroAudio.Stop(id, 0f);
                yield return WaitForRecycle(player, "the fade-in to be recycled");
                yield return new WaitForSecondsRealtime(FlushSeconds);
            }

            Assert.IsTrue(isAudible, "Precondition: the listener capture should hear the fade-in.");
            Assert.AreEqual(0, bursts, $"Loudest moment of each fade-in's first {ListenSeconds}s, relative to full level: {string.Join(", ", results)}.");
        }

        /// <summary>
        /// The Start clip's fade-out and the Loop clip's fade-in are two sounds on two tracks. If either one runs late
        /// for the audio clock, the listener hears a hole between them.
        /// </summary>
        [UnityTest]
        public IEnumerator Chained_HandingOverFromStartToLoop_KeepsTheMixAtItsLevel()
        {
            yield return RequireRealtimeAudioClock();

            const int SeamCount = 6;
            const float StartClipSeconds = 1f;
            const float LoopClipSeconds = 2f;
            const float WindowSeconds = 0.01f;
            // An equal-power crossfade between two different tones is allowed to sag this much.
            const float AllowedDipDb = 4.5f;
            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            AudioEntity entity = NewEntity("SeamSfx", BroAudioType.SFX,
                Track(NewTone(500f, StartClipSeconds)), Track(NewTone(1500f, LoopClipSeconds)));
            TestAudioLibrary.SetPrivateField(entity, TestAudioLibrary.Reflected.AudioEntity.MulticlipsPlayMode, MulticlipsPlayMode.Chained);
            SoundID id = IdOf(entity);

            int windowSize = Mathf.RoundToInt(WindowSeconds * AudioSettings.outputSampleRate);
            List<string> results = new List<string>();
            float worstDb = 0f;
            for (int i = 0; i < SeamCount; i++)
            {
                IAudioPlayer player = BroAudio.Play(id);
                yield return WaitForPlaybackStart(player, "the Start clip to start");
                yield return new WaitForSecondsRealtime(StartClipSeconds * 0.5f);
                capture.TakeSamples();
                yield return new WaitForSecondsRealtime(StartClipSeconds);
                float[] samples = capture.TakeSamples();
                BroAudio.Stop(BroAudioType.All, 0f);
                yield return WaitUntilOrTimeout(() => !BroAudio.HasAnyPlayingInstances(id), "the Chained sound to stop");
                yield return new WaitForSecondsRealtime(FlushSeconds);

                double fullLevel = SumOfSquares(samples, 0, windowSize);
                Assert.Greater(fullLevel, 0d, "Precondition: the listener capture should hear the Start clip.");
                double quietest = fullLevel;
                for (int start = 0; start + windowSize <= samples.Length; start += windowSize)
                {
                    quietest = System.Math.Min(quietest, SumOfSquares(samples, start, windowSize));
                }
                float dipDb = ToDeviationDb(quietest, fullLevel);
                worstDb = Mathf.Min(worstDb, dipDb);
                results.Add($"{dipDb:F1} dB");
            }

            Assert.Greater(worstDb, -AllowedDipDb, $"Quietest moment of each hand-over against the Start clip: {string.Join(", ", results)}.");
        }

        /// <summary>
        /// Turning an effect on must leave sends open ahead of the plays, and keep opening more as plays take them: a
        /// send raised as a voice starts swallows the attack or, where the dry track it replaces ramps too, leaks it past
        /// the effect. The low cutoff makes that leak measurable. The reference plays last, on a track an earlier play
        /// left with its send open.
        /// </summary>
        [UnityTest]
        public IEnumerator Play_OverlappingAfterAnEffectIsTurnedOn_KeepsEveryOnsetAndItsEffect()
        {
            yield return RequireRealtimeAudioClock();

            // More than the pool opens at once, so the last plays depend on it topping up.
            const int OverlappingPlays = 6;
            const float EffectSettleSeconds = 0.3f;
            // Outlasts every play's measurement, so each voice still holds its own track when the last one starts.
            const float OverlappingClipSeconds = (OverlappingPlays * FlushSeconds) + 1.5f;
            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            SoundID id = NewSound("EffectRoutedSfx", BroAudioType.SFX, Track(NewImpactClip(OverlappingClipSeconds)));

            BroAudio.SetEffect(Effect.LowPass(300f), BroAudioType.SFX);
            yield return new WaitForSecondsRealtime(EffectSettleSeconds);

            capture.TakeEnergy();
            List<IAudioPlayer> players = new List<IAudioPlayer>();
            List<double> energies = new List<double>();
            for (int i = 0; i < OverlappingPlays; i++)
            {
                IAudioPlayer player = BroAudio.Play(id);
                players.Add(player);
                yield return WaitForPlaybackStart(player, $"play {i} to start");
                yield return new WaitForSecondsRealtime(FlushSeconds);
                energies.Add(capture.TakeEnergy());
            }

            HashSet<AudioMixerGroup> heldTracks = new HashSet<AudioMixerGroup>();
            foreach (IAudioPlayer player in players)
            {
                AudioPlayer instance = InstanceOf(player);
                Assert.IsTrue(instance, "Precondition: every play should still be running when the last one is measured.");
                heldTracks.Add(instance.GetComponent<AudioSource>().outputAudioMixerGroup);
            }
            Assert.AreEqual(OverlappingPlays, heldTracks.Count, "Precondition: every play should hold a track of its own.");

            BroAudio.Stop(id, 0f);
            foreach (IAudioPlayer player in players)
            {
                yield return WaitForRecycle(player, "an overlapping play to be recycled");
            }

            double referenceEnergy = 0d;
            SoundID referenceId = NewSound("EffectRoutedReferenceSfx", BroAudioType.SFX, Track(NewImpactClip()));
            yield return MeasurePlay(capture, referenceId, energy => referenceEnergy = energy);
            Assert.Greater(referenceEnergy, 0d, "Precondition: the listener capture should hear the effect-routed reference.");

            List<string> results = new List<string>();
            int alteredPlays = 0;
            foreach (double energy in energies)
            {
                float deviationDb = ToDeviationDb(energy, referenceEnergy);
                if (Mathf.Abs(deviationDb) > AllowedLossDb)
                {
                    alteredPlays++;
                }
                results.Add($"{deviationDb:F1} dB");
            }
            Assert.AreEqual(0, alteredPlays,
                $"{alteredPlays}/{OverlappingPlays} plays were off a play through an open send (negative: the attack is " +
                $"swallowed; positive: it bypasses the effect). In play order: {string.Join(", ", results)}.");
        }

        private static float ToDeviationDb(double energy, double referenceEnergy)
        {
            return energy > 0d ? (float)(10d * System.Math.Log10(energy / referenceEnergy)) : float.NegativeInfinity;
        }

        private static IEnumerator MeasurePlay(MixCapture capture, SoundID id, System.Action<double> onMeasured)
        {
            capture.TakeEnergy();
            IAudioPlayer player = BroAudio.Play(id);
            yield return WaitForPlaybackStart(player, "the measured play to start");
            yield return WaitForRecycle(player, "the measured play to be recycled");
            yield return new WaitForSecondsRealtime(FlushSeconds);
            onMeasured(capture.TakeEnergy());
        }

        private IEnumerator MeasureUnrouted(MixCapture capture, AudioClip clip, System.Action<double> onMeasured)
        {
            AudioSource reference = Track(new GameObject("UnroutedReference")).AddComponent<AudioSource>();
            reference.playOnAwake = false;
            reference.spatialBlend = 0f;
            reference.clip = clip;

            capture.TakeEnergy();
            reference.Play();
            yield return WaitUntilOrTimeout(() => !reference.isPlaying, "the reference playback to finish");
            yield return new WaitForSecondsRealtime(FlushSeconds);
            double energy = capture.TakeEnergy();
            Assert.Greater(energy, 0d, "Precondition: the listener capture should hear the unrouted reference.");
            onMeasured(energy);
        }

        /// <summary>A sharp-edged sine burst followed by silence: all of the clip's energy is in its onset.</summary>
        private static AudioClip NewImpactClip(float clipSeconds = ClipSeconds) => NewTone(ImpactFrequency, clipSeconds, ImpactSeconds);

        private static AudioClip NewTone(float frequency, float clipSeconds, float toneSeconds = float.MaxValue)
        {
            int sampleRate = TestAudioLibrary.SampleRate;
            float[] data = new float[Mathf.RoundToInt(clipSeconds * sampleRate)];
            float toneSamples = Mathf.Min(data.Length, toneSeconds * sampleRate);
            for (int i = 0; i < toneSamples; i++)
            {
                data[i] = Mathf.Sin(2f * Mathf.PI * frequency * i / sampleRate) * ToneAmplitude;
            }

            AudioClip clip = AudioClip.Create("Tone", data.Length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static double SumOfSquares(float[] samples, int start, int count)
        {
            double sum = 0d;
            for (int i = start; i < start + count; i++)
            {
                sum += samples[i] * samples[i];
            }
            return sum;
        }

        /// <summary>Records one channel of the final mix; lives on the listener's GameObject.</summary>
        private class MixCapture : MonoBehaviour
        {
            private readonly List<float> _samples = new List<float>();

            /// <summary>Returns what was heard since the last call.</summary>
            public float[] TakeSamples()
            {
                lock (_samples)
                {
                    float[] samples = _samples.ToArray();
                    _samples.Clear();
                    return samples;
                }
            }

            /// <summary>Returns the energy heard since the last call.</summary>
            public double TakeEnergy()
            {
                float[] samples = TakeSamples();
                return SumOfSquares(samples, 0, samples.Length);
            }

            private void OnAudioFilterRead(float[] data, int channels)
            {
                lock (_samples)
                {
                    for (int i = 0; i < data.Length; i += channels)
                    {
                        _samples.Add(data[i]);
                    }
                }
            }
        }
    }
#endif
}
