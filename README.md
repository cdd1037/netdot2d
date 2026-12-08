# NetDot2D

兼容 Godot 场景的 .NET 2D 运行时。

NetDot2D 用于发布一部分 Godot 2D C# 工程。开发和调试仍在官方 Godot .NET 编辑器中完成；发布时导出场景资源，再把同一份游戏 C# 源码编入独立运行器。运行器不加载 Godot C++、官方 GodotSharp、MonoGame 或 OpenAL，也不在启动时自解包。

当前运行与验证目标是 **Linux x64、X11、Vulkan、.NET 10**。NetDot2D 提供按项目验证的 API 子集，不支持 GDScript、3D、2D 物理或直接替换官方 GodotSharp 二进制。

## 快速开始

用 **Godot 4.8 RC 2 .NET** 打开 [GodotDemo/project.godot](GodotDemo/project.godot)，按 F5 运行集成样例。也可打开 `res://Expedition/Title.tscn`，体验 Signal Trail 的探索、暂停、设置和存读档。

在 Linux 安装 .NET SDK 10、Python 3、CMake、C/C++ 编译器、pkg-config、Vulkan 驱动、shaderc，zlib 开发库，以及 SDL 所需的 X11 开发库。`full` 还需 ALSA、FreeType 和 HarfBuzz 开发库与系统动态库。使用 SDL **release-3.4.16** 源码（源码包 SHA-256：`7322236cd12090c3eb40b9728be4d49c76f66ad17d04369584d4ecad5cf77c68`）。

```sh
export GODOT=/path/to/godot
export SDL_SRC=/path/to/SDL3-3.4.16
export LIBPNG_SRC=/path/to/libpng-1.6.59
export SDL_BUILD_AUDIO=/path/to/sdl-audio

NETDOT2D_AUDIO=ON ./Tools/build-sdl.sh "$SDL_SRC" "$SDL_BUILD_AUDIO"
./verify.sh dev
```

libpng 源码编进现有原生桥，当前 Linux 构建复用系统 zlib。

`dev` 用一个可复用的 JIT 构建跑冒烟。发布时再生成 Native AOT 程序，输出目录须为空：

```sh
./build.sh full ./dist/full aot
(cd ./dist/full && ./netdot2d ./pack)
```

`full` 带文字和 WAV/Ogg 音频（需要 MP3 时设 `NETDOT2D_MP3=ON`）；`silent` 只保留文字；`core` 两者均不带。后两种共用一个关闭 SDL 音频的构建，路径设为 `SDL_BUILD_SILENT`。三种配置使用同一套运行时代码。

## 文档

- [运行时与资源契约](docs/runtime.md)：架构、兼容边界、外置素材、平台依赖。
