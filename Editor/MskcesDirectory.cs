using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MSKCESSupport.Editor
{
    // Only the postprocessor loads other assets. Import workers read a snapshot
    // so Sprite <-> SpriteAtlas never becomes a cyclic artifact dependency.
    internal sealed class MskcesDirectory : AssetPostprocessor
    {
        private static readonly HashSet<string> GameSuffixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".tex", ".partsassets", ".partsatlas", ".anm", ".mmesh", ".mesh"
        };

        private static readonly HashSet<string> Types = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TextAsset", "Texture2D", "Sprite", "SpriteAtlas", "Material", "Shader", "Mesh", "AnimationClip",
            "Font", "AudioClip", "Cubemap"
        };

        [Serializable]
        internal sealed class Target
        {
            public string path, guid, type;
            public long id, local;

            internal bool Accepts(string expected)
            {
                return expected == null || expected == "Object" || expected == type ||
                    (expected == "Texture" && (type == "Texture2D" || type == "Cubemap"));
            }
        }

        [Serializable]
        private sealed class Snapshot
        {
            public Target[] entries;
        }

        internal static string Root(string path)
        {
            string folder = Path.GetDirectoryName(path).Replace('\\', '/');
            return (Types.Contains(Path.GetFileName(folder)) ||
                Path.GetFileName(folder) == MskcesTextAssets.LinkFolder) && folder.Contains("/")
                ? Path.GetDirectoryName(folder).Replace('\\', '/') : folder;
        }

        private static string IndexFile(string root)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(root));
                return "Library/MskcesImporter/" + BitConverter.ToString(hash).Replace("-", "") + ".json";
            }
        }

        internal static bool HasIndex(string root) => File.Exists(IndexFile(root));

        internal static Dictionary<long, Target> Read(string root)
        {
            var result = new Dictionary<long, Target>();
            string file = IndexFile(root);
            if (!File.Exists(file)) return result;
            try
            {
                var snapshot = JsonUtility.FromJson<Snapshot>(File.ReadAllText(file));
                foreach (var entry in snapshot?.entries ?? Array.Empty<Target>())
                {
                    if (entry == null || string.IsNullOrEmpty(entry.path) || entry.guid?.Length != 32 ||
                        entry.local == 0 || !entry.path.StartsWith(root + "/", StringComparison.Ordinal) ||
                        entry.path.Contains("/../") || entry.path.Contains("\\") || Root(entry.path) != root)
                        continue;
                    result[entry.id] = result.ContainsKey(entry.id) ? null : entry;
                }
            }
            catch (ArgumentException) { result.Clear(); }
            return result;
        }

        private static long PathId(string key, SHA256 sha, int salt)
        {
            if (salt != 0) key += "#" + salt.ToString(CultureInfo.InvariantCulture);
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes("MeidoSerialization/KCES/PathID/" + key));
            if (BitConverter.IsLittleEndian) Array.Reverse(hash, 0, 8);
            long id = BitConverter.ToInt64(hash, 0);
            return id == 0 ? 1 : id;
        }

        private static bool IsSource(string path) =>
            !MskcesTextAssets.InTextFolder(path) &&
            (path.EndsWith(".mskces", StringComparison.OrdinalIgnoreCase) ||
             MskcesTextAssets.IsLink(path));

        private static IEnumerable<string> Sources(string root)
        {
            if (!Directory.Exists(root)) yield break;
            foreach (string dir in Directory.EnumerateDirectories(root).Where(d =>
                (Types.Contains(Path.GetFileName(d)) || Path.GetFileName(d) == MskcesTextAssets.LinkFolder) &&
                (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0).Prepend(root))
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
                {
                    if (IsSource(file) && !Path.GetFileName(file).StartsWith(".", StringComparison.Ordinal))
                        yield return file.Replace('\\', '/');
                }
            }
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted,
            string[] moved, string[] movedFrom)
        {
            var roots = new HashSet<string>(StringComparer.Ordinal);
            var changed = new HashSet<string>(imported.Concat(moved), StringComparer.Ordinal);
            foreach (string path in imported.Concat(deleted).Concat(moved).Concat(movedFrom))
            {
                if (IsSource(path) && path.StartsWith("Assets/", StringComparison.Ordinal))
                    roots.Add(Root(path));
            }
            foreach (string root in roots)
            {
                try
                {
                    bool atlasChanged = imported.Any(p => IsSource(p) && Root(p) == root &&
                        AssetDatabase.GetMainAssetTypeAtPath(p) == typeof(UnityEngine.U2D.SpriteAtlas));
                    UpdateIndex(root, atlasChanged, changed);
                }
                catch (IOException error) { Debug.LogWarning("Cannot refresh MSKCES index for " + root + ". " + error.Message); }
            }
        }

        private static void UpdateIndex(string root, bool atlasChanged, HashSet<string> changed)
        {
            var entries = new SortedDictionary<string, List<Target>>(StringComparer.Ordinal);
            var owners = new List<string>();
            var previous = Read(root).Values.Where(t => t != null)
                .ToDictionary(t => t.path, StringComparer.Ordinal);
            foreach (string path in Sources(root))
            {
                if (MskcesTextAssets.IsLink(path) && !File.Exists(MskcesTextAssets.SourcePath(path))) continue;
                // Reuse unchanged identities without pulling every texture back into editor memory.
                if (!previous.TryGetValue(path, out var identity) || changed.Contains(path) ||
                    AssetDatabase.AssetPathToGUID(path) != identity.guid)
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath(path);
                    if (!asset || asset is MskcesOpaqueObject ||
                        !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long local) ||
                        local == 0 || guid.Length != 32) continue;
                    identity = new Target { path = path, guid = guid, local = local, type = asset.GetType().Name };
                }
                string type = identity.type;
                if (!Types.Contains(type)) continue;
                if (type != "TextAsset" && type != "Texture2D" && type != "Cubemap" && type != "AudioClip")
                    owners.Add(path);
                // Remove the import menu's extra extension, retaining the original game suffix.
                string name = Path.GetFileNameWithoutExtension(path);
                string suffix = Path.GetExtension(name);
                if (type != "TextAsset" && !GameSuffixes.Contains(suffix) && !Types.Contains(suffix.TrimStart('.')))
                    name = Path.GetFileName(path);
                string folder = Path.GetFileName(Path.GetDirectoryName(path));
                if (type == "TextAsset" || !Types.Contains(folder)) folder = type;
                string key = (folder + "/" + name).ToLowerInvariant();
                if (!entries.TryGetValue(key, out var list))
                    entries.Add(key, list = new List<Target>());
                list.Add(identity);
            }

            var used = new HashSet<long>();
            using (var sha = SHA256.Create())
            {
                foreach (var item in entries)
                {
                    int salt = 0;
                    long id;
                    do { id = PathId(item.Key, sha, salt++); } while (!used.Add(id));
                    foreach (var entry in item.Value) entry.id = id;
                }
            }
            string file = IndexFile(root);
            var snapshot = new Snapshot { entries = entries.Values.SelectMany(v => v)
                .OrderBy(t => t.path, StringComparer.Ordinal).ToArray() };
            string json = JsonUtility.ToJson(snapshot);
            if (File.Exists(file) && File.ReadAllText(file) == json)
            {
                // Replacing a live atlas can invalidate native sprite bindings even with an unchanged GUID.
                if (atlasChanged)
                    foreach (string path in owners)
                        if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(Sprite))
                            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, json);
                // Unity's Windows Mono File.Replace can fail when the backup name is null.
                if (File.Exists(file)) File.Delete(file);
                File.Move(temp, file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }

            // Publish before requesting a second pass. Identical snapshots never trigger another pass.
            // Finish the atlas pass before importing sprites that use its render data.
            foreach (string owner in owners.OrderBy(p => Path.GetFileName(Path.GetDirectoryName(p)) == "Sprite" ? 1 : 0))
                AssetDatabase.ImportAsset(owner, ImportAssetOptions.ForceUpdate);
        }
    }
}
