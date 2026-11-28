using System.Collections;
using System.Reflection;
using Ami.BroAudio;
using Ami.BroAudio.Data;
using UnityEngine;

/// <summary>
/// Listening check for the "transient-heavy SFX is heard only every other time" report. Drop on any GameObject in a
/// scene with an AudioListener and enter Play Mode, then A/B BroAudio against a plain AudioSource that bypasses the
/// mixer. If the recycled track's -80 dB swallows the onset, the BroAudio plays lose their click and only the soft tail
/// remains, on some or all plays; the reference always has it.
/// <para>
/// Leave Sound unset to use a generated clip (a 10ms click and a quiet tail), or assign your own sound plus its
/// AudioClip as Reference Clip.
/// </para>
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class TransientOnsetRepro : MonoBehaviour
{
    private const int SampleRate = 44100;

    [SerializeField] private SoundID _sound;
    [SerializeField] private AudioClip _referenceClip;
    [Tooltip("Longer than the clip, so each play's track is recycled (and muted) before the next play borrows it.")]
    [SerializeField] private float _interval = 0.75f;

    private AudioSource _reference;
    private Coroutine _autoPlay;
    private string _mode = "Idle";
    private int _playCount;

    private void Start()
    {
        if (!_sound.IsValid())
        {
            AudioClip clip = CreateImpactClip();
            _sound = new SoundID(CreateRuntimeEntity(clip));
            _referenceClip = clip;
        }

        _reference = GetComponent<AudioSource>();
        _reference.playOnAwake = false;
        _reference.spatialBlend = 0f;
        _reference.outputAudioMixerGroup = null;
        _reference.clip = _referenceClip;
    }

    private void PlayBroAudio()
    {
        _playCount++;
        BroAudio.Play(_sound);
        Debug.Log($"[TransientOnsetRepro] BroAudio play #{_playCount}");
    }

    private void PlayReference()
    {
        if (_reference.clip)
        {
            _reference.Play();
        }
        else
        {
            Debug.LogWarning("[TransientOnsetRepro] Assign Reference Clip to compare against your own sound.");
        }
    }

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(16f, 16f, 320f, 400f), GUI.skin.box);
        GUILayout.Label($"Sound: {_sound}   Mode: {_mode}   Plays: {_playCount}");
        if (GUILayout.Button("BroAudio.Play once"))
        {
            PlayBroAudio();
        }
        if (GUILayout.Button("Reference (unrouted AudioSource) once"))
        {
            PlayReference();
        }
        if (GUILayout.Button("Auto: BroAudio only"))
        {
            StartAuto("BroAudio only", false);
        }
        if (GUILayout.Button("Auto: BroAudio / Reference alternating"))
        {
            StartAuto("Alternating", true);
        }
        if (GUILayout.Button("Stop auto"))
        {
            StopAuto();
        }
        GUILayout.Label($"Interval: {_interval:F2}s");
        _interval = GUILayout.HorizontalSlider(_interval, 0.1f, 2f);
        GUILayout.EndArea();
    }

    private void StartAuto(string mode, bool alternate)
    {
        StopAuto();
        _mode = mode;
        _autoPlay = StartCoroutine(AutoPlay(alternate));
    }

    private void StopAuto()
    {
        if (_autoPlay != null)
        {
            StopCoroutine(_autoPlay);
            _autoPlay = null;
        }
        _mode = "Idle";
    }

    private IEnumerator AutoPlay(bool alternate)
    {
        bool broAudioTurn = true;
        while (true)
        {
            if (broAudioTurn)
            {
                PlayBroAudio();
            }
            else
            {
                PlayReference();
            }

            broAudioTurn = !alternate || !broAudioTurn;
            yield return new WaitForSeconds(_interval);
        }
    }

    /// <summary>A sharp 10ms noise click followed by a quiet decaying 200Hz tail: losing the onset leaves only the tail.</summary>
    private static AudioClip CreateImpactClip()
    {
        int sampleCount = Mathf.RoundToInt(0.3f * SampleRate);
        int clickSamples = Mathf.RoundToInt(0.01f * SampleRate);
        float[] data = new float[sampleCount];
        System.Random random = new System.Random(0);
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / SampleRate;
            float tail = Mathf.Sin(2f * Mathf.PI * 200f * t) * 0.12f * Mathf.Exp(-t * 12f);
            float click = i < clickSamples ? ((float)random.NextDouble() * 2f - 1f) * 0.9f : 0f;
            data[i] = click + tail;
        }

        AudioClip clip = AudioClip.Create("ImpactClip", sampleCount, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioEntity CreateRuntimeEntity(AudioClip clip)
    {
        BroAudioClip broClip = new BroAudioClip();
        typeof(BroAudioClip)
            .GetField(BroAudioClip.NameOf.AudioClip, BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(broClip, clip);

        AudioEntity entity = AudioEntity.CreateNewInstance(null, "ImpactRepro", BroAudioType.SFX);
        entity.Clips = new[] { broClip };
        return entity;
    }
}
