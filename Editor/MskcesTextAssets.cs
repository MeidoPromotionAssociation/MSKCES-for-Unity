using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MSKCESSupport.Editor
{
    // Unity strips the final extension from a main asset's name. Give the importer
    // a small link file so that the full game filename survives in the bundle.
    [ScriptedImporter(1, "kceslink")]
    public sealed class MskcesTextAssets : ScriptedImporter
    {
        private const string MenuPath = "Assets/MeidoSerialization/Import game files as TextAssets";
        internal const string LinkFolder = "MSKCESText";
        private const string Extension = ".kceslink";

        private static bool IsTextFolder(string folder) =>
            string.Equals(Path.GetFileName(folder), "TextAsset", StringComparison.OrdinalIgnoreCase);

        internal static bool InTextFolder(string path) => IsTextFolder(Path.GetDirectoryName(path));

        internal static bool IsLink(string path) =>
            path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(Path.GetDirectoryName(path)) == LinkFolder;

        private static bool IsSource(string path)
        {
            if (!InTextFolder(path) || !File.Exists(path) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return false;
            string name = Path.GetFileName(path);
            return !name.StartsWith(".", StringComparison.Ordinal) &&
                !name.EndsWith("~", StringComparison.Ordinal) &&
                !name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase);
        }

        internal static string SourcePath(string link)
        {
            // Only a sibling TextAsset directory is allowed. Retain its actual case.
            string folder = File.ReadAllText(link);
            if (!string.Equals(folder, "TextAsset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid TextAsset directory in " + link);
            return MskcesDirectory.Root(link) + "/" + folder + "/" + Path.GetFileNameWithoutExtension(link);
        }

        public override void OnImportAsset(AssetImportContext context)
        {
            string link = context.assetPath;
            context.DependsOnSourceAsset(link);
            if (InTextFolder(link))
            {
                Import(context, link);
                return;
            }
            if (!IsLink(link)) throw new InvalidDataException("Expected a link under " + LinkFolder);
            string source = SourcePath(link);
            context.DependsOnSourceAsset(source);
            if (!IsSource(source))
            {
                context.LogImportWarning("Missing TextAsset source " + source);
                return;
            }
            Import(context, source);
        }

        internal static void Import(AssetImportContext context, string source)
        {
            string name = Path.GetFileName(source);
            var text = MskcesDocument.LoadTextAsset(name, File.ReadAllBytes(source));
            if (!text) throw new InvalidDataException("Could not load binary TextAsset " + name);
            text.name = name;
            text.hideFlags = HideFlags.None;
            context.AddObjectToAsset("main", text);
            context.SetMainObject(text);
        }

        private static string FindFolder(string path)
        {
            if (!AssetDatabase.IsValidFolder(path)) return null;
            return IsTextFolder(path) ? path : AssetDatabase.GetSubFolders(path).FirstOrDefault(IsTextFolder);
        }

        [MenuItem(MenuPath, true)]
        private static bool CanImport() =>
            Selection.assetGUIDs.Select(AssetDatabase.GUIDToAssetPath).Any(path =>
                path.StartsWith("Assets/", StringComparison.Ordinal) && (IsSource(path) || FindFolder(path) != null));

        [MenuItem(MenuPath)]
        private static void ImportSelected()
        {
            var paths = Prepare(Selection.assetGUIDs.Select(AssetDatabase.GUIDToAssetPath));
            Debug.Log("Prepared " + paths.Length + " game TextAssets in " + LinkFolder);
        }

        /// <summary>Return bundle asset paths for raw files, TextAsset folders or unpacked roots under Assets.</summary>
        public static string[] Prepare(IEnumerable<string> paths)
        {
            var sources = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string input in paths)
            {
                string path = input.Replace('\\', '/').TrimEnd('/');
                if ((path != "Assets" && !path.StartsWith("Assets/", StringComparison.Ordinal)) ||
                    path.Split('/').Contains("..")) throw new ArgumentException("Expected a project asset path: " + path);
                if (IsSource(path)) sources.Add(path);
                string folder = FindFolder(path);
                if (folder == null || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                foreach (string file in Directory.EnumerateFiles(folder))
                    if (IsSource(file)) sources.Add(file.Replace('\\', '/'));
            }

            var links = new List<string>();
            foreach (string source in sources)
            {
                string dir = MskcesDirectory.Root(source) + "/" + LinkFolder;
                Directory.CreateDirectory(dir);
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Unexpected linked directory " + dir);
                string link = dir + "/" + Path.GetFileName(source) + Extension;
                if (!File.Exists(link))
                {
                    using (var writer = new StreamWriter(File.Open(link, FileMode.CreateNew, FileAccess.Write)))
                        writer.Write(Path.GetFileName(Path.GetDirectoryName(source)));
                }
                else if (SourcePath(link) != source)
                    throw new IOException("Existing link refers to another file: " + link);
                links.Add(link);
            }
            if (links.Count > 0) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return links.ToArray();
        }
    }
}
