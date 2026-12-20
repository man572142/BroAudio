using System;
using System.Collections.Generic;
using Ami.BroAudio.Data;
using Ami.BroAudio.Tests;
using Ami.BroAudio.Tools;
using Ami.Extension;
using Ami.Extension.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;

namespace Ami.BroAudio.Editor.Tests
{
    /// <summary>
    /// Pins <see cref="BroEditorUtility.GetMaxAcceptableClipCount"/>, <see cref="BroEditorUtility.TryParseCoreData"/>
    /// and the version gates in <see cref="BroUpdater"/>. <c>Process</c> touches the project, so each private
    /// step is invoked by reflection against in-memory settings; <c>CreateGlobalPlaybackGroup</c>'s open
    /// branch writes an asset to disk, so only its closed branches are driven.
    /// </summary>
    public class CoreDataAndUpdaterTests : BroEditorTestFixture
    {
        #region GetMaxAcceptableClipCount
        // ReorderableClips disables rows at or past this count: Single plays one clip, Chained intro/loop/outro.
        [TestCase(MulticlipsPlayMode.Single, 1)]
        [TestCase(MulticlipsPlayMode.Chained, 3)]
        [TestCase(MulticlipsPlayMode.Sequence, int.MaxValue)]
        [TestCase(MulticlipsPlayMode.Random, int.MaxValue)]
        [TestCase(MulticlipsPlayMode.Shuffle, int.MaxValue)]
        [TestCase(MulticlipsPlayMode.Velocity, int.MaxValue)]
        [TestCase(MulticlipsPlayMode.Localization, int.MaxValue)]
        public void GetMaxAcceptableClipCount_ReturnsTheRowLimitForEachPlayMode(MulticlipsPlayMode mode, int expected)
        {
            Assert.AreEqual(expected, mode.GetMaxAcceptableClipCount());
        }
        #endregion

        #region TryParseCoreData
        private TextAsset NewTextAsset(string text) => Track(new TextAsset(text));

        [Test]
        public void TryParseCoreData_WithNoTextAsset_ReturnsFalseAndNoData()
        {
            Assert.IsFalse(BroEditorUtility.TryParseCoreData(null, out BroEditorUtility.SerializedCoreData coreData));
            Assert.IsNull(coreData);
        }

        [Test]
        public void TryParseCoreData_WithAnEmptyTextAsset_ReturnsFalseAndNoData()
        {
            Assert.IsFalse(BroEditorUtility.TryParseCoreData(NewTextAsset(string.Empty), out BroEditorUtility.SerializedCoreData coreData));
            Assert.IsNull(coreData);
        }

        [Test]
        public void TryParseCoreData_WithSerializedCoreData_ReturnsTrueAndRoundTripsBothFields()
        {
            var written = new BroEditorUtility.SerializedCoreData("Assets/CoreDataOutput", new List<string> { "guid-a", "guid-b" });

            Assert.IsTrue(BroEditorUtility.TryParseCoreData(NewTextAsset(JsonUtility.ToJson(written)), out BroEditorUtility.SerializedCoreData read));

            Assert.AreEqual(written.AssetOutputPath, read.AssetOutputPath);
            CollectionAssert.AreEqual(written.GUIDs, read.GUIDs);
        }

        [Test]
        public void TryParseCoreData_WithMalformedText_WarnsAndReturnsFalse()
        {
            TextAsset corrupted = NewTextAsset("this is not json");

            LogAssert.Expect(LogType.Warning, TestAudioLibrary.BroAudioLogPrefix);
            Assert.IsFalse(BroEditorUtility.TryParseCoreData(corrupted, out _),
                "A parse error must stay inside the Try* method.");
        }
        #endregion

        #region BroUpdater version gates
        /// <summary>Invokes a BroUpdater step shaped (ref bool isDirty, Version oldVersion, TSetting setting) and returns isDirty.</summary>
        private static bool InvokeUpgradeStep(string methodName, Version oldVersion, ScriptableObject setting)
        {
            object[] args = { false, oldVersion, setting };
            EditorReflected.StaticMethod(typeof(BroUpdater), methodName).Invoke(null, args);
            return (bool)args[0];
        }

