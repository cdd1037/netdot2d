# 构建与测试

下面命令从 NetDot2D 仓库根目录执行。[快速开始](../README.md)提供首个可运行例子；[运行时契约](runtime.md)列出当前功能和边界。

## 构建环境

- 托管构建、测试列表和单测只用 .NET SDK 10。正常构建和独立导出不启动 Godot，也不依赖 Python。
- 原生构建需要 CMake 和 C/C++ 工具链。Linux 还需 pkg-config 和 SDL 所需的 X11 开发库，音频版 SDL 还需 ALSA 开发库。Windows 使用 Visual Studio 的 C++ 桌面开发工具和 Windows SDK。macOS 使用 Xcode 或 Command Line Tools。
- `build` 构建当前主机平台，目标架构与运行 CLI 的 .NET SDK 一致，支持 x64 或 arm64。运行需 Vulkan 驱动。macOS 可用同架构的 MoltenVK，并通过 `SDL_VULKAN_LIBRARY` 指定其动态库路径。
- SDL 默认使用 `release-3.4.16`，和其他原生依赖一样校验 SHA-256 后缓存源码。官方 Godot .NET 只用于编辑、预览和对照测试。

## 独立文本导出

```sh
dotnet run --project tools/NetDot2D.Cli -- export samples res://scenes/Mainline.tscn -o ./out/export \
  --bridge /path/to/libnetdot2d.so
dotnet run --project tools/NetDot2D.Cli -- build -o ./out/game --pack ./out/export
```

输出为 v8 二进制包和 `Bindings.g.cs`，不用 Godot 编辑器、GodotSharp 或 `.godot/imported`。有图像时用 `dev native bridge` 生成的原生桥解码（`--bridge` 或 `NETDOT2D_EXPORT_BRIDGE` 指定路径）（SVG／JPEG／WebP 需要打开对应模块）。用普通纹理的默认导入行为；支持已记录的 SVG 缩放和透明边修正，遇到不兼容的压缩、通道转换或 DPITexture 会报错。

支持 Godot 4 文本场景的继承、实例、序列化覆盖、常用 2D 节点及布局（含 ScrollContainer 和原生文件／目录选择 FileDialog）、源贴图、显式 TTF/OTF、PCM8／PCM16 WAV／Ogg Vorbis／MP3，以及外部 `.gdshader` 的 ShaderMaterial（内嵌或 `.tres`）。识别同名 C# 脚本类和几个常见的公开 `[Export]` 字段；不用运行 C# 来取默认值，未覆盖的字段保留原初始化。暂不支持二进制场景／资源、TileMap、编辑器导入插件、场景内序列化信号连接和任意 C# 导出类型。只在 `.tscn`／`.tres` 上实现支持的子集。定向回归：`check probe SourceExport`、`check probe SourceEntry`。

### Theme

支持项目级 `gui/theme/custom`、控件的 `theme` 和内嵌 / 外部文本 Theme（`.tres`），沿用运行时的父控件主题和变体查找。可导出颜色、常量、字体／字号、源图标、控件覆盖，以及 `StyleBoxFlat`、`StyleBoxTexture`、`StyleBoxEmpty`。图标和 StyleBoxTexture 引用普通源图。可使用 TTF/OTF 或没有额外参数的 FontVariation；既无控件字体覆盖也无项目自定义字体时，Label/Button 带上 Godot 默认 Open Sans 作为后备，每包最多附带一份（约 63 KiB，附 OFL）。主题字体仍优先。使用独立导出的项目自定义字体时，字体度量由运行时计算。

主题沿用运行时控件和样式绘制的支持范围；不支持 StyleBoxLine、自定义 StyleBox、非中性字体变形、样式盒斜切或边框混色。独立导出保留 StyleBoxFlat 的圆角细分和抗锯齿设置。不会还原 Godot 编辑器里的完整默认皮肤或资源共享身份。

定向回归：`check probe SourceTheme`；设置 `GODOT` 可额外核对官方 Godot 的主题查询结果。导出本身始终不调用 Godot。

## 构建与检查

统一入口是 `dotnet run --project tools/NetDot2D.Cli -- <命令>`。日常用 `build`、`export`、`check`，维护工具集中在 `dev`。每个命令支持 `--help`。例如：

```sh
dotnet run --project tools/NetDot2D.Cli -- build -o ./dist/game --project samples --scene res://scenes/Mainline.tscn
```

不指定项目时构建样例。默认 JIT，发布 Native AOT 时加 `--aot`；`--profile silent` 或 `--profile core` 用于精简配置，`--without-game` 只发布引擎。旧的三个位置参数改用命名选项，例如 `build --profile core --without-game -o ./out/engine`。

