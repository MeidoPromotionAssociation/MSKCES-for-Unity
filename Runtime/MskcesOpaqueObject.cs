using UnityEngine;

namespace MSKCESSupport
{
    /// <summary>
    /// 保存 Unity 编辑器暂时无法实例化的 MSKCESO1 对象
    /// Stores an MSKCESO1 object that the Unity editor cannot instantiate yet
    /// </summary>
    public sealed class MskcesOpaqueObject : ScriptableObject
    {
        [SerializeField]
        private int classId;

        [SerializeField]
        private string typeName;

        [SerializeField]
        private byte[] mskcesBytes;

        /// <summary>
        /// Unity ClassID
        /// Unity ClassID
        /// </summary>
        public int ClassId => classId;

        /// <summary>
        /// Unity 类型名或未知类型的 ClassID 名称
        /// Unity type name or the ClassID name for an unknown type
        /// </summary>
        public string TypeName => typeName;

        /// <summary>
        /// MSKCESO1 原始文件字节
        /// Original MSKCESO1 file bytes
        /// </summary>
        public byte[] MskcesBytes => mskcesBytes;

        /// <summary>
        /// 初始化透明对象资产的编辑器数据
        /// Initializes the editor data stored by the opaque asset
        /// </summary>
        public void Initialize(int objectClassId, string objectTypeName, byte[] sourceBytes)
        {
            classId = objectClassId;
            typeName = objectTypeName ?? string.Empty;
            mskcesBytes = sourceBytes == null ? null : (byte[])sourceBytes.Clone();
            name = string.IsNullOrEmpty(typeName) ? "MSKCESO1 Object" : typeName;
        }
    }
}
