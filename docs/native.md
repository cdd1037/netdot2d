# 原生桥构建与调试

[开发与测试](development.md) · [平台发布条件](publishing.md#选择图形后端) · [引擎发包](releases.md)

修改 C/C++、SDL 集成或编解码器配置时需要重建原生桥。只改 C# 可直接复用预编译桥。普通游戏项目由 NuGet 提供匹配版本，不接受 `NetDot2DNativeDir` 覆盖。

## 构建并试用

以下命令在仓库根目录执行。它为构建机生成与发布配置相同的完整桥，静态链接 SDL，启用音频、文字、OGV 和可选图片解码器。

```sh
dotnet run --project tools/NetDot2D.Cli -- dev native bridge dist/bridge --embed-sdl --profile full mp3 jpeg webp svg xiph_vorbis ogv
```

安装目录内应有库文件和 `licenses/`。使用[源码宿主](development.md#用源码调试游戏)时，把 `NetDot2DNativeDir` 指向该目录的绝对路径。例如在 PowerShell 中可直接运行样例。

```powershell
$bridge = (Resolve-Path dist/bridge).Path
dotnet run --project samples/netdot2d/Game.csproj "-p:NetDot2DNativeDir=$bridge"
```

`NetDot2DNativeDir` 只适用于本机目标。交叉发布需要从 NuGet 取得构建机和目标机对应的原生库。独立导出时的 `--bridge` 则需要填写**库文件**的路径。

## 平台工具链

需要 .NET SDK 10 和 CMake 3.24 或更高版本。CLI 按 .NET 进程的操作系统和架构选择预设，本机构建可用 x64 或 arm64。预编译包只覆盖[已发布的三个 RID](nuget.md#应该引用哪个包)。

| 主机 | CMake 预设 | 工具链与组件 | 库文件 |
| --- | --- | --- | --- |
| Windows | `windows-msvc-release` | Visual Studio 桌面 C++ 工具和 Windows SDK | `netdot2d.dll` |
| Linux | `linux-release` | C/C++ 工具链、pkg-config、X11 开发库。需要 ALSA 后端时安装其开发库 | `libnetdot2d.so` |
| macOS | `macos-appleclang-release` | Xcode 或 Command Line Tools | `libnetdot2d.dylib` |

可用环境变量 `CMAKE` 指定可执行文件，`JOBS` 控制构建并行度。GCC 最终链接默认使用 `-flto=auto`，可设 `NETDOT2D_GCC_LTO_JOBS=4` 或 `1` 限制链接并行度。MSVC 使用 UTF-8 编译，Release 的 HarfBuzz 和 ThorVG 关闭 `/GL`，桥本身保留链接时优化。macOS 通过 CMake 启用 IPO。[体积和编译耗时实测](design-notes.md#原生-lto)

只检查工具链时，可在 `tools/native/` 下运行以下命令。按主机替换预设。此模式检查 C、C++ 和链接时优化，不下载依赖。

```sh
cmake --preset windows-msvc-release -B ../../.netdot2d-cache/toolchain -DNETDOT2D_TOOLCHAIN_ONLY=ON
```

## 原生桥与构建配置

`--profile` 决定是否编入文字和音频。**`full` 本身不会启用 OGV**。标准游戏宿主要求 ABI 2 和音频、文字、OGV 功能，定制精简桥只适合对应的源码运行器或测试。

| 配置 | 文字 | 音频 |
| --- | --- | --- |
| `full` | FreeType、HarfBuzz、Brotli | WAV、Ogg Vorbis |
| `silent` | 同上 | 关闭 |
| `core` | 关闭 | 关闭 |

不传 `--profile` 时，可分别指定 `text` 和 `audio`，两者都省略相当于 `core`。配置名和这两个位置参数不能混用。默认编入 libpng 和 zlib。

| 追加参数 | 作用 | 要求 |
| --- | --- | --- |
| `mp3` | dr_mp3 音频解码 | 启用音频 |
| `jpeg`、`webp`、`svg` | 读取对应源图和运行时图片 | 构建时按实际图片格式选择 |
| `xiph_vorbis` | 用 libogg 和 libvorbis 替代 stb_vorbis | 启用音频 |
| `ogv` | 启用 Theora 视频播放，自动启用 Xiph Vorbis | 启用音频 |

也可用同名大写环境变量控制这些可选功能，如 `NETDOT2D_SVG=ON`、`NETDOT2D_OGV=ON`，取值为 `ON` 或 `OFF`。命令行显式指定的功能优先。文件对话框开关 `NETDOT2D_DIALOG` 默认开启。

直接使用 CMake 时，平台预设只选择工具链与 Release 配置。功能通过 `-DNETDOT2D_AUDIO=ON`、`-DNETDOT2D_TEXT=ON` 等 CMake 变量设置。配置后使用 `cmake --build BUILD_DIR --config Release`，再用 `cmake --install BUILD_DIR --config Release --prefix OUTPUT` 安装。

## SDL 与第三方依赖

| 需求 | 配置 |
| --- | --- |
| 随桥静态链接 SDL | CLI 指定 `--embed-sdl`，或配置 `-DNETDOT2D_EMBED_SDL=ON`。在构建副本中关闭 DynAPI 并应用窗口补丁，保留缓存源码 |
| 单独分发 SDL | 本地 CLI 省略 `--embed-sdl` 时默认构建共享 SDL。分发时保留相应动态库和许可证 |
| 指定 SDL 源码 | CLI 用 `SDL_SRC`，CMake 用 `NETDOT2D_SDL_SRC`。版本需与所用头文件、库和声明一致 |
| 复用预编译 SDL | CLI 用 `--sdl DIR` 或 `SDL_BUILD_AUDIO`。无音频时优先使用 `SDL_BUILD_SILENT`。CMake 用 `NETDOT2D_SDL_BUILD`。不能与 `--embed-sdl` 混用 |
| 单独编译 SDL | 在仓库根目录运行 `dotnet run --project tools/NetDot2D.Cli -- dev native sdl SOURCE OUTPUT audio`，无音频时省略 `audio` |

[NativePins.cmake](../tools/native/NativePins.cmake) 固定 SDL 和编解码库的版本及 SHA-256。只下载启用的库。默认 `NETDOT2D_NATIVE_DEPS=static`，在 Linux 上可选 `system` 对照系统 zlib 等开发包。CLI 通过环境变量接收这些设置，直接用 CMake 时使用同名的 `-D` 参数。

- 用 `NETDOT2D_NATIVE_DOWNLOAD_CACHE` 复用下载包和解压源码。用 `NETDOT2D_NATIVE_SOURCE_ROOT` 指定已展开的源码根目录，每个库占一个子目录，如 `sdl/`、`libpng/`。
- 升级依赖后，可从仓库根目录运行 `cmake -DSOURCE_ROOT=/path/to/sources -DARCHIVE_DIR=/path/to/archives -P tools/native/CheckNativeSources.cmake`。脚本检查锁定库的文件清单，提供归档目录时还会校验 `<库名>.tar.gz`。它不校验展开后每个文件的内容。

## 改动后验证

1. 修改 ABI 或功能位时同步 [host.h](../src/native/host.h)、[BridgeContract.cs](../src/NativeBridge/BridgeContract.cs) 与[发布检查](../tools/nuget/release_native.py)。不兼容的 ABI 变化需要更新 ABI 版本。
2. 用新桥运行样例，并按功能选择[专项测试](development.md#选择集成测试)。例如 `check probe audio/Ogv` 用 FFmpeg 生成片源，再通过离屏渲染和虚拟音频验证。播放器的行为见 [OGV 视频](resources.md#ogv-视频)。
3. 在目标机检查动态库加载、中文文字测量与回退、音频设备、窗口和缩放。Linux 的 `readelf -d` 只能列出直接依赖，SDL 按需加载的设备驱动或 Vulkan loader 仍需实测。
