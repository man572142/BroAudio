#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Ami.BroAudio;
using UnityEngine;

/// <summary>
/// The engine of the show-me demo: runs the cases of ShowMeCases.cs, records what the listener hears, draws and measures it.
/// Lives on the AudioListener's GameObject, where OnAudioFilterRead receives the final mix.
/// </summary>
[RequireComponent(typeof(AudioListener))]
public partial class ShowMe : MonoBehaviour
{
    /// <summary>The peak of every generated sound. The headroom keeps boosted and layered sounds from clipping.</summary>
    public const float ClipPeak = 0.3f;
    /// <summary>Unity's centre pan takes 3 dB off a mono clip in each channel.</summary>
    private const float CentrePan = 0.7071f;
    private const float FullLevel = ClipPeak * CentrePan;
    private const string LogTag = "[Show me] ";
    private const int WaveformWidth = 860;
    private const int WaveformHeight = 110;

    [Serializable]
    public struct NamedSound
    {
        public string Name;
        public SoundID ID;
        public AudioClip Clip;
    }

    /// <summary>A sound for the demo. Give it either a <see cref="Wave"/> or an <see cref="ExistingEntity"/>.</summary>
    public class SoundSpec
    {
        public string Name;
        public BroAudioType Type = BroAudioType.SFX;
        /// <summary>The sample at a time in seconds, from -1 to 1.</summary>
        public Func<float, float> Wave;
        public float Seconds = 1f;
        public bool Loop;
        public float FadeIn;
        public float FadeOut;
        /// <summary>The asset path of an AudioEntity to use as it is.</summary>
        public string ExistingEntity;
        /// <summary>Sets any other authored field of the generated entity.</summary>
        public Action<UnityEditor.SerializedObject> Configure;
    }

    private class Case
    {
        public string Title;
        public string When;
        /// <summary>What to hear. A case without it is a visual one: no waveform and no recording.</summary>
        public string Listen;
        /// <summary>What to see.</summary>
        public string Look;
        public string Why;
        public string Status;
        /// <summary>How many times to record it. Raise it when the result differs between plays.</summary>
        public int Takes = 1;
        public Run[] Runs;
        /// <summary>Gets the recording from <see cref="MeasureFromHere"/> on, or all of it.</summary>
        public Func<float[], Measurement> Measure;
        /// <summary>Optional live text, such as a property the issue is about.</summary>
        public Func<string> State;

        public bool HasSound => Listen != null;
    }

    private class Run
    {
        public string Name;
        /// <summary>The public API calls that <see cref="Play"/> makes, as shown to the reader.</summary>
        public string Code;
        /// <summary>False for the reference, which has to behave correctly.</summary>
        public bool IsIssue;
        public Func<IEnumerator> Play;

        public float[] Samples;
        public Mark[] Marks;
        public Measurement Result;
        public Texture2D Waveform;
    }

    private readonly struct Measurement
    {
        public readonly string Text;
        /// <summary>Orders the takes, so that the middle one can be shown as the typical one.</summary>
        public readonly float Score;

        public Measurement(string text, float score = 0f)
        {
            Text = text;
            Score = score;
        }
    }

    #region Recording file format, read by pack.js
#pragma warning disable IDE1006 // The names are the JSON keys.
    [Serializable]
    private struct Mark
    {
        public string label;
        public float at;
        /// <summary>Zero marks a moment. Anything longer marks the part where the fault is.</summary>
        public float seconds;
    }

    [Serializable]
    private struct TakeInfo
    {
        public string result;
        public float score;
        public Mark[] marks;
    }

    [Serializable]
    private struct RunInfo
    {
        public string name;
        public string code;
        public bool isIssue;
        public List<TakeInfo> takes;
    }

    [Serializable]
    private struct CaseInfo
    {
        public string title;
        public string when;
        public string listen;
        public string look;
        public string why;
        public string status;
        public RunInfo[] runs;
    }

