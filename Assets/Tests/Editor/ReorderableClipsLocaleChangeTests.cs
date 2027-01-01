#if PACKAGE_LOCALIZATION
using System.Collections.Generic;
using Ami.BroAudio.Data;
using Ami.BroAudio.Editor;
using Ami.BroAudio.Editor.Tests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace Ami.BroAudio.Tests
{
    /// <summary>
    /// What an open entity does to its clips when the selected locale changes. Only a Localization entity has one clip
    /// per locale; in every other mode the clip list belongs to the author.
    /// </summary>
    public class ReorderableClipsLocaleChangeTests : BroEditorTestFixture
    {
        private const string LocaleCode = nameof(BroAudioClip.Locale) + ".m_Code";

        private readonly List<ReorderableClips> _drawers = new List<ReorderableClips>();

        protected override void OnSetUp()
            => Assume.That(LocalizationEditorSettings.GetLocales(), Is.Not.Empty, "The project needs a locale to sync with.");

        protected override void OnTearDown()
        {
            _drawers.ForEach(drawer => drawer.Dispose());
            _drawers.Clear();
        }

        private AudioEntity NewEntity(MulticlipsPlayMode mode, int clipCount)
        {
            AudioEntity entity = NewScriptableObject<AudioEntity>();
            var serialized = new SerializedObject(entity);
            serialized.FindProperty(AudioEntity.EditorPropertyName.MulticlipsPlayMode).enumValueIndex = (int)mode;
            SerializedProperty clips = serialized.FindProperty(nameof(AudioEntity.Clips));
            clips.arraySize = clipCount;
            for (int i = 0; i < clipCount; i++)
            {
                SerializedProperty clip = clips.GetArrayElementAtIndex(i);
                clip.FindPropertyRelative(nameof(BroAudioClip.Volume)).floatValue = 0.5f;
                clip.FindPropertyRelative(nameof(BroAudioClip.StartPosition)).floatValue = 0.1f;
                clip.FindPropertyRelative(nameof(BroAudioClip.FadeOut)).floatValue = 0.2f;
                clip.FindPropertyRelative(nameof(BroAudioClip.Weight)).intValue = i + 1;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.ClearDirty(entity);
            return entity;
        }

        private void Open(AudioEntity entity) => _drawers.Add(new ReorderableClips(new SerializedObject(entity), null));

        /// <summary>Raises the event without changing the developer's selected locale.</summary>
        private static void RaiseSelectedLocaleChanged() => LocalizationSettings.Instance.ForceRefresh();

        // The drawer itself keeps one clip in Single, and more than one in every other mode.
        [TestCase(MulticlipsPlayMode.Single, 1)]
        [TestCase(MulticlipsPlayMode.Sequence, 2)]
        [TestCase(MulticlipsPlayMode.Sequence, 9)]
        [TestCase(MulticlipsPlayMode.Random, 2)]
        [TestCase(MulticlipsPlayMode.Random, 9)]
        [TestCase(MulticlipsPlayMode.Shuffle, 2)]
        [TestCase(MulticlipsPlayMode.Shuffle, 9)]
        [TestCase(MulticlipsPlayMode.Velocity, 2)]
        [TestCase(MulticlipsPlayMode.Velocity, 9)]
        [TestCase(MulticlipsPlayMode.Chained, 2)]
        [TestCase(MulticlipsPlayMode.Chained, 9)]
        public void SelectedLocaleChanged_OutsideLocalizationMode_LeavesTheEntityUntouched(MulticlipsPlayMode mode, int clipCount)
        {
            AudioEntity entity = NewEntity(mode, clipCount);
            string authored = EditorJsonUtility.ToJson(entity);
            Open(entity);

            RaiseSelectedLocaleChanged();

            Assert.AreEqual(clipCount, entity.Clips.Length, "The clip count is the author's.");
            Assert.AreEqual(authored, EditorJsonUtility.ToJson(entity), "No clip setting may change.");
            Assert.IsFalse(EditorUtility.IsDirty(entity), "A dirty entity is written to disk by the next save.");
        }

        [Test]
        public void SelectedLocaleChanged_InLocalizationMode_GivesTheEntityOneClipPerLocale()
        {
            AudioEntity entity = NewEntity(MulticlipsPlayMode.Localization, 1);
            Open(entity);

            RaiseSelectedLocaleChanged();

            IList<Locale> locales = LocalizationEditorSettings.GetLocales();
            Assert.AreEqual(locales.Count, entity.Clips.Length);
            for (int i = 0; i < locales.Count; i++)
            {
                Assert.AreEqual(locales[i].Identifier.Code, entity.Clips[i].Locale.Code);
            }
        }

        [Test]
        public void SelectedLocaleChanged_AfterTheClipsWereEditedElsewhere_KeepsThatEdit()
        {
            string code = LocalizationEditorSettings.GetLocales()[0].Identifier.Code;
            AudioEntity entity = NewEntity(MulticlipsPlayMode.Localization, 1);
            SetFirstClip(entity, code, 0.5f);
            Open(entity);
            SetFirstClip(entity, code, 0.25f);
            Assume.That(LocalizationEditorSettings.GetLocales().Count, Is.GreaterThan(1), "One clip has to be out of sync.");

            RaiseSelectedLocaleChanged();

            Assert.AreEqual(0.25f, entity.Clips[0].Volume, "The sync has to start from the entity's current clips.");
        }

        private static void SetFirstClip(AudioEntity entity, string localeCode, float volume)
        {
            var serialized = new SerializedObject(entity);
            SerializedProperty clip = serialized.FindProperty(nameof(AudioEntity.Clips)).GetArrayElementAtIndex(0);
            clip.FindPropertyRelative(LocaleCode).stringValue = localeCode;
            clip.FindPropertyRelative(nameof(BroAudioClip.Volume)).floatValue = volume;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif