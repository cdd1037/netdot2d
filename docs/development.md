# 构建与测试

游戏日常使用 `dotnet run`、`dotnet build` 和 `dotnet publish`。本文档中的维护者诊断命令可以通过 `dotnet run --project tools/NetDot2D.Cli --` 执行。

平台主线和未来的移动端、Web 约束见[多平台适配备忘](platform-roadmap.md)。

## 构建环境

**日常开发主引擎不需要 C/C++ 环境。** 安装 .NET SDK 10，用发布好的 `NetDot2D.Native` 编译仓库里的 C# 源码和运行托管测试。示例版本对应首个公开预发行候选；包尚未发布时请换用已有原生版本和包源。[完整命令和本地源用法](nuget.md#引擎贡献者直接改-c-源码)

图形运行需要可用的 Vulkan 驱动，不需要 Vulkan SDK。已有导出资源包可直接使用；只有构建阶段处理项目外置着色器时才需要 shaderc。Godot .NET 只用于编辑、预览和官方对照测试。

普通游戏用 NuGet 上的原生桥。只有修改原生代码才需要[原生工具链](native.md)，部分引擎测试也需要 Bash、Python 或 X11。

## 接入已有游戏

### 游戏自己的 .NET 项目

在 Godot 中设置主场景，再提交一个普通的 .NET 10 可执行项目，让它引用支持自动资源构建的 `NetDot2D` NuGet。例如宿主位于 `netdot2d/Game.csproj`，Godot 工程和脚本在上一级：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <NetDot2DProjectDir>$(MSBuildProjectDirectory)/..</NetDot2DProjectDir>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="NetDot2D" Version="YOUR_NETDOT2D_VERSION" />
    <Compile Include="../Scripts/**/*.cs" />
  </ItemGroup>
