using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Engine-level probe of how the AudioMixer and AudioSource apply level changes, with no BroAudio code in the
/// path: plain AudioSources routed straight into BroAudioMixer's Track groups. Enter Play Mode with this on any
/// GameObject; it runs every trial, logs a table, and writes Logs/onset-lab/&lt;unity version&gt;/engine.md plus
/// one .wav of the listener's output per trial, so you can listen to (or look at) exactly what was measured.
/// <para>Keep the scene otherwise silent while it runs: everything the listener hears is measured.</para>
/// </summary>
public class MixerOnsetLab : MonoBehaviour
{
    private const float ImpactSeconds = 0.01f;
    private const float ImpactAmplitude = 0.8f;
    private const float ToneAmplitude = 0.5f;
    private const float ToneFrequency = 1000f;
    private const float FlushSeconds = 0.25f;
    private const float Off = -80f;

    public bool IsDone { get; private set; }

    private AudioMixer _mixer;
    private LabCapture _capture;
    private LateUpdatePlayer _latePlayer;
    private AudioClip _impact;
    private AudioClip _tone;
    private int _sampleRate;
    private string _outDir;
    private double _referenceEnergy;
    private readonly StringBuilder _report = new StringBuilder();
    private readonly List<GameObject> _spawned = new List<GameObject>();

    private IEnumerator Start()
    {
        // SetFloat is ignored on the first Play Mode frame.
        yield return null;
        yield return null;

        if (!Setup())
        {
            IsDone = true;
            yield break;
        }

        Line($"# Mixer onset lab — Unity {Application.unityVersion}, {_sampleRate} Hz, DSP buffer {BufferLength()} samples");
        Line("");
        Line("Initial asset values: " + string.Join(", ", ReadParams("Track1", "Track20", "Track30", "Track31", "Track32", "Track33", "Track34", "Track35", "Track36")));
        Line("");
        yield return OnsetTrials();
        yield return RampTrials();
        yield return FadeTrials();

        string path = Path.Combine(_outDir, "engine.md");
        File.WriteAllText(path, _report.ToString());
        Debug.Log("[OnsetLab] Engine lab done → " + path + "\n" + _report);
        foreach (GameObject go in _spawned)
        {
            Destroy(go);
        }
        IsDone = true;
    }

