# NetDot2D

将受支持的 Godot 2D C# 工程发布为独立的 .NET 运行器。可以继续用官方 Godot .NET 编辑和调试；发布时 NetDot2D 直接导出文本场景和源素材，再编译同一份游戏 C# 源码，不加载 Godot C++、官方 GodotSharp 或 MonoGame。

目标是 Linux、Windows 和 macOS 的 Vulkan 桌面运行时，不是 Godot 的完整替代。支持范围和验证状态见[运行时与资源契约](docs/runtime.md#兼容范围)。

## 快速开始

安装 .NET SDK 10、CMake 和本机 C/C++ 工具链。[各平台所需软件](docs/native.md#平台工具链)有详细说明。普通构建不需要 Godot、Python，也不用手动下载 SDL。

从仓库根目录运行：

```sh
dotnet run --project tools/NetDot2D.Cli -- check smoke
dotnet run --project tools/NetDot2D.Cli -- build -o ./dist/sample
```

在输出目录启动 `netdot2d`（Windows 为 `netdot2d.exe`），程序自动读取相邻的 `pack/`。默认构建 JIT；发布 Native AOT 时加 `--aot`。显式指定的输出目录须为空。

若要在官方编辑器中预览，用 Godot 4.8 RC 2 .NET 打开 [samples/project.godot](samples/project.godot)，按 F5。

## 文档

| 要做什么 | 从这里开始 |
| --- | --- |
| 导出自己的游戏、构建或跑定向测试 | [构建与测试](docs/development.md) |
| 确认场景、界面、着色器和资源是否兼容 | [运行时与资源契约](docs/runtime.md) |
| 配置原生依赖、SDL 链接、工具链与 LTO | [原生构建](docs/native.md) |
| 查看取舍、历史对照和暂缓的路线 | [设计决策与实测](docs/design-notes.md) |

`src/` 放运行时、兼容层、包契约和原生桥；`tools/` 放 CLI 与 CMake；`samples/` 和 `tests/` 分别放示例与模块化验证。
