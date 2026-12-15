# 发布游戏

[接入游戏](game.md) · [命令行与诊断](cli.md) · [引擎 NuGet 发包](releases.md)

以下命令从含 `project.godot` 的游戏根目录执行，假定宿主是 `netdot2d/Game.csproj`。先选目标平台和图形后端，再决定如何分发 .NET 运行时、原生库和资源包。各选项也可以写进游戏项目或发布配置 `.pubxml`。

## 先发布一个可运行目录

下面以 Windows x64 为例。命令会带上 .NET 运行时和已知组件的声明。把整个 `dist/win-x64` 目录复制到测试机，直接运行其中的 `Game.exe`。

```sh
dotnet publish netdot2d/Game.csproj -c Release -r win-x64 --self-contained true -p:NetDot2DIncludeNotices=true -o dist/win-x64
```

Linux x64 和 Apple Silicon 分别将 `-r` 改为 `linux-x64`、`osx-arm64`，并使用不同输出目录。若目标机已有 .NET 10，可用 `--self-contained false`。自包含发布仍需目标系统提供对应的图形驱动和系统依赖。Windows 还要检查相同架构的 Visual C++ 运行库。

## 选择图形后端

`dotnet run` 和 `dotnet build` 使用 Vulkan。`NetDot2DPublishBackend` 只在 `dotnet publish` 时决定如何转换游戏着色器。每次切换后端都保留构建步骤。

| 目标 | `NetDot2DPublishBackend` | 构建机额外工具 | 玩家端 |
| --- | --- | --- | --- |
| 三个桌面目标 | `vulkan`，默认 | 无需后端转换工具 | 可用的 Vulkan 实现。macOS 使用 MoltenVK |
| Windows x64 | `d3d12` | SPIRV-Cross、DXC | D3D12，使用已生成的 DXIL |
| macOS arm64 | `metal` | SPIRV-Cross | Metal 在本机编译 MSL，无需 MoltenVK |

```sh
dotnet publish netdot2d/Game.csproj -c Release -r win-x64 -p:NetDot2DPublishBackend=d3d12 -o dist/d3d12
dotnet publish netdot2d/Game.csproj -c Release -r osx-arm64 -p:NetDot2DPublishBackend=metal -o dist/metal
```

- 构建工具从 `PATH` 查找。也可用 `NETDOT2D_SPIRV_CROSS` 和 `NETDOT2D_DXC` 指向 [SPIRV-Cross](https://github.com/KhronosGroup/SPIRV-Cross) 与 [DXC](https://github.com/microsoft/DirectXShaderCompiler/releases) 可执行文件。目标是 D3D12 时，构建机也必须能运行 DXC。
- 若项目使用外置 `.gdshader`，还需在构建机上[准备 shaderc](cli.md#离线准备着色器编译器)。这些编译工具都不需要分发给玩家。
- macOS 的 Vulkan 包可用 `-p:NetDot2DMoltenVk=/absolute/path/libMoltenVK.dylib` 随程序复制动态库。运行时也可用 `SDL_VULKAN_LIBRARY` 指定加载路径。使用 Metal 时跳过这一步。

## 资源包放在哪里

默认在程序旁生成 `pack.ndpack`。它包含场景、已处理的素材和着色器。设置 `NetDot2DEmbedPack=true` 可将同一份包嵌入游戏程序集，省去重复的外部文件。

```sh
dotnet publish netdot2d/Game.csproj -c Release -r win-x64 --self-contained true -p:NetDot2DEmbedPack=true -o dist/embedded
```

两种布局复用同一份中间资源包。字体和 OGV 可以在包内分段读取。使用自定义入口时可显式指定外部包，详见[加载顺序](cli.md#运行游戏并截图)。

使用 **`--no-build`** 时，运行器程序集、脚本绑定、嵌入设置、裁剪选项和已编入的素材都要与上次成功编译匹配。外置包可单独更新不影响绑定的素材。遇到 `Remove --no-build` 提示就重新发布，并保留构建步骤。D3D12 和 Metal 发布都需要构建。

## 单文件、裁剪和 AOT

| 目标 | 设置 | 需要注意 |
| --- | --- | --- |
| 合并托管发布文件 | `PublishSingleFile=true` | 默认仍有独立原生库，资源包的位置由 `NetDot2DEmbedPack` 决定 |
| 在单文件发布中携带原生库 | 再设 `IncludeNativeLibrariesForSelfExtract=true` | 启动时由 .NET 解出原生库。显式提供的 MoltenVK 仍旁置 |
| 减少未用节点代码 | `NetDot2DTrimNodes=true` 和 `PublishTrimmed=true` | 保持 `TrimMode=full`。发布后换入含额外节点类型的包可能无法创建节点 |
| 编译为本机程序 | `PublishAot=true` | 需要目标平台的 Native AOT 工具链和链接器。原生桥与素材仍按各自设置分发 |

**节点裁剪**适合已确定资源集合的游戏。导出器根据入口场景及额外场景生成节点工厂，.NET 裁剪器按可达性保留脚本直接创建的类型。通用工厂默认保留全部支持的节点。以下示例适用于使用 `Bindings.Run(args)` 的 NuGet 宿主。

```sh
dotnet publish netdot2d/Game.csproj -c Release -r linux-x64 --self-contained true -p:NetDot2DTrimNodes=true -p:PublishTrimmed=true -o dist/trimmed
```

**Native AOT** 可单独使用。下面的 Windows 示例还嵌入了资源包。

```sh
dotnet publish netdot2d/Game.csproj -c Release -r win-x64 -p:PublishAot=true -p:NetDot2DEmbedPack=true -o dist/aot
```

## 分发前检查

1. 在目标系统启动发布目录中的程序。检查实际后端、主场景、字体、声音、输入法和窗口缩放。跨平台生成文件只能证明打包完成。
2. 使用[离屏截图](cli.md#运行游戏并截图)核对画面，另在桌面测试焦点、原生子窗口和高 DPI。若启用节点裁剪，逐个进入动态场景。
3. 核对 `pack.ndpack` 或嵌入资源、平台原生库、所需运行时与[第三方声明](../licenses/README.md)。确认发布目录中没有开发路径标记 `netdot2d.devroot`。
4. 根据游戏的发行方式准备 Windows 窗口子系统（`OutputType=WinExe`）、macOS 应用包、签名或安装程序。
