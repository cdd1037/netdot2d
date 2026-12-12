# 构建与测试

接入游戏用 [README 的本地 .NET 工具](../README.md#接入一个游戏)。以下省略入口前缀：游戏目录用 `dotnet tool run netdot2d`，引擎源码目录用 `dotnet run --project tools/NetDot2D.Cli --`。直接执行引擎项目时，不指定游戏会使用仓库里的按钮样例。

## 构建环境

**日常开发主引擎不需要 C/C++ 环境。** 安装 .NET SDK 10，用发布好的 `NetDot2D.Native` 编译仓库里的 C# 源码和运行托管测试。示例版本对应首个公开预发行候选；包尚未发布时请换用已有原生版本和包源。[完整命令和本地源用法](nuget.md#引擎贡献者直接改-c-源码)

图形运行需要可用的 Vulkan 驱动，不需要 Vulkan SDK。已有导出资源包可直接使用；只有构建阶段处理项目外置着色器时才需要 shaderc。Godot .NET 只用于编辑、预览和官方对照测试。

普通游戏用 NuGet 上的原生桥。只有修改原生代码才需要[原生工具链](native.md)，部分引擎测试也需要 Bash、Python 或 X11。

## 接入已有游戏

简单项目在 Godot 中设置主场景，在游戏目录运行 `run`、`build` 或 `publish`。没有 `--project` 时，CLI 向上查找 `project.godot`，在本机缓存生成一个普通的可执行 .NET 项目，然后把操作交给 .NET SDK。原 Godot 项目及其 `.csproj` 不会被改写。要临时切换场景可用 `--scene res://Other.tscn`，支持文本场景路径和 UID。

### 游戏自己的 .NET 项目

需要项目引用、NuGet 包、发布配置或自定义目标时，让游戏自己的可执行项目导入 NetDot2D。下面假设宿主在 `build/Game.csproj`，Godot 工程在上一级，NetDot2D 源码在旁边：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <NetDot2DProjectDir>$(MSBuildProjectDirectory)/..</NetDot2DProjectDir>
    <PublishSelfContained>true</PublishSelfContained>
  </PropertyGroup>
  <Import Project="../../netdot2d/src/NetDot2D.Game.props" />
  <ItemGroup>
    <Compile Include="../Scripts/**/*.cs" />
    <ProjectReference Include="../../Shared/Shared.csproj" />
  </ItemGroup>
</Project>
```

宿主和 Godot 编辑器项目可以共用源码。宿主导入提供引擎项目引用、信号生成器和入口；在 MSBuild 构建时生成绑定，并将资源包和对应平台的原生桥纳入构建与发布输出。从源码接入时，导出器由同一次 .NET 还原和构建处理，不会复制到游戏输出；已安装的 CLI 直接使用随工具提供的导出器。宿主可正常加入自己的 `.sln`。需要自己写入口时设置 `NetDot2DAutoEntryPoint=false`，再调用生成的 `NetDot2D.Runtime.Bindings.Run`。从其目录执行：

```sh
dotnet run --project Game.csproj
dotnet build Game.csproj
dotnet publish Game.csproj -p:PublishProfile=Folder
```

发布的是 `Game.csproj`，不是 `NetDot2D.Runtime.csproj`。SDK 原生处理 `.pubxml`、`PublishAot`、`PublishTrimmed`、裁剪描述文件、`AssemblyName`、`PublishDir` 和游戏的 MSBuild 目标。包源和 SDK 版本按游戏宿主自己的 .NET 项目规则配置。平台没指定时用本机；不需要跨平台就不要指定其他 RID。

也可从已安装的 CLI 指向同一个宿主：在 `netdot2d.json` 设 `gameProject`，并把上面的 `Import` 改成 `<Import Project="$(NetDot2DGameProps)" />`。调用 CLI 时它会提供安装的引擎路径。想改用直接的 `dotnet` 命令，可给这个属性传实际的 `.props` 路径，或用源码示例中的相对导入。CLI 的 `build`／`publish` 在 `--` 后透传标准 .NET 参数；使用本地工具时例如 `dotnet tool run netdot2d -- publish -- -p:PublishProfile=Folder`。

### 项目资源配置

只有动态加载的资源没有被主场景引用时，才需要在 `project.godot` 旁列出它们。所有字段都可省略：

```json
{
  "scenes": ["res://scenes/Chapter2.tscn"],
  "textures": ["res://assets/icons/map.png"],
  "shaders": ["res://shaders/water.gdshader"],
  "gameProject": "build/Game.csproj"
}
```

### 独立文本导出

只想检查导出结果、诊断源资源时，用 `export PROJECT [SCENE] -o DIR`。它读取 `project.godot`、文本场景和源素材，不用 Godot 导入缓存；输出 `scene.ndb` 和 `Bindings.g.cs`。图片解码用 `--bridge FILE` 指定本机原生桥。可通过 `dev pack inspect INPUT OUTPUT` 查看二进制场景，也可以直接检查默认的 `pack.ndpack`，或用 `dev shaders PACK` 单独编译程序。正常游戏构建不需要手动导出再组装。

## 测试

| 目的 | 命令 |
| --- | --- |
| 托管语义，不编原生库 | `check unit` |
| 日常冒烟 | `check smoke`（按钮样例，离屏，不需要 shaderc） |
| 只测改动模块 | `check list` 或 `check list ui/input`；用 `check probe SourceEntry` 或 `check probe workflow/SourceEntry` 运行 |
| 游戏接入 | `check probe ProjectBuild`（源码入口）或 `check probe GameTool`（安装工具、试跑、裁剪和本机发布；用 `--verify-aot` 加测 Native AOT） |
| 文本导出 | `check probe SourceExport`、`SourceEntry` 或 `SourceTheme` |
| 本机玩家包（Linux x64） | `check probe PlayerRelease`，只打包并启动 Linux 产物 |
| 样例与发布对照 | `check probe expedition` 或 `check release`，在发布复核或相关改动时使用 |

`check probe` 和 `check release` 目前只支持 Linux，需要 Bash；`check unit`、`check list` 和 `check smoke` 不受这个限制。定向用例在 [tests/](../tests/) 下，可用短名称，也可用模块路径避免重名。准备依赖时看具体脚本：

- 通过公共助手从源码构建的探针使用静态依赖和锁定版 SDL，不用预设 SDL 路径。可用 `NETDOT2D_TEST_BRIDGE_DIR` 复用带所需功能的 Linux 桥和配套 SDL；`Mp3` 和 `Svg` 要比较编解码器开关，会重新构建两份桥。`Mp3` 另需带 libmp3lame 的 ffmpeg。
- `SourceExport`、`SourceEntry` 不需要 Godot；`SourceTheme` 设置 `GODOT` 后才追加官方对照。官方对照需要时，将 `GODOT` 指向 Godot 4.8 正式版 .NET；`check probe Godot48` 验证官方重新保存后的场景通过独立导出和运行。
- `expedition` 等桌面对照还需要可用的测试用 X11 `DISPLAY`；`check release` 另需 Native AOT 工具链和 Python/Pillow。直接编 C 探针的 `ime` 和 `ExclusiveFullscreen` 仍需 `SDL_SRC` 与 `SDL_BUILD_AUDIO`。

离屏或软件 Vulkan 验证不覆盖实体显卡、声卡或 Windows 高 DPI。

离屏截图用 `netdot2d capture PACK_DIR OUTPUT`，输出格式为 PPM。可用 `--size WxH[,WxH]` 指定尺寸；`--probe ui|text` 是样例专用入口，`--audio FILE` 需要音频构建和含音频的包。`--size` 不能与 `--probe` 或 `--audio` 同用。

交叉打包不是日常开发检查。只有要检查目标平台的包结构时，才显式运行 `check probe PlayerRelease --windows`，或 `check probe PlayerRelease --macos /path/to/libMoltenVK.dylib`。这两项在 Linux x64 上检查打包文件，不在 Windows 或 macOS 上运行游戏。`check release` 是 Linux 上的运行时对照，不会触发交叉打包。

首次编译外置着色器前运行 `dotnet tool run netdot2d dev shaders setup`（从引擎源码使用时，换成相应的入口前缀）。它只从 [GitHub Release](https://github.com/cdd1037/netdot2d/releases/tag/shaderc-2.23.0) 下载当前平台的固定版本（Windows x64、Linux x64、macOS ARM64），校验后安装到用户数据目录。离线时也可在另一台机器下载对应 ZIP，再执行 `dev shaders setup ZIP`。正常编译只读本地，不自动联网，也不依赖系统已装的 shaderc。

维护内置着色器时，修改模板后运行 `dev shaders rebuild tools/NetDot2D.Cli/Shaders/Builtins.zip` 并提交归档。用 `check probe BuiltinShaders` 验证。单独编译已有导出包的着色器用 `dev shaders PACK`。

## 可选节点裁剪

默认使用完整节点工厂。对引用预编译 NetDot2D NuGet 的游戏，可在自包含发布时显式开启[节点裁剪](nuget.md#可选节点裁剪)。导出器按游戏资源包生成节点工厂，.NET 发布裁剪器处理预编译 DLL；游戏不从源码重编引擎。仓库的普通 CLI 构建维持完整工厂。

## 玩家发布

普通游戏由 CLI 生成的宿主发布到 `dist/netdot2d/`，默认包含 .NET。自定义宿主使用标准 .NET 输出和项目设置；要附带运行时，设置 `PublishSelfContained=true`。素材默认收成可执行文件旁的 `pack.ndpack`，不发布散开的 `pack/`。分发时保留整个发布目录。Windows 启动子系统由项目的 `OutputType` 决定，桌面快捷方式、macOS `.app`、签名和安装程序由游戏的发布流程处理。

Windows 和 Linux 的玩家仍需可用的 Vulkan 驱动。macOS 可以提供系统已安装的 Vulkan/MoltenVK，或设 `NetDot2DMoltenVk` 将 `libMoltenVK.dylib` 随游戏发布。修改原生桥时可运行 `dev native bridge`，再让宿主的 `NetDot2DNativeDir` 指向本机的完整桥目录；正常发布不用编 C/C++。



### 增量素材打包

`dotnet run`、`dotnet build` 和 `dotnet publish` 会复用游戏项目 `obj` 下与当前构建配置和目标平台对应的 `pack.ndpack`。只改 C# 方法体或普通成员时仍会正常编译 C#，不会重做场景导出、素材转换或 shader 编译。场景依赖的文件新增、修改或删除，或者场景绑定用到的脚本类型和 `[Export]` 声明变化时，才重新准备。旁置和内嵌共用这份包。原生发布文件和许可证由独立步骤处理，不参与素材缓存。首次构建、切换到没有缓存的目标配置，或 `dotnet clean` 后仍会重建。

### 可选内嵌素材包

默认仍将 `pack.ndpack` 放在程序旁边。设置游戏项目的 `NetDot2DEmbedPack=true` 则把同一份包编成 .NET 嵌入资源，不再输出重复的旁置包。程序启动时优先使用显式指定的包，其次使用嵌入资源；不混合读取两个包。离屏诊断可用 `Game capture - frame.ppm` 选择嵌入包。

字体和 OGV 视频从包中按偏移、按块读取，不把素材包解到磁盘。含这些素材的嵌入包需要支持流回调的同版原生桥；旧预编译桥仍可用于旁置包。用源码构建新的桥时，可运行 `dev native bridge ./out/bridge --profile full --embed-sdl ogv`，再将游戏项目的 `NetDot2DNativeDir` 指向它。这项设置只嵌入资源，不改变原生库的链接或打包方式。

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

游戏可设 `NetDot2DIncludeNotices=true`，将原生桥及已知内置字体的声明复制到输出目录。单独执行 `export … --include-notices` 只汇总资源声明。发布者仍应按实际内容附上游戏资产、外部依赖、.NET 运行时或 MoltenVK 等随包组件的许可。
