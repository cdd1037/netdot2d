# NetDot2D

兼容 Godot 场景的 .NET 2D 运行时。

NetDot2D 用于发布一部分 Godot 2D C# 工程。开发和调试仍在官方 Godot .NET 编辑器中完成；发布时导出场景资源，再把同一份游戏 C# 源码编入独立运行器。运行器不加载 Godot C++、官方 GodotSharp、MonoGame 或 OpenAL，也不在启动时自解包。

当前运行与验证目标是 **Linux x64、X11、Vulkan、.NET 10**。NetDot2D 提供按项目验证的 API 子集，不支持 GDScript、3D、2D 物理或直接替换官方 GodotSharp 二进制。

## 编译引擎

`dotnet build src/Runtime` 只编托管引擎，不需要 Godot 或游戏绑定。Linux 上用 `build core OUTPUT jit --without-game` 生成不附带游戏的运行器和原生桥。

## 快速开始

用 **Godot 4.8 RC 2 .NET** 打开 [samples/project.godot](samples/project.godot)，按 F5 运行集成样例。也可打开 `res://Expedition/Title.tscn`，体验 Signal Trail 的探索、暂停、设置和存读档。

开发入口使用 .NET SDK 10。列出用例和托管测试不需要 Bash、Godot 或 SDL；导出、发布和冒烟不需要 Godot；Godot .NET 只用于编辑、预览和官方对照测试。内置着色器已预编译；只有使用自定义 `.gdshader` 的工程才需要 shaderc（集成样例用到了它）。正常发布不依赖 Python；Linux 原生构建用 CMake、C/C++ 编译器、pkg-config 和 SDL 所需的 X11 开发库。运行需要 Vulkan 驱动。`full` 的 SDL 构建还需 ALSA 开发库。使用 SDL **release-3.4.16** 源码（源码包 SHA-256：`7322236cd12090c3eb40b9728be4d49c76f66ad17d04369584d4ecad5cf77c68`）。

```sh
export SDL_SRC=/path/to/SDL3-3.4.16
export SDL_BUILD_AUDIO=/path/to/sdl-audio

dotnet run --project tools/NetDot2D.Cli -- native sdl "$SDL_SRC" "$SDL_BUILD_AUDIO" audio
dotnet run --project tools/NetDot2D.Cli -- check smoke
```

CMake 从各上游库取得固定版本并校验哈希，以 full LTO 编译进单个 `libnetdot2d.so`，SDL3 保持独立。原生构建不需要 Godot 源码或 Python。Linux 本地开发也可设 `NETDOT2D_NATIVE_DEPS=system`，使用系统 zlib 和启用功能对应的开发库。

冒烟测试只跑一个可复用的 JIT 构建。发布时再生成 Native AOT 程序，输出目录须为空：

```sh
dotnet run --project tools/NetDot2D.Cli -- build full ./dist/full aot
(cd ./dist/full && ./netdot2d ./pack)
```

`full` 带文字和 WAV/Ogg 音频（需要 MP3 时设 `NETDOT2D_MP3=ON`）；`silent` 只保留文字；`core` 两者均不带。后两种共用一个关闭 SDL 音频的构建，路径设为 `SDL_BUILD_SILENT`。三种配置使用同一套运行时代码。原始 SVG、JPEG 和静态 WebP 解码默认关闭，分别用 `NETDOT2D_SVG=ON`、`NETDOT2D_JPEG=ON`、`NETDOT2D_WEBP=ON` 开启。独立导出直接读源图，因此工程引用 SVG、JPEG 或 WebP 时，对应模块也要开启。

Windows、macOS 上可以直接运行不依赖原生桥的开发命令：

```sh
dotnet run --project tools/NetDot2D.Cli -- check list ui
dotnet run --project tools/NetDot2D.Cli -- check unit
```

原生桥、发行和依赖真实渲染／窗口的测试仍以 Linux 为目标。

## 独立导出

`export-source` 直接解析文本场景，不启动 Godot。首版支持常见 2D 节点和源素材，不支持的写法会报文件和位置。见[构建与测试](docs/development.md#独立文本导出)。

## 仓库结构

```text
src/      .NET 运行时、Godot 兼容层、包契约、代码生成器和 C 原生桥
samples/  可直接打开的 Godot 工程，场景、脚本和素材分开
tools/    .NET 开发入口、CMake 原生构建和离线着色器工具
tests/    按模块组织的验证用例
docs/     引擎文档
```

## 文档

- [运行时与资源契约](docs/runtime.md)：架构、兼容边界、外置素材、平台依赖。
- [构建与测试](docs/development.md)：发布流程和定向回归入口。