只有官方对照测试需要设置 `GODOT`（官方 Godot .NET 可执行文件）。`CMAKE` 可指定 CMake 路径。Bash 和 Python 只用于部分测试。内置着色器直接复制预编译 SPIR-V；包里有自定义 `.gdshader` 源文件才加载 shaderc。非系统安装可用 `NETDOT2D_SHADERC` 指向动态库的完整路径。

1. 可在官方 Godot .NET 中编辑项目。发布用 `build` 直接从源工程导出和编译；用 `--` 传入附加场景或命名资源。也可先单独运行 `export`，之后用 `build --pack` 发布。游戏工程不需要安装导出脚本。
2. `build` 自动准备着色器。手动构建时也可用 `dev shaders PACK`，再将 `PACK` 传给运行器的 `NetDot2DPack` 构建属性。外部游戏可用 `--game-project FILE`，或直接设置 `NetDot2DGameProject`。游戏项目可导入 `src/SourceGenerators/NetDot2D.Signals.props` 生成静态信号绑定。
3. `build` 生成依赖 .NET 10 的 JIT 运行器，加 `--aot` 改用 Native AOT。JIT 日常构建仍重新导出资源，但生成的 C# 绑定和场景表未变时保留编译输入的时间戳，避免重复编译；导出或着色器编译失败也不替换上一次成功生成的资源包。发布目录包含运行器、匹配的 SDL／原生桥和导出包。Windows 启动文件是 `netdot2d.exe`，Linux 和 macOS 是 `netdot2d`。

| 目的 | 入口 |
| --- | --- |
| 托管语义 | `check unit`。 |
| 日常冒烟 | `check smoke`，只运行 full JIT。 |
| 定向回归 | `check list [MODULE]` 列出全部或指定模块的用例，`check probe NAME [ARG ...]` 运行指定用例。 |
| 完整样例 | `check probe expedition`，在官方 Godot 与 Linux JIT 对照探索、暂停、设置及跨进程读档。 |
| 发布复核 | `check release`，比较官方 Godot 与发布配置的文字和 PCM，并对照 JIT／AOT 帧。只在准备发布或相关模块变更时运行。 |

测试按 `scene`、`rendering`、`ui`（控件、输入和文字）、`platform`、`audio`、`resources` 和 `workflow` 分类。一个定向场景一个目录，入口统一是 `check.sh`，同目录放测试夹具。例：`check list ui/input`、`check probe ScreenEffects`。托管单测在 `tests/unit/` 按模块分组；发布对照独立放在 `tests/release/`。

`check unit` 和 `check list` 不需要原生桥。现有 `check probe` 用例及 `check release` 的 X11 对照在 Linux 上运行，部分用例仍使用 Bash。Windows／macOS 上运行这些命令会明确提示平台限制。修改哪一层就跑对应的定向用例；平时无需重复发布或跑全套。窗口对照需要 X11，测试通常使用独立的 `DISPLAY`、Vulkan 软件驱动和 SDL dummy 音频。样例通过不等于实体声卡、高 DPI 桌面或真实游戏资源通过。

## 原生桥与构建配置

| 配置 | 文字 | WAV/Ogg |
| --- | --- | --- |
| `full` | 有 | 有 |
| `silent` | 有 | 无 |
| `core` | 无 | 无 |

三个配置使用同一套运行时代码。MP3 只在有音频的配置中可用。MP3、SVG、JPEG、静态 WebP 默认关闭，按需设 `NETDOT2D_MP3=ON`、`NETDOT2D_SVG=ON`、`NETDOT2D_JPEG=ON`、`NETDOT2D_WEBP=ON`。独立导出读取对应源图时也需开启解码器。

`build` 和 `check smoke` 默认用同一个 CMake 构建编译 SDL 和原生桥，SDL 仍是独立的动态库。CLI 按主机选择 `linux-release`、`windows-msvc-release` 或 `macos-appleclang-release`。单独构建桥用 `dev native bridge OUTPUT [audio|text|mp3|jpeg|webp|svg ...]`。

测试本地 SDL 修改时，设置 `SDL_SRC`（CMake 为 `NETDOT2D_SDL_SRC`）覆盖源码。也可以继续用 `dev native sdl SDL_SOURCE BUILD_DIR [audio]` 单独编 SDL：把预编译目录设为 `SDL_BUILD_AUDIO` 或 `SDL_BUILD_SILENT`，或传给 `dev native bridge OUTPUT --sdl DIR`。指定其他版本的预编译 SDL 时，同时提供匹配源码，以便使用正确的头文件和许可证。