</Project>
```

若宿主和 `project.godot` 在同一目录，省略 `NetDot2DProjectDir` 和显式脚本绑定项即可；项目已有入口时，把 `NetDot2DAutoEntryPoint` 设为 `false`，再从自己的入口调用 `NetDot2D.Runtime.Bindings.Run(args)`。如需生成项目，可从引擎源码执行 `dotnet run --project tools/NetDot2D.Cli -- init /path/to/game --version VERSION`，这不会改动 Godot 的项目文件。
启动时主窗口先绘制 `application/boot_splash/bg_color`，不等待入口场景的第一帧；启动底色独立于游戏的默认清屏色。目前仅绘制底色，不绘制 Godot 启动画面图片。

`canvas_items` 支持 `ignore`、`keep`、`keep_width`、`keep_height` 和 `expand`。原生子窗口独立选择缩放方式；主窗口的实际渲染尺寸改变时，即使逻辑画布不变，也会发出 `SizeChanged`。

运行和发布由游戏项目决定；可直接用自己的 `.sln`、`.pubxml`、`PublishAot`、`PublishTrimmed`、项目引用和目标。引擎贡献者需测试未打包源码时，可在类似 [样例宿主](../samples/Host/Game.csproj) 的单独项目导入源码 targets，而不是同时引用 NuGet。源代码导出器由同一次 .NET 还原和构建处理，不会复制到游戏输出。

### 项目资源配置

只有动态加载的资源没有被主场景引用时，才需要在 `project.godot` 旁列出它们。所有字段都可省略：

```json
{
  "scenes": ["res://scenes/Chapter2.tscn"],
  "textures": ["res://assets/icons/map.png"],
  "shaders": ["res://shaders/water.gdshader"]
}
```

### 独立文本导出

只想检查导出结果、诊断源资源时，用 `export PROJECT [SCENE] -o DIR`。它读取 `project.godot`、文本场景和源素材，不用 Godot 导入缓存；输出 `scene.ndb` 和 `Bindings.g.cs`。图片解码用 `--bridge FILE` 指定本机原生桥。可通过 `dev pack inspect INPUT OUTPUT` 查看二进制场景，也可以直接检查默认的 `pack.ndpack`，或用 `dev shaders PACK` 单独编译程序。正常游戏构建不需要手动导出再组装。

## 测试

从仓库根目录构建并检查所有托管模块。下面的完整配置与托管 CI 一致。

```sh
dotnet build NetDot2D.slnx -c Release -p:NetDot2DAudio=true -p:NetDot2DText=true
dotnet run --project tests/unit -c Release --no-build
dotnet run --project tests/unit -c Release --no-build -- --list
dotnet run --project tests/unit -c Release --no-build -- scene rendering
```

省略音频和文本开关即可检查精简构建。选择模块时使用 `host`、`resources`、`scene`、`platform`、`rendering`、`ui` 或 `workflow`。未知模块会返回退出码 2。各模块的职责见[项目结构与改动指南](architecture.md)。

| 目的 | 命令 |
| --- | --- |
| 全部托管检查，无需编译原生桥 | `check unit` |
| 按模块运行托管检查 | `check unit --list` 或 `check unit scene resources` |
| 日常冒烟 | `check smoke`（按钮样例，离屏，不需要 shaderc） |
| 只测改动模块 | `check list` 或 `check list ui/input`；用 `check probe SourceEntry` 或 `check probe workflow/SourceEntry` 运行 |
| 游戏接入 | `check probe ProjectBuild`（源码入口）或 `check probe GameTool`（NuGet 接入、试跑、裁剪和本机发布；用 `--verify-aot` 加测 Native AOT） |
| 文本导出 | `check probe SourceExport`、`SourceEntry` 或 `SourceTheme` |
| 本机玩家包（Linux x64） | `check probe PlayerRelease`，只打包并启动 Linux 产物 |
| 样例导出对照 | `check probe SampleScenes` 逐个导出样例，用同一个运行器比较脚本日志和离屏截图 |
| 样例与发布对照 | `check probe expedition` 或 `check release`，在发布复核或相关改动时使用 |

`check probe` 和 `check release` 目前只支持 Linux，需要 Bash；`check unit`、`check list` 和 `check smoke` 不受这个限制。定向用例在 [tests/](../tests/) 下，可用短名称，也可用模块路径避免重名。准备依赖时看具体脚本：

- 通过公共助手从源码构建的探针使用静态依赖和锁定版 SDL，不用预设 SDL 路径。可用 `NETDOT2D_TEST_BRIDGE_DIR` 复用带所需功能的 Linux 桥和配套 SDL；`Mp3` 和 `Svg` 要比较编解码器开关，会重新构建两份桥。`Mp3` 另需带 libmp3lame 的 ffmpeg。
- `SourceExport`、`SourceEntry` 不需要 Godot；`SourceTheme` 设置 `GODOT` 后才追加官方对照。官方对照需要时，将 `GODOT` 指向 Godot 4.8 正式版 .NET；`check probe Godot48` 验证官方重新保存后的场景通过独立导出和运行。对照测试用 `--language en` 固定无界面导入进程的语言。在 Windows 中文环境中，Godot 4.8 .NET 的无界面编辑器可能在加载 C# 项目时崩溃，手动验证时可用 `godot --headless --language en --path samples --editor --import`。
- `expedition` 等桌面对照还需要可用的测试用 X11 `DISPLAY`；`check release` 另需 Native AOT 工具链和 Python/Pillow。直接编 C 探针的 `ime` 和 `ExclusiveFullscreen` 仍需 `SDL_SRC` 与 `SDL_BUILD_AUDIO`。

### 样例导出对照

[SampleScenes](../tests/workflow/SampleScenes/check.sh) 分别用独立导出器和 Godot .NET 中的对照导出器生成资源，再用同一个 NetDot2D 运行器逐字节比较截图，并检查脚本日志。引用 `scripts/verification/` 的场景只验证导出。此项检查能发现两种导出路径的差异，不能证明结果与 Godot 自身渲染的每个像素都一致。

Linux 可在设置 `GODOT` 后运行 `dotnet run --project tools/NetDot2D.Cli -- check probe SampleScenes`。使用 Windows Git Bash 和本地构建的完整原生桥时，从仓库根目录执行以下命令。将可执行文件路径替换为本机的 Godot 4.8 .NET 控制台版本。

```bash
export GODOT='C:/Tools/Godot/Godot_v4.8-stable_mono_win64_console.exe'
MSYS2_ARG_CONV_EXCL='res://' bash tests/workflow/SampleScenes/check.sh --bridge out/bridge/netdot2d.dll
```

脚本会打印保留对照包、图片和日志的临时目录。离屏验证不覆盖真实桌面窗口、声卡或 Windows 高 DPI。

离屏截图用 `netdot2d capture PACK_DIR OUTPUT`，输出格式为 PPM。可用 `--size WxH[,WxH]` 指定尺寸；`--probe ui|text` 是样例专用入口，`--audio FILE` 需要音频构建和含音频的包。`--size` 不能与 `--probe` 或 `--audio` 同用。

交叉打包不是日常开发检查。只有要检查目标平台的包结构时，才显式运行 `check probe PlayerRelease --windows`，或 `check probe PlayerRelease --macos /path/to/libMoltenVK.dylib`。这两项在 Linux x64 上检查打包文件，不在 Windows 或 macOS 上运行游戏。`check release` 是 Linux 上的运行时对照，不会触发交叉打包。

第一次实际编译外置着色器时，导出器自动从 [GitHub Release](https://github.com/cdd1037/netdot2d/releases/tag/shaderc-2.23.0) 下载并校验当前构建主机的固定版本，缓存到用户数据目录。没有外置 shader、资源包仍有效或工具已安装时，不为 shaderc 联网；发布产物不携带它。离线构建或禁网 CI 可设环境变量 `NETDOT2D_SHADERC_AUTO_DOWNLOAD=0`；有外置 shader 时可先用 `dev shaders setup ZIP` 预置已下载的对应平台 ZIP。游戏宿主可直接用 NuGet 包内的导出器运行该命令：`dotnet "<NuGet 缓存>/netdot2d/<版本>/tools/net10.0/NetDot2D.Cli.dll" dev shaders setup ZIP`。

维护内置着色器时，修改模板后运行 `dev shaders rebuild tools/NetDot2D.Cli/Shaders/Builtins.zip` 并提交归档。用 `check probe BuiltinShaders` 验证。单独编译已有导出包的着色器用 `dev shaders PACK`。

## 可选节点裁剪

默认使用完整节点工厂。对引用预编译 NetDot2D NuGet 的游戏，可在自包含发布时显式开启[节点裁剪](nuget.md#可选节点裁剪)。导出器按游戏资源包生成节点工厂，.NET 发布裁剪器处理预编译 DLL；游戏不从源码重编引擎。仓库的普通 CLI 构建维持完整工厂。

## 玩家发布

玩家包由游戏项目的标准 .NET 发布生成。要附带运行时，设置 `PublishSelfContained=true`。素材默认收成可执行文件旁的 `pack.ndpack`，不发布散开的 `pack/`。分发时保留整个发布目录。Windows 启动子系统由项目的 `OutputType` 决定，桌面快捷方式、macOS `.app`、签名和安装程序由游戏的发布流程处理。

默认 Vulkan 发布仍需可用的 Vulkan 实现。在 macOS 可提供 MoltenVK，或设 `NetDot2DMoltenVk` 将 `libMoltenVK.dylib` 随游戏发布。修改原生桥时可运行 `dev native bridge`，再让宿主的 `NetDot2DNativeDir` 指向本机的完整桥目录；正常发布不用编 C/C++。使用 [发布后端设置](nuget.md) 时，只为目标后端准备转换工具；发布包不包含这些工具。



### 增量素材打包

`dotnet run`、`dotnet build` 和 `dotnet publish` 会复用游戏项目 `obj` 下与当前构建配置和目标平台对应的 `pack.ndpack`。只改 C# 方法体或普通成员时仍会正常编译 C#，不会重做场景导出、素材转换或 shader 编译。场景依赖的文件新增、修改或删除，或者场景绑定用到的脚本类型和 `[Export]` 声明变化时，才重新准备。旁置和内嵌共用这份包。原生发布文件和许可证由独立步骤处理，不参与素材缓存。首次构建、切换到没有缓存的目标配置，或 `dotnet clean` 后仍会重建。缓存按依赖内容校验，因此保留修改时间的覆盖也会被识别。

### 可选内嵌素材包

默认仍将 `pack.ndpack` 放在程序旁边。设置游戏项目的 `NetDot2DEmbedPack=true` 则把同一份包编成 .NET 嵌入资源，不再输出重复的旁置包。程序启动时优先使用显式指定的包，其次使用嵌入资源；不混合读取两个包。离屏诊断可用 `Game capture - frame.ppm` 选择嵌入包。切换打包形式、更改场景绑定或更新内嵌包内容后，发布时不要用 `--no-build`；该选项只接受与上次成功编译匹配的设置和绑定。

字体和 OGV 视频从包中按偏移、按块读取，不把素材包解到磁盘。含这些素材的嵌入包需要支持流回调的同版原生桥；旁置包不需要这两个流式读取入口，但原生桥仍须满足当前游戏宿主的其他导出要求。用源码构建新的桥时，可运行 `dev native bridge ./out/bridge --profile full --embed-sdl ogv`，再将源码宿主的 `NetDot2DNativeDir` 指向它。NuGet 宿主则使用包声明的匹配版本。这项设置只嵌入资源，不改变原生库的链接或打包方式。

Linux 本机回归用 `check probe EmbeddedPack`。额外的 `--verify-aot` 和 `--verify-large` 分别验证本机 Native AOT 与大视频读入的内存上限；都不触发交叉打包。

### 单文件与原生桥

是否嵌入原生桥由游戏项目的标准 .NET 发布设置决定：

```xml
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
</PropertyGroup>
```

按目标 RID 分别发布 `win-x64`、`linux-x64` 或 `osx-arm64`，每份程序只带自己的原生桥。未启用原生库自解包时，原生桥仍旁置。启用后由 .NET 在启动时解包并加载；`pack.ndpack` 仍留在程序旁，显式提供的 MoltenVK 同样旁置。这不改变 Native AOT 的发布方式。需要确认时，可在 Linux 本机运行 `check probe SingleFileBridge`，不触发交叉打包。

## 第三方声明

游戏可设 `NetDot2DIncludeNotices=true`，将原生桥、游戏运行库自带的 Open Sans 和已知打包字体的声明复制到输出目录。未指定项目或主题字体时，运行库按需用 Open Sans 绘制脚本创建的文字控件。单独执行 `export … --include-notices` 只汇总资源声明。发布者仍应按实际内容附上游戏资产、外部依赖、.NET 运行时或 MoltenVK 等随包组件的许可。


GPU 后端发布是按需回归，不加入日常跨平台打包。用配套原生包可运行 `tests/workflow/PublishBackends/check.sh d3d12` 或 `tests/workflow/PublishBackends/check.sh metal` 检查发布包；在目标系统、有相应 GPU 时加 `--run`，验证旁置和内嵌包的渲染输出一致。