    [Serializable]
    private struct Manifest
    {
        public string title;
        public string unity;
        public int frameRate;
        public int sampleRate;
        public int bufferSize;
        public float fullLevel;
        public CaseInfo[] cases;
    }
#pragma warning restore IDE1006
    #endregion

    [Header("Filled in by Tools > Show Me > Build Demo")]
    public NamedSound[] Sounds;

    private readonly List<float> _heard = new List<float>();
    private readonly List<Mark> _marks = new List<Mark>();
    private readonly List<string> _exceptions = new List<string>();
    private Case[] _cases;
    private AudioSource _replay;
    private Vector2 _listScroll;
    private Vector2 _caseScroll;
    private int _selected;
    private Run _playing;
    private Run _replaying;
    private bool _isRunning;
    private int _measureFrom;
    private int _frameRate = 60;
    private int _sampleRate;
    private int _originalVSync;
    private int _originalFrameRate;
    private bool _originalRunInBackground;

    public static ShowMe Instance { get; private set; }
    public bool IsRecording { get; private set; }

    #region For the cases
    private SoundID Sound(string name) => Find(name).ID;

    private static WaitForSecondsRealtime Wait(float seconds) => new WaitForSecondsRealtime(seconds);

    /// <summary>Drops what was heard so far. Call it after the setup of a run, right before the part worth hearing.</summary>
    private void StartRecording()
    {
        TakeRecording();
        _marks.Clear();
        _measureFrom = 0;
    }

    /// <summary>What was recorded before this stays audible, but isn't measured.</summary>
    private void MeasureFromHere() => _measureFrom = HeardCount();

    /// <summary>Marks a moment on the waveform, such as an API call.</summary>
    private void MarkMoment(string label) => MarkFault(label, 0f);

    /// <summary>Marks the part of the waveform to compare, from now on.</summary>
    private void MarkFault(string label, float seconds)
        => _marks.Add(new Mark { label = label, at = HeardCount() / (float)_sampleRate, seconds = seconds });

    private NamedSound Find(string name)
    {
        foreach (NamedSound sound in Sounds)
        {
            if (sound.Name == name)
            {
                return sound;
            }
        }
        throw new ArgumentException($"No sound named {name}. Add it to DefineSounds() and rebuild the demo.");
    }
    #endregion

    #region Measuring
    private static string Percent(float level) => $"{level / FullLevel * 100f:F0}%";

    private static string Db(float db) => $"{db:+0.0;-0.0;0.0} dB";

    private static float ToDb(float ratio) => 20f * Mathf.Log10(Mathf.Max(ratio, 1e-5f));

    private float Peak(float[] samples, float seconds = float.MaxValue)
    {
        float peak = 0f;
        for (int i = 0; i < samples.Length && i < seconds * _sampleRate; i++)
        {
            peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
        }
        return peak;
    }

    /// <summary>When the first sound is heard, in seconds, or -1 for silence.</summary>
    private float Onset(float[] samples)
    {
        int first = Array.FindIndex(samples, sample => Mathf.Abs(sample) > FullLevel * 0.01f);
        return first < 0 ? -1f : first / (float)_sampleRate;
    }

    /// <summary>
    /// The loudness of one frequency against what the first seconds of the sound's own clip hold. Don't compare with
    /// another run instead: a run that has the fault too makes this one look right.
    /// </summary>
    private float DbAgainstClip(string sound, float frequency, float[] samples, float seconds = float.MaxValue)
    {
        AudioClip clip = Find(sound).Clip;
        var data = new float[clip.samples * clip.channels];
        clip.GetData(data, 0);
        float gain = clip.channels == 1 ? CentrePan : 1f;
        var left = new float[(int)Mathf.Min(clip.samples, seconds * clip.frequency)];
        for (int i = 0; i < left.Length; i++)
        {
            left[i] = data[i * clip.channels] * gain;
        }
        return ToDb(LevelOf(frequency, samples, _sampleRate) / Mathf.Max(LevelOf(frequency, left, clip.frequency), 1e-9f));
    }

