# 项目接入与回归

[快速开始](../README.md)列出 Linux 构建依赖，[运行时契约](runtime.md)列出可用功能和边界。下面命令从 Slim2D 仓库根目录执行。

## 构建与检查

1. 在官方 Godot .NET 中编辑、导入和运行项目。导出时使用 `Export.tscn`，在 `--` 后依次传入入口场景、空输出目录，以及要动态加载的其他场景或命名资源。场景引用可自动加入包；未打包的路径不能在运行时临时解析。
2. 用 `python3 Tools/compile.py PACK` 编译包内着色器。把 `PACK` 传给运行器的 `Slim2DPack` 构建属性，外部游戏以 `Slim2DGameProject` 引用适配后的 C# 项目。游戏项目可导入 `SourceGenerators/Slim2D.Signals.props` 生成静态信号绑定。
3. `dotnet build` 用于 JIT 开发；发布 Native AOT 时使用 `dotnet publish -r linux-x64 -p:PublishAot=true -p:OptimizationPreference=Speed`。将运行器、匹配的 SDL／原生桥和导出包一起分发，不包含生成源码、编辑器导入缓存或调试符号。

| 目的 | 入口 |
| --- | --- |
| 托管语义 | `Checks/check.sh unit`。 |
| 日常冒烟 | `Checks/check.sh smoke`（等同 `./verify.sh dev`），只运行 full JIT。 |
| 定向回归 | `Checks/check.sh list` 列出用例，`Checks/check.sh probe NAME [ARG ...]` 运行指定用例。 |
| 完整样例 | `Checks/expedition.sh`，在官方 Godot 与 Linux JIT 对照探索、暂停、设置及跨进程读档。 |
| 发布复核 | `./verify.sh release`，比较官方 Godot 与发布配置的文字和 PCM，并对照 JIT／AOT 帧。只在准备发布或相关模块变更时运行。 |

窗口对照需要 X11，测试通常使用独立的 `DISPLAY`、Vulkan 软件驱动和 SDL dummy 音频。样例通过不等于实体声卡、高 DPI 桌面或真实游戏资源通过。

## 按场景裁剪节点

默认 `Slim2DNodeProfile=full`，开发和需要加载不同场景包的通用运行器继续用这一档。固定游戏可在 JIT trimming 或 Native AOT 发布参数中加：

```sh
-p:Slim2DNodeProfile=scene
```

构建读取 `Slim2DPack/scene.json` 的入口及所有附加场景，生成仅含这些节点的工厂和专属属性绑定。C# 直接创建的控件照常保留；全局渲染、布局、安全检查及其他仍被引用的方法按 .NET 可达性保留。原生 SDL 库不变。

运行时会替换场景包时，可用 `-p:Slim2DKeepNodes=/absolute/path/kinds.txt` 补充节点类型（一行一个 Godot 类名，允许 `#` 注释）。清单只保留 Slim2D 支持的节点工厂，不替代脚本绑定。发布后无法确定替换包所需类型时用 `full`。缺失类型会报出具体节点和类型，不会降级为另一种控件。现有的纯资源 MOD 覆盖不新增节点，无需清单。

回归入口：`Checks/check.sh probe NodeProfile`。有原生依赖和渲染环境时，设置 `SLIM2D_PROFILE_RENDER=1` 可同时核对两种配置的实际画面。

