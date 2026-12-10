# 构建与测试

命令从仓库根目录执行。统一入口是 `dotnet run --project tools/NetDot2D.Cli -- <命令>`；日常用 `build`、`export`、`check`，维护工具在 `dev` 下。各级命令可用 `--help` 查看用法。

## 构建环境

托管编译、文本解析和单测只需 .NET SDK 10；原生桥另需[本机工具链](native.md#平台工具链)。Godot .NET 只用于编辑、预览和官方对照测试。Bash、Python 和 X11 只用于部分测试，不是正常发布的依赖。

## 构建与发布

```sh
dotnet run --project tools/NetDot2D.Cli -- build --project ./my-godot-project --scene res://Main.tscn --game-project ./my-godot-project/Game.csproj -o ./dist/game
```

不指定项目时构建仓库样例。`--project` 指向原工程目录，`--scene` 指定入口，`--game-project` 指向要编入运行器的 C# 项目。游戏源代码仍用 `using Godot;`；需要静态信号绑定时可导入 [NetDot2D.Signals.props](../src/SourceGenerators/NetDot2D.Signals.props)。

- 默认 JIT，目标机器需 .NET 10；加 `--aot` 生成 Native AOT 版。输出目录包含启动程序、相邻的 `pack/` 和[所需原生库](native.md#运行与部署)。启动时可另传资源包目录；游戏参数放在 `--` 后。
- `dotnet build src/Runtime` 只编托管引擎；`build --without-game` 生成带原生桥、不含游戏的运行器，可与 `--profile core` 组合。
- 默认 `full` 含文字和音频。其他配置和可选编解码器见[原生桥与构建配置](#原生桥与构建配置)。
- JIT 日常构建重新导出，但绑定和场景表未变时保留编译输入的时间戳。导出或着色器编译失败时保留上一次成功的包。

## 独立文本导出

通常直接用 `build`。需要先检查资源包或多次复用导出结果时，可分两步：

```sh
dotnet run --project tools/NetDot2D.Cli -- export samples res://scenes/Mainline.tscn -o ./out/export --bridge /path/to/libnetdot2d.so
dotnet run --project tools/NetDot2D.Cli -- build --pack ./out/export -o ./out/game
```

独立导出读取 `project.godot`、`.tscn`、`.tres` 和源素材，不启动 Godot、不使用 `.godot/imported`。生成 `scene.ndb`、资源和 `Bindings.g.cs`；`build --pack` 不改原导出目录。单独执行 `export` 时，读源图像需要带对应解码器的原生桥（`--bridge` 或 `NETDOT2D_EXPORT_BRIDGE`）；普通 `build` 自动准备。外置 `.gdshader` 仅在发布时需要 shaderc，可用 `NETDOT2D_SHADERC` 指定动态库；内置程序无需编译器。

在 `build`（从源工程构建）或 `export` 的 `--` 后可列附加场景、`--texture res://assets/icon.png` 和 `--shader res://shaders/effect.gdshader`。运行时可用 `GD.Load<T>()` 按原路径查找。完整的[独立导出边界](runtime.md#独立导出的范围)与[包格式](runtime.md#外置着色器与素材)在运行时文档。

## 原生桥与构建配置

[原生构建](native.md)集中说明 full／silent／core、图片和音频选项、SDL 独立／内嵌、缓存和三个桌面工具链。

## 测试

| 目的 | 命令 |
| --- | --- |
| 托管语义，不编原生库 | `check unit` |
| 日常冒烟 | `check smoke`（full JIT） |
| 只测改动模块 | `check list [MODULE]` 和 `check probe NAME [ARG ...]`，如 `check list ui/input` |
| 文本导出 | `check probe SourceExport`、`SourceEntry` 或 `SourceTheme` |
| 样例与发布对照 | `check probe expedition` 或 `check release`，在发布复核或相关改动时使用 |

定向用例按场景、渲染、UI、平台、音频、资源和工作流放在 [tests/](../tests/)。有些用例需要 Linux、Bash、Python/Pillow 或 X11；官方对照另设 `GODOT` 为 Godot .NET 可执行文件。离屏／软件 Vulkan 成功不等于实体显卡、声卡或 Windows 高 DPI 已验收。

离屏截图用 `netdot2d capture PACK_DIR OUTPUT`。可用 `--size WxH[,WxH]` 切换输出尺寸，或分别用 `--probe`、`--audio` 做探针；不能将 `--size` 与后二者混用。

维护内置着色器时，修改模板后运行 `dev shaders rebuild tools/NetDot2D.Cli/Shaders/Builtins.zip` 并提交归档。用 `check probe BuiltinShaders` 验证。单独编译已有导出包的着色器用 `dev shaders PACK`。

## 按场景裁剪节点

默认 `NetDot2DNodeProfile=full`，适合开发或可能加载不同包的通用运行器。固定游戏可在直接发布运行器的 MSBuild 参数里设 `-p:NetDot2DNodeProfile=scene`，配合 JIT trimming 或 Native AOT。构建读取 `NetDot2DPack/scene.ndb` 的入口与附加场景，只生成用到的节点工厂；C# 直接创建的类型仍由 .NET 可达性决定，SDL 不受影响。

要更换场景包时，可用 `-p:NetDot2DKeepNodes=/absolute/path/kinds.txt` 保留额外工厂（一行一个节点类型，支持 `#` 注释）。清单不替代脚本绑定；不能预知替换包类型时用 `full`。纯资源 MOD 不新增节点，无须清单。定向回归：`check probe NodeProfile`。