    #region Onset
    /// <summary>
    /// A 10 ms 1 kHz burst; its energy relative to an unrouted play shows how much of the onset survived the level
    /// change. "deviation" is measured minus expected level: 0 is perfect, negative = onset swallowed (ramping up
    /// from lower), positive = onset too loud (ramping down from higher).
    /// </summary>
    private IEnumerator OnsetTrials()
    {
        Line("## Onset: 10 ms burst, energy vs. an unrouted AudioSource");
        Line("");
        Line("| Trial | What happens at Play() | Expected | Deviation | Voice heard after Play() |");
        Line("|---|---|---|---|---|");

        AudioSource reference = NewSource("Reference", null);
        yield return Onset("reference", reference, null, null, 0f, "unrouted, volume 1", true);

        // Static routing: tells whether merely passing through the mixer costs anything.
        AudioSource staticRouted = NewSource("Static", Group("Track36"));
        _mixer.SetFloat("Track36", 0f);
        yield return Frames(5);
        yield return Onset("routed-static", staticRouted, null, null, 0f, "group assigned and at 0 dB long before");
        yield return Onset("routed-static-2", staticRouted, null, null, 0f, "same, second play");

        // Group assigned in the same frame as Play(), as a pooled player does.
        AudioSource lateRouted = NewSource("LateRouted", null);
        _mixer.SetFloat("Track35", 0f);
        yield return Frames(5);
        yield return Onset("routed-same-frame", lateRouted, null, () => lateRouted.outputAudioMixerGroup = Group("Track35"), 0f,
            "group (at 0 dB) assigned in the Play() frame");

        // Cold: the first SetFloat this session on a group parked at -80 by the asset, never routed before.
        AudioSource cold = NewSource("Cold", Group("Track34"));
        yield return Onset("cold-first-set", cold, null, () => _mixer.SetFloat("Track34", 0f), 0f,
            "group never set/used this session, SetFloat(0) in the Play() frame");

        // Set once, but never carried a voice.
        AudioSource setNotUsed = NewSource("SetNotUsed", Group("Track33"));
        _mixer.SetFloat("Track33", Off);
        yield return Frames(10);
        yield return Onset("set-not-used", setNotUsed, null, () => _mixer.SetFloat("Track33", 0f), 0f,
            "SetFloat(-80) earlier but no voice yet, SetFloat(0) in the Play() frame");

        // Warm: the group carried a voice, then was parked at -80 (what BroAudio's recycle does).
        AudioSource warm = NewSource("Warm", Group("Track32"));
        for (int i = 0; i < 8; i++)
        {
            yield return Onset($"warm-park-80-{i}", warm, () => Park(warm, "Track32", Off), () => _mixer.SetFloat("Track32", 0f), 0f,
                "after a voice, parked at -80, SetFloat(0) in the Play() frame");
        }

        // SetFloat during the frame (where game code calls BroAudio.Play), Play() in LateUpdate of the same frame.
        for (int i = 0; i < 6; i++)
        {
            yield return Onset($"set-early-play-late-{i}", warm, () => Park(warm, "Track32", Off), () => _mixer.SetFloat("Track32", 0f), 0f,
                "parked at -80, SetFloat(0) in the frame, Play() in that frame's LateUpdate", playInLateUpdate: true);
        }

        // How much lead time does the ramp need while the group is idle?
        foreach (int frames in new[] { 1, 2, 5 })
        {
            int n = frames;
            yield return Onset($"lead-{n}-frames", warm, () => LeadFrames(warm, "Track32", n), null, 0f,
                $"parked at -80, SetFloat(0) {n} frame(s) before Play()");
        }
        foreach (float ms in new[] { 25f, 50f, 100f, 250f })
        {
            float s = ms / 1000f;
            yield return Onset($"lead-{ms}ms", warm, () => LeadSeconds(warm, "Track32", s), null, 0f,
                $"parked at -80, SetFloat(0) {ms} ms (realtime) before Play()");
        }

        // Parked at 0 dB, a quieter target: ramping down from 0 dB means a too-loud onset.
        AudioSource quiet = NewSource("Quiet", Group("Track31"));
        yield return Onset("park0-target-12", quiet, () => Park(quiet, "Track31", 0f), () => _mixer.SetFloat("Track31", -12f), -12f,
            "parked at 0 dB, SetFloat(-12) in the Play() frame");
        yield return Onset("park-12-target-12", quiet, () => Park(quiet, "Track31", -12f), null, -12f,
            "parked at -12 dB already (no change at Play)");

        // AudioSource.volume changed in the Play() frame, on a static 0 dB group.
        yield return Onset("source-vol-1to0.25", staticRouted, () => ResetVolume(staticRouted, 1f), () => staticRouted.volume = 0.25f, -12.04f,
            "AudioSource.volume 1 → 0.25 in the Play() frame (group static 0 dB)");
        yield return Onset("source-vol-0to1", staticRouted, () => ResetVolume(staticRouted, 0f), () => staticRouted.volume = 1f, 0f,
            "AudioSource.volume 0 → 1 in the Play() frame");
        yield return Onset("source-vol-unrouted-1to0.25", reference, () => ResetVolume(reference, 1f), () => reference.volume = 0.25f, -12.04f,
            "unrouted, AudioSource.volume 1 → 0.25 in the Play() frame");
        reference.volume = 1f;
        staticRouted.volume = 1f;
        Line("");
        yield return LevelTrials(reference, staticRouted);
        yield return StopTickTrials();
    }

    /// <summary>Does the routed path cost the same at every level? A level-dependent loss isn't an onset ramp.</summary>
    private IEnumerator LevelTrials(AudioSource reference, AudioSource routed)
    {
        Line("### Routed through a static 0 dB group, by burst amplitude (no level change anywhere)");
        Line("");
        Line("| Burst amplitude | Unrouted energy | Routed vs unrouted |");
        Line("|---|---|---|");
        foreach (float amplitude in new[] { 0.8f, 0.5f, 0.25f, 0.1f })
        {
            AudioClip clip = BuildClip("LabImpact" + amplitude, 0.2f, ImpactSeconds, amplitude);
            double unrouted = 0d, routedEnergy = 0d;
            yield return PlayAndMeasure(reference, clip, e => unrouted = e);
            yield return PlayAndMeasure(routed, clip, e => routedEnergy = e);
            Line($"| {amplitude} | {unrouted:F2} | **{10d * Math.Log10(routedEnergy / unrouted):+0.00;-0.00;0.00} dB** |");
        }
        Line("");
    }

