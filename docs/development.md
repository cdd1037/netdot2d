# 构建与测试

[快速开始](../README.md)列出 Linux 构建依赖，[运行时契约](runtime.md)列出可用功能和边界。下面命令从 NetDot2D 仓库根目录执行。

## 构建与检查

统一入口是 `dotnet run --project tools/NetDot2D.Cli -- <命令>`。例如：

```sh
dotnet run --project tools/NetDot2D.Cli -- export samples res://scenes/Mainline.tscn ./dist/pack
dotnet run --project tools/NetDot2D.Cli -- shaders ./dist/pack
```

`GODOT` 指向官方 Godot .NET 可执行文件；可用 `PYTHON`、`CMAKE` 指定可执行文件路径。Windows 上 Python 默认命令是 `python`，其他平台为 `python3`。Python 只用于资源同步、部分回归和可选的依赖版本校验；`shaders` 由 .NET 调用 shaderc 动态库。非系统安装可用 `NETDOT2D_SHADERC` 指向库的完整路径。

1. 在官方 Godot .NET 中编辑项目。CLI 的 `export` 在 Godot 工程内调用 `res://export/Export.tscn`，入口场景之后传入空输出目录和附加场景／命名资源。外部项目需带通用导出器和共享包定义。
2. 用 `shaders PACK` 编译包内着色器。把 `PACK` 传给运行器的 `NetDot2DPack` 构建属性，外部游戏以 `NetDot2DGameProject` 引用适配后的 C# 项目。游戏项目可导入 `src/SourceGenerators/NetDot2D.Signals.props` 生成静态信号绑定。
3. `dotnet build` 用于 JIT 开发；发布 Native AOT 时使用 `dotnet publish src/Runtime -r linux-x64 -p:PublishAot=true -p:OptimizationPreference=Speed`。将运行器、匹配的 SDL／原生桥和导出包一起分发，不包含生成源码、编辑器导入缓存或调试符号。

| 目的 | 入口 |
| --- | --- |
| 托管语义 | `check unit`。 |
| 日常冒烟 | `check smoke`，只运行 full JIT。 |
| 定向回归 | `check list [MODULE]` 列出全部或指定模块的用例，`check probe NAME [ARG ...]` 运行指定用例。 |
| 完整样例 | `check probe expedition`，在官方 Godot 与 Linux JIT 对照探索、暂停、设置及跨进程读档。 |
| 发布复核 | `check release`，比较官方 Godot 与发布配置的文字和 PCM，并对照 JIT／AOT 帧。只在准备发布或相关模块变更时运行。 |

测试按 `scene`、`rendering`、`ui`（控件、输入和文字）、`platform`、`audio`、`resources` 和 `workflow` 分类。例如 `check list ui/input` 或 `check probe ScreenEffects`。

`check unit` 和 `check list` 不需要原生桥。现有 `check probe` 用例及 `check release` 的 X11 对照在 Linux 上运行，部分用例仍使用 Bash。Windows／macOS 上运行这些命令会明确提示平台限制。修改哪一层就跑对应的定向用例；平时无需重复发布或跑全套。窗口对照需要 X11，测试通常使用独立的 `DISPLAY`、Vulkan 软件驱动和 SDL dummy 音频。样例通过不等于实体声卡、高 DPI 桌面或真实游戏资源通过。

## 原生桥

`native sdl SDL_SOURCE BUILD_DIR [audio]` 配置和编译 SDL。Linux 上使用 `native bridge SDL_BUILD OUTPUT [audio] [text] [mp3] [jpeg] [webp] [svg]` 构建并安装桥和 SDL，使用 `tools/native/CMakePresets.json` 的 `linux-release` 配置。Windows／macOS 的原生桥适配仍未开放；CMake 不会把 Linux 的驱动、库或链接参数套到其他平台。

静态依赖的源码清单锁定到 Godot 4.8 RC2。日常原生构建由 CMake 直接编译，不需要 Python；编辑源码只重编受影响的对象。升级 Godot 时手动运行 `python3 tools/native/check-godot-vendor.py /path/to/godot`，核对差异后再用 `--update` 更新清单。

## 项目与产物命名

`build` 的发布目录包含 `netdot2d`（JIT 应用宿主或 AOT 可执行文件）。直接使用 `dotnet publish src/Runtime` 时，.NET 的产物名称是 `NetDot2D.Runtime`。JIT 的托管入口是 `NetDot2D.Runtime.dll`，C# 兼容库是 `NetDot2D.Compatibility.dll`。Linux 原生桥是 `libnetdot2d.so`，SDL 独立为 `libSDL3.so.0`。

发布属性统一使用 `NetDot2D` 前缀。PCK 资源旁挂目录使用 `.netdot2d`。游戏源代码仍用 `using Godot;`。

## 按场景裁剪节点

默认 `NetDot2DNodeProfile=full`，开发和需要加载不同场景包的通用运行器继续用这一档。固定游戏可在 JIT trimming 或 Native AOT 发布参数中加：

```sh
-p:NetDot2DNodeProfile=scene
```

构建读取 `NetDot2DPack/scene.json` 的入口及所有附加场景，生成仅含这些节点的工厂和专属属性绑定。C# 直接创建的控件照常保留；全局渲染、布局、安全检查及其他仍被引用的方法按 .NET 可达性保留。原生 SDL 库不变。

运行时会替换场景包时，可用 `-p:NetDot2DKeepNodes=/absolute/path/kinds.txt` 补充节点类型（一行一个 Godot 类名，允许 `#` 注释）。清单只保留 NetDot2D 支持的节点工厂，不替代脚本绑定。发布后无法确定替换包所需类型时用 `full`。缺失类型会报出具体节点和类型，不会降级为另一种控件。现有的纯资源 MOD 覆盖不新增节点，无需清单。

回归入口：`check probe NodeProfile`。有原生依赖和渲染环境时，设置 `NETDOT2D_PROFILE_RENDER=1` 可同时核对两种配置的实际画面。