CMake 只保留三个桌面平台预设：`linux-release`、`windows-msvc-release`、`macos-appleclang-release`。CLI 负责选择平台、导出和发布；SDL 的来源、链接方式和编解码器配置由 CMake 处理。

Linux GCC 最终链接默认用 `-flto=auto`。需要限制链接任务时，设 `-DNETDOT2D_GCC_LTO_JOBS=4` 或 `=1`；通过 CLI 可设同名环境变量，取消设置后恢复默认。编译器仍做全库 LTO；这个值只控制最终链接并行度，和 `--parallel`（CLI 为 `JOBS`）不同。

### SDL 链接方式

默认独立分发 SDL。要把 SDL 静态链接进原生桥，在任一桌面平台的构建命令加 `--embed-sdl`；其余参数（配置档、JIT/AOT、游戏或仅引擎）照常组合。例如：

```sh
dotnet run --project tools/NetDot2D.Cli -- build --embed-sdl -o ./dist/embedded
```

直接用 CMake 时，照常选择本机的 `linux-release`、`windows-msvc-release` 或 `macos-appleclang-release`，另加 `-DNETDOT2D_EMBED_SDL=ON`。例如在 `tools/native` 下：

```sh
cmake --preset linux-release -B build/embedded -DNETDOT2D_EMBED_SDL=ON -DNETDOT2D_AUDIO=ON
cmake --build build/embedded --config Release
cmake --install build/embedded --config Release --prefix /path/to/output
```

内嵌从源码构建 SDL，在构建目录的副本关闭 DynAPI，不改缓存中的原版源码。不能和预编译 SDL（`NETDOT2D_SDL_BUILD` 或 `dev native bridge --sdl DIR`）混用。CLI 自动分开缓存，两种方式请用不同的发布目录。内嵌包不含独立 SDL 文件，系统 Vulkan 驱动及窗口、音频库仍按原方式加载。

## 桌面工具链

只校验 C/C++ 编译器及 Release LTO 时，在任一平台预设加 `-DNETDOT2D_TOOLCHAIN_ONLY=ON`，并用独立的 `-B` 目录。这一步不下载 SDL 或编解码器。例如在 `tools/native` 下：

```sh
cmake --preset windows-msvc-release -B build/toolchain -DNETDOT2D_TOOLCHAIN_ONLY=ON
```

Windows 使用 Visual Studio 和 Windows SDK，Release 的桥仍用 `/GL` 和 `/LTCG`。只有 MSVC 的 HarfBuzz 和 ThorVG 不用 `/GL`，以减小编译中间产物；其余依赖不变。macOS 使用 AppleClang，Release 由 CMake 启用 IPO。

手动编译桥也可以通过 `NETDOT2D_SDL_BUILD` 指向已安装的同架构 SDL 3.4 或更新版本共享开发包。在 `tools/native` 执行：

```text
cmake --preset windows-msvc-release -DNETDOT2D_SDL_BUILD=<SDL3 安装目录>
cmake --build --preset windows-msvc-release

cmake --preset macos-appleclang-release -DNETDOT2D_SDL_BUILD=<SDL3 安装目录>
cmake --build --preset macos-appleclang-release
```

Windows 产物为 `netdot2d.dll`，macOS 为 `libnetdot2d.dylib`，SDL 是同目录中的独立动态库。手动构建后，可运行 `cmake --install <build-dir> --config Release --prefix <output>` 将两者装到一起。CLI 发布会同时带上 SDL 许可证。Release 的原生桥和依赖按上述工具链规则使用 LTO。macOS 发布产物通过终端启动。

Windows 目标机器需要同架构的 Visual C++ 运行库。三个平台的 JIT 产物均依赖系统 .NET 10。

原生依赖使用 `NativePins.cmake` 中的上游版本和 SHA-256，CMake 只下载启用的库，并缓存源码和编译结果。CLI 的 `NETDOT2D_NATIVE_DOWNLOAD_CACHE` 可覆盖下载缓存，取消设置后回到项目默认路径。离线时 `NETDOT2D_NATIVE_SOURCE_ROOT` 指向含各库展开目录（如 `sdl/`、`libpng/`、`zlib/`）的路径。升级原生依赖时可手动运行 `cmake -DSOURCE_ROOT=/path/to/sources -DARCHIVE_DIR=/path/to/archives -P tools/native/CheckNativeSources.cmake`。省略 `ARCHIVE_DIR` 时只检查源文件；正常构建已校验下载包，不调用此检查。

## 依赖边界

