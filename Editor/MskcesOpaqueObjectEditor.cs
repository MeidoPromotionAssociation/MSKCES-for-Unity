using System.IO;
using MSKCESSupport;
using UnityEditor;
using UnityEngine;

namespace MSKCESSupport.Editor
{
    /// <summary>
    /// 为 Unity 无法实例化的 MSKCESO1 对象提供查看和导出界面
    /// Provides an inspection and export interface for MSKCESO1 objects Unity cannot instantiate
    /// </summary>
    [CustomEditor(typeof(MskcesOpaqueObject))]
    internal sealed class MskcesOpaqueObjectEditor : UnityEditor.Editor
    {
        /// <summary>
        /// 绘制透明对象资产的检查器
        /// Draws the opaque object asset inspector
        /// </summary>
        public override void OnInspectorGUI()
        {
            MskcesOpaqueObject asset = (MskcesOpaqueObject)target;
            EditorGUILayout.LabelField("ClassID", asset.ClassId.ToString());
            EditorGUILayout.LabelField("Type", asset.TypeName);
            EditorGUILayout.LabelField("Bytes", asset.MskcesBytes == null ? "0" : asset.MskcesBytes.Length.ToString());

            if (GUILayout.Button("Export MSKCESO1"))
            {
                string path = EditorUtility.SaveFilePanel("Export MSKCESO1", "", asset.name + ".mskces", "mskces");
                if (!string.IsNullOrEmpty(path) && asset.MskcesBytes != null)
                {
                    File.WriteAllBytes(path, asset.MskcesBytes);
                    AssetDatabase.Refresh();
                }
            }
        }
    }
}
