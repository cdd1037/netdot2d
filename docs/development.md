# 构建与测试

命令从仓库根目录执行。统一入口是 `dotnet run --project tools/NetDot2D.Cli -- <命令>`；日常用 `build`、`export`、`check`，维护工具在 `dev` 下。用 `build --help`、`export --help`、`check --help` 或 `dev --help` 查看用法；`dev native --help` 等维护子命令也能查看维护命令表。

## 构建环境

**日常开发主引擎不需要 C/C++ 环境。** 安装 .NET SDK 10，用发布好的 `NetDot2D.Native` 编译仓库里的 C# 源码和运行托管测试。示例版本对应首个公开预发行候选；包尚未发布时请换用已有原生版本和包源。[完整命令和本地源用法](nuget.md#引擎贡献者直接改-c-源码)

图形运行需要可用的 Vulkan 驱动，不需要 Vulkan SDK。已有导出资源包可直接使用；只有构建阶段处理项目外置着色器时才需要 shaderc。Godot .NET 只用于编辑、预览和官方对照测试。

CLI 的 `build` 和 `check smoke` 默认复用预编译原生包。修改原生代码时用 `build --build-native`；部分原生探针也需要[本机工具链](native.md#平台工具链)。Linux 从源码编译 SDL 时需要 X11 开发库，但不需要开着 X11 桌面。Bash、Python 和活动的 X11 显示只用于相应测试。

## 构建与发布

无游戏输入时构建仓库样例。`--project` 指向原 Godot 工程目录，`--scene` 指定入口。带 C# 脚本的外部工程用 `--game-project` 指定 **NetDot2D 用的 .csproj**。CLI 不会改写原 `Godot.NET.Sdk` 项目。保留原项目供编辑器使用，另建一个引用兼容层、编译同一份游戏源码的项目。源码仍用 `using Godot;`。

例如，原工程在 `./my-godot-project`，把下面的最小项目存为 `./publish/Game.NetDot2D.csproj`，按实际源码目录调整 `Compile Include`：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="../my-godot-project/scripts/**/*.cs" />
    <ProjectReference Include="../src/Compatibility/NetDot2D.Compatibility.csproj" />
  </ItemGroup>
  <!-- 若游戏使用 [Signal]，可在此导入 ../src/SourceGenerators/NetDot2D.Signals.props。 -->
</Project>
```

```sh
dotnet run --project tools/NetDot2D.Cli -- build --project ./my-godot-project --scene res://Main.tscn --game-project ./publish/Game.NetDot2D.csproj -o ./dist/game
```

- 默认 JIT，目标机器需 .NET 10；`--aot` 只改变 .NET 的编译方式，原生桥照常使用预编译包。输出目录包含启动程序、相邻的 `pack/` 和[所需原生库](native.md#运行与部署)。启动时可另传资源包目录；游戏参数放在 `--` 后。
- `dotnet build src/Runtime` 只编托管引擎；`build --without-game` 生成带原生桥、不含游戏的运行器，可与 `--profile core` 组合。它不绑定游戏 C#，启动时要显式提供相应配置支持的无脚本包；带脚本的包请连同源码一起发布。
- 默认 `full` 含文字和音频。预编译桥已内嵌 SDL 并启用可选编解码器，普通构建不需要设置原生编解码器开关；`--profile` 控制托管功能。要定制原生模块或链接方式，用 `--build-native`。
- `--rid win-x64|linux-x64|osx-arm64` 选择产物平台。不传时用本机 .NET SDK 的平台。编译外置着色器、解码源素材时用本机工具，发布包只放目标平台的原生库。
- JIT 日常构建重新导出，但绑定和场景表未变时保留编译输入的时间戳。导出或着色器编译失败时保留上一次成功的包。

## 独立文本导出

通常直接用 `build`。需要先检查资源包或多次复用导出结果时，可分两步：

```sh
dotnet run --project tools/NetDot2D.Cli -- export samples res://scenes/Mainline.tscn -o ./out/export --bridge /path/to/libnetdot2d.so
dotnet run --project tools/NetDot2D.Cli -- build --pack ./out/export -o ./out/game
```

独立导出读取 `project.godot`、`.tscn`、`.tres` 和源素材，不启动 Godot、不使用 `.godot/imported`。生成 `scene.ndb`、资源和 `Bindings.g.cs`；`build --pack` 不改原导出目录。单独执行 `export` 时，读源图像需要带对应解码器的原生桥（`--bridge` 或 `NETDOT2D_EXPORT_BRIDGE`）；普通 `build` 自动准备。只有编译外置 `.gdshader` 时才需要 shaderc；内置程序和已编译资源包无需编译器。

上面的 `--pack` 示例使用仓库样例源码。若包来自带 C# 脚本的外部工程，第二步仍须传入与导出时相同源码对应的 `--game-project`。

在 `build`（从源工程构建）或 `export` 的 `--` 后可列附加场景、`--texture res://assets/icon.png` 和 `--shader res://shaders/effect.gdshader`。运行时可用 `GD.Load<T>()` 按原路径查找。完整的[独立导出边界](runtime.md#独立导出的范围)与[包格式](runtime.md#外置着色器与素材)在运行时文档。

## 原生桥与构建配置

[原生构建](native.md)集中说明 full／silent／core、图片和音频选项、SDL 独立／内嵌、缓存和三个桌面工具链。

## 测试

| 目的 | 命令 |
| --- | --- |
| 托管语义，不编原生库 | `check unit` |
| 日常冒烟 | `check smoke`（full JIT） |
| 只测改动模块 | `check list` 或 `check list ui/input`；用 `check probe SourceEntry` 或 `check probe workflow/SourceEntry` 运行 |
| 文本导出 | `check probe SourceExport`、`SourceEntry` 或 `SourceTheme` |
| 样例与发布对照 | `check probe expedition` 或 `check release`，在发布复核或相关改动时使用 |

`check probe` 和 `check release` 目前只支持 Linux，需要 Bash；`check unit`、`check list` 和 `check smoke` 不受这个限制。定向用例在 [tests/](../tests/) 下，可用短名称，也可用模块路径避免重名。准备依赖时看具体脚本：

- 通过公共助手从源码构建的探针使用静态依赖和锁定版 SDL，不用预设 SDL 路径。可用 `NETDOT2D_TEST_BRIDGE_DIR` 复用带所需功能的 Linux 桥和配套 SDL；`Mp3` 和 `Svg` 要比较编解码器开关，会重新构建两份桥。`Mp3` 另需带 libmp3lame 的 ffmpeg。
- `SourceExport`、`SourceEntry` 不需要 Godot；`SourceTheme` 设置 `GODOT` 后才追加官方对照。官方对照需要时，将 `GODOT` 指向 Godot 4.8 正式版 .NET；`check probe Godot48` 验证官方重新保存后的场景通过独立导出和运行。
- `expedition` 等桌面对照还需要可用的测试用 X11 `DISPLAY`；`check release` 另需 Native AOT 工具链和 Python/Pillow。直接编 C 探针的 `ime` 和 `ExclusiveFullscreen` 仍需 `SDL_SRC` 与 `SDL_BUILD_AUDIO`。

离屏或软件 Vulkan 验证不覆盖实体显卡、声卡或 Windows 高 DPI。

离屏截图用 `netdot2d capture PACK_DIR OUTPUT`，输出格式为 PPM。可用 `--size WxH[,WxH]` 指定尺寸；`--probe ui|text` 是样例专用入口，`--audio FILE` 需要音频构建和含音频的包。`--size` 不能与 `--probe` 或 `--audio` 同用。

首次编译外置着色器前运行 `dotnet run --project tools/NetDot2D.Cli -- dev shaders setup`。它只从 [GitHub Release](https://github.com/cdd1037/netdot2d/releases/tag/shaderc-2.23.0) 下载当前平台的固定版本（Windows x64、Linux x64、macOS ARM64），校验后安装到用户数据目录。离线时也可在另一台机器下载对应 ZIP，再执行 `dev shaders setup ZIP`。正常编译只读本地，不自动联网，也不依赖系统已装的 shaderc。

维护内置着色器时，修改模板后运行 `dev shaders rebuild tools/NetDot2D.Cli/Shaders/Builtins.zip` 并提交归档。用 `check probe BuiltinShaders` 验证。单独编译已有导出包的着色器用 `dev shaders PACK`。

## 按场景裁剪节点

默认 `NetDot2DNodeProfile=full`，适合开发或可能加载不同包的通用运行器。固定游戏可在直接发布运行器的 MSBuild 参数里设 `-p:NetDot2DNodeProfile=scene`，配合 JIT trimming 或 Native AOT。构建读取 `NetDot2DPack/scene.ndb` 的入口与附加场景，只生成用到的节点工厂；C# 直接创建的类型仍由 .NET 可达性决定，SDL 不受影响。

要更换场景包时，可用 `-p:NetDot2DKeepNodes=/absolute/path/kinds.txt` 保留额外工厂（一行一个节点类型，支持 `#` 注释）。清单不替代脚本绑定；不能预知替换包类型时用 `full`。纯资源 MOD 不新增节点，无须清单。定向回归：`check probe NodeProfile`。


## 玩家发布

`build --player --rid RID -o OUTPUT` 使用同一套游戏输入选项，但发布自包含的玩家产物，不要求玩家装 .NET。三端各发布一次，默认输出为 `dist/player/<rid>/<profile>`。也可组合 `--player --aot`，仍默认复用原生桥。不能和 `--without-game` 一起用。Windows 构建 Linux 或 macOS 玩家版时，输出目录里是保留可执行权限的 `.tar.gz`，在目标系统解压后使用。

| 平台 | 玩家启动 | 开发者直接启动 |
| --- | --- | --- |
| Windows | 双击无控制台的 `netdot2d.exe` | 可从命令行传参；需要控制台输出或 `capture` 时用普通 `build` 的产物。 |
| macOS | 双击输出目录内的 `OUTPUT.app` | 直接执行 `OUTPUT.app/Contents/MacOS/netdot2d`，照常读日志。 |
| Linux | 用同目录的 `NetDot2D.desktop`，或在支持的文件管理器直接打开 `netdot2d` | 直接执行 `./netdot2d`，照常读日志。启动器应与程序同放，有些桌面需要先标记信任。 |

macOS 玩家版还需同架构的 `libMoltenVK.dylib`。在 macOS 上可用 Vulkan SDK 或常见 Homebrew 路径里的库；跨端打包时用 `--moltenvk FILE` 指向预编译文件。CLI 将它放进 `Contents/Frameworks`，玩家不用额外安装。若选 `--include-notices`，按提示把配套许可放在库旁。`.app` 默认未签名和公证。Windows 和 Linux 的玩家机仍需可用的 Vulkan 驱动。

玩家产物无参数启动时会自动读取程序旁边的 `pack.ndpack` 或 `pack/`。仍可从命令行显式指定路径。游戏输出和启动错误另存于用户应用数据目录的 `NetDot2D/logs/player-<pid>.log`。普通 `build` 不更改启动方式，不为开发程序额外写玩家日志。玩家模式开 `--include-notices` 时，也汇总随包的 .NET 运行时声明。

## 第三方声明

游戏发布默认不生成声明文件。`build --include-notices` 将本次原生桥的声明及识别到的随包内置字体声明汇总为可执行文件旁的 `THIRD-PARTY-NOTICES.txt`；单独 `export … --include-notices` 只汇总资源包中的已知素材声明。`dev pack bundle` 不把这份文件藏进资源容器，请随游戏单独分发。使用外部依赖与自带素材时，作者需要补上相应声明；未选择生成文件并不免除发布时的声明要求。shaderc 只随构建工具分发，不进游戏。
