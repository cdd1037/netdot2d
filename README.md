# NetDot2D

将受支持的 Godot 2D C# 工程发布为独立的 .NET 运行器。可以继续用官方 Godot .NET 编辑和调试；发布时 NetDot2D 直接导出文本场景和源素材，再编译同一份游戏 C# 源码，不加载 Godot C++、官方 GodotSharp 或 MonoGame。

目标是 Linux、Windows 和 macOS 的 Vulkan 桌面运行时，不是 Godot 的完整替代。支持范围和验证状态见[运行时与资源契约](docs/runtime.md#兼容范围)。

## 开发 C# 主引擎

日常修改场景、节点、资源等托管代码，只需 **.NET SDK 10**。用预编译的 `NetDot2D.Native` 编译源码、跑托管测试，不需要 CMake、C/C++ 工具链或 SDL 开发库。首个公开预发行版计划为 `0.2.0-preview.1`；包发布后可直接从 NuGet.org 还原，发布前也可使用已有本地源。[托管开发命令](docs/nuget.md#引擎贡献者直接改-c-源码)

图形运行仍需可用的 Vulkan 驱动（已有驱动不用另装 Vulkan SDK）；只有导出或编译项目外置着色器才需要 shaderc。

## 从源码构建完整样例

这条路线会构建原生桥，适用于改原生代码或验证完整工具链。安装 .NET SDK 10、CMake 3.24 或更新版本和本机 C/C++ 工具链；Linux 默认从源码编译 SDL，还需要 X11 开发库。默认样例含外置着色器，首次构建前安装预编译的 shaderc。不需要为 shaderc 编译 C/C++ 源码。不需要 Godot、Python 或手动下载 SDL。[各平台所需软件](docs/native.md#平台工具链)

从仓库根目录运行：

```sh
dotnet run --project tools/NetDot2D.Cli -- dev shaders setup
dotnet run --project tools/NetDot2D.Cli -- build -o ./dist/sample
```

在输出目录启动 `netdot2d`（Windows 为 `netdot2d.exe`），不传资源路径时，程序先读取同目录的 `pack.ndpack`，找不到再读取 `pack/`。默认构建 JIT；发布 Native AOT 时加 `--aot`。显式指定的输出目录须为空。[运行需要可用的 Vulkan](docs/native.md#运行与部署)；显卡驱动已提供时不用另装 Vulkan SDK。

安装 shaderc 后，如果只是想验证环境，用 `dotnet run --project tools/NetDot2D.Cli -- check smoke`，它会自行构建样例并离屏运行，不用先执行 `build`。

若要在官方编辑器中预览，用 Godot 4.8 RC 2 .NET 打开 [samples/project.godot](samples/project.godot)，按 F5。

游戏发布默认不生成第三方声明文件。需要随包提供时，加 `build --include-notices` 生成 `THIRD-PARTY-NOTICES.txt`。仓库维护的声明见 [licenses/](licenses/README.md)。

## 发布给玩家

```sh
dotnet run --project tools/NetDot2D.Cli -- build --player -o ./dist/MyGame
```

`--player` 随包带 .NET，保留自动查找资源包：Windows 双击 `netdot2d.exe` 不开控制台；macOS 双击 `MyGame.app`；Linux 使用随包的 `NetDot2D.desktop` 启动器。普通 `build` 和开发命令不变。[平台前提与开发者启动方式](docs/development.md#玩家发布)

## 文档

| 要做什么 | 从这里开始 |
| --- | --- |
| 导出自己的游戏、构建或跑定向测试 | [构建与测试](docs/development.md) |
| 确认场景、界面、着色器和资源是否兼容 | [运行时与资源契约](docs/runtime.md) |
| 配置原生依赖、SDL 链接、工具链与 LTO | [原生构建](docs/native.md) |
| 用预编译原生库开发 C# 引擎、安装或维护 NuGet 包 | [NuGet 拆分](docs/nuget.md) |
| 查看取舍、历史对照和暂缓的路线 | [设计决策与实测](docs/design-notes.md) |

`src/` 放运行时、兼容层、包契约和原生桥；`tools/` 放 CLI 与 CMake；`samples/` 和 `tests/` 分别放示例与模块化验证。
