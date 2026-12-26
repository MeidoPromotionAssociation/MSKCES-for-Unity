using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor.AssetImporters;

namespace MSKCESSupport.Editor
{
    // Parse only the layout needed to locate PPtrs. Offsets are relative to the payload.
    internal sealed class MskcesReferences
    {
        private struct Node
        {
            internal int End;
            internal int Size;
            internal bool Array;
            internal bool Align;
            internal bool Pointer;
            internal bool ContainsPointer;
            internal string Expected;
            internal string Name;
        }

        private readonly Node[] nodes;
        private readonly byte[] data;
        private readonly List<int> offsets = new List<int>();
        private readonly List<string> expected = new List<string>();
        private readonly List<string> guids = new List<string>();
        private const string BuiltinExtra = "Resources/unity_builtin_extra";
        private const string DefaultResources = "library/unity default resources";
        private int position;
        private int mapElement = -1;
        private int spriteData = -1;
        private int atlasPointer = -1;
        private string spriteKey;
        private readonly Dictionary<string, int> spriteFields = new Dictionary<string, int>();
        private readonly Dictionary<string, Dictionary<string, int>> renderMap =
            new Dictionary<string, Dictionary<string, int>>();
        private Dictionary<string, int> currentEntry;

        // Only fixed-size fields shared by SpriteRenderData and SpriteAtlasData.
        private static readonly Dictionary<string, int> RenderSizes = new Dictionary<string, int>
        {
            { "texture", 12 }, { "alphaTexture", 12 }, { "textureRect", 16 },
            { "textureRectOffset", 8 }, { "atlasRectOffset", 8 }, { "uvTransform", 16 },
            { "downscaleMultiplier", 4 }, { "settingsRaw", 4 }
        };

        internal MskcesReferences(byte[] source, int count, byte[] payload)
        {
            data = payload;
            nodes = new Node[count];
            int strings = 72 + count * 32;
            // The two PPtr child names are local even when PPtr<T> is a common string.
            string Local(int index, int field)
            {
                int offset = BitConverter.ToInt32(source, 72 + index * 32 + field);
                if (offset < 0)
                {
                    if (field == 8)
                    {
                        switch (offset & int.MaxValue)
                        {
                            case 155: return "first";
                            case 778: return "second";
                        }
                    }
                    return null;
                }
                int start = strings + offset;
                int end = Array.IndexOf(source, (byte)0, start, Math.Min(128, source.Length - start));
                return end < 0 ? null : Encoding.UTF8.GetString(source, start, end - start);
            }

            for (int i = count - 1; i >= 0; --i)
            {
                int p = 72 + i * 32;
                int end = i + 1;
                bool contains = false;
                while (end < count && source[72 + end * 32 + 2] > source[p + 2])
                {
                    contains |= nodes[end].ContainsPointer;
                    end = nodes[end].End;
                }

                bool pointer = end == i + 3 && nodes[i + 1].End == i + 2 &&
                    nodes[i + 1].Size == 4 && nodes[i + 2].Size == 8 &&
                    Local(i + 1, 8) == "m_FileID" && Local(i + 2, 8) == "m_PathID";
                string type = pointer ? Local(i, 4) : null;
                if (pointer && type == null)
                {
                    // Unity common string offsets for PPtr types.
                    switch (BitConverter.ToInt32(source, p + 4) & int.MaxValue)
                    {
                        case 548: type = "PPtr<Component>"; break;
                        case 564: type = "PPtr<GameObject>"; break;
                        case 581: type = "PPtr<Material>"; break;
                        case 596: type = "PPtr<MonoBehaviour>"; break;
                        case 616: type = "PPtr<MonoScript>"; break;
                        case 633: type = "PPtr<Object>"; break;
                        case 646: type = "PPtr<Prefab>"; break;
                        case 659: type = "PPtr<Sprite>"; break;
                        case 672: type = "PPtr<TextAsset>"; break;
                        case 688: type = "PPtr<Texture>"; break;
                        case 702: type = "PPtr<Texture2D>"; break;
                        case 718: type = "PPtr<Transform>"; break;
                    }
                }
                if (pointer && type != null && (!type.StartsWith("PPtr<", StringComparison.Ordinal) ||
                    !type.EndsWith(">", StringComparison.Ordinal))) pointer = false;
                nodes[i] = new Node
                {
                    Name = Local(i, 8), End = end, Size = BitConverter.ToInt32(source, p + 12),
                    Array = (source[p + 3] & 1) != 0,
                    Align = (BitConverter.ToUInt32(source, p + 20) & 0x4000) != 0,
                    Pointer = pointer, ContainsPointer = pointer || contains,
                    Expected = pointer && type != null ? type.Substring(5, type.Length - 6) : null
                };
            }
            if (!nodes[0].ContainsPointer) return;
            for (int i = 1; i < count; i = nodes[i].End)
            {
                if (nodes[i].Name == "m_RD") spriteData = i;
                if (nodes[i].Name == "m_RenderDataMap" && i + 3 < nodes[i].End && nodes[i + 1].Array)
                    mapElement = i + 3;
            }
            Walk(0);
            if (position != data.Length) throw new InvalidDataException("PPtr layout differs from payload length");
        }

