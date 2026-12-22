[English](#english) | [简体中文](#简体中文)

# English

# MSKCES-for-Unity

A Unity Package Manager plugin that lets Unity 2022.3 Editor import `MSKCESO1` standalone Unity objects produced by [MeidoSerialization](https://github.com/MeidoPromotionAssociation/MeidoSerialization).

[What is an .mskces / MSKCESO1 file?](https://github.com/MeidoPromotionAssociation/MeidoSerialization/blob/main/docs/native-unity-object.md#english)

### Requirements

- Unity 2022.3 (verified with Unity 2022.3.62f2)

### Installation

#### Install from disk

Download this repository from [Releases](https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity/releases). In your Unity project, open `Window -> Package Manager`, click `+` in the top-left corner, choose `Add package from disk...`, and select `package.json` in the downloaded repository folder.

#### Install from Git URL

In `Window -> Package Manager`, choose `Add package from git URL...` and enter the repository URL:

```text
https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity.git
```

#### Install from a local path

You can also add a local path to the host project's `Packages/manifest.json`:

```json
{
  "dependencies": {
    "github.meidopromotionassociation.mskcessupport": "file:../../MSKCES-for-Unity"
  }
}
```

After installation the package consists of two folders, `Runtime` and `Editor`. You do not need to open this repository as a Unity project.

### Importing files

Place a `.mskces` file in the host project's `Assets` folder and Unity invokes the importer automatically. The file must use the `.mskces` extension.

The importer can instantiate the following Unity object types (ClassID in parentheses): `Material` (21), `Texture2D` (28), `Mesh` (43), `Shader` (48), `AnimationClip` (74), `AudioClip` (83), `Cubemap` (89), `Font` (128), `Sprite` (213), and `SpriteAtlas` (687078895). Verified with real files: `Texture2D`, `Sprite`, `Mesh`, `Material`, `Shader`, `AnimationClip`, `AudioClip`, and `Cubemap`.

Objects with a ClassID that Unity cannot instantiate are imported as `MskcesOpaqueObject`, which stores the ClassID, type name, and the complete original MSKCESO1 bytes. Unity cannot use such an object directly; the stored bytes are meant for packing back with MeidoSerialization.

Select an opaque asset to inspect its ClassID, type name, and byte count in the Inspector, and use `Export MSKCESO1` to write the original file back to disk.

If loading an otherwise supported object fails, the importer logs a warning and falls back to `MskcesOpaqueObject` so the original bytes are preserved.

Game-native extensions such as `.tex`, `.mmesh`, `.anm`, `.partsatlas`, and `.partsassets` are not registered globally by the plugin, so other assets in the project are unaffected.

To import a file that keeps a game-native extension, select it in the Project window and choose `Assets -> MeidoSerialization -> Import selected MSKCESO1 files`. For each selected file that starts with the `MSKCESO1` magic, the plugin creates a `<original file name>.mskces` copy in the same folder and imports the copy. The original file is left untouched.

### Limitations

Each `.mskces` file is imported as a single SerializedFile.

If an object's PPtr points to another standalone object in the same directory, Unity does not resolve it to a reference to the other source file.

Therefore a standalone imported `Sprite` may have no `Texture2D`, and a `Material` may fall back to `Hidden/InternalErrorShader`. The source file is not modified, and MeidoSerialization's directory repack workflow is unaffected.

### AudioClip preview and AssetBundle

Unity does not automatically read inline audio that trails an object's payload in a SerializedFile as AudioClip resource data. Instead, the importer points `m_Resource.m_Source` at the `.mskces` file itself, and sets `m_Resource.m_Offset` and `m_Resource.m_Size` to the FSB5 byte range inside that file. `m_LoadType` is set to `DecompressOnLoad`.

The importer does not create audio copies under `Library/MskcesImporter/*.resource`. After you copy, rename, or move a `.mskces` file, Unity reimports it and updates the stored path. Renaming the source file does not change the Unity asset GUID or local fileID, so existing `AudioSource.clip` references remain valid.

If an `AudioClip` has no valid inline audio resource, the importer logs a warning and falls back to `MskcesOpaqueObject`.

The `.mskces` asset can be assigned to an AssetBundle with the regular `BuildPipeline.BuildAssetBundles` API. No extra bundle post-processing is required:

```csharp
var build = new AssetBundleBuild
{
    assetBundleName = "kces-audio",
    assetNames = new[] { "Assets/Audio/com3d2_SE001.audioclip.mskces" }
};

BuildPipeline.BuildAssetBundles(
    outputPath,
    new[] { build },
    BuildAssetBundleOptions.ForceRebuildAssetBundle,
    BuildTarget.StandaloneWindows64);
```

# 简体中文

# MSKCES-for-Unity

这是一个标准的 Unity Package Manager 插件。

它让 Unity 2022.3 Editor 能够导入 [MeidoSerialization](https://github.com/MeidoPromotionAssociation/MeidoSerialization) 生成的 `MSKCESO1` 独立 Unity 对象。

[.mskces / MSKCESO1 文件是什么](https://github.com/MeidoPromotionAssociation/MeidoSerialization/blob/main/docs/native-unity-object.md#简体中文)

### 环境要求

- Unity 2022.3（已在 Unity 2022.3.62f2 验证）

### 安装

#### Package Manager 从磁盘安装

从 [Release](https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity/releases) 下载本仓库代码，在 Unity 项目中打开 `Window -> Package Manager`，点击左上角 `+`，选择 `Add package from disk...`，然后选择本仓库目录中的 `package.json`。

#### Package Manager 使用 Git 安装

在 `Window -> Package Manager` 中选择 `Add package from git URL...`，输入仓库地址

```text
https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity.git
```

#### 使用本地路径安装

也可以在宿主项目的 `Packages/manifest.json` 中加入本地路径

```json
{
  "dependencies": {
    "github.meidopromotionassociation.mskcessupport": "file:../../MSKCES-for-Unity"
  }
}
```

安装后，插件由 `Runtime` 和 `Editor` 两个目录组成，不需要打开本仓库作为 Unity 项目。

### 导入文件

把 `.mskces` 文件放入宿主项目的 `Assets` 目录，Unity 会自动调用导入器。（必须带 `.mskces` 后缀）

导入器可以实例化的 Unity 对象类型（括号内为 ClassID）：`Material` (21)、`Texture2D` (28)、`Mesh` (43)、`Shader` (48)、`AnimationClip` (74)、`AudioClip` (83)、`Cubemap` (89)、`Font` (128)、`Sprite` (213) 和 `SpriteAtlas` (687078895)。已用真实文件验证的类型包括 `Texture2D`、`Sprite`、`Mesh`、`Material`、`Shader`、`AnimationClip`、`AudioClip` 和 `Cubemap`。

Unity 暂时无法实例化的 ClassID 会导入为 `MskcesOpaqueObject`，其中保存 ClassID、类型名和完整 MSKCESO1 字节。（意思就是 Unity 识别不了，你导进去了也没用，只能用 MeidoSerialization 打包回去）

选中该资产可以在 Inspector 中查看 ClassID、类型名和字节数，并点击 `Export MSKCESO1` 导出原始文件。

如果受支持的对象加载失败，导入器会记录警告并回退为 `MskcesOpaqueObject`，保留原始字节。

`.tex`、`.mmesh`、`.anm`、`.partsatlas`、`.partsassets` 等游戏原生扩展名不会被插件全局接管，避免影响项目中的其他资源。

选中包含 `MSKCESO1` 魔数的文件，在宿主项目的菜单中选择 `Assets -> MeidoSerialization -> Import selected MSKCESO1 files`，插件会在同一目录下生成一个 `<原文件名>.mskces` 副本并导入，原文件保持不变。

### 限制

每个 `.mskces` 文件按单个 SerializedFile 导入。

一个对象的 PPtr 如果指向同一目录中的另一个独立对象，Unity 不会自动把它解析成另一个源文件的引用。

因此单独导入的 Sprite 可能没有 Texture2D，Material 可能显示 `Hidden/InternalErrorShader`。这不会修改源文件，也不会影响 MeidoSerialization 的目录回包流程。

### AudioClip 试听和 AssetBundle

Unity 不会把 SerializedFile 对象正文末尾的内联音频自动当作 AudioClip 资源读取。插件让 `m_Resource.m_Source` 指向当前 `.mskces` 文件，并让 `m_Resource.m_Offset`、`m_Resource.m_Size` 指向文件内的 FSB5 区间。`m_LoadType` 使用 `DecompressOnLoad`。

插件不会生成 `Library/MskcesImporter/*.resource` 音频副本。复制、重命名或移动 `.mskces` 后，Unity 会重新导入并更新资源路径。原始文件名变化不会改变 Unity 资产 GUID 和本地 fileID，已有 `AudioSource.clip` 引用可以继续使用。

如果 AudioClip 不包含有效的内联音频，导入器会记录警告并回退为 `MskcesOpaqueObject`。

通过 AssetBundle 构建 API 正常指定 `.mskces` 资产即可，插件无需额外的 bundle 后处理：

```csharp
var build = new AssetBundleBuild
{
    assetBundleName = "kces-audio",
    assetNames = new[] { "Assets/Audio/com3d2_SE001.audioclip.mskces" }
};

BuildPipeline.BuildAssetBundles(
    outputPath,
    new[] { build },
    BuildAssetBundleOptions.ForceRebuildAssetBundle,
    BuildTarget.StandaloneWindows64);
```