    /// <summary>How much of one frequency the samples hold. Doesn't depend on the sample rate.</summary>
    private static float LevelOf(float frequency, float[] samples, int sampleRate, int start = 0, int length = int.MaxValue)
    {
        double re = 0d, im = 0d;
        double step = 2d * Math.PI * frequency / sampleRate;
        int end = (int)Math.Min(samples.Length, (long)start + length);
        for (int i = Math.Max(0, start); i < end; i++)
        {
            re += samples[i] * Math.Cos(step * i);
            im += samples[i] * Math.Sin(step * i);
        }
        return (float)(Math.Sqrt((re * re) + (im * im)) / sampleRate);
    }
    #endregion

    #region Waves
    private static float Sine(float frequency, float time) => Mathf.Sin(2f * Mathf.PI * (frequency * time % 1f));

    /// <summary>A sharp 10 ms attack, then a quiet tail that stays audible when the attack is lost.</summary>
    private static float HitWave(float frequency, float time)
    {
        const float AttackSeconds = 0.01f;
        return time < AttackSeconds
            ? Sine(frequency, time)
            : Sine(200f, time) * 0.15f * Mathf.Exp(-(time - AttackSeconds) * 25f);
    }

    /// <summary>A steady 220 Hz organ tone. It peaks at the full level in every cycle, so any few milliseconds show its level.</summary>
    private static float OrganWave(float time)
    {
        const float PeakOfTheSum = 1.3876f;
        return (Sine(220f, time) + (Sine(440f, time) * 0.5f) + (Sine(660f, time) * 0.25f)) / PeakOfTheSum;
    }
    #endregion

    #region Running
    private void Awake()
    {
        Instance = this;
        _originalVSync = QualitySettings.vSyncCount;
        _originalFrameRate = Application.targetFrameRate;
        _originalRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        _sampleRate = AudioSettings.outputSampleRate;
        _replay = new GameObject("Replay").AddComponent<AudioSource>();
        _replay.playOnAwake = false;
        _cases = DefineCases();
    }

    private void OnEnable() => Application.logMessageReceived += OnLog;

    private void OnDisable()
    {
        Application.logMessageReceived -= OnLog;
        // The Editor keeps these after Play Mode.
        QualitySettings.vSyncCount = _originalVSync;
        Application.targetFrameRate = _originalFrameRate;
        Application.runInBackground = _originalRunInBackground;
    }