        private void Advance(long size)
        {
            if (size < 0 || size > data.Length - position)
                throw new InvalidDataException("Invalid PPtr field size at " + position);
            position += (int)size;
        }

        private void Walk(int index)
        {
            Node node = nodes[index];
            int startField = position;
            if (node.Name == "m_SpriteAtlas" && node.Pointer) atlasPointer = position;
            if (index == mapElement) currentEntry = new Dictionary<string, int>();
            if (node.Pointer)
            {
                int start = position;
                Advance(12);
                offsets.Add(start);
                expected.Add(node.Expected);
            }
            else if (node.Array)
            {
                int element = index + 2;
                if (element >= node.End || nodes[index + 1].End != element ||
                    nodes[index + 1].Size != 4 || nodes[element].End != node.End)
                    throw new InvalidDataException("Unsupported array at node " + index);
                Advance(4);
                int length = BitConverter.ToInt32(data, position - 4);
                if (length < 0 || length > data.Length - position)
                    throw new InvalidDataException("Invalid array length at node " + index);
                Node item = nodes[element];
                if (item.End == element + 1 && !item.Align && item.Size > 0)
                    Advance((long)length * item.Size);
                else
                    for (int n = 0; n < length; n++) Walk(element);
            }
            else if (node.End == index + 1)
            {
                if (node.Size <= 0) throw new InvalidDataException("Unsupported leaf at node " + index);
                Advance(node.Size);
            }
            else
            {
                for (int child = index + 1; child < node.End; child = nodes[child].End) Walk(child);
            }
            if (node.Align) Advance((-position) & 3);
            int size = position - startField;
            if (size == 24 && node.Name == "m_RenderDataKey")
                spriteKey = Convert.ToBase64String(data, startField, size);
            if (currentEntry != null && index == mapElement + 1 && size == 24)
            {
                string key = Convert.ToBase64String(data, startField, size);
                renderMap[key] = renderMap.ContainsKey(key) ? null : currentEntry;
            }
            if (node.Name != null && RenderSizes.TryGetValue(node.Name, out int wanted) && wanted == size)
            {
                if (currentEntry != null) currentEntry[node.Name] = startField;
                else if (spriteData >= 0 && index > spriteData && index < nodes[spriteData].End)
                    spriteFields[node.Name] = startField;
            }
            if (index == mapElement) currentEntry = null;
        }

        // Player sprites often carry a null texture. Copy the matched atlas rectangle and
        // transform as well as its texture pointer before converting any IDs.
        private void RestoreSpriteData(Dictionary<long, MskcesDirectory.Target> targets, AssetImportContext context)
        {
            if (spriteKey == null || !spriteFields.TryGetValue("texture", out int texture) ||
                BitConverter.ToInt64(data, texture + 4) != 0) return;

            long id = atlasPointer < 0 ? 0 : BitConverter.ToInt64(data, atlasPointer + 4);
            if (atlasPointer >= 0 && BitConverter.ToInt32(data, atlasPointer) != 0) return;
            MskcesReferences found = null;
            Dictionary<string, int> fields = null;
            foreach (var target in targets.Values)
            {
                if (target == null || target.type != "SpriteAtlas" || (id != 0 && id != target.id) ||
                    !File.Exists(target.path)) continue;
                context.DependsOnSourceAsset(target.path);
                var atlas = ReadAtlas(target.path);
                if (atlas == null || !atlas.renderMap.TryGetValue(spriteKey, out var entry) || entry == null)
                    continue;
                if (found != null) return;
                found = atlas;
                fields = entry;
            }
            if (found == null || !fields.TryGetValue("texture", out int source) ||
                BitConverter.ToInt32(found.data, source) != 0 ||
                BitConverter.ToInt64(found.data, source + 4) == 0) return;
            foreach (var field in spriteFields)
            {
                if (fields.TryGetValue(field.Key, out int from))
                    Buffer.BlockCopy(found.data, from, data, field.Value, RenderSizes[field.Key]);
            }
        }

