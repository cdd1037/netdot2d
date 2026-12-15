# 原生构建

日常游戏构建默认通过 NuGet 取得内嵌 SDL 的原生桥。源码检出领先于已发布的原生包时，游戏构建会报告缺失的原生导出（例如 `s2_font_has_char`）。本机构建可在仓库根目录运行：

```sh
dotnet run --project tools/NetDot2D.Cli -- dev native bridge ./out/bridge --profile full --embed-sdl ogv
```

然后将游戏项目的 `NetDot2DNativeDir`（或 `-p:NetDot2DNativeDir=...`）设为 `out/bridge` 的绝对路径。跨平台发布仍需与当前代码匹配的原生 NuGet 包。

## 原生桥的职责

[host.c](../src/native/host.c) 创建和关闭设备、窗口及共享渲染目标。[gpu_assets.c](../src/native/gpu_assets.c) 负责纹理、管线和几何缓冲区的创建与释放。[gpu.c](../src/native/gpu.c) 维护绘制过程、屏幕复制和回读。更改能力位时需要同步 [host.h](../src/native/host.h)、[BridgeContract.cs](../src/NativeBridge/BridgeContract.cs) 和发布检查。Windows 上的桥与捆绑编解码库使用 UTF-8 编译。

## 平台工具链

除 .NET SDK 10 外，CMake 最低 3.24。CLI 构建本机平台，架构跟随当前 .NET SDK（x64 或 arm64）。Native AOT 需要 .NET 对应的 AOT 工具包和本机链接器。

| 平台 | CMake 预设 | 额外要求与 LTO |
| --- | --- | --- |
| Linux | `linux-release` | C/C++ 工具链和 pkg-config；按默认配置从源码编 SDL 需 X11 开发库。要启用 ALSA 后端才需 ALSA 开发库，缺少时 SDL 仍可编译，但不会启用 ALSA。GCC 的桥和静态编解码器用 LTO，最终链接默认 `-flto=auto`。 |
| Windows | `windows-msvc-release` | Visual Studio C++ 桌面开发工具和 Windows SDK。Release 只对 **MSVC 的 HarfBuzz 和 ThorVG** 关闭 `/GL`，原生桥仍用 `/GL`、`/LTCG`，其余组件不变。 |
| macOS | `macos-appleclang-release` | Xcode 或 Command Line Tools。Release 由 CMake 启用 IPO。 |

GCC 可用 `NETDOT2D_GCC_LTO_JOBS=4` 或 `=1` 限制最终链接并行度，不关闭 LTO；与 CLI 的 `JOBS`（构建并行度）不同。可用环境变量 `CMAKE` 指定 CMake 路径。

只检查工具链时，从 `tools/native/` 运行（按主机选预设），不下载依赖：

```sh
cmake --preset windows-msvc-release -B build/toolchain -DNETDOT2D_TOOLCHAIN_ONLY=ON
```

## 原生桥与构建配置

| `--profile` | 字体 | WAV／Ogg |
| --- | --- | --- |
| `full` | 有 | 有 |
| `silent` | 有 | 无 |
| `core` | 无 | 无 |