    private void OnLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Exception)
        {
            _exceptions.Add(message.Split(':')[0]);
        }
    }

    /// <summary>Records every take of every case for pack.js. The manifest is written last, so its presence means done.</summary>
    public void Record(string folder)
    {
        if (!_isRunning)
        {
            StartCoroutine(RecordAll(folder));
        }
    }

    private void Play(IEnumerable<(Case, Run)> runs)
    {
        if (!_isRunning)
        {
            StartCoroutine(PlayAll(runs.ToArray()));
        }
    }

    private static IEnumerable<(Case, Run)> RunsOf(Case item) => item.Runs.Select(run => (item, run));

    private IEnumerator PlayAll((Case, Run)[] runs)
    {
        _isRunning = true;
        foreach ((Case item, Run run) in runs)
        {
            yield return PlayRun(item, run);
        }
        yield return ResetBetweenRuns();
        _isRunning = false;
    }

    private IEnumerator RecordAll(string folder)
    {
        IsRecording = true;
        _isRunning = true;
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
        Directory.CreateDirectory(folder);

        var infos = new CaseInfo[_cases.Length];
        for (int c = 0; c < _cases.Length; c++)
        {
            Case item = _cases[c];
            infos[c] = new CaseInfo
            {
                title = item.Title, when = item.When, listen = item.Listen, look = item.Look, why = item.Why, status = item.Status,
                runs = item.Runs.Select(run => new RunInfo { name = run.Name, code = run.Code, isIssue = run.IsIssue, takes = new List<TakeInfo>() }).ToArray(),
            };
            for (int take = 0; take < item.Takes; take++)
            {
                for (int r = 0; r < item.Runs.Length; r++)
                {
                    Run run = item.Runs[r];
                    yield return PlayRun(item, run);
                    infos[c].runs[r].takes.Add(new TakeInfo { result = run.Result.Text, score = run.Result.Score, marks = run.Marks });
                    if (item.HasSound)
                    {
                        var bytes = new byte[run.Samples.Length * sizeof(float)];
                        Buffer.BlockCopy(run.Samples, 0, bytes, 0, bytes.Length);
                        File.WriteAllBytes(Path.Combine(folder, $"{c + 1}-{r}-{take}.f32"), bytes);
                    }
                }
            }
        }
        yield return ResetBetweenRuns();
        _isRunning = false;
        for (_selected = 0; _selected < _cases.Length; _selected++)
        {
            yield return Wait(0.2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"demo-{_selected + 1}.png"));
            yield return Wait(0.2f);
        }
        _selected = 0;

        AudioSettings.GetDSPBufferSize(out int bufferSize, out _);
        var manifest = new Manifest
        {
            title = DemoTitle, unity = Application.unityVersion, frameRate = _frameRate, sampleRate = _sampleRate, bufferSize = bufferSize,
            fullLevel = FullLevel, cases = infos,
        };
        File.WriteAllText(Path.Combine(folder, "manifest.json"), JsonUtility.ToJson(manifest, true));
        Debug.Log(LogTag + $"Recorded to {folder}\n{GetReport()}");
        IsRecording = false;
    }

    private IEnumerator PlayRun(Case item, Run run)
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = _frameRate;
        _replay.Stop();
        _selected = Array.IndexOf(_cases, item);
        yield return ResetBetweenRuns();
        _exceptions.Clear();
        StartRecording();
        _playing = run;
        yield return Guarded(run.Play());
        run.Samples = TakeRecording();
        run.Marks = _marks.ToArray();
        _playing = null;

        Measurement result = item.Measure(run.Samples.Skip(_measureFrom).ToArray());
        string thrown = _exceptions.Count > 0 ? $", threw {string.Join(", ", _exceptions.Distinct())}" : string.Empty;
        run.Result = new Measurement(result.Text + thrown, result.Score);
        if (item.HasSound)
        {
            DrawWaveforms(item);
        }
        Debug.Log(LogTag + $"{item.Title} | {run.Name}: {run.Result.Text}");
    }

    /// <summary>An exception from the API is part of the result, and must not end the demo.</summary>
    private static IEnumerator Guarded(IEnumerator steps)
    {
        while (true)
        {
            try
            {
                if (!steps.MoveNext())
                {
                    yield break;
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                yield break;
            }
            yield return steps.Current;
        }
    }

    /// <summary>A run that changes anything else has to put it back itself.</summary>
    private static IEnumerator ResetBetweenRuns()
    {
        BroAudio.Stop(BroAudioType.All, 0f);
        BroAudio.SetEffect(Effect.ResetLowPass(), BroAudioType.All);
        BroAudio.SetEffect(Effect.ResetHighPass(), BroAudioType.All);
        yield return Wait(0.6f);
    }

    public string GetReport()
    {
        var report = new StringBuilder($"Unity {Application.unityVersion}, {_frameRate} fps\n");
        for (int i = 0; i < _cases.Length; i++)
        {
            report.AppendLine($"{i + 1}. {_cases[i].Title}");
            foreach (Run run in _cases[i].Runs)
            {
                report.AppendLine($"    {(run.IsIssue ? "Issue" : "Reference")}, {run.Name}: {run.Result.Text ?? "not run"}");
            }
        }
        return report.ToString();
    }
    #endregion

    #region Listening
    private void OnAudioFilterRead(float[] data, int channels)
    {
        lock (_heard)
        {
            for (int i = 0; i < data.Length; i += channels)
            {
                _heard.Add(data[i]);
            }
        }
    }

    private int HeardCount()
    {
        lock (_heard)
        {
            return _heard.Count;
        }
    }

    private float[] TakeRecording()
    {
        lock (_heard)
        {
            float[] samples = _heard.ToArray();
            _heard.Clear();
            return samples;
        }
    }

    private void Replay(Run run, float speed)
    {
        AudioClip clip = AudioClip.Create(run.Name, run.Samples.Length, 1, _sampleRate, false);
        clip.SetData(run.Samples, 0);
        _replay.clip = clip;
        _replay.pitch = speed;
        // The recording already has the centre pan in it.
        _replay.volume = 1f;
        _replay.Play();
        _replaying = run;
    }
    #endregion

    #region Drawing
    /// <summary>All runs of a case share one scale, so that they can be compared.</summary>
    private void DrawWaveforms(Case item)
    {
        float scale = FullLevel * 2f;
        foreach (Run run in item.Runs.Where(run => run.Samples != null))
        {
            scale = Mathf.Max(scale, Peak(run.Samples));
        }
        foreach (Run run in item.Runs.Where(run => run.Samples != null))
        {
            DrawWaveform(run, scale);
        }
    }

    private void DrawWaveform(Run run, float scale)
    {
        run.Waveform = run.Waveform ? run.Waveform : new Texture2D(WaveformWidth, WaveformHeight, TextureFormat.RGBA32, false);
        var wave = run.IsIssue ? new Color32(255, 122, 92, 255) : new Color32(92, 200, 190, 255);
        var background = new Color32(18, 22, 30, 255);
        var marked = new Color32(58, 62, 78, 255);
        var pixels = new Color32[WaveformWidth * WaveformHeight];
        // Each column covers a cycle of a low tone, so that the outline is the level and not the wave.
        int cycle = _sampleRate / 200;
        for (int x = 0; x < WaveformWidth; x++)
        {
            int from = (int)((long)run.Samples.Length * x / WaveformWidth);
            int to = (int)((long)run.Samples.Length * (x + 1) / WaveformWidth);
            float peak = 0f;
            for (int i = from; i < Mathf.Min(run.Samples.Length, Mathf.Max(to, from + cycle)); i++)
            {
                peak = Mathf.Max(peak, Mathf.Abs(run.Samples[i]));
            }
            bool isMarked = run.Marks.Any(mark => mark.at * _sampleRate < to && (mark.at + mark.seconds) * _sampleRate >= from);
            float half = Mathf.Max(0.5f, Mathf.Clamp01(peak / scale) * WaveformHeight * 0.5f);
            for (int y = 0; y < WaveformHeight; y++)
            {
                bool isInside = Mathf.Abs(y + 0.5f - (WaveformHeight * 0.5f)) <= half;
                pixels[(y * WaveformWidth) + x] = isInside ? wave : isMarked ? marked : background;
            }
        }
        run.Waveform.SetPixels32(pixels);
        run.Waveform.Apply();
    }

    private void OnGUI()
    {
        const float ListWidth = 330f;
        const float DesignWidth = 1280f;
        const float Margin = 14f;
        float scale = Screen.width / DesignWidth;
        float height = (Screen.height / scale) - (Margin * 2f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var title = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, wordWrap = true };
        var body = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true };
        var button = new GUIStyle(GUI.skin.button) { fontSize = 15, wordWrap = true, padding = new RectOffset(10, 10, 7, 7) };
        var listItem = new GUIStyle(button) { alignment = TextAnchor.MiddleLeft };

        GUILayout.BeginArea(new Rect(Margin, Margin, ListWidth, height));
        GUILayout.Label($"<b>{DemoTitle}</b>", body);
        _listScroll = GUILayout.BeginScrollView(_listScroll);
        for (int i = 0; i < _cases.Length; i++)
        {
            GUI.backgroundColor = i == _selected ? new Color(0.45f, 0.75f, 1f) : Color.white;
            if (GUILayout.Button($"{i + 1}. {_cases[i].Title}", listItem, GUILayout.Height(52f)))
            {
                _selected = i;
            }
        }
        GUI.backgroundColor = Color.white;
        GUILayout.EndScrollView();
        GUI.enabled = !_isRunning;
        if (GUILayout.Button("Play every case", button))
        {
            Play(_cases.SelectMany(RunsOf));
        }
        if (GUILayout.Button($"Frame rate: {_frameRate}", button))
        {
            _frameRate = _frameRate == 60 ? 30 : 60;
        }
        GUI.enabled = true;
        GUILayout.Label($"Unity {Application.unityVersion}", body);
        GUILayout.EndArea();

        GUILayout.BeginArea(new Rect(ListWidth + 34f, Margin, DesignWidth - ListWidth - 48f, height));
        _caseScroll = GUILayout.BeginScrollView(_caseScroll);
        Case item = _cases[_selected];
        GUILayout.Label($"{_selected + 1}. {item.Title}", title);
        DrawLine("When", item.When, body);
        DrawLine("Listen for", item.Listen, body);
        DrawLine("Look for", item.Look, body);
        DrawLine("Why", item.Why, body);
        DrawLine("Status", item.Status, body);
        if (item.State != null)
        {
            DrawLine("Now", item.State(), body);
        }
        GUI.enabled = !_isRunning;
        if (GUILayout.Button("Play all runs in a row", button, GUILayout.Width(240f)))
        {
            Play(RunsOf(item));
        }
        GUI.enabled = true;
        foreach (Run run in item.Runs)
        {
            DrawRun(item, run, body, button);
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private static void DrawLine(string label, string text, GUIStyle style)
    {
        if (!string.IsNullOrEmpty(text))
        {
            GUILayout.Label($"<b>{label}:</b> {text}", style);
        }
    }

    private void DrawRun(Case item, Run run, GUIStyle body, GUIStyle button)
    {
        GUILayout.Space(14f);
        string color = run.IsIssue ? "#ff8a70" : "#6fd8cd";
        string state = _playing == run ? "  playing now..." : string.Empty;
        GUILayout.Label($"<color={color}><b>{(run.IsIssue ? "Issue" : "Reference")}: {run.Name}</b></color>{state}", body);
        GUILayout.Label(run.Code, body);

        GUILayout.BeginHorizontal();
        GUI.enabled = !_isRunning;
        if (GUILayout.Button("Play live", button, GUILayout.Width(110f)))
        {
            Play(new[] { (item, run) });
        }
        if (item.HasSound)
        {
            GUI.enabled = !_isRunning && run.Waveform;
            if (GUILayout.Button("Replay", button, GUILayout.Width(110f)))
            {
                Replay(run, 1f);
            }
            if (GUILayout.Button("Replay at 1/4 speed", button, GUILayout.Width(180f)))
            {
                Replay(run, 0.25f);
            }
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        if (run.Waveform)
        {
            Rect area = GUILayoutUtility.GetRect(WaveformWidth, WaveformHeight, GUILayout.ExpandWidth(false));
            GUI.DrawTexture(area, run.Waveform);
            float pixelsPerSecond = area.width * _sampleRate / run.Samples.Length;
            foreach (Mark mark in run.Marks)
            {
                GUI.Label(new Rect(area.x + (mark.at * pixelsPerSecond) + 3f, area.y, 300f, 24f), mark.label, body);
            }
            if (_replaying == run && _replay.isPlaying)
            {
                float x = area.x + (area.width * _replay.timeSamples / run.Samples.Length);
                GUI.DrawTexture(new Rect(x, area.y, 2f, area.height), Texture2D.whiteTexture);
            }
        }
        if (run.Result.Text != null)
        {
            GUILayout.Label($"Measured: {run.Result.Text}", body);
        }
    }
    #endregion
}
#endif