    private IEnumerator PlayAndMeasure(AudioSource source, AudioClip clip, Action<double> result)
    {
        source.clip = clip;
        _capture.Begin(_sampleRate * 2);
        yield return new WaitForSecondsRealtime(0.05f);
        source.Play();
        yield return null;
        while (source.isPlaying)
        {
            yield return null;
        }
        yield return new WaitForSecondsRealtime(FlushSeconds);
        result(Energy(_capture.End()));
    }

    /// <summary>
    /// A voice faded out on the mixer is stopped and its group restored for the next borrower in the same frame.
    /// The group ramps back up while the voice is still declicking out: is anything heard?
    /// </summary>
    private IEnumerator StopTickTrials()
    {
        Line("### Stop a voice and raise its group to 0 dB in the same frame (a recycle that resets the track)");
        Line("");
        Line("| Group level while playing | At Stop() | Peak heard after Stop() |");
        Line("|---|---|---|");
        AudioSource tone = NewSource("StopTone", Group("Track29"));
        tone.clip = _tone;
        tone.loop = true;
        foreach (float level in new[] { Off, -40f, -20f })
        {
            foreach (bool raise in new[] { false, true })
            {
                _mixer.SetFloat("Track29", level);
                tone.Play();
                yield return new WaitForSecondsRealtime(0.3f);
                _capture.Begin(_sampleRate);
                yield return new WaitForSecondsRealtime(0.1f);
                int atStop = _capture.Length;
                tone.Stop();
                if (raise)
                {
                    _mixer.SetFloat("Track29", 0f);
                }
                yield return new WaitForSecondsRealtime(0.3f);
                float[] data = _capture.End();
                WriteWav($"stop-at{level:F0}-{(raise ? "raise" : "keep")}", data);

                // Steady level from well before Stop(); the tail from the moment Stop() is issued.
                float before = Peak(data, 0, Mathf.Max(0, atStop - BufferLength()));
                float after = Peak(data, atStop + BufferLength(), data.Length);
                string playing = before > 0f ? $"{20f * Mathf.Log10(before / ToneAmplitude):F1} dB" : "silent";
                string tail = after > 0f ? $"{20f * Mathf.Log10(after / ToneAmplitude):F1} dB" : "silent";
                Line($"| {level:F0} dB (heard at {playing}) | {(raise ? "Stop() + SetFloat(0)" : "Stop() only")} | {tail} |");
            }
        }
        _mixer.SetFloat("Track29", 0f);
        Line("");
    }

    private static float Peak(float[] data, int from, int to)
    {
        float peak = 0f;
        for (int i = from; i < to && i < data.Length; i++)
        {
            peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        }
        return peak;
    }

    private IEnumerator Onset(string name, AudioSource source, Func<IEnumerator> prepare, Action atPlay, float expectedDb, string what,
        bool isReference = false, bool playInLateUpdate = false)
    {
        // Capture starts before prepare, so a lead time set in prepare is exactly the time before Play().
        _capture.Begin(_sampleRate * 3);
        yield return new WaitForSecondsRealtime(0.05f);
        if (prepare != null)
        {
            yield return prepare();
        }

        source.clip = _impact;
        source.loop = false;
        atPlay?.Invoke();
        int atPlaySample = _capture.Length;
        if (playInLateUpdate)
        {
            _latePlayer.Arm(source);
        }
        else
        {
            source.Play();
        }
        yield return null;
        while (source.isPlaying)
        {
            yield return null;
        }
        yield return new WaitForSecondsRealtime(FlushSeconds);
        float[] data = _capture.End();
        WriteWav(name, data);

        double energy = Energy(data);
        int first = Array.FindIndex(data, x => Mathf.Abs(x) > 1e-3f);
        string latency = first >= 0 ? $"{(first - atPlaySample) * 1000f / _sampleRate:F1} ms" : "—";
        if (isReference)
        {
            _referenceEnergy = energy;
            Line($"| {name} | {what} | — | reference (energy {energy:F2}) | {latency} |");
            yield break;
        }

        double measuredDb = energy > 0d ? 10d * Math.Log10(energy / _referenceEnergy) : double.NegativeInfinity;
        Line($"| {name} | {what} | {expectedDb:F1} dB | **{measuredDb - expectedDb:+0.0;-0.0;0.0} dB** | {latency} |");
    }

    private IEnumerator Park(AudioSource source, string param, float db)
    {
        // A voice has gone through the group, then the group is parked: the state of a recycled BroAudio track.
        // Near-silent rather than 0, so the engine can't skip the voice as inaudible.
        source.clip = _impact;
        source.volume = 0.001f;
        source.Play();
        yield return new WaitForSecondsRealtime(0.1f);
        source.Stop();
        source.volume = 1f;
        _mixer.SetFloat(param, db);
        yield return new WaitForSecondsRealtime(0.3f);
    }

