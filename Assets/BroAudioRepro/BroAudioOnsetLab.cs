using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Ami.BroAudio;
using Ami.BroAudio.Data;
using Ami.BroAudio.Runtime;
using Ami.Extension;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// BroAudio-level onset/fade lab: the public BroAudio API with the shipped routing ("Baseline": level on the mixer
/// track, pooled tracks parked at -80 dB) against the split-volume fix ("Split": level on AudioSource.volume, tracks
/// rest at 0 dB), switched at runtime through <see cref="AudioPlayer.LabSplitVolume"/>.
/// <para>
/// Measure: click "Run all measurements" (or call RunAll); results go to the Console and to
/// Logs/onset-lab/&lt;unity version&gt;/broaudio.md, with a .wav per scenario.
/// Listen: pick a routing, then use the scenario buttons. Keep the scene otherwise silent.
/// </para>
/// </summary>
public class BroAudioOnsetLab : MonoBehaviour
{
    private const float BurstSeconds = 0.01f;
    private const float BurstAmplitude = 0.3f;
    private const float ToneAmplitude = 0.5f;
    private const float ToneFrequency = 1000f;
    private const float FlushSeconds = 0.25f;
    private const int VirtualBlockers = 40;

    public bool IsDone { get; private set; }
    public bool IsBusy { get; private set; }

    private AudioMixer _mixer;
    private LabCapture _capture;
    private int _sampleRate;
    private string _outDir;

    private AudioClip _burst;
    private AudioClip _tone;
    private AudioClip _silence;
    private AudioClip _impact;
    private AudioClip _listenTone;
    private SoundID _burstId;
    private SoundID _toneId;
    private SoundID _impactId;
    private SoundID _listenToneId;
    private AudioSource _reference;
    private double _referenceEnergy;
    private bool _split;
    private string _status = "Idle";

    private readonly List<string> _scenarioOrder = new List<string>();
    private readonly Dictionary<string, string> _scenarioTitles = new Dictionary<string, string>();
    private readonly Dictionary<string, Dictionary<bool, string>> _results = new Dictionary<string, Dictionary<bool, string>>();

    private IEnumerator Start()
    {
        yield return null;
        yield return null;
        foreach (AudioMixer mixer in Resources.FindObjectsOfTypeAll<AudioMixer>())
        {
            if (mixer.name == "BroAudioMixer")
            {
                _mixer = mixer;
            }
        }

        AudioListener listener = FindAnyObjectByType<AudioListener>();
        if (!listener)
        {
            listener = new GameObject("OnsetLabListener").AddComponent<AudioListener>();
        }
        _capture = listener.GetComponent<LabCapture>();
        if (!_capture)
        {
            _capture = listener.gameObject.AddComponent<LabCapture>();
        }
        _sampleRate = AudioSettings.outputSampleRate;
        _outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "onset-lab", Application.unityVersion);
        Directory.CreateDirectory(_outDir);

        _burst = Sine("LabBurst", 0.2f, BurstSeconds, BurstAmplitude, ToneFrequency);
        _tone = Sine("LabTone", 6f, 6f, ToneAmplitude, ToneFrequency);
        _silence = Sine("LabSilence", 1f, 0f, 0f, ToneFrequency);
        _impact = Impact();
        _listenTone = Sine("LabListenTone", 6f, 6f, 0.3f, 440f);
        _burstId = NewSound("LabBurst", _burst, AudioConstant.DefaultPriority);
        _toneId = NewSound("LabTone", _tone, (int)AudioConstant.LowestPriority);
        _impactId = NewSound("LabImpact", _impact, AudioConstant.DefaultPriority);
        _listenToneId = NewSound("LabListenTone", _listenTone, (int)AudioConstant.LowestPriority);