        // Bound the worker cache to one unmodified atlas. Its source dependency handles edits.
        private static string cachedPath;
        private static DateTime cachedTime;
        private static long cachedSize;
        private static MskcesReferences cachedAtlas;

        private static MskcesReferences ReadAtlas(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            if (cachedPath == path && cachedTime == file.LastWriteTimeUtc && cachedSize == file.Length)
                return cachedAtlas;
            byte[] bytes = File.ReadAllBytes(path);
            var doc = new MskcesDocument(bytes);
            if (!doc.CanLoad || doc.ClassId != 687078895) return null;
            var payload = new byte[bytes.Length - doc.Payload];
            Buffer.BlockCopy(bytes, doc.Payload, payload, 0, payload.Length);
            var atlas = new MskcesReferences(bytes, doc.NodeCount, payload);
            cachedPath = path;
            cachedTime = file.LastWriteTimeUtc;
            cachedSize = file.Length;
            cachedAtlas = atlas;
            return atlas;
        }

        internal void Bind(AssetImportContext context)
        {
            if (offsets.Count == 0 || (spriteKey == null &&
                !offsets.Exists(p => BitConverter.ToInt64(data, p + 4) != 0))) return;
            string root = MskcesDirectory.Root(context.assetPath);
            var targets = MskcesDirectory.Read(root);
            if (spriteData >= 0) RestoreSpriteData(targets, context);
            var fileIds = new Dictionary<string, int>();
            int External(string key)
            {
                if (fileIds.TryGetValue(key, out int slot)) return slot;
                guids.Add(key);
                fileIds.Add(key, guids.Count);
                return guids.Count;
            }
            var missing = new HashSet<string>();
            for (int i = 0; i < offsets.Count; i++)
            {
                int offset = offsets[i];
                int file = BitConverter.ToInt32(data, offset);
                long id = BitConverter.ToInt64(data, offset + 4);
                if (id == 0)
                {
                    Array.Clear(data, offset, 4);
                    continue;
                }
                // canonicalKCESBuiltInExternalFileID reserves 1 and 2 in the source layout.
                // The output index depends on the order of all referenced files.
                if (file == 1 || file == 2)
                {
                    int slot = External(file == 1 ? BuiltinExtra : DefaultResources);
                    BitConverter.GetBytes(slot).CopyTo(data, offset);
                    continue;
                }
                if (file == 0 && targets.TryGetValue(id, out var target) &&
                    target != null && target.Accepts(expected[i]) && File.Exists(target.path))
                {
                    int external = 0;
                    long local = 1;
                    if (target.path != context.assetPath)
                    {
                        if (!fileIds.ContainsKey(target.guid)) context.DependsOnSourceAsset(target.path);
                        external = External(target.guid);
                        local = target.local;
                    }
                    BitConverter.GetBytes(external).CopyTo(data, offset);
                    BitConverter.GetBytes(local).CopyTo(data, offset + 4);
                }
                else
                {
                    // Never let an unresolved local ID alias the temporary object's ID.
                    Array.Clear(data, offset, 12);
                    missing.Add(file + "/" + id);
                }
            }
            if (missing.Count != 0 && MskcesDirectory.HasIndex(root))
            {
                foreach (string example in missing)
                {
                    context.LogImportWarning("Unresolved MSKCES references (" + missing.Count +
                        ") including FileID/PathID " + example + " under " + root);
                    break;
                }
            }
        }

        internal void WriteExternals(BinaryWriter writer)
        {
            writer.Write(guids.Count);
            foreach (string guid in guids)
            {
                writer.Write((byte)0);
                if (guid == BuiltinExtra || guid == DefaultResources)
                {
                    var builtin = new byte[16];
                    builtin[8] = guid == BuiltinExtra ? (byte)0x0f : (byte)0x0e;
                    writer.Write(builtin);
                    writer.Write(0);
                    writer.Write(Encoding.UTF8.GetBytes(guid));
                    writer.Write((byte)0);
                    continue;
                }
                // Unity writes the low nibble of each GUID byte first in its textual form.
                for (int j = 0; j < 32; j += 2)
                {
                    int b = Convert.ToByte(guid.Substring(j, 2), 16);
                    writer.Write((byte)((b >> 4) | ((b & 15) << 4)));
                }
                writer.Write(3); // imported asset
                writer.Write((byte)0);
            }
        }
    }
}
