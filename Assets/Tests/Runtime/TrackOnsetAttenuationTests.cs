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
    /// A clip whose energy sits in its first ~10ms must reach the listener intact through a pooled track, whether the
    /// track is recycled, never used, or effect-routed (the onset constraint on <c>AudioPlayer._sourceAnchor</c>).
    /// <para>
    /// Measures the final mix at the listener and compares each BroAudio play's energy against a reference: the same
    /// clip through a plain, unrouted AudioSource, or through a send opened well before the voice starts.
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

            double referenceEnergy = 0d;
            yield return MeasureUnrouted(capture, clip, energy => referenceEnergy = energy);

            SoundID id = NewSound("TransientSfx", BroAudioType.SFX, clip);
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
        /// A never-used track is lent as the mixer asset authors it, so the asset must author its tracks at rest.
        /// ClearFloat puts the tracks back at that level.
        /// </summary>
        [UnityTest]
        public IEnumerator Play_OnATrackAtItsAuthoredLevel_KeepsTheOnset()
        {
            yield return RequireRealtimeAudioClock();

            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            AudioClip clip = Track(NewImpactClip());
            double referenceEnergy = 0d;
            yield return MeasureUnrouted(capture, clip, energy => referenceEnergy = energy);

            AudioMixer mixer = SoundManager.Instance.AudioMixer;
            foreach (AudioMixerGroup track in mixer.FindMatchingGroups(BroName.GenericTrackName))
            {
                mixer.ClearFloat(track.name);
            }

            yield return new WaitForSecondsRealtime(FlushSeconds);
            float deviationDb = 0f;
            SoundID id = NewSound("AuthoredLevelSfx", BroAudioType.SFX, clip);
            yield return MeasurePlay(capture, id, energy => deviationDb = ToDeviationDb(energy, referenceEnergy));

            Assert.Less(Mathf.Abs(deviationDb), AllowedLossDb,
                $"The play was {deviationDb:F1} dB off the unrouted reference. If the shipped " +
                "mixer rests its tracks at 0 dB, this checkout's installed copy in Resources is outdated.");
        }

        /// <summary>
        /// Plays started while an effect is on must keep their attack and their effect: a send raised as a voice starts
        /// swallows the attack or, where the dry track it replaces ramps too, leaks it past the effect. The low cutoff
        /// makes that leak measurable. The reference is delayed well past any ramp, so its send is open when it starts.
        /// </summary>
        [UnityTest]
        public IEnumerator Play_OverlappingAfterAnEffectIsTurnedOn_KeepsEveryOnsetAndItsEffect()
        {
            yield return RequireRealtimeAudioClock();

            const int OverlappingPlays = 6;
            const float EffectSettleSeconds = 0.3f;
            // Outlasts every play's measurement, so each voice still holds its own track when the last one starts.
            const float OverlappingClipSeconds = (OverlappingPlays * FlushSeconds) + 1.5f;
            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            SoundID id = NewSound("EffectRoutedSfx", BroAudioType.SFX, Track(NewImpactClip(OverlappingClipSeconds)));

            BroAudio.SetEffect(Effect.LowPass(300f), BroAudioType.SFX);
            yield return new WaitForSecondsRealtime(EffectSettleSeconds);

            capture.ResetEnergy();
            List<IAudioPlayer> players = new List<IAudioPlayer>();
            List<double> energies = new List<double>();
            for (int i = 0; i < OverlappingPlays; i++)
            {
                IAudioPlayer player = BroAudio.Play(id);
                players.Add(player);
                yield return WaitForPlaybackStart(player, $"play {i} to start");
                yield return new WaitForSecondsRealtime(FlushSeconds);
                energies.Add(capture.ResetEnergy());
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
            yield return MeasurePlay(capture, referenceId, energy => referenceEnergy = energy, EffectSettleSeconds);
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

        /// <summary>
        /// A clip that fades in must be heard from the start of its fade: in a short crossfade, any delay leaves a dip
        /// once the outgoing clip has faded. The clips are different tones, so their energies add. The median
        /// tolerates a frame hitch, which can open a gap between the two fades on its own.
        /// </summary>
        [UnityTest]
        public IEnumerator Play_ChainedWithAShortSeamlessTransition_CrossfadesWithoutADip()
        {
            yield return RequireRealtimeAudioClock();

            const float TransitionSeconds = 0.1f;
            const float ChainedClipSeconds = 1f;
            const float SteadySeconds = ChainedClipSeconds * 0.5f;
            const float AllowedDipDb = 3f;
            const int CrossfadeCount = 5;
            SoundManager.Instance.Setting.DefaultChainedPlayModeLoop = LoopType.SeamlessLoop;
            SoundManager.Instance.Setting.DefaultChainedPlayModeTransitionTime = TransitionSeconds;

            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            AudioEntity entity = NewEntity("ChainedSfx", BroAudioType.SFX,
                Track(NewToneClip(500f, ChainedClipSeconds)), Track(NewToneClip(2000f, ChainedClipSeconds)));
            TestAudioLibrary.SetPrivateField(entity, TestAudioLibrary.Reflected.AudioEntity.MulticlipsPlayMode, MulticlipsPlayMode.Chained);
            SoundID id = IdOf(entity);

            List<float> dips = new List<float>();
            for (int i = 0; i < CrossfadeCount; i++)
            {
                IAudioPlayer player = BroAudio.Play(id);
                yield return WaitForPlaybackStart(player, $"chained play {i} to start");
                yield return new WaitForSecondsRealtime(SteadySeconds);
                capture.ResetEnergy();
                yield return new WaitForSecondsRealtime(SteadySeconds * 0.5f);
                double steadyPower = capture.QuietestBufferPower;
                Assert.Greater(steadyPower, 0d, "Precondition: the Start clip should be heard before the crossfade.");

                yield return new WaitForSecondsRealtime(SteadySeconds);
                dips.Add(ToDeviationDb(capture.QuietestBufferPower, steadyPower));
                BroAudio.Stop(id, 0f);
                yield return new WaitForSecondsRealtime(FlushSeconds);
            }

            string report = string.Join(", ", dips.ConvertAll(dip => $"{dip:F1} dB"));
            Debug.Log("[BroAudioTests] Quietest moment of each crossfade vs the steady level: " + report);
            dips.Sort();
            Assert.Greater(dips[CrossfadeCount / 2], -AllowedDipDb,
                $"The mix dips during a {TransitionSeconds}s crossfade: the incoming clip is heard late ({report}).");
        }

        /// <summary>
        /// A borrowed track rests at full volume and ramps down to the start of a fade-in, so a voice heard before that
        /// ramp is over lets a burst of the clip through. Whether it would depends on where the frame falls within the
        /// audio buffer, hence the repeated plays at shifting offsets.
        /// </summary>
        [UnityTest]
        public IEnumerator Play_WithALongFadeIn_StartsWithoutABurst()
        {
            yield return RequireRealtimeAudioClock();

            const float FadeInSeconds = 2f;
            const float ListenSeconds = 0.15f;
            const float OffsetStepSeconds = 0.003f;
            const float MaxStartDb = -45f;
            MixCapture capture = Track(Listener.gameObject.AddComponent<MixCapture>());
            SoundID id = NewSound("FadeInSfx", BroAudioType.SFX, Track(NewToneClip(1000f, 3f)));

            double fullEnergy = 0d;
            yield return MeasureStart(capture, id, 0f, ListenSeconds, energy => fullEnergy = energy);
            Assert.Greater(fullEnergy, 0d, "Precondition: the listener capture should hear the sound without a fade-in.");

            List<string> results = new List<string>();
            int bursts = 0;
            for (int i = 0; i < PlayCount * 2; i++)
            {
                yield return new WaitForSecondsRealtime(i * OffsetStepSeconds);
                float startDb = 0f;
                yield return MeasureStart(capture, id, FadeInSeconds, ListenSeconds, energy => startDb = ToDeviationDb(energy, fullEnergy));
                if (startDb > MaxStartDb)
                {
                    bursts++;
                }
                results.Add($"{startDb:F1} dB");
            }

            Assert.AreEqual(0, bursts,
                $"{bursts}/{PlayCount * 2} plays were heard in the first {ListenSeconds}s of a {FadeInSeconds}s fade-in, " +
                $"against the same sound without a fade ({string.Join(", ", results)}).");
        }

        private static IEnumerator MeasureStart(MixCapture capture, SoundID id, float fadeIn, float seconds, System.Action<double> onMeasured)
        {
            capture.ResetEnergy();
            IAudioPlayer player = BroAudio.Play(id, fadeIn);
            yield return new WaitForSecondsRealtime(seconds);
            onMeasured(capture.ResetEnergy());
            BroAudio.Stop(id, 0f);
            yield return WaitForRecycle(player, "the measured play to be recycled");
            yield return new WaitForSecondsRealtime(FlushSeconds);
        }

        private static float ToDeviationDb(double energy, double referenceEnergy)
        {
            return energy > 0d ? (float)(10d * System.Math.Log10(energy / referenceEnergy)) : float.NegativeInfinity;
        }

        private static IEnumerator MeasurePlay(MixCapture capture, SoundID id, System.Action<double> onMeasured, float delay = 0f)
        {
            capture.ResetEnergy();
            IAudioPlayer player = BroAudio.Play(id);
            if (delay > 0f)
            {
                player.SetDelay(delay);
            }
            yield return WaitForPlaybackStart(player, "the measured play to start");
            yield return WaitForRecycle(player, "the measured play to be recycled");
            yield return new WaitForSecondsRealtime(FlushSeconds);
            onMeasured(capture.ResetEnergy());
        }

        private IEnumerator MeasureUnrouted(MixCapture capture, AudioClip clip, System.Action<double> onMeasured)
        {
            AudioSource reference = Track(new GameObject("UnroutedReference")).AddComponent<AudioSource>();
            reference.playOnAwake = false;
            reference.spatialBlend = 0f;
            reference.clip = clip;

            capture.ResetEnergy();
            reference.Play();
            yield return WaitUntilOrTimeout(() => !reference.isPlaying, "the reference playback to finish");
            yield return new WaitForSecondsRealtime(FlushSeconds);
            double energy = capture.ResetEnergy();
            Assert.Greater(energy, 0d, "Precondition: the listener capture should hear the unrouted reference.");
            onMeasured(energy);
        }

        /// <summary>A sharp-edged sine burst followed by silence: all of the clip's energy is in its onset.</summary>
        private static AudioClip NewImpactClip(float clipSeconds = ClipSeconds)
        {
            int sampleRate = TestAudioLibrary.SampleRate;
            int sampleCount = Mathf.RoundToInt(clipSeconds * sampleRate);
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

        private static AudioClip NewToneClip(float frequency, float clipSeconds)
        {
            int sampleRate = TestAudioLibrary.SampleRate;
            float[] data = new float[Mathf.RoundToInt(clipSeconds * sampleRate)];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Sin(2f * Mathf.PI * frequency * i / sampleRate) * ImpactAmplitude;
            }

            AudioClip clip = AudioClip.Create("ToneClip", data.Length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Sums the squared samples of the final mix; lives on the listener's GameObject.</summary>
        private class MixCapture : MonoBehaviour
        {
            private readonly object _lock = new object();
            private double _energy;
            private double _quietestBufferPower = double.MaxValue;

            /// <summary>Mean squared sample of the quietest audio buffer heard since the last reset.</summary>
            public double QuietestBufferPower
            {
                get
                {
                    lock (_lock)
                    {
                        return _quietestBufferPower;
                    }
                }
            }

            /// <summary>Returns the energy heard since the last reset.</summary>
            public double ResetEnergy()
            {
                lock (_lock)
                {
                    double energy = _energy;
                    _energy = 0d;
                    _quietestBufferPower = double.MaxValue;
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
                    _quietestBufferPower = System.Math.Min(_quietestBufferPower, sum / data.Length);
                }
            }
        }
    }
#endif
}
