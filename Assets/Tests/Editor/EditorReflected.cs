using System;
using System.Reflection;
using Ami.BroAudio.Runtime;

namespace Ami.BroAudio.Editor.Tests
{
    /// <summary>
    /// Every non-public member the EditMode suite reaches by name, with lookups that throw a
    /// <see cref="BroAudioException"/> naming the member. Holds what <c>TestAudioLibrary.Reflected</c> can't:
    /// Editor-only types and static/constructor members. A private instance field on an Editor type still goes
    /// through <c>TestAudioLibrary.Reflected.Field</c>, with its name kept here.
    /// </summary>
    public static class EditorReflected
    {
        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>Names on <c>Ami.Extension.AudioClipEditingHelper</c>.</summary>
        public static class AudioClipEditingHelper
        {
            public const string SampleDatas = "_sampleDatas";
        }

        /// <summary>Names on <c>Ami.BroAudio.Editor.EditorSetting</c>.</summary>
        public static class EditorSetting
        {
            /// <summary>Private const prefix of the EditorPrefs key behind <c>LastEditAudioAsset</c>.</summary>
            public const string LastEditAudioAssetPrefsKey = "LastEditAudioAssetPrefsKey";
        }

        /// <summary>Names on <c>Ami.BroAudio.Editor.IssueReportWindow</c>.</summary>
        public static class IssueReportWindow
        {
            /// <summary>Private const prefix of the EditorPrefs key the Save dialog remembers its folder under.</summary>
            public const string LastSaveDirectoryPrefKey = "LastSaveDirectoryPrefKey";
        }

        /// <summary>Names on the <c>internal static</c> <c>Ami.BroAudio.Editor.IssueReportMarkdown</c>.</summary>
        public static class IssueReportMarkdown
        {
            public const string TypeName = "Ami.BroAudio.Editor.IssueReportMarkdown";
            public const string ComposeTitle = "ComposeTitle";
            public const string BuildGitHubIssueURL = "BuildGitHubIssueURL";
        }

        /// <summary>Names on the global-namespace <c>BroUpdater</c>.</summary>
        public static class BroUpdater
        {
            public const string PlaybackGroupFirstReleasedVersion = "PlaybackGroupFirstReleasedVersion";
            public const string AssetBasedSoundIDFirstReleasedVersion = "AssetBasedSoundIDFirstReleasedVersion";
            public const string AddPlaybackGroupDrawedProperty = "AddPlaybackGroupDrawedProperty";
            public const string CreateGlobalPlaybackGroup = "CreateGlobalPlaybackGroup";
            public const string RaiseMutedMixerTracks = "RaiseMutedMixerTracks";
        }

        /// <summary>Resolves a type by full name from the given assembly (for internal types).</summary>
        public static Type ResolveType(Assembly assembly, string fullName)
        {
            Type type = assembly.GetType(fullName);
            if (type == null)
            {
                throw new BroAudioException($"Reflection: type {fullName} could not be resolved in {assembly.GetName().Name}. " +
                    "Renamed or moved? Update EditorReflected and its caller.");
            }
            return type;
        }

        /// <summary>Resolves a static method of any visibility.</summary>
        public static MethodInfo StaticMethod(Type type, string methodName)
        {
            MethodInfo method = type.GetMethod(methodName, AnyStatic);
            if (method == null)
            {
                throw new BroAudioException($"Reflection: static {type.Name}.{methodName} could not be resolved. " +
                    "Renamed or moved? Update EditorReflected and its caller.");
            }
            return method;
        }

        /// <summary>Reads a static property of any visibility.</summary>
        public static T StaticProperty<T>(Type type, string propertyName)
        {
            PropertyInfo property = type.GetProperty(propertyName, AnyStatic);
            if (property == null)
            {
                throw new BroAudioException($"Reflection: static {type.Name}.{propertyName} could not be resolved. " +
                    "Renamed or moved? Update EditorReflected and its caller.");
            }
            return (T)property.GetValue(null);
        }

        /// <summary>Resolves a non-public instance constructor by its exact parameter list.</summary>
        public static ConstructorInfo Constructor(Type type, params Type[] parameterTypes)
        {
            ConstructorInfo ctor = type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, parameterTypes, null);
            if (ctor == null)
            {
                string signature = string.Join(", ", Array.ConvertAll(parameterTypes, t => t.Name));
                throw new BroAudioException($"Reflection: constructor {type.Name}({signature}) could not be resolved. " +
                    "Signature changed? Update EditorReflected and its caller.");
            }
            return ctor;
        }

        /// <summary>Reads a string <c>const</c> of any visibility.</summary>
        public static string StringConstant(Type type, string constName)
        {
            FieldInfo field = type.GetField(constName, AnyStatic);
            if (field == null || !field.IsLiteral || !(field.GetRawConstantValue() is string value))
            {
                throw new BroAudioException($"Reflection: string const {type.Name}.{constName} could not be resolved. " +
                    "Renamed, moved or no longer a const? Update EditorReflected and its caller.");
            }
            return value;
        }
    }
}