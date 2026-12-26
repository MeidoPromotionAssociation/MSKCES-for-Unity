using System;
using System.IO;
using System.Text;
using UnityEditorInternal;
using UnityEditor.AssetImporters;
using Object = UnityEngine.Object;

namespace MSKCESSupport.Editor
{
    /// <summary>
    /// 独立对象的只读文件视图
    /// Read-only file view of a standalone Unity object
    /// </summary>
    internal sealed class MskcesDocument
    {
        internal static readonly byte[] Magic = Encoding.ASCII.GetBytes("MSKCESO1");

        private readonly byte[] bytes;
        private readonly uint flags;
        private readonly int strings;
        private readonly int dependencies;
        private readonly int payloadLength;

        private int audioLoadTypeOffset = -1;
        private int audioSourceStart = -1;
        private int audioSourceEnd = -1;
        private int audioOffsetField = -1;
        private int audioFieldsEnd = -1;
        private bool hasInlineAudio;

        /// <summary>
        /// 解析并校验 MSKCESO1 文件
        /// Parses and validates an MSKCESO1 file
        /// </summary>
        internal MskcesDocument(byte[] sourceBytes)
        {
            if (sourceBytes == null || sourceBytes.Length < 72 || !HasMagic(sourceBytes))
            {
                throw new InvalidDataException("expected an MSKCESO1 file");
            }

            bytes = sourceBytes;
            if (ReadUInt32(8) != 1)
            {
                throw new InvalidDataException("unsupported MSKCESO1 version");
            }

            ClassId = ReadInt32(12);
            flags = ReadUInt32(16);
            NodeCount = ReadCount(20, "TypeTree node count");
            int stringSize = ReadCount(24, "TypeTree string buffer size");
            int dependencyCount = ReadCount(28, "TypeTree dependency count");
            int payloadSize = ReadCount(32, "payload size");
            if (NodeCount == 0 || ClassId == 0 || (flags & ~3u) != 0 || ReadUInt32(68) != 0)
            {
                throw new InvalidDataException("invalid MSKCESO1 ClassID, flags or reserved field");
            }

            strings = checked(72 + NodeCount * 32);
            dependencies = checked(strings + stringSize);
            Payload = checked(dependencies + dependencyCount * 4);
            if (Payload != sourceBytes.Length - payloadSize)
            {
                throw new InvalidDataException("MSKCESO1 section lengths do not match the file size");
            }

            payloadLength = payloadSize;
            int lastZero = FindLastZero(strings, stringSize);
            int previousLevel = -1;
            for (int index = 0; index < NodeCount; index++)
            {
                int nodeOffset = 72 + index * 32;
                int level = bytes[nodeOffset + 2];
                if (level > previousLevel + 1 || (index > 0 && level == 0))
                {
                    throw new InvalidDataException("invalid TypeTree depth at node " + index);
                }

                previousLevel = level;
                ValidateString(ReadInt32(nodeOffset + 4), lastZero);
                ValidateString(ReadInt32(nodeOffset + 8), lastZero);
            }

            int typeOffset = ReadInt32(76);
            TypeName = typeOffset >= 0 ? ReadLocalString(typeOffset) : ClassName(ClassId);

            if (ClassId == 83)
            {
                TryAnalyzeAudioClip();
            }
        }

        internal int ClassId { get; }

        internal int NodeCount { get; }

        internal int Payload { get; }

        internal string TypeName { get; }

