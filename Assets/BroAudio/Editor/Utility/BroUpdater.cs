using System;
using Ami.BroAudio.Data;
using Ami.BroAudio.Editor;
using UnityEngine.Audio;
using Ami.BroAudio;
using System.IO;
using UnityEditor;
using static Ami.BroAudio.Editor.BroEditorUtility;
using static Ami.BroAudio.Tools.BroName;
using System.Collections.Generic;
using Ami.BroAudio.Tools;
using Ami.BroAudio.Editor.Setting;
using Ami.Extension;
using Ami.Extension.Reflection;
using UnityEngine;

public static class BroUpdater
{
    private const string DemoAudioAssetGUID = "6ae8d9cb032bc1c40a8f7d4bd78c9337";
    private static Version PlaybackGroupFirstReleasedVersion => new Version(2,0,0);
    private static Version AssetBasedSoundIDFirstReleasedVersion => new Version(3,1,0);
    private static Version MixerAutoSuspendOffFirstReleasedVersion => new Version(3,3,1);
    private static Version MixerTracksAtFullVolumeFirstReleasedVersion => new Version(3,3,1);

    private const string MixerEnableSuspendProperty = "m_EnableSuspend";

#pragma warning disable CS0618 // Type or member is obsolete
    public static void Process(AudioMixer mixer, BroAudioData coreData)
#pragma warning restore CS0618 // Type or member is obsolete
    {
        Version targetVersion = Version.Parse(BroVersion.CodeBaseVersion);
        Version currentVersion = BroVersion.Version;

        if(currentVersion >= targetVersion)
        {
            return;
        }

        if (TryLoadResources<RuntimeSetting>(RuntimeSettingPath, out var runtimeSetting))
        {
            bool isDirty = false;
            CreateGlobalPlaybackGroup(ref isDirty, currentVersion, runtimeSetting);

            if (isDirty)
            {
                EditorUtility.SetDirty(runtimeSetting);
            }
        }

        if (TryLoadResources<EditorSetting>(EditorSettingPath, out var editorSetting))
        {
            bool isDirty = false;
            CreateDefaultSpectrumColors(ref isDirty, editorSetting);
            AddPlaybackGroupDrawedProperty(ref isDirty, currentVersion, editorSetting);

            if (isDirty)
            {
                EditorUtility.SetDirty(editorSetting);
            }
        }

        string mixerPath = AssetDatabase.GetAssetPath(mixer);
        string corePath = mixerPath.Remove(mixerPath.LastIndexOf('/'));

        MoveEditorAssets(corePath);
        DisableMixerAutoSuspend(mixer, currentVersion);
        RaiseMutedMixerTracks(mixer, currentVersion);
        RemoveDemoAssetsIfNotExist(corePath, coreData);

        if (BroVersion.Version < AssetBasedSoundIDFirstReleasedVersion)
        {
            EnsureLegacyEntitiesConverted();
            UpgradeSoundIDs();
        }

        BroUserDataGenerator.RefreshInstructionAsset();
        BroVersion.UpdateVersion();

        if (coreData != null)
        {
            EditorUtility.SetDirty(coreData);
            AssetDatabase.SaveAssetIfDirty(coreData);
        }

        UnityEngine.Debug.Log(Utility.LogTitle + $"BroAudio has been successfully upgraded from {currentVersion} to {targetVersion}!");
    }

    private static void EnsureLegacyEntitiesConverted()
    {
        var audioAssets = new List<AudioAsset>();
        GetAudioAssets(audioAssets);

        bool anyConverted = false;
#pragma warning disable CS0618
        foreach (var asset in audioAssets)
        {
            anyConverted |= asset.ForceConvertLegacyEntities();
        }
#pragma warning restore CS0618

        if (anyConverted)
        {
            AudioAssetCache.RefreshCache();
        }
    }

    private static void UpgradeSoundIDs()
    {
        var choice = EditorUtility.DisplayDialog("Existing BroAudio Sound IDs must be upgraded",
            "All existing Sound IDs must be upgraded to the new version. This process may take a long time and it will not be undoable without version control or backups.\n" +
            "If you skip this process, existing Sound IDs will not be upgraded and may be broken.\n" +
            "The process can be done at any time by using Tools > BroAudio > Other > Upgrade Sound IDs.",
            "OK", "Skip");

        if (choice)
        {
#pragma warning disable CS0618 // Type or member is obsolete
            SoundIDUpgrader.StartUpgrade();
#pragma warning restore CS0618 // Type or member is obsolete
        }
    }

    private static void AddPlaybackGroupDrawedProperty(ref bool isDirty, Version oldVersion, EditorSetting editorSetting)
    {
        if (oldVersion < PlaybackGroupFirstReleasedVersion)
        {
            for (int i = 0; i < editorSetting.AudioTypeSettings.Count; i++)
            {
                var typeSetting = editorSetting.AudioTypeSettings[i];
                typeSetting.DrawedProperty |= DrawedProperty.PlaybackGroup;
                editorSetting.AudioTypeSettings[i] = typeSetting;
            }
            isDirty = true;
        }
    }

    private static void CreateDefaultSpectrumColors(ref bool isDirty, EditorSetting editorSetting)
    {
        if (editorSetting.SpectrumBandColors == null || editorSetting.SpectrumBandColors.Count == 0)
        {
            editorSetting.CreateDefaultSpectrumColors();
            isDirty = true;
        }
    }