    private IEnumerator LeadFrames(AudioSource source, string param, int frames)
    {
        yield return Park(source, param, Off);
        _mixer.SetFloat(param, 0f);
        yield return Frames(frames);
    }

    private IEnumerator LeadSeconds(AudioSource source, string param, float seconds)
    {
        yield return Park(source, param, Off);
        _mixer.SetFloat(param, 0f);
        yield return new WaitForSecondsRealtime(seconds);
    }

    private IEnumerator ResetVolume(AudioSource source, float volume)
    {
        source.volume = volume;
        yield return new WaitForSecondsRealtime(0.1f);
    }
    #endregion

    #region Ramp
    /// <summary>A steady tone takes a 0 → -20 dB step; how long the output takes to follow is the ramp.</summary>
    private IEnumerator RampTrials()
    {
        Line("## Ramp: steady 1 kHz tone, one level step mid-play");
        Line("");
        Line("| Trial | Step | 10→90 % of the change | Start → within 0.5 dB of final |");
        Line("|---|---|---|---|");

        AudioSource tone = NewSource("RampTone", Group("Track30"));
        tone.clip = _tone;
        tone.loop = true;
        _mixer.SetFloat("Track30", 0f);
        yield return Frames(5);

        yield return Ramp("ramp-mixer-down", tone, () => _mixer.SetFloat("Track30", -20f), () => _mixer.SetFloat("Track30", 0f), "mixer 0 → -20 dB");
        yield return Ramp("ramp-mixer-up", tone, () => _mixer.SetFloat("Track30", 0f), () => _mixer.SetFloat("Track30", -20f), "mixer -20 → 0 dB");
        yield return Ramp("ramp-source-down", tone, () => tone.volume = 0.1f, () => tone.volume = 1f, "AudioSource.volume 1 → 0.1");
        yield return Ramp("ramp-source-up", tone, () => tone.volume = 1f, () => tone.volume = 0.1f, "AudioSource.volume 0.1 → 1");
        tone.Stop();
        Line("");
    }

    private IEnumerator Ramp(string name, AudioSource tone, Action change, Action before, string what)
    {
        before();
        if (!tone.isPlaying)
        {
            tone.Play();
        }
        yield return new WaitForSecondsRealtime(0.3f);
        _capture.Begin(Mathf.RoundToInt(_sampleRate * 0.6f));
        yield return new WaitForSecondsRealtime(0.15f);
        change();
        yield return new WaitForSecondsRealtime(0.4f);
        float[] data = _capture.End();
        WriteWav(name, data);

        float[] env = Envelope(data, out int hop);
        float start = Average(env, 0, Mathf.RoundToInt(0.05f * _sampleRate / hop));
        float end = Average(env, env.Length - Mathf.RoundToInt(0.05f * _sampleRate / hop), env.Length);
        float delta = end - start;
        int i10 = FirstCrossing(env, start + delta * 0.1f, delta > 0);
        int i90 = FirstCrossing(env, start + delta * 0.9f, delta > 0);
        int iStart = FirstCrossing(env, start + delta * 0.02f, delta > 0);
        float tolerance = Mathf.Abs(end * (1f - Mathf.Pow(10f, -0.5f / 20f)));
        int iSettled = LastOutside(env, end, tolerance);
        float msPerIndex = 1000f * hop / _sampleRate;
        Line($"| {name} | {what} | {(i90 - i10) * msPerIndex:F1} ms | {(iSettled - iStart) * msPerIndex:F1} ms |");
    }
    #endregion

    #region Fade
    /// <summary>
    /// A 1 s fade of a steady tone from full to silent, with the level written every frame or at a low rate (as a
    /// game at that fps would). A write that the engine applies instantly is a hard step — a click/zipper; one it
    /// ramps is a slope. "Steepest change" is the largest amplitude change over 1 ms, as % of full amplitude.
    /// </summary>
    private IEnumerator FadeTrials()
    {
        Line("## Fade: 1 s linear fade of a 1 kHz tone, full → silent");
        Line("");
        Line("| Trial | Path | Writes | Ideal per-write step | Steepest change in 1 ms | ≈ How fast a step is applied |");
        Line("|---|---|---|---|---|---|");

        AudioSource tone = NewSource("FadeTone", Group("Track30"));
        tone.clip = _tone;
        tone.loop = true;
        foreach (float interval in new[] { 0f, 1f / 30f, 1f / 10f })
        {
            yield return Fade(tone, true, interval);
            yield return Fade(tone, false, interval);
        }
        tone.Stop();
        Line("");
    }

