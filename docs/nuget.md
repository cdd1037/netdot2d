# NuGet 包与 C# 引擎开发

游戏日常运行和发布请用 [游戏自己的 .NET 项目](../README.md#接入一个游戏)。本页面向直接嵌入托管库或维护引擎和原生包的人。

- **NetDot2D.Native**：C# 互操作绑定和预编译原生桥。SDL3 静态编入桥，不另带 SDL3 动态库。首批预发行包覆盖 `linux-x64`、`win-x64`、`osx-arm64`，包含文件对话框、音频、文字，以及 MP3、JPEG、WebP、SVG、Xiph Vorbis 和 OGV。
- **NetDot2D**：`NetDot2D.Contract.dll`、`NetDot2D.Compatibility.dll` 与 `NetDot2D.Runtime.dll`。包含 Godot 兼容 API、场景、资源包、渲染调度和混音逻辑；游戏构建使用包内同版导出器与 MSBuild 集成。它依赖一个确切版本的 `NetDot2D.Native`，不包含第二份原生文件。

旧的 `0.2.0-preview.1` 不包含本文所述的自动游戏接入。普通构建和玩家发布取托管包声明的确切原生版本；源码宿主在 `tools/nuget/release-version.txt` 固定原生包版本。系统 Vulkan 驱动不包含在 NuGet 包内。

## 引擎贡献者：直接改 C# 源码

从仓库根目录运行。只需 .NET SDK 10，不需要 CMake、C/C++ 编译器、SDL 开发库或 Vulkan SDK：

```sh
dotnet build src/Runtime -p:NetDot2DNativeVersion=0.2.0-preview.6 -p:NetDot2DAudio=true -p:NetDot2DText=true
dotnet run --project tests/unit -p:NetDot2DNativeVersion=0.2.0-preview.6
```

`NetDot2DNativeVersion` 固定原生包版本。包在本地源或团队源时，在上述命令中加 `-p:RestoreAdditionalProjectSources=/path/to/feed`，并指定该源实际版本。只改托管代码时可以一直复用同一原生包；改 C/C++、SDL 或原生功能配置时才需要重建原生桥。原生 ABI 不兼容变更需要升 ABI 版本；引擎启动时会检查 ABI 和原生功能。

调试引擎内置探针时可向运行器传 `-p:NetDot2DPack=/path/to/export`。外部游戏由[自己的宿主项目](development.md#游戏自己的-net-项目)构建和发布。运行编译得到的 `NetDot2D.Runtime.dll` 时，图形运行需要可用的 Vulkan 驱动。内置着色器和已有导出包不需要 shaderc，只有构建阶段处理项目外置着色器才需要。若不传 `NetDot2DNativeVersion`，项目默认引用仓库里的互操作源码；原生二进制仍由 CLI/CMake 工作流或手动准备。

## 高级用法：只使用运行库

不指定 Godot 工程目录且项目目录没有 `project.godot` 时，不自动运行导出。可在 .NET 10 控制台项目里引用 `NetDot2D`，把同版导出器生成的 `Bindings.g.cs` 和游戏脚本编进该项目。入口可用：

```csharp
return NetDot2D.Runtime.Bindings.Run(args);
```

没有 C# 场景脚本时，可调用 `Player.Run(args)`。发布示例：

```sh
dotnet add package NetDot2D --version 0.2.0-preview.6
dotnet publish -c Release -r linux-x64 --self-contained false
dotnet bin/Release/net10.0/linux-x64/publish/Game.dll /path/to/game.ndpack
```

Windows D3D12 和 macOS Metal 可通过发布配置启用。未选择时仍发布 Vulkan；`dotnet run` 和 `dotnet build` 不读取此设置，也不需要下面的转换工具。

```sh
dotnet publish -c Release -r win-x64 -p:NetDot2DPublishBackend=d3d12
dotnet publish -c Release -r osx-arm64 -p:NetDot2DPublishBackend=metal
```

也可在对应的 `.pubxml` 设置 `NetDot2DPublishBackend`。发布需保留构建步骤（不要用 `--no-build`），以便同时支持旁置与内嵌资源包。需要含对应后端的新版本 `NetDot2D.Native`；已有的仅 Vulkan 原生桥不能运行新格式。

- **D3D12**：构建主机需要 [SPIRV-Cross](https://github.com/KhronosGroup/SPIRV-Cross) 和 [DXC](https://github.com/microsoft/DirectXShaderCompiler/releases)。Windows 或 Linux 均可生成 DXIL。macOS 交叉发布可提供自备的 DXC，也可在 Windows 或 Linux CI 发布。
- **Metal**：构建主机只需要 SPIRV-Cross。包内是 MSL，由玩家系统的 Metal 编译；不需要 DXC、Xcode 或 MoltenVK。
- 工具从 `PATH` 查找，也可用 `NETDOT2D_SPIRV_CROSS`、`NETDOT2D_DXC` 指定可执行文件。它们只在对应发布目标使用，不会打进游戏。
- 支持原生透明子窗需要含对应后端透明支持的原生桥。D3D12 走 DirectComposition，Metal 走 Cocoa 合成；见[原生子窗说明](runtime.md)。

引擎维护者可按需运行 `tests/workflow/PublishBackends/check.sh d3d12|metal|vulkan`（选择其一）。默认只检查发布产物；在目标系统加 `--run` 验证离屏像素，加 `--live` 则还测试桌面主窗启动、缩放和原生子窗开关。离屏通过不代表桌面窗口已验证。

发布目录会携带对应平台的原生桥（含 SDL3），无需手动拷贝。目录资源包同样可用。独立导出仍由 CLI 负责；从源码构建原生桥只在修改桥或定制原生功能时需要，与托管编译方式无关。

## 可选节点裁剪

默认不开。引用支持该选项的 NetDot2D NuGet，并用同版 CLI 重新导出、编入 `Bindings.g.cs`。入口保持 `Bindings.Run(args)`，只在自包含发布时添加：

```sh
dotnet publish -c Release -r linux-x64 --self-contained true -p:NetDot2DTrimNodes=true -p:PublishTrimmed=true
```

`NetDot2DTrimNodes` 选择按资源包的主场景和附加场景生成的节点工厂，`PublishTrimmed` 让 .NET 在还原时准备裁剪工具并在发布时执行完整裁剪。脚本直接创建的节点仍由 .NET 可达性判断。游戏发布时裁剪预编译的 C# DLL，不重编引擎、不改变原生包，也不要求 AOT。若要在发布后换入含新节点类型的场景包，请使用默认的完整工厂。旧预发行包不识别这一开关。

## 维护者：发布或打包

GitHub Actions 的 `.github/workflows/ci.yml` 负责构建各平台全功能原生桥、打包并发布。通过变更 `tools/nuget/release-version.txt` 推送到 `main`，或从 `main` 手动运行工作流发起发布。发布 job 使用 `nuget` 环境和 NuGet.org Trusted Publishing（包所有者 `cdd`），不需要在仓库里保存长期 NuGet API 密钥。

本地只做 Linux x64 验证时，可以从源码构建一个全功能原生桥：

```sh
dotnet run --project tools/NetDot2D.Cli -- dev native bridge ./dist/bridge --embed-sdl --profile full mp3 jpeg webp svg xiph_vorbis ogv
tools/nuget/pack.sh native ./dist/bridge ./dist/feed 0.2.0-local.1
tools/nuget/pack.sh managed ./dist/feed 0.2.0-local.1 0.2.0-local.1
```

如果已有预编译产物，则用 `tools/nuget/pack.sh native-assets ASSET_ROOT LOCAL_FEED VERSION` 打包；`ASSET_ROOT` 中按 `runtimes/<RID>/native/` 放各平台原生桥，许可证放在 `licenses/`。从源码构建原生桥需要 CMake 和 C/C++ 工具链；打包和重打托管包只需 .NET SDK。原生不变时只需重跑 `managed`，提高托管包版本并继续引用原生包的原版本。不要复用同一版本号覆盖本地包，以免命中 NuGet 缓存。

源码生成器面向游戏 SDK 内的 C# 编译器。生成器以自己的私有 Roslyn 包引用定义编译基线，并放在 NuGet 的 `analyzers/dotnet/cs/`；游戏不用引用 Roslyn。升级这条基线前，先用最低受支持的 .NET SDK 从打好的包构建带 `[Signal]` 的游戏。

## 回归

Linux x64 上运行 `tests/packaging/check.sh /path/to/full-bridge`，使用 full + OGV 原生桥（SDL 内嵌或独立均可），需 .NET SDK、Python 3、FFmpeg 和可用的 Vulkan 驱动。它从空 NuGet 缓存验证包依赖、包消费和引擎源码重建，并检查导出 C# 字段、OGV 画面、PCM 与播放结束。游戏发布和引擎源码构建阶段只在 PATH 提供 `dotnet`。


原生 NuGet 自身始终包含许可证声明。游戏作者用 `dotnet publish` 时，默认不复制声明文件；指定 `-p:NetDot2DIncludeNotices=true` 或在游戏项目设置 `<NetDot2DIncludeNotices>true</NetDot2DIncludeNotices>`，可把汇总的原生声明复制到发布目录。项目其他依赖和素材的声明仍由作者补充。