默认把 libpng、zlib 及启用的编解码器编进一个桥；文字档带 FreeType、HarfBuzz、Brotli，音频档带 stb_vorbis。可分别设置 `NETDOT2D_MP3=ON`、`NETDOT2D_JPEG=ON`、`NETDOT2D_WEBP=ON`、`NETDOT2D_SVG=ON`；MP3 还要求启用音频。独立导出阶段需要相应源图解码器；已烘焙的像素不要求游戏运行时保留该解码器。[运行时格式限制](runtime.md#原生-io)

只构建原生桥时，用 `dev native bridge OUTPUT --profile full` 等命令。游戏宿主使用完整桥时请同时开启 `ogv`。省略档位时仍可单独传 `audio`、`text`；都省略就是无音频、无文字的桥。原生构建会读取编解码器环境变量；在 `dev native bridge` 上显式传 `mp3`、`jpeg`、`webp` 或 `svg` 会开启相应编解码器。MP3 不会自动开启音频。另见下方 [OGV 播放实验](#ogv-播放实验)。

直接用 CMake 时，平台预设只选工具链和 Release，不等同于 CLI 的 `full`。手动构建完整桥要在配置时传 `-DNETDOT2D_AUDIO=ON -DNETDOT2D_TEXT=ON`；编解码器也用相应 `-DNETDOT2D_*=ON`。以 `--config Release` 编译，并用 `cmake --install <build-dir> --config Release --prefix <output>` 安装。

## SDL 链接方式

默认按锁定版本从源码构建 SDL 3.4.16，随发布包以独立动态库分发。共享 SDL 不参与桥的 LTO。要把 SDL 静态编入桥，`dev native bridge` 加 `--embed-sdl`，CMake 加 `-DNETDOT2D_EMBED_SDL=ON`。内嵌构建只在构建目录的副本关 DynAPI，不改缓存源；不能与预编译 SDL 混用。

- 覆盖 SDL 源码：CLI 用 `SDL_SRC`，CMake 用 `NETDOT2D_SDL_SRC`。
- 使用预编译 SDL：`dev native bridge` 读取 `SDL_BUILD_AUDIO`；无音频时优先用 `SDL_BUILD_SILENT`，未设时也可复用带音频的构建。`dev native bridge --sdl DIR` 可显式覆盖，`--embed-sdl` 不读取预编译目录。可用 `dev native sdl SDL_SOURCE BUILD_DIR [audio]` 生成；裸 CMake 用 `-DNETDOT2D_SDL_BUILD=...`。使用不同版本时同时指定匹配源码，保证头文件和许可一致。

## 源码缓存与离线构建

[NativePins.cmake](../tools/native/NativePins.cmake) 固定上游版本和 SHA-256。只下载启用的库；缓存目前保留下载包和解压源码。可用 `NETDOT2D_NATIVE_DOWNLOAD_CACHE` 指定共享缓存，或用 `NETDOT2D_NATIVE_SOURCE_ROOT` 指向已有的展开目录（按 `sdl/`、`libpng/` 等库名分目录）。仅改 C# 时可复用已编译的桥。

升级依赖时可手动运行 `cmake -DSOURCE_ROOT=/path/to/sources -DARCHIVE_DIR=/path/to/archives -P tools/native/CheckNativeSources.cmake`。它检查所有锁定库的所列文件是否存在；提供 `ARCHIVE_DIR` 时还校验各个 `<库名>.tar.gz`，不会构建，也不会验证已解压文件的内容。日常构建首次填充下载缓存时自己校验，不调用此工具。

CLI、CMake 和普通测试桥默认 `NETDOT2D_NATIVE_DEPS=static`。本地对照可用 `system`（Linux），它依赖系统 zlib 和所需编解码器的开发包。用 CLI 时设同名环境变量；直接跑 CMake 时传 `-DNETDOT2D_NATIVE_DEPS=system`。

## 运行与部署

桥文件是 Linux 的 `libnetdot2d.so`、Windows 的 `netdot2d.dll` 或 macOS 的 `libnetdot2d.dylib`。独立 SDL 构建随包附 SDL 和相应许可证。Windows 需要同架构的 Visual C++ 运行库；JIT 还需系统 .NET 10。

运行需要可用的 Vulkan 实现。Windows、Linux 若显卡驱动已提供 Vulkan，就不用另外安装 Vulkan SDK；精简 Linux 环境可能缺 loader 或驱动。macOS 无原生 Vulkan，可用同架构的 MoltenVK，必要时用 `SDL_VULKAN_LIBRARY` 指向其动态库。从终端启动 macOS 产物。shaderc 是编译外置着色器的构建工具，和目标机的 Vulkan 驱动是两回事。

发布前在没有开发工具的目标机检查原生依赖和功能。Linux 用 `readelf -d` 可看直接依赖，但它不列出 SDL 按需加载的 Vulkan loader 或设备驱动。文字验证至少覆盖 CJK、缺字回退和测量，别只靠编译通过。

### OGV 播放实验

预编译桥已支持 OGV。自建时用 `dev native bridge OUTPUT --profile full ogv`；需要音频档（`full`）。`NETDOT2D_XIPH_VORBIS=ON`（原生命令参数 `xiph_vorbis`）只把现有 Ogg 音频的解码器换成 Ogg + Vorbis，不接视频。启用 OGV 会自动启用 Xiph Vorbis；不会同时链接 `stb_vorbis`。默认静态构建将这些库编入原生桥，不要求玩家另装。

C# 脚本可创建播放器并加入场景：

```csharp
var video = new NetDot2D.Experimental.OgvPlayer { Size = new Godot.Vector2(640, 360) };
AddChild(video);
video.Play("/path/to/intro.ogv"); // 可选：audio: false 强制静音
```

实验版只打开和顺序读取一次 Ogg 文件，按流序列号把页分给 Theora 和首条 Vorbis 音轨；独立 `.ogg` 仍用 `vorbisfile`。视频直接将 RGBA 写入复用纹理的上传源缓冲，声音走现有混音器。4:2:0 / 4:2:2 转换在 x86-64 用 SSE2，在小端 ARM64 用 NEON；4:4:4 和其他架构用通用 C。可暂停、停止及监听 `Finished`。目前只支持单个 Theora 视频轨和首条单声道/立体声 Vorbis 轨，时钟按帧推进；尚未支持拖动进度、多音轨选择和长期 A/V 漂移校准。

Godot 文本场景可以直接使用 `VideoStreamPlayer` 与 `VideoStreamTheora`（外部 `.ogv` 或引用 `.ogv` 的文本资源）。导出器将原始码流复制到 `videos/`，发布会保留该目录；脚本可按原 `res://` 路径加载已导出视频。支持自动播放、循环、暂停、尺寸缩放、混音缓冲、音量、简单总线路由、`SpeedScale` 和脚本订阅 `Finished`。总线只允许直连 Master，不支持效果链或 solo；场景序列化信号仍未支持。预编译桥默认支持；只有源码构建才需要显式开启 `NETDOT2D_OGV=ON`。旧包仍可由新运行时读取；含新视频字段的包需要更新运行时。视频画面与音轨使用 `Engine.TimeScale × VideoStreamPlayer.SpeedScale`；倍率为零时暂停推进，非 1 倍时音高随重采样变化。其他音频不跟随游戏时间缩放。

Linux 上可用 `check probe audio/Ogv` 复现三种 Release 桥的体积对照。回归用 FFmpeg 生成片源并核对解码结果，再由 Vulkan 离屏和 SDL Dummy 混音验证播放；FFmpeg 仅用于测试。

### 单文件资源包实验

先正常构建或导出目录包并编译着色器，再用 `dev pack bundle PACK_DIR OUTPUT.ndpack` 生成单文件。运行时传入 `netdot2d OUTPUT.ndpack`，离屏模式同样能以该文件替代目录参数。不传资源路径时，运行器在程序所在目录先找 `pack.ndpack`，不存在时才使用 `pack/`；单文件损坏会直接报错。构建仍默认生成目录包；`build --pack` 的输入仍是目录。

容器只加索引，不更改 `scene.ndb` 或任何素材的原有编码，也不二次压缩。游戏通过限界子流读取条目，没有解包目录。把视频放在运行时包目录的 `media/` 下，即可用 `video.Play("res://media/intro.ogv")` 播放；原生端直接从同一资源包的对应偏移流式拆包。试验版不支持把单文件包当成增量 MOD 挂载；操作系统文件路径和目录枚举也不会透视包内条目。
