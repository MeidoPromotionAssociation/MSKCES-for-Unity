[English](#english) | [简体中文](#简体中文)

# English

# MSKCES-for-Unity

A Unity Package Manager plugin that lets Unity 2022.3 Editor import `MSKCESO1` standalone Unity objects produced by [MeidoSerialization](https://github.com/MeidoPromotionAssociation/MeidoSerialization).

[What is an .mskces / MSKCESO1 file?](https://github.com/MeidoPromotionAssociation/MeidoSerialization/blob/main/docs/native-unity-object.md#english)

### Requirements

- Unity 2022.3 (verified with Unity 2022.3.62f2)

### Installation

#### Install from disk

Download `MSKCES-for-Unity-version.tar.gz` from [Releases](https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity/releases). 

In your Unity project, open `Window -> Package Manager`, click `+` in the top-left corner, choose `Add package from traball...`

#### Install from Git URL

In `Window -> Package Manager`, choose `Add package from git URL...` and enter the repository URL:

```text
https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity.git
```

### Importing files

Place a `.mskces` file in the host project's `Assets` folder and Unity invokes the importer automatically. The file must use the `.mskces` extension. Reserve the `TextAsset` folder for game files as described below.

The importer can instantiate the following Unity object types (ClassID in parentheses): `Material` (21), `Texture2D` (28), `Mesh` (43), `Shader` (48), `AnimationClip` (74), `AudioClip` (83), `Cubemap` (89), `Font` (128), `Sprite` (213).

Objects with a ClassID that Unity cannot instantiate are imported as `MskcesOpaqueObject`, which stores the ClassID, type name, and the complete original MSKCESO1 bytes. Unity cannot use such an object directly; the stored bytes are meant for packing back with MeidoSerialization.

Select an opaque asset to inspect its ClassID, type name, and byte count in the Inspector, and use `Export MSKCESO1` to write the original file back to disk.

If loading an otherwise supported object fails, the importer logs a warning and falls back to `MskcesOpaqueObject` so the original bytes are preserved.

Game-native extensions such as `.tex`, `.mmesh`, `.anm`, `.partsatlas`, and `.partsassets` are not registered globally by the plugin, so other assets in the project are unaffected.

To import a file that keeps a game-native extension, select it in the Project window and choose `Assets -> MeidoSerialization -> Import selected MSKCESO1 files`. For each selected file that starts with the `MSKCESO1` magic, the plugin creates a `<original file name>.mskces` copy in the same folder and imports the copy. The original file is left untouched.

### Game files stored as TextAsset

Keep the original files from the unpacked `TextAsset` directory together in a folder named `TextAsset` under `Assets`. Select that folder, its parent, or individual files in it and choose **Assets → MeidoSerialization → Import game files as TextAssets**. The plugin reads the original files in place. It does not rename or duplicate their bytes. This applies to every file in that directory, including `.model`, `.menuassets`, `.materialassets`, `.pmatassets`, `.kcmenu`, `.kcmat`, `.kcmodel`, `.nei`, `.neimp`, `.undressdat`, `.undresspdat`, `.json`, `.glb`, files with other extensions, and files without an extension.

Unity does not expose a wildcard `ScriptedImporter` and its default importer marks unknown-extension files as `DefaultAsset`, which AssetBundles reject. The menu therefore creates a tiny `.kceslink` importer entry under a sibling `MSKCESText` directory for each selected source. The entry points at the original file and keeps the full game filename as the `TextAsset.name`. The source remains the only copy of the payload. Links are recreated only when missing, and changes to the original file reimport the link through an asset dependency.

For a Unity AssetBundle, include the generated `MSKCESText/*.kceslink` entries and use the original filenames as load keys. Do not add the raw `TextAsset` files to `assetNames`. This builds a Unity bundle only. It does not generate a KCES catalog.

~~~csharp
var paths = MSKCESSupport.Editor.MskcesTextAssets.Prepare(new[] { "Assets/Parts" });
var build = new AssetBundleBuild
{
    assetBundleName = "parts.aba",
    assetNames = paths,
    addressableNames = System.Array.ConvertAll(paths, p =>
        System.IO.Path.GetFileNameWithoutExtension(p))
};
BuildPipeline.BuildAssetBundles(outputPath, new[] { build },
    BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
~~~

### Object references

Keep the type folders from one `unpackAba` output together under a common folder inside `Assets`. Import the referenced objects too. For example, keep `Sprite/icon.tex.mskces`, `SpriteAtlas/pack.partsatlas.mskces` and the corresponding `Texture2D/*.texture2d.mskces` under that folder. TextAsset references resolve through the generated `MSKCESText` entries, while standalone MSKCESO1 objects continue to use `.mskces` files.

After Unity assigns the assets their GUIDs and local file IDs, the importer indexes canonical paths within each group and reimports referring assets. It rewrites only the temporary SerializedFile. For atlas sprites it also looks up the render data by key. The generated index lives in `Library/MskcesImporter`.

Keep the original filenames and use separate roots for different bundles. Renaming a target changes its canonical PathID. The importer handles the two canonical built-in resource IDs (1 and 2). Missing, ambiguous or unsupported targets and other external references are left empty. Adding a missing target refreshes the index.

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

从 [Releases](https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity/releases) 页面下载 `MSKCES-for-Unity-version.tar.gz`。

在您的 Unity 项目中，打开 `Window -> Package Manager`，点击左上角的 `+` 号，然后选择 `Add package from tarball...`。

#### Package Manager 使用 Git 安装

在 `Window -> Package Manager` 中选择 `Add package from git URL...`，输入仓库地址

```text
https://github.com/MeidoPromotionAssociation/MSKCES-for-Unity.git
```

### 导入文件

把 `.mskces` 文件放入宿主项目的 `Assets` 目录，Unity 会自动调用导入器。文件名必须带 `.mskces` 后缀。`TextAsset` 目录专用于下文所述的游戏原始文件。

导入器可以实例化的 Unity 对象类型（括号内为 ClassID）：`Material` (21)、`Texture2D` (28)、`Mesh` (43)、`Shader` (48)、`AnimationClip` (74)、`AudioClip` (83)、`Cubemap` (89)、`Font` (128)、`Sprite` (213) 和 `SpriteAtlas` (687078895)。

Unity 暂时无法实例化的 ClassID 会导入为 `MskcesOpaqueObject`，其中保存 ClassID、类型名和完整 MSKCESO1 字节。（意思就是 Unity 识别不了，你导进去了也没用，只能用 MeidoSerialization 打包回去）

选中该资产可以在 Inspector 中查看 ClassID、类型名和字节数，并点击 `Export MSKCESO1` 导出原始文件。

如果受支持的对象加载失败，导入器会记录警告并回退为 `MskcesOpaqueObject`，保留原始字节。

`.tex`、`.mmesh`、`.anm`、`.partsatlas`、`.partsassets` 等游戏原生扩展名不会被插件全局接管，避免影响项目中的其他资源。

选中包含 `MSKCESO1` 魔数的文件，在宿主项目的菜单中选择 `Assets -> MeidoSerialization -> Import selected MSKCESO1 files`，插件会在同一目录下生成一个 `<原文件名>.mskces` 副本并导入，原文件保持不变。

### 以 TextAsset 打包的游戏原始文件

在 `Assets` 下保留解包得到的 `TextAsset` 目录。插件会直接读取目录中的原文件，不要求扩展名白名单，也不会把内容复制成 `.mskces` 或写入 `MSKCESO1`。因此 `.model`、`.menuassets`、`.materialassets`、`.pmatassets`、`.kcmenu`、`.kcmat`、`.kcmodel` 只是常见例子，`.nei`、`.neimp`、`.undressdat`、`.undresspdat`、JSON、glTF、未知后缀和无后缀文件同样支持。

Unity 没有任意扩展名的 `ScriptedImporter`。为让这些原文件进入 AssetBundle，菜单会在同级 `MSKCESText` 目录生成很小的 `.kceslink` 入口。入口只保存源文件位置，导入时重新读取源文件并把完整原文件名设为 `TextAsset.name`。源文件变化会触发入口重新导入，删除入口不会删除源文件。

构建时只把 `MSKCESText/*.kceslink` 加入 `assetNames`，并使用原文件名作为 `addressableNames`。以下示例生成 Unity AssetBundle，不生成 KCES 的 `.ct` 目录文件。

~~~csharp
var paths = MSKCESSupport.Editor.MskcesTextAssets.Prepare(new[] { "Assets/Parts" });
var build = new AssetBundleBuild
{
    assetBundleName = "parts.aba",
    assetNames = paths,
    addressableNames = System.Array.ConvertAll(paths, p =>
        System.IO.Path.GetFileNameWithoutExtension(p))
};
BuildPipeline.BuildAssetBundles(outputPath, new[] { build },
    BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
~~~

### 对象引用

将同一次 `unpackAba` 解包的各类型目录放在 `Assets` 下的同一根目录中，同时导入引用目标。例如，保留 `Sprite/icon.tex.mskces`、`SpriteAtlas/pack.partsatlas.mskces` 和对应的 `Texture2D/*.texture2d.mskces`。游戏扩展名文件可使用上面的菜单生成导入副本。

Unity 分配 GUID 和本地文件 ID 后，插件按解包目录建立规范路径索引，重新导入引用对象。插件只在临时 SerializedFile 中转换 PPtr，对图集精灵还会按渲染数据键查找对应的贴图和渲染参数。索引缓存在 `Library/MskcesImporter`。

请保留原文件名，不同包使用不同根目录。重命名目标会改变规范 PathID。插件按 MeidoSerialization 的约定处理内置资源 FileID 1 和 2。缺失、有歧义、不支持的目标和其他外部引用会留空。补入目标文件后，插件会更新索引。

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