        [Test]
        public void VersionGates_AreThePlaybackGroupAndAssetBasedSoundIdReleases()
        {
            Assert.AreEqual(new Version(2, 0, 0), EditorReflected.StaticProperty<Version>(typeof(BroUpdater), EditorReflected.BroUpdater.PlaybackGroupFirstReleasedVersion));
            Assert.AreEqual(new Version(3, 1, 0), EditorReflected.StaticProperty<Version>(typeof(BroUpdater), EditorReflected.BroUpdater.AssetBasedSoundIDFirstReleasedVersion));
        }

        // Strict `<`: an install already on 2.0.0 is left alone.
        [TestCase("1.9.9", true)]
        [TestCase("2.0.0", false)]
        [TestCase("3.2.3", false)]
        public void AddPlaybackGroupDrawedProperty_AddsTheRowOnlyForInstallsOlderThanPlaybackGroups(string oldVersion, bool expectAdded)
        {
            const DrawedProperty Existing = DrawedProperty.Volume | DrawedProperty.Loop;
            EditorSetting setting = NewScriptableObject<EditorSetting>();
            setting.AudioTypeSettings = new List<EditorSetting.AudioTypeSetting>
            {
                new EditorSetting.AudioTypeSetting { AudioType = BroAudioType.Music, DrawedProperty = Existing },
                new EditorSetting.AudioTypeSetting { AudioType = BroAudioType.SFX, DrawedProperty = Existing },
            };

            bool isDirty = InvokeUpgradeStep(EditorReflected.BroUpdater.AddPlaybackGroupDrawedProperty, Version.Parse(oldVersion), setting);

            Assert.AreEqual(expectAdded, isDirty, "The setting is reported dirty exactly when the gate opens.");
            foreach (EditorSetting.AudioTypeSetting typeSetting in setting.AudioTypeSettings)
            {
                Assert.AreEqual(expectAdded, typeSetting.CanDraw(DrawedProperty.PlaybackGroup), $"{typeSetting.AudioType}: PlaybackGroup row");
                Assert.IsTrue(typeSetting.CanDraw(DrawedProperty.Volume) && typeSetting.CanDraw(DrawedProperty.Loop),
                    $"{typeSetting.AudioType}: the rows it already drew are kept either way.");
            }
        }

        // The gate needs both an old install AND no global group yet.
        [TestCase("2.0.0", false)]
        [TestCase("1.0.0", true)]
        public void CreateGlobalPlaybackGroup_WithEitherHalfOfItsGateClosed_LeavesTheSettingUntouched(string oldVersion, bool alreadyHasGroup)
        {
            RuntimeSetting setting = NewScriptableObject<RuntimeSetting>();
            DefaultPlaybackGroup existing = alreadyHasGroup ? NewScriptableObject<DefaultPlaybackGroup>() : null;
            setting.GlobalPlaybackGroup = existing;

            bool isDirty = InvokeUpgradeStep(EditorReflected.BroUpdater.CreateGlobalPlaybackGroup, Version.Parse(oldVersion), setting);

            Assert.IsFalse(isDirty);
            Assert.AreSame(existing, setting.GlobalPlaybackGroup, "The global playback group must be left exactly as it was.");
        }

        private const string GenericTrack = "Track1";
        private const string DominatorTrack = "Dominator1";
        private const string CustomizedTrack = "Track2";

        [TestCase("3.3.0", true)]
        [TestCase("3.3.1", false)]
        public void RaiseMutedMixerTracks_RaisesOnlyTheTracksLeftAtTheOldShippedLevel_InInstallsOlderThanTheChange(string oldVersion, bool expectRaised)
        {
            const float CustomLevel = -6f;
            AudioMixer mixer = CopyShippedMixer();
            Author(mixer, GenericTrack, AudioConstant.MinDecibelVolume);
            Author(mixer, DominatorTrack, AudioConstant.MinDecibelVolume);
            Author(mixer, CustomizedTrack, CustomLevel);

            mixer = RaiseMutedMixerTracks(mixer, oldVersion);

            float expected = expectRaised ? AudioConstant.FullDecibelVolume : AudioConstant.MinDecibelVolume;
            Assert.AreEqual(expected, ReadAuthoredDb(mixer, GenericTrack), GenericTrack);
            Assert.AreEqual(expected, ReadAuthoredDb(mixer, DominatorTrack), DominatorTrack);
            Assert.AreEqual(CustomLevel, ReadAuthoredDb(mixer, CustomizedTrack), $"{CustomizedTrack}: a level the user changed is kept.");
            Assert.AreEqual(AudioConstant.MinDecibelVolume, ReadAuthoredDb(mixer, BroName.MainDominatedTrackName),
                $"{BroName.MainDominatedTrackName} rests muted by design.");
        }