| 用途 | 需要什么 |
| --- | --- |
| 游戏运行（Linux，默认静态依赖配置） | 随包的 SDL3 和 `libnetdot2d.so`，以及系统 libc、Vulkan loader／驱动和窗口系统；JIT 版还需系统 .NET 10。默认的 .NET 区域和 Unicode 支持会加载系统 ICU，Vulkan 驱动也可能再带入系统库。默认桥内含 libpng、zlib；启用文字时再含 FreeType、HarfBuzz、Brotli；音频版含 stb_vorbis。MP3（dr_mp3）、JPEG、WebP、SVG 默认关闭。 |
| 编译／发布 | .NET SDK（Roslyn 随 SDK；引擎和 CLI 无第三方 NuGet 包）、CMake 和 C/C++ 工具链。Native AOT 另需 .NET 对应的 AOT 工具包和本机链接器。选择系统原生库时，额外需要相应开发包和 pkg-config。 |
| 独立导出 | 文本解析只用 .NET；读取源图片时需要包含对应解码器的原生桥。只有编译自定义着色器才需 shaderc，发布包不带它。 |
| 托管测试／官方对照 | `check unit` 只用 .NET。部分定向测试需要 Bash、Python／Pillow 或 X11 测试工具；官方对照才需要 Godot .NET。 |

SDL 按系统可用性动态加载驱动。要检查发布包里原生库直接依赖的动态库，可对 `libnetdot2d.so`、`libSDL3.so.0` 运行 `readelf -d`；Vulkan loader 等按需加载的依赖不出现在这个列表里。开发用 `NETDOT2D_NATIVE_DEPS=system` 的包可能还依赖系统 FreeType、HarfBuzz 等，不能按默认静态版分发。

维护内置着色器时，修改模板后运行 `dotnet run --project tools/NetDot2D.Cli -- dev shaders rebuild tools/NetDot2D.Cli/Shaders/Builtins.zip` 并提交归档。定向测试：`check probe BuiltinShaders`。

## 项目与产物命名

`dotnet build src/Runtime` 可以直接编引擎，不需要任何游戏包。正常 `build` 先准备原生桥，再直接从原工程独立导出，不启动 Godot 或复制工程；`--pack` 重新发布已有导出目录时不启动 Godot，也不改该目录。`--without-game` 只发布引擎运行器和原生桥，不附带游戏。官方对照用例只在临时项目中注入参考导出夹具。

直接启动发布程序即可读取相邻的 `pack/`；也可显式传入资源包目录。游戏参数放在 `--` 后。离屏截图归入单独的 `netdot2d capture PACK_DIR OUTPUT`，可加 `--probe`、`--audio` 或 `--size`；常规启动不解析截图参数。

`build` 的发布目录包含 `netdot2d` 或 Windows 上的 `netdot2d.exe`。直接使用 `dotnet publish src/Runtime` 时，.NET 的产物名称是 `NetDot2D.Runtime`（Windows 带 `.exe`）。JIT 的托管入口是 `NetDot2D.Runtime.dll`，C# 兼容库是 `NetDot2D.Compatibility.dll`。Linux 原生桥是 `libnetdot2d.so`，SDL 独立为 `libSDL3.so.0`。

发布属性统一使用 `NetDot2D` 前缀。PCK 资源旁挂目录使用 `.netdot2d`。游戏源代码仍用 `using Godot;`。

## 按场景裁剪节点

默认 `NetDot2DNodeProfile=full`，开发和需要加载不同场景包的通用运行器继续用这一档。固定游戏可在 JIT trimming 或 Native AOT 发布参数中加：

```sh
-p:NetDot2DNodeProfile=scene
```

构建读取 `NetDot2DPack/scene.ndb` 的入口及所有附加场景，生成仅含这些节点的工厂和专属属性绑定。C# 直接创建的控件照常保留；全局渲染、布局、安全检查及其他仍被引用的方法按 .NET 可达性保留。原生 SDL 库不变。

运行时会替换场景包时，可用 `-p:NetDot2DKeepNodes=/absolute/path/kinds.txt` 补充节点类型（一行一个 Godot 类名，允许 `#` 注释）。清单只保留 NetDot2D 支持的节点工厂，不替代脚本绑定。发布后无法确定替换包所需类型时用 `full`。缺失类型会报出具体节点和类型，不会降级为另一种控件。现有的纯资源 MOD 覆盖不新增节点，无需清单。

回归入口：`check probe NodeProfile`。有原生依赖和渲染环境时，设置 `NETDOT2D_PROFILE_RENDER=1` 可同时核对两种配置的实际画面。