        /// <summary>
        /// 判断文件是否以 MSKCESO1 魔数开头
        /// Reports whether a file starts with the MSKCESO1 magic
        /// </summary>
        internal static bool HasMagic(byte[] value)
        {
            if (value == null || value.Length < Magic.Length)
            {
                return false;
            }

            for (int index = 0; index < Magic.Length; index++)
            {
                if (value[index] != Magic[index])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 判断对象是否可以由 Unity 内置 SerializedFile 加载器实例化
        /// Reports whether Unity's built-in SerializedFile loader can instantiate the object
        /// </summary>
        internal bool CanLoad => flags == 0 && (ClassId == 21 || ClassId == 28 || ClassId == 43 || ClassId == 48 ||
            ClassId == 74 || ClassId == 83 || ClassId == 89 || ClassId == 128 || ClassId == 213 || ClassId == 687078895);

        /// <summary>
        /// 写临时 SerializedFile 并加载单个 Unity 对象
        /// Writes a temporary SerializedFile and loads its single Unity object
        /// </summary>
        internal Object Load(AssetImportContext context)
        {
            byte[] payload = BuildPayload(context.assetPath);
            MskcesReferences references = null;
            if (ClassId != 83)
            {
                try
                {
                    references = new MskcesReferences(bytes, NodeCount, payload);
                    references.Bind(context);
                }
                catch (Exception exception) when (exception is InvalidDataException || exception is IOException ||
                    exception is ArgumentException || exception is UnauthorizedAccessException)
                {
                    references = null;
                    payload = BuildPayload(context.assetPath);
                    context.LogImportWarning("Could not resolve MSKCES references. " + exception.Message);
                }
            }
            return LoadPayload(payload, references);
        }

        // Unity 2022.3 TextAsset has a string-only public constructor. Serialize the
        // script as a counted byte array to preserve NULs, invalid UTF-8 and BOMs.
        internal static UnityEngine.TextAsset LoadTextAsset(string name, byte[] data)
        {
            byte[] label = Encoding.UTF8.GetBytes(name);
            int script = checked((4 + label.Length + 3) & ~3);
            var payload = new byte[checked((script + 4 + data.Length + 3) & ~3)];
            BitConverter.GetBytes(label.Length).CopyTo(payload, 0);
            label.CopyTo(payload, 4);
            BitConverter.GetBytes(data.Length).CopyTo(payload, script);
            data.CopyTo(payload, script + 4);
            var asset = TextSchema.LoadPayload(payload, null) as UnityEngine.TextAsset;
            if (asset && asset.GetData<byte>().Length != data.Length)
            {
                Object.DestroyImmediate(asset);
                throw new InvalidDataException("Unexpected TextAsset byte length");
            }
            return asset;
        }

        private static readonly MskcesDocument TextSchema = CreateTextSchema();

        // Unity 2022.3 common string offsets and flags from unity2022TextAssetTypeTree.
        private static MskcesDocument CreateTextSchema()
        {
            using (var output = new MemoryStream())
            using (var writer = new BinaryWriter(output))
            {
                writer.Write(Magic);
                writer.Write(1);
                writer.Write(49);
                writer.Write(0);
                writer.Write(9);
                writer.Write(new byte[48]);
                int index = 0;
                void Node(byte depth, uint type, uint field, int size, int flags, byte array = 0)
                {
                    writer.Write((ushort)1);
                    writer.Write(depth);
                    writer.Write(array);
                    writer.Write(0x80000000u | type);
                    writer.Write(0x80000000u | field);
                    writer.Write(size);
                    writer.Write(index++);
                    writer.Write(flags);
                    writer.Write(0L);
                }

                void StringField(uint field, int flags)
                {
                    Node(1, 0x348, field, -1, flags | 0x8001); // string
                    Node(2, 0x31, 0x31, -1, flags | 0x4001, 1); // Array
                    Node(3, 0xde, 0x31b, 4, flags | 1); // int size
                    Node(3, 0x51, 0x6a, 1, flags | 1); // char data
                }

                Node(0, 0x34f, 0x37, -1, 0x8000); // TextAsset Base
                StringField(0x1ab, 0x80000); // m_Name
                StringField(0x1ea, 0x4000000); // m_Script
                return new MskcesDocument(output.ToArray());
            }
        }

        private Object LoadPayload(byte[] payload, MskcesReferences references)
        {
            string directory = Path.Combine(Path.GetFullPath("Library"), "MskcesImporter");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".asset");
            try
            {
                using (FileStream output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    WriteSerializedFile(output, payload, references);
                }

                Object[] loaded = InternalEditorUtility.LoadSerializedFileAndForget(path);
                return loaded == null || loaded.Length != 1 ? null : loaded[0];
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        /// <summary>
        /// 将音频引用指向源文件内的编码数据，Unity 在加载时解码，构建 AssetBundle 时复制该区间
        /// Reference the encoded audio in the source file so Unity decodes it on load and copies the range into AssetBundles
        /// </summary>
        private byte[] BuildPayload(string assetPath)
        {
            if (ClassId != 83)
            {
                byte[] payload = new byte[payloadLength];
                Array.Copy(bytes, Payload, payload, 0, payload.Length);
                return payload;
            }

            if (!hasInlineAudio)
            {
                throw new InvalidDataException("AudioClip has no valid inline audio resource");
            }

            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(bytes, Payload, audioLoadTypeOffset);
                writer.Write((int)UnityEngine.AudioClipLoadType.DecompressOnLoad);
                int afterLoadType = audioLoadTypeOffset + sizeof(int);
                writer.Write(bytes, Payload + afterLoadType, audioSourceStart - afterLoadType);

                byte[] source = Encoding.UTF8.GetBytes(assetPath);
                writer.Write(source.Length);
                writer.Write(source);
                while ((stream.Position & 3) != 0)
                {
                    writer.Write((byte)0);
                }

                // m_Offset 相对于整个源文件，保留原始 m_Size 以排除尾部对齐字节
                // m_Offset starts at the beginning of the source file and the original m_Size excludes padding
                writer.Write(bytes, Payload + audioSourceEnd, audioOffsetField - audioSourceEnd);
                writer.Write((long)Payload + audioFieldsEnd);
                int afterOffset = audioOffsetField + sizeof(ulong);
                writer.Write(bytes, Payload + afterOffset, audioFieldsEnd - afterOffset);
                return stream.ToArray();
            }
        }

        /// <summary>
        /// 按内嵌 TypeTree 定位音频字段并校验音频区间和对齐填充
        /// Locate audio fields using the embedded TypeTree and validate the audio range and padding
        /// </summary>
        private void TryAnalyzeAudioClip()
        {
            int loadTypeOffset = -1;
            int sourceStart = -1;
            int sourceEnd = -1;
            int offsetField = -1;
            int sizeField = -1;
            int offsetSize = 0;
            int sizeSize = 0;
            string source = null;
            int position = 0;

            try
            {
                int index = 0;
                while (index < NodeCount)
                {
                    index = WalkAudioClipField(index, ref position, ref loadTypeOffset, ref sourceStart,
                        ref sourceEnd, ref source, ref offsetField, ref offsetSize, ref sizeField, ref sizeSize);
                }
            }
            catch (InvalidDataException)
            {
                return;
            }

            if (loadTypeOffset < 0 || sourceStart < loadTypeOffset + sizeof(int) || offsetSize != 8 || sizeSize != 8)
            {
                return;
            }

            if (position > payloadLength || sourceEnd <= sourceStart || offsetField < sourceEnd ||
                offsetField + 8 > sizeField || sizeField + 8 > position)
            {
                return;
            }

            if (!string.IsNullOrEmpty(source))
            {
                return;
            }

            if (ReadPayloadUInt64(offsetField) != 0)
            {
                return;
            }

            ulong size = ReadPayloadUInt64(sizeField);
            int trailing = payloadLength - position;
            if (size == 0 || size > (ulong)trailing || (ulong)trailing - size > 7)
            {
                return;
            }

            for (int padding = position + (int)size; padding < payloadLength; padding++)
            {
                if (bytes[Payload + padding] != 0)
                {
                    return;
                }
            }

            audioLoadTypeOffset = loadTypeOffset;
            audioSourceStart = sourceStart;
            audioSourceEnd = sourceEnd;
            audioOffsetField = offsetField;
            audioFieldsEnd = position;
            hasInlineAudio = true;
        }

        /// <summary>
        /// 按 TypeTree 顺序遍历一个 AudioClip 字段并记录关键字段偏移
        /// Walks one AudioClip field in TypeTree order and records the offsets of key fields
        /// </summary>
        private int WalkAudioClipField(int index, ref int position, ref int loadTypeOffset, ref int sourceStart,
            ref int sourceEnd, ref string source, ref int offsetField, ref int offsetSize, ref int sizeField,
            ref int sizeSize)
        {
            int nodeOffset = 72 + index * 32;
            int level = bytes[nodeOffset + 2];
            int end = SubtreeEnd(index, level);
            int start = position;
            string fieldName = ReadNodeName(nodeOffset);

            if (end > index + 1 && IsStringNode(index, end))
            {
                if (position + 4 > payloadLength)
                {
                    throw new InvalidDataException("truncated AudioClip string length");
                }

                int length = ReadPayloadInt32(position);
                if (length < 0 || length > payloadLength - position - 4)
                {
                    throw new InvalidDataException("invalid AudioClip string length");
                }

                string value = Encoding.UTF8.GetString(bytes, Payload + position + 4, length);
                position = Align4(position + 4 + length);
                if (position > payloadLength)
                {
                    throw new InvalidDataException("truncated AudioClip string padding");
                }

                if (fieldName == "m_Source")
                {
                    sourceStart = start;
                    sourceEnd = position;
                    source = value;
                }

                if ((ReadUInt32(nodeOffset + 20) & 0x4000u) != 0)
                {
                    position = Align4(position);
                }

                return end;
            }

            if (end > index + 1)
            {
                int child = index + 1;
                while (child < end)
                {
                    child = WalkAudioClipField(child, ref position, ref loadTypeOffset, ref sourceStart,
                        ref sourceEnd, ref source, ref offsetField, ref offsetSize, ref sizeField, ref sizeSize);
                }

                if ((ReadUInt32(nodeOffset + 20) & 0x4000u) != 0)
                {
                    position = Align4(position);
                }

                return end;
            }

            int byteSize = ReadInt32(nodeOffset + 12);
            if (byteSize <= 0 || byteSize > payloadLength - position)
            {
                throw new InvalidDataException("invalid AudioClip field size at node " + index);
            }

            if (fieldName == "m_LoadType" && byteSize == 4)
            {
                loadTypeOffset = start;
            }
            else if (fieldName == "m_Offset" && byteSize == 8)
            {
                offsetField = start;
                offsetSize = byteSize;
            }
            else if (fieldName == "m_Size" && byteSize == 8)
            {
                sizeField = start;
                sizeSize = byteSize;
            }

            position += byteSize;
            if ((ReadUInt32(nodeOffset + 20) & 0x4000u) != 0)
            {
                position = Align4(position);
            }

            if (position > payloadLength)
            {
                throw new InvalidDataException("truncated AudioClip field");
            }

            return index + 1;
        }

        private int SubtreeEnd(int index, int level)
        {
            int next = index + 1;
            while (next < NodeCount && bytes[72 + next * 32 + 2] > level)
            {
                next++;
            }

            return next;
        }

        private bool IsStringNode(int index, int end)
        {
            int child = index + 1;
            if (child >= end)
            {
                return false;
            }

            int childOffset = 72 + child * 32;
            int childLevel = bytes[childOffset + 2];
            return (bytes[childOffset + 3] & 1) != 0 && SubtreeEnd(child, childLevel) == end;
        }

        private string ReadNodeName(int nodeOffset)
        {
            int nameOffset = ReadInt32(nodeOffset + 8);
            return nameOffset < 0 ? null : ReadLocalString(nameOffset);
        }

        private int ReadPayloadInt32(int position)
        {
            if (position < 0 || position > payloadLength - 4)
            {
                throw new InvalidDataException("truncated AudioClip integer");
            }

            int offset = Payload + position;
            return bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24;
        }

        private ulong ReadPayloadUInt64(int position)
        {
            if (position < 0 || position > payloadLength - 8)
            {
                throw new InvalidDataException("truncated AudioClip integer");
            }

            int offset = Payload + position;
            uint low = (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
            uint high = (uint)(bytes[offset + 4] | bytes[offset + 5] << 8 | bytes[offset + 6] << 16 | bytes[offset + 7] << 24);
            return ((ulong)high << 32) | low;
        }

        private static int Align4(int value)
        {
            return (value + 3) & ~3;
        }

        /// <summary>
        /// 生成 Unity SerializedFile v22 的元数据和正文
        /// Generates Unity SerializedFile v22 metadata and object data
        /// </summary>
        private void WriteSerializedFile(Stream output, byte[] payload, MskcesReferences references)
        {
            byte[] metadata = BuildMetadata(payload.Length, references);
            long dataOffset = Align16(48 + metadata.Length);
            long fileSize = checked(dataOffset + payload.Length);

            WriteUInt32BE(output, 0);
            WriteUInt32BE(output, 0);
            WriteUInt32BE(output, 22);
            WriteUInt32BE(output, 0);
            output.WriteByte(0);
            output.WriteByte(0);
            output.WriteByte(0);
            output.WriteByte(0);
            WriteUInt32BE(output, checked((uint)metadata.Length));
            WriteInt64BE(output, fileSize);
            WriteInt64BE(output, dataOffset);
            WriteInt64BE(output, 0);
            output.Write(metadata, 0, metadata.Length);
            WriteZeroes(output, checked((int)(dataOffset - 48 - metadata.Length)));
            output.Write(payload, 0, payload.Length);
        }

        /// <summary>
        /// 生成小端 SerializedFile 元数据
        /// Generates little-endian SerializedFile metadata
        /// </summary>
        private byte[] BuildMetadata(int payloadSize, MskcesReferences references)
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                WriteNullString(writer, "2022.3.35f1");
                writer.Write(19u);
                writer.Write((byte)1);
                writer.Write(1);
                writer.Write(ClassId);
                writer.Write((byte)0);
                writer.Write((short)-1);
                if (ClassId == 114)
                {
                    writer.Write(bytes, 36, 16);
                }

                writer.Write(bytes, 52, 16);
                writer.Write(NodeCount);
                writer.Write(dependencies - strings);
                writer.Write(bytes, 72, dependencies - 72);
                writer.Write(ReadInt32(28));
                writer.Write(bytes, dependencies, Payload - dependencies);
                writer.Write(1);
                while ((stream.Position & 3) != 0)
                {
                    writer.Write((byte)0);
                }

                writer.Write(1L);
                writer.Write(0L);
                writer.Write(payloadSize);
                writer.Write(0);
                writer.Write(0);
                if (references == null) writer.Write(0);
                else references.WriteExternals(writer);
                writer.Write(0u);
                writer.Write((byte)0);
                writer.Flush();
                return stream.ToArray();
            }
        }

        private int ReadCount(int offset, string description)
        {
            uint value = ReadUInt32(offset);
            if (value > int.MaxValue)
            {
                throw new InvalidDataException(description + " exceeds the supported range");
            }

            return (int)value;
        }

        private int ReadInt32(int offset)
        {
            return unchecked((int)ReadUInt32(offset));
        }

        private uint ReadUInt32(int offset)
        {
            if (offset < 0 || offset > bytes.Length - 4)
            {
                throw new InvalidDataException("truncated MSKCESO1 integer");
            }

            return (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
        }

        private int FindLastZero(int start, int length)
        {
            for (int index = start + length - 1; index >= start; index--)
            {
                if (bytes[index] == 0)
                {
                    return index;
                }
            }

            return -1;
        }

        private void ValidateString(int offset, int lastZero)
        {
            if (offset < 0)
            {
                return;
            }

            long start = strings + (long)offset;
            if (start < strings || start > lastZero)
            {
                throw new InvalidDataException("TypeTree string offset is outside the local string buffer");
            }
        }

        private string ReadLocalString(int offset)
        {
            long start = strings + (long)offset;
            if (start < strings || start >= dependencies)
            {
                return ClassName(ClassId);
            }

            int end = (int)start;
            while (end < dependencies && bytes[end] != 0)
            {
                end++;
            }

            return Encoding.UTF8.GetString(bytes, (int)start, end - (int)start);
        }

        private static string ClassName(int classId)
        {
            switch (classId)
            {
                case 21: return "Material";
                case 28: return "Texture2D";
                case 43: return "Mesh";
                case 48: return "Shader";
                case 49: return "TextAsset";
                case 74: return "AnimationClip";
                case 83: return "AudioClip";
                case 89: return "Cubemap";
                case 128: return "Font";
                case 213: return "Sprite";
                case 687078895: return "SpriteAtlas";
                default: return "Type_" + classId;
            }
        }

        private static long Align16(long value)
        {
            return checked((value + 15) & ~15L);
        }

        private static void WriteNullString(BinaryWriter writer, string value)
        {
            writer.Write(Encoding.UTF8.GetBytes(value));
            writer.Write((byte)0);
        }

        private static void WriteZeroes(Stream stream, int count)
        {
            for (int index = 0; index < count; index++)
            {
                stream.WriteByte(0);
            }
        }

        private static void WriteUInt32BE(Stream stream, uint value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private static void WriteInt64BE(Stream stream, long value)
        {
            ulong raw = unchecked((ulong)value);
            for (int shift = 56; shift >= 0; shift -= 8)
            {
                stream.WriteByte((byte)(raw >> shift));
            }
        }
    }
}
