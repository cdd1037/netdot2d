# NetDot2D 命令行与诊断

游戏团队通常只需 [NetDot2D NuGet 包](https://github.com/cdd1037/netdot2d/blob/main/docs/nuget.md) 和 `dotnet run`。需要生成宿主、单独检查导出结果或排查资源时，再使用 CLI。

**先分清两个入口。** 本文用 `netdot2d` 表示 CLI，用 `Game` 表示游戏本身。`capture` 是游戏的启动参数，由编进游戏的脚本和运行库执行。

## 选择命令入口

| 手边有什么 | 怎么执行 |
| --- | --- |
| 引擎源码 | 在仓库根目录用 `dotnet run --project tools/NetDot2D.Cli -- --help` 查看命令。下文可用 `dotnet run --project tools/NetDot2D.Cli --` 替换 `netdot2d`。 |
| 已安装的 .NET 工具 | 运行 `netdot2d --help`，本地工具清单也可用 `dotnet netdot2d --help`。 |
| 只还原了引擎 NuGet 包 | 从项目中获取 `NetDot2DCli` 属性，使用 `dotnet "导出器路径" --help`。 |

使用 NuGet 自带工具时，可在游戏根目录用 PowerShell 查找实际路径。先确保[宿主配置](https://github.com/cdd1037/netdot2d/blob/main/docs/game.md)已生效。

```powershell
dotnet restore netdot2d/Game.csproj
$cli = dotnet msbuild netdot2d/Game.csproj -getProperty:NetDot2DCli
dotnet "$cli" export --help
```

`check` 和 `dev native` 需要引擎源码。引擎开发者可查阅[开发与测试](https://github.com/cdd1037/netdot2d/blob/main/docs/development.md)。

## 创建宿主

```sh
netdot2d init ../MyGame
```

从源码运行时默认引用当前引擎源码，独立工具默认引用同版本的引擎包。可用 `--version VERSION` 指定包版本。省略目录时从当前目录向上查找 `project.godot`。命令只创建 `netdot2d/Game.csproj`，遇到已有文件会停止。

## 检查资源包

最快的排查方式是读取已构建的 `pack.ndpack`。下面从游戏根目录执行，假设使用了默认的 Debug 输出目录。

```sh
netdot2d dev pack inspect netdot2d/bin/Debug/net10.0/pack.ndpack scene.json
```

查看 `EntryScene`、`Nodes`、`Scenes`、`Textures` 和 `Shaders`，确认入口、脚本和动态资源是否已经打包。输入也可以是单独的 `scene.ndb` 或 `programs/*.ndb` 描述文件。把输出参数写成 `-` 可将 JSON 打印到终端。

### 单独导出场景

要在编译游戏前检查场景，在引擎仓库根目录运行下面的示例。`dist/quickstart` 必须为空或尚不存在，归档输出文件也不能已存在。

```sh
dotnet run --project tools/NetDot2D.Cli -- export samples res://scenes/QuickStart.tscn -o dist/quickstart
dotnet run --project tools/NetDot2D.Cli -- dev pack inspect dist/quickstart/scene.ndb dist/quickstart.json
dotnet run --project tools/NetDot2D.Cli -- dev shaders dist/quickstart
dotnet run --project tools/NetDot2D.Cli -- dev pack bundle dist/quickstart dist/quickstart.ndpack
```

| 步骤 | 结果 |
| --- | --- |
| `export [PROJECT] [SCENE] -o DIR` | 读取文本场景、源素材和 `project.godot`，写入 `scene.ndb`、`Bindings.g.cs` 及资源。省略场景时用项目主场景。 |
| `dev pack inspect INPUT OUTPUT` | 将二进制描述转为诊断 JSON，便于核对字段。 |
| `dev shaders DIR` | 为目录包准备着色器程序。只用内置着色器时可直接使用工具自带的归档。 |
| `dev pack bundle DIR OUTPUT` | 生成带索引的 `.ndpack`。归档不会替你编译 C# 脚本或绑定。 |

手工归档会收录目录里的普通文件（汇总声明除外）。若用于分发，先把 `Bindings.g.cs`、着色器源文件和诊断数据移出目录。游戏的标准构建已处理绑定和着色器源码，无需手动归档。

独立导出带图片的工程时，用 `--bridge FILE` 或 `NETDOT2D_EXPORT_BRIDGE` 指定**构建机**的原生库文件。`--include-notices` 汇总资源声明。要临时追加资源，可在 `--` 后直接列出场景、图片、着色器或视频的 `res://` 路径。例如在 Windows 上使用本地原生桥时可运行以下命令。

```sh
netdot2d export MyGame -o dist/export --bridge out/bridge/netdot2d.dll -- res://scenes/Chapter2.tscn res://assets/map.png
```

`dev pack encode INPUT.json OUTPUT.ndb` 供测试数据往返使用。修改 JSON 中的版本号无法迁移旧包。重建资源时请回到源工程。

## 离线准备着色器编译器

只有需要编译自定义着色器时才自动下载工具。导出器根据构建机平台选择 ZIP，校验每个程序和依赖库的 SHA-256，缓存在用户数据目录的 `NetDot2D/<工具>/<版本>/<RID>/`。使用内置着色器或命中资源包缓存时无需下载。

联网时运行 `netdot2d dev shaders setup` 一次预装当前主机可用的全部工具。离线主机也可按下表下载需要的 ZIP，保留原文件名，逐个安装。

| 工具 | 用途 | 可用构建机 |
| --- | --- | --- |
| [shaderc 2.23.0](https://github.com/cdd1037/netdot2d/releases/tag/shaderc-2.23.0) | 编译自定义源码 | win-x64、linux-x64、osx-arm64 |
| [SPIRV-Cross 1.4.321.0](https://github.com/cdd1037/netdot2d/releases/tag/spirv-cross-1.4.321.0) | 转换到 Metal 或 D3D12 | win-x64、linux-x64、osx-arm64 |
| [DXC 1.8.2505.1](https://github.com/cdd1037/netdot2d/releases/tag/dxc-1.8.2505.1) | 生成 D3D12 的 DXIL | win-x64、linux-x64 |

例如在 Windows x64 上准备全部工具。下面复用前面查到的 `$cli`。

```powershell
dotnet "$cli" dev shaders setup ./shaderc-2.23.0-win-x64.zip
dotnet "$cli" dev shaders setup ./spirv-cross-1.4.321.0-win-x64.zip
dotnet "$cli" dev shaders setup ./dxc-1.8.2505.1-win-x64.zip
$env:NETDOT2D_SHADER_TOOLS_AUTO_DOWNLOAD = "0"
```

设为 `0` 后，构建时缺少工具或校验失败会直接报错。显式执行 `setup` 不受此开关限制。

## 运行游戏并截图

自动生成的宿主将普通启动参数直接交给脚本，如 `dotnet Game.dll --level 2`。首个参数为 `capture` 或单独传入 `-h`、`--help` 时，由运行器处理。普通启动时，单独传入文件路径也会作为游戏参数。

自定义入口直接调用 `Bindings.Run(args)` 或 `Player.Run(args)` 时，可按 `[PACK] [-- GAME_ARGS]` 传入资源包路径和脚本参数。运行器按以下顺序选择**一份**包。选中的包损坏时会直接报错。

1. 命令行传入的目录或归档。
2. 编入游戏程序集的资源包。
3. 程序旁的 `pack.ndpack`。
4. 程序旁含 `scene.ndb` 的 `pack/` 目录。

在游戏输出目录执行以下命令。示例假定程序集名为 `Game.dll`，输出为二进制 PPM。使用自包含程序时，可将 `dotnet Game.dll` 换成 `./Game` 或 `.\Game.exe`。

```sh
dotnet Game.dll capture frame.ppm
dotnet Game.dll capture resized --size 640x360,1280x720
```

第二条命令生成 `resized.1.ppm` 和 `resized.2.ppm`。只有一个尺寸时直接使用给定输出文件名。命令会启动场景并执行脚本。普通截图不会模拟鼠标点击。

| 需求 | 写法与限制 |
| --- | --- |
| 截取嵌入包 | `dotnet Game.dll capture - frame.ppm`，可强制选择内嵌包。省略包参数时自动按上述顺序选择。 |
| 指定大小 | `--size WxH[,WxH]`，宽高各为 1–4096，不能与 `--probe` 或 `--audio` 同用。 |
| 运行验证脚本 | `--probe scenes` 最多推进 30 帧，脚本须主动退出。 |
| 同时采集音频 | `--audio FILE` 需要启用音频的构建和包含音频的资源包。 |
| 截图时传递脚本参数 | 例如 `dotnet Game.dll capture frame.ppm -- --level 2`。脚本从 `OS.GetCmdlineUserArgs()` 读取。 |

离屏运行可设置 `SDL_VIDEODRIVER=offscreen` 和 `SDL_AUDIODRIVER=dummy`，仍需可用的图形后端。截图只包含主窗口。

## 退出码

CLI 成功返回 `0`，命令用法错误通常返回 `2`，数据或文件错误通常返回 `1`，主动取消返回 `130`。调用外部工具时也可能返回该工具的退出码。