    private static void CreateGlobalPlaybackGroup(ref bool isDirty, Version oldVersion, RuntimeSetting runtimeSetting)
    {
        if(oldVersion < PlaybackGroupFirstReleasedVersion && runtimeSetting.GlobalPlaybackGroup == null)
        {
            string resourcePath = Path.GetDirectoryName(AssetDatabase.GetAssetPath(runtimeSetting));
            var globalPlaybackGroup = CreateScriptableObjectIfNotExist<DefaultPlaybackGroup>(Combine(resourcePath, GlobalPlaybackGroupPath) + ".asset");
            var serializeObj = new SerializedObject(globalPlaybackGroup);
            var combProp = serializeObj.FindProperty(DefaultPlaybackGroup.NameOf.CombFilteringTime)?.FindPropertyRelative(nameof(Rule<int>.Value));
            if (combProp != null)
            {
#pragma warning disable CS0618
                combProp.floatValue = runtimeSetting.CombFilteringPreventionInSeconds;
#pragma warning restore CS0618
                serializeObj.ApplyModifiedPropertiesWithoutUndo();
            }
            runtimeSetting.GlobalPlaybackGroup = globalPlaybackGroup;
            isDirty = true;
        }
    }

    /// <summary>
    /// A suspended mixer fades its first voice in over one DSP buffer when it first wakes after the audio engine starts
    /// or resets, which swallows that sound's attack. The user's mixer is a copy of the shipped one, so it keeps the old
    /// setting until upgraded.
    /// </summary>
    private static void DisableMixerAutoSuspend(AudioMixer mixer, Version oldVersion)
    {
        if (oldVersion >= MixerAutoSuspendOffFirstReleasedVersion || !mixer)
        {
            return;
        }

        var serializedMixer = new SerializedObject(mixer);
        SerializedProperty enableSuspend = serializedMixer.FindProperty(MixerEnableSuspendProperty);
        if (enableSuspend == null || !enableSuspend.boolValue)
        {
            return;
        }

        enableSuspend.boolValue = false;
        serializedMixer.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssetIfDirty(mixer);
    }

    /// <summary>
    /// A sound started before the mixer accepts SetFloat borrows its track at the authored level, so that level must be
    /// the resting one (the onset constraint on <c>AudioPlayer._sourceAnchor</c>). Only tracks still muted, as older
    /// versions shipped them, are raised.
    /// </summary>
    private static void RaiseMutedMixerTracks(AudioMixer mixer, Version oldVersion)
    {
        if (oldVersion >= MixerTracksAtFullVolumeFirstReleasedVersion || !mixer)
        {
            return;
        }

        bool isChanged = false;
        foreach (string trackPrefix in new[] { GenericTrackName, DominatorTrackName })
        {
            foreach (AudioMixerGroup track in mixer.FindMatchingGroups(trackPrefix))
            {
                if (!BroAudioReflection.TryGetAuthoredVolume(track, out float volume))
                {
                    Debug.LogWarning(Utility.LogTitle + $"Can't read the track volumes of {mixer.name}. Please set its [{GenericTrackName}] and [{DominatorTrackName}] groups to 0 dB manually.");
                    return;
                }
                if (volume <= AudioConstant.MinDecibelVolume)
                {
                    isChanged |= BroAudioReflection.TrySetAuthoredVolume(track, AudioConstant.FullDecibelVolume);
                }
            }
        }

        if (isChanged)
        {
            AssetDatabase.SaveAssetIfDirty(mixer);
            AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(mixer), ImportAssetOptions.ForceUpdate);
        }
    }

    private static void MoveEditorAssets(string corePath)
    {
        string oldPath = corePath + $"/{ResourcesFolder}/{EditorFolder}";
        string newPath = corePath + $"/{EditorFolder}/{ResourcesFolder}";

        if (Directory.Exists(newPath) || !Directory.Exists(oldPath))
        {
            return;
        }
        AssetDatabase.RenameAsset(oldPath, ResourcesFolder);
        string newPathRoot = newPath.Remove(newPath.LastIndexOf('/'));
        Directory.CreateDirectory(newPathRoot);
        AssetDatabase.Refresh();
        AssetDatabase.MoveAsset(oldPath.Replace(EditorFolder, ResourcesFolder), newPathRoot + $"/{ResourcesFolder}");
        AssetDatabase.Refresh();
    }

#pragma warning disable CS0618 // Type or member is obsolete
    private static void RemoveDemoAssetsIfNotExist(string corePath, BroAudioData coreData)
#pragma warning restore CS0618 // Type or member is obsolete
    {
        if (coreData == null)
        {
            return;
        }

        string broPath = corePath.Remove(corePath.LastIndexOf('/'));
        string demoPath = Combine(broPath, Demo);

        if (Directory.Exists(demoPath))
        {
            return;
        }

#pragma warning disable CS0618 // Type or member is obsolete
        for (int i = 0; i < coreData.Assets.Count; i++)
        {
            if (coreData.Assets[i].AssetGUID == DemoAudioAssetGUID && coreData.Assets[i].AssetName == Demo && 
                coreData.Assets is List<AudioAsset> assetList)
            {
                // Removing the reference instead of deleting the asset in case the user actually needs it
                assetList.RemoveAt(i);
            }
        }
#pragma warning restore CS0618 // Type or member is obsolete
    }
}
