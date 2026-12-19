#if BroAudio_DevOnly
using System;
using UnityEditor;
using Ami.BroAudio.Tools;
using System.Linq;
using static Ami.BroAudio.Editor.Setting.BroAudioGUISetting;
using System.Collections.Generic;
using System.IO;
using Ami.BroAudio.Runtime;
using UnityEngine;

namespace Ami.BroAudio.Editor.DevTool
{
    public static class PackageExporter
    {
        public const string BatchOutputDirArg = "-broPackageOutputDir";
        public const string DefaultBatchOutputDir = @"D:\UnityProjects\BroPackages";

		[MenuItem(BroName.MenuItem_BroAudio + "Export Package", priority = DevToolsMenuIndex + 13)]
        public static void Export()
        {
            string[] allfilePaths = PrepareAndCollectFilePaths();

            if(EditorUtility.DisplayDialog("Export BroAudio Package", $"Export Version:{BroVersion.CodeBaseVersion} ?", "Yes", "No"))
            {
                ExportTo(allfilePaths, "BroAudio" + DateTime.Now.ToString("yy-MM-dd-HH-mm") + ".unitypackage", ExportPackageOptions.Interactive);
            }
        }

        // Headless export for the release pipeline (CI/Jenkinsfile): Unity.exe -batchmode -quit -executeMethod
        // Ami.BroAudio.Editor.DevTool.PackageExporter.ExportBatch [-broPackageOutputDir <dir>]
        // Writes <dir>/BroAudio<CodeBaseVersion>.unitypackage, replacing any package already exported under that
        // version. The old file is deleted first, so a failed export can't leave it looking like a fresh one.
        public static void ExportBatch()
        {
            string outputDir = GetCommandLineValue(BatchOutputDirArg) ?? DefaultBatchOutputDir;
            string outputPath = Path.Combine(outputDir, $"BroAudio{BroVersion.CodeBaseVersion}.unitypackage");

            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
                Debug.Log(Utility.LogTitle + $"Replacing the existing {outputPath}");
            }

            Directory.CreateDirectory(outputDir);
            ExportTo(PrepareAndCollectFilePaths(), outputPath, ExportPackageOptions.Default);

            if (!File.Exists(outputPath))
            {
                throw new BroAudioException($"Export finished but {outputPath} was not written.");
            }

            Debug.Log(Utility.LogTitle + $"Exported BroAudio {BroVersion.CodeBaseVersion} to {outputPath}");
        }

        private static string[] PrepareAndCollectFilePaths()
        {
            Copy("Assets/BroAudio/Samples~", "Assets/BroAudio/Samples", recursive: true);
            Copy("Assets/BroAudio/Documentation~", "Assets/BroAudio/Documentation", recursive: true);
            Copy("Assets/BroAudio/Resources~", "Assets/BroAudio/Resources", recursive: false);
            Copy("Assets/BroAudio/Resources~/Editor", "Assets/BroAudio/Editor/Resources", recursive: false);

            string userFacingContextFilesDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..\\UserFacingContextFiles"));
            File.Copy(Path.Combine(userFacingContextFilesDir, "AGENTS.md"), "Assets/BroAudio/AGENTS.md", true);
            File.Copy(Path.Combine(userFacingContextFilesDir, "CLAUDE.md"), "Assets/BroAudio/CLAUDE.md", true);
            File.Copy(Path.Combine(userFacingContextFilesDir, "AGENTS.md.meta"), "Assets/BroAudio/AGENTS.md.meta", true);
            File.Copy(Path.Combine(userFacingContextFilesDir, "CLAUDE.md.meta"), "Assets/BroAudio/CLAUDE.md.meta", true);

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

			List<string> allfilePaths = Directory.GetFiles("Assets/BroAudio", "*.*", SearchOption.AllDirectories)
                .Select(x => x.Replace("\\", "/"))
                .ToList();

            allfilePaths.RemoveAll(x => x.EndsWith($"{BroName.RuntimeSettingName}.asset", StringComparison.OrdinalIgnoreCase) ||
                                        x.EndsWith($"{BroName.EditorSettingName}.asset", StringComparison.OrdinalIgnoreCase) ||
                                        x.EndsWith($"{BroName.CoreDataName}.asset", StringComparison.OrdinalIgnoreCase) ||
                                        x.EndsWith($"{BroName.GlobalPlaybackGroupName}.asset", StringComparison.OrdinalIgnoreCase) ||
                                        x.EndsWith("package.json", StringComparison.OrdinalIgnoreCase) ||
                                        x.EndsWith(BroVersion.VersionFileName, StringComparison.OrdinalIgnoreCase) ||
                                        x.EndsWith("ImportDemoScene.unitypackage", StringComparison.OrdinalIgnoreCase) ||
                                        x.EndsWith("ImportDocumentation.unitypackage", StringComparison.OrdinalIgnoreCase) || 
                                        x.StartsWith("Assets/BroAudio/AudioAssets"));

            return allfilePaths.ToArray();
        }

        private static void ExportTo(string[] filePaths, string fileName, ExportPackageOptions flags)
        {
#if UNITY_6000_6_OR_NEWER
            UnityEditor.AssetPackage.Package.Export(new UnityEditor.AssetPackage.ExportPackageParameters
            {
                AssetPathNames = filePaths,
                FileName = fileName,
                Flags = flags
            });
#else
            AssetDatabase.ExportPackage(filePaths, fileName, flags);
#endif
        }

        private static string GetCommandLineValue(string argumentName)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == argumentName)
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static void Copy(string source, string target, bool recursive)
        {
            if (!Directory.Exists(target))
            {
                Directory.CreateDirectory(target);
            }

            foreach (string f in Directory.GetFiles(source, "*.*", SearchOption.TopDirectoryOnly))
            {
                string t = f.Replace(source, target);
                File.Copy(f, t, true);
            }

            if (recursive)
            {
                foreach (string d in Directory.GetDirectories(source, "*", SearchOption.TopDirectoryOnly))
                {
                    string t = d.Replace(source, target);
                    Copy(d, t, recursive);
                }
            }
        }
	}
}
#endif
