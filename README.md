# NetDot2D

兼容 Godot 场景的 .NET 2D 运行时。

NetDot2D 用于发布一部分 Godot 2D C# 工程。开发和调试仍在官方 Godot .NET 编辑器中完成；发布时导出场景资源，再把同一份游戏 C# 源码编入独立运行器。运行器不加载 Godot C++、官方 GodotSharp、MonoGame 或 OpenAL，也不在启动时自解包。

独立发布面向 **Linux、Windows 和 macOS**，使用 Vulkan 和 .NET 10。NetDot2D 提供按项目验证的 API 子集，不支持 GDScript、3D、2D 物理或直接替换官方 GodotSharp 二进制。

## 编译引擎

`dotnet build src/Runtime` 只编托管引擎，不需要 Godot 或游戏绑定。用 `build core OUTPUT jit --without-game` 生成不附带游戏的运行器和原生桥。

## 快速开始

用 **Godot 4.8 RC 2 .NET** 打开 [samples/project.godot](samples/project.godot)，按 F5 运行集成样例。也可打开 `res://Expedition/Title.tscn`，体验 Signal Trail 的探索、暂停、设置和存读档。

开发使用 .NET SDK 10，原生构建还需要 CMake、C/C++ 工具链和 SDL 源码。Windows 使用 Visual Studio 和 Windows SDK，macOS 使用 AppleClang，Linux 构建 SDL 需要 X11 开发库。运行需 Vulkan 驱动，macOS 可使用 MoltenVK。[构建环境](docs/development.md#构建环境)

```sh
export SDL_SRC=/path/to/SDL3-3.4.16
export SDL_BUILD_AUDIO=/path/to/sdl-audio

dotnet run --project tools/NetDot2D.Cli -- native sdl "$SDL_SRC" "$SDL_BUILD_AUDIO" audio
dotnet run --project tools/NetDot2D.Cli -- check smoke
```

冒烟测试只跑一个可复用的 JIT 构建。发布时再生成 Native AOT 程序，输出目录须为空：

```sh
dotnet run --project tools/NetDot2D.Cli -- build full ./dist/full aot
(cd ./dist/full && ./netdot2d ./pack)
```

默认 `full` 带文字、WAV 和 Ogg 音频。精简档和可选编解码器见[原生桥与构建配置](docs/development.md#原生桥与构建配置)。

Windows 上用 PowerShell 设置相同的 SDL 路径，然后构建和运行：

```powershell
$env:SDL_SRC = 'C:/src/SDL3-3.4.16'
$env:SDL_BUILD_AUDIO = "$PWD/.netdot2d-cache/sdl-audio"
dotnet run --project tools/NetDot2D.Cli -- native sdl "$env:SDL_SRC" "$env:SDL_BUILD_AUDIO" audio
dotnet run --project tools/NetDot2D.Cli -- check smoke
dotnet run --project tools/NetDot2D.Cli -- build full ./dist/full aot
./dist/full/netdot2d.exe ./dist/full/pack
```

macOS 使用上面的 Shell 命令。若 SDL 未自动找到 Vulkan 库，设置 `SDL_VULKAN_LIBRARY` 为同架构的 MoltenVK 动态库路径。需要 X11 的窗口和官方对照测试继续在 Linux 上运行。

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
- [设计决策与实测](docs/design-notes.md)：保留性能对照、技术取舍和暂缓的路线。
