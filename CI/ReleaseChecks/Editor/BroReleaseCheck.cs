// Copied into a scratch project's Assets/ by CI/release-check.ps1. Never part of the BroAudio package.
// Must compile on every editor the package supports (2020.3 and up), so it sticks to C# 8 and old Editor APIs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ami.BroAudio;
using Ami.BroAudio.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BroReleaseCheck
{
    private const string Tag = "[BroReleaseCheck] ";
    private const double SettleTimeoutSeconds = 300;

    private static string _expectedVersion;
    private static bool _expectUpgrade;
    private static double _startTime;

    // Unity.exe -batchmode -projectPath <p> -executeMethod BroReleaseCheck.VerifyImport -broExpectedVersion 3.3.1
    // No -quit: BroAudio finishes its own setup (and any upgrade) asynchronously after the Editor loads, so this
    // waits for the version file to reach the expected version, then runs the checks and exits with 0 or 1.
    public static void VerifyImport() => StartVerify(expectUpgrade: false);

    // Same, for a project that had an older BroAudio before the new package went in.
    public static void VerifyUpgrade() => StartVerify(expectUpgrade: true);

    // Unity.exe -batchmode -quit -projectPath <p> -buildTarget Win64 -executeMethod BroReleaseCheck.BuildPlayer -broBuildPath <exe>
    public static void BuildPlayer()
    {
        string outputPath = Arg("-broBuildPath");
        if (string.IsNullOrEmpty(outputPath))
        {
            throw new Exception(Tag + "-broBuildPath is required");
        }

        string[] scenes = FindDemoScenes().Where(x => !x.EndsWith("_URP.unity", StringComparison.OrdinalIgnoreCase)).Take(1).ToArray();
        if (scenes.Length == 0)
        {
            throw new Exception(Tag + "No Demo scene found under Assets/BroAudio to build.");
        }

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log(Tag + $"Build {report.summary.result}: {scenes[0]} -> {outputPath}, {report.summary.totalErrors} errors");
        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new Exception(Tag + "Build failed: " + report.summary.result);
        }
    }

    private static void StartVerify(bool expectUpgrade)
    {
        _expectedVersion = Arg("-broExpectedVersion");
        _expectUpgrade = expectUpgrade;
        _startTime = EditorApplication.timeSinceStartup;

        if (string.IsNullOrEmpty(_expectedVersion))
        {
            Finish(new List<string> { "-broExpectedVersion is required" });
            return;
        }

        // In a live Editor, importing BroAudio triggers this from AssetPostprocessorEditor and it finishes a moment
        // later (async Resources load). A batchmode -importPackage -quit exits before that, so nothing was generated
        // or upgraded yet: run the same entry point here. It is a no-op when the user data is already current.
        Debug.Log(Tag + "Running BroUserDataGenerator.CheckAndGenerateUserData()");
        BroUserDataGenerator.CheckAndGenerateUserData();

        EditorApplication.update += WaitForSettle;
    }

    private static void WaitForSettle()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            return;
        }

        string fileVersion = ReadVersionFile();
        bool timedOut = EditorApplication.timeSinceStartup - _startTime > SettleTimeoutSeconds;
        if (fileVersion != _expectedVersion && !timedOut)
        {
            return;
        }

        EditorApplication.update -= WaitForSettle;

        List<string> failures = new List<string>();
        try
        {
            RunChecks(fileVersion, failures);
        }
        catch (Exception e)
        {
            failures.Add("Check threw: " + e);
        }
        Finish(failures);
    }

    private static void RunChecks(string fileVersion, List<string> failures)
    {
        if (BroVersion.CodeBaseVersion != _expectedVersion)
        {
            failures.Add($"BroVersion.CodeBaseVersion is {BroVersion.CodeBaseVersion}, expected {_expectedVersion}");
        }

        if (fileVersion != _expectedVersion)
        {
            failures.Add($"The BroAudioVersion file says {fileVersion ?? "<missing>"}, expected {_expectedVersion}" +
                (_expectUpgrade ? " (BroUpdater did not finish the upgrade)" : ""));
        }

        if (!Resources.Load("SoundManager"))
        {
            failures.Add("Resources/SoundManager prefab did not load");
        }

        int audioAssetCount = AssetDatabase.FindAssets("t:AudioAsset").Length;
        Debug.Log(Tag + $"AudioAsset libraries found: {audioAssetCount}");
        if (audioAssetCount == 0)
        {
            failures.Add("No AudioAsset library found (the Demo library should be there)");
        }

        CheckDemoSoundIDs(failures);
    }

    // Every SoundSource in the Demo scenes must point at an entity. After a 2.x -> 3.x upgrade this is what tells
    // whether the SoundID upgrader ran: unconverted ids leave the entity reference empty.
    private static void CheckDemoSoundIDs(List<string> failures)
    {
        string scenePath = FindDemoScenes().FirstOrDefault(x => !x.EndsWith("_URP.unity", StringComparison.OrdinalIgnoreCase));
        if (scenePath == null)
        {
            failures.Add("No Demo scene found under Assets/BroAudio");
            return;
        }

        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        SoundSource[] sources = Resources.FindObjectsOfTypeAll<SoundSource>().Where(x => x.gameObject.scene.IsValid()).ToArray();
        int resolved = 0;
        List<string> unresolved = new List<string>();
        foreach (SoundSource source in sources)
        {
            SerializedProperty entity = new SerializedObject(source).FindProperty(SoundSource.NameOf.SoundID + "._entity");
            if (entity != null && entity.objectReferenceValue)
            {
                resolved++;
            }
            else
            {
                unresolved.Add(source.name);
            }
        }

        Debug.Log(Tag + $"{scenePath}: {resolved}/{sources.Length} SoundSources resolve to an entity");
        if (sources.Length == 0)
        {
            failures.Add($"{scenePath} has no SoundSource to check");
        }
        else if (unresolved.Count > 0)
        {
            failures.Add($"{unresolved.Count} SoundSource(s) in {scenePath} have no entity: {string.Join(", ", unresolved.Take(10))}");
        }
    }

    private static IEnumerable<string> FindDemoScenes()
    {
        return AssetDatabase.FindAssets("Demo t:Scene", new[] { "Assets/BroAudio" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(x => Path.GetFileNameWithoutExtension(x).StartsWith("Demo", StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Length);
    }

    private static string ReadVersionFile()
    {
        string guid = AssetDatabase.FindAssets(Path.GetFileNameWithoutExtension(BroVersion.VersionFileName)).FirstOrDefault();
        if (guid == null)
        {
            return null;
        }
        string path = AssetDatabase.GUIDToAssetPath(guid);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    private static void Finish(List<string> failures)
    {
        foreach (string failure in failures)
        {
            Debug.LogError(Tag + "FAIL " + failure);
        }
        Debug.Log(Tag + (failures.Count == 0 ? "RESULT PASS" : $"RESULT FAIL ({failures.Count})"));
        EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
    }

    private static string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name)
            {
                return args[i + 1];
            }
        }
        return null;
    }
}
