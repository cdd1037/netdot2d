# 接入 Godot C# 游戏

[首页](../README.md) · [兼容范围](runtime.md#兼容范围) · [发布游戏](publishing.md)

本文假设你已有一个可以在 Godot 4.8 .NET 中运行的项目。目标是让同一份场景和 C# 脚本也能用 `dotnet run` 启动。先用一个简单场景验证接入，再逐步加入自定义着色器和动态资源。

## 1. 确认项目入口

在 Godot 中设置主场景并保存为 `.tscn`。构建时会读取 `project.godot` 的 `application/run/main_scene`。入口可以是 `res://` 路径或场景 UID。使用 UID 时，导出器会查找匹配的文本场景，找不到或匹配多个都会报错。

下面以这样的目录为例。`MyGame.csproj` 由 Godot 使用，`netdot2d/Game.csproj` 是单独的 .NET 可执行项目，负责启动 NetDot2D。

```text
MyGame/
├── project.godot
├── MyGame.csproj
├── scenes/
│   └── Start.tscn
├── Scripts/
│   └── Start.cs
├── netdot2d.json          可选，声明动态加载的资源
└── netdot2d/
    └── Game.csproj
```

先检查[文本导出支持的节点和脚本类型](runtime.md#独立导出的范围)。NetDot2D 重新编译脚本源码。只依赖 Godot 编辑器或验证工具的脚本应排除在宿主的编译范围之外。

## 2. 添加宿主项目

安装 .NET SDK 10。普通游戏只需引用 `NetDot2D`，它会还原匹配的 `NetDot2D.Native`、导出器和构建目标。选择下面一种方式创建宿主即可。

### 手工创建

在 `MyGame/netdot2d/Game.csproj` 中写入以下内容。示例假设游戏脚本全部位于 `Scripts/`，请按实际路径修改 `Compile`，注意文件名大小写。

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <NetDot2DProjectDir>$(MSBuildProjectDirectory)/..</NetDot2DProjectDir>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="NetDot2D" Version="0.2.0-preview.7" />
    <Compile Include="../Scripts/**/*.cs" />
  </ItemGroup>
</Project>
```

### 从引擎源码生成

如果引擎仓库与 `MyGame/` 同级，在**引擎仓库根目录**执行一次。

```sh
dotnet run --project tools/NetDot2D.Cli -- init ../MyGame --version 0.2.0-preview.7
```

`init` 创建 `netdot2d/Game.csproj`，保留 Godot 项目文件，遇到同名宿主会停止。生成的项目默认收集上级目录下的 C# 源文件，跳过点号目录、`bin` 和 `obj`。如果项目含编辑器插件、测试脚本或其他宿主，请缩小 `Compile` 范围。提交宿主项目后，其他开发者无需克隆引擎。

### 已有 .NET 宿主

- 若 `Exe` 或 `WinExe` 项目与 `project.godot` 同目录，引擎自动识别项目根目录。SDK 默认会收集目录内的脚本，避免重复添加 `Compile`。
- 若项目在其他目录，设置 `NetDot2DProjectDir` 指向含 `project.godot` 的目录，并显式包含外部脚本。
- 若已有 `Main` 或顶级语句，在属性组中设置 `<NetDot2DAutoEntryPoint>false</NetDot2DAutoEntryPoint>`，从自己的入口调用 `return NetDot2D.Runtime.Bindings.Run(args);`。
- 保留两个项目时，若 Godot 项目也编译了宿主专用代码，可在 Godot 项目的 `ItemGroup` 中添加 `<Compile Remove="netdot2d/**/*.cs" />`。[样例工程](../samples/NetDot2D.Demo.csproj)对 `Host/` 做了相同处理。

## 3. 构建和运行

以下命令都在 **MyGame 根目录**执行。默认开发后端为 Vulkan，详见[运行环境](publishing.md#选择图形后端)。

```sh
dotnet build netdot2d/Game.csproj
dotnet run --project netdot2d/Game.csproj
```

首次构建会输出 `SOURCE PACK`。构建目标自动生成 `Bindings.g.cs` 和 `pack.ndpack`，前者参与 C# 编译，后者默认放在程序旁。修改普通方法体仍会编译 C#，资源可以复用时会看到 `NetDot2D pack up to date`。无需提交 `bin/`、`obj/` 或手工复制生成文件。

若要临时试跑另一个入口，无需修改 Godot 的主场景。

```sh
dotnet run --project netdot2d/Game.csproj -p:NetDot2DEntryScene=res://scenes/Start.tscn
```

默认宿主把普通参数直接传给游戏。用一个 `--` 结束 `dotnet run` 的选项，脚本即可用 `OS.GetCmdlineUserArgs()` 读到 `--level` 和 `2`。自定义入口和截图模式见[启动参数](cli.md#运行游戏并截图)。

```sh
dotnet run --project netdot2d/Game.csproj -- --level 2
```

## 4. 声明动态资源

导出器会跟随场景中的引用。脚本在运行时拼出的路径可能没有对应的场景引用，例如 `GD.Load<PackedScene>("res://scenes/Chapter2.tscn")`。需要按路径加载时，在 **`project.godot` 旁**创建 `netdot2d.json`。

```json
{
  "scenes": ["res://scenes/Chapter2.tscn"],
  "textures": ["res://assets/icons/map.png"],
  "shaders": ["res://shaders/water.gdshader"]
}
```

三个数组都可省略。只保留实际存在、需要额外导出的条目。字段名区分大小写，未知字段会报错。路径使用 `res://` 和正斜杠，避免重复列出主场景。单独运行 `export` 时也会读取这个文件。

## 常见问题

| 现象 | 检查方法 |
| --- | --- |
| 构建成功但没有资源包 | 检查 `OutputType`、`NetDot2DProjectDir` 和 `project.godot`。若启用了[嵌入资源包](publishing.md#资源包放在哪里)，程序旁不会再放一份。 |
| 报主场景 UID 重复 | 查找保留相同 UID 的场景副本。移走副本或用 `.gdignore` 忽略不参与搜索的子目录。 |
| 编译时找不到某个脚本类 | 核对脚本文件名、类名、命名空间和 `Compile` 路径。导出器找到脚本后，C# 编译器也需要能看到它。 |
| 运行时 `GD.Load` 返回空 | 核对大小写和动态资源声明，用[资源包检查命令](cli.md#检查资源包)查看导出索引。 |
| 首次构建尝试下载 shaderc | 项目含外置着色器。离线主机可[预置编译工具](cli.md#离线准备着色器编译器)。 |
| 切换版本后旧包无法加载 | 用当前宿主重新构建。手工导出的目录及归档要从源工程重新生成，格式见[包版本](architecture.md#修改包格式)。 |

要分发给其他人，请按[发布游戏](publishing.md)生成发布目录。需要改引擎源码时，改用[源码宿主](development.md#用源码调试游戏)。
