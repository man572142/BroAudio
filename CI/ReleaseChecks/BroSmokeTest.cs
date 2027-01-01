// Copied into a scratch project's Assets/ by CI/release-check.ps1 and built into the Demo player. Never part of the
// BroAudio package. Inert unless the player is started with -broSmokeTest.
// Must compile on every editor the package supports (2020.3 and up).
using System;
using System.Collections;
using Ami.BroAudio;
using UnityEngine;

public class BroSmokeTest : MonoBehaviour
{
    private const string Tag = "[BroSmokeTest] ";
    private int _errors;
    private string _firstError;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-broSmokeTest") < 0)
        {
            return;
        }

        GameObject go = new GameObject(nameof(BroSmokeTest));
        DontDestroyOnLoad(go);
        go.AddComponent<BroSmokeTest>();
    }

    private void OnEnable() => Application.logMessageReceived += OnLog;
    private void OnDisable() => Application.logMessageReceived -= OnLog;

    private void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
        {
            _errors++;
            if (_firstError == null)
            {
                _firstError = condition;
            }
        }
    }

    private IEnumerator Start()
    {
        // Let the scene's own play-on-enable sounds start first.
        yield return new WaitForSecondsRealtime(2f);

        SoundSource[] sources = FindAll<SoundSource>();
        int started = 0;
        foreach (SoundSource source in sources)
        {
            source.Play();
            if (source.CurrentPlayer != null)
            {
                started++;
            }
        }
        Debug.Log(Tag + $"SoundSource.Play(): {started}/{sources.Length} returned a player");

        yield return new WaitForSecondsRealtime(2f);

        int playing = 0;
        foreach (AudioSource audioSource in FindAll<AudioSource>())
        {
            if (audioSource.isPlaying)
            {
                playing++;
            }
        }
        Debug.Log(Tag + $"AudioSources playing: {playing}");

        BroAudio.SetVolume(BroAudioType.All, 0.5f, 0.5f);
        BroAudio.Pause(BroAudioType.All);
        BroAudio.UnPause(BroAudioType.All);
        BroAudio.Stop(BroAudioType.All, 0.5f);
        yield return new WaitForSecondsRealtime(1.5f);

        bool pass = _errors == 0 && sources.Length > 0 && started > 0;
        string reason = _errors > 0 ? $"{_errors} error(s), first: {_firstError}"
            : sources.Length == 0 ? "no SoundSource in the scene"
            : started == 0 ? "no SoundSource.Play() returned a player"
            : "ok";
        Debug.Log(Tag + (pass ? "RESULT PASS " : "RESULT FAIL ") + reason);
        Application.Quit(pass ? 0 : 1);
    }

    private static T[] FindAll<T>() where T : UnityEngine.Object
    {
#if UNITY_2023_1_OR_NEWER
        return FindObjectsByType<T>(FindObjectsSortMode.None);
#else
        return FindObjectsOfType<T>();
#endif
    }
}