    private IEnumerator Fade(AudioSource tone, bool mixerPath, float interval)
    {
        string rate = interval <= 0f ? "every frame" : $"{1f / interval:F0} Hz";
        string name = $"fade-{(mixerPath ? "mixer" : "source")}-{(interval <= 0f ? "frame" : (1f / interval).ToString("F0") + "hz")}";
        Write(tone, mixerPath, 1f);
        if (!tone.isPlaying)
        {
            tone.Play();
        }
        yield return new WaitForSecondsRealtime(0.3f);

        _capture.Begin(Mathf.RoundToInt(_sampleRate * 1.6f));
        yield return new WaitForSecondsRealtime(0.2f);
        float t0 = Time.realtimeSinceStartup;
        int writes = 0;
        float v = 1f;
        while (v > 0f)
        {
            v = Mathf.Clamp01(1f - (Time.realtimeSinceStartup - t0));
            Write(tone, mixerPath, v);
            writes++;
            if (interval > 0f)
            {
                yield return new WaitForSecondsRealtime(interval);
            }
            else
            {
                yield return null;
            }
        }
        yield return new WaitForSecondsRealtime(0.3f);
        float[] data = _capture.End();
        WriteWav(name, data);

        // Ideal step per write, as % of full amplitude.
        float step = 100f / Mathf.Max(1, writes);
        float[] env = Envelope(data, out int hop);
        int perMs = Mathf.Max(1, Mathf.RoundToInt(_sampleRate / 1000f / hop));
        float steepest = 0f;
        for (int i = perMs; i < env.Length; i++)
        {
            steepest = Mathf.Max(steepest, Mathf.Abs(env[i] - env[i - perMs]));
        }
        float steepestPct = steepest / ToneAmplitude * 100f;
        string applied = steepestPct > 0f ? $"{step / steepestPct:F1} ms" : "—";
        Line($"| {name} | {(mixerPath ? "mixer SetFloat (dB)" : "AudioSource.volume")} | {rate} ({writes}) | {step:F2} % | {steepestPct:F2} % | {applied} |");

        Write(tone, mixerPath, 1f);
        Write(tone, !mixerPath, 1f);
    }

    private void Write(AudioSource tone, bool mixerPath, float linear)
    {
        if (mixerPath)
        {
            _mixer.SetFloat("Track30", linear > 0.0001f ? Mathf.Max(Off, 20f * Mathf.Log10(linear)) : Off);
        }
        else
        {
            tone.volume = linear;
        }
    }
    #endregion

