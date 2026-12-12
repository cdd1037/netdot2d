# Linux 单可执行文件发布（实验）

这里记录的是仅在 **Linux x64** 验证的实验，不是[普通 .NET 单文件发布](development.md#单文件与原生桥)。普通发布可以让 .NET 嵌入原生桥，但 `pack.ndpack` 仍在程序旁。这个实验的交付物是一个可执行文件：JIT 和 Native AOT 都把游戏、`ndpack` 和同一份预编译原生桥放进去，玩家不需要另放资源包或 `.so`。

## 发布步骤

1. 用导入 `NetDot2D.Game.props` 的游戏项目发布；它会编译生成的绑定，并在输出目录生成 `pack.ndpack` 和原生桥。不必另外组装资源包。需要分发的声明可以随包保留在 `res://licenses/`，并在游戏里提供查看入口。
2. 先生成 **Linux x64 自包含可执行文件**。JIT 由 .NET 打包托管程序集，关闭 `IncludeNativeLibrariesForSelfExtract`，把原生桥交给 NetDot2D。AOT 直接生成原生可执行文件，不用 JIT 的 SingleFile。两者都复用预编译原生桥；AOT 发布仍需本机 C 链接工具链。以下是体积对照使用的设置，节点裁剪仍是可选项。

```sh
dotnet publish ./Game.csproj -c Release -r linux-x64 --self-contained true -o ./out/jit \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=false \
  -p:PublishTrimmed=true -p:NetDot2DTrimNodes=true

dotnet publish ./Game.csproj -c Release -r linux-x64 --self-contained true -o ./out/aot \
  -p:PublishAot=true -p:PublishTrimmed=true -p:NetDot2DTrimNodes=true
```

3. 从仓库根目录把程序、资源包、原生桥合成一个文件。示例采用 JIT 的宿主，换成 `./out/aot/Game` 就是 AOT。只分发最后的 `Game`，不要把中间的发布目录一起发。

```sh
dotnet run --project tools/NetDot2D.Cli -- dev pack embed ./out/jit/Game ./out/jit/pack.ndpack ./out/jit/libnetdot2d.so ./Game
```

如需压缩 AOT 宿主，先用 UPX 压宿主，再执行嵌入步骤。不要用 UPX 压 JIT 的 .NET 单文件产物：Linux x64 实测虽能生成压缩文件，.NET 启动时却无法读取它的 bundle。

## 启动和缓存

单文件尾部存放原样的 `ndpack`、Brotli 压缩的原生桥和定位尾标。尾标记录长度和原生桥的 SHA-256。贴图、字体和 OGV 从可执行文件按偏移直接读，不把整个 `ndpack` 解到磁盘。启动优先使用显式传入的资源包，其次是内嵌包，最后才找同目录的 `pack.ndpack` 或 `pack/`。外部资源包可以替换素材，不能替换程序内的原生桥。

原生桥用 Brotli（.NET `CompressionLevel.Optimal`）从 **5.06 MiB 压到 2.41 MiB**。首次启动将它解到 `$XDG_CACHE_HOME/NetDot2D-single-file/`；未设置有效的绝对路径时，使用 `~/.cache/NetDot2D-single-file/`。缓存文件按原生桥的 SHA-256 命名，后缀是 `.so`。

再次启动时核对缓存文件的大小和 SHA-256；通过就直接加载，不重复解压或写盘。缓存缺失或内容不匹配时，从程序内重新解出并校验，再替换缓存。JIT 和 AOT 携带同一份桥时可以复用同一缓存。缓存目录须可写、允许加载共享库，且不允许其他用户访问。这里的哈希用于检查字节和区分缓存版本，不是可执行文件签名。

## Linux x64 实测

同一个含 OGV、PNG、字体和声明的测试包。三版都只分发一个文件，均能无参数启动并播完 OGV；离屏画面和 PCM 逐字节一致。

| 发布方式 | 可执行文件大小 |
| --- | ---: |
| JIT：.NET 单文件压缩 + 裁剪 | 15.63 MiB |
| Native AOT | 8.28 MiB |
| Native AOT：嵌入前用 UPX 5.3.1 压缩宿主 | 4.59 MiB |

原生桥准备阶段用同一份库测了 70 轮。每轮首次准备都使用空的应用缓存目录，随后复用该目录测命中；没有清空操作系统文件缓存。

| 操作 | 中位耗时 | P95 |
| --- | ---: | ---: |
| 首次准备：Brotli 解压、写文件、SHA-256 校验 | 22.75 ms | 27.73 ms |
| 只解压，不写文件 | 17.98 ms | 22.00 ms |
| 只写入已解压的数据，走系统文件缓存 | 0.92 ms | 1.33 ms |
| 缓存命中：读取并核对大小和 SHA-256 | 3.50 ms | 3.80 ms |

这些数值不含加载共享库、游戏逻辑或 GPU 初始化，也不代表物理冷盘写入耗时。当前保留逐次校验：约 3.5 ms，可以发现缓存文件本身损坏。

## 和 Godot 4.8 的区别

- **资源**：Godot 可以把 PCK 放进可执行文件，运行时按索引和偏移直读；NetDot2D 的 `ndpack` 用同一思路，两种格式不互通。 [Godot PCK 读取源码](https://github.com/godotengine/godot/blob/4.8-stable/core/io/file_access_pack.cpp#L203-L305)
- **发布产物**：Godot 桌面版可选择嵌入 .NET 发布产物，默认关闭。在开启时，导出器用原始字节写入 DLL 等文件，PCK 写入时不再压缩。NetDot2D 则专门用 Brotli 压预编译原生桥，托管部分交给 JIT 或 AOT 的发布流程。 [Godot .NET 导出选项](https://github.com/godotengine/godot/blob/4.8-stable/modules/mono/editor/GodotTools/GodotTools/Export/ExportPlugin.cs#L83-L96) · [嵌入源码](https://github.com/godotengine/godot/blob/4.8-stable/modules/mono/editor/GodotTools/GodotTools/Export/ExportPlugin.cs#L365-L391) · [Godot PCK 写入源码](https://github.com/godotengine/godot/blob/4.8-stable/editor/export/editor_export_platform.cpp#L389-L431)
- **缓存检查**：Godot 为每个 .NET 文件生成 SHA-512 清单。桌面运行时比较包内和缓存里的清单，一致就复用；不逐个重新哈希缓存 DLL。NetDot2D 只有一份要解出的原生桥，每次检查实际文件。清单比较少读很多数据，但不能发现清单未变时缓存 DLL 本身损坏。 [Godot 缓存源码](https://github.com/godotengine/godot/blob/4.8-stable/modules/mono/godotsharp_dirs.cpp#L175-L209)

## 复现与平台边界

打包验证见[测试说明](../tests/packaging/single-executable/README.md)。Linux 玩家机仍需可用的 Vulkan 驱动。Windows 和 macOS 可以用标准 .NET 单文件选项嵌入原生桥；把资源包也追加进程序的这条实验路径仍只适用于 Linux ELF。
