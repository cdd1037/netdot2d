# 构建与测试

[快速开始](../README.md)列出 Linux 构建依赖，[运行时契约](runtime.md)列出可用功能和边界。下面命令从 NetDot2D 仓库根目录执行。

## 构建与检查

1. 在官方 Godot .NET 中编辑、导入和运行项目。导出时使用 `res://export/Export.tscn`，在 `--` 后依次传入入口场景、空输出目录，以及要动态加载的其他场景或命名资源。场景引用可自动加入包；未打包的路径不能在运行时临时解析。
2. 用 `python3 tools/shaders/compile.py PACK` 编译包内着色器。把 `PACK` 传给运行器的 `NetDot2DPack` 构建属性，外部游戏以 `NetDot2DGameProject` 引用适配后的 C# 项目。游戏项目可导入 `src/SourceGenerators/NetDot2D.Signals.props` 生成静态信号绑定。
3. `dotnet build` 用于 JIT 开发；发布 Native AOT 时使用 `dotnet publish src/Runtime -r linux-x64 -p:PublishAot=true -p:OptimizationPreference=Speed`。将运行器、匹配的 SDL／原生桥和导出包一起分发，不包含生成源码、编辑器导入缓存或调试符号。

| 目的 | 入口 |
| --- | --- |
| 托管语义 | `tests/check.sh unit`。 |
| 日常冒烟 | `tests/check.sh smoke`，只运行 full JIT。 |
| 定向回归 | `tests/check.sh list [MODULE]` 列出全部或指定模块的用例，`tests/check.sh probe NAME [ARG ...]` 运行指定用例。 |
| 完整样例 | `tests/check.sh probe expedition`，在官方 Godot 与 Linux JIT 对照探索、暂停、设置及跨进程读档。 |
| 发布复核 | `tests/check.sh release`，比较官方 Godot 与发布配置的文字和 PCM，并对照 JIT／AOT 帧。只在准备发布或相关模块变更时运行。 |

测试按 `scene`、`rendering`、`ui`（控件、输入和文字）、`platform`、`audio`、`resources` 和 `workflow` 分类。例如 `tests/check.sh list ui/input` 或 `tests/check.sh probe ScreenEffects`。

场景导出和 JIT 探针共用 `tests/lib/runtime.sh`。修改哪一层就跑对应的定向用例；平时无需重复发布或跑全套。窗口对照需要 X11，测试通常使用独立的 `DISPLAY`、Vulkan 软件驱动和 SDL dummy 音频。样例通过不等于实体声卡、高 DPI 桌面或真实游戏资源通过。

## 项目与产物命名

`build.sh` 的发布目录包含 `netdot2d`（JIT 启动脚本或 AOT 可执行文件）。直接使用 `dotnet publish src/Runtime` 时，.NET 的产物名称是 `NetDot2D.Runtime`。JIT 的托管入口是 `NetDot2D.Runtime.dll`，C# 兼容库是 `NetDot2D.Compatibility.dll`。Linux 原生桥是 `libnetdot2d.so`，SDL 独立为 `libSDL3.so.0`。

发布属性统一使用 `NetDot2D` 前缀。PCK 资源旁挂目录使用 `.netdot2d`。游戏源代码仍用 `using Godot;`。

## 按场景裁剪节点

默认 `NetDot2DNodeProfile=full`，开发和需要加载不同场景包的通用运行器继续用这一档。固定游戏可在 JIT trimming 或 Native AOT 发布参数中加：

```sh
-p:NetDot2DNodeProfile=scene
```

构建读取 `NetDot2DPack/scene.json` 的入口及所有附加场景，生成仅含这些节点的工厂和专属属性绑定。C# 直接创建的控件照常保留；全局渲染、布局、安全检查及其他仍被引用的方法按 .NET 可达性保留。原生 SDL 库不变。

运行时会替换场景包时，可用 `-p:NetDot2DKeepNodes=/absolute/path/kinds.txt` 补充节点类型（一行一个 Godot 类名，允许 `#` 注释）。清单只保留 NetDot2D 支持的节点工厂，不替代脚本绑定。发布后无法确定替换包所需类型时用 `full`。缺失类型会报出具体节点和类型，不会降级为另一种控件。现有的纯资源 MOD 覆盖不新增节点，无需清单。

回归入口：`tests/check.sh probe NodeProfile`。有原生依赖和渲染环境时，设置 `NETDOT2D_PROFILE_RENDER=1` 可同时核对两种配置的实际画面。