    #region Setup & helpers
    private bool Setup()
    {
        foreach (AudioMixer mixer in Resources.FindObjectsOfTypeAll<AudioMixer>())
        {
            if (mixer.name == "BroAudioMixer")
            {
                _mixer = mixer;
            }
        }
        if (!_mixer)
        {
            Debug.LogError("[OnsetLab] BroAudioMixer isn't loaded; is BroAudio's SoundManager running?");
            return false;
        }

        AudioListener listener = FindAnyObjectByType<AudioListener>();
        if (!listener)
        {
            GameObject go = new GameObject("OnsetLabListener");
            _spawned.Add(go);
            listener = go.AddComponent<AudioListener>();
        }
        _capture = listener.gameObject.AddComponent<LabCapture>();
        _sampleRate = AudioSettings.outputSampleRate;
        _latePlayer = gameObject.AddComponent<LateUpdatePlayer>();

        _impact = BuildClip("LabImpact", 0.2f, ImpactSeconds, ImpactAmplitude);
        _tone = BuildClip("LabTone", 1f, 1f, ToneAmplitude);

        _outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "onset-lab", Application.unityVersion);
        Directory.CreateDirectory(_outDir);
        return true;
    }

    private AudioClip BuildClip(string name, float seconds, float soundingSeconds, float amplitude)
    {
        int count = Mathf.RoundToInt(seconds * _sampleRate);
        int sounding = Mathf.RoundToInt(soundingSeconds * _sampleRate);
        float[] data = new float[count];
        for (int i = 0; i < sounding; i++)
        {
            data[i] = Mathf.Sin(2f * Mathf.PI * ToneFrequency * i / _sampleRate) * amplitude;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, _sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private AudioSource NewSource(string name, AudioMixerGroup group)
    {
        GameObject go = new GameObject("OnsetLab_" + name);
        _spawned.Add(go);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.priority = 0;
        source.outputAudioMixerGroup = group;
        return source;
    }

    private AudioMixerGroup Group(string name)
    {
        foreach (AudioMixerGroup group in _mixer.FindMatchingGroups(name))
        {
            if (group.name == name)
            {
                return group;
            }
        }
        throw new ArgumentException("No mixer group " + name);
    }

    private IEnumerable<string> ReadParams(params string[] names)
    {
        foreach (string n in names)
        {
            yield return _mixer.GetFloat(n, out float v) ? $"{n} {v:F0} dB" : $"{n} ?";
        }
    }

    private static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++)
        {
            yield return null;
        }
    }

    private static int BufferLength()
    {
        AudioSettings.GetDSPBufferSize(out int length, out _);
        return length;
    }

    private static double Energy(float[] data)
    {
        double sum = 0d;
        foreach (float s in data)
        {
            sum += s * s;
        }
        return sum;
    }

    /// <summary>Amplitude envelope: RMS over one tone period, every 8 samples.</summary>
    private float[] Envelope(float[] data, out int hop)
    {
        hop = 8;
        int window = Mathf.RoundToInt(_sampleRate / ToneFrequency);
        int count = Mathf.Max(0, (data.Length - window) / hop);
        float[] env = new float[count];
        for (int i = 0; i < count; i++)
        {
            double sum = 0d;
            int offset = i * hop;
            for (int j = 0; j < window; j++)
            {
                float s = data[offset + j];
                sum += s * s;
            }
            env[i] = (float)Math.Sqrt(2d * sum / window);
        }
        return env;
    }

    private static float Average(float[] values, int from, int to)
    {
        double sum = 0d;
        for (int i = from; i < to; i++)
        {
            sum += values[i];
        }
        return (float)(sum / Mathf.Max(1, to - from));
    }

    private static int FirstCrossing(float[] env, float threshold, bool rising)
    {
        for (int i = 0; i < env.Length; i++)
        {
            if (rising ? env[i] >= threshold : env[i] <= threshold)
            {
                return i;
            }
        }
        return env.Length - 1;
    }

    private static int LastOutside(float[] env, float target, float tolerance)
    {
        for (int i = env.Length - 1; i >= 0; i--)
        {
            if (Mathf.Abs(env[i] - target) > tolerance)
            {
                return i + 1;
            }
        }
        return 0;
    }

    private void Line(string s) => _report.AppendLine(s);

    private void WriteWav(string name, float[] samples)
    {
        string path = Path.Combine(_outDir, name + ".wav");
        using FileStream fs = new FileStream(path, FileMode.Create);
        using BinaryWriter w = new BinaryWriter(fs);
        int bytes = samples.Length * 2;
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + bytes);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(_sampleRate);
        w.Write(_sampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(bytes);
        foreach (float s in samples)
        {
            w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * short.MaxValue), short.MinValue, short.MaxValue));
        }
    }
    #endregion
}

/// <summary>Records channel 0 of the final mix while armed. Lives on the AudioListener's GameObject.</summary>
public class LabCapture : MonoBehaviour
{
    private readonly object _lock = new object();
    private float[] _buffer;
    private int _length;
    private bool _armed;

    public void Begin(int samples)
    {
        lock (_lock)
        {
            _buffer = new float[samples];
            _length = 0;
            _armed = true;
        }
    }

    /// <summary>Samples recorded so far: how far the audio thread has delivered output since Begin.</summary>
    public int Length
    {
        get
        {
            lock (_lock)
            {
                return _length;
            }
        }
    }

    public float[] End()
    {
        lock (_lock)
        {
            _armed = false;
            float[] result = new float[_length];
            Array.Copy(_buffer, result, _length);
            return result;
        }
    }

    private void OnAudioFilterRead(float[] data, int channels)
    {
        lock (_lock)
        {
            if (!_armed)
            {
                return;
            }
            for (int i = 0; i < data.Length && _length < _buffer.Length; i += channels)
            {
                _buffer[_length++] = data[i];
            }
        }
    }
}

/// <summary>Calls Play() on an armed source in LateUpdate, the way BroAudio's SoundManager starts its pending plays.</summary>
public class LateUpdatePlayer : MonoBehaviour
{
    private AudioSource _source;

    public void Arm(AudioSource source) => _source = source;

    private void LateUpdate()
    {
        if (_source)
        {
            _source.Play();
            _source = null;
        }
    }
}
