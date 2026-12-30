using System;
using System.IO;
using System.Linq;
using Ami.BroAudio;
using Ami.BroAudio.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Creates the sounds and the scene of the show-me demo. The sounds are stored the way the Library Manager stores them:
/// entities that belong to an AudioAsset, so the default playback group applies to them.
/// </summary>
public static class ShowMeSetup
{
    public const string ScenePath = Root + "/ShowMe.unity";

    private const string Root = "Assets/ShowMe/Generated";
    private const string LibraryPath = Root + "/ShowMe.asset";
    private const int SampleRate = 48000;

    [MenuItem("Tools/Show Me/Build Demo")]
    private static void BuildFromMenu()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Build();
        }
    }

    [MenuItem("Tools/Show Me/Record Every Case")]
    private static void RecordFromMenu() => ShowMe.Instance.Record($"Logs/show-me/rec/{Application.unityVersion}");

    [MenuItem("Tools/Show Me/Record Every Case", true)]
    private static bool CanRecord() => ShowMe.Instance && !ShowMe.Instance.IsRecording;

    /// <summary>"built" or what went wrong. Null until <see cref="TryBuild"/> is done.</summary>
    public static string BuildResult { get; private set; }

    /// <summary>For the CLI, which stops waiting before a long call is done, but can ask for <see cref="BuildResult"/> later.</summary>
    public static void TryBuild()
    {
        BuildResult = null;
        try
        {
            BuildResult = EditorApplication.isPlaying ? "in Play Mode"
                : EditorSceneManager.GetActiveScene().isDirty ? "the open scene has unsaved changes"
                : Build();
        }
        catch (Exception exception)
        {
            BuildResult = exception.ToString();
        }
    }

    private static string Build()
    {
        AssetDatabase.DeleteAsset(Root);
        Directory.CreateDirectory(Root);
        AssetDatabase.Refresh();

        AudioAsset library = ScriptableObject.CreateInstance<AudioAsset>();
        library.AssetName = "ShowMe";
        AssetDatabase.CreateAsset(library, LibraryPath);
        ShowMe.SoundSpec[] specs = ShowMe.DefineSounds();
        foreach (ShowMe.SoundSpec spec in specs.Where(spec => spec.ExistingEntity == null))
        {
            CreateClip(spec);
        }

        // A new scene unloads unused assets, so the entities are made after it.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        library = AssetDatabase.LoadAssetAtPath<AudioAsset>(LibraryPath);
        var listener = new GameObject("Show Me", typeof(Camera), typeof(AudioListener));
        Camera camera = listener.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(38, 42, 54, 255);
        listener.AddComponent<ShowMe>().Sounds = specs.Select(spec => CreateSound(library, spec)).ToArray();

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(listener.scene, ScenePath);
        Debug.Log("[Show me] Demo ready. Enter Play Mode and pick a case.");
        return "built";
    }

    private static ShowMe.NamedSound CreateSound(AudioAsset library, ShowMe.SoundSpec spec)
    {
        AudioEntity entity = spec.ExistingEntity == null
            ? CreateEntity(library, spec)
            : AssetDatabase.LoadAssetAtPath<AudioEntity>(spec.ExistingEntity);
        if (!entity)
        {
            throw new FileNotFoundException($"No AudioEntity at {spec.ExistingEntity}");
        }

        return new ShowMe.NamedSound
        {
            Name = spec.Name,
            ID = new SoundID(entity),
            Clip = FirstClip(new SerializedObject(entity)).objectReferenceValue as AudioClip,
        };
    }

    private static AudioEntity CreateEntity(AudioAsset library, ShowMe.SoundSpec spec)
    {
        AudioEntity entity = AudioEntity.CreateNewInstance(library, spec.Name, spec.Type);
        var serialized = new SerializedObject(entity);
        serialized.FindProperty("<Loop>k__BackingField").boolValue = spec.Loop;
        serialized.FindProperty(nameof(AudioEntity.Clips)).arraySize = 1;
        SerializedProperty clip = serialized.FindProperty(nameof(AudioEntity.Clips)).GetArrayElementAtIndex(0);
        FirstClip(serialized).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath(spec.Name));
        clip.FindPropertyRelative(nameof(BroAudioClip.Volume)).floatValue = 1f;
        clip.FindPropertyRelative(nameof(BroAudioClip.FadeIn)).floatValue = spec.FadeIn;
        clip.FindPropertyRelative(nameof(BroAudioClip.FadeOut)).floatValue = spec.FadeOut;
        spec.Configure?.Invoke(serialized);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(entity, $"{Root}/{spec.Name}.asset");
        return entity;
    }

    private static SerializedProperty FirstClip(SerializedObject entity)
        => entity.FindProperty(nameof(AudioEntity.Clips)).GetArrayElementAtIndex(0).FindPropertyRelative(BroAudioClip.NameOf.AudioClip);

    private static string ClipPath(string name) => $"{Root}/{name}.wav";

    private static void CreateClip(ShowMe.SoundSpec spec)
    {
        const int HeaderBytes = 36;
        string path = ClipPath(spec.Name);
        int count = Mathf.RoundToInt(spec.Seconds * SampleRate);
        int dataBytes = count * sizeof(short);
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write("RIFF".ToCharArray());
            writer.Write(HeaderBytes + dataBytes);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * sizeof(short));
            writer.Write((short)sizeof(short));
            writer.Write((short)16);
            writer.Write("data".ToCharArray());
            writer.Write(dataBytes);
            for (int i = 0; i < count; i++)
            {
                writer.Write((short)(Mathf.Clamp(spec.Wave(i / (float)SampleRate), -1f, 1f) * ShowMe.ClipPeak * short.MaxValue));
            }
        }

        AssetDatabase.ImportAsset(path);
        // Uncompressed, so that the encoder doesn't soften the attacks.
        var importer = (AudioImporter)AssetImporter.GetAtPath(path);
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.compressionFormat = AudioCompressionFormat.PCM;
        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        importer.defaultSampleSettings = settings;
        importer.SaveAndReimport();
    }
}