        [Test]
        public void RaiseMutedMixerTracks_WithARenamedSnapshot_StillRaisesTheTracks()
        {
            AudioMixer mixer = CopyShippedMixer();
            Author(mixer, GenericTrack, AudioConstant.MinDecibelVolume);
            RenameSnapshot(mixer);

            mixer = RaiseMutedMixerTracks(mixer, "3.3.0");

            Assert.IsFalse(mixer.FindSnapshot(BroAudioReflection.DefaultSnapshot), "Precondition: the rename should have been saved.");
            Assert.AreEqual(AudioConstant.FullDecibelVolume, ReadAuthoredDb(mixer, GenericTrack), GenericTrack);
        }

        private static void RenameSnapshot(AudioMixer mixer)
        {
            AudioMixerSnapshot snapshot = mixer.FindSnapshot(BroAudioReflection.DefaultSnapshot);
            Assert.IsTrue(snapshot, "Precondition: the shipped mixer should have its default snapshot.");
            snapshot.name = "Renamed";
            EditorUtility.SetDirty(snapshot);
        }

        /// <summary>Returns the mixer as reimported from disk, since the step has to save what it changed.</summary>
        private static AudioMixer RaiseMutedMixerTracks(AudioMixer mixer, string oldVersion)
        {
            string path = AssetDatabase.GetAssetPath(mixer);
            AssetDatabase.SaveAssetIfDirty(mixer);

            EditorReflected.StaticMethod(typeof(BroUpdater), EditorReflected.BroUpdater.RaiseMutedMixerTracks)
                .Invoke(null, new object[] { mixer, Version.Parse(oldVersion) });

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
        }

        private static void Author(AudioMixer mixer, string trackName, float decibel)
        {
            Assert.IsTrue(BroAudioReflection.TrySetAuthoredVolume(FindGroup(mixer, trackName), decibel), $"Precondition: {trackName} should take a level.");
        }

        private static float ReadAuthoredDb(AudioMixer mixer, string trackName)
        {
            Assert.IsTrue(BroAudioReflection.TryGetAuthoredVolume(FindGroup(mixer, trackName), out float decibel), $"{trackName} should have an authored level.");
            return decibel;
        }

        private static AudioMixerGroup FindGroup(AudioMixer mixer, string groupName)
        {
            AudioMixerGroup group = Array.Find(mixer.FindMatchingGroups(groupName), x => x.name == groupName);
            Assert.IsTrue(group, $"Precondition: the mixer should have a {groupName} group.");
            return group;
        }
        #endregion

        #region Adding mixer tracks
        [Test]
        public void DuplicateBroAudioTrack_CopiesTheAuthoredLevelOfItsSource()
        {
            const float SourceLevel = -6f;
            AudioMixer mixer = CopyShippedMixer();
            Author(mixer, GenericTrack, SourceLevel);

            Assert.AreEqual(SourceLevel, ReadAuthoredDb(mixer, DuplicateGenericTrack(mixer)), LevelTolerance);
        }

        /// <summary>Passing Unity a null snapshot crashes the Editor, so a regression here ends the run instead of failing.</summary>
        [Test]
        public void DuplicateBroAudioTrack_WithARenamedSnapshot_CopiesTheLevel()
        {
            const float SourceLevel = -6f;
            AudioMixer mixer = CopyShippedMixer();
            Author(mixer, GenericTrack, SourceLevel);
            RenameSnapshot(mixer);

            Assert.AreEqual(SourceLevel, ReadAuthoredDb(mixer, DuplicateGenericTrack(mixer)), LevelTolerance);
        }

        private const float LevelTolerance = 0.01f;

        private static string DuplicateGenericTrack(AudioMixer mixer)
        {
            const string NewTrack = "AddedTrack";
            BroAudioReflection.DuplicateBroAudioTrack(mixer, FindGroup(mixer, BroName.MainTrackName), FindGroup(mixer, GenericTrack), NewTrack);
            return NewTrack;
        }
        #endregion
    }
}