        GameObject referenceGo = new GameObject("OnsetLab_Reference");
        referenceGo.transform.SetParent(transform);
        _reference = referenceGo.AddComponent<AudioSource>();
        _reference.playOnAwake = false;
        _reference.spatialBlend = 0f;
        ApplyRouting(false);
    }

    /// <summary>Runs every scenario under both routings; for driving from a script.</summary>
    public void RunAll()
    {
        if (!IsBusy)
        {
            StartCoroutine(RunAllRoutine());
        }
    }

    #region Measurements
    private IEnumerator RunAllRoutine()
    {
        IsBusy = true;
        IsDone = false;
        _results.Clear();
        _scenarioOrder.Clear();

        _status = "Measuring reference";
        _reference.clip = _burst;
        _capture.Begin(_sampleRate * 2);
        yield return new WaitForSecondsRealtime(0.05f);
        _reference.Play();
        yield return WaitWhile(() => _reference.isPlaying, 2f);
        yield return new WaitForSecondsRealtime(FlushSeconds);
        _referenceEnergy = LabDsp.Energy(_capture.End());

        foreach (bool split in new[] { false, true })
        {
            ApplyRouting(split);
            yield return new WaitForSecondsRealtime(0.3f);
            _status = "Measuring " + RoutingName(split);

            yield return Onsets("plain", "Plain SFX, played 6× (each recycles before the next)", split, 6, 0f,
                () => BroAudio.Play(_burstId));
            yield return Onsets("quiet", "SetVolume(0.25) chained on Play, 4×", split, 4, -12.04f,
                () => BroAudio.Play(_burstId).SetVolume(0.25f));
            yield return Onsets("boost", "SetVolume(2) chained on Play (+6 dB boost), 4×", split, 4, 6.02f,
                () => BroAudio.Play(_burstId).SetVolume(2f));

            BroAudio.SetEffect(Effect.LowPass(20000f), BroAudioType.SFX);
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Onsets("effect", "Effect-routed: SFX type has LowPass(20 kHz) on, 4×", split, 4, 0f,
                () => BroAudio.Play(_burstId));
            BroAudio.SetEffect(Effect.ResetLowPass(), BroAudioType.SFX);
            yield return new WaitForSecondsRealtime(0.5f);

            yield return Onsets("dominator", "AsDominator() on Play (Dominator tracks), 4×", split, 4, 0f,
                () => Dominate(BroAudio.Play(_burstId)));

            yield return Virtual(split);
            yield return Fade(split, false);
            yield return Fade(split, true);
        }

        ApplyRouting(false);
        string report = BuildReport();
        File.WriteAllText(Path.Combine(_outDir, "broaudio.md"), report);
        Debug.Log("[OnsetLab] BroAudio lab done → " + Path.Combine(_outDir, "broaudio.md") + "\n" + report);
        _status = "Done — see Console / Logs/onset-lab";
        IsBusy = false;
        IsDone = true;
    }

    private IEnumerator Onsets(string key, string title, bool split, int count, float expectedDb, Func<IAudioPlayer> play)
    {
        List<string> values = new List<string>();
        for (int i = 0; i < count; i++)
        {
            _capture.Begin(_sampleRate * 3);
            yield return new WaitForSecondsRealtime(0.05f);
            IAudioPlayer player = play();
            yield return null;
            yield return WaitWhile(() => player.IsActive, 3f);
            yield return new WaitForSecondsRealtime(FlushSeconds);
            float[] data = _capture.End();
            if (i == 1)
            {
                LabDsp.WriteWav(Path.Combine(_outDir, $"ba-{key}-{RoutingName(split)}-play{i}.wav"), data, _sampleRate);
            }
            double db = 10d * Math.Log10(Math.Max(1e-12, LabDsp.Energy(data)) / _referenceEnergy) - expectedDb;
            values.Add(db.ToString("+0.0;-0.0;0.0"));
        }
        Record(key, title, split, string.Join(", ", values) + " dB");
    }

    /// <summary>
    /// A tone at SetVolume(0.5) is forced virtual by higher-priority voices long enough for BroAudio to release its
    /// track, then made audible again so it re-acquires one. Measures the level in the 300 ms after it returns.
    /// </summary>
    private IEnumerator Virtual(bool split)
    {
        const string title = "Virtual track: tone at 0.5 is virtualized (track released), then returns (track re-acquired)";
        IAudioPlayer player = BroAudio.Play(_toneId).SetVolume(0.5f);
        yield return new WaitForSecondsRealtime(0.5f);
        AudioSource target = FindVoice(_tone);

        List<AudioSource> blockers = SpawnBlockers();
        yield return new WaitForSecondsRealtime(1.5f);
        bool wasVirtual = target && target.isVirtual;
        bool released = target && !target.outputAudioMixerGroup;

        _capture.Begin(Mathf.RoundToInt(_sampleRate * 1.5f));
        yield return new WaitForSecondsRealtime(0.2f);
        foreach (AudioSource blocker in blockers)
        {
            blocker.Stop();
        }
        yield return new WaitForSecondsRealtime(0.8f);
        float[] data = _capture.End();
        string group = target && target.outputAudioMixerGroup ? target.outputAudioMixerGroup.name : "none";
        LabDsp.WriteWav(Path.Combine(_outDir, $"ba-virtual-{RoutingName(split)}.wav"), data, _sampleRate);
        foreach (AudioSource blocker in blockers)
        {
            Destroy(blocker.gameObject);
        }
        BroAudio.Stop(_toneId);
        yield return WaitWhile(() => player.IsActive, 2f);

        float expected = ToneAmplitude * 0.5f;
        float[] env = LabDsp.Envelope(data, _sampleRate, ToneFrequency, out int hop);
        int resume = Array.FindIndex(env, e => e > expected * 0.3f);
        string text;
        if (!wasVirtual || !released || resume < 0)
        {
            text = $"setup failed (virtual {wasVirtual}, released {released}, resumed {resume >= 0})";
        }
        else
        {
            int from = resume + Mathf.RoundToInt(0.005f * _sampleRate / hop);
            int to = Mathf.Min(env.Length, resume + Mathf.RoundToInt(0.3f * _sampleRate / hop));
            float min = float.MaxValue, max = 0f;
            for (int i = from; i < to; i++)
            {
                min = Mathf.Min(min, env[i]);
                max = Mathf.Max(max, env[i]);
            }
            text = $"lowest {LabDsp.Db(min / expected):+0.0;-0.0} dB, highest {LabDsp.Db(max / expected):+0.0;-0.0} dB vs expected (track after: {group})";
        }
        Record("virtual", title, split, text);
    }

    /// <summary>A 1 s fade at 10 fps: the steepest 1 ms change shows whether each frame's write lands as a hard step.</summary>
    private IEnumerator Fade(bool split, bool fadeIn)
    {
        string key = fadeIn ? "fade-in" : "fade-out";
        string title = fadeIn ? "Play(id, fadeIn: 1s) at 10 fps" : "SetVolume(0.1, 1s) fade-out at 10 fps";
        int targetFrameRate = Application.targetFrameRate;
        int vSync = QualitySettings.vSyncCount;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 10;
        yield return new WaitForSecondsRealtime(0.3f);

        _capture.Begin(Mathf.RoundToInt(_sampleRate * 2.5f));
        IAudioPlayer player = fadeIn ? BroAudio.Play(_toneId, 1f) : BroAudio.Play(_toneId);
        if (!fadeIn)
        {
            yield return new WaitForSecondsRealtime(0.4f);
            player.SetVolume(0.1f, 1f);
        }
        int frames = 0;
        float start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < 1.3f)
        {
            frames++;
            yield return null;
        }
        float[] data = _capture.End();
        Application.targetFrameRate = targetFrameRate;
        QualitySettings.vSyncCount = vSync;
        LabDsp.WriteWav(Path.Combine(_outDir, $"ba-{key}-{RoutingName(split)}.wav"), data, _sampleRate);
        BroAudio.Stop(_toneId);
        yield return WaitWhile(() => player.IsActive, 2f);

        float steepest = LabDsp.SteepestPerMs(data, _sampleRate, ToneFrequency) / ToneAmplitude * 100f;
        Record(key, title, split, $"steepest {steepest:F2} % of full per 1 ms ({frames / 1.3f:F0} fps measured)");
    }
    #endregion

    #region Listening
    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(16f, 16f, 360f, 560f), GUI.skin.box);
        GUILayout.Label($"Routing: {RoutingName(_split)}   ({_status})");
        GUI.enabled = !IsBusy;
        if (GUILayout.Button(_split ? "Switch to Baseline (level on mixer, park -80)" : "Switch to Split (level on AudioSource, park 0 dB)"))
        {
            ApplyRouting(!_split);
        }
        GUILayout.Space(6f);
        Listen("Reference (unrouted AudioSource) ×4", ReferenceRepeat());
        Listen("Plain ×4", Repeat(() => BroAudio.Play(_impactId)));
        Listen("Quiet: SetVolume(0.25) ×4", Repeat(() => BroAudio.Play(_impactId).SetVolume(0.25f)));
        Listen("Boost: SetVolume(2) ×4", Repeat(() => BroAudio.Play(_impactId).SetVolume(2f)));
        Listen("Effect-routed (LowPass 20 kHz) ×4", EffectRepeat());
        Listen("Dominator ×4", Repeat(() => Dominate(BroAudio.Play(_impactId))));
        Listen("Virtual track: drop and return", VirtualListen());
        Listen("Fade out over 1 s at 10 fps", FadeListen(false));
        Listen("Fade in over 1 s at 10 fps", FadeListen(true));
        GUILayout.Space(6f);
        if (GUILayout.Button("Run all measurements (≈1 min)"))
        {
            RunAll();
        }
        GUI.enabled = true;
        GUILayout.EndArea();
    }

    private void Listen(string label, IEnumerator routine)
    {
        if (GUILayout.Button(label))
        {
            StartCoroutine(Busy(label, routine));
        }
    }

    private IEnumerator Busy(string label, IEnumerator routine)
    {
        IsBusy = true;
        _status = label;
        yield return routine;
        _status = "Idle";
        IsBusy = false;
    }

    private IEnumerator Repeat(Func<IAudioPlayer> play)
    {
        for (int i = 0; i < 4; i++)
        {
            play();
            yield return new WaitForSecondsRealtime(0.7f);
        }
    }

    private IEnumerator ReferenceRepeat()
    {
        _reference.clip = _impact;
        for (int i = 0; i < 4; i++)
        {
            _reference.Play();
            yield return new WaitForSecondsRealtime(0.7f);
        }
    }

    private IEnumerator EffectRepeat()
    {
        BroAudio.SetEffect(Effect.LowPass(20000f), BroAudioType.SFX);
        yield return new WaitForSecondsRealtime(0.3f);
        yield return Repeat(() => BroAudio.Play(_impactId));
        BroAudio.SetEffect(Effect.ResetLowPass(), BroAudioType.SFX);
        yield return new WaitForSecondsRealtime(0.5f);
    }

    private IEnumerator VirtualListen()
    {
        IAudioPlayer player = BroAudio.Play(_listenToneId).SetVolume(0.5f);
        yield return new WaitForSecondsRealtime(1f);
        List<AudioSource> blockers = SpawnBlockers();
        yield return new WaitForSecondsRealtime(1.5f);
        foreach (AudioSource blocker in blockers)
        {
            blocker.Stop();
            Destroy(blocker.gameObject);
        }
        yield return new WaitForSecondsRealtime(1.5f);
        BroAudio.Stop(_listenToneId);
        yield return WaitWhile(() => player.IsActive, 2f);
    }

    private IEnumerator FadeListen(bool fadeIn)
    {
        int targetFrameRate = Application.targetFrameRate;
        int vSync = QualitySettings.vSyncCount;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 10;
        IAudioPlayer player = fadeIn ? BroAudio.Play(_listenToneId, 1f) : BroAudio.Play(_listenToneId);
        if (!fadeIn)
        {
            yield return new WaitForSecondsRealtime(0.8f);
            player.SetVolume(0.05f, 1f);
        }
        yield return new WaitForSecondsRealtime(1.8f);
        Application.targetFrameRate = targetFrameRate;
        QualitySettings.vSyncCount = vSync;
        BroAudio.Stop(_listenToneId);
        yield return WaitWhile(() => player.IsActive, 2f);
    }
    #endregion

    #region Helpers
    /// <summary>Flips the routing and parks every free track the way that routing's pool keeps them.</summary>
    private void ApplyRouting(bool split)
    {
        _split = split;
        AudioPlayer.LabSplitVolume = split;
        float park = split ? AudioConstant.FullDecibelVolume : AudioConstant.MinDecibelVolume;
        for (int i = 1; i <= 36; i++)
        {
            _mixer.SetFloat("Track" + i, park);
            _mixer.SetFloat("Track" + i + "_Effect", AudioConstant.MinDecibelVolume);
        }
        for (int i = 1; i <= 4; i++)
        {
            _mixer.SetFloat("Dominator" + i, park);
        }
    }

    private static IAudioPlayer Dominate(IAudioPlayer player)
    {
        player.AsDominator();
        return player;
    }

    private static string RoutingName(bool split) => split ? "Split" : "Baseline";

    private void Record(string key, string title, bool split, string value)
    {
        if (!_results.TryGetValue(key, out Dictionary<bool, string> row))
        {
            row = new Dictionary<bool, string>();
            _results[key] = row;
            _scenarioOrder.Add(key);
            _scenarioTitles[key] = title;
        }
        row[split] = value;
    }

    private string BuildReport()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"# BroAudio onset lab — Unity {Application.unityVersion}");
        sb.AppendLine();
        sb.AppendLine("Onset rows: each play's energy vs. the same 10 ms burst unrouted, minus the level asked for. 0 = exact; " +
                      "negative = onset swallowed; positive = onset too loud.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | Baseline (mixer, park -80) | Split (AudioSource, park 0 dB) |");
        sb.AppendLine("|---|---|---|");
        foreach (string key in _scenarioOrder)
        {
            Dictionary<bool, string> row = _results[key];
            row.TryGetValue(false, out string baseline);
            row.TryGetValue(true, out string split);
            sb.AppendLine($"| {_scenarioTitles[key]} | {baseline} | {split} |");
        }
        return sb.ToString();
    }

    private List<AudioSource> SpawnBlockers()
    {
        List<AudioSource> blockers = new List<AudioSource>();
        for (int i = 0; i < VirtualBlockers; i++)
        {
            AudioSource source = new GameObject("OnsetLab_Blocker").AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 0;
            source.loop = true;
            source.clip = _silence;
            source.Play();
            blockers.Add(source);
        }
        return blockers;
    }

    private static AudioSource FindVoice(AudioClip clip)
    {
        foreach (AudioSource source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (source.clip == clip && source.isPlaying)
            {
                return source;
            }
        }
        return null;
    }

    private static IEnumerator WaitWhile(Func<bool> condition, float timeout)
    {
        float start = Time.realtimeSinceStartup;
        while (condition() && Time.realtimeSinceStartup - start < timeout)
        {
            yield return null;
        }
    }

    private static SoundID NewSound(string name, AudioClip clip, int priority)
    {
        BroAudioClip broClip = new BroAudioClip();
        typeof(BroAudioClip).GetField(BroAudioClip.NameOf.AudioClip, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(broClip, clip);
        AudioEntity entity = AudioEntity.CreateNewInstance(null, name, BroAudioType.SFX);
        entity.Clips = new[] { broClip };
        typeof(AudioEntity).GetField("<Priority>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(entity, priority);
        return new SoundID(entity);
    }

    private AudioClip Sine(string name, float seconds, float soundingSeconds, float amplitude, float frequency)
    {
        int count = Mathf.RoundToInt(seconds * _sampleRate);
        int sounding = Mathf.RoundToInt(soundingSeconds * _sampleRate);
        float[] data = new float[count];
        for (int i = 0; i < sounding; i++)
        {
            data[i] = Mathf.Sin(2f * Mathf.PI * frequency * i / _sampleRate) * amplitude;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, _sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>For listening: a sharp 10 ms noise click and a quiet decaying 200 Hz tail. A lost onset leaves only the tail.</summary>
    private AudioClip Impact()
    {
        int count = Mathf.RoundToInt(0.3f * _sampleRate);
        int click = Mathf.RoundToInt(0.01f * _sampleRate);
        float[] data = new float[count];
        System.Random random = new System.Random(0);
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / _sampleRate;
            float tail = Mathf.Sin(2f * Mathf.PI * 200f * t) * 0.12f * Mathf.Exp(-t * 12f);
            data[i] = (i < click ? ((float)random.NextDouble() * 2f - 1f) * 0.6f : 0f) + tail;
        }
        AudioClip clip = AudioClip.Create("LabImpact", count, 1, _sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
    #endregion
}

/// <summary>Signal measurements shared by the onset labs.</summary>
public static class LabDsp
{
    public static double Energy(float[] data)
    {
        double sum = 0d;
        foreach (float s in data)
        {
            sum += s * s;
        }
        return sum;
    }

    public static float Db(float ratio) => ratio > 0f ? 20f * Mathf.Log10(ratio) : -999f;

    /// <summary>Amplitude envelope: RMS over one period of the tone, every 8 samples.</summary>
    public static float[] Envelope(float[] data, int sampleRate, float frequency, out int hop)
    {
        hop = 8;
        int window = Mathf.RoundToInt(sampleRate / frequency);
        int count = Mathf.Max(0, (data.Length - window) / hop);
        float[] env = new float[count];
        for (int i = 0; i < count; i++)
        {
            double sum = 0d;
            for (int j = 0; j < window; j++)
            {
                float s = data[i * hop + j];
                sum += s * s;
            }
            env[i] = (float)Math.Sqrt(2d * sum / window);
        }
        return env;
    }

    /// <summary>The largest envelope change across any 1 ms.</summary>
    public static float SteepestPerMs(float[] data, int sampleRate, float frequency)
    {
        float[] env = Envelope(data, sampleRate, frequency, out int hop);
        int perMs = Mathf.Max(1, Mathf.RoundToInt(sampleRate / 1000f / hop));
        float steepest = 0f;
        for (int i = perMs; i < env.Length; i++)
        {
            steepest = Mathf.Max(steepest, Mathf.Abs(env[i] - env[i - perMs]));
        }
        return steepest;
    }

    public static void WriteWav(string path, float[] samples, int sampleRate)
    {
        using FileStream fs = new FileStream(path, FileMode.Create);
        using BinaryWriter w = new BinaryWriter(fs);
        int bytes = samples.Length * 2;
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + bytes);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(sampleRate);
        w.Write(sampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(bytes);
        foreach (float s in samples)
        {
            w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * short.MaxValue), short.MinValue, short.MaxValue));
        }
    }
}
