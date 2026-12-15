# 引擎开发与测试

[代码结构](architecture.md) · [原生构建](native.md) · [NuGet 发包](releases.md)

本页的命令从引擎仓库根目录运行。只开发游戏时，请从[接入游戏](game.md)开始。

## 托管构建

安装 .NET SDK 10 后即可构建托管项目并运行单元检查。这些检查不打开图形窗口，也不要求安装 Godot、CMake 或 Vulkan SDK。

```sh
dotnet build NetDot2D.slnx
dotnet run --project tests/unit --no-build
```

[托管 CI](../.github/workflows/checks.yml) 使用 Release 配置并启用音频与文字。复现 CI 或只运行某些模块时，保证构建和运行使用同一配置。

```sh
dotnet build NetDot2D.slnx -c Release -p:NetDot2DAudio=true -p:NetDot2DText=true
dotnet run --project tests/unit -c Release --no-build
dotnet run --project tests/unit -c Release --no-build -- --list
dotnet run --project tests/unit -c Release --no-build -- scene rendering
```

`--list` 列出可用模块。名称不匹配时退出码为 2。各模块负责什么、改代码后优先验证哪里，见[模块表](architecture.md#从编辑到运行)。

## 离屏冒烟

```sh
dotnet run --project tools/NetDot2D.Cli -- check smoke
```

命令会临时构建按钮样例，使用 SDL 离屏视频和虚拟音频驱动捕获画面。成功时输出 `Quick start smoke passed`。需要可用的 Vulkan 实现，内置样例无需下载 shaderc。要检查真实窗口和点击行为，直接[运行样例宿主](../README.md#试跑内置样例)。

### 截图与交互测试

普通 `capture` 直接截图。只有包含样例的测试构建才编入 [SampleCapture](../tests/lib/SampleCapture.cs)。测试脚本在单次运行中设置 `NETDOT2D_TEST_CAPTURE`，不设置时不注入操作。

- [SampleScenes](../tests/workflow/SampleScenes/check.sh) 对照原始画面、固定点击序列（`clicks`）、焦点切换（`ui`）和文字变化（`text`）。
- [StartupUi](../tests/workflow/StartupUi/check.sh) 先检查普通截图没有触发点击，再用 `clicks` 验证最上层控件接收输入。
- [发布对照](../tests/release/check.sh) 用 `text` 比较 JIT 和 AOT 的日志、截图及音频。

场景推进仍使用 [`--probe scenes`](cli.md#运行游戏并截图)，按 60 Hz 最多推进 30 帧，脚本未主动退出时检查失败。

## 用源码调试游戏

[样例宿主](../samples/netdot2d/Game.csproj)导入 [NetDot2D.Game.props](../src/NetDot2D.Game.props)，编译当前检出的运行器和导出器。原生包版本由 [release-version.txt](../tools/nuget/release-version.txt) 指定。只改 C# 时可复用预编译桥。

在仓库根目录运行 `dotnet run --project tools/NetDot2D.Cli -- init ../MyGame` 即可为外部工程生成同样的源码宿主。

| 调试目标 | 方法 |
| --- | --- |
| 改用本机编译的原生桥 | 给源码宿主传 `-p:NetDot2DNativeDir=绝对目录`，指向包含库文件的目录。只适用于当前主机 |
| 让运行器直接引用已打包的互操作程序集 | 构建 `src/Runtime` 时传 `-p:NetDot2DNativeVersion=版本号`，需要音频和文字时同时打开对应开关 |
| 从本地或团队源还原 | 加 `-p:RestoreAdditionalProjectSources=绝对目录`，并确保所需版本可用 |
| 调试已导出的绑定 | 构建 `src/Runtime` 时传 `-p:NetDot2DPack=导出目录`，其中必须有 `Bindings.g.cs`。外部游戏仍以自己的宿主编译脚本 |
| 构建已接入的外部工程 | `dotnet build ../MyGame/netdot2d -o dist/probe`，用于复现源码集成问题 |

## 选择集成测试

先列出测试，再选一个与改动相关的目录。`check list` 支持分层路径。短名重复时，传完整路径即可。

```sh
dotnet run --project tools/NetDot2D.Cli -- check list
dotnet run --project tools/NetDot2D.Cli -- check list ui/input
dotnet run --project tools/NetDot2D.Cli -- check probe workflow/SourceEntry
```

`check probe` 和 `check release` 需要 Linux 与 Bash。下表省略 `dotnet run --project tools/NetDot2D.Cli --` 前缀。各脚本列出具体依赖。

| 要验证的行为 | 命令 |
| --- | --- |
| 外部工程入口、脚本编译与 UID | `check probe ProjectBuild` |
| 文本场景、资源、主题和动画 | `check probe SourceExport`、`check probe SourceEntry`、`check probe SourceTheme`、`check probe SourceAnimation` |
| 本地 NuGet 消费、生成器、裁剪和发布配置 | `check probe GameTool`，追加 `--verify-aot` 可测 Native AOT |
| 缓存失效、嵌入和发布布局 | `check probe IncrementalPack`、`check probe EmbeddedPack`、`check probe PublishLayout`、`check probe SingleFileBridge` |
| Godot 重新保存后的场景与交互结果 | `check probe Godot48` |
| 全部样例的两种导出结果 | `check probe SampleScenes` |
| 真实桌面与发布对照 | `check probe expedition`、`check release` |

### 测试环境

- **原生依赖。** [公共测试脚本](../tests/lib/runtime.sh)默认使用锁定的 SDL 与静态依赖。设置 `NETDOT2D_TEST_BRIDGE_DIR` 可复用满足测试要求的 Linux 原生桥。`Mp3` 和 `Svg` 需要对比开关，会自行编译两份桥。`Mp3` 还需要带 libmp3lame 的 FFmpeg。
- **Godot 对照。** 将 `GODOT` 设为 Godot 4.8 正式版 .NET 可执行文件。`SourceExport`、`SourceEntry` 不依赖 Godot，`SourceTheme` 仅在设置了 `GODOT` 时增加官方对照。无界面导入使用 `--language en`，以避开部分中文 Windows 环境中加载 C# 工程时的崩溃。
- **桌面和发布。** `expedition` 等桌面测试需要测试用 X11 `DISPLAY`。`check release` 还需 Native AOT 工具链、Python 和 Pillow。直接编译 C 探针的 `ime` 和 `ExclusiveFullscreen` 需要 `SDL_SRC` 与 `SDL_BUILD_AUDIO`。

### 样例导出对照

[SampleScenes](../tests/workflow/SampleScenes/check.sh) 分别通过独立导出器和 Godot .NET 内的对照导出器生成资源包。测试用同一个 NetDot2D 运行器比较两套包的脚本日志和离屏截图。引用 `scripts/verification/` 的场景只检查导出。两组结果一致只能说明两条导出路径在该场景下表现相同。

Windows 上可在 Git Bash 中直接运行脚本。先按[原生构建](native.md)生成完整桥，再把 `GODOT` 改为本机实际路径。

```bash
export GODOT='C:/Tools/Godot/Godot_v4.8-stable_mono_win64_console.exe'
MSYS2_ARG_CONV_EXCL='res://' bash tests/workflow/SampleScenes/check.sh --bridge dist/bridge/netdot2d.dll
```

脚本打印保留对照包、图片和日志的临时目录。离屏验证不覆盖桌面合成、高 DPI、真实声卡或输入法。透明窗口可按[原生子窗验收步骤](../tests/platform/NativeWindowAlpha/README.md)检查。

### 发布专项

- `check probe PlayerRelease` 默认只验证 Linux x64 玩家包。追加 `--windows` 或 `--macos /path/to/libMoltenVK.dylib` 检查交叉打包的文件布局。`check release` 不触发交叉打包。
- `check probe EmbeddedPack --verify-aot` 验证嵌入包的本机 AOT 发布，`--verify-large` 验证大视频读入时的内存上限。
- [PublishBackends](../tests/workflow/PublishBackends/check.sh) 可直接用 Bash 运行，首个参数选 `vulkan`、`d3d12` 或 `metal`。默认只检查产物，在目标系统追加 `--run` 对比离屏画面，`--live` 还会验证主窗、缩放和子窗口操作。

## 重建内置着色器

只在修改[着色器模板](../tools/NetDot2D.Cli/Shaders/Templates)或描述格式时执行。在 Windows 或 Linux x64 上准备 [shaderc、SPIRV-Cross 和 DXC](cli.md#离线准备着色器编译器)。重建一次生成 8 组着色器的 SPIR-V、DXIL、MSL 和共用描述。提交模板时一并提交重建后的归档。

```sh
dotnet run --project tools/NetDot2D.Cli -- dev shaders rebuild tools/NetDot2D.Cli/Shaders/Builtins.zip
dotnet run --project tools/NetDot2D.Cli -- check probe BuiltinShaders
```

单独排查游戏着色器请用[目录包导出流程](cli.md#单独导出场景)。
