using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MSKCESSupport.Editor
{
    /// <summary>
    /// 将 MSKCESO1 文件转换为 Unity 编辑器可以加载的 SerializedFile，再把其中的对象交给 AssetDatabase
    /// Converts an MSKCESO1 file into a Unity-loadable SerializedFile and passes its objects to the AssetDatabase
    /// </summary>
    [ScriptedImporter(6, "mskces")]
    public sealed class MskcesImporter : ScriptedImporter
    {
        /// <summary>
        /// 导入单个 MSKCESO1 文件
        /// Imports one MSKCESO1 file
        /// </summary>
        public override void OnImportAsset(AssetImportContext context)
        {
            context.DependsOnSourceAsset(context.assetPath);
            // A literal .mskces file under TextAsset is game data, not an MSKCESO1 object.
            if (MskcesTextAssets.InTextFolder(context.assetPath))
            {
                MskcesTextAssets.Import(context, context.assetPath);
                return;
            }

            byte[] sourceBytes = File.ReadAllBytes(context.assetPath);
            MskcesDocument document;
            try
            {
                document = new MskcesDocument(sourceBytes);
            }
            catch (Exception exception)
            {
                throw new InvalidDataException("Invalid MSKCESO1 file: " + exception.Message, exception);
            }

            UnityEngine.Object mainObject = null;
            try
            {
                if (document.CanLoad)
                {
                    mainObject = document.Load(context);
                }
            }
            catch (Exception exception)
            {
                context.LogImportWarning($"Could not load MSKCESO1 ClassID {document.ClassId}. Keeping the original bytes. {exception.Message}");
            }

            if (mainObject == null)
            {
                MskcesOpaqueObject opaque = ScriptableObject.CreateInstance<MskcesOpaqueObject>();
                opaque.Initialize(document.ClassId, document.TypeName, sourceBytes);
                context.AddObjectToAsset("main", opaque);
                context.SetMainObject(opaque);
                return;
            }

            mainObject.hideFlags = HideFlags.None;
            context.AddObjectToAsset("main", mainObject);
            context.SetMainObject(mainObject);
        }
    }

    /// <summary>
    /// 为保留游戏扩展名的 MSKCESO1 文件创建可自动导入的副本
    /// Creates an automatically imported copy for an MSKCESO1 file that keeps a game-defined extension
    /// </summary>
    internal static class MskcesImportMenu
    {
        private const string ImportMenuPath = "Assets/MeidoSerialization/Import selected MSKCESO1 files";

        /// <summary>
        /// 判断当前选择中是否有可以复制的 MSKCESO1 文件
        /// Determines whether the current selection contains an MSKCESO1 file that can be copied
        /// </summary>
        [MenuItem(ImportMenuPath, true)]
        private static bool ValidateImportSelectedFiles()
        {
            return Selection.assetGUIDs.Any(guid => IsMskcesFile(AssetDatabase.GUIDToAssetPath(guid)));
        }

        /// <summary>
        /// 为选中的文件生成带 .mskces 后缀的导入副本
        /// Creates .mskces import copies for the selected files
        /// </summary>
        [MenuItem(ImportMenuPath)]
        private static void ImportSelectedFiles()
        {
            bool changed = false;
            foreach (string guid in Selection.assetGUIDs)
            {
                string sourcePath = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsMskcesFile(sourcePath))
                {
                    continue;
                }

                string targetPath = AssetDatabase.GenerateUniqueAssetPath(sourcePath + ".mskces");
                File.Copy(sourcePath, targetPath, false);
                changed = true;
                Debug.Log("Imported MSKCESO1 copy " + targetPath, AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(sourcePath));
            }

            if (changed)
            {
                AssetDatabase.Refresh();
            }
        }

        /// <summary>
        /// 判断文件是否含有 MSKCESO1 魔数
        /// Determines whether a file starts with the MSKCESO1 magic
        /// </summary>
        private static bool IsMskcesFile(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || AssetDatabase.IsValidFolder(assetPath) ||
                MskcesTextAssets.InTextFolder(assetPath) ||
                string.Equals(Path.GetExtension(assetPath), ".mskces", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string fullPath = Path.GetFullPath(assetPath);
            if (!File.Exists(fullPath))
            {
                return false;
            }

            byte[] magic = new byte[8];
            using (FileStream stream = File.OpenRead(fullPath))
            {
                return stream.Read(magic, 0, magic.Length) == magic.Length && MskcesDocument.HasMagic(magic);
            }
        }
    }

}